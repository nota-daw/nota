// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// DeviceOps — sidechain sub-sources/keys, editor state/sleep, PDC latency, and self-test.

#include "automation/AutomationOps.h"
#include "core/EnginePrelude.h"
#include "core/EngineRuntime.h"
#include "tracks/TrackOps.h"
#include "devices/DeviceOps.h"
#include "devices/RackOps.h"
#include "model/Graph.h"
#include "model/Track.h"
#include "nota/devices/racks/RackCore.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "render/HybridBufferController.h"
#include "render/RenderTypes.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <limits>
#include <type_traits>
#include <cstdint>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::detail {

// ---- Sidechain sub-sources (specs/050) -------------------------------------------------

int32_t DeviceOps::trackPartCount(int32_t trackId) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t && t->instrument ? t->instrument->partCount() : 0;
}

std::string DeviceOps::trackPartName(int32_t trackId, int32_t index) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || !t->instrument || index < 0 || index >= t->instrument->partCount()) return {};
    return t->instrument->partName(index);
}

int32_t DeviceOps::partIndexOf(int32_t sourceTrackId, uint64_t part) const {
    if (part == 0) return -1;
    auto t = rt_.findTrackAuthoring(sourceTrackId);
    const int32_t i = t && t->instrument ? t->instrument->partIndex(part) : -1;
    return i >= 0 ? i : -2;
}

bool DeviceOps::partIdAt(int32_t sourceTrackId, int32_t index, uint64_t* part) const {
    if (index == -1) {
        *part = 0;
        return true;
    }
    auto t = rt_.findTrackAuthoring(sourceTrackId);
    if (!t || !t->instrument || index < 0 || index >= t->instrument->partCount()) return false;
    *part = t->instrument->partId(index);
    return *part != 0;
}

void DeviceOps::setDeviceSidechainSource(int32_t trackId, int32_t deviceIndex, int32_t sourceTrackId) {
    if (auto* d = deviceAt(trackId, deviceIndex)) {
        auto key = rt_.sidechainSettings(*rt_.authoring_, *d);
        key.source = sourceTrackId;
        key.part = 0;
        rt_.setSidechainSettings(d, nullptr, key, false);
    }
}

int32_t DeviceOps::deviceSidechainSource(int32_t trackId, int32_t deviceIndex) const {
    auto* d = deviceAt(trackId, deviceIndex);
    return d ? rt_.sidechainSettings(*rt_.authoring_, *d).source : -1;
}

bool DeviceOps::deviceAcceptsSidechain(int32_t trackId, int32_t deviceIndex) const {
    auto* d = deviceAt(trackId, deviceIndex);
    return d ? d->acceptsSidechain() : false;
}

void DeviceOps::setDeviceSidechainGain(int32_t trackId, int32_t deviceIndex, float db) {
    if (auto* d = deviceAt(trackId, deviceIndex)) {
        auto key = rt_.sidechainSettings(*rt_.authoring_, *d);
        key.gain = db;
        rt_.setSidechainSettings(d, nullptr, key, false);
    }
}
float DeviceOps::deviceSidechainGain(int32_t trackId, int32_t deviceIndex) const {
    auto* d = deviceAt(trackId, deviceIndex);
    return d ? rt_.sidechainSettings(*rt_.authoring_, *d).gain : 0.0f;
}
void DeviceOps::setDeviceSidechainMix(int32_t trackId, int32_t deviceIndex, float mix) {
    if (auto* d = deviceAt(trackId, deviceIndex)) {
        auto key = rt_.sidechainSettings(*rt_.authoring_, *d);
        key.mix = std::clamp(mix, 0.0f, 1.0f);
        rt_.setSidechainSettings(d, nullptr, key, false);
    }
}
float DeviceOps::deviceSidechainMix(int32_t trackId, int32_t deviceIndex) const {
    auto* d = deviceAt(trackId, deviceIndex);
    return d ? rt_.sidechainSettings(*rt_.authoring_, *d).mix : 1.0f;
}
void DeviceOps::setDeviceSidechainTapPre(int32_t trackId, int32_t deviceIndex, int32_t pre) {
    if (auto* d = deviceAt(trackId, deviceIndex)) {
        auto key = rt_.sidechainSettings(*rt_.authoring_, *d);
        key.pre = pre ? 1 : 0;
        rt_.setSidechainSettings(d, nullptr, key, false);
    }
}
int32_t DeviceOps::deviceSidechainTapPre(int32_t trackId, int32_t deviceIndex) const {
    auto* d = deviceAt(trackId, deviceIndex);
    return d ? rt_.sidechainSettings(*rt_.authoring_, *d).pre : 0;
}

