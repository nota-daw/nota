// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionLattice — Bark-warped LPC + Line Spectral Frequency (LSF) geodesic vocal-tract morph & formant Q control.

#include "FusionMorphPath.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <complex>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

namespace {
constexpr double kMaxParcor = 0.980;
constexpr double kWarpLambda = 0.50; // Bark/mel-like all-pass warp: boosts F1..F4 vocal formant resolution.

float smoothStep(float value) noexcept {
    const float t = std::clamp(value, 0.0f, 1.0f);
    return t * t * (3.0f - 2.0f * t);
}

// Forward bilinear all-pass frequency warp w -> w_tilde in [0, pi].
inline double warpOmega(double w, double lambda) noexcept {
    return w + 2.0 * std::atan2(lambda * std::sin(w), 1.0 - lambda * std::cos(w));
}

// Evaluate symmetric Chebyshev polynomial C(cos(w)) via Clenshaw's recurrence.
double evalChebyshev(const double* c, int32_t m, double x) noexcept {
    double b0 = c[0];
    double b1 = 2.0 * x * b0 + c[1];
    for (int32_t i = 2; i < m; ++i) {
        const double bn = 2.0 * x * b1 - b0 + c[i];
        b0 = b1;
        b1 = bn;
    }
    return x * b1 - b0 + 0.5 * c[m];
}

// Convert minimum-phase even-order A(z) [0..P] to strictly ordered Line Spectral Frequencies in (0, pi).
// Finds roots of P'(z) and Q'(z) independently so closely-spaced formant pairs (one root from P', one from Q')
// are never missed by the search grid. Returns true on exact conversion, false if fallback was used.
bool lpcToLsf(const double* a, int32_t p, float* lsfOut) noexcept {
    const int32_t m = p / 2;
    std::array<double, 18> cp{}, cq{};
    cp[0] = 1.0;
    cq[0] = 1.0;
    for (int32_t i = 1; i <= m; ++i) {
        const double aHi = (p + 1 - i <= p) ? a[p + 1 - i] : 0.0;
        cp[static_cast<size_t>(i)] = (a[i] + aHi) - cp[static_cast<size_t>(i - 1)];
        cq[static_cast<size_t>(i)] = (a[i] - aHi) + cq[static_cast<size_t>(i - 1)];
    }

    auto findPolyRoots = [&](const double* poly, std::array<double, 18>& rootsOut) -> int32_t {
        constexpr int32_t kGrid = 320;
        const double step = (nota::math::pi<double> - 0.002) / static_cast<double>(kGrid);
        int32_t count = 0;
        double wPrev = 0.001;
        double vPrev = evalChebyshev(poly, m, std::cos(wPrev));
        for (int32_t g = 1; g <= kGrid && count < m; ++g) {
            const double wCur = 0.001 + static_cast<double>(g) * step;
            const double vCur = evalChebyshev(poly, m, std::cos(wCur));
            if ((vPrev >= 0.0 && vCur <= 0.0) || (vPrev <= 0.0 && vCur >= 0.0)) {
                double lo = wPrev;
                double hi = wCur;
                double vLo = vPrev;
                for (int32_t it = 0; it < 12; ++it) {
                    const double mid = 0.5 * (lo + hi);
                    const double vMid = evalChebyshev(poly, m, std::cos(mid));
                    if ((vLo >= 0.0 && vMid >= 0.0) || (vLo <= 0.0 && vMid <= 0.0)) {
                        lo = mid;
                        vLo = vMid;
                    } else {
                        hi = mid;
                    }
                }
                rootsOut[static_cast<size_t>(count++)] = 0.5 * (lo + hi);
            }
            wPrev = wCur;
            vPrev = vCur;
        }
        return count;
    };

    std::array<double, 18> rP{}, rQ{};
    const int32_t nP = findPolyRoots(cp.data(), rP);
    const int32_t nQ = findPolyRoots(cq.data(), rQ);
    if (nP == m && nQ == m) {
        for (int32_t i = 0; i < m; ++i) {
            lsfOut[2 * i] = static_cast<float>(rP[static_cast<size_t>(i)]);
            lsfOut[2 * i + 1] = static_cast<float>(rQ[static_cast<size_t>(i)]);
        }
        // Enforce tiny strict monotonicity margin against floating-point ties.
        for (int32_t i = 1; i < p; ++i) {
            if (lsfOut[i] <= lsfOut[i - 1] + 1e-4f)
                lsfOut[i] = std::min(nota::math::pi<float> - 0.002f, lsfOut[i - 1] + 1e-4f);
        }
        return true;
    }

    // Fallback guarantee: strictly interlaced order inside (0.01, pi - 0.01).
    for (int32_t i = 0; i < p; ++i) {
        lsfOut[i] =
            static_cast<float>(nota::math::pi<double> * static_cast<double>(i + 1) / static_cast<double>(p + 1));
    }
    return false;
}

// Reconstruct strictly minimum-phase A(z) from ordered LSF vector [0..P-1] (P even).
void lsfToLpc(const float* lsf, int32_t p, double* aOut) noexcept {
    const int32_t m = p / 2;
    std::array<double, 36> f1{}, f2{};
    f1[0] = 1.0;
    f2[0] = 1.0;
    for (int32_t i = 0; i < m; ++i) {
        const double c1 = -2.0 * std::cos(static_cast<double>(lsf[2 * i]));
        const double c2 = -2.0 * std::cos(static_cast<double>(lsf[2 * i + 1]));
        std::array<double, 36> n1{}, n2{};
        const int32_t deg = 2 * i;
        for (int32_t j = 0; j <= deg; ++j) {
            n1[static_cast<size_t>(j)] += f1[static_cast<size_t>(j)];
            n1[static_cast<size_t>(j + 1)] += c1 * f1[static_cast<size_t>(j)];
            n1[static_cast<size_t>(j + 2)] += f1[static_cast<size_t>(j)];

            n2[static_cast<size_t>(j)] += f2[static_cast<size_t>(j)];
            n2[static_cast<size_t>(j + 1)] += c2 * f2[static_cast<size_t>(j)];
            n2[static_cast<size_t>(j + 2)] += f2[static_cast<size_t>(j)];
        }
        f1 = n1;
        f2 = n2;
    }

    // Re-multiply P'(z) by (1 + z^-1) and Q'(z) by (1 - z^-1), then A(z) = 0.5*(P(z) + Q(z)).
    aOut[0] = 1.0;
    for (int32_t i = 1; i <= p; ++i) {
        const double pCoeff = f1[static_cast<size_t>(i)] + f1[static_cast<size_t>(i - 1)];
        const double qCoeff = f2[static_cast<size_t>(i)] - f2[static_cast<size_t>(i - 1)];
        aOut[i] = 0.5 * (pCoeff + qCoeff);
    }
}
} // namespace

