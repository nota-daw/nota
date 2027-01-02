// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The shared cycle, Random and Steps.

#include "automation/ModCycle.h"
#include "automation/ModFields.h"
#include "automation/ModShape.h"
#include "nota/engine/ModulationTypes.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::detail {
namespace {

constexpr double kTriggerSeconds = 0.005;
constexpr auto kOrder = std::memory_order_relaxed;

int32_t whole(const Modulator& m, ModField f) {
    return static_cast<int32_t>(m.get(f));
}

double moved(double from, double to, float rate, bool synced) {
    if (synced) return rate > 1e-6f ? (to - from) / static_cast<double>(rate) : 0.0;
    return (to - from) * static_cast<double>(rate);
}

double perSecond(const Modulator& m, double beatsPerSecond, double rate) {
    return m.synced() ? (rate > 1e-6 ? beatsPerSecond / rate : 0.0) : rate;
}

double perSecond(const Modulator& m, double beatsPerSecond) {
    return perSecond(m, beatsPerSecond, m.rate());
}

// A full turn of Phase in cycles: the whole pattern for Steps.
double turn(const Modulator& m) {
    return m.kind == ModulatorKind::Steps ? m.get(ModField::StepCount) : 1.0;
}

double phaseCycles(const Modulator& m, double beatsPerSecond) {
    const int32_t unit = whole(m, ModField::PhaseUnit);
    const bool driven = m.state->moved.load(kOrder) >> static_cast<int32_t>(ModField::Phase) & 1;
    if (driven || unit == 0) return static_cast<double>(m.live(ModField::Phase)) * turn(m);
    const double seconds = unit == 1 ? static_cast<double>(m.get(ModField::PhaseBeats)) / std::max(beatsPerSecond, 1e-6)
                                     : static_cast<double>(m.get(ModField::PhaseMs)) * 0.001;
    return seconds * perSecond(m, beatsPerSecond);
}

// A slide as a share of a step.
float slide(const Modulator& m, ModField value, ModField unit, double beatsPerSecond) {
    const double v = m.live(value);
    switch (whole(m, unit)) {
    case 0: return static_cast<float>(std::min(v, 1.0));
    case 1: return static_cast<float>(v / std::max(beatsPerSecond, 1e-6) * perSecond(m, beatsPerSecond));
    default: return static_cast<float>(v * 0.001 * perSecond(m, beatsPerSecond));
    }
}

float randomStep(const Modulator& m, const ModulatorState& s, double at, double beatsPerSecond) {
    const int32_t seed = whole(m, ModField::Seed);
    const double first = std::floor(at);
    const auto step = static_cast<int64_t>(first) + s.firstStep.load(kOrder);
    const auto f = static_cast<float>(at - first);
    float after = slide(m, ModField::SlideAfter, ModField::SlideAfterUnit, beatsPerSecond);
    float before = slide(m, ModField::SlideBefore, ModField::SlideBeforeUnit, beatsPerSecond);
    const float glide = after + before;
    if (glide > 1.0f) { // together at most the whole step
        after /= glide;
        before /= glide;
    }
    const float here = randomAt(seed, step), length = after + before;
    if (length < 1e-6f) return here;
    if (f < after) {
        const bool restarted = step == s.glideStep.load(kOrder);
        const float from = restarted ? s.glideFrom.load(kOrder) : randomAt(seed, step - 1);
        return from + (here - from) * (restarted ? f / after : (f + before) / length);
    }
    if (f > 1.0f - before) return here + (randomAt(seed, step + 1) - here) * (f - (1.0f - before)) / length;
    return here;
}

// The pattern's value, or nothing between its pulses.
bool patternStep(const Modulator& m, double at, double beatsPerSecond, float& out) {
    const int64_t count = std::max(1, whole(m, ModField::StepCount));
    const double first = std::floor(at);
    const int64_t step = ((static_cast<int64_t>(first) % count) + count) % count;
    const double f = at - first;
    const auto& steps = m.shapeData().steps;
    out = steps[static_cast<size_t>(step)] * 2.0f - 1.0f;
    switch (static_cast<StepMode>(whole(m, ModField::StepMode))) {
    case StepMode::Gate: return f < static_cast<double>(m.live(ModField::GateLength));
    case StepMode::Trigger: return f < kTriggerSeconds * perSecond(m, beatsPerSecond);
    default: return true;
    }
}

// The Rnd waveform: one value a cycle. Phase does not move it, so `cycles` is without it.
float cycleRandom(const ModulatorState& s, double cycles) {
    auto n = static_cast<uint32_t>(static_cast<int64_t>(std::floor(cycles)) + s.firstStep.load(kOrder));
    n ^= n >> 16;
    n *= 0x7feb352dU;
    n ^= n >> 15;
    n *= 0x846ca68bU;
    n ^= n >> 16;
    return static_cast<float>(static_cast<double>(n) / 4294967295.0) * 2.0f - 1.0f;
}

float limited(const Modulator& m, float raw, bool sounding) {
    float lo = m.live(ModField::Min), hi = m.live(ModField::Max);
    if (lo > hi) lo = hi = 0.5f * (lo + hi);
    // The full range passes the shape on untouched, as an LFO did before it had limits.
    const float v = !sounding                   ? std::clamp(0.0f, lo, hi)
                    : lo == -1.0f && hi == 1.0f ? raw
                                                : lo + (raw * 0.5f + 0.5f) * (hi - lo);
    return v * m.live(ModField::Depth);
}

float valueAt(const Modulator& m, ModulatorState& s, LfoSmoothed& smoothed, double cycles, double beatsPerSecond) {
    const double at = cycles + phaseCycles(m, beatsPerSecond);
    s.place.store(at, kOrder);
    float raw = 0.0f;
    bool sounding = true;
    if (m.kind == ModulatorKind::Random) raw = randomStep(m, s, at, beatsPerSecond);
    else if (m.kind == ModulatorKind::Steps)
        sounding = patternStep(m, at, beatsPerSecond, raw);
    else {
        LfoShape shape = m.lfoShape(true);
        if (shape.wave == LfoRandom) shape.random = cycleRandom(s, cycles);
        raw = lfoShapeAt(shape, static_cast<float>(at - std::floor(at)), smoothed);
    }
    s.raw = raw;
    return limited(m, raw, sounding);
}

double songCycles(const Modulator& m, ModulatorState& s, const CycleStep& step) {
    const float rate = m.rate();
    const bool synced = m.synced();
    if (rate != s.rate || synced != s.synced) {
        const double here = s.synced ? s.beat : s.time;
        s.anchor += moved(s.anchorAt, here, s.rate, s.synced);
        s.anchorAt = synced ? s.beat : s.time;
        s.rate = rate;
        s.synced = synced;
    }
    s.beat = step.beat;
    s.time = step.time;
    return s.anchor + moved(s.anchorAt, synced ? step.beat : step.time, rate, synced);
}

void restart(ModulatorState& s, float glideFrom, double at) {
    s.cycles = at;
    s.glideFrom.store(glideFrom, kOrder);
}

} // namespace