// Instrument sidechain ("React", Nota Flux): route a listening instrument to a source track.
void DeviceOps::setInstrumentSidechainSource(int32_t trackId, int32_t sourceTrackId) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (t && t->instrument) {
        auto key = rt_.sidechainSettings(*rt_.authoring_, *t->instrument);
        key.source = sourceTrackId;
        key.part = 0;
        rt_.setSidechainSettings(nullptr, t->instrument.get(), key, false);
    }
}
int32_t DeviceOps::instrumentSidechainSource(int32_t trackId) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t && t->instrument ? rt_.sidechainSettings(*rt_.authoring_, *t->instrument).source : -1;
}
bool DeviceOps::instrumentAcceptsSidechain(int32_t trackId) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t && t->instrument ? t->instrument->acceptsSidechain() : false;
}

// Assign a route-bus slot to each distinct sidechain source track referenced by a
// device or a listening instrument. Message thread; scans the authoring graph (device /
// instrument pointers are stable across snapshots, so the table the audio thread reads
// stays valid).
void DeviceOps::recomputeRouting() {
    if (rt_.authoring_) rt_.publishRaw(std::make_shared<Graph>(*rt_.authoring_));
}

// Set a key, then keep it only if it got a route and took none from another listener: a full
// pool leaves the previous key in place. Routes are claimed in track and chain order, so a new
// source on an early device could otherwise push out a later device's. Re-deriving the table
// (rather than counting free slots) lets a consumer move to another source while the pool is
// full when it was its old source's only listener.
template <typename Consumer> int32_t DeviceOps::applySidechainKey(Consumer& c, int32_t src, uint64_t part, bool) {
    auto settings = rt_.sidechainSettings(*rt_.authoring_, c);
    settings.source = src;
    settings.part = part;
    if constexpr (std::is_same_v<Consumer, Device>) return rt_.setSidechainSettings(&c, nullptr, settings, false);
    else
        return rt_.setSidechainSettings(nullptr, &c, settings, false);
}

// Rack children (Engine_Rack.cpp) set their keys through the same check.
template int32_t DeviceOps::applySidechainKey<Device>(Device&, int32_t, uint64_t, bool);
template int32_t DeviceOps::applySidechainKey<Instrument>(Instrument&, int32_t, uint64_t, bool);

int32_t DeviceOps::setDeviceSidechainKey(int32_t trackId, int32_t deviceIndex, int32_t sourceTrackId, int32_t part) {
    auto* d = deviceAt(trackId, deviceIndex);
    if (!d) return -1;
    if (sourceTrackId < 0) {
        setDeviceSidechainSource(trackId, deviceIndex, -1);
        return 0;
    }
    // A MIDI key (Nota Auto Shift) follows the source track's notes; a pad has none of its own.
    if (part >= 0 && d->wantsMidiKey()) return -1;
    uint64_t id = 0;
    if (!rt_.findTrackAuthoring(sourceTrackId) || !partIdAt(sourceTrackId, part, &id)) return -1;
    return applySidechainKey(*d, sourceTrackId, id, trackId != kMasterTrackId);
}

bool DeviceOps::deviceSidechainKey(int32_t trackId, int32_t deviceIndex, int32_t* source, int32_t* part) const {
    auto* d = deviceAt(trackId, deviceIndex);
    if (!d) return false;
    const auto key = rt_.sidechainSettings(*rt_.authoring_, *d);
    const int32_t src = key.source;
    if (source) *source = src;
    if (part) *part = src < 0 ? -1 : partIndexOf(src, key.part);
    return true;
}

