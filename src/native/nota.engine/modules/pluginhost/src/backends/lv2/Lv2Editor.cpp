// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/lv2/Lv2Editor.h"

#include "backends/lv2/Lv2EditorView.h"
#include "backends/lv2/Lv2PluginInstance.h"
#include "backends/lv2/Lv2Urids.h"

#include <lv2/atom/atom.h>
#include <lv2/data-access/data-access.h>
#include <lv2/instance-access/instance-access.h>
#include <lv2/options/options.h>

#include <algorithm>
#include <cmath>
#include <cstring>
#include <limits>
#include <utility>

namespace nota::pluginhost::detail::lv2 {
namespace {

std::string filePath(const LilvNode* node) {
    if (!node) return {};
    char* path = lilv_file_uri_parse(lilv_node_as_uri(node), nullptr);
    std::string out = path ? path : "";
    lilv_free(path);
    return out;
}

// A UI that needs more than this would open as an empty window, so the parameter view serves instead.
bool uiSupported(LilvWorld* world, const LilvNode* ui) {
    static constexpr std::string_view known[] = {LV2_URID__map, LV2_URID__unmap, LV2_OPTIONS__options, LV2_UI__parent,
        LV2_UI__resize, LV2_UI__idleInterface, LV2_UI__fixedSize, LV2_UI__noUserResize, LV2_INSTANCE_ACCESS_URI,
        LV2_DATA_ACCESS_URI};
    lilv_world_load_resource(world, ui);
    const auto requires_ = lv2model::uri(world, LV2_CORE__requiredFeature);
    const lv2model::Nodes features(lilv_world_find_nodes(world, ui, requires_.get(), nullptr));
    LILV_FOREACH(nodes, i, features.get()) {
        const char* text = lilv_node_as_uri(lilv_nodes_get(features.get(), i));
        if (!text || std::find(std::begin(known), std::end(known), text) == std::end(known)) return false;
    }
    return true;
}

} // namespace

void Lv2Editor::discover(LilvWorld* world, const LilvPlugin* plugin) {
    const auto native = lv2model::uri(world, nativeUiClass());
    LilvUIs* uis = lilv_plugin_get_uis(plugin);
    LILV_FOREACH(uis, i, uis) {
        const LilvUI* ui = lilv_uis_get(uis, i);
        if (!lilv_ui_is_a(ui, native.get()) || !uiSupported(world, lilv_ui_get_uri(ui))) continue;
        plugin_ = lilv_node_as_uri(lilv_plugin_get_uri(plugin));
        uri_ = lilv_node_as_uri(lilv_ui_get_uri(ui));
        bundle_ = filePath(lilv_ui_get_bundle_uri(ui));
        binary_ = filePath(lilv_ui_get_binary_uri(ui));
        break;
    }
    lilv_uis_free(uis);
}

bool Lv2Editor::open(void* parent, IHostedPluginInstance::EditorResizeCallback onResize) {
    if (!available() || !parent || !owner_.dspHandle()) return false;
    close();
    parent_ = parent;
    std::string error;
    if (!module_.open(binary_, false, error)) return false;
    const auto entry = reinterpret_cast<LV2UI_DescriptorFunction>(module_.symbol("lv2ui_descriptor"));
    for (uint32_t i = 0; entry; ++i) {
        const LV2UI_Descriptor* d = entry(i);
        if (!d) break;
        if (d->URI && uri_ == d->URI) {
            descriptor_ = d;
            break;
        }
    }
    if (!descriptor_ || !descriptor_->instantiate) {
        module_.close();
        return false;
    }

    auto& u = Urids::instance();
    onResize_ = std::move(onResize);
    resize_ = {this, [](LV2UI_Feature_Handle h, int w, int ht) {
                   auto& self = *static_cast<Lv2Editor*>(h);
                   if (w <= 0 || ht <= 0) return 1;
                   self.width_ = w;
                   self.height_ = ht;
                   if (self.onResize_) self.onResize_(w, ht);
                   return 0;
               }};
    dataAccess_ = {owner_.dspExtensionData()};
    const LV2_Feature features[] = {{LV2_URID__map, &u.mapFeature}, {LV2_URID__unmap, &u.unmapFeature},
        {LV2_UI__parent, parent}, {LV2_UI__resize, &resize_}, {LV2_UI__idleInterface, nullptr},
        {LV2_OPTIONS__options, owner_.options()}, {LV2_INSTANCE_ACCESS_URI, owner_.dspHandle()},
        {LV2_DATA_ACCESS_URI, &dataAccess_}};
    const LV2_Feature* list[] = {&features[0], &features[1], &features[2], &features[3], &features[4], &features[5],
        &features[6], &features[7], nullptr};

    LV2UI_Widget widget = nullptr;
    handle_ = descriptor_->instantiate(
        descriptor_, plugin_.c_str(), bundle_.c_str(),
        [](LV2UI_Controller controller, uint32_t port, uint32_t length, uint32_t protocol, const void* buffer) {
            static_cast<Lv2Editor*>(controller)->write(port, length, protocol, buffer);
        },
        this, &widget, list);
    if (!handle_) {
        descriptor_ = nullptr;
        onResize_ = nullptr;
        module_.close();
        return false;
    }
    idle_ = descriptor_->extension_data
                ? static_cast<const LV2UI_Idle_Interface*>(descriptor_->extension_data(LV2_UI__idleInterface))
                : nullptr;
    adopted_ = widget && attachWidget(parent, widget) ? widget : nullptr;
    // Take the widget's size when the UI did not ask for one.
    if ((!width_ || !height_) && widget) {
        int w = 0, h = 0;
        if (widgetSize(widget, w, h) && w > 0 && h > 0) {
            width_ = w;
            height_ = h;
        }
    }
    sent_.assign(owner_.portCount(), std::numeric_limits<float>::quiet_NaN());
    open_.store(true, std::memory_order_release);
    idle();
    return true;
}

bool Lv2Editor::suspend() {
    if (!isOpen()) return false;
    auto resized = std::move(onResize_);
    close();
    onResize_ = std::move(resized);
    return true;
}

void Lv2Editor::resume() {
    auto resized = std::move(onResize_);
    open(parent_, std::move(resized));
}

void Lv2Editor::close() {
    open_.store(false, std::memory_order_release);
    if (adopted_) detachWidget(adopted_);
    adopted_ = nullptr;
    if (handle_ && descriptor_ && descriptor_->cleanup) descriptor_->cleanup(handle_);
    handle_ = nullptr;
    descriptor_ = nullptr;
    idle_ = nullptr;
    onResize_ = nullptr;
    width_ = height_ = 0;
    Message discard;
    while (toEditor_.pop(discard)) {}
    module_.close();
}

bool Lv2Editor::size(int32_t& width, int32_t& height) const {
    if (width_ <= 0 || height_ <= 0) return false;
    width = width_;
    height = height_;
    return true;
}

void Lv2Editor::write(uint32_t port, uint32_t length, uint32_t protocol, const void* buffer) {
    if (!buffer) return;
    if (protocol == 0 && length == sizeof(float)) {
        const auto index = owner_.paramOfPort(port);
        float plain = 0.0f;
        std::memcpy(&plain, buffer, sizeof plain);
        if (index < 0 || !std::isfinite(plain)) return;
        if (port < sent_.size()) sent_[port] = plain; // do not echo it back
        owner_.paramEditFromEditor(index, owner_.normalizedFromPlain(index, plain));
    } else if (protocol == Urids::instance().map(LV2_ATOM__eventTransfer)) {
        Message message;
        if (message.assign(port, buffer, length)) toPlugin_.push(message);
    }
}

void Lv2Editor::idle() {
    if (!handle_) return;
    if (descriptor_->port_event) {
        for (uint32_t port = 0; port < sent_.size(); ++port) {
            float value = 0.0f;
            if (!owner_.controlValue(port, value) || value == sent_[port]) continue;
            sent_[port] = value;
            descriptor_->port_event(handle_, port, sizeof value, 0, &value);
        }
        const auto transfer = Urids::instance().map(LV2_ATOM__eventTransfer);
        Message message;
        while (toEditor_.pop(message))
            descriptor_->port_event(handle_, message.port, message.size, transfer, message.data.data());
    }
    if (idle_ && idle_->idle) idle_->idle(handle_);
}

} // namespace nota::pluginhost::detail::lv2