float randomAt(int32_t seed, int64_t step) {
    uint64_t z = (static_cast<uint64_t>(static_cast<uint32_t>(seed)) << 32 ^ static_cast<uint64_t>(step)) +
                 0x9e3779b97f4a7c15ULL;
    z = (z ^ z >> 30) * 0xbf58476d1ce4e5b9ULL;
    z = (z ^ z >> 27) * 0x94d049bb133111ebULL;
    z ^= z >> 31;
    return static_cast<float>(static_cast<double>(z >> 40) / 16777215.0) * 2.0f - 1.0f;
}

float phaseTurn(const Modulator& mod, double beatsPerSecond) {
    const int32_t unit = whole(mod, ModField::PhaseUnit);
    if (unit == 0) return mod.get(ModField::Phase);
    const double seconds = unit == 1
                               ? static_cast<double>(mod.get(ModField::PhaseBeats)) / std::max(beatsPerSecond, 1e-6)
                               : static_cast<double>(mod.get(ModField::PhaseMs)) * 0.001;
    const double at = seconds * perSecond(mod, beatsPerSecond) / turn(mod);
    return static_cast<float>(at - std::floor(at));
}

void setPhaseTurn(const Modulator& mod, float share, double beatsPerSecond) {
    mod.set(ModField::Phase, share);
    const int32_t unit = whole(mod, ModField::PhaseUnit);
    if (unit == 0) return;
    // At its own rate, as its control shows it: a cable on the rate does not change the time picked.
    const double own = mod.get(mod.synced() ? ModField::RateSyncBeats : ModField::RateHz);
    const double seconds = static_cast<double>(share) * turn(mod) / std::max(perSecond(mod, beatsPerSecond, own), 1e-9);
    if (unit == 1) mod.set(ModField::PhaseBeats, static_cast<float>(seconds * beatsPerSecond));
    else
        mod.set(ModField::PhaseMs, static_cast<float>(seconds * 1000.0));
}

