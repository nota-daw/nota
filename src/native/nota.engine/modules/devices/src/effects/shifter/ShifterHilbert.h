// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Double-precision elliptic allpass Hilbert transformers for SSB frequency shifting
// and ripple-free analytic envelope detection.
#pragma once
#include <array>
#include <cmath>
#include <cstddef>

namespace nota::devices::shifter {

namespace detail {
inline double flushDenormal(double v) noexcept {
    return std::abs(v) < 1e-30 ? 0.0 : v;
}
} // namespace detail

// 8+8 2nd-order halfband allpass sections (Gazsi/Ansari elliptic design, f0 = 0.0002):
// H_k(z) = (c_k - z^-2) / (1 - c_k * z^-2) with 1-sample relative delay on branch A.
// Maintains 90 deg +/- 0.0095 deg (> 81.6 dB image rejection) across [0.0002..0.4998] * fs
// (~19 Hz..48 kHz at 96 kHz / 2x oversampled 48 kHz).
struct PrecisionHilbert {
    static constexpr std::size_t kSections = 8;
    std::array<double, kSections> ax1{}, ax2{}, ay1{}, ay2{};
    std::array<double, kSections> bx1{}, bx2{}, by1{}, by2{};
    double delayA = 0.0;

    void reset() noexcept {
        ax1.fill(0.0);
        ax2.fill(0.0);
        ay1.fill(0.0);
        ay2.fill(0.0);
        bx1.fill(0.0);
        bx2.fill(0.0);
        by1.fill(0.0);
        by2.fill(0.0);
        delayA = 0.0;
    }

    void process(double x, double& realOut, double& imagOut) noexcept {
        static constexpr std::array<double, kSections> kA{
            0.20546595002851156,
            0.565575840272738,
            0.80803227418707779,
            0.92301942362156042,
            0.97036150012211009,
            0.9888638205243423,
            0.99611255463515269,
            0.99937978271257288,
        };
        static constexpr std::array<double, kSections> kB{
            0.057436547258039469,
            0.3906780873542422,
            0.70604249848054912,
            0.87752295894674126,
            0.95207830613398303,
            0.9817682388914819,
            0.99329558572060883,
            0.9979895720456069,
        };
        double a = x;
        double b = x;
        for (std::size_t i = 0; i < kSections; ++i) {
            const double ya = detail::flushDenormal(kA[i] * (a + ay2[i]) - ax2[i]);
            ax2[i] = ax1[i];
            ax1[i] = a;
            ay2[i] = ay1[i];
            ay1[i] = ya;
            a = ya;

            const double yb = detail::flushDenormal(kB[i] * (b + by2[i]) - bx2[i]);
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
};

// Lightweight 4+4 double-precision halfband allpass Hilbert (f0 = 0.00035, ~17 Hz @ 48 kHz)
// used by the envelope follower for ripple-free analytic magnitude detection.
struct EnvelopeHilbert {
    static constexpr std::size_t kSections = 4;
    std::array<double, kSections> ax1{}, ax2{}, ay1{}, ay2{};
    std::array<double, kSections> bx1{}, bx2{}, by1{}, by2{};
    double delayA = 0.0;

    void reset() noexcept {
        ax1.fill(0.0);
        ax2.fill(0.0);
        ay1.fill(0.0);
        ay2.fill(0.0);
        bx1.fill(0.0);
        bx2.fill(0.0);
        by1.fill(0.0);
        by2.fill(0.0);
        delayA = 0.0;
    }

    float magnitude(float x) noexcept {
        static constexpr std::array<double, kSections> kA{
            0.501194104321,
            0.889629483483,
            0.98043618794,
            0.997996348427,
        };
        static constexpr std::array<double, kSections> kB{
            0.172151800899,
            0.753298384745,
            0.952879810034,
            0.992344153085,
        };
        double a = static_cast<double>(x);
        double b = a;
        for (std::size_t i = 0; i < kSections; ++i) {
            const double ya = detail::flushDenormal(kA[i] * (a + ay2[i]) - ax2[i]);
            ax2[i] = ax1[i];
            ax1[i] = a;
            ay2[i] = ay1[i];
            ay1[i] = ya;
            a = ya;

            const double yb = detail::flushDenormal(kB[i] * (b + by2[i]) - bx2[i]);
            bx2[i] = bx1[i];
            bx1[i] = b;
            by2[i] = by1[i];
            by1[i] = yb;
            b = yb;
        }
        const double re = b;
        const double im = delayA;
        delayA = a;
        return static_cast<float>(std::hypot(re, im));
    }
};

} // namespace nota::devices::shifter
