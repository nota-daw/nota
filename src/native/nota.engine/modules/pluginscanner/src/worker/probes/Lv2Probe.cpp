// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "worker/Probes.h"
#include "nota/plugins/PluginDescriptor.h"
#include <cstdint>
#include <string>
#include <vector>
#include "Lv2Model.h"
#include <lilv/lilv.h>
#include <utility>

namespace nota::pluginscanner::worker {
namespace {
std::string textOf(LilvNode* owned) {
    const lv2model::Node node(owned);
    const char* text = node ? lilv_node_as_string(node.get()) : nullptr;
    return text ? text : "";
}

bool describe(LilvWorld* world, const LilvPlugin* plugin, plugins::PluginDescriptor& out) {
    lv2model::Ports ports;
    bool instrument = false;
    if (!lv2model::hostable(world, plugin, ports, instrument)) return false;
    const char* id = lilv_node_as_uri(lilv_plugin_get_uri(plugin));
    const std::string name = textOf(lilv_plugin_get_name(plugin));
    if (!id || !*id || name.empty()) return false;
    out.identifier = std::string(lv2model::kIdentifierPrefix) + id;
    out.name = out.descriptiveName = name;
    out.manufacturerName = textOf(lilv_plugin_get_author_name(plugin));
    out.format = plugins::PluginFormatKind::Lv2;
    out.formatName = "LV2";
    out.isInstrument = instrument;
    out.category = instrument ? "Instrument|Synth" : "Fx";
    out.numInputChannels = static_cast<int32_t>(ports.audioIns);
    out.numOutputChannels = static_cast<int32_t>(ports.audioOuts);
    return true;
}

} // namespace
bool probeLv2(const std::string& path, std::vector<plugins::PluginDescriptor>& found) {
    const auto world = lv2model::loadBundle(path);
    if (!world) return false;
    const LilvPlugins* plugins = lilv_world_get_all_plugins(world.get());
    const bool shared = lilv_plugins_size(plugins) > 1;
    LILV_FOREACH(plugins, i, plugins) {
        plugins::PluginDescriptor d;
        if (!describe(world.get(), lilv_plugins_get(plugins, i), d)) continue;
        d.fileOrIdentifier = path;
        d.hasSharedContainer = shared;
        found.push_back(std::move(d));
    }
    return true;
}
} // namespace nota::pluginscanner::worker
