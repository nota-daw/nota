// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// AutomationOps: what the Modular view edits and reads beyond a modulator's fields and a cable's
// route (specs/170): kind, shape, wavetable, curve, and where a target can go. Message thread.

#include "automation/AutomationOps.h"
#include "automation/CvCurve.h"
#include "automation/CvSum.h"
#include "automation/ModCycle.h"
#include "automation/ModFields.h"
#include "automation/ModShape.h"
#include "automation/Modulation.h"
#include "automation/ModulationInternal.h"
#include "core/EngineRuntime.h"
#include "model/Graph.h"
#include "model/Track.h"
#include "nota/devices/AuroraBanks.h"
#include "nota/engine/ModulationTypes.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <span>
#include <utility>
#include <vector>

namespace nota::detail {
namespace {

constexpr auto kOrder = std::memory_order_relaxed;
constexpr int32_t kWarp0 = static_cast<int32_t>(ModField::WarpAmount);

float share(float v, float fallback = 0.0f) {
    return std::isfinite(v) ? std::clamp(v, 0.0f, 1.0f) : fallback;
}

// Points in order from 0 to 1, each y within 0..1.
template <size_t N> void tidy(std::array<float, N>& x, std::array<float, N>& y, int32_t& count) {
    count = std::clamp(count, 0, static_cast<int32_t>(N));
    const auto n = static_cast<size_t>(count);
    float last = 0.0f;
    for (size_t i = 0; i < N; ++i) {
        if (i >= n) {
            x[i] = y[i] = 0.0f;
            continue;
        }
        x[i] = last = std::max(last, share(x[i]));
        y[i] = share(y[i]);
    }
    if (n < 2) {
        count = 2;
        x[0] = y[0] = 0.0f;
        x[1] = y[1] = 1.0f;
        return;
    }
    x[0] = 0.0f;
    x[n - 1] = 1.0f;
}

bool inputKind(ModulatorKind k) {
    return k == ModulatorKind::Math || k == ModulatorKind::Scope;
}

const CvLink* linkWith(const std::shared_ptr<Track>& t, uint64_t id) {
    if (t && id)
        for (const auto& l : t->cvLinks)
            if (l.identity == id) return &l;
    return nullptr;
}

int32_t countCables(const Graph& g) {
    size_t n = 0;
    for (const auto& t : g.allTracks())
        if (t) n += t->cvLinks.size();
    return static_cast<int32_t>(n);
}

} // namespace

int32_t AutomationOps::replaceModulator(int32_t trackId, int32_t modId, int32_t kind) {
    const auto old = rt_.findTrackAuthoring(trackId);
    const auto* before = old ? modulatorPtr(*old, modId) : nullptr;
    const auto next = static_cast<ModulatorKind>(kind);
    if (!before || kind < 0 || kind >= kModulatorKinds || inputKind(before->kind) || inputKind(next)) return -1;
    if (before->kind == next) return 0;
    const int32_t cables = countCables(*rt_.authoring_);
    auto track = rt_.cloneTrack(*old);
    Modulator& m = track->modulators.write()[static_cast<size_t>(before - old->modulators.data())];
    const bool carriesOn = m.cycles();
    m.kind = next;
    if (!carriesOn || !m.cycles()) m.state = std::make_shared<ModulatorState>();
    if (!carriesOn && m.cycles()) m.startAs(next);
    if (next == ModulatorKind::Random && m.get(ModField::Seed) == 0.0f) {
        const float rate = m.rateSyncBeats.load(kOrder);
        const int32_t sync = m.tempoSync.load(kOrder);
        m.startAs(next); // for the seed
        m.rateSyncBeats.store(rate, kOrder);
        m.tempoSync.store(sync, kOrder);
    }
    if (next == ModulatorKind::MidiToCv && m.waveform.load(kOrder) > 2) m.waveform.store(0, kOrder);
    const size_t lanes = track->automation.size();
    dropLanes(*track, [&](const TrackLane& l) {
        return !l.nested() && l.target == AutomationTarget::ModulatorParam && l.deviceIndex == modId &&
               !modulatorFieldRange(next, static_cast<ModField>(l.paramIndex));
    });
    const auto dropped = static_cast<int32_t>(lanes - track->automation.size());
    rt_.republishWithTrack(trackId, std::move(track));
    return dropped + cables - countCables(*rt_.authoring_);
}

bool AutomationOps::modulatorShape(int32_t trackId, int32_t modId, engine::ModulatorShape& out) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    const auto* m = t ? modulatorPtr(*t, modId) : nullptr;
    if (!m) return false;
    out = m->shapeData();
    for (int32_t i = 0; i < out.warpCount; ++i)
        out.amounts[static_cast<size_t>(i)] = m->get(static_cast<ModField>(kWarp0 + i));
    return true;
}

