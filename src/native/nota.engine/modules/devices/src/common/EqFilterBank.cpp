// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "common/EqFilterBank.h"

#include <nota/dsp/primitives/BiquadCascade.h>
#include <nota/dsp/rt/RtAttributes.h>
#include <nota/math/Constants.h>

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::devices {
namespace {

constexpr double kMinW0 = 1.0e-4;
constexpr double kMaxRatio = 0.49;

double clampW0(double sr, double f0) NOTA_RT_SAFE {
    const double safeSr = sr > 1.0 ? sr : 44100.0;
    const double r = std::clamp(f0 / safeSr, 1.0e-5, kMaxRatio);
    return std::max(kMinW0, math::tau<double> * r);
}

void vicanekDen(double w0, double q, double& a1, double& a2) NOTA_RT_SAFE {
    const double qq = std::max(q, 0.025);
    const double inv2Q = 0.5 / qq;
    const double e1 = std::exp(-inv2Q * w0);
    if (inv2Q <= 1.0) {
        a1 = -2.0 * e1 * std::cos(std::sqrt(1.0 - inv2Q * inv2Q) * w0);
    } else {
        a1 = -2.0 * e1 * std::cosh(std::sqrt(inv2Q * inv2Q - 1.0) * w0);
    }
    a2 = e1 * e1;
}

dsp::BiquadCoeffs finalizeFromB012(double a1, double a2, double B0, double B1, double B2) NOTA_RT_SAFE {
    const double s0 = std::sqrt(std::max(B0, 1.0e-30));
    const double s1 = std::sqrt(std::max(B1, 1.0e-30));
    const double W = 0.5 * (s0 + s1);
    const double D = 0.5 * (s0 - s1);
    const double clampedB2 = std::max(B2, -0.999999 * W * W);
    const double b0 = 0.5 * (W + std::sqrt(std::max(0.0, W * W + clampedB2)));
    const double b2 = W - b0;
    const double b1 = D;
    return {b0, b1, b2, a1, a2};
}

dsp::BiquadCoeffs firstOrderLP(double sr, double f0) NOTA_RT_SAFE {
    const double w0 = clampW0(sr, f0);
    const double k = std::tan(0.5 * w0);
    const double a0 = 1.0 + k;
    return {k / a0, k / a0, 0.0, (k - 1.0) / a0, 0.0};
}

dsp::BiquadCoeffs firstOrderHP(double sr, double f0) NOTA_RT_SAFE {
    const double w0 = clampW0(sr, f0);
    const double k = std::tan(0.5 * w0);
    const double a0 = 1.0 + k;
    return {1.0 / a0, -1.0 / a0, 0.0, (k - 1.0) / a0, 0.0};
}

dsp::BiquadCoeffs firstOrderLowShelf(double sr, double f0, double gainDb) NOTA_RT_SAFE {
    if (std::fabs(gainDb) < 1.0e-6) return {};
    const double w0 = clampW0(sr, f0);
    const double G = std::pow(10.0, gainDb / 20.0);
    const double sg = std::sqrt(G);
    const double k = std::tan(0.5 * w0);
    const double a0 = 1.0 + k / sg;
    return {(1.0 + k * sg) / a0, (k * sg - 1.0) / a0, 0.0, (k / sg - 1.0) / a0, 0.0};
}

dsp::BiquadCoeffs vicanekLowpass(double sr, double f0, double q) NOTA_RT_SAFE {
    const double w0 = clampW0(sr, f0);
    double a1 = 0.0, a2 = 0.0;
    vicanekDen(w0, q, a1, a2);
    const double A0 = (1.0 + a1 + a2) * (1.0 + a1 + a2);
    const double A1 = (1.0 - a1 + a2) * (1.0 - a1 + a2);
    const double A2 = -4.0 * a2;
    const double qq = std::max(q, 0.025);
    // Keep the midpoint fit below pi/2 unless heavily resonant, avoiding near-Nyquist zero-pinch notches.
    const double resT = std::clamp((qq - 1.8) / 2.5, 0.0, 1.0);
    const double wFit = std::min(w0, 0.5 * math::pi<double> + resT * (w0 - 0.5 * math::pi<double>));
    const double phi1 = std::sin(0.5 * wFit);
    const double s1 = phi1 * phi1;
    const double s0 = 1.0 - s1;
    const double s2 = std::max(4.0 * s0 * s1, 1.0e-18);
    const double uFit = wFit / w0;
    const double uFit2 = uFit * uFit;
    const double haFit2 = 1.0 / ((1.0 - uFit2) * (1.0 - uFit2) + uFit2 / (qq * qq));
    const double uNyq = math::pi<double> / w0;
    const double uNyq2 = uNyq * uNyq;
    const double haNyq2 = 1.0 / ((1.0 - uNyq2) * (1.0 - uNyq2) + uNyq2 / (qq * qq));
    const double B0 = A0;
    const double B1 = A1 * haNyq2;
    const double numRes = haFit2 * (A0 * s0 + A1 * s1 + A2 * s2);
    const double B2 = (numRes - B0 * s0 - B1 * s1) / s2;
    return finalizeFromB012(a1, a2, B0, B1, B2);
}

dsp::BiquadCoeffs vicanekHighpass(double sr, double f0, double q) NOTA_RT_SAFE {
    const double w0 = clampW0(sr, f0);
    double a1 = 0.0, a2 = 0.0;
    vicanekDen(w0, q, a1, a2);
    const double A0 = (1.0 + a1 + a2) * (1.0 + a1 + a2);
    const double A1 = (1.0 - a1 + a2) * (1.0 - a1 + a2);
    const double A2 = -4.0 * a2;
    const double half = std::sin(0.5 * w0);
    const double s1 = std::max(half * half, 1.0e-12);
    const double s0 = 1.0 - s1;
    const double s2 = 4.0 * s0 * s1;
    const double denW0 = std::max(A0 * s0 + A1 * s1 + A2 * s2, 1.0e-24);
    const double b0 = std::max(q, 0.025) * std::sqrt(denW0) / (4.0 * s1);
    return {b0, -2.0 * b0, b0, a1, a2};
}

dsp::BiquadCoeffs vicanekBandpass(double sr, double f0, double q) NOTA_RT_SAFE {
    const double w0 = clampW0(sr, f0);
    double a1 = 0.0, a2 = 0.0;
    vicanekDen(w0, q, a1, a2);
    const double A0 = (1.0 + a1 + a2) * (1.0 + a1 + a2);
    const double A1 = (1.0 - a1 + a2) * (1.0 - a1 + a2);
    const double A2 = -4.0 * a2;
    const double half = std::sin(0.5 * w0);
    const double s1 = half * half;
    const double s0 = 1.0 - s1;
    const double s2 = 4.0 * s0 * s1;
    const double denW0 = std::max(A0 * s0 + A1 * s1 + A2 * s2, 1.0e-24);
    const double sw = std::max(std::sin(w0), 1.0e-6);
    const double b0 = std::sqrt(denW0) / (2.0 * sw);
    return {b0, 0.0, -b0, a1, a2};
}

dsp::BiquadCoeffs vicanekBell(double sr, double f0, double gainDb, double q) NOTA_RT_SAFE {
    if (std::fabs(gainDb) < 1.0e-6) return {};
    const bool cut = gainDb < 0.0;
    const double G = std::pow(10.0, std::fabs(gainDb) / 20.0);
    const double qq = std::max(q, 0.025);
    const double w0 = clampW0(sr, f0);
    double a1 = 0.0, a2 = 0.0;
    vicanekDen(w0, qq, a1, a2);
    const double A0 = (1.0 + a1 + a2) * (1.0 + a1 + a2);
    const double A1 = (1.0 - a1 + a2) * (1.0 - a1 + a2);
    const double A2 = -4.0 * a2;
    const double half = std::sin(0.5 * w0);
    const double s1 = half * half;
    const double s0 = 1.0 - s1;
    const double s2 = std::max(4.0 * s0 * s1, 1.0e-18);
    const double u = math::pi<double> / std::max(w0, 1.0e-6);
    const double u2 = u * u;
    const double base = (1.0 - u2) * (1.0 - u2);
    const double B0 = A0;
    const double B1 = A1 * (base + (G * u / qq) * (G * u / qq)) / std::max(base + (u / qq) * (u / qq), 1.0e-18);
    const double B2 = (G * G * (A0 * s0 + A1 * s1 + A2 * s2) - B0 * s0 - B1 * s1) / s2;
    const dsp::BiquadCoeffs c = finalizeFromB012(a1, a2, B0, B1, B2);
    if (!cut) return c;
    return {1.0 / c.b0, c.a1 / c.b0, c.a2 / c.b0, c.b1 / c.b0, c.b2 / c.b0};
}

dsp::BiquadCoeffs vicanekLowShelf(double sr, double f0, double gainDb, double q) NOTA_RT_SAFE {
    if (std::fabs(gainDb) < 1.0e-6) return {};
    const bool cut = gainDb < 0.0;
    const double G = std::pow(10.0, std::fabs(gainDb) / 20.0);
    const double g4 = std::pow(G, 0.25);
    const double qq = std::clamp(q, 0.1, 20.0);
    const double w0 = clampW0(sr, f0);
    const double wp = w0 / g4;
    double a1 = 0.0, a2 = 0.0;
    vicanekDen(wp, qq, a1, a2);
    const double A0 = (1.0 + a1 + a2) * (1.0 + a1 + a2);
    const double A1 = (1.0 - a1 + a2) * (1.0 - a1 + a2);
    const double A2 = -4.0 * a2;
    const auto ha2 = [&](double w) noexcept {
        const double rz = w / (w0 * g4);
        const double rp = w / wp;
        const double num = (1.0 - rz * rz) * (1.0 - rz * rz) + (rz / qq) * (rz / qq);
        const double den = (1.0 - rp * rp) * (1.0 - rp * rp) + (rp / qq) * (rp / qq);
        return (G * G) * num / std::max(den, 1.0e-24);
    };
    const double B0 = A0 * G * G;
    const double B1 = A1 * ha2(math::pi<double>);
    const double half = std::sin(0.5 * w0);
    const double s1 = half * half;
    const double s0 = 1.0 - s1;
    const double s2 = std::max(4.0 * s0 * s1, 1.0e-18);
    const double B2 = (ha2(w0) * (A0 * s0 + A1 * s1 + A2 * s2) - B0 * s0 - B1 * s1) / s2;
    const dsp::BiquadCoeffs c = finalizeFromB012(a1, a2, B0, B1, B2);
    if (!cut) return c;
    return {1.0 / c.b0, c.a1 / c.b0, c.a2 / c.b0, c.b1 / c.b0, c.b2 / c.b0};
}

dsp::BiquadCoeffs vicanekHighShelf(double sr, double f0, double gainDb, double q) NOTA_RT_SAFE {
    if (std::fabs(gainDb) < 1.0e-6) return {};
    dsp::BiquadCoeffs c = vicanekLowShelf(sr, f0, -gainDb, q);
    const double G = std::pow(10.0, gainDb / 20.0);
    c.b0 *= G;
    c.b1 *= G;
    c.b2 *= G;
    return c;
}

dsp::BiquadCoeffs vicanekTiltShelf(double sr, double f0, double gainDb, double q) NOTA_RT_SAFE {
    if (std::fabs(gainDb) < 1.0e-6) return {};
    dsp::BiquadCoeffs c = vicanekHighShelf(sr, f0, gainDb, q);
    const double midScale = std::pow(10.0, -gainDb / 40.0);
    c.b0 *= midScale;
    c.b1 *= midScale;
    c.b2 *= midScale;
    return c;
}

int butterworthAnglesForOrder(int order, double* qOut, bool& hasFirstOrder) NOTA_RT_SAFE {
    hasFirstOrder = (order & 1) != 0;
    const int pairs = order / 2;
    for (int k = 0; k < pairs; ++k) {
        const double angle = math::pi<double> * (2 * k + 1 + (hasFirstOrder ? 1 : 0)) / (2.0 * order);
        qOut[k] = 0.5 / std::cos(angle);
    }
    return pairs;
}

int slopeToOrder(int slope) NOTA_RT_SAFE {
    switch (slope) {
    case EqFilterBank::Slope6: return 1;
    case EqFilterBank::Slope12: return 2;
    case EqFilterBank::Slope18: return 3;
    case EqFilterBank::Slope24: return 4;
    case EqFilterBank::Slope36: return 6;
    case EqFilterBank::Slope48: return 8;
    case EqFilterBank::Slope72: return 12;
    case EqFilterBank::Slope96: return 16;
    case EqFilterBank::SlopeBrickwall: return 24;
    default: return 2;
    }
}

int buildCut(dsp::BiquadCoeffs* out, bool isHp, int slope, double sr, double f0, double q) NOTA_RT_SAFE {
    const int order = slopeToOrder(slope);
    double bq[EqFilterBank::kMaxSections]{};
    bool hasFirst = false;
    const int pairs = butterworthAnglesForOrder(order, bq, hasFirst);
    int idx = 0;
    if (hasFirst) { out[idx++] = isHp ? firstOrderHP(sr, f0) : firstOrderLP(sr, f0); }
    const double res = std::max(q, 0.025) / math::rounded::invSqrt2To8Places;
    const bool brick = slope == EqFilterBank::SlopeBrickwall;
    for (int k = 0; k < pairs && idx < EqFilterBank::kMaxSections; ++k) {
        double qk = bq[k];
        if (k == pairs - 1) {
            qk = std::clamp(qk * res * (brick ? 1.25 : 1.0), 0.025, 40.0);
        } else if (brick && k == pairs - 2) {
            qk = std::clamp(qk * 1.15, 0.025, 40.0);
        }
        out[idx++] = isHp ? vicanekHighpass(sr, f0, qk) : vicanekLowpass(sr, f0, qk);
    }
    return idx;
}

int buildMultiShelf(
    dsp::BiquadCoeffs* out, int type, int slope, double sr, double f0, double gainDb, double q) NOTA_RT_SAFE {
    const int order = std::min(slopeToOrder(slope), 8); // Shelving cascades cap cleanly at 48 dB/oct (4 pairs).
    if (order == 1) {
        const double w0 = clampW0(sr, f0);
        if (type == EqFilterBank::LowShelf) {
            out[0] = firstOrderLowShelf(sr, f0, gainDb);
        } else if (type == EqFilterBank::HighShelf) {
            dsp::BiquadCoeffs c = firstOrderLowShelf(sr, f0, -gainDb);
            const double G = std::pow(10.0, gainDb / 20.0);
            c.b0 *= G;
            c.b1 *= G;
            out[0] = c;
        } else {
            dsp::BiquadCoeffs c = firstOrderLowShelf(sr, f0, -gainDb);
            const double G = std::pow(10.0, gainDb / 40.0);
            c.b0 *= G;
            c.b1 *= G;
            out[0] = c;
        }
        (void)w0;
        return 1;
    }
    double bq[EqFilterBank::kMaxSections]{};
    bool hasFirst = false;
    const int pairs = std::max(1, butterworthAnglesForOrder(order, bq, hasFirst));
    const double totalStages = static_cast<double>(pairs + (hasFirst ? 1 : 0));
    const double gPer = gainDb / totalStages;
    const double res = std::max(q, 0.1) / math::rounded::invSqrt2To8Places;
    int idx = 0;
    if (hasFirst) {
        dsp::BiquadCoeffs c = firstOrderLowShelf(sr, f0, type == EqFilterBank::LowShelf ? gPer : -gPer);
        if (type != EqFilterBank::LowShelf) {
            const double mul = std::pow(10.0, (type == EqFilterBank::TiltShelf) ? (gPer / 40.0) : (gPer / 20.0));
            c.b0 *= mul;
            c.b1 *= mul;
        }
        out[idx++] = c;
    }
    for (int k = 0; k < pairs && idx < EqFilterBank::kMaxSections; ++k) {
        const double qk = (pairs == 1) ? q : std::clamp(bq[k] * (k == pairs - 1 ? res : 1.0), 0.1, 20.0);
        if (type == EqFilterBank::LowShelf) out[idx++] = vicanekLowShelf(sr, f0, gPer, qk);
        else if (type == EqFilterBank::HighShelf)
            out[idx++] = vicanekHighShelf(sr, f0, gPer, qk);
        else
            out[idx++] = vicanekTiltShelf(sr, f0, gPer, qk);
    }
    return idx;
}

int buildMultiBell(dsp::BiquadCoeffs* out, int slope, double sr, double f0, double gainDb, double q) NOTA_RT_SAFE {
    const int order = slopeToOrder(slope);
    const int n = (order <= 2) ? 1 : std::clamp(order / 2, 2, 4);
    if (n == 1) {
        const double qEff = (slope == EqFilterBank::Slope6) ? std::max(0.025, q * 0.65) : q;
        out[0] = vicanekBell(sr, f0, gainDb, qEff);
        return 1;
    }
    if (std::fabs(gainDb) < 1.0e-6) {
        out[0] = {};
        return 1;
    }
    const double bwOct = std::asinh(0.5 / std::max(q, 0.05)) * 2.0 / math::ln2<double> * 0.45;
    const double qStage = std::clamp(q * std::sqrt(static_cast<double>(n)), 0.025, 40.0);
    double gTry = gainDb / static_cast<double>(n);
    const double safeSr = sr > 1.0 ? sr : 44100.0;
    const double w0 = clampW0(safeSr, f0);
    for (int iter = 0; iter < 2; ++iter) {
        for (int k = 0; k < n; ++k) {
            const double t = (static_cast<double>(k) / static_cast<double>(n - 1) - 0.5) * 2.0;
            const double fk = std::clamp(f0 * std::exp2(t * bwOct * 0.5), 10.0, 0.48 * safeSr);
            out[k] = vicanekBell(safeSr, fk, gTry, qStage);
        }
        const double magAtCenter = EqFilterBank::bandMagDb(out, n, w0);
        if (std::fabs(magAtCenter) > 1.0e-4) gTry *= (gainDb / magAtCenter);
    }
    for (int k = 0; k < n; ++k) {
        const double t = (static_cast<double>(k) / static_cast<double>(n - 1) - 0.5) * 2.0;
        const double fk = std::clamp(f0 * std::exp2(t * bwOct * 0.5), 10.0, 0.48 * safeSr);
        out[k] = vicanekBell(safeSr, fk, gTry, qStage);
    }
    return n;
}

int buildFlatTilt(dsp::BiquadCoeffs* out, double sr, double f0, double gainDb) NOTA_RT_SAFE {
    static constexpr double kAnchors[6] = {25.0, 100.0, 400.0, 1600.0, 6400.0, 20000.0};
    if (std::fabs(gainDb) < 1.0e-6) {
        out[0] = {};
        return 1;
    }
    const double safeSr = sr > 1.0 ? sr : 44100.0;
    const double stepDb = -gainDb / 6.0;
    for (int k = 0; k < 6; ++k) {
        const double fk = std::clamp(kAnchors[k], 15.0, 0.48 * safeSr);
        out[k] = firstOrderLowShelf(safeSr, fk, stepDb);
    }
    const double w0 = clampW0(safeSr, f0);
    double mag = 1.0;
    for (int k = 0; k < 6; ++k) mag *= std::sqrt(std::max(EqFilterBank::magSq(out[k], w0), 1.0e-24));
    if (mag > 1.0e-12) {
        const double inv = 1.0 / mag;
        out[0].b0 *= inv;
        out[0].b1 *= inv;
    }
    return 6;
}

} // namespace

dsp::BiquadChannel EqFilterBank::routing(int ch) noexcept {
    switch (ch) {
    case ChMid: return dsp::BiquadChannel::Mid;
    case ChSide: return dsp::BiquadChannel::Side;
    case ChLeft: return dsp::BiquadChannel::Left;
    case ChRight: return dsp::BiquadChannel::Right;
    default: return dsp::BiquadChannel::Stereo;
    }
}

bool EqFilterBank::shapeUsesGain(int type) noexcept {
    return type == LowShelf || type == Bell || type == HighShelf || type == TiltShelf || type == FlatTilt;
}

bool EqFilterBank::shapeUsesQ(int type) noexcept {
    return type != FlatTilt;
}

int EqFilterBank::slopeDbPerOct(int slope) noexcept {
    return slopeToOrder(slope) * 6;
}

dsp::BiquadCoeffs EqFilterBank::buildOne(int type, double sr, double f0, double gainDb, double q) NOTA_RT_SAFE {
    switch (type) {
    case LowCut: return vicanekHighpass(sr, f0, q);
    case LowShelf: return vicanekLowShelf(sr, f0, gainDb, q);
    case Bell: return vicanekBell(sr, f0, gainDb, q);
    case Notch: return dsp::BiquadCascade::notch(sr, std::clamp(f0, 10.0, 0.49 * sr), std::max(q, 0.025));
    case HighShelf: return vicanekHighShelf(sr, f0, gainDb, q);
    case HighCut: return vicanekLowpass(sr, f0, q);
    case BandPass: return vicanekBandpass(sr, f0, q);
    case TiltShelf: return vicanekTiltShelf(sr, f0, gainDb, q);
    case FlatTilt: {
        dsp::BiquadCoeffs tmp[kMaxSections]{};
        (void)buildFlatTilt(tmp, sr, f0, gainDb);
        return tmp[2];
    }
    case AllPass: return dsp::BiquadCascade::allpass(sr, std::clamp(f0, 10.0, 0.49 * sr), std::max(q, 0.025));
    default: return {};
    }
}

int EqFilterBank::buildBand(
    dsp::BiquadCoeffs* out, int type, int slope, double sr, double f0, double gainDb, double q) NOTA_RT_SAFE {
    if (!out) return 0;
    const double safeSr = sr > 1.0 ? sr : 44100.0;
    const double safeF0 = std::clamp(f0, 10.0, 0.49 * safeSr);
    const double safeQ = std::clamp(q, 0.025, 40.0);

    switch (type) {
    case LowCut: return buildCut(out, true, slope, safeSr, safeF0, safeQ);
    case HighCut: return buildCut(out, false, slope, safeSr, safeF0, safeQ);
    case LowShelf:
    case HighShelf:
    case TiltShelf: return buildMultiShelf(out, type, slope, safeSr, safeF0, gainDb, safeQ);
    case Bell: return buildMultiBell(out, slope, safeSr, safeF0, gainDb, safeQ);
    case FlatTilt: return buildFlatTilt(out, safeSr, safeF0, gainDb);
    case Notch:
    case BandPass:
    case AllPass: out[0] = buildOne(type, safeSr, safeF0, gainDb, safeQ); return 1;
    default: out[0] = {}; return 1;
    }
}

int EqFilterBank::buildSoloBand(
    dsp::BiquadCoeffs* out, int type, int slope, double sr, double f0, double q) NOTA_RT_SAFE {
    if (!out) return 0;
    const double safeSr = sr > 1.0 ? sr : 44100.0;
    const double safeF0 = std::clamp(f0, 10.0, 0.49 * safeSr);
    const double safeQ = std::clamp(q, 0.025, 40.0);
    if (type == LowCut || type == HighCut || type == BandPass) {
        return buildBand(out, type, slope, safeSr, safeF0, 0.0, safeQ);
    }
    if (type == LowShelf) { return buildBand(out, HighCut, Slope12, safeSr, safeF0, 0.0, math::invSqrt2<double>); }
    if (type == HighShelf) { return buildBand(out, LowCut, Slope12, safeSr, safeF0, 0.0, math::invSqrt2<double>); }
    if (type == Bell || type == Notch || type == AllPass) {
        out[0] = buildOne(BandPass, safeSr, safeF0, 0.0, safeQ);
        return 1;
    }
    return 0; // TiltShelf / FlatTilt: pass full band
}

void EqFilterBank::processSoloBlock(dsp::BiquadCascade& cascade, int& lastSoloKey, float* buf, int32_t frames,
    int soloIdx, int ty, int sl, int ch, double sr, double f0, double q) NOTA_RT_SAFE {
    if (!buf || frames <= 0) return;
    dsp::BiquadCoeffs soloC[kMaxSections]{};
    const int soloN = buildSoloBand(soloC, ty, sl, sr, f0, q);
    const int key = soloIdx * 1024 + soloN * 64 + ty * 4 + ch;
    if (lastSoloKey != key) {
        cascade.reset();
        lastSoloKey = key;
    }
    cascade.setStages(soloN);
    for (int k = 0; k < soloN; ++k) cascade.setSection(k, soloC[k]);
    const auto route = routing(ch);
    for (int32_t i = 0; i < frames; ++i) {
        double l = buf[static_cast<size_t>(i) * 2u];
        double r = buf[static_cast<size_t>(i) * 2u + 1u];
        cascade.processSoloFrame(l, r, route);
        buf[static_cast<size_t>(i) * 2u] = static_cast<float>(l);
        buf[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(r);
    }
}

double EqFilterBank::magSq(const dsp::BiquadCoeffs& k, double w) NOTA_RT_SAFE {
    const double cw = std::cos(w);
    const double c2 = 2.0 * cw * cw - 1.0;
    const double num =
        k.b0 * k.b0 + k.b1 * k.b1 + k.b2 * k.b2 + 2.0 * (k.b0 * k.b1 + k.b1 * k.b2) * cw + 2.0 * k.b0 * k.b2 * c2;
    const double den = 1.0 + k.a1 * k.a1 + k.a2 * k.a2 + 2.0 * (k.a1 + k.a1 * k.a2) * cw + 2.0 * k.a2 * c2;
    return num / std::max(den, 1.0e-24);
}

double EqFilterBank::magDb(const dsp::BiquadCoeffs& k, double w) NOTA_RT_SAFE {
    return 10.0 * std::log10(std::max(magSq(k, w), 1.0e-24));
}

double EqFilterBank::bandMagDb(const dsp::BiquadCoeffs* secs, int n, double w) NOTA_RT_SAFE {
    double m2 = 1.0;
    for (int s = 0; s < n; ++s) m2 *= magSq(secs[s], w);
    return 10.0 * std::log10(std::max(m2, 1.0e-24));
}

double EqFilterBank::averageDb(const bool* on, const int* ty, const int* ch, const dsp::BiquadCoeffs (*c)[kMaxSections],
    const int* nSec, int bands, double sr) NOTA_RT_SAFE {
    constexpr int kPts = 48;
    const double lo = 20.0;
    const double hi = std::min(20000.0, 0.45 * (sr > 1.0 ? sr : 44100.0));
    const double ratio = hi / lo;
    double lSum = 0.0, rSum = 0.0;
    for (int p = 0; p < kPts; ++p) {
        const double f = lo * std::pow(ratio, static_cast<double>(p) / static_cast<double>(kPts - 1));
        const double w = math::tau<double> * f / sr;
        double dl = 0.0, dr = 0.0;
        for (int b = 0; b < bands; ++b) {
            if (!on[b] || nSec[b] <= 0 || !shapeUsesGain(ty[b])) continue;
            const double d = bandMagDb(c[b], nSec[b], w);
            if (ch[b] == ChStereo || ch[b] == ChMid) {
                dl += d;
                dr += d;
            } else if (ch[b] == ChLeft) {
                dl += d;
            } else if (ch[b] == ChRight) {
                dr += d;
            }
        }
        // Perceptual energy-weighted average around ±24 dB clamp.
        lSum += std::clamp(dl, -24.0, 24.0);
        rSum += std::clamp(dr, -24.0, 24.0);
    }
    return 0.5 * (lSum + rSum) / static_cast<double>(kPts);
}

void EqFilterBank::writeMidRing(
    float* ring, uint32_t mask, uint32_t w0, const float* buf, int32_t frames, float gain) noexcept {
    if (!ring || !buf || frames <= 0) return;
    const uint32_t cap = mask + 1u;
    int32_t count = frames;
    uint32_t startW = w0;
    const float* src = buf;
    if (static_cast<uint32_t>(frames) > cap) {
        const int32_t skip = frames - static_cast<int32_t>(cap);
        src += static_cast<size_t>(skip) * 2u;
        startW += static_cast<uint32_t>(skip);
        count = static_cast<int32_t>(cap);
    }
    const float scale = 0.5f * gain;
    const uint32_t idx = startW & mask;
    const uint32_t first = std::min<uint32_t>(static_cast<uint32_t>(count), cap - idx);
    for (uint32_t i = 0; i < first; ++i)
        ring[idx + i] = scale * (src[static_cast<size_t>(i) * 2u] + src[static_cast<size_t>(i) * 2u + 1u]);
    const uint32_t rest = static_cast<uint32_t>(count) - first;
    for (uint32_t i = 0; i < rest; ++i) {
        const size_t s = (static_cast<size_t>(first) + static_cast<size_t>(i)) * 2u;
        ring[i] = scale * (src[s] + src[s + 1u]);
    }
}

void EqFilterBank::clearRing(float* ring, uint32_t mask, uint32_t w0, int32_t frames) noexcept {
    if (!ring || frames <= 0) return;
    const uint32_t cap = mask + 1u;
    if (static_cast<uint32_t>(frames) >= cap) {
        std::fill_n(ring, cap, 0.0f);
        return;
    }
    const uint32_t idx = w0 & mask;
    const uint32_t first = std::min<uint32_t>(static_cast<uint32_t>(frames), cap - idx);
    std::fill_n(ring + idx, first, 0.0f);
    const uint32_t rest = static_cast<uint32_t>(frames) - first;
    if (rest > 0u) std::fill_n(ring, rest, 0.0f);
}

} // namespace nota::devices
