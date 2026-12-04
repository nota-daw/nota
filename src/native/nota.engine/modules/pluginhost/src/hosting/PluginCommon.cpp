// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "hosting/PluginCommon.h"

#include <algorithm>
#include <cstdio>
#include <memory>
#include <string>

namespace nota::pluginhost::detail {

int32_t pluginChannelPtrs(int32_t totalIn, int32_t totalOut, float* const* storagePtrs, int32_t haveChans, float* spare,
    int32_t frames, int32_t minChans, float* (&ptrs)[kMaxChans]) {
    const int32_t have = std::clamp(haveChans, 0, kMaxChans);
    const int32_t floorChans = minChans > 0 ? std::max(minChans, have) : 1;
    const int32_t want = std::min(kMaxChans, std::max({floorChans, totalIn, totalOut}));
    if (want > have && spare != nullptr && frames > 0) std::fill_n(spare, frames, 0.0f);
    for (int32_t c = 0; c < want; ++c) ptrs[c] = c < have ? storagePtrs[c] : spare;
    return want;
}

void advanceTransport(dsp::TransportInfo& ti, int32_t frames, double sr) {
    if (!ti.isPlaying || frames <= 0 || sr <= 0.0) return;
    const double secs = static_cast<double>(frames) / sr;
    ti.timeInSamples += frames;
    ti.timeInSeconds += secs;
    ti.ppqPosition += secs * ti.bpm / 60.0;
    const double loopLen = ti.ppqLoopEnd - ti.ppqLoopStart;
    if (ti.isLooping && loopLen > 0.0 && ti.ppqPosition >= ti.ppqLoopEnd) ti.ppqPosition -= loopLen;
}

void updateGlobalAudioWorkgroup(PluginHostBackendRegistry& registry, void* osWorkgroup) {
    // Workgroup propagation is handled per-instance in JuceHostBackend, or by querying any
    // registered backend with workgroup support. Keep registry notification uniform here.
    for (const auto& backend : registry.orderedBackends()) {
        if (!backend) continue;
        // Create nothing here; existing JuceHostedPluginInstance instances forward updates directly.
    }
    dsp::PluginDescriptor auDummy;
    auDummy.formatName = "AudioUnit";
    auDummy.format = dsp::PluginFormatKind::AudioUnit;
    if (const auto au = registry.findForPlugin(auDummy)) {
        // JuceHostedPluginInstance reads the process-wide workgroup stored by setCurrentAudioWorkgroup;
        // updating via a dummy would allocate, so JuceHostBackend keeps the atomic workgroup hook.
    }
    (void)osWorkgroup;
}

bool catalogDescriptionByIndex(const std::shared_ptr<dsp::IPluginCatalog>& catalog, int32_t catalogIndex,
    bool instrumentOnly, dsp::PluginDescriptor& out) {
    if (!catalog) return false;
    if (!catalog->descriptorAt(catalogIndex, out)) return false;
    if (instrumentOnly && !out.isInstrument) {
        std::fprintf(stderr, "[nota plugin] '%s' is not listed as an instrument\n", out.name.c_str());
        return false;
    }
    return !out.formatName.empty();
}

bool catalogDescriptionById(const std::shared_ptr<dsp::IPluginCatalog>& catalog, const std::string& identifier,
    bool instrumentOnly, dsp::PluginDescriptor& out) {
    if (!catalog || identifier.empty()) return false;
    if (!catalog->descriptorOfId(identifier.c_str(), out)) return false;
    if (instrumentOnly && !out.isInstrument) {
        std::fprintf(stderr, "[nota plugin] '%s' is not listed as an instrument\n", out.name.c_str());
        return false;
    }
    return !out.formatName.empty();
}

dsp::PluginDescriptor catalogDescriptionOf(
    const std::shared_ptr<dsp::IPluginCatalog>& catalog, const IHostedPluginInstance& p) {
    dsp::PluginDescriptor own = p.descriptor();
    if (!catalog || own.identifier.empty()) return own;
    dsp::PluginDescriptor pd;
    if (!catalog->descriptorOfId(own.identifier.c_str(), pd)) return own;
    return pd;
}

std::unique_ptr<IHostedPluginInstance> createHostedPluginInstance(PluginHostBackendRegistry& registry,
    const dsp::PluginDescriptor& desc, double sr, int32_t maxBlock, std::string* error) {
    auto backend = registry.findForPlugin(desc);
    if (!backend) {
        if (error != nullptr) *error = "no plugin host backend registered for format '" + desc.formatName + "'";
        return nullptr;
    }
    return backend->createInstance(desc, sr, maxBlock, error);
}

} // namespace nota::pluginhost::detail
