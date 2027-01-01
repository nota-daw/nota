// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "automation/Modulation.h"
#include "nota/engine/ModulationTypes.h"
#include <nota/math/Constants.h>
#include <cstdint>
#include <cstddef>
#include <cmath>
#include <atomic>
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
    cycles.store(o.cycles.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeWindowMs.store(o.scopeWindowMs.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeSync.store(o.scopeSync.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeWindowBeats.store(o.scopeWindowBeats.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeZoom.store(o.scopeZoom.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeTrigger.store(o.scopeTrigger.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scopeHeight.store(o.scopeHeight.load(std::memory_order_relaxed), std::memory_order_relaxed);
    scope = o.scope; // shared: snapshot copies keep recording into the same history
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
    }
    return 0.0f;
}

void Modulator::set(ModField f, float v) const {
    switch (f) {
    case ModField::Waveform: waveform.store(static_cast<int32_t>(std::lround(v)), std::memory_order_relaxed); break;
    case ModField::TempoSync: tempoSync.store(v > 0.5f ? 1 : 0, std::memory_order_relaxed); break;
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
    }
}

engine::ModulatorSettings Modulator::settings() const {
    const auto order = std::memory_order_relaxed;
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
        .scopeHeight = scopeHeight.load(order)};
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
    if (kind != ModulatorKind::Scope) return;
    set(ModField::ScopeWindowMs, s.scopeWindowMs);
    set(ModField::ScopeSync, s.scopeSync ? 1.0f : 0.0f);
    set(ModField::ScopeWindowBeats, s.scopeWindowBeats);
    set(ModField::ScopeZoom, static_cast<float>(s.scopeZoom));
    set(ModField::ScopeTrigger, static_cast<float>(s.scopeTrigger));
    set(ModField::ScopeHeight, s.scopeHeight);
}

float Modulator::mathEval(float a, float b) const {
    const float gain = depth.load(std::memory_order_relaxed), off = mathOffset.load(std::memory_order_relaxed);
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
    const float tc =
        (target > cur ? attackMs.load(std::memory_order_relaxed) : releaseMs.load(std::memory_order_relaxed)) * 0.001f;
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
    const float s = sustain.load(std::memory_order_relaxed);
    switch (stage) {
    case 1:
        v += (1.0f - v) * coeff(attackMs.load(std::memory_order_relaxed));
        if (v >= 0.99f) stage = 2;
        break; // attack → 1
    case 2:
        v += (s - v) * coeff(decayMs.load(std::memory_order_relaxed));
        if (std::fabs(v - s) < 1e-3f) stage = 3;
        break;            // decay → sustain
    case 3: v = s; break; // sustain
    case 4:
        v += (0.0f - v) * coeff(releaseMs.load(std::memory_order_relaxed));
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

float Modulator::eval(double beat, double timeSec) const {
    if (kind == ModulatorKind::Math || kind == ModulatorKind::Scope)
        return outValue.load(std::memory_order_relaxed); // precomputed each block (Scope = pass-through)
    if (kind == ModulatorKind::Macro) return depth.load(std::memory_order_relaxed); // manual knob value 0..1
    if (kind == ModulatorKind::EnvFollower || kind == ModulatorKind::MidiToCv || kind == ModulatorKind::Adsr)
        return envValue.load(std::memory_order_relaxed) * depth.load(std::memory_order_relaxed);
    double cyc = cycles.load(std::memory_order_relaxed);
    if (!std::isnan(cyc)) {
        // the rate is automated: how far it has run is already worked out
    } else if (tempoSync.load(std::memory_order_relaxed)) {
        const float rb = rateSyncBeats.load(std::memory_order_relaxed);
        cyc = rb > 1e-6f ? beat / static_cast<double>(rb) : 0.0;
    } else {
        cyc = timeSec * static_cast<double>(rateHz.load(std::memory_order_relaxed));
    }
    double p = cyc + static_cast<double>(phase01.load(std::memory_order_relaxed));
    p -= std::floor(p); // [0,1)
    float w;
    switch (waveform.load(std::memory_order_relaxed)) {
    case 1: w = 1.0f - 4.0f * std::fabs(static_cast<float>(p) - 0.5f); break; // triangle
    case 2: w = 2.0f * static_cast<float>(p) - 1.0f; break;                   // saw
    case 3: w = p < 0.5 ? 1.0f : -1.0f; break;                                // square
    case 4: {                                                                 // random (sample & hold)
        uint32_t n = static_cast<uint32_t>(static_cast<int64_t>(std::floor(cyc)));
        n ^= n >> 16;
        n *= 0x7feb352dU;
        n ^= n >> 15;
        n *= 0x846ca68bU;
        n ^= n >> 16;
        w = static_cast<float>(static_cast<double>(n) / 4294967295.0) * 2.0f - 1.0f;
        break;
    }
    default: w = std::sin(static_cast<float>(p) * nota::math::tau<float>); break; // sine
    }
    return w * depth.load(std::memory_order_relaxed);
}

CvLink& CvLink::operator=(const CvLink& o) {
    identity = o.identity;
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
