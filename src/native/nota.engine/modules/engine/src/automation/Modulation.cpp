// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "automation/Modulation.h"
#include "nota/engine/ModulationTypes.h"
#include <cstdint>
#include <cstddef>
#include <cmath>
#include <atomic>
#include <memory>
#include <algorithm>

namespace nota::detail {

int32_t Modulator::readScope(float* values, float* dts, int32_t cap) const {
    if (!scope || !values || cap <= 0) return 0;
    const int64_t w = scope->write.load(std::memory_order_acquire);
    // Give the writer room to advance while we copy. If it reaches the first
    // requested slot anyway, discard the read, including an in-flight overwrite.
    constexpr int64_t kReadable = kScopeLen - 256;
    const int32_t n = static_cast<int32_t>(std::min<int64_t>({static_cast<int64_t>(cap), w, kReadable}));
    for (int32_t i = 0; i < n; ++i) {
        const size_t at = static_cast<size_t>((w - n + i) & (kScopeLen - 1));
        const auto sample = scope->samples[at].load(std::memory_order_acquire);
        values[i] = sample.value;
        if (dts) dts[i] = sample.deltaSeconds;
    }
    return scope->write.load(std::memory_order_acquire) - w < kScopeLen - n ? n : 0;
}

Modulator::Modulator() : state(std::make_shared<ModulatorState>()) {
    for (size_t i = 0; i < cycle.size(); ++i)
        cycle[i].store(cycleField(kFirstCycleField + static_cast<int32_t>(i)).initial, std::memory_order_relaxed);
}

CvLink::CvLink() : state(std::make_shared<CableState>()) {}

void Modulator::startAs(ModulatorKind k) {
    if (k == ModulatorKind::Random) {
        rateSyncBeats.store(0.5f, std::memory_order_relaxed);
        set(ModField::Seed, static_cast<float>(identity * 2654435761ULL >> 7 & 0xffffff));
    } else if (k == ModulatorKind::Steps) {
        rateSyncBeats.store(0.25f, std::memory_order_relaxed);
        set(ModField::Min, 0.0f);
    } else
        return;
    tempoSync.store(1, std::memory_order_relaxed);
}

void Modulator::detach() {
    identity = nextModulationIdentity();
    state = std::make_shared<ModulatorState>();
    if (scope) scope = std::make_shared<ScopeHistory>();
}

void CvLink::detach() {
    identity = nextModulationIdentity();
    state = std::make_shared<CableState>();
}

Modulator& Modulator::operator=(const Modulator& o) {
    identity = o.identity;
    id = o.id;
    kind = o.kind;
    waveform.store(o.waveform.load(std::memory_order_relaxed), std::memory_order_relaxed);
    tempoSync.store(o.tempoSync.load(std::memory_order_relaxed), std::memory_order_relaxed);
    rateHz.store(o.rateHz.load(std::memory_order_relaxed), std::memory_order_relaxed);
    rateSyncBeats.store(o.rateSyncBeats.load(std::memory_order_relaxed), std::memory_order_relaxed);
    depth.store(o.depth.load(std::memory_order_relaxed), std::memory_order_relaxed);
    phase01.store(o.phase01.load(std::memory_order_relaxed), std::memory_order_relaxed);
    attackMs.store(o.attackMs.load(std::memory_order_relaxed), std::memory_order_relaxed);
    releaseMs.store(o.releaseMs.load(std::memory_order_relaxed), std::memory_order_relaxed);
    decayMs.store(o.decayMs.load(std::memory_order_relaxed), std::memory_order_relaxed);
    sustain.store(o.sustain.load(std::memory_order_relaxed), std::memory_order_relaxed);
    envValue.store(o.envValue.load(std::memory_order_relaxed), std::memory_order_relaxed);
    adsrStage.store(o.adsrStage.load(std::memory_order_relaxed), std::memory_order_relaxed);
    prevGate.store(o.prevGate.load(std::memory_order_relaxed), std::memory_order_relaxed);
    inputA.store(o.inputA.load(std::memory_order_relaxed), std::memory_order_relaxed);
    inputB.store(o.inputB.load(std::memory_order_relaxed), std::memory_order_relaxed);
    mathOffset.store(o.mathOffset.load(std::memory_order_relaxed), std::memory_order_relaxed);
    outValue.store(o.outValue.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeWindowMs.store(o.scopeWindowMs.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeSync.store(o.scopeSync.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeWindowBeats.store(o.scopeWindowBeats.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeZoom.store(o.scopeZoom.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeTrigger.store(o.scopeTrigger.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeHeight.store(o.scopeHeight.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scope = o.scope; // shared: snapshot copies keep recording into the same history
    for (size_t i = 0; i < cycle.size(); ++i)
        cycle[i].store(o.cycle[i].load(std::memory_order_relaxed), std::memory_order_relaxed);
    shape = o.shape;
    table = o.table;
    state = o.state; // shared: a snapshot carries on where the last one was
    return *this;
}

float Modulator::get(ModField f) const {
    switch (f) {
    case ModField::Waveform: return static_cast<float>(waveform.load(std::memory_order_relaxed));
    case ModField::TempoSync: return static_cast<float>(tempoSync.load(std::memory_order_relaxed));
    case ModField::RateHz: return rateHz.load(std::memory_order_relaxed);
    case ModField::RateSyncBeats: return rateSyncBeats.load(std::memory_order_relaxed);
    case ModField::Depth: return depth.load(std::memory_order_relaxed);
    case ModField::Phase: return phase01.load(std::memory_order_relaxed);
    case ModField::Attack: return attackMs.load(std::memory_order_relaxed);
    case ModField::Release: return releaseMs.load(std::memory_order_relaxed);
    case ModField::Decay: return decayMs.load(std::memory_order_relaxed);
    case ModField::Sustain: return sustain.load(std::memory_order_relaxed);
    case ModField::InputA: return static_cast<float>(inputA.load(std::memory_order_relaxed));
    case ModField::InputB: return static_cast<float>(inputB.load(std::memory_order_relaxed));
    case ModField::MathOffset: return mathOffset.load(std::memory_order_relaxed);
    case ModField::ScopeWindowMs: return scopeWindowMs.load(std::memory_order_relaxed);
    case ModField::ScopeSync: return static_cast<float>(scopeSync.load(std::memory_order_relaxed));
    case ModField::ScopeWindowBeats: return scopeWindowBeats.load(std::memory_order_relaxed);
    case ModField::ScopeZoom: return static_cast<float>(scopeZoom.load(std::memory_order_relaxed));
    case ModField::ScopeTrigger: return static_cast<float>(scopeTrigger.load(std::memory_order_relaxed));
    case ModField::ScopeHeight: return scopeHeight.load(std::memory_order_relaxed);
    default: break;
    }
    const int32_t i = static_cast<int32_t>(f) - kFirstCycleField;
    return i >= 0 && static_cast<size_t>(i) < cycle.size()
               ? cycle[static_cast<size_t>(i)].load(std::memory_order_relaxed)
               : 0.0f;
}

void Modulator::set(ModField f, float v) const {
    if (const int32_t i = static_cast<int32_t>(f) - kFirstCycleField; i >= 0) {
        if (static_cast<size_t>(i) >= cycle.size() || !std::isfinite(v)) return;
        const auto spec = cycleField(static_cast<int32_t>(f));
        v = std::clamp(spec.whole ? std::round(v) : v, spec.min, spec.max);
        const auto at = [&](ModField other) -> std::atomic<float>& {
            return cycle[static_cast<size_t>(static_cast<int32_t>(other) - kFirstCycleField)];
        };
        cycle[static_cast<size_t>(i)].store(v, std::memory_order_relaxed);
        // Min and Max push each other along.
        if (f == ModField::Min && at(ModField::Max).load(std::memory_order_relaxed) < v)
            at(ModField::Max).store(v, std::memory_order_relaxed);
        if (f == ModField::Max && at(ModField::Min).load(std::memory_order_relaxed) > v)
            at(ModField::Min).store(v, std::memory_order_relaxed);
        if (f == ModField::RateUnit) tempoSync.store(v < 0.5f ? 1 : 0, std::memory_order_relaxed);
        return;
    }
    switch (f) {
    case ModField::Waveform: waveform.store(static_cast<int32_t>(std::lround(v)), std::memory_order_relaxed); break;
    case ModField::TempoSync: {
        const bool sync = v > 0.5f;
        tempoSync.store(sync ? 1 : 0, std::memory_order_relaxed);
        if (sync != (get(ModField::RateUnit) < 0.5f)) cycle[0].store(sync ? 0.0f : 1.0f, std::memory_order_relaxed);
        break;
    }
    case ModField::RateHz: rateHz.store(v, std::memory_order_relaxed); break;
    case ModField::RateSyncBeats: rateSyncBeats.store(v, std::memory_order_relaxed); break;
    case ModField::Depth: // a Math node's gain runs 0..2; every other depth 0..1 (#92)
        depth.store(std::clamp(v, 0.0f, kind == ModulatorKind::Math ? 2.0f : 1.0f), std::memory_order_relaxed);
        break;
    case ModField::Phase: phase01.store(v, std::memory_order_relaxed); break;
    case ModField::Attack: attackMs.store(std::max(0.1f, v), std::memory_order_relaxed); break;
    case ModField::Release: releaseMs.store(std::max(1.0f, v), std::memory_order_relaxed); break;
    case ModField::Decay: decayMs.store(std::max(1.0f, v), std::memory_order_relaxed); break;
    case ModField::Sustain: sustain.store(std::clamp(v, 0.0f, 1.0f), std::memory_order_relaxed); break;
    case ModField::InputA: inputA.store(static_cast<int32_t>(std::lround(v)), std::memory_order_relaxed); break;
    case ModField::InputB: inputB.store(static_cast<int32_t>(std::lround(v)), std::memory_order_relaxed); break;
    case ModField::MathOffset: mathOffset.store(v, std::memory_order_relaxed); break;
    case ModField::ScopeWindowMs: scopeWindowMs.store(std::clamp(v, 50.0f, 8000.0f), std::memory_order_relaxed); break;
    case ModField::ScopeSync: scopeSync.store(v > 0.5f ? 1 : 0, std::memory_order_relaxed); break;
    case ModField::ScopeWindowBeats:
        scopeWindowBeats.store(std::clamp(v, 0.25f, 32.0f), std::memory_order_relaxed);
        break;
    case ModField::ScopeZoom: { // snap to 1 / 2 / 4 / 8
        const int z = v >= 6.0f ? 8 : v >= 3.0f ? 4 : v >= 1.5f ? 2 : 1;
        scopeZoom.store(z, std::memory_order_relaxed);
        break;
    }
    case ModField::ScopeTrigger: scopeTrigger.store(v > 0.5f ? 1 : 0, std::memory_order_relaxed); break;
    case ModField::ScopeHeight: scopeHeight.store(std::clamp(v, 76.0f, 320.0f), std::memory_order_relaxed); break;
    default: break;
    }
}

engine::ModulatorSettings Modulator::settings() const {
    const auto order = std::memory_order_relaxed;
    const auto whole = [this](ModField f) { return static_cast<int32_t>(get(f)); };
    return {.waveform = waveform.load(order),
        .tempoSync = tempoSync.load(order) != 0,
        .rateHz = rateHz.load(order),
        .rateSyncBeats = rateSyncBeats.load(order),
        .depth = depth.load(order),
        .phase = phase01.load(order),
        .attack = attackMs.load(order),
        .release = releaseMs.load(order),
        .decay = decayMs.load(order),
        .sustain = sustain.load(order),
        .mathOffset = mathOffset.load(order),
        .scopeWindowMs = scopeWindowMs.load(order),
        .scopeSync = scopeSync.load(order) != 0,
        .scopeWindowBeats = scopeWindowBeats.load(order),
        .scopeZoom = scopeZoom.load(order),
        .scopeTrigger = scopeTrigger.load(order),
        .scopeHeight = scopeHeight.load(order),
        .rateUnit = whole(ModField::RateUnit),
        .phaseUnit = whole(ModField::PhaseUnit),
        .phaseBeats = get(ModField::PhaseBeats),
        .phaseMs = get(ModField::PhaseMs),
        .retrigger = whole(ModField::Retrigger),
        .min = get(ModField::Min),
        .max = get(ModField::Max),
        .slideAfter = get(ModField::SlideAfter),
        .slideAfterUnit = whole(ModField::SlideAfterUnit),
        .slideBefore = get(ModField::SlideBefore),
        .slideBeforeUnit = whole(ModField::SlideBeforeUnit),
        .stepCount = whole(ModField::StepCount),
        .stepMode = whole(ModField::StepMode),
        .gateLength = get(ModField::GateLength),
        .wavePosition = get(ModField::WavePosition),
        .seed = whole(ModField::Seed)};
}

void Modulator::applySettings(const engine::ModulatorSettings& s) const {
    waveform.store(s.waveform, std::memory_order_relaxed);
    set(ModField::TempoSync, s.tempoSync ? 1.0f : 0.0f);
    set(ModField::RateHz, s.rateHz);
    set(ModField::RateSyncBeats, s.rateSyncBeats);
    set(ModField::Depth, s.depth);
    set(ModField::Phase, s.phase);
    set(ModField::Attack, s.attack);
    set(ModField::Release, s.release);
    set(ModField::Decay, s.decay);
    set(ModField::Sustain, s.sustain);
    if (kind == ModulatorKind::Math) set(ModField::MathOffset, s.mathOffset);
    if (!s.tempoSync) set(ModField::RateUnit, static_cast<float>(std::max(1, s.rateUnit)));
    set(ModField::PhaseUnit, static_cast<float>(s.phaseUnit));
    set(ModField::PhaseBeats, s.phaseBeats);
    set(ModField::PhaseMs, s.phaseMs);
    set(ModField::Retrigger, static_cast<float>(s.retrigger));
    set(ModField::Min, s.min);
    set(ModField::Max, s.max);
    set(ModField::SlideAfterUnit, static_cast<float>(s.slideAfterUnit));
    set(ModField::SlideAfter, s.slideAfter);
    set(ModField::SlideBeforeUnit, static_cast<float>(s.slideBeforeUnit));
    set(ModField::SlideBefore, s.slideBefore);
    set(ModField::StepCount, static_cast<float>(s.stepCount));
    set(ModField::StepMode, static_cast<float>(s.stepMode));
    set(ModField::GateLength, s.gateLength);
    set(ModField::WavePosition, s.wavePosition);
    set(ModField::Seed, static_cast<float>(s.seed));
    if (kind != ModulatorKind::Scope) return;
    set(ModField::ScopeWindowMs, s.scopeWindowMs);
    set(ModField::ScopeSync, s.scopeSync ? 1.0f : 0.0f);
    set(ModField::ScopeWindowBeats, s.scopeWindowBeats);
    set(ModField::ScopeZoom, static_cast<float>(s.scopeZoom));
    set(ModField::ScopeTrigger, static_cast<float>(s.scopeTrigger));
    set(ModField::ScopeHeight, s.scopeHeight);
}

float Modulator::mathEval(float a, float b) const {
    const float gain = live(ModField::Depth), off = live(ModField::MathOffset);
    switch (waveform.load(std::memory_order_relaxed)) {
    case 1: return a - b;          // Subtract
    case 2: return a * b;          // Multiply
    case 3: return -a;             // Invert
    case 4: return a * gain + off; // Scale (offset + gain)
    case 5: return std::min(a, b); // Min
    case 6: return std::max(a, b); // Max
    default: return a + b;         // Add
    }
}

void Modulator::updateEnv(float level, double dt) const {
    const float target = std::clamp(level, 0.0f, 1.0f);
    const float cur = envValue.load(std::memory_order_relaxed);
    const float tc = live(target > cur ? ModField::Attack : ModField::Release) * 0.001f;
    const float a = tc <= 1e-6f ? 1.0f : static_cast<float>(1.0 - std::exp(-dt / tc));
    envValue.store(cur + (target - cur) * a, std::memory_order_relaxed);
}

void Modulator::updateAdsr(bool gate, double dt) const {
    int32_t stage = adsrStage.load(std::memory_order_relaxed);
    const bool pg = prevGate.load(std::memory_order_relaxed) != 0;
    if (gate && !pg) stage = 1; // note-on  → attack
    else if (!gate && pg)
        stage = 4; // note-off → release
    prevGate.store(gate ? 1 : 0, std::memory_order_relaxed);

    auto coeff = [dt](float ms) {
        const double tc = ms * 0.001;
        return tc <= 1e-6 ? 1.0f : static_cast<float>(1.0 - std::exp(-dt / tc));
    };
    float v = envValue.load(std::memory_order_relaxed);
    const float s = live(ModField::Sustain);
    switch (stage) {
    case 1:
        v += (1.0f - v) * coeff(live(ModField::Attack));
        if (v >= 0.99f) stage = 2;
        break; // attack → 1
    case 2:
        v += (s - v) * coeff(live(ModField::Decay));
        if (std::fabs(v - s) < 1e-3f) stage = 3;
        break;            // decay → sustain
    case 3: v = s; break; // sustain
    case 4:
        v += (0.0f - v) * coeff(live(ModField::Release));
        if (v < 1e-3f) {
            v = 0.0f;
            stage = 0;
        }
        break;      // release → 0
    default: break; // idle
    }
    envValue.store(v, std::memory_order_relaxed);
    adsrStage.store(stage, std::memory_order_relaxed);
}

float Modulator::output() const {
    switch (kind) {
    case ModulatorKind::Macro: return live(ModField::Depth); // manual knob value 0..1
    case ModulatorKind::EnvFollower:
    case ModulatorKind::MidiToCv:
    case ModulatorKind::Adsr: return envValue.load(std::memory_order_relaxed) * live(ModField::Depth);
    case ModulatorKind::Math:
    case ModulatorKind::Scope: return outValue.load(std::memory_order_relaxed);
    default: return state->out.load(std::memory_order_relaxed);
    }
}

float Modulator::rate() const {
    if (state->moved.load(std::memory_order_relaxed) >> static_cast<int32_t>(ModField::RateHz) & 1)
        return shareToRate(synced(), live(ModField::RateHz));
    return (synced() ? rateSyncBeats : rateHz).load(std::memory_order_relaxed);
}

void Modulator::outputRange(float& lo, float& hi) const {
    const float amount = live(ModField::Depth);
    if (cycles()) {
        lo = std::min(live(ModField::Min), live(ModField::Max)) * amount;
        hi = std::max(live(ModField::Min), live(ModField::Max)) * amount;
    } else if (kind == ModulatorKind::Math || kind == ModulatorKind::Scope) {
        lo = -1.0f;
        hi = 1.0f;
    } else {
        lo = 0.0f;
        hi = kind == ModulatorKind::Macro ? 1.0f : amount;
    }
}

LfoShape Modulator::lfoShape(bool moving) const {
    const auto value = [&](int32_t f) {
        return moving ? live(static_cast<ModField>(f)) : get(static_cast<ModField>(f));
    };
    LfoShape s{.wave = waveform.load(std::memory_order_relaxed),
        .data = &shapeData(),
        .table = table.table.get(),
        .position = value(static_cast<int32_t>(ModField::WavePosition)),
        .warpCount = shapeData().warpCount};
    for (int32_t i = 0; i < s.warpCount; ++i)
        s.amounts[static_cast<size_t>(i)] = value(static_cast<int32_t>(ModField::WarpAmount) + i);
    return s;
}

CvLink& CvLink::operator=(const CvLink& o) {
    identity = o.identity;
    number = o.number;
    curve = o.curve;
    state = o.state; // shared, as a modulator's
    sourceOuterUid = o.sourceOuterUid;
    targetOuterUid = o.targetOuterUid;
    sourceKind = o.sourceKind;
    sourceModId = o.sourceModId;
    sourceDevice = o.sourceDevice;
    sourceParam = o.sourceParam;
    targetKind = o.targetKind;
    targetTrack = o.targetTrack;
    targetDevice = o.targetDevice;
    targetParam = o.targetParam;
    sourceChainUid = o.sourceChainUid;
    sourceSlot = o.sourceSlot;
    targetChainUid = o.targetChainUid;
    targetSlot = o.targetSlot;
    depth.store(o.depth.load(std::memory_order_relaxed), std::memory_order_relaxed);
    mode.store(o.mode.load(std::memory_order_relaxed), std::memory_order_relaxed);
    base.store(o.base.load(std::memory_order_relaxed), std::memory_order_relaxed);
    return *this;
}

} // namespace nota::detail