int32_t DeviceOps::setInstrumentSidechainKey(int32_t trackId, int32_t sourceTrackId, int32_t part) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || !t->instrument) return -1;
    if (sourceTrackId < 0) {
        setInstrumentSidechainSource(trackId, -1);
        return 0;
    }
    uint64_t id = 0;
    if (!rt_.findTrackAuthoring(sourceTrackId) || !partIdAt(sourceTrackId, part, &id)) return -1;
    return applySidechainKey(*t->instrument, sourceTrackId, id);
}

bool DeviceOps::instrumentSidechainKey(int32_t trackId, int32_t* source, int32_t* part) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || !t->instrument) return false;
    const auto key = rt_.sidechainSettings(*rt_.authoring_, *t->instrument);
    const int32_t src = key.source;
    if (source) *source = src;
    if (part) *part = src < 0 ? -1 : partIndexOf(src, key.part);
    return true;
}

int32_t DeviceOps::sidechainRoutesFree() const {
    return kMaxRoutes - (rt_.authoring_ ? rt_.authoring_->sidechainSlots.count : 0);
}

bool DeviceOps::sidechainRouteInUse(int32_t sourceTrackId, int32_t part) const {
    uint64_t id = 0;
    return partIdAt(sourceTrackId, part, &id) && rt_.routeSlotFor(sourceTrackId, id) >= 0;
}

void DeviceOps::openTrackEditor(int32_t trackId, int32_t deviceIndex) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return;
    rt_.editorsUsed_ = true;
    if (deviceIndex < 0) {
        if (t->instrument) t->instrument->openEditor();
    } else if (deviceIndex < static_cast<int32_t>(t->devices.size())) {
        if (t->devices[static_cast<size_t>(deviceIndex)]) t->devices[static_cast<size_t>(deviceIndex)]->openEditor();
    }
    if (rt_.hybrid_ && rt_.hybrid_->mode() == HybridBufferMode::Auto) rt_.hybrid_->invalidate(true);
}

Device* DeviceOps::editorDevice(int32_t trackId, int32_t deviceIndex) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    if (!t || deviceIndex < 0 || deviceIndex >= static_cast<int32_t>(t->devices.size())) return nullptr;
    return t->devices[static_cast<size_t>(deviceIndex)].get();
}

bool DeviceOps::attachTrackEditor(
    int32_t trackId, int32_t deviceIndex, void* parentWindow, int32_t& width, int32_t& height) {
    auto* d = editorDevice(trackId, deviceIndex);
    const bool attached = d != nullptr && d->attachEditor(parentWindow, width, height);
    rt_.editorsUsed_ |= attached;
    if (attached && rt_.hybrid_ && rt_.hybrid_->mode() == HybridBufferMode::Auto) rt_.hybrid_->invalidate(true);
    return attached;
}

void DeviceOps::closeTrackEditor(int32_t trackId, int32_t deviceIndex) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return;
    if (deviceIndex < 0) {
        if (t->instrument) t->instrument->closeEditor();
    } else if (deviceIndex < static_cast<int32_t>(t->devices.size())) {
        if (t->devices[static_cast<size_t>(deviceIndex)]) t->devices[static_cast<size_t>(deviceIndex)]->closeEditor();
    }
    if (rt_.hybrid_ && rt_.hybrid_->mode() == HybridBufferMode::Auto) rt_.hybrid_->invalidate(true);
}

bool DeviceOps::trackEditorOpen(int32_t trackId, int32_t deviceIndex) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return false;
    if (deviceIndex < 0) return t->instrument && t->instrument->editorOpen();
    if (deviceIndex < static_cast<int32_t>(t->devices.size()) && t->devices[static_cast<size_t>(deviceIndex)])
        return t->devices[static_cast<size_t>(deviceIndex)]->editorOpen();
    return false;
}

