// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once
#include <array>
#include <cstddef>
namespace nota::devices {
struct AllpassHilbert {
    std::array<float, 4> ax1{}, ax2{}, ay1{}, ay2{};
    std::array<float, 4> bx1{}, bx2{}, by1{}, by2{};
    float delayA = 0.0f;
    void reset() noexcept {
        ax1.fill(0.0f);
        ax2.fill(0.0f);
        ay1.fill(0.0f);
        ay2.fill(0.0f);
        bx1.fill(0.0f);
        bx2.fill(0.0f);
        by1.fill(0.0f);
        by2.fill(0.0f);
        delayA = 0.0f;
    }
    void process(float x, float& realOut, float& imagOut) noexcept;
};

inline void AllpassHilbert::process(float x, float& realOut, float& imagOut) noexcept {
    // Olli Niemitalo 2nd-order halfband allpass sections: H_k(z) = (c_k - z^-2) / (1 - c_k * z^-2),
    // with 1-sample relative delay (z^-1) on branch A so branch B and z^-1*A stay at 90 deg +/- 0.5 deg across 20 Hz..20 kHz.
    static constexpr std::array<float, 4> kHilbA{
        0.6923878f * 0.6923878f,
        0.9360654322959f * 0.9360654322959f,
        0.9882295226860f * 0.9882295226860f,
        0.9987488452737f * 0.9987488452737f,
    };
    static constexpr std::array<float, 4> kHilbB{
        0.4021921162426f * 0.4021921162426f,
        0.8561710882420f * 0.8561710882420f,
        0.9722909545651f * 0.9722909545651f,
        0.9952884791278f * 0.9952884791278f,
    };
    float a = x;
    float b = x;
    for (std::size_t i = 0; i < 4; ++i) {
        const float ya = kHilbA[i] * (a + ay2[i]) - ax2[i];
        ax2[i] = ax1[i];
        ax1[i] = a;
        ay2[i] = ay1[i];
        ay1[i] = ya;
        a = ya;

        const float yb = kHilbB[i] * (b + by2[i]) - bx2[i];
        bx2[i] = bx1[i];
        bx1[i] = b;
        by2[i] = by1[i];
        by1[i] = yb;
        b = yb;
    }
    realOut = b;
    imagOut = delayA;
    delayA = a;
}

} // namespace nota::devices
