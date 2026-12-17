// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Math and conversions (research R16). Stateless; the arithmetic itself (sin, tanh, clamp,
// min, max…) is opcodes, so only the helpers that are not one instruction live here.

#include "intrinsics/IntrinsicRegistry.h"

#include <cmath>

namespace nota::customdevice {

namespace {

void mix(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    out[0] = in[0] + (in[1] - in[0]) * in[2];
}
void dbToGain(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    out[0] = std::pow(10.0, in[0] / 20.0);
}
void gainToDb(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    const double g = std::fabs(in[0]);
    out[0] = g <= 1e-6 ? -120.0 : 20.0 * std::log10(g);
}
void midiToHz(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    out[0] = 440.0 * std::exp2((in[0] - 69.0) / 12.0);
}
void hzToMidi(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    out[0] = in[0] <= 0.0 ? 0.0 : 69.0 + 12.0 * std::log2(in[0] / 440.0);
}
void cents2ratio(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    out[0] = std::exp2(in[0] / 1200.0);
}
void sign(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    out[0] = in[0] > 0.0 ? 1.0 : in[0] < 0.0 ? -1.0 : 0.0;
}

} // namespace

void registerMath(IntrinsicRegistry& r) {
    r.add("math", "mix", {{"a"}, {"b"}, {"amount"}}, 1, 0, 2, mix, "Blend from a (amount 0) to b (amount 1).");
    r.add("math", "dbToGain", {{"db"}}, 1, 0, 2, dbToGain, "Decibels to a gain factor.");
    r.add("math", "gainToDb", {{"gain"}}, 1, 0, 2, gainToDb, "A gain factor to decibels (−120 for silence).");
    r.add("math", "midiToHz", {{"note"}}, 1, 0, 2, midiToHz, "A MIDI note number to its frequency in Hz.");
    r.add("math", "hzToMidi", {{"hz"}}, 1, 0, 2, hzToMidi, "A frequency in Hz to a MIDI note number.");
    r.add("math", "cents2ratio", {{"cents"}}, 1, 0, 2, cents2ratio, "Cents to a frequency ratio.");
    r.add("math", "sign", {{"x"}}, 1, 0, 1, sign, "−1, 0 or 1.");
}

} // namespace nota::customdevice