EditorPreview DeviceOps::trackEditorPreview(int32_t trackId, int32_t deviceIndex) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return {};
    if (deviceIndex < 0) return t->instrument ? t->instrument->editorPreview : EditorPreview{};
    if (deviceIndex < static_cast<int32_t>(t->devices.size()) && t->devices[static_cast<size_t>(deviceIndex)])
        return t->devices[static_cast<size_t>(deviceIndex)]->editorPreview();
    return {};
}

bool DeviceOps::setTrackEditorPreview(int32_t trackId, int32_t deviceIndex, EditorPreview p) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return false;
    if (deviceIndex < 0) {
        if (!t->instrument) return false;
        t->instrument->editorPreview = std::move(p);
        return true;
    }
    if (deviceIndex >= static_cast<int32_t>(t->devices.size()) || !t->devices[static_cast<size_t>(deviceIndex)])
        return false;
    t->devices[static_cast<size_t>(deviceIndex)]->setEditorPreview(std::move(p));
    return true;
}

int32_t DeviceOps::getPluginState(
    int32_t trackId, int32_t deviceIndex, uint8_t* out, int32_t cap, bool includeEditorPreviews) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return 0;
    std::vector<uint8_t> v;
    if (deviceIndex < 0) {
        if (t->instrument && !t->instrument->tryGetState(v, includeEditorPreviews)) return -1;
    } else if (deviceIndex < static_cast<int32_t>(t->devices.size())) {
        const auto& device = t->devices[static_cast<size_t>(deviceIndex)];
        if (device && !device->tryGetState(v, includeEditorPreviews)) return -1;
    }
    if (out && cap >= static_cast<int32_t>(v.size())) std::copy(v.begin(), v.end(), out);
    return static_cast<int32_t>(v.size());
}

bool DeviceOps::setPluginState(int32_t trackId, int32_t deviceIndex, const uint8_t* data, int32_t size) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return false;
    if (deviceIndex < 0) {
        if (!t->instrument) return false;
        rt_.racks().restoreState(*t->instrument, data, size);
        return true;
    }
    if (deviceIndex < static_cast<int32_t>(t->devices.size()) && t->devices[static_cast<size_t>(deviceIndex)]) {
        rt_.racks().restoreState(*t->devices[static_cast<size_t>(deviceIndex)], data, size);
        return true;
    }
    return false;
}

void DeviceOps::setTrackDeviceBypassed(int32_t trackId, int32_t deviceIndex, bool bypassed) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return;
    auto setBypass = [&](const auto& device) {
        if (!device || device->bypassed() == bypassed) return;
        auto edit = [&]() noexcept { device->setBypassed(bypassed); };
        if (rt_.hybrid_) rt_.hybrid_->editWhileFenced(edit);
        else
            edit();
        // A disabled delay stops collecting samples. Do not replay its old history on re-enable.
        if (device->latencySamples() > 0) recomputePdc(true);
    };
    if (deviceIndex == -1) setBypass(t->instrument);
    else if (deviceIndex >= 0 && deviceIndex < static_cast<int32_t>(t->devices.size()))
        setBypass(t->devices[static_cast<size_t>(deviceIndex)]);
}

bool DeviceOps::trackDeviceBypassed(int32_t trackId, int32_t deviceIndex) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return false;
    if (deviceIndex == -1) return t->instrument && t->instrument->bypassed();
    if (deviceIndex < 0 || deviceIndex >= static_cast<int32_t>(t->devices.size())) return false;
    return t->devices[static_cast<size_t>(deviceIndex)] && t->devices[static_cast<size_t>(deviceIndex)]->bypassed();
}

bool DeviceOps::setPluginSleepMode(int32_t trackId, int32_t deviceIndex, int32_t mode) {
    if (mode != static_cast<int32_t>(PluginSleepMode::Auto) && mode != static_cast<int32_t>(PluginSleepMode::Never))
        return false;
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return false;
    const auto policy = static_cast<dsp::PluginSleepMode>(mode);
    if (deviceIndex == -1) {
        if (!t->instrument) return false;
        t->instrument->setSleepMode(policy);
        return true;
    }
    if (deviceIndex < 0 || deviceIndex >= static_cast<int32_t>(t->devices.size()) ||
        !t->devices[static_cast<size_t>(deviceIndex)])
        return false;
    t->devices[static_cast<size_t>(deviceIndex)]->setSleepMode(policy);
    return true;
}

