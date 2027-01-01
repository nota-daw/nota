// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// An LFO's shape (specs/170): a preset, drawn points or a wavetable frame, then its warps in order.

#pragma once

#include "nota/engine/ModulationTypes.h"

#include <array>
#include <cstdint>

namespace nota::dsp {
struct WavetableAsset;
}

namespace nota::detail {

enum LfoWave : int32_t { LfoSine = 0, LfoTriangle, LfoSaw, LfoSquare, LfoRandom, LfoDrawn, LfoTable };

struct LfoShape {
    int32_t wave = LfoSine;
    const engine::ModulatorShape* data = nullptr; // points and warp kinds
    const dsp::WavetableAsset* table = nullptr;
    float position = 0.0f;
    float random = 0.0f; // this cycle's value of the random wave, -1..1
    int32_t warpCount = 0;
    std::array<float, engine::kModWarps> amounts{};

    // -1..1 at a place 0..1 in the cycle, before any warp.
    float source(float p) const;
};

// The part of a chain up to its last Smooth, which needs the shape's neighbourhood. Drawn again only
// when something it depends on changes. Owned by the one thread that reads the shape.
struct LfoSmoothed {
    static constexpr int32_t kSize = 512;
    uint64_t key = 0;
    std::array<float, kSize> values{}, scratch{};
};

// -1..1 at a place 0..1, after every warp.
float lfoShapeAt(const LfoShape& shape, float p, LfoSmoothed& smoothed);

// What a modulator without a shape of its own uses: a triangle to start drawing from, no warps and
// the pattern a new Steps plays.
const engine::ModulatorShape& plainShape();

// A warp's amount runs 0..1, or -1..1 for the two that lean either way.
constexpr bool warpIsBipolar(int32_t kind) {
    return kind == static_cast<int32_t>(engine::ModWarp::Bend) || kind == static_cast<int32_t>(engine::ModWarp::Skew);
}

} // namespace nota::detail