bool AutomationOps::setModulatorShape(
    int32_t trackId, int32_t modId, const engine::ModulatorShape& wanted, std::span<const int32_t> warpsFrom) {
    engine::ModulatorShape now;
    if (!modulatorShape(trackId, modId, now)) return false;
    auto shape = std::make_shared<engine::ModulatorShape>(wanted);
    tidy(shape->x, shape->y, shape->pointCount);
    shape->warpCount = std::clamp(shape->warpCount, 0, engine::kModWarps);
    const auto warps = static_cast<size_t>(shape->warpCount);
    std::array<int32_t, engine::kModWarps> placeOf;
    placeOf.fill(-1);
    bool moved = shape->warpCount != now.warpCount;
    for (size_t i = 0; i < shape->warps.size(); ++i) {
        if (i >= warps) {
            shape->warps[i] = 0;
            shape->amounts[i] = 0.0f;
            continue;
        }
        auto& kind = shape->warps[i];
        kind = std::clamp(kind, 0, static_cast<int32_t>(engine::ModWarp::Count) - 1);
        const float amount = std::isfinite(shape->amounts[i]) ? shape->amounts[i] : 0.0f;
        shape->amounts[i] = std::clamp(amount, warpIsBipolar(kind) ? -1.0f : 0.0f, 1.0f);
        const int32_t from = i < warpsFrom.size() ? warpsFrom[i] : -1;
        if (from >= 0 && from < engine::kModWarps) placeOf[static_cast<size_t>(from)] = static_cast<int32_t>(i);
        moved |= from != static_cast<int32_t>(i);
    }
    for (auto& s : shape->steps) s = share(s);
    if (!moved && *shape == now) return true;

    auto graph = std::make_shared<Graph>(*rt_.authoring_);
    for (auto& t : graph->allTracks()) {
        const auto intoWarp = [&](const CvLink& l) {
            return l.targetKind == static_cast<int32_t>(CvTargetKind::Modulator) && l.targetDevice == modId &&
                   (l.targetTrack < 0 ? t->id() : l.targetTrack) == trackId && l.targetParam >= kWarp0;
        };
        const bool owner = t->id() == trackId;
        const bool cables = moved && std::any_of(t->cvLinks.begin(), t->cvLinks.end(), intoWarp);
        if (!owner && !cables) continue;
        auto fresh = rt_.cloneTrack(*t);
        if (owner)
            for (auto& m : fresh->modulators.write())
                if (m.id == modId) {
                    for (size_t i = 0; i < shape->amounts.size(); ++i)
                        m.set(static_cast<ModField>(kWarp0 + static_cast<int32_t>(i)), shape->amounts[i]);
                    m.shape = shape;
                }
        if (cables)
            std::erase_if(fresh->cvLinks.write(), [&](CvLink& l) {
                if (!intoWarp(l)) return false;
                const int32_t to = placeOf[static_cast<size_t>(l.targetParam - kWarp0)];
                if (to < 0) return true;
                l.targetParam = kWarp0 + to;
                return false;
            });
        t = std::move(fresh);
    }
    rt_.publish(std::move(graph));
    return true;
}

bool AutomationOps::modulatorTable(int32_t trackId, int32_t modId, engine::ModulatorTable& out) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    const auto* m = t ? modulatorPtr(*t, modId) : nullptr;
    if (!m) return false;
    out = m->table;
    return true;
}

bool AutomationOps::setModulatorTable(int32_t trackId, int32_t modId, engine::ModulatorTable table) {
    const auto old = rt_.findTrackAuthoring(trackId);
    const auto* before = old ? modulatorPtr(*old, modId) : nullptr;
    if (!before || before->kind != ModulatorKind::LFO) return false;
    if (!table.table) {
        table.table = devices::auroraBank(table.bank);
        if (!table.table && table.missing.empty()) return false;
    } else
        table.bank = -1;
    auto track = rt_.cloneTrack(*old);
    track->modulators.write()[static_cast<size_t>(before - old->modulators.data())].table = std::move(table);
    rt_.republishWithTrack(trackId, std::move(track));
    return true;
}

