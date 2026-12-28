// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginEditorWindow — hosts JUCE editors, native OS child views (VST2/CLAP/LV2), or generic parameter UI.

#pragma once

#include "hosting/EmbeddedEditor.h"
#include "nota/dsp/rt/SpscRingBuffer.h"
#include "nota/pluginhost/IHostedPluginInstance.h"

#include <juce_gui_basics/juce_gui_basics.h>

#include <atomic>
#include <cstdint>
#include <functional>
#include <map>
#include <memory>
#include <vector>

namespace nota::pluginhost::detail {

struct GuiNote {
    bool on = false;
    int32_t pitch = 0;
    float velocity = 0.0f;
};
using GuiNoteQueue = dsp::SpscRingBuffer<GuiNote, 256>;

class PluginEditorWindow : public juce::DocumentWindow {
  public:
    std::function<void(int32_t, float)> onNoteOn;
    std::function<void(int32_t)> onNoteOff;
    std::function<void()> onHide;

    explicit PluginEditorWindow(IHostedPluginInstance& p);
    ~PluginEditorWindow() override;

    void closeButtonPressed() override {
        if (onHide) onHide();
        releaseHeldKeys();
        setVisible(false);
    }

    bool keyPressed(const juce::KeyPress& key) override;
    bool keyStateChanged(bool isKeyDown) override;

    void activeWindowStatusChanged() override {
        juce::DocumentWindow::activeWindowStatusChanged();
        if (!isActiveWindow()) releaseHeldKeys();
    }

  private:
    void installKeyMonitor();
    void removeKeyMonitor();
    void releaseHeldKeys();

    std::map<int, int32_t> held_;
    std::shared_ptr<void> keyMonitor_;
};

struct EditorHost {
    ~EditorHost();

    std::unique_ptr<PluginEditorWindow> window;
    IHostedPluginInstance* independent = nullptr;
    std::function<void(int32_t, float)> onNoteOn;
    std::function<void(int32_t)> onNoteOff;
    std::function<void(std::vector<uint8_t>)> onPreview;
    std::function<void(bool)> onOpenChanged;

    void open(IHostedPluginInstance& p);
    void close();
    // Inside a window of the app instead (specs/155), sizes in its pixels. One or the other.
    bool attach(IHostedPluginInstance& p, void* parentWindow, int32_t& width, int32_t& height);
    bool resize(int32_t& width, int32_t& height);
    bool clip(int32_t x, int32_t y, int32_t width, int32_t height);
    void detach();
    bool isOpen() const noexcept { return open_.load(std::memory_order_acquire); }
    void setSimulatedOpenForTest(bool open) { applyOpenState(open); }

  private:
    void applyOpenState(bool nowOpen);
    void snapshot();
    std::unique_ptr<EmbeddedEditor> embedded_;
    std::atomic<bool> open_{false};
};

} // namespace nota::pluginhost::detail
