// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "hosting/PluginEditorWindow.h"

#include "hosting/EditorSnapshot.h"
#include "hosting/EmbeddedEditor.h"
#include "hosting/MacBridges.h"
#include "hosting/SharedEditorGui.h"
#include "nota/core/EditorKeys.h"
#include "nota/pluginhost/IHostedPluginInstance.h"

#include <cstddef>
#include <juce_audio_processors/juce_audio_processors.h>
#include <juce_gui_extra/juce_gui_extra.h>

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::pluginhost::detail {
namespace {

#if !defined(__APPLE__)
int32_t editorKeyCode(const juce::KeyPress& key) {
    const int code = key.getKeyCode();
    static const int fkeys[] = {juce::KeyPress::F1Key, juce::KeyPress::F2Key, juce::KeyPress::F3Key,
        juce::KeyPress::F4Key, juce::KeyPress::F5Key, juce::KeyPress::F6Key, juce::KeyPress::F7Key,
        juce::KeyPress::F8Key, juce::KeyPress::F9Key, juce::KeyPress::F10Key, juce::KeyPress::F11Key,
        juce::KeyPress::F12Key, juce::KeyPress::F13Key, juce::KeyPress::F14Key, juce::KeyPress::F15Key,
        juce::KeyPress::F16Key, juce::KeyPress::F17Key, juce::KeyPress::F18Key, juce::KeyPress::F19Key,
        juce::KeyPress::F20Key, juce::KeyPress::F21Key, juce::KeyPress::F22Key, juce::KeyPress::F23Key,
        juce::KeyPress::F24Key};
    for (int i = 0; i < 24; ++i) {
        if (code == fkeys[i]) return 0xF704 + i;
    }
    if (code == juce::KeyPress::upKey) return 0xF700;
    if (code == juce::KeyPress::downKey) return 0xF701;
    if (code == juce::KeyPress::leftKey) return 0xF702;
    if (code == juce::KeyPress::rightKey) return 0xF703;
    if (code == juce::KeyPress::homeKey) return 0xF729;
    if (code == juce::KeyPress::endKey) return 0xF72B;
    if (code == juce::KeyPress::pageUpKey) return 0xF72C;
    if (code == juce::KeyPress::pageDownKey) return 0xF72D;
    if (code == juce::KeyPress::deleteKey) return 0xF728;
    if (code == juce::KeyPress::backspaceKey) return 0x7F;
    if (code == juce::KeyPress::returnKey) return '\r';
    if (code == juce::KeyPress::escapeKey) return 0x1B;
    if (code == juce::KeyPress::tabKey) return '\t';
    if (code == juce::KeyPress::spaceKey) return ' ';
    const auto ch = key.getTextCharacter();
    return ch > 0x20 && ch != 0x7F ? static_cast<int32_t>(ch) : 0;
}
#endif

/// Native child view wrapper for non-JUCE backends (VST2, CLAP, LV2).
class NativeEditorContainer final : public juce::Component, private juce::Timer {
  public:
    explicit NativeEditorContainer(IHostedPluginInstance& instance) : instance_(instance) {
        int32_t w = 640;
        int32_t h = 400;
        if (instance_.preferredEditorSize(w, h) && w > 0 && h > 0) {
            preferredW_ = std::clamp(static_cast<int>(w), 64, 4096);
            preferredH_ = std::clamp(static_cast<int>(h), 64, 4096);
        }
        setOpaque(true);
        setSize(preferredW_, preferredH_);

#if defined(__APPLE__)
        void* rawContainer = mac::createPluginContainerNsView(preferredW_, preferredH_);
        embedded_.setView(rawContainer);
        mac::releasePluginContainerNsView(rawContainer);
#endif
        embedded_.setBounds(0, 0, preferredW_, preferredH_);
        addAndMakeVisible(embedded_);

        // Register watcher AFTER embedded_ so embedded_ attaches its native NSView/HWND/X11 peer first.
        watcher_ = std::make_unique<PeerWatcher>(*this);
    }

    ~NativeEditorContainer() override {
        watcher_.reset();
        detach();
#if defined(__APPLE__)
        embedded_.setView(nullptr);
#endif
    }

    void paint(juce::Graphics& g) override { g.fillAll(juce::Colours::black); }

    void resized() override {
        if (recursiveResize_) return;
        const juce::ScopedValueSetter<bool> guard(recursiveResize_, true);
        embedded_.setBounds(getLocalBounds());
        syncEmbeddedBounds();
    }

    void childBoundsChanged(juce::Component* child) override {
        if (child != &embedded_ || recursiveResize_ || !attached_) return;
        int32_t rw = 0;
        int32_t rh = 0;
        if (instance_.preferredEditorSize(rw, rh) && rw > 0 && rh > 0) applyEditorSize(rw, rh);
    }

  private:
    class PeerWatcher final : public juce::ComponentMovementWatcher {
      public:
        explicit PeerWatcher(NativeEditorContainer& owner) : juce::ComponentMovementWatcher(&owner), owner_(owner) {}

        void componentPeerChanged() override { owner_.syncAttachment(); }
        void componentVisibilityChanged() override { owner_.syncAttachment(); }
        void componentMovedOrResized(bool, bool) override { owner_.syncEmbeddedBounds(); }

      private:
        NativeEditorContainer& owner_;
    };

    void timerCallback() override {
        if (attached_ && isShowing()) instance_.idleEditor();
    }

    void syncEmbeddedBounds() {
#if defined(__APPLE__)
        embedded_.resizeViewToFit();
#elif defined(_WIN32)
        embedded_.updateHWNDBounds();
#elif defined(__linux__) || defined(__FreeBSD__)
        embedded_.updateEmbeddedBounds();
#endif
    }

    void applyEditorSize(int32_t rawW, int32_t rawH) {
        if (recursiveResize_) return;
        const juce::ScopedValueSetter<bool> guard(recursiveResize_, true);
        // The plug-in reports its native window in pixels (points on macOS); JUCE sizes are scaled by the display.
        const auto* peer = getPeer();
        const double scale = peer != nullptr ? peer->getPlatformScaleFactor() : 1.0;
        const int w = std::clamp(juce::roundToInt(rawW / scale), 64, 4096);
        const int h = std::clamp(juce::roundToInt(rawH / scale), 64, 4096);
        if (getWidth() != w || getHeight() != h) setSize(w, h);
        embedded_.setBounds(0, 0, w, h);
        if (auto* top = findParentComponentOfClass<juce::DocumentWindow>()) {
            if (top->getContentComponent() == this) top->setContentComponentSize(w, h);
        }
        syncEmbeddedBounds();
    }

    void syncAttachment() {
        auto* peer = getPeer();
        const bool shouldBeAttached = isShowing() && peer != nullptr;
        if (shouldBeAttached && !attached_) {
            attachToHost();
        } else if (!shouldBeAttached && attached_) {
            detach();
        }
    }

    void* nativeParentHandle() const noexcept {
#if defined(__APPLE__)
        return embedded_.getView();
#elif defined(_WIN32)
        return embedded_.getHWND();
#elif defined(__linux__) || defined(__FreeBSD__)
        auto* peer = desktop_.getPeer();
        return peer != nullptr ? peer->getNativeHandle() : nullptr;
#else
        return nullptr;
#endif
    }

    void attachToHost() {
        embedded_.setBounds(getLocalBounds());
        syncEmbeddedBounds();
        void* targetHandle = nativeParentHandle();
        if (targetHandle == nullptr) return;

        attached_ = instance_.attachNativeEditor(
            targetHandle, [safeThis = juce::Component::SafePointer(this)](int32_t nw, int32_t nh) {
                juce::MessageManager::callAsync([safeThis, nw, nh] {
                    if (safeThis == nullptr || !safeThis->attached_) return;
                    safeThis->applyEditorSize(nw, nh);
                });
            });
        if (!attached_) return;

        int32_t rw = 0;
        int32_t rh = 0;
        if (instance_.preferredEditorSize(rw, rh) && rw > 0 && rh > 0) applyEditorSize(rw, rh);
        startTimer(20);
    }

    void detach() {
        stopTimer();
        if (attached_) {
            instance_.detachNativeEditor();
            attached_ = false;
        }
    }

#if defined(_WIN32)
    class WinEmbeddedView final : public juce::HWNDComponent {
      public:
        WinEmbeddedView() {
            setOpaque(true);
            inner_.addToDesktop(0);
            if (auto* peer = inner_.getPeer()) setHWND(peer->getNativeHandle());
        }
        ~WinEmbeddedView() override { setHWND(nullptr); }
        void paint(juce::Graphics& g) override { g.fillAll(juce::Colours::black); }

      private:
        struct Inner final : public juce::Component {
            Inner() { setOpaque(true); }
            void paint(juce::Graphics& g) override { g.fillAll(juce::Colours::black); }
        };
        Inner inner_;
    };
#elif defined(__linux__) || defined(__FreeBSD__)
    class LinuxDesktopView final : public juce::Component {
      public:
        LinuxDesktopView() {
            setOpaque(true);
            addToDesktop(0);
        }
        void paint(juce::Graphics& g) override { g.fillAll(juce::Colours::black); }
    };
#endif

    IHostedPluginInstance& instance_;
    int preferredW_ = 640;
    int preferredH_ = 400;
#if defined(__APPLE__)
    juce::NSViewComponent embedded_;
#elif defined(_WIN32)
    WinEmbeddedView embedded_;
#elif defined(__linux__) || defined(__FreeBSD__)
    LinuxDesktopView desktop_;
    juce::XEmbedComponent embedded_{
        juce::XEmbedComponentOptions{}
            .withClientWindow(reinterpret_cast<unsigned long>(
                desktop_.getPeer() != nullptr ? desktop_.getPeer()->getNativeHandle() : nullptr))
            .withWantsKeyboardFocus(true)
            .withAllowForeignWidgetToResizeComponent(false)
            .withIgnoreXembedMapped()};
#else
    juce::Component embedded_;
#endif
    std::unique_ptr<PeerWatcher> watcher_;
    bool attached_ = false;
    bool recursiveResize_ = false;
};

/// Clean parameter fallback editor when a non-JUCE plug-in exposes no custom GUI (`hasEditor() == false`).
class GenericHostedPluginEditor final : public juce::Component, private juce::Timer {
  public:
    explicit GenericHostedPluginEditor(IHostedPluginInstance& instance) : instance_(instance) {
        addAndMakeVisible(viewport_);
        viewport_.setViewedComponent(&rows_, false);
        viewport_.setScrollBarsShown(true, false);

        const int32_t total = std::max<int32_t>(0, instance_.paramCount());
        items_.reserve(static_cast<size_t>(total));
        for (int32_t i = 0; i < total; ++i) {
            auto row = std::make_unique<ParamRow>();
            const std::string pName = instance_.paramName(i);
            row->label.setText(pName.empty() ? ("Param " + std::to_string(i + 1)) : pName, juce::dontSendNotification);
            row->label.setColour(juce::Label::textColourId, juce::Colours::lightgrey);
            row->slider.setRange(0.0, 1.0, 0.0001);
            row->slider.setSliderStyle(juce::Slider::LinearHorizontal);
            row->slider.setTextBoxStyle(juce::Slider::TextBoxRight, true, 64, 20);
            row->slider.setValue(static_cast<double>(instance_.paramGet(i)), juce::dontSendNotification);
            ParamRow* raw = row.get();
            row->slider.onDragStart = [this, i, raw] {
                if (updating_) return;
                raw->dragging = true;
                instance_.beginParamGesture(i);
            };
            row->slider.onValueChange = [this, i, raw] {
                if (updating_) return;
                const float val = static_cast<float>(raw->slider.getValue());
                if (raw->dragging) {
                    instance_.paramEditFromEditor(i, val);
                } else {
                    instance_.beginParamGesture(i);
                    instance_.paramEditFromEditor(i, val);
                    instance_.endParamGesture(i);
                }
            };
            row->slider.onDragEnd = [this, i, raw] {
                if (raw->dragging) {
                    raw->dragging = false;
                    instance_.endParamGesture(i);
                }
            };
            rows_.addAndMakeVisible(row->label);
            rows_.addAndMakeVisible(row->slider);
            items_.push_back(std::move(row));
        }
        const int height = std::clamp(static_cast<int>(total) * 32 + 16, 160, 420);
        setSize(420, height);
        startTimerHz(15);
    }

    ~GenericHostedPluginEditor() override {
        stopTimer();
        for (size_t i = 0; i < items_.size(); ++i) {
            if (items_[i]->dragging) {
                items_[i]->dragging = false;
                instance_.endParamGesture(static_cast<int32_t>(i));
            }
        }
    }

    void resized() override {
        viewport_.setBounds(getLocalBounds().reduced(8));
        const int rowW = std::max(200, viewport_.getMaximumVisibleWidth());
        int y = 4;
        for (auto& item : items_) {
            item->label.setBounds(4, y, 140, 24);
            item->slider.setBounds(148, y, std::max(80, rowW - 156), 24);
            y += 30;
        }
        rows_.setSize(rowW, std::max(y + 4, 80));
    }

  private:
    struct ParamRow {
        juce::Label label;
        juce::Slider slider;
        bool dragging = false;
    };

    void timerCallback() override {
        updating_ = true;
        for (size_t i = 0; i < items_.size(); ++i) {
            if (!items_[i]->slider.isMouseButtonDown()) {
                const double val = static_cast<double>(instance_.paramGet(static_cast<int32_t>(i)));
                if (std::abs(items_[i]->slider.getValue() - val) > 1e-6) {
                    items_[i]->slider.setValue(val, juce::dontSendNotification);
                }
            }
        }
        updating_ = false;
    }

    IHostedPluginInstance& instance_;
    juce::Viewport viewport_;
    juce::Component rows_;
    std::vector<std::unique_ptr<ParamRow>> items_;
    bool updating_ = false;
};

class JuceWrapperContent final : public juce::Component {
  public:
    explicit JuceWrapperContent(juce::AudioPluginInstance& inst) {
        if (inst.hasEditor()) { ownedEditor_.reset(inst.createEditorAndMakeActive()); }
        if (ownedEditor_ == nullptr) {
            genericEditor_ = std::make_unique<juce::GenericAudioProcessorEditor>(inst);
            ownedEditor_ = std::move(genericEditor_);
        }
        if (ownedEditor_ != nullptr) {
            addAndMakeVisible(*ownedEditor_);
            setSize(std::max(1, ownedEditor_->getWidth()), std::max(1, ownedEditor_->getHeight()));
        }
    }

    ~JuceWrapperContent() override { removeAllChildren(); }

    void resized() override {
        if (ownedEditor_ != nullptr) ownedEditor_->setBounds(getLocalBounds());
    }

    void childBoundsChanged(juce::Component* child) override {
        if (child == ownedEditor_.get() && ownedEditor_ != nullptr) {
            setSize(std::max(1, ownedEditor_->getWidth()), std::max(1, ownedEditor_->getHeight()));
        }
    }

    bool editorResizable() const {
        if (auto* pe = dynamic_cast<juce::AudioProcessorEditor*>(ownedEditor_.get())) return pe->isResizable();
        return false;
    }

  private:
    std::unique_ptr<juce::AudioProcessorEditor> ownedEditor_;
    std::unique_ptr<juce::GenericAudioProcessorEditor> genericEditor_;
};

} // namespace

PluginEditorWindow::PluginEditorWindow(IHostedPluginInstance& p)
    : juce::DocumentWindow(p.name().empty() ? juce::String("Plugin") : juce::String::fromUTF8(p.name().c_str()),
          juce::Colours::black, juce::DocumentWindow::minimiseButton | juce::DocumentWindow::closeButton) {
    setUsingNativeTitleBar(true);
    setSize(400, 300);
    // On X11 this recreates the desktop peer, so set it before embedding any native editor windows.
    setAlwaysOnTop(true);

    bool editorResizable = true;
    if (auto* juceInst = static_cast<juce::AudioPluginInstance*>(p.nativeJuceInstance())) {
        auto content = std::make_unique<JuceWrapperContent>(*juceInst);
        editorResizable = content->editorResizable();
        setContentOwned(content.release(), true);
    } else if (p.hasEditor()) {
        setContentOwned(new NativeEditorContainer(p), true);
    } else {
        setContentOwned(new GenericHostedPluginEditor(p), true);
    }

    setResizable(editorResizable, false);
    setTopLeftPosition(80, 80);
    juce::Process::makeForegroundProcess();
#if defined(__APPLE__)
    mac::activateApplication();
#endif
    setVisible(true);
    toFront(true);
    installKeyMonitor();
}

PluginEditorWindow::~PluginEditorWindow() {
    removeKeyMonitor();
    releaseHeldKeys();
    clearContentComponent();
}

bool PluginEditorWindow::keyPressed(const juce::KeyPress& key) {
#if defined(__APPLE__)
    (void)key;
    return false;
#else
    const auto mods = key.getModifiers();
    if (mods.isCommandDown() || mods.isCtrlDown() || mods.isAltDown() || mods.isShiftDown()) return false;
    const int32_t ch = editorKeyCode(key);
    if (!core::editorkeys::claims(ch)) return false;
    if (held_.count(key.getKeyCode()) == 0) {
        held_[key.getKeyCode()] = core::editorkeys::tokenOf(ch);
        core::editorkeys::push(ch, true);
    }
    return true;
#endif
}

bool PluginEditorWindow::keyStateChanged(bool isKeyDown) {
#if !defined(__APPLE__)
    if (!isKeyDown) {
        for (auto it = held_.begin(); it != held_.end();) {
            if (juce::KeyPress::isKeyCurrentlyDown(it->first)) {
                ++it;
                continue;
            }
            core::editorkeys::push(it->second, false);
            it = held_.erase(it);
        }
    }
#else
    (void)isKeyDown;
#endif
    return false;
}

void PluginEditorWindow::releaseHeldKeys() {
    for (const auto& [code, ch] : held_) core::editorkeys::push(ch, false);
    held_.clear();
}

void PluginEditorWindow::installKeyMonitor() {
#if defined(__APPLE__)
    keyMonitor_ = mac::installEditorKeyMonitor(
        getWindowHandle(), [this](int32_t ch, int code, bool isKeyDown, bool hasMods) -> bool {
            if (!isKeyDown) {
                auto it = held_.find(code);
                if (it == held_.end()) return false;
                core::editorkeys::push(it->second, false);
                held_.erase(it);
                return true;
            }
            if (hasMods) return false;
            if (held_.count(code) != 0) return true;
            if (!core::editorkeys::claims(ch)) return false;
            held_[code] = core::editorkeys::tokenOf(ch);
            core::editorkeys::push(ch, true);
            return true;
        });
#endif
}

void PluginEditorWindow::removeKeyMonitor() {
#if defined(__APPLE__)
    keyMonitor_.reset();
#endif
}

EditorHost::~EditorHost() {
    applyOpenState(false);
}

void EditorHost::applyOpenState(bool nowOpen) {
    const bool prev = open_.exchange(nowOpen, std::memory_order_acq_rel);
    if (prev != nowOpen && onOpenChanged) onOpenChanged(nowOpen);
}

void EditorHost::open(IHostedPluginInstance& p) {
    if (p.ownsEditorWindow()) {
        if (p.openEditorWindow([this] {
                independent = nullptr;
                applyOpenState(false);
            })) {
            independent = &p;
            applyOpenState(true);
        }
        return;
    }
    prepareSharedEditor();
    embedded_.reset();
    if (window == nullptr) {
        window = std::make_unique<PluginEditorWindow>(p);
        window->onNoteOn = onNoteOn;
        window->onNoteOff = onNoteOff;
        window->onHide = [this] {
            snapshot();
            applyOpenState(false);
        };
    } else {
        window->setVisible(true);
        window->toFront(true);
    }
    applyOpenState(window != nullptr && window->isVisible());
}

bool EditorHost::attach(IHostedPluginInstance& p, void* parentWindow, int32_t& width, int32_t& height) {
    close();
    window.reset(); // a plug-in has one editor, a hidden window still holds it
    embedded_ = EmbeddedEditor::create(p, parentWindow, width, height);
    if (!embedded_) return false;
    applyOpenState(true);
    return resize(width, height);
}

bool EditorHost::resize(int32_t& width, int32_t& height) {
    if (!embedded_) return false;
    embedded_->requestSize(width, height);
    width = embedded_->editorWidth();
    height = embedded_->editorHeight();
    return true;
}

bool EditorHost::clip(int32_t x, int32_t y, int32_t width, int32_t height) {
    return embedded_ && embedded_->showOnly(x, y, width, height);
}

void EditorHost::detach() {
    if (!embedded_) return;
    embedded_.reset();
    applyOpenState(false);
}

void EditorHost::close() {
    embedded_.reset();
    if (independent) {
        auto* current = independent;
        independent = nullptr;
        current->detachNativeEditor();
        applyOpenState(false);
        return;
    }
    if (window != nullptr && window->isVisible()) {
        snapshot();
        applyOpenState(false);
        window->setVisible(false);
    } else {
        applyOpenState(false);
    }
}

void EditorHost::snapshot() {
    if (!window || !onPreview) return;
    auto jpeg = snapshotEditor(*window);
    if (!jpeg.empty()) onPreview(std::move(jpeg));
}

} // namespace nota::pluginhost::detail