void FusionMorphPath::analyseLpcFromEnvelope(
    const std::vector<float>& env, int32_t order, std::array<float, kMaxLpcOrder>& lsfOut) noexcept {
    auto& plan = s_->plans[planIndex_];
    auto& cepSpec = s_->cepSpec;
    auto& cepTime = s_->cepTime;
    auto& lpcR = s_->lpcR;
    auto& lpcA = s_->lpcA;
    auto& lpcTmp = s_->lpcTmp;
    const auto win = static_cast<size_t>(activeWin_);
    const auto bins = win / 2;
    const int32_t pMax = std::clamp(order & ~1, 8, kMaxLpcOrder);

    const float dcPower = env[0] * env[0];
    const float nyqPower = env[bins] * env[bins];
    cepSpec[0] = {dcPower, nyqPower};
    for (size_t k = 1; k < bins; ++k) {
        const double wTilde = nota::math::pi<double> * static_cast<double>(k) / static_cast<double>(bins);
        const double wLin = warpOmega(wTilde, -kWarpLambda);
        const double fBin =
            std::clamp(wLin / nota::math::pi<double> * static_cast<double>(bins), 1.0, static_cast<double>(bins - 2));
        const auto i0 = static_cast<size_t>(fBin);
        const float frac = static_cast<float>(fBin - static_cast<double>(i0));
        const float envVal = std::lerp(env[i0], env[i0 + 1], frac);
        cepSpec[k] = {envVal * envVal, 0.0f};
    }
    plan.fft.inversePacked(cepSpec.data(), cepTime.data());

    const double invN = 1.0 / static_cast<double>(win);
    const double r0 = std::max(0.0, static_cast<double>(cepTime[0]) * invN);
    if (r0 <= 1e-14) {
        for (int32_t i = 0; i < pMax; ++i) {
            lsfOut[static_cast<size_t>(i)] =
                static_cast<float>(nota::math::pi<double> * static_cast<double>(i + 1) / static_cast<double>(pMax + 1));
        }
        return;
    }

    lpcR[0] = r0 * 1.00005 + 1e-12;
    for (int32_t lag = 1; lag <= pMax; ++lag) {
        const double x = static_cast<double>(lag) / (0.60 * static_cast<double>(win));
        lpcR[static_cast<size_t>(lag)] =
            static_cast<double>(cepTime[static_cast<size_t>(lag)]) * invN * std::exp(-0.5 * x * x);
    }

    double err = lpcR[0];
    lpcA[0] = 1.0;
    for (int32_t p = 1; p <= pMax; ++p) {
        double acc = lpcR[static_cast<size_t>(p)];
        for (int32_t j = 1; j < p; ++j) acc += lpcA[static_cast<size_t>(j)] * lpcR[static_cast<size_t>(p - j)];
        const double k = std::clamp(-acc / std::max(err, 1e-14), -kMaxParcor, kMaxParcor);
        for (int32_t j = 1; j < p; ++j) {
            lpcTmp[static_cast<size_t>(j)] = lpcA[static_cast<size_t>(j)] + k * lpcA[static_cast<size_t>(p - j)];
        }
        for (int32_t j = 1; j < p; ++j) lpcA[static_cast<size_t>(j)] = lpcTmp[static_cast<size_t>(j)];
        lpcA[static_cast<size_t>(p)] = k;
        err *= (1.0 - k * k);
        if (err <= 1e-14) {
            for (int32_t q = p + 1; q <= pMax; ++q) lpcA[static_cast<size_t>(q)] = 0.0;
            break;
        }
    }

    if (!lpcToLsf(lpcA.data(), pMax, lsfOut.data())) ++lsfFallbackCount_;
}

