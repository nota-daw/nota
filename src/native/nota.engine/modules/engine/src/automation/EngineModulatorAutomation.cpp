// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// AutomationOps — lanes on CV nodes (specs/164): the nodes' automatable fields, the automated
// LFO rate, and the self-test.

#include "automation/AutomationOps.h"
#include "automation/LfoRateCurve.h"
#include "automation/Modulation.h"
#include "core/EnginePrelude.h"
#include "core/EngineRuntime.h"
#include "core/TempoMap.h"
#include "devices/DeviceOps.h"
#include "devices/RackOps.h"
#include "model/Graph.h"
#include "model/Track.h"
#include "render/RenderRoutingPlan.h"
#include "tracks/TrackOps.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <initializer_list>
#include <limits>
#include <memory>
#include <utility>
#include <vector>

namespace nota::detail {

// The ranges of the nodes' own controls.
std::optional<ModFieldRange> modulatorFieldRange(ModulatorKind kind, ModField field) {
    using F = ModField;
    using R = ModFieldRange;
    switch (kind) {
    case ModulatorKind::LFO:
        switch (field) {
        case F::Waveform: return R{0.0f, 6.0f}; // up to the drawn shape and the wavetable
        case F::RateHz: return R{0.01f, 20.0f};
        case F::RateSyncBeats: return R{0.0625f, 4.0f};
        case F::Depth:
        case F::Phase: return R{0.0f, 1.0f};
        default: return std::nullopt;
        }
    case ModulatorKind::Random:
    case ModulatorKind::Steps:
        return field == F::Waveform ? std::nullopt : modulatorFieldRange(ModulatorKind::LFO, field);
    case ModulatorKind::EnvFollower:
        switch (field) {
        case F::Attack: return R{0.1f, 500.0f};
        case F::Release: return R{1.0f, 2000.0f};
        case F::Depth: return R{0.0f, 1.0f};
        default: return std::nullopt;
        }
    case ModulatorKind::MidiToCv:
        switch (field) {
        case F::Waveform: return R{0.0f, 2.0f}; // the source: velocity, gate, note
        case F::Attack: return R{0.1f, 500.0f}; // smoothing
        case F::Depth: return R{0.0f, 1.0f};
        default: return std::nullopt;
        }
    case ModulatorKind::Adsr:
        switch (field) {
        case F::Attack: return R{0.1f, 2000.0f};
        case F::Decay: return R{1.0f, 2000.0f};
        case F::Sustain: return R{0.0f, 1.0f};
        case F::Release: return R{1.0f, 4000.0f};
        case F::Depth: return R{0.0f, 1.0f};
        default: return std::nullopt;
        }
    case ModulatorKind::Macro:
        if (field == F::Depth) return R{0.0f, 1.0f};
        return std::nullopt;
    case ModulatorKind::Math:
        switch (field) {
        case F::Waveform: return R{0.0f, 6.0f}; // the operation
        case F::Depth: return R{0.0f, 2.0f};    // gain
        case F::MathOffset: return R{-1.0f, 1.0f};
        default: return std::nullopt;
        }
    case ModulatorKind::Scope: return std::nullopt; // its settings are the view's
    }
    return std::nullopt;
}

bool AutomationOps::modulatorFieldAutomatable(const Track& track, int32_t modId, int32_t field) {
    const auto* mod = modulatorPtr(track, modId);
    return mod && modulatorFieldRange(mod->kind, static_cast<ModField>(field)).has_value();
}

void AutomationOps::dropModulatorLanes(Track& nt, int32_t modId) {
    dropLanes(nt, [modId](const TrackLane& l) {
        return !l.nested() && l.target == AutomationTarget::ModulatorParam && l.deviceIndex == modId;
    });
}

void RenderRoutingPlan::compileLfoRates(Track& track, const TempoMap* tempo) {
    for (const Modulator& mod : track.modulators) {
        if (!mod.cycles()) continue;
        CompiledLfoRate entry;
        entry.modulator = &mod;
        for (const TrackLane& lane : track.automation) {
            if (lane.target != AutomationTarget::ModulatorParam || lane.deviceIndex != mod.id || lane.suppressRead)
                continue;
            const auto field = static_cast<ModField>(lane.paramIndex);
            if (field != ModField::RateHz && field != ModField::RateSyncBeats) continue;
            const bool synced = field == ModField::RateSyncBeats;
            const auto range = modulatorFieldRange(mod.kind, field);
            if (!range) continue;
            (synced ? entry.synced : entry.free) =
                LfoRateCurve::build(lane.points, synced, range->min, range->max, tempo);
        }
        lfoRates_.push_back(std::move(entry));
    }
}

void AutomationOps::applyLfoRates(const Graph& graph, double beat, double seconds) {
    const auto* plan = graph.routingPlan.get();
    if (!plan) return;
    for (const auto& entry : plan->lfoRates()) {
        const bool synced = entry.modulator->tempoSync.load(std::memory_order_relaxed) != 0;
        const auto& curve = synced ? entry.synced : entry.free;
        entry.modulator->state->laneCycles.store(
            curve ? curve->cyclesAt(beat, seconds) : std::numeric_limits<double>::quiet_NaN(),
            std::memory_order_relaxed);
    }
}

// ---- self-test -------------------------------------------------------------

namespace {
bool lfoRateCurveSelfTest() {
    const auto near = [](double a, double b, double eps = 1e-6) { return std::fabs(a - b) <= eps; };
    using Points = std::vector<dsp::AutomationPoint>;
    // A flat rate is the rate set by hand, free and synced, before and after its points.
    const auto flat = LfoRateCurve::build(Points{{3.0, 2.0f}}, false, 0.01f, 20.0f, nullptr);
    const auto flatSync = LfoRateCurve::build(Points{{3.0, 0.5f}}, true, 0.0625f, 4.0f, nullptr);
    for (double b : {0.0, 1.0, 3.0, 7.5})
        if (!near(flat->cyclesAt(b, b * 0.5), b * 0.5 * 2.0) || !near(flatSync->cyclesAt(b, b * 0.5), b / 0.5))
            return false;
    // 1 → 3 Hz over 4 beats at 120 BPM (2 s): 4 cycles; then 3 Hz.
    const auto ramp = LfoRateCurve::build(Points{{0.0, 1.0f}, {4.0, 3.0f}}, false, 0.01f, 20.0f, nullptr);
    if (!near(ramp->cyclesAt(4.0, 2.0), 4.0) || !near(ramp->cyclesAt(2.0, 1.0), 1.5) ||
        !near(ramp->cyclesAt(8.0, 4.0), 10.0))
        return false;
    // 10 → 30 Hz over the same 4 beats, held at 20 from the middle on, as the control shows it.
    const auto held = LfoRateCurve::build(Points{{0.0, 10.0f}, {4.0, 30.0f}}, false, 0.01f, 20.0f, nullptr);
    if (!near(held->cyclesAt(2.0, 1.0), 15.0) || !near(held->cyclesAt(4.0, 2.0), 35.0)) return false;
    // A long, slow bend stays on the integral of its rate all the way, and never slows down.
    const auto slow = LfoRateCurve::build(Points{{0.0, 1.0f, -1.0f}, {256.0, 1.2f}}, false, 0.01f, 20.0f, nullptr);
    double sum = 0.0, before = 0.0, lastStep = 0.0;
    for (int i = 0; i < 25600; ++i) {
        const double beat = (i + 1) * 0.01;
        sum += 0.005 * (1.0 + 0.2 * dsp::AutomationLane::shape((beat - 0.005) / 256.0, -1.0f));
        const double now = slow->cyclesAt(beat, beat * 0.5), step = now - before;
        if (!near(now, sum, 1e-3) || step < lastStep - 1e-5) return false;
        before = now;
        lastStep = step;
    }
    // Beats per cycle 4 → 1/16 over 16 beats: ∫ 1/r = 16 ln(64) / 3.9375.
    const auto sync = LfoRateCurve::build(Points{{0.0, 4.0f}, {16.0, 0.0625f}}, true, 0.0625f, 4.0f, nullptr);
    if (!near(sync->cyclesAt(16.0, 8.0), 16.0 * std::log(64.0) / 3.9375, 1e-4)) return false;
    // The phase never leaps and always runs forward, across curves and jumps, under a tempo map too.
    const auto tempo = TempoMap::fromLane({{0.0, 60.0f, 0.5f}, {8.0, 180.0f}, {8.0, 90.0f}});
    if (!tempo) return false;
    const Points shaped{{0.0, 0.01f, -1.0f}, {5.0, 35.0f, 0.7f}, {9.0, 1.0f}, {9.0, 12.0f}, {12.0, 4.0f}};
    for (const bool synced : {false, true})
        for (const TempoMap* map : {static_cast<const TempoMap*>(nullptr), tempo.get()}) {
            const auto c = LfoRateCurve::build(shaped, synced, synced ? 0.0625f : 0.01f, synced ? 4.0f : 20.0f, map);
            double prev = 0.0;
            for (int i = 1; i <= 16000; ++i) {
                const double b = i * 0.001, now = c->cyclesAt(b, map ? map->secondsAt(b) : b * 0.5);
                // At most 20 Hz at 60 BPM, or 16 cycles a beat.
                if (now < prev - 1e-9 || now - prev > 0.0201) return false;
                prev = now;
            }
        }
    // Under a tempo map a flat rate follows the song's time.
    const auto timed = LfoRateCurve::build(Points{{2.0, 2.0f}}, false, 0.01f, 20.0f, tempo.get());
    for (double b : {1.0, 6.0, 8.0, 20.0})
        if (!near(timed->cyclesAt(b, tempo->secondsAt(b)), 2.0 * tempo->secondsAt(b), 1e-2)) return false;
    return true;
}
} // namespace

bool AutomationOps::modulatorAutomationSelfTest() {
    if (!lfoRateCurveSelfTest()) return false;
    const int32_t tid = rt_.devices().addInstrumentTrack();
    const int32_t target = static_cast<int32_t>(AutomationTarget::ModulatorParam);
    const auto field = [](ModField f) { return static_cast<int32_t>(f); };
    const int32_t macro = addModulator(tid, static_cast<int32_t>(ModulatorKind::Macro));
    const int32_t lfo = addModulator(tid, static_cast<int32_t>(ModulatorKind::LFO));
    const int32_t scope = addModulator(tid, static_cast<int32_t>(ModulatorKind::Scope));

    // What only shows, wires or switches clocks is no target, and neither is a node that isn't there.
    bool ok = addAutomationLane(tid, target, scope, field(ModField::ScopeZoom)) < 0 &&
              addAutomationLane(tid, target, lfo, field(ModField::TempoSync)) < 0 &&
              addAutomationLane(tid, target, macro, field(ModField::RateHz)) < 0 &&
              addAutomationLane(tid, target, 999, field(ModField::Depth)) < 0;

    const int32_t macroLane = addAutomationLane(tid, target, macro, field(ModField::Depth));
    const int32_t rateLane = addAutomationLane(tid, target, lfo, field(ModField::RateSyncBeats));
    ok = ok && macroLane == 0 && rateLane == 1 && addAutomationLane(tid, target, macro, field(ModField::Depth)) == 0;
    const AutomationPointData sweep[] = {{0.0, 0.0f, 0.0f}, {4.0, 2.0f, 0.0f}}; // past the knob's end
    const AutomationPointData rate[] = {{0.0, 1.0f, 0.0f}, {4.0, 0.25f, 0.0f}};
    setAutomationPoints(tid, macroLane, sweep, 2);
    setAutomationPoints(tid, rateLane, rate, 2);

    const auto play = [&](double beat) {
        applyAutomation(rt_.authoring_.get(), beat);
        applyLfoRates(*rt_.authoring_, beat, beat * 0.5);
    };
    const auto cycles = [&](int32_t track, int32_t id) {
        const auto t = rt_.findTrackAuthoring(track);
        const auto* m = t ? modulatorPtr(*t, id) : nullptr;
        return m ? m->state->laneCycles.load(std::memory_order_relaxed) : -1.0;
    };
    play(1.0);
    ok = ok && std::fabs(modulatorValue(tid, macro) - 0.5f) < 1e-4f &&
         std::fabs(cycles(tid, lfo) + std::log(1.0 - 0.1875) / 0.1875) < 1e-3;
    play(4.0);
    ok = ok && std::fabs(modulatorGet(tid, macro, field(ModField::Depth)) - 1.0f) < 1e-6f;
    // In Hz mode the synced lane is inert, and by hand the LFO runs on its own clock again.
    modulatorSet(tid, lfo, field(ModField::TempoSync), 0.0f);
    play(4.0);
    ok = ok && std::isnan(cycles(tid, lfo));
    modulatorSet(tid, lfo, field(ModField::TempoSync), 1.0f);
    beginAutomationWrite(tid, target, lfo, field(ModField::RateSyncBeats), "", false);
    endAutomationWrite(tid, target, lfo, field(ModField::RateSyncBeats), "");
    play(4.0);
    ok = ok && automationOverridden() && std::isnan(cycles(tid, lfo));
    ok = ok && reenableAutomationLane(tid, rateLane);
    play(4.0);
    ok = ok && !std::isnan(cycles(tid, lfo));

    // A copy of the track has the nodes its lanes drive.
    const int32_t copy = rt_.tracks().duplicateTrack(tid);
    ok = ok && copy >= 0 && automationLaneCount(copy) == 2 && modulatorCount(copy) == 3;
    play(2.0);
    ok = ok && std::fabs(modulatorGet(copy, macro, field(ModField::Depth)) - 1.0f) < 1e-6f && cycles(copy, lfo) > 2.0;

    // A node takes its own lanes with it, in one undo step.
    ok = ok && removeModulator(tid, macro) && automationLaneCount(tid) == 1;
    int32_t dev = -1;
    ok = ok && automationLaneInfo(tid, 0, nullptr, &dev, nullptr, nullptr) && dev == lfo;
    ok = ok && rt_.undo() && automationLaneCount(tid) == 2 && modulatorKind(tid, macro) == 4;

    // In a copy of a rack, cables and lanes reach the copy's own chains.
    const int32_t device = rt_.devices().addTrackBuiltinDevice(tid, 4);
    const int32_t rack = rt_.racks().groupDevices(tid, 0, 0, false, device, 1);
    const int32_t nested = static_cast<int32_t>(AutomationTarget::DeviceParam);
    ok = ok && rack >= 0 && addNestedCvLink(tid, 0, lfo, -1, -1, -1, -1, 0, -1, rack, 0, 0, 0) == 0 &&
         addNestedAutomationLane(tid, nested, rack, 0, 0, 0, "") == 2;
    const int32_t rackCopy = rt_.tracks().duplicateTrack(tid);
    int32_t chain = -2, slot = -2;
    ok = ok && rackCopy >= 0 && cvLinkPath(rackCopy, 0, nullptr, nullptr, &chain, &slot) && chain == 0 && slot == 0;
    chain = slot = -2;
    ok = ok && automationLanePath(rackCopy, 2, &chain, &slot) && chain == 0 && slot == 0 &&
         nestedChainUid(rackCopy, rack, 0) != nestedChainUid(tid, rack, 0);

    if (rackCopy >= 0) rt_.tracks().removeTrack(rackCopy);
    if (copy >= 0) rt_.tracks().removeTrack(copy);
    rt_.tracks().removeTrack(tid);
    return ok;
}

} // namespace nota::detail
