// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "hosting/EmbeddedEditor.h"

#include "hosting/MacBridges.h"
#include "nota/core/EditorKeys.h"
#include "nota/pluginhost/IHostedPluginInstance.h"

#include <juce_audio_processors/juce_audio_processors.h>

#include <algorithm>
#include <cstdint>
#include <map>
#include <memory>
#include <utility>
#include <vector>

#if defined(_WIN32)
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#endif

namespace nota::pluginhost::detail {
namespace {

// The keys an editor gave to the app that are still down. Message thread.
class ForwardedKeys {
  public:
    // True when the app takes the key, so the editor must not get it.
    bool take(int32_t ch, int code, bool down, bool hasModifiers) {
        const auto held = held_.find(code);
        if (!down) {
            if (held == held_.end()) return false;
            core::editorkeys::push(held->second, false);
            held_.erase(held);
            return true;
        }
        if (held != held_.end()) return true;
        if (hasModifiers || ch == 0 || !core::editorkeys::claims(ch)) return false;
        held_[code] = core::editorkeys::tokenOf(ch);
        core::editorkeys::push(ch, true);
        return true;
    }

    void releaseAll() {
        for (const auto& [code, token] : held_) core::editorkeys::push(token, false);
        held_.clear();
    }

  private:
    std::map<int, int32_t> held_;
};

} // namespace

// Transport and other claimed keys go to the app while the editor has the focus, as they do from a
// plug-in's own window. A VST3 editor keeps its key messages to itself, so on Windows they are
// taken off the thread's queue before it gets them, and on macOS off the app's events.
class EmbeddedEditor::KeyWatch {
  public:
#if defined(_WIN32)
    explicit KeyWatch(HWND root) : root_(root) {
        watches().push_back(this);
        if (watches().size() == 1)
            hook() = SetWindowsHookExW(WH_GETMESSAGE, &KeyWatch::onMessage, nullptr, GetCurrentThreadId());
    }
    ~KeyWatch() {
        keys_.releaseAll();
        std::erase(watches(), this);
        if (watches().empty() && hook() != nullptr) {
            UnhookWindowsHookEx(hook());
            hook() = nullptr;
        }
    }
    KeyWatch(const KeyWatch&) = delete;
    KeyWatch& operator=(const KeyWatch&) = delete;

  private:
    static std::vector<KeyWatch*>& watches() {
        static std::vector<KeyWatch*> all;
        return all;
    }
    static HHOOK& hook() {
        static HHOOK h = nullptr;
        return h;
    }
    static LRESULT CALLBACK onMessage(int code, WPARAM removed, LPARAM data) {
        auto* m = reinterpret_cast<MSG*>(data);
        if (code == HC_ACTION && removed == PM_REMOVE && (m->message == WM_KEYDOWN || m->message == WM_KEYUP))
            for (auto* w : watches())
                if (m->hwnd == w->root_ || IsChild(w->root_, m->hwnd)) {
                    if (w->take(static_cast<int>(m->wParam), m->message == WM_KEYDOWN)) m->message = WM_NULL;
                    break;
                }
        return CallNextHookEx(nullptr, code, removed, data);
    }
    static int32_t charOf(int vk) {
        if (vk >= VK_F1 && vk <= VK_F24) return 0xF704 + vk - VK_F1;
        switch (vk) {
        case VK_UP: return 0xF700;
        case VK_DOWN: return 0xF701;
        case VK_LEFT: return 0xF702;
        case VK_RIGHT: return 0xF703;
        case VK_DELETE: return 0xF728;
        case VK_HOME: return 0xF729;
        case VK_END: return 0xF72B;
        case VK_PRIOR: return 0xF72C;
        case VK_NEXT: return 0xF72D;
        case VK_BACK: return 0x7F;
        case VK_RETURN: return '\r';
        case VK_ESCAPE: return 0x1B;
        case VK_TAB: return '\t';
        case VK_SPACE: return ' ';
        default: break;
        }
        const UINT ch = MapVirtualKeyW(static_cast<UINT>(vk), MAPVK_VK_TO_CHAR) & 0x7FFFFFFFu;
        if (ch >= 'A' && ch <= 'Z') return static_cast<int32_t>(ch - 'A' + 'a');
        return ch > 0x20 && ch != 0x7F ? static_cast<int32_t>(ch) : 0;
    }
    // A focused text field has the thread's caret, one JUCE draws too.
    bool typing() const {
        GUITHREADINFO info{};
        info.cbSize = sizeof info;
        return GetGUIThreadInfo(GetCurrentThreadId(), &info) && info.hwndCaret != nullptr &&
               (info.hwndCaret == root_ || IsChild(root_, info.hwndCaret));
    }
    bool take(int vk, bool down) {
        const auto pressed = [](int key) { return (GetKeyState(key) & 0x8000) != 0; };
        return keys_.take(
            down && !typing() ? charOf(vk) : 0, vk, down, pressed(VK_CONTROL) || pressed(VK_MENU) || pressed(VK_SHIFT));
    }