void FusionMorphPath::analyseLpc(Frame& frame, int32_t order) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const int32_t pMax = std::clamp(order & ~1, 8, kMaxLpcOrder);
    frame.lpcOrder = pMax;
    if (frame.energy <= 1e-12f) {
        for (int32_t i = 0; i < pMax; ++i) {
            frame.lsf[static_cast<size_t>(i)] =
                static_cast<float>(nota::math::pi<double> * static_cast<double>(i + 1) / static_cast<double>(pMax + 1));
        }
        std::fill_n(frame.lpcResp.begin(), bins, Complex{1.0f, 0.0f});
        return;
    }
    analyseLpcFromEnvelope(frame.envelope, pMax, frame.lsf);

    // Precompute warped analysis filter A_frame(D(e^{jw})) so synthesis can whiten the carrier with its own LPC inverse.
    auto& plan = s_->plans[planIndex_];
    auto& cepTime = s_->cepTime;
    auto& lpcA = s_->lpcA;
    auto& lpcRespMix = s_->lpcRespMix;
    const auto win = static_cast<size_t>(activeWin_);
    lsfToLpc(frame.lsf.data(), pMax, lpcA.data());
    std::fill_n(cepTime.begin(), win, 0.0f);
    for (int32_t p = 0; p <= pMax; ++p)
        cepTime[static_cast<size_t>(p)] = static_cast<float>(lpcA[static_cast<size_t>(p)]);
    plan.fft.forwardPacked(cepTime.data(), lpcRespMix.data());

    frame.lpcResp[0] = {1.0f, 0.0f};
    for (size_t k = 1; k < bins; ++k) {
        const double wLin = nota::math::pi<double> * static_cast<double>(k) / static_cast<double>(bins);
        const double wTilde = warpOmega(wLin, kWarpLambda);
        const double fBin =
            std::clamp(wTilde / nota::math::pi<double> * static_cast<double>(bins), 1.0, static_cast<double>(bins - 2));
        const auto i0 = static_cast<size_t>(fBin);
        const float frac = static_cast<float>(fBin - static_cast<double>(i0));
        frame.lpcResp[k] = lpcRespMix[i0] * (1.0f - frac) + lpcRespMix[i0 + 1] * frac;
    }
}