int32_t DeviceOps::pluginSleepMode(int32_t trackId, int32_t deviceIndex) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return static_cast<int32_t>(PluginSleepMode::Auto);
    if (deviceIndex == -1)
        return t->instrument ? static_cast<int32_t>(t->instrument->sleepMode())
                             : static_cast<int32_t>(PluginSleepMode::Auto);
    if (deviceIndex < 0 || deviceIndex >= static_cast<int32_t>(t->devices.size()) ||
        !t->devices[static_cast<size_t>(deviceIndex)])
        return static_cast<int32_t>(PluginSleepMode::Auto);
    return static_cast<int32_t>(t->devices[static_cast<size_t>(deviceIndex)]->sleepMode());
}

void DeviceOps::setTrackDeviceFolded(int32_t trackId, int32_t deviceIndex, bool folded) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return;
    if (deviceIndex < 0) {
        if (t->instrument) t->instrument->folded = folded;
        return;
    }
    if (deviceIndex < static_cast<int32_t>(t->devices.size()) && t->devices[static_cast<size_t>(deviceIndex)])
        t->devices[static_cast<size_t>(deviceIndex)]->setFolded(folded);
}

bool DeviceOps::trackDeviceFolded(int32_t trackId, int32_t deviceIndex) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return false;
    if (deviceIndex < 0) return t->instrument && t->instrument->folded;
    return deviceIndex < static_cast<int32_t>(t->devices.size()) && t->devices[static_cast<size_t>(deviceIndex)] &&
           t->devices[static_cast<size_t>(deviceIndex)]->folded();
}

// --- plugin delay compensation (M3-7) --------------------------------------

int32_t DeviceOps::trackLatency(const Track& t) const {
    if (t.off) return 0; // specs/153: nothing on it runs, so nothing waits for it
    if (t.frozen() && t.frozenBuf && t.frozenRoutingLatency >= 0) {
        const double sr = rt_.transport_.sampleRate();
        const double ratio = sr > 0 && t.frozenLatencyRate > 0 ? sr / t.frozenLatencyRate : 1.0;
        return static_cast<int32_t>(std::clamp(
            std::round(t.frozenRoutingLatency * ratio), 0.0, static_cast<double>(std::numeric_limits<int32_t>::max())));
    }
    int32_t lat = t.instrument && !t.instrument->bypassed() ? t.instrument->latencySamples() : 0;
    for (const auto& d : t.devices)
        if (d && !d->bypassed()) lat += d->latencySamples();
    return lat;
}

int32_t DeviceOps::trackLatencySamples(int32_t trackId) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t ? trackLatency(*t) : 0;
}

// Delay every track by (maxLatency - itsOwnLatency) so all outputs stay aligned.
void DeviceOps::recomputePdc(bool resetChangedDelays) {
    if (rt_.authoring_->mainAudio || rt_.needsMainAudioPlan(*rt_.authoring_)) {
        auto g = std::make_shared<Graph>(*rt_.authoring_);
        rt_.prepareMainAudio(*g);
        if (g->mainAudio != rt_.authoring_->mainAudio) rt_.publishRaw(std::move(g));
        return;
    }
    const size_t n = rt_.authoring_->tracks.size();
    if (n == 0) return;
    if (n == 1 && !resetChangedDelays) {
        const auto& t = rt_.authoring_->tracks[0];
        if (t && t->pdc && t->pdc->delay() != 0) t->pdc->setDelay(0, false);
        return;
    }
    std::array<int32_t, 512> stackLat{};
    std::vector<int32_t> heapLat;
    int32_t* lats = n <= stackLat.size() ? stackLat.data() : (heapLat.resize(n), heapLat.data());
    int32_t maxLat = 0;
    for (size_t i = 0; i < n; ++i) {
        const auto& t = rt_.authoring_->tracks[i];
        const int32_t lat = t ? trackLatency(*t) : 0;
        lats[i] = lat;
        if (lat > maxLat) maxLat = lat;
    }
    for (size_t i = 0; i < n; ++i) {
        const auto& t = rt_.authoring_->tracks[i];
        if (t && t->pdc) {
            const int32_t target = maxLat - lats[i];
            if (resetChangedDelays || t->pdc->delay() != target) t->pdc->setDelay(target, resetChangedDelays);
        }
    }
}