float AutomationOps::modulatorLive(int32_t trackId, int32_t modId, int32_t field) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    const auto* m = t ? modulatorPtr(*t, modId) : nullptr;
    if (!m || field < 0 || field >= kModFieldCount) return 0.0f;
    if (field == static_cast<int32_t>(ModField::RateHz) || field == static_cast<int32_t>(ModField::RateSyncBeats))
        return m->rate();
    return m->live(static_cast<ModField>(field));
}

double AutomationOps::modulatorPlace(int32_t trackId, int32_t modId) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    const auto* m = t ? modulatorPtr(*t, modId) : nullptr;
    return m ? m->state->place.load(kOrder) : 0.0;
}

int32_t AutomationOps::modulatorPreview(int32_t trackId, int32_t modId, int32_t warps, std::span<float> out) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    const auto* m = t ? modulatorPtr(*t, modId) : nullptr;
    if (!m || !m->cycles() || out.empty()) return 0;
    const double spb = rt_.transport_.samplesPerBeat();
    const double beatsPerSecond = spb > 0.0 ? rt_.transport_.sampleRate() / spb : 2.0;
    double first = 0.0, span = 1.0;
    if (m->kind == ModulatorKind::Random) {
        span = 8.0;
        first = std::floor(m->state->place.load(kOrder) / span) * span;
    } else if (m->kind == ModulatorKind::Steps)
        span = m->get(ModField::StepCount);
    LfoSmoothed smoothed;
    for (size_t i = 0; i < out.size(); ++i)
        out[i] = previewAt(*m, first + span * static_cast<double>(i) / static_cast<double>(out.size()), warps,
            beatsPerSecond, smoothed);
    return static_cast<int32_t>(out.size());
}

// ---- cables ----------------------------------------------------------------

bool AutomationOps::routingCvCurve(int32_t owner, uint64_t linkId, engine::CvCurve& out) const {
    const auto t = rt_.findTrackAuthoring(owner);
    const auto* link = linkWith(t, linkId);
    if (!link) return false;
    out = link->curve ? *link->curve : engine::CvCurve{};
    return true;
}

bool AutomationOps::setRoutingCvCurve(int32_t owner, uint64_t linkId, const engine::CvCurve& wanted) {
    const auto old = rt_.findTrackAuthoring(owner);
    const auto* before = linkWith(old, linkId);
    if (!before || wanted.kind < 0 || wanted.kind > static_cast<int32_t>(engine::CvCurveKind::Drawn)) return false;
    engine::CvCurve curve = wanted;
    if (curve.kind == static_cast<int32_t>(engine::CvCurveKind::Drawn)) tidy(curve.x, curve.y, curve.pointCount);
    else
        curve = {.kind = curve.kind};
    if (curve == (before->curve ? *before->curve : engine::CvCurve{})) return true;
    auto track = rt_.cloneTrack(*old);
    track->cvLinks.write()[static_cast<size_t>(before - old->cvLinks.data())].curve =
        curve.kind ? std::make_shared<const engine::CvCurve>(curve) : nullptr;
    rt_.republishWithTrack(owner, std::move(track));
    return true;
}

bool AutomationOps::routingCvLive(int32_t owner, uint64_t linkId, engine::CvLive& out) const {
    const auto t = rt_.findTrackAuthoring(owner);
    const auto* link = linkWith(t, linkId);
    if (!link) return false;
    out = {.depth = link->liveDepth(), .source = link->state->source.load(kOrder)};
    if (link->sourceKind == static_cast<int32_t>(CvSourceKind::Modulator))
        if (const auto* m = modulatorPtr(*t, link->sourceModId)) m->outputRange(out.low, out.high);
    return true;
}

bool AutomationOps::sameRoutingTarget(
    const CvLink& l, int32_t linkOwner, int32_t owner, const CvRouteSpec& route) const {
    const int32_t track = route.target_track < 0 ? owner : route.target_track;
    if ((l.targetTrack < 0 ? linkOwner : l.targetTrack) != track || l.targetKind != route.target_kind ||
        l.targetParam != route.target_param || (l.targetChainUid != 0) != (route.target_chain >= 0))
        return false;
    if (!l.targetChainUid)
        return l.targetKind == static_cast<int32_t>(CvTargetKind::Instrument) || l.targetDevice == route.target_device;
    const auto t = rt_.findTrackAuthoring(track);
    const auto* rack = t ? cvRack(*t, l.targetDevice, l.targetOuterUid) : nullptr;
    return rack && cvHost(*t, l.targetDevice, l.targetOuterUid) == route.target_device &&
           rack->chainIndexOfUid(l.targetChainUid) == route.target_chain && l.targetSlot == route.target_slot;
}