    HWND root_;
    ForwardedKeys keys_;
#elif defined(__APPLE__)
    explicit KeyWatch(void* view)
        : monitor_(mac::installEditorKeyMonitor(
              view, [this](int32_t ch, int code, bool down, bool mods) { return keys_.take(ch, code, down, mods); },
              true)) {}
    ~KeyWatch() {
        monitor_.reset();
        keys_.releaseAll();
    }
    KeyWatch(const KeyWatch&) = delete;
    KeyWatch& operator=(const KeyWatch&) = delete;

  private:
    ForwardedKeys keys_;
    mac::ScopedEditorKeyMonitor monitor_;
#endif
};

EmbeddedEditor::EmbeddedEditor(Passkey, std::unique_ptr<juce::Component> editor) : editor_(std::move(editor)) {
    setOpaque(true);
    addAndMakeVisible(*editor_);
    setSize(std::max(1, editor_->getWidth()), std::max(1, editor_->getHeight()));
}

EmbeddedEditor::~EmbeddedEditor() {
    keys_.reset();
    removeAllChildren();
    editor_.reset(); // while the window it was drawn in is still there
    if (isOnDesktop()) removeFromDesktop();
}

std::unique_ptr<EmbeddedEditor> EmbeddedEditor::create(
    IHostedPluginInstance& p, void* parentWindow, int width, int height) {
#if defined(_WIN32) || defined(__APPLE__)
    auto* instance = static_cast<juce::AudioPluginInstance*>(p.nativeJuceInstance());
    if (instance == nullptr || parentWindow == nullptr || !instance->hasEditor() ||
        juce::MessageManager::getInstanceWithoutCreating() == nullptr)
        return nullptr;
    std::unique_ptr<juce::Component> editor(instance->createEditorAndMakeActive());
    if (!editor) return nullptr;
    auto out = std::make_unique<EmbeddedEditor>(Passkey{}, std::move(editor));
    out->parent_ = parentWindow;
    out->setTopLeftPosition(0, 0);
    out->addToDesktop(0, parentWindow);
    out->setVisible(true);
    out->requestSize(width, height);
#if defined(_WIN32)
    if (auto* peer = out->getPeer())
        out->keys_ = std::make_unique<KeyWatch>(static_cast<HWND>(peer->getNativeHandle()));
#else
    if (auto* peer = out->getPeer()) out->keys_ = std::make_unique<KeyWatch>(peer->getNativeHandle());
#endif
    return out;
#else
    // An X11 editor inside another toolkit's window isn't dependable enough: it opens in its own.
    (void)p;
    (void)parentWindow;
    (void)width;
    (void)height;
    return nullptr;
#endif
}

// JUCE sizes are in its own units; the parent's are its pixels on Windows.
double EmbeddedEditor::pixelScale() const {
    const auto* peer = getPeer();
    return peer != nullptr ? peer->getPlatformScaleFactor() : 1.0;
}

void EmbeddedEditor::requestSize(int width, int height) {
    if (width <= 0 || height <= 0) return;
    const double scale = pixelScale();
    const auto units = [scale](int v) { return std::max(1, juce::roundToInt(v / scale)); };
    editor_->setBounds(0, 0, units(width), units(height));
    childBoundsChanged(editor_.get());
}

void EmbeddedEditor::childBoundsChanged(juce::Component* child) {
    if (child != editor_.get()) return;
    setSize(std::max(1, editor_->getWidth()), std::max(1, editor_->getHeight()));
}

bool EmbeddedEditor::showOnly(int x, int y, int width, int height) {
#if defined(_WIN32)
    // The outermost window the app put around it: clipping an inner one would leave the rest black.
    auto holder = static_cast<HWND>(parent_);
    if (!IsWindow(holder)) return false;
    for (HWND up = GetParent(holder); up != nullptr && (GetWindowLongPtrW(up, GWL_STYLE) & WS_CHILD) != 0;
        up = GetParent(up))
        holder = up;
    return SetWindowRgn(holder, CreateRectRgn(x, y, x + std::max(0, width), y + std::max(0, height)), TRUE) != 0;
#else
    (void)x;
    (void)y;
    (void)width;
    (void)height;
    return false;
#endif
}

} // namespace nota::pluginhost::detail