int32_t DeviceOps::pluginEditorSleepSelftest(int32_t catalogIndex, const std::shared_ptr<dsp::IPluginHost>& host) {
    if (catalogIndex < 0) return 1;
    constexpr int32_t kBlock = 128;
    constexpr double kSr = 48000.0;
    std::vector<float> buf(static_cast<size_t>(kBlock) * 2, 0.0f);

    auto initWorkGain = [](EngineRuntime& eng, int32_t tid, int32_t dev) {
        const int32_t pc = eng.automation().pluginParamCount(tid, dev);
        for (int32_t i = 0; i < pc; ++i) {
            const std::string nm = eng.automation().pluginParamName(tid, dev, i);
            if (nm == "Work" || nm == "Gain") eng.automation().pluginParamSet(tid, dev, i, 1.0f);
        }
    };
    auto maxAbsAndSig = [](const std::vector<float>& b, double& outSig) {
        float pk = 0.0f;
        for (float v : b) pk = std::max(pk, std::fabs(v));
        outSig = static_cast<double>(b[0]) + 2.0 * static_cast<double>(b[2]);
        return pk;
    };

    // --- Test A: PluginInstrument (stopped past hangover), muted keep-alive, and Hybrid live bypass ---
    bool supportsInstrument = false;
    {
        auto ep = std::make_unique<EngineRuntime>(host);
        EngineRuntime& e = *ep;
        e.setRenderThreads(0);
        e.renderOffline(buf.data(), kBlock, kSr);
        const int32_t t = e.devices().addPluginInstrumentTrack(catalogIndex);
        if (t > 0) {
            supportsInstrument = true;
            if (e.devices().waitPluginLoads(60000) != 0) return 2;
            auto trk = e.findTrackAuthoring(t);
            if (!trk || !trk->instrument) return 2;
            initWorkGain(e, t, -1);
            e.devices().setPluginSleepMode(t, -1, static_cast<int32_t>(PluginSleepMode::Auto));

            for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
            if (!trk->instrument->isIdle()) return 3;
            e.renderOffline(buf.data(), kBlock);
            double sigSleep = 0.0;
            if (maxAbsAndSig(buf, sigSleep) != 0.0f) return 4;

            // Open editor: must wake immediately without mutating PluginSleepMode::Auto.
            trk->instrument->setEditorOpenForTest(true);
            if (!trk->instrument->editorOpen() || trk->instrument->isIdle() ||
                !trk->instrument->requiresActiveProcessing())
                return 5;
            if (e.devices().pluginSleepMode(t, -1) != static_cast<int32_t>(PluginSleepMode::Auto)) return 6;

            int32_t activeAdvances = 0;
            for (int i = 0; i < 160; ++i) {
                e.renderOffline(buf.data(), kBlock);
                double s = 0.0;
                if (maxAbsAndSig(buf, s) > 0.0f) ++activeAdvances;
            }
            if (trk->instrument->isIdle()) return 7;
            const std::string instName = trk->instrument->displayName() ? trk->instrument->displayName() : "";
            const bool isProbe = instName.find("Render Probe") != std::string::npos;
            if (isProbe && activeAdvances < 150) return 8;

            // Muted track with open editor continues processing without leaking audio to master.
            e.tracks().setTrackMute(t, true);
            for (int i = 0; i < 160; ++i) {
                e.renderOffline(buf.data(), kBlock);
                double s = 0.0;
                if (maxAbsAndSig(buf, s) != 0.0f) return 9;
            }
            if (trk->instrument->isIdle()) return 10;
            e.tracks().setTrackMute(t, false);
            e.renderOffline(buf.data(), kBlock);
            double sigAfterUnmute = 0.0;
            if (isProbe && maxAbsAndSig(buf, sigAfterUnmute) == 0.0f) return 11;

            // Closing editor leaves SleepMode::Auto intact and allows sleep again after hangover.
            trk->instrument->setEditorOpenForTest(false);
            if (e.devices().pluginSleepMode(t, -1) != static_cast<int32_t>(PluginSleepMode::Auto)) return 12;
            for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
            if (!trk->instrument->isIdle()) return 13;
            e.renderOffline(buf.data(), kBlock);
            if (maxAbsAndSig(buf, sigSleep) != 0.0f) return 14;
        }
    }

    if (supportsInstrument) {
        auto ehp = std::make_unique<EngineRuntime>(host);
        EngineRuntime& eh = *ehp;
        eh.setRenderThreads(2);
        eh.setHybridBufferingMode(HybridBufferMode::Auto);
        eh.renderOffline(buf.data(), kBlock, kSr);
        const int32_t th = eh.devices().addPluginInstrumentTrack(catalogIndex);
        if (th <= 0) return 15;
        if (eh.devices().waitPluginLoads(60000) != 0) return 15;
        auto trk = eh.findTrackAuthoring(th);
        eh.transportPlay();
        eh.renderDeviceBlock(buf.data(), kBlock);
        if (eh.hybridStats().anticipativeTracks < 1) return 16;

        trk->instrument->setEditorOpenForTest(true);
        if (eh.hybrid_) eh.hybrid_->invalidate(true);
        eh.renderDeviceBlock(buf.data(), kBlock);
        const auto hsOpen = eh.hybridStats();
        if (hsOpen.anticipativeTracks != 0 || hsOpen.liveTracks < 1) return 17;

        trk->instrument->setEditorOpenForTest(false);
        if (eh.hybrid_) eh.hybrid_->invalidate(true);
        eh.renderDeviceBlock(buf.data(), kBlock);
        if (eh.hybridStats().anticipativeTracks < 1) return 18;
        eh.transportStop();
    }

    // --- Test B: PluginEffect on stopped Audio track + Group bus ---
    {
        auto ep = std::make_unique<EngineRuntime>(host);
        EngineRuntime& e = *ep;
        e.setRenderThreads(0);
        e.renderOffline(buf.data(), kBlock, kSr);
        const int32_t grp = e.tracks().addGroupTrack();
        const int32_t audio = e.tracks().addAudioTrack();
        e.tracks().setTrackGroup(audio, grp);
        const int32_t fxAudio = e.devices().addTrackEffectPlugin(audio, catalogIndex);
        const int32_t fxGrp = e.devices().addTrackEffectPlugin(grp, catalogIndex);
        if (fxAudio < 0 || fxGrp < 0) return 19;
        if (e.devices().waitPluginLoads(60000) != 0) return 19;
        initWorkGain(e, audio, fxAudio);
        initWorkGain(e, grp, fxGrp);

        auto tAudio = e.findTrackAuthoring(audio);
        auto tGrp = e.findTrackAuthoring(grp);
        auto dAudio = tAudio->devices[static_cast<size_t>(fxAudio)];
        auto dGrp = tGrp->devices[static_cast<size_t>(fxGrp)];

        // Activate audio track with brief transport roll, then stop so tail & SilenceGate settle to sleep.
        e.transportPlay();
        for (int i = 0; i < 4; ++i) e.renderOffline(buf.data(), kBlock);
        e.transportStop();
        for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
        if (!dAudio->isIdle() || !dGrp->isIdle()) return 20;

        const std::string devName = dAudio->displayName() ? dAudio->displayName() : "";
        const bool isProbe = devName.find("Render Probe") != std::string::npos;

        // Stopped audio track with settled tailQuiet < 0 must wake immediately on editor open.
        dAudio->setEditorOpenForTest(true);
        int32_t audioAdvances = 0;
        for (int i = 0; i < 160; ++i) {
            e.renderOffline(buf.data(), kBlock);
            double s = 0.0;
            if (maxAbsAndSig(buf, s) > 0.0f) ++audioAdvances;
        }
        if (dAudio->isIdle()) return 21;
        if (isProbe && audioAdvances < 150) return 22;

        dAudio->setEditorOpenForTest(false);
        for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
        if (!dAudio->isIdle()) return 23;

        // Group bus keeps processing while child plugin editor is open.
        dGrp->setEditorOpenForTest(true);
        int32_t grpAdvances = 0;
        for (int i = 0; i < 160; ++i) {
            e.renderOffline(buf.data(), kBlock);
            double s = 0.0;
            if (maxAbsAndSig(buf, s) > 0.0f) ++grpAdvances;
        }
        if (dGrp->isIdle()) return 24;
        if (isProbe && grpAdvances < 150) return 25;

        dGrp->setEditorOpenForTest(false);
        for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
        if (!dGrp->isIdle()) return 26;
    }

    // --- Test C: RackDevice & InstrumentRack propagation ---
    {
        auto ep = std::make_unique<EngineRuntime>(host);
        EngineRuntime& e = *ep;
        e.setRenderThreads(0);
        e.renderOffline(buf.data(), kBlock, kSr);
        const int32_t trk = e.tracks().addAudioTrack();
        const int32_t rackIdx = e.devices().addTrackBuiltinDevice(trk, 5); // RackDevice
        if (rackIdx < 0) return 27;
        const int32_t ch = e.racks().addChain(trk, rackIdx, 0);
        const int32_t fxIdx = e.racks().addPluginChainDevice(trk, rackIdx, ch, catalogIndex);
        if (fxIdx < 0) return 28;
        if (e.devices().waitPluginLoads(60000) != 0) return 28;

        auto tAuth = e.findTrackAuthoring(trk);
        auto* rackDev = tAuth->devices[static_cast<size_t>(rackIdx)].get();
        auto* rackCore = rackDev ? rackDev->asRack() : nullptr;
        Device* childFx = rackCore ? rackCore->chainDeviceAt(ch, fxIdx) : nullptr;
        if (!childFx) return 29;

        e.transportPlay();
        for (int i = 0; i < 4; ++i) e.renderOffline(buf.data(), kBlock);
        e.transportStop();
        for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
        if (!rackDev->isIdle() || !childFx->isIdle()) return 30;

        childFx->setEditorOpenForTest(true);
        if (rackDev->isIdle() || !rackDev->requiresActiveProcessing() || childFx->isIdle()) return 31;
        for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
        if (rackDev->isIdle() || childFx->isIdle()) return 32;

        childFx->setEditorOpenForTest(false);
        for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
        if (!rackDev->isIdle() || !childFx->isIdle()) return 33;

        if (supportsInstrument) {
            const int32_t ir = e.racks().addInstrumentTrack();
            const int32_t pChain = e.racks().addPluginInstrumentChain(ir, -1, catalogIndex);
            if (pChain < 0) return 34;
            if (e.devices().waitPluginLoads(60000) != 0) return 34;
            auto irAuth = e.findTrackAuthoring(ir);
            auto* irCore = irAuth->instrument ? irAuth->instrument->asRack() : nullptr;
            Instrument* childInst = irCore ? irCore->chainInstrument(pChain) : nullptr;
            if (!childInst) return 35;

            for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
            if (!irAuth->instrument->isIdle() || !childInst->isIdle()) return 36;

            childInst->setEditorOpenForTest(true);
            if (irAuth->instrument->isIdle() || !irAuth->instrument->requiresActiveProcessing() || childInst->isIdle())
                return 37;
            for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
            if (irAuth->instrument->isIdle() || childInst->isIdle()) return 38;

            childInst->setEditorOpenForTest(false);
            for (int i = 0; i < 160; ++i) e.renderOffline(buf.data(), kBlock);
            if (!irAuth->instrument->isIdle() || !childInst->isIdle()) return 39;
        }
    }

    return 0;
}

} // namespace nota::detail