bool AutomationOps::routingCvTarget(int32_t owner, const CvRouteSpec& route, engine::CvTargetState& out) const {
    out = {};
    if (!rt_.authoring_) return false;
    const auto target = rt_.findTrackAuthoring(route.target_track < 0 ? owner : route.target_track);
    if (!target) return false;
    const double spb = rt_.transport_.samplesPerBeat();
    const double beatsPerSecond = spb > 0.0 ? rt_.transport_.sampleRate() / spb : 2.0;
    float base = 0.0f, min = 0.0f, max = 1.0f, live = 0.0f;
    double low = 0.0, high = 0.0;
    for (const auto& t : rt_.authoring_->allTracks())
        for (const auto& l : t->cvLinks) {
            if (!sameRoutingTarget(l, t->id(), owner, route)) continue;
            if (!out.sources++) {
                if (!targetValid(*target, l.targetKind, l.targetDevice, l.targetParam, l.targetChainUid, l.targetSlot,
                        l.targetOuterUid))
                    return false;
                live = targetGet(*target, l.targetKind, l.targetDevice, l.targetParam, min, max, l.targetChainUid,
                    l.targetSlot, l.targetOuterUid);
                base = l.base.load(kOrder);
                if (const auto inner = innerTarget(*target, l.targetKind, l.targetDevice, l.targetParam)) {
                    base = live = inner.own(l.targetParam, beatsPerSecond);
                    const auto field = static_cast<size_t>(l.targetParam);
                    if (inner.cable) live = inner.cable->liveDepth();
                    else if (inner.mod->state->moved.load(kOrder) >> field & 1)
                        live = inner.mod->state->live[field].load(kOrder);
                }
            }
            if (t->off) continue;
            float from = 0.0f, to = 1.0f;
            if (l.sourceKind == static_cast<int32_t>(CvSourceKind::Modulator))
                if (const auto* m = modulatorPtr(*t, l.sourceModId)) m->outputRange(from, to);
            const float depth = l.liveDepth();
            const int32_t mode = l.mode.load(kOrder);
            double a = 1e9, b = -1e9;
            constexpr int32_t samples = 32; // a drawn curve can turn back anywhere
            for (int32_t i = 0; i <= (l.curve ? samples : 1); ++i) {
                const float u = static_cast<float>(i) / (l.curve ? samples : 1);
                const float source = shapeSource(l.curve.get(), from + (to - from) * u, from, to);
                const double change =
                    static_cast<double>(combineCable(mode, base, depth, source, min, max - min)) - base;
                a = std::min(a, change);
                b = std::max(b, change);
            }
            low += a;
            high += b;
        }
    if (!out.sources) return false;
    const auto asShare = [&](double v) {
        return max - min > 1e-9f ? static_cast<float>(std::clamp((v - min) / (max - min), 0.0, 1.0)) : 0.0f;
    };
    out.base = asShare(base);
    out.low = asShare(base + low);
    out.high = asShare(base + high);
    out.live = asShare(live);
    return true;
}

int32_t AutomationOps::clearRoutingCvTarget(int32_t owner, const CvRouteSpec& route) {
    if (!rt_.authoring_) return 0;
    auto graph = std::make_shared<Graph>(*rt_.authoring_);
    std::vector<std::pair<int32_t, CvLink>> gone;
    for (auto& t : graph->allTracks()) {
        const int32_t id = t->id();
        const auto hit = [&](const CvLink& l) { return sameRoutingTarget(l, id, owner, route); };
        if (std::none_of(t->cvLinks.begin(), t->cvLinks.end(), hit)) continue;
        auto fresh = rt_.cloneTrack(*t);
        for (const auto& l : t->cvLinks)
            if (hit(l)) gone.emplace_back(id, l);
        std::erase_if(fresh->cvLinks.write(), hit);
        t = std::move(fresh);
    }
    if (gone.empty()) return 0;
    for (const auto& [id, link] : gone) restoreLinkTarget(id, link);
    rt_.publish(std::move(graph));
    return static_cast<int32_t>(gone.size());
}

} // namespace nota::detail