void FusionMorphPath::synthesizeLattice(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    auto& plan = s_->plans[planIndex_];
    auto& cepTime = s_->cepTime;
    auto& lpcA = s_->lpcA;
    auto& lpcRespMix = s_->lpcRespMix;
    auto& glideEnv = s_->glideEnv;
    auto& hybrid = s_->hybrid;
    const auto win = static_cast<size_t>(activeWin_);
    const auto bins = win / 2;
    const int32_t pMax = std::clamp(std::min(carrier.lpcOrder, guide.lpcOrder) & ~1, 8, kMaxLpcOrder);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float gamma = std::clamp(ctl.gamma, 0.0f, 1.0f);
    // Two-stage trajectory: at m = 0.5 applies 100% Guide LSF vocal tract onto 100% Carrier excitation
    // (crisp robotic talking bass), then glides LSF formants smoothly into Carrier across m in [0.5, 1.0].
    const float cStage = carrierStage(m);
    const float guideWeight = envelopeGuideStage(m);

    // Transport formant peaks cleanly with 1D Optimal Transport before fitting the Bark-warped LSF vocal tract,
    // preventing LSF pole-index mismatch from stalling F2 on contrasting vowel pairs (SC-011).
    std::array<float, kMaxLpcOrder> mixLsf{};
    if (guideWeight >= 0.999f) {
        mixLsf = guide.lsf;
    } else if (guideWeight <= 0.001f) {
        mixLsf = carrier.lsf;
    } else {
        computeEnvelopeGlide(guide, carrier, guideWeight, 1.0f, glideEnv);
        analyseLpcFromEnvelope(glideEnv, pMax, mixLsf);
    }

    // Bidirectional Gamma formant Q contrast:
    // Gamma < 0.5 pulls close LSF pairs closer together (true formant sharpening for talking neuro-bass!).
    // Gamma > 0.5 gently relaxes narrow LSF pairs toward uniform spacing for smoother natural tubes.
    const float meanGap = nota::math::pi<float> / static_cast<float>(pMax + 1);
    const float arch = std::sin(nota::math::pi<float> * m);
    const float sharpen = (0.5f - gamma) * 2.0f * arch; // [-1, +1]
    if (std::abs(sharpen) > 0.01f) {
        std::array<float, kMaxLpcOrder> adj = mixLsf;
        for (int32_t i = 0; i + 1 < pMax; ++i) {
            const float gap = mixLsf[static_cast<size_t>(i + 1)] - mixLsf[static_cast<size_t>(i)];
            if (gap < meanGap * 1.1f) {
                const float mid = 0.5f * (mixLsf[static_cast<size_t>(i)] + mixLsf[static_cast<size_t>(i + 1)]);
                const float scale = sharpen > 0.0f ? (1.0f - 0.46f * sharpen) : (1.0f - 0.30f * sharpen);
                const float halfNew = std::max(0.010f, 0.5f * gap * scale);
                adj[static_cast<size_t>(i)] = mid - halfNew;
                adj[static_cast<size_t>(i + 1)] = mid + halfNew;
            }
        }
        // Enforce strict monotonic ordering inside (0.015, pi - 0.015).
        adj[0] = std::clamp(adj[0], 0.015f, nota::math::pi<float> - 0.015f * static_cast<float>(pMax));
        for (int32_t i = 1; i < pMax; ++i) {
            adj[static_cast<size_t>(i)] =
                std::clamp(adj[static_cast<size_t>(i)], adj[static_cast<size_t>(i - 1)] + 0.012f,
                    nota::math::pi<float> - 0.015f * static_cast<float>(pMax - i));
        }
        mixLsf = adj;
    }

    lsfToLpc(mixLsf.data(), pMax, lpcA.data());

    // Evaluate A_m(e^{j w_tilde}) on the warped axis via one zero-padded FFT.
    std::fill_n(cepTime.begin(), win, 0.0f);
    for (int32_t p = 0; p <= pMax; ++p)
        cepTime[static_cast<size_t>(p)] = static_cast<float>(lpcA[static_cast<size_t>(p)]);
    plan.fft.forwardPacked(cepTime.data(), lpcRespMix.data());

    // Evaluate unclipped warped vocal-tract response 1/A_m(D(e^{jw})) and cross-filter LPC residuals
    // A_carrier / A_m and A_guide / A_m so the carrier's own formants cancel cleanly without residual ghosting (SC-011).
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float binHz = static_cast<float>(sr_ / activeWin_);
    const float phaseGuide = 1.0f - cStage;

    auto& invBuf = s_->convSpecA;
    float carOutEnergy = 0.0f;
    float guiOutEnergy = 0.0f;
    for (size_t k = 1; k < bins; ++k) {
        const double wLin = nota::math::pi<double> * static_cast<double>(k) / static_cast<double>(bins);
        const double wTilde = warpOmega(wLin, kWarpLambda);
        const double fBin =
            std::clamp(wTilde / nota::math::pi<double> * static_cast<double>(bins), 1.0, static_cast<double>(bins - 2));
        const auto i0 = static_cast<size_t>(fBin);
        const float frac = static_cast<float>(fBin - static_cast<double>(i0));
        const Complex aMix = lpcRespMix[i0] * (1.0f - frac) + lpcRespMix[i0 + 1] * frac;
        const float denomMag = std::max(1e-4f, std::abs(aMix));
        const Complex inv = std::conj(aMix) / (denomMag * denomMag);
        invBuf[k] = inv;

        const float tcMag = std::min(32.0f, std::abs(carrier.lpcResp[k]) * std::abs(inv));
        const float tgMag = std::min(32.0f, std::abs(guide.lpcResp[k]) * std::abs(inv));
        carOutEnergy += (std::norm(carrier.bins[0][k]) + std::norm(carrier.bins[1][k])) * (tcMag * tcMag);
        guiOutEnergy += (std::norm(guide.bins[0][k]) + std::norm(guide.bins[1][k])) * (tgMag * tgMag);
    }

    const float carNorm =
        carOutEnergy > 1e-12f ? std::clamp(carrierLevel / std::sqrt(carOutEnergy), 0.1f, 16.0f) : 1.0f;
    const float guiNorm = guiOutEnergy > 1e-12f ? std::clamp(guideLevel / std::sqrt(guiOutEnergy), 0.1f, 16.0f) : 1.0f;

    for (size_t k = 1; k < bins; ++k) {
        const Complex invMix = invBuf[k];
        Complex transferCar = carrier.lpcResp[k] * invMix;
        const float tcMag = std::abs(transferCar);
        if (tcMag > 32.0f) transferCar *= (32.0f / tcMag);

        Complex transferGui = guide.lpcResp[k] * invMix;
        const float tgMag = std::abs(transferGui);
        if (tgMag > 32.0f) transferGui *= (32.0f / tgMag);

        const float hz = static_cast<float>(k) * binHz;
        const float sibilant =
            guide.unvoicedScore * (1.0f - guide.tonality[k]) * smoothStep((hz - 2400.0f) / 2600.0f) * arch * 0.55f;

        for (size_t ch = 0; ch < 2; ++ch) {
            hybrid[ch][k] = carrier.bins[ch][k] * (transferCar * (carNorm * cStage)) +
                            guide.bins[ch][k] * (transferGui * (guiNorm * phaseGuide) + sibilant);
        }
    }
}

} // namespace nota::devices::fusion
