// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "Lv2/Lv2Model.h"
#include "backends/lv2/Lv2Messages.h"
#include "nota/core/DynamicModule.h"
#include "nota/pluginhost/IHostedPluginInstance.h"

#include <lv2/data-access/data-access.h>
#include <lv2/ui/ui.h>

#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::pluginhost::detail::lv2 {

class Lv2PluginInstance;

/// The plug-in's own native UI (X11, Win32 or Cocoa), embedded in a window Nota owns. UI thread only.
class Lv2Editor {
  public:
    explicit Lv2Editor(Lv2PluginInstance& owner) : owner_(owner) {}
    ~Lv2Editor() { close(); }
    Lv2Editor(const Lv2Editor&) = delete;
    Lv2Editor& operator=(const Lv2Editor&) = delete;

    void discover(LilvWorld* world, const LilvPlugin* plugin);
    bool available() const noexcept { return !binary_.empty(); }
    bool open(void* parent, IHostedPluginInstance::EditorResizeCallback onResize);
    void close();
    /// Closes an open editor, remembering where it was; resume() reopens it there.
    bool suspend();
    void resume();
    void idle();
    bool size(int32_t& width, int32_t& height) const;

    bool isOpen() const noexcept { return open_.load(std::memory_order_acquire); }
    MessageQueue& toPlugin() noexcept { return toPlugin_; }
    MessageQueue& toEditor() noexcept { return toEditor_; }

  private:
    void write(uint32_t port, uint32_t length, uint32_t protocol, const void* buffer);

    Lv2PluginInstance& owner_;
    std::string plugin_, uri_, bundle_, binary_;
    core::DynamicModule module_;
    const LV2UI_Descriptor* descriptor_ = nullptr;
    const LV2UI_Idle_Interface* idle_ = nullptr;
    LV2UI_Handle handle_ = nullptr;
    LV2UI_Resize resize_{};
    LV2_Extension_Data_Feature dataAccess_{};
    void* parent_ = nullptr;
    void* adopted_ = nullptr; // a widget the host itself put into parent_
    IHostedPluginInstance::EditorResizeCallback onResize_;
    int32_t width_ = 0, height_ = 0;
    std::vector<float> sent_;
    std::atomic<bool> open_{false};
    MessageQueue toPlugin_, toEditor_;
};

} // namespace nota::pluginhost::detail::lv2
