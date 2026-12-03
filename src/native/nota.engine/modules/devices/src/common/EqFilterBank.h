// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// EqFilterBank — shared analog-matched (Vicanek) 10-shape, 6..96 dB/oct + Brickwall filter builder
// and response evaluator shared by Nota EQ-8 and Nota Dynamic EQ-8.

#pragma once

#include <nota/dsp/primitives/BiquadCascade.h>
#include <nota/dsp/rt/RtAttributes.h>

#include <cstdint>

namespace nota::devices {

struct EqFilterBank {
    static constexpr int kMaxSections = dsp::BiquadCascade::kMaxSections; // 12 stages (up to 144 dB/oct Brickwall)
    static constexpr int kNumShapes = 10;
    static constexpr int kNumSlopes = 9;

    enum Shape {
        LowCut = 0,
        LowShelf = 1,
        Bell = 2,
        Notch = 3,
        HighShelf = 4,
        HighCut = 5,
        BandPass = 6,
        TiltShelf = 7,
        FlatTilt = 8,
        AllPass = 9,
    };

    // Legacy slope IDs 0..2 preserved for session/preset compatibility.
    enum SlopeId {
        Slope12 = 0,
        Slope24 = 1,
        Slope48 = 2,
        Slope6 = 3,
        Slope18 = 4,
        Slope36 = 5,
        Slope72 = 6,
        Slope96 = 7,
        SlopeBrickwall = 8,
    };

    enum ChannelRoute {
        ChStereo = 0,
        ChMid = 1,
        ChSide = 2,
        ChLeft = 3,
        ChRight = 4,
    };

    static dsp::BiquadChannel routing(int ch) noexcept;
    static bool shapeUsesGain(int type) noexcept;
    static bool shapeUsesQ(int type) noexcept;
    static int slopeDbPerOct(int slope) noexcept;

    /// Build `1..kMaxSections` zero-latency analog-matched biquads into `out`.
    static int buildBand(
        dsp::BiquadCoeffs* out, int type, int slope, double sr, double f0, double gainDb, double q) NOTA_RT_SAFE;

    /// Build audition bandpass/cut sections for soloing a band (returns 0 if full-band passthrough).
    static int buildSoloBand(dsp::BiquadCoeffs* out, int type, int slope, double sr, double f0, double q) NOTA_RT_SAFE;

    /// Audition a solo band over an interleaved stereo buffer, isolating its routed channel component.
    static void processSoloBlock(dsp::BiquadCascade& cascade, int& lastSoloKey, float* buf, int32_t frames, int soloIdx,
        int ty, int sl, int ch, double sr, double f0, double q) NOTA_RT_SAFE;

    /// Build a single 2nd-order filter section for quick evaluation or modulation.
    static dsp::BiquadCoeffs buildOne(int type, double sr, double f0, double gainDb, double q) NOTA_RT_SAFE;

    /// Complex magnitude squared |H(e^{jw})|^2 and dB magnitude for one or more sections.
    static double magSq(const dsp::BiquadCoeffs& k, double w) NOTA_RT_SAFE;
    static double magDb(const dsp::BiquadCoeffs& k, double w) NOTA_RT_SAFE;
    static double bandMagDb(const dsp::BiquadCoeffs* secs, int n, double w) NOTA_RT_SAFE;

    /// Log-spaced perceptual stereo magnitude average across 20 Hz .. min(20 kHz, 0.45*sr) in dB.
    static double averageDb(const bool* on, const int* ty, const int* ch, const dsp::BiquadCoeffs (*c)[kMaxSections],
        const int* nSec, int bands, double sr) NOTA_RT_SAFE;

    /// Write mid-summed interleaved stereo frames (optionally scaled) into a power-of-two analyzer ring buffer.
    static void writeMidRing(
        float* ring, uint32_t mask, uint32_t w0, const float* buf, int32_t frames, float gain = 1.0f) noexcept;

    /// Zero-fill `frames` slots (clamped safely to ring capacity) in a power-of-two analyzer ring buffer.
    static void clearRing(float* ring, uint32_t mask, uint32_t w0, int32_t frames) noexcept;
};

} // namespace nota::devices