double previewCycles(const Modulator& mod) {
    if (mod.kind == ModulatorKind::Steps) return turn(mod);
    return mod.kind == ModulatorKind::Random || whole(mod, ModField::Waveform) == LfoRandom ? 8.0 : 1.0;
}

void runCycle(const Modulator& mod, const CycleStep& step) {
    ModulatorState& s = *mod.state;
    const auto mode = static_cast<ModRetrigger>(whole(mod, ModField::Retrigger));
    const bool song = mode == ModRetrigger::Song, note = mode == ModRetrigger::Note || mode == ModRetrigger::NoteRandom;
    const bool fresh = !s.ran.load(kOrder);
    const bool reset = !step.settling && (fresh || (song && step.jumped) || (step.started && (note || step.offline)));
    if (reset) {
        s.anchor = s.anchorAt = s.cycles = s.laneOffset = 0.0;
        s.rate = (mod.synced() ? mod.rateSyncBeats : mod.rateHz).load(kOrder);
        s.synced = mod.synced();
        s.beat = step.beat;
        s.time = step.time;
        s.firstStep.store(0, kOrder);
        s.glideStep.store(-1, kOrder);
        s.hits = 0;
        s.ran.store(true, kOrder);
    }
    // A lane on the rate has its own exact place for every position. Cables on top of it change the
    // rate at every step, so then the cycle runs on from step to step. Silent ones change
    // nothing; one that falls silent leaves the cycle where it is, and the lane carries on from there.
    const double lane = s.laneCycles.load(kOrder);
    const bool pushed = s.ratePushed && (s.moved.load(kOrder) >> static_cast<int32_t>(ModField::RateHz) & 1);
    const bool onLane = song && !std::isnan(lane) && !pushed;
    double at;
    if (song && !onLane) {
        at = s.cycles = songCycles(mod, s, step);
        s.laneOffset = std::isnan(lane) ? 0.0 : at - lane;
    } else {
        if (onLane) s.cycles = lane + s.laneOffset;
        else if (!reset && !step.settling) {
            s.cycles += step.seconds * perSecond(mod, step.beatsPerSecond);
            if (note && step.notes - s.notes > 0) {
                // A new step for Random, so a run of notes does not repeat one value.
                const double phase = phaseCycles(mod, step.beatsPerSecond);
                const auto last = static_cast<int64_t>(std::floor(s.cycles + phase)) + s.firstStep.load(kOrder);
                restart(s, s.raw,
                    mode == ModRetrigger::NoteRandom
                        ? (randomAt(whole(mod, ModField::Seed) ^ 0x5bd1e995, ++s.hits) * 0.5 + 0.5) * 0.999999 *
                              turn(mod)
                        : 0.0);
                s.glideStep.store(last + 1, kOrder);
                s.firstStep.store(last + 1 - static_cast<int64_t>(std::floor(s.cycles + phase)), kOrder);
            }
        }
        // Kept for its own clock in Song, which then carries on from here.
        s.anchor = s.cycles;
        s.rate = mod.rate();
        s.synced = mod.synced();
        s.beat = step.beat;
        s.time = step.time;
        s.anchorAt = s.synced ? step.beat : step.time;
        at = s.cycles;
    }
    if (!step.settling) s.notes = step.notes;
    s.out.store(valueAt(mod, s, s.smoothed, at, step.beatsPerSecond), kOrder);
}

float cycleAt(const Modulator& mod, const CycleStep& step) {
    ModulatorState s; // its own, so a read never touches what the render keeps
    const double at = moved(0.0, mod.synced() ? step.beat : step.time, mod.rate(), mod.synced());
    return valueAt(mod, s, s.smoothed, at, step.beatsPerSecond);
}

float previewAt(const Modulator& mod, double place, int32_t warps, double beatsPerSecond, LfoSmoothed& smoothed) {
    if (mod.kind == ModulatorKind::Random) return randomStep(mod, *mod.state, place, beatsPerSecond);
    float raw = 0.0f;
    if (mod.kind == ModulatorKind::Steps) return patternStep(mod, place, beatsPerSecond, raw) ? raw : 0.0f;
    LfoShape shape = mod.lfoShape(true);
    if (shape.wave == LfoRandom) shape.random = cycleRandom(*mod.state, place - phaseCycles(mod, beatsPerSecond));
    if (warps >= 0) shape.warpCount = std::min(shape.warpCount, warps);
    return lfoShapeAt(shape, static_cast<float>(place - std::floor(place)), smoothed);
}

} // namespace nota::detail
