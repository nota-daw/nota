// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Modulator field ranges.

#include "automation/ModFields.h"
#include "automation/ModShape.h"
#include "automation/Modulation.h"
#include "nota/engine/ModulationTypes.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <optional>

namespace nota::detail {
namespace {
// 0.01..20 Hz, and 8 dotted bars..1/64 triplet.
constexpr float kSlowestHz = 0.01f, kHzSpan = 2000.0f;
constexpr float kLongestBeats = 48.0f, kBeatsSpan = 1152.0f;
} // namespace

CycleFieldSpec cycleField(int32_t field) {
    switch (static_cast<ModField>(field)) {
    case ModField::RateUnit: return {0, 0, 4, true};
    case ModField::PhaseUnit: return {0, 0, 3, true};
    case ModField::PhaseBeats: return {0, 0, 128, false};
    case ModField::PhaseMs: return {0, 0, 100000, false};
    case ModField::Retrigger: return {3, 0, 3, true};
    case ModField::Min: return {-1, -1, 1, false};
    case ModField::Max: return {1, -1, 1, false};
    case ModField::SlideAfter:
    case ModField::SlideBefore: return {0, 0, kSlideMaxMs, false};
    case ModField::SlideAfterUnit:
    case ModField::SlideBeforeUnit: return {0, 0, 3, true};
    case ModField::StepCount: return {16, 1, engine::kModSteps, true};
    case ModField::StepMode: return {0, 0, 2, true};
    case ModField::GateLength: return {0.5f, 0, 1, false};
    case ModField::WavePosition: return {0, 0, 1, false};
    case ModField::Seed: return {0, 0, 16777215, true}; // what a float holds exactly
    default: return {0, -1, 1, false};
    }
}

float rateToShare(bool synced, float rate) {
    const float r = std::max(rate, 1e-6f);
    return std::clamp(
        synced ? std::log(kLongestBeats / r) / std::log(kBeatsSpan) : std::log(r / kSlowestHz) / std::log(kHzSpan),
        0.0f, 1.0f);
}

float shareToRate(bool synced, float share) {
    return synced ? kLongestBeats * std::pow(kBeatsSpan, -share) : kSlowestHz * std::pow(kHzSpan, share);
}

std::optional<ModulationRange> modulationRange(const Modulator& mod, int32_t field) {
    using F = ModField;
    using R = ModulationRange;
    using K = ModulatorKind;
    const auto f = static_cast<F>(field);
    const K k = mod.kind;
    if (k == K::Scope) return std::nullopt;
    if (f == F::Depth) return R{0.0f, k == K::Math ? 2.0f : 1.0f};
    if (mod.cycles()) {
        switch (f) {
        case F::RateHz:
        case F::Phase: return R{};
        case F::Min:
        case F::Max: return R{-1.0f, 1.0f};
        case F::SlideAfter:
        case F::SlideBefore: {
            if (k != K::Random) return std::nullopt;
            const float unit = mod.get(f == F::SlideAfter ? F::SlideAfterUnit : F::SlideBeforeUnit);
            return R{0.0f, unit < 0.5f ? 1.0f : unit < 1.5f ? kSlideMaxBeats : kSlideMaxMs};
        }
        case F::GateLength: return k == K::Steps ? std::optional(R{}) : std::nullopt;
        case F::WavePosition: return k == K::LFO ? std::optional(R{}) : std::nullopt;
        default: break;
        }
        const int32_t warp = field - static_cast<int32_t>(F::WarpAmount);
        if (k == K::LFO && mod.shape && warp >= 0 && warp < mod.shape->warpCount)
            return R{warpIsBipolar(mod.shape->warps[static_cast<size_t>(warp)]) ? -1.0f : 0.0f, 1.0f};
        return std::nullopt;
    }
    switch (f) {
    case F::Attack:
        return k == K::Adsr                              ? std::optional(R{0.1f, 2000.0f})
               : k == K::EnvFollower || k == K::MidiToCv ? std::optional(R{0.1f, 500.0f})
                                                         : std::nullopt;
    case F::Release:
        return k == K::Adsr          ? std::optional(R{1.0f, 4000.0f})
               : k == K::EnvFollower ? std::optional(R{1.0f, 2000.0f})
                                     : std::nullopt;
    case F::Decay: return k == K::Adsr ? std::optional(R{1.0f, 2000.0f}) : std::nullopt;
    case F::Sustain: return k == K::Adsr ? std::optional(R{}) : std::nullopt;
    case F::MathOffset: return k == K::Math ? std::optional(R{-1.0f, 1.0f}) : std::nullopt;
    default: return std::nullopt;
    }
}

} // namespace nota::detail
