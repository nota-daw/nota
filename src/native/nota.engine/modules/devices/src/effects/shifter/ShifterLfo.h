// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// One deterministic bipolar waveform model for rendering and the device card.
#pragma once
#include "ShifterParams.h"
#include "common/SongLfoClock.h"
#include <nota/math/Constants.h>
#include <algorithm>
#include <cmath>
#include <cstdint>
namespace nota::devices::shifter {
struct Lfo {
    int wave;
    bool spinning;
    double duty, phase, spin, offset;
    float width;
    explicit Lfo(const Values& p)
        : wave(static_cast<int>(std::lround(p[Wave] * 9))), spinning(wave < 8 && p[SpinMode] >= .5f),
          duty(.01 + .98 * p[Duty]), phase(p[Phase]), spin(spinning ? .5 * p[Spin] : 0),
          offset(p[Sync] >= .5f ? p[Offset] : 0), width(p[Width]) {}

    float at(double cycles, bool right) const {
        const double t = cycles + offset + (right && wave != 9 && !spinning ? phase : 0);
        const double whole = std::floor(t);
        const auto n = static_cast<int64_t>(whole);
        const double f = t - whole;
        const double x = f < duty ? .5 * f / duty : .5 + .5 * (f - duty) / (1 - duty);
        const float tri = static_cast<float>(1 - 4 * std::abs(x - .5));
        switch (wave) {
        case 0: return static_cast<float>(-std::cos(math::tau<double> * x));
        case 1: return tri;
        case 2: return tri * (1.5f - .5f * tri * tri);
        case 3:
        case 4: {
            const float levels = wave == 3 ? 7.f : 15.f;
            return 2 * std::round(.5f * (tri + 1) * levels) / levels - 1;
        }
        case 5: return static_cast<float>(2 * x - 1);
        case 6: return static_cast<float>(1 - 2 * x);
        case 7: return x < .5 ? 1.f : -1.f;
        case 8:
            return std::lerp(
                SongLfoClock::shValue(n), SongLfoClock::shValue(n + 1), static_cast<float>(x * x * (3 - 2 * x)));
        default: {
            const float l = SongLfoClock::shValue(n, 0);
            if (!right) return l;
            const float r = SongLfoClock::shValue(n, 1);
            return std::lerp(l, r, width);
        }
        }
    }
};
} // namespace nota::devices::shifter
