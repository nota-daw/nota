// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "Consort.h"
#include <nota/math/Constants.h>
#include <cstring>
#include <cstdint>
#include <cstddef>
#include <cmath>
#include <atomic>
#include <array>
#include <algorithm>
#include "nota/dsp/poly/PolyVoiceScheduler.h"
#include "nota/dsp/rt/RenderExecutor.h"
#include "instruments/pentad/Pentad.h"
#include "common/EnvShape.h"

namespace nota {
void Consort::initDecimators() {
    static const double steep[12] = {0.017347915108876406, 0.067150480426919179, 0.14330738338179819,
        0.23745131944299824, 0.34085550201503761, 0.44601111310335906, 0.54753112652956148, 0.6423859124721446,
        0.72968928615804163, 0.81029959388029904, 0.88644514917318362, 0.96150605146543733};
    static const double mid[5] = {
        0.029113887601773612, 0.11638402872809682, 0.26337786480329456, 0.47885453461538624, 0.78984065611473109};
    for (int c = 0; c < 2; ++c) {
        dnSteep_[c].set_coefs(steep);
        dnMid_[c].set_coefs(mid);
    }
}

void Consort::renderChunk(float* out, int n) {
    syncStructure();
    for (int pos = 0; pos < n;) {
        seqService();
        int m = n - pos;
        const int toEv = seqSamplesToNext();
        if (toEv < m) m = std::max(1, toEv);
        renderSpan(out + pos * 2, m);
        if (!(tPlaying_ && tSpb_ > 1.0)) seqIntBeat_ += m / spb();
        tFrames_ += m;
        pos += m;
    }
}

void Consort::renderSpan(float* out, int n) {
    using namespace consort;
    float P[kNumParams];
    for (int i = 0; i < kNumParams; ++i) P[i] = pn_[i].load(std::memory_order_relaxed);
    const double sr = sampleRate_;

    int os = P[Oversample] < 0.25f ? 1 : P[Oversample] < 0.75f ? 2 : 4;
    if (sr >= 176000.0) os = 1;
    else if (sr >= 88000.0)
        os = std::max(1, os / 2);
    if (os != osCur_) {
        for (int c = 0; c < 2; ++c) {
            dnSteep_[c].clear_buffers();
            dnMid_[c].clear_buffers();
        }
        osCur_ = os;
    }
    const double fsOs = sr * os;

    // ---- patch cables (per-voice and global destinations) ----
    VoiceCtl c{};
    Cable cabG[kCables];
    int nG = 0;
    for (int k = 0; k < kCables; ++k) {
        const int s = jackOf(P[Cable0 + k * 3]), d = jackOf(P[Cable0 + k * 3 + 1]);
        if (s <= 0 || s >= kSrcN || d <= 0 || d >= kDstN) continue;
        const float dp = depthOf(P[Cable0 + k * 3 + 2]);
        const Cable cb{s, d, dp * std::fabs(dp) * dstScale(d)};
        c.patched[d] = true;
        if (dstIsGlobal(d)) cabG[nG++] = cb;
        else
            c.cab[c.nCab++] = cb;
    }
    c.atten1 = depthOf(P[Atten1]);
    c.atten2 = depthOf(P[Atten2]);

    // ---- global per-sample controls (smoothed ~20 ms) ----
    const float sc = 1.0f - static_cast<float>(std::exp(-1.0 / (0.02 * sr)));
    const float bendR = static_cast<float>(bendRangeOf(P[BendRange]));
    const float tgt[kSm] = {(P[Tune] - 0.5f) * 4.0f + (P[Bend] - 0.5f) * 2.0f * bendR, // SmPitch (semis)
        std::log2(20.0f) + std::clamp(P[Cutoff], 0.0f, 1.0f) * 9.96578428f,            // SmCut (log2 Hz)
        4.3f * P[Reso], spacingOctOf(P[Spacing]), envAmtOctOf(P[FEnvAmt]), P[Mix1], P[Mix2], P[Mix3], P[Mix4],
        P[MixNoise], P[MixExt], P[Pw], volumeGainOf(P[Volume]) * 2.0f, P[ModWheel], P[Aftertouch],
        lfoCentsOf(P[LfoPitch]) * 0.01f, P[LfoCut] * P[LfoCut] * 4.0f, P[LfoPwm] * 0.45f, P[DlyMix], P[DlyFb]};
    if (!smoothInit_) {
        for (int k = 0; k < kSm; ++k) sm_[k] = tgt[k];
        smoothInit_ = true;
    }

    // LFO
    const int lfoW = std::clamp(static_cast<int>(std::lround(P[LfoWave] * 5.0f)), 0, 5);
    const bool lfoSync = P[LfoSync] > 0.5f && tSpb_ > 1.0;
    double lfoInc = lfoHzOf(P[LfoRate]) / sr;
    if (lfoSync) {
        const double beats = syncBeatsOf(P[LfoRate]);
        lfoInc = 1.0 / (beats * tSpb_);
        if (tFresh_ && tPlaying_) {
            const double cyc = (tBeat_ + tFrames_ / tSpb_) / beats;
            lfoPh_ = cyc - std::floor(cyc);
        }
    }
    tFresh_ = false;
    const Voice& Fv = voices_[focus_];
    const bool atCut = P[AtCut] > 0.5f;

    for (int i = 0; i < n; ++i) {
        for (int k = 0; k < kSm; ++k) sm_[k] += (tgt[k] - sm_[k]) * sc;
        // global patch destinations (sources: global signals now, the focus voice's last sample)
        float gd[4] = {0, 0, 0, 0}; // lfo rate, dly time, dly fb, dly mix
        if (nG > 0) {
            float sv[kSrcN];
            fillGlobalSources(sv, lfoVal_, sm_[SmMw], sm_[SmAt], clk_ > 0 ? 1.0f : 0.0f);
            fillVoiceSources(sv, Fv, c, noiseLast_);
            for (int k = 0; k < nG; ++k) {
                const float v = cabG[k].amt * sv[cabG[k].src];
                switch (cabG[k].dst) {
                case DstLfoRate: gd[0] += v; break;
                case DstDlyTime: gd[1] += v; break;
                case DstDlyFb: gd[2] += v; break;
                default: gd[3] += v; break;
                }
            }
        }
        // LFO
        const float ph = static_cast<float>(lfoPh_);
        float lfo;
        switch (lfoW) {
        case 0: lfo = std::sin(ph * nota::math::tau<float>); break;
        case 1: lfo = 2.0f * ph - 1.0f; break;
        case 2: lfo = 1.0f - 2.0f * ph; break;
        case 3: lfo = ph < 0.5f ? 1.0f : -1.0f; break;
        case 4: lfo = lfoRnd1_; break;
        default: lfo = lfoRnd0_ + (lfoRnd1_ - lfoRnd0_) * (0.5f - 0.5f * std::cos(ph * nota::math::pi<float>)); break;
        }
        lfoVal_ = lfo;
        lfoPh_ += lfoInc * (gd[0] != 0.0f ? pentad::exp2f(std::clamp(gd[0], -8.0f, 8.0f)) : 1.0f);
        if (lfoPh_ >= 1.0) {
            lfoPh_ -= std::floor(lfoPh_);
            lfoRnd0_ = lfoRnd1_;
            lfoRnd1_ = lfoRng_.bi();
        }
        gLfo_[i] = lfo;
        gClk_[i] = clk_ > 0 ? 1.0f : 0.0f;
        if (clk_ > 0) --clk_;
        gPitch_[i] = sm_[SmPitch];
        gLfoP_[i] = lfo * (sm_[SmLfoP] + sm_[SmMw] * 0.5f);
        gVib_[i] = lfo * sm_[SmMw] * 0.5f;
        gCut_[i] = sm_[SmCut] + lfo * sm_[SmLfoC] + (atCut ? 2.0f * sm_[SmAt] : 0.0f);
        gK_[i] = sm_[SmK];
        gSpace_[i] = sm_[SmSpace];
        gFenv_[i] = sm_[SmFenv];
        gMix_[0][i] = sm_[SmM1];
        gMix_[1][i] = sm_[SmM2];
        gMix_[2][i] = sm_[SmM3];
        gMix_[3][i] = sm_[SmM4];
        gNzL_[i] = sm_[SmNz];
        gExt_[i] = sm_[SmExt];
        gDuty_[i] = dutyOf(sm_[SmPw]) - lfo * sm_[SmLfoPwm] * 0.5f;
        gVol_[i] = sm_[SmVol];
        gMw_[i] = sm_[SmMw];
        gAt_[i] = sm_[SmAt];
        gDlyT_[i] = gd[1];
        gDlyFb_[i] = std::clamp(sm_[SmDlyFb] + gd[2], 0.0f, 1.05f);
        gDlyMix_[i] = std::clamp(sm_[SmDlyMix] + gd[3], 0.0f, 1.0f);
    }
    // Shared noise at the oversampled rate (white, or Kellet "economy" pink).
    const bool pink = P[NoiseColor] > 0.5f;
    for (int k = 0, m = n * os; k < m; ++k) {
        const float w = noiseRng_.bi();
        if (pink) {
            pk0_ = 0.99765f * pk0_ + w * 0.0990460f;
            pk1_ = 0.96300f * pk1_ + w * 0.2965164f;
            pk2_ = 0.57000f * pk2_ + w * 1.0526913f;
            gNoise_[k] = (pk0_ + pk1_ + pk2_ + w * 0.1848f) * 0.3f;
        } else
            gNoise_[k] = w;
    }
    noiseLast_ = gNoise_[n * os - 1];

    // ---- voices ----
    const int m = n * os;
    std::fill(osL_, osL_ + m, 0.0f);
    std::fill(osR_, osR_ + m, 0.0f);
    c.os = os;
    c.invOs = 1.0f / static_cast<float>(os);
    c.invFsOs = 1.0 / fsOs;
    c.fsOs = fsOs;
    c.sr = sr;
    const int oct[kOsc] = {octaveOf(P[O1Oct]), octaveOf(P[O2Oct]), octaveOf(P[O3Oct]), octaveOf(P[O4Oct])};
    c.oscOff[0] = 12.0f * static_cast<float>(oct[0]);
    c.oscOff[1] = 12.0f * static_cast<float>(oct[1]) + freqSemisOf(P[O2Freq]);
    c.oscOff[2] = 12.0f * static_cast<float>(oct[2]) + freqSemisOf(P[O3Freq]);
    c.oscOff[3] = 12.0f * static_cast<float>(oct[3]) + freqSemisOf(P[O4Freq]);
    c.wave[0] = waveOf(P[O1Wave]);
    c.wave[1] = waveOf(P[O2Wave]);
    c.wave[2] = waveOf(P[O3Wave]);
    c.wave[3] = waveOf(P[O4Wave]);
    c.sync2 = P[O2Sync] > 0.5f;
    c.sync4 = P[O4Sync] > 0.5f;
    c.lfo24 = P[LfoDest] > 0.5f;
    c.unison = P[Unison] > 0.5f;
    c.drift = P[Drift];
    c.uniSpread = (6.0f + 20.0f * c.drift) * 0.01f;
    c.fmode = std::clamp(static_cast<int>(std::lround(P[FiltMode] * 2.0f)), 0, 2);
    c.comp = P[BassComp] > 0.5f ? 1.0f : 0.0f;
    c.kbd = P[KbdTrk];
    c.velVca = P[VelVca] > 0.5f ? 1.0f : 0.0f;
    c.drive = P[MixDrive] > 0.5f;
    c.fA = attackSecOf(P[FAttack]) / 1.4663f;
    c.fD = decaySecOf(P[FDecay]) * 0.25f;
    c.fR = decaySecOf(P[FRelease]) * 0.25f;
    c.aA = attackSecOf(P[AAttack]) / 1.4663f;
    c.aD = decaySecOf(P[ADecay]) * 0.25f;
    c.aR = decaySecOf(P[ARelease]) * 0.25f;
    c.fS = P[FSustain];
    c.aS = P[ASustain];
    c.fASec = attackSecOf(P[FAttack]);
    c.fDSec = decaySecOf(P[FDecay]);
    c.fRSec = decaySecOf(P[FRelease]);
    c.aASec = attackSecOf(P[AAttack]);
    c.aDSec = decaySecOf(P[ADecay]);
    c.aRSec = decaySecOf(P[ARelease]);
    c.fShape = {P[FDCurve], P[FRCurve], P[FEnvExp]};
    c.aShape = {P[ADCurve], P[ARCurve], P[AEnvExp]};
    const float gT = glideSecOf(P[Glide]);
    c.glideC = gT > 0.0f ? 1.0f - static_cast<float>(std::exp(-1.0 / (gT / 3.0 * sr))) : 1.0f;
    c.walkC = 1.0f - static_cast<float>(std::exp(-1.0 / (0.8 * sr)));
    c.invFade = 1.0f / static_cast<float>(fadeLen_);
    c.fadeC = 1.0f - static_cast<float>(std::exp(-1.0 / (0.004 * sr)));
    c.cutMax = static_cast<float>(std::min(fsOs * 0.40, 30000.0));

    const bool poly = structMode() == 3;
    const int S = slotsOf(structMode());
    c.voiceGain = poly ? 0.5f : 1.0f; // a poly voice stacks four oscillators on one note
    int active = 0;
    Voice* act[kMaxVoices];
    int actN = 0;
    bool anyStealPend = false;
    for (int v = 0; v < (poly ? kMaxVoices : 1); ++v) {
        Voice& V = voices_[v];
        if (!V.active) {
            V.level = 0.0f;
            continue;
        }
        // Unison detune: oscillators sharing a note fan out around it.
        for (int k = 0; k < kOsc; ++k) V.det[k] = 0.0f;
        if (c.unison) {
            for (int k = 0; k < kOsc; ++k) {
                const int key = poly ? 0 : slotNote_[slotOfOsc(k, S)];
                int cnt = 0, idx = 0;
                for (int j = 0; j < kOsc; ++j) {
                    const int kj = poly ? 0 : slotNote_[slotOfOsc(j, S)];
                    if (kj == key && (poly || V.gT[j] > 0.0f)) {
                        if (j < k) ++idx;
                        ++cnt;
                    }
                }
                if (cnt > 1)
                    V.det[k] = (2.0f * static_cast<float>(idx) / static_cast<float>(cnt - 1) - 1.0f) * c.uniSpread;
            }
        }
        act[actN++] = &V;
        if (V.fade > 0 && V.pendNote >= 0) anyStealPend = true;
    }

    if (poly && !anyStealPend && actN >= 6 && n >= 16 && voiceScratch_.capacityFrames() >= n * os) {
        std::array<dsp::PolyVoiceBatchRange, dsp::PolyVoiceScheduler::kMaxBatches> batches{};
        const int32_t batchesN = dsp::PolyVoiceScheduler::planBatches(actN, 8, batches);
        dsp::RenderExecutor::parallelFor(batchesN, true, [&](int32_t b) {
            voiceScratch_.clearBatch(b, n * os);
            float* bL = voiceScratch_.left(b);
            float* bR = voiceScratch_.right(b);
            const auto range = batches[static_cast<size_t>(b)];
            for (int32_t vi = range.start; vi < range.start + range.count; ++vi) renderVoice(*act[vi], n, c, bL, bR);
        });
        for (int32_t b = 0; b < batchesN; ++b) {
            dsp::PolyVoiceScheduler::accumulateMonoAdd(osL_, voiceScratch_.left(b), n * os);
            dsp::PolyVoiceScheduler::accumulateMonoAdd(osR_, voiceScratch_.right(b), n * os);
        }
        for (int vi = 0; vi < actN; ++vi)
            if (act[vi]->active) ++active;
    } else {
        for (int vi = 0; vi < actN; ++vi) {
            renderVoice(*act[vi], n, c, osL_, osR_);
            if (act[vi]->active) ++active;
        }
    }
    if (poly) activeCount_ = active;
    else {
        int own = 0;
        if (voices_[0].active)
            for (int s = 0; s < S; ++s)
                if (slotNote_[s] >= 0 && !slotDbl_[s]) ++own;
        activeCount_ = voices_[0].active ? std::max(own, 1) : 0;
    }

    // ---- decimate the oversampled stereo sum ----
    if (os == 1) {
        for (int i = 0; i < n; ++i) {
            dsL_[i] = osL_[i];
            dsR_[i] = osR_[i];
        }
    } else if (os == 2) {
        dnSteep_[0].process_block(dsL_, osL_, n);
        dnSteep_[1].process_block(dsR_, osR_, n);
    } else {
        dnMid_[0].process_block(tmpL_, osL_, n * 2);
        dnMid_[1].process_block(tmpR_, osR_, n * 2);
        dnSteep_[0].process_block(dsL_, tmpL_, n);
        dnSteep_[1].process_block(dsR_, tmpR_, n);
    }

    // ---- analog delay + output ----
    processDelay(n, P);
    float pl = 0.0f, prr = 0.0f;
    for (int i = 0; i < n; ++i) {
        float l = dsL_[i] * gVol_[i], r = dsR_[i] * gVol_[i];
        if (!std::isfinite(l) || !std::isfinite(r)) { l = r = 0.0f; }
        out[i * 2] += l;
        out[i * 2 + 1] += r;
        pl = std::max(pl, std::fabs(l));
        prr = std::max(prr, std::fabs(r));
    }
    const float dec = static_cast<float>(std::exp(-n / (0.3 * sr)));
    peakL_ = std::max(pl, peakL_ * dec);
    peakR_ = std::max(prr, peakR_ * dec);
    chunkOutPeak_ = std::max(chunkOutPeak_, std::max(pl, prr));
}

void Consort::fillGlobalSources(float* sv, float lfo, float mw, float at, float clk) const {
    using namespace consort;
    sv[SrcNone] = 0.0f;
    sv[SrcLfo] = lfo;
    sv[SrcSeqPitch] = seqRun_ ? seqPitchV_ : 0.0f;
    sv[SrcSeqGate] = seqGateV_;
    sv[SrcClock] = clk;
    sv[SrcAftertouch] = at;
    sv[SrcModWheel] = mw;
}

void Consort::fillVoiceSources(float* sv, const Voice& V, const VoiceCtl& c, float nz) {
    using namespace consort;
    sv[SrcEnv1] = V.fenv;
    sv[SrcEnv2] = V.aenv;
    sv[SrcOsc1] = V.oPrev[0];
    sv[SrcOsc2] = V.oPrev[1];
    sv[SrcOsc3] = V.oPrev[2];
    sv[SrcOsc4] = V.oPrev[3];
    sv[SrcNoise] = nz;
    sv[SrcFilt] = V.fPrev;
    sv[SrcKbdPitch] = static_cast<float>(V.note - 60) / 60.0f;
    sv[SrcKbdGate] = V.gate ? 1.0f : 0.0f;
    sv[SrcVelocity] = V.vel;
    sv[SrcAtten1] = c.atten1 * V.uIn[0];
    sv[SrcAtten2] = c.atten2 * V.uIn[1];
    sv[SrcSum] = V.uIn[2];
}

void Consort::renderVoice(Voice& V, int n, const VoiceCtl& c, float* outL, float* outR) {
    using namespace consort;
    const double sr = c.sr;
    const float fA = coefOf(c.fA, sr), fD = coefOf(c.fD, sr), fR = coefOf(c.fR, sr);
    const float aA = coefOf(c.aA, sr), aD = coefOf(c.aD, sr), aR = coefOf(c.aR, sr);
    auto rate = [sr](float sec) { return static_cast<float>(1.0 / (std::max(1e-4f, sec) * sr)); };
    const RcEnvCoefs fRc{fA, 1.3f, fD, fR, 1e-6f, rate(c.fASec), rate(c.fDSec), rate(c.fRSec)};
    const RcEnvCoefs aRc{aA, 1.3f, aD, aR, 3e-5f, rate(c.aASec), rate(c.aDSec), rate(c.aRSec)};
    const bool fNative = rcEnvNative(c.fShape), aNative = rcEnvNative(c.aShape);
    const float velA = (1.0f - c.velVca * 0.85f * (1.0f - V.vel)) * c.voiceGain;
    const int os = c.os;
    const bool g1p = c.patched[DstGate1], g2p = c.patched[DstGate2];
    const bool filtInP = c.patched[DstFiltIn], vcaInP = c.patched[DstVcaIn], extInP = c.patched[DstExtIn];
    const bool anyCab = c.nCab > 0;
    float* L = outL;
    float* R = outR;
    const float keyOct = (static_cast<float>(V.note - 60)) * (1.0f / 12.0f);

    for (int i = 0; i < n; ++i) {
        // -- stolen-voice fade → hand the voice to its pending note --
        float fadeG = 1.0f;
        if (V.fade > 0) {
            --V.fade;
            fadeG = static_cast<float>(V.fade) * c.invFade;
            if (V.fade == 0) {
                if (V.pendNote >= 0) {
                    V.fenv = V.aenv = 0.0f;
                    const int pn = V.pendNote;
                    V.pendNote = -1;
                    startPoly(static_cast<int>(&V - voices_), pn, V.pendVel, V.pendGlide);
                } else {
                    V.active = false;
                    V.gate = false;
                    V.fst = V.ast = 0;
                    V.fenv = V.aenv = 0.0f;
                    V.level = 0.0f;
                    return;
                }
            }
        }
        // -- gates: the keyboard, or a patched Gate in (rising edges retrigger while held) --
        if (V.retrig) {
            V.retrig = false;
            if (V.gate) {
                if (!g1p) V.fst = 1, V.fsh.last = -1;
                if (!g2p) V.ast = 1, V.ash.last = -1;
            }
        }
        if (g1p) {
            const bool g = V.gate && V.gIn1 > 0.25f;
            if (g && !V.g1s) V.fst = 1, V.fsh.last = -1;
            else if (!g && V.g1s && V.fst && V.fst != 3)
                V.fst = 3;
            V.g1s = g;
        }
        if (g2p) {
            const bool g = V.gate && V.gIn2 > 0.25f;
            if (g && !V.g2s) V.ast = 1, V.ash.last = -1;
            else if (!g && V.g2s && V.ast && V.ast != 3)
                V.ast = 3;
            V.g2s = g;
        }
        // -- envelopes (RC curves; the attack aims past 1 like the analog charge — or shaped, #531) --
        // The plain generator inline while the shape is native (the default); the shaped step otherwise.
        if (fNative) {
            advanceRcStep(V.fenv, V.fst, c.fS, fRc);
            V.fsh.p = -1.0f;
        } else {
            advanceRcEnv(V.fenv, V.fst, V.fsh, c.fS, fRc, c.fShape, false);
        }
        if (aNative) {
            advanceRcStep(V.aenv, V.ast, c.aS, aRc);
            V.ash.p = -1.0f;
        } else {
            advanceRcEnv(V.aenv, V.ast, V.ash, c.aS, aRc, c.aShape, false);
        }
        if (V.ast == 0 && !V.gate && V.fade == 0 && !V.retrig) { // asleep: stop computing this voice
            V.active = false;
            V.fst = 0;
            V.level = 0.0f;
            for (int k = 0; k < kOsc; ++k) V.oPrev[k] = 0.0f;
            V.fPrev = V.vPrev = 0.0f;
            return;
        }
        // -- glide (per oscillator) + paraphonic slot fades --
        for (int k = 0; k < kOsc; ++k) {
            const float d = V.tgt[k] - V.pitch[k];
            if (d != 0.0f) {
                if (V.rate[k] < 0.0f) {
                    V.pitch[k] += d * c.glideC;
                    if (std::fabs(d) < 1e-4f) V.pitch[k] = V.tgt[k];
                } else if (V.rate[k] > 0.0f) {
                    const float st = std::min(std::fabs(d), V.rate[k]);
                    V.pitch[k] += d > 0.0f ? st : -st;
                } else
                    V.pitch[k] = V.tgt[k];
            }
            V.g[k] += (V.gT[k] - V.g[k]) * c.fadeC;
        }
        // -- slow random walk (drift) --
        if (--V.wCount <= 0) {
            for (int k = 0; k <= kOsc; ++k) V.wt[k] = V.rng.bi();
            V.wCount = static_cast<int>(sr * (0.4 + 1.6 * V.rng.uni())) + 1;
        }
        for (int k = 0; k <= kOsc; ++k) V.w[k] += (V.wt[k] - V.w[k]) * c.walkC;

        // -- base-rate control targets --
        float pb[kOsc];
        for (int k = 0; k < kOsc; ++k) {
            const bool lfoOn = !c.lfo24 || k == 1 || k == 3;
            pb[k] = V.pitch[k] + c.oscOff[k] + V.det[k] + gPitch_[i] + (lfoOn ? gLfoP_[i] : gVib_[i]) +
                    c.drift * (0.15f * V.oOff[k] + 0.1f * V.w[k]);
        }
        const float fe = V.fenv;
        const float cut = gCut_[i] + gFenv_[i] * fe + c.kbd * keyOct + c.drift * (0.25f * V.oCut + 0.1f * V.w[kOsc]);
        const float ca = cut, cb = cut + gSpace_[i];
        const float amp = V.aenv * velA * fadeG;
        const float duty = gDuty_[i];
        if (V.fresh) {
            for (int k = 0; k < kOsc; ++k) V.pP[k] = pb[k];
            V.pCa = ca;
            V.pCb = cb;
            V.pAmp = amp;
            V.pDuty = duty;
            V.fresh = false;
        }
        const float k0 = gK_[i];
        const float mix[kOsc] = {
            gMix_[0][i] * V.g[0], gMix_[1][i] * V.g[1], gMix_[2][i] * V.g[2], gMix_[3][i] * V.g[3]};
        const float nzL = gNzL_[i], extL = gExt_[i];
        const float* nz = gNoise_ + i * os;
        float* lo = L + i * os;
        float* ro = R + i * os;
        float sv[kSrcN];
        if (anyCab) fillGlobalSources(sv, gLfo_[i], gMw_[i], gAt_[i], gClk_[i]);

        for (int s = 0; s < os; ++s) {
            const float t = static_cast<float>(s + 1) * c.invOs;
            // -- patch (sources from the previous sample) --
            float d[kDstN] = {};
            if (anyCab) {
                fillVoiceSources(sv, V, c, nz[s]);
                for (int q = 0; q < c.nCab; ++q) d[c.cab[q].dst] += c.cab[q].amt * sv[c.cab[q].src];
                V.uIn[0] = d[DstAtten1];
                V.uIn[1] = d[DstAtten2];
                V.uIn[2] = d[DstSum];
                V.gIn1 = d[DstGate1];
                V.gIn2 = d[DstGate2];
            }
            // -- oscillators: 1 → 2 (sync), 3 → 4 (sync) --
            const float du = std::clamp(V.pDuty + (duty - V.pDuty) * t + d[DstPwm], 0.02f, 0.98f);
            float o[kOsc], wrap[kOsc];
            for (int k = 0; k < kOsc; ++k) {
                const float note = V.pP[k] + (pb[k] - V.pP[k]) * t + d[DstPitchAll] + d[DstPitch1 + k];
                const double dt = std::min(440.0 * pentad::exp2f((note - 69.0f) * (1.0f / 12.0f)) * c.invFsOs, 0.45);
                const float sy = (k == 1 && c.sync2) ? wrap[0] : (k == 3 && c.sync4) ? wrap[2] : -1.0f;
                o[k] = oscStep(V.osc[k], dt, c.wave[k], du, sy, wrap[k]);
            }
            // -- mixer (+ noise, EXT: normalled to the VCA output → feedback) --
            const float ext = extInP ? d[DstExtIn] : V.vPrev;
            const float sum = mix[0] * o[0] + mix[1] * o[1] + mix[2] * o[2] + mix[3] * o[3] + nzL * nz[s] + extL * ext;
            float x;
            if (filtInP) x = d[DstFiltIn];
            else
                x = c.drive ? V.sat.process(sum * 0.45 * 2.4) * (1.0f / 1.3f)
                            : V.sat.process(sum * 0.45 * 0.7) * (1.0f / 0.7f);
            // -- dual ladder --
            const float kk = std::clamp(k0 + d[DstReso] * 4.3f, 0.0f, 4.6f);
            const float cA = V.pCa + (ca - V.pCa) * t + d[DstCut1];
            const float cB = V.pCb + (cb - V.pCb) * t + d[DstCut2];
            const float gA = pentad::tanPrewarp(
                nota::math::pi<float> * std::clamp(pentad::exp2f(cA), 8.0f, c.cutMax) * static_cast<float>(c.invFsOs));
            const float gB = pentad::tanPrewarp(
                nota::math::pi<float> * std::clamp(pentad::exp2f(cB), 8.0f, c.cutMax) * static_cast<float>(c.invFsOs));
            float yl, yr;
            if (c.fmode == 0) {
                yl = yr = V.fb.tick(V.fa.tick(x, gA, kk, c.comp, true), gB, kk, c.comp, false);
            } else {
                yl = V.fa.tick(x, gA, kk, c.comp, c.fmode == 2);
                yr = V.fb.tick(x, gB, kk, c.comp, false);
            }
            // -- VCA (Env 2 × CV; its input normalled to the filter) --
            const float a = (V.pAmp + (amp - V.pAmp) * t) * std::clamp(1.0f + d[DstVcaCv], 0.0f, 3.0f);
            float vl = vcaInP ? d[DstVcaIn] : yl, vr = vcaInP ? d[DstVcaIn] : yr;
            vl = std::clamp(vl, -6.0f, 6.0f) * a;
            vr = std::clamp(vr, -6.0f, 6.0f) * a;
            vl -= 0.008f * vl * vl * vl;
            vr -= 0.008f * vr * vr * vr;
            lo[s] += vl;
            ro[s] += vr;
            for (int k = 0; k < kOsc; ++k) V.oPrev[k] = o[k];
            V.fPrev = 0.5f * (yl + yr);
            V.vPrev = std::clamp(0.5f * (vl + vr) * 2.0f, -2.0f, 2.0f);
        }
        for (int k = 0; k < kOsc; ++k) V.pP[k] = pb[k];
        V.pCa = ca;
        V.pCb = cb;
        V.pAmp = amp;
        V.pDuty = duty;
        V.cutA = ca;
        V.cutB = cb;
    }
    V.level = V.aenv * velA * (V.fade > 0 ? static_cast<float>(V.fade) * c.invFade : 1.0f);
}

void Consort::setupDelayRate() {
    dlyD_ = sampleRate_ > 100000.0 ? 4 : sampleRate_ > 50000.0 ? 2 : 1;
    dlyRate_ = sampleRate_ / dlyD_;
    dlyPhase_ = 0;
    dlyAccL_ = dlyAccR_ = 0.0f;
}

void Consort::clearDelay() {
    if (dlyDirty_ && dlyBuf_) std::memset(dlyBuf_.get(), 0, sizeof(float) * static_cast<size_t>(dlyN_) * 4);
    dlyDirty_ = false;
    dlyW_ = 0;
    for (int c = 0; c < 2; ++c) {
        dlyY_[c] = 0.0f;
        dlyPrev_[c] = dlyCur_[c] = 0.0f;
        envIn_[c] = 1e-6f;
        pre_[c].clear();
        post_[c].clear();
        dlyTimeCur_[c] = -1.0f;
    }
    setupDelayRate();
}

float Consort::readGain(int ch, float delay) const { // the compander gain stored beside the signal
    const float* b = dlyBuf_.get() + (2 + ch) * dlyN_;
    const float rp = static_cast<float>(dlyW_) - delay;
    const float fl = std::floor(rp);
    const int i1 = static_cast<int>(fl), mask = dlyN_ - 1;
    const float y1 = b[i1 & mask], y2 = b[(i1 + 1) & mask];
    return y1 + (y2 - y1) * (rp - fl);
}

inline float Consort::readLine(int ch, float delay) const {
    const float* b = dlyBuf_.get() + ch * dlyN_;
    const float rp = static_cast<float>(dlyW_) - delay;
    const float fl = std::floor(rp);
    const float f = rp - fl;
    const int i1 = static_cast<int>(fl);
    const int mask = dlyN_ - 1;
    const float y0 = b[(i1 - 1) & mask], y1 = b[i1 & mask], y2 = b[(i1 + 1) & mask], y3 = b[(i1 + 2) & mask];
    const float c1 = 0.5f * (y2 - y0), c2 = y0 - 2.5f * y1 + 2.0f * y2 - 0.5f * y3,
                c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
    return ((c3 * f + c2) * f + c1) * f + y1;
}

void Consort::processDelay(int n, const float* P) {
    if (!dlyBuf_) return;
    const bool digital = P[DlyDigital] > 0.5f, ping = P[DlyPing] > 0.5f;
    const float baseT = dlySecOf(P[DlyTime]), spc = dlySpacingOf(P[DlySpacing]);
    const float maxT = static_cast<float>((dlyN_ - 8) / dlyRate_);
    const float maxTime = std::min(2.0f, maxT);
    const float slew = 1.0f - static_cast<float>(std::exp(-1.0 / (0.12 * dlyRate_)));
    // BBD bandwidth from the virtual clock (8192 stages): longer delays are darker.
    float gPre[2], kq = 1.2f;
    for (int ch = 0; ch < 2; ++ch) {
        const float tsec = dlyTimeCur_[ch] > 0.0f ? dlyTimeCur_[ch] / static_cast<float>(dlyRate_) : baseT;
        const float fclk = 8192.0f / (2.0f * std::max(tsec, 0.005f));
        const float bw = std::clamp(0.42f * fclk, 600.0f, digital ? 16000.0f : 11000.0f);
        gPre[ch] = std::tan(static_cast<float>(nota::math::pi<double>) *
                            std::min(bw, static_cast<float>(dlyRate_) * 0.45f) / static_cast<float>(dlyRate_));
    }
    const float envA = 1.0f - static_cast<float>(std::exp(-1.0 / (0.002 * dlyRate_)));
    const float envR = 1.0f - static_cast<float>(std::exp(-1.0 / (0.030 * dlyRate_)));
    const int D = dlyD_;
    for (int i = 0; i < n; ++i) {
        dlyAccL_ += dsL_[i];
        dlyAccR_ += dsR_[i];
        if (++dlyPhase_ >= D) {
            dlyPhase_ = 0;
            const float xl = dlyAccL_ / static_cast<float>(D), xr = dlyAccR_ / static_cast<float>(D);
            dlyAccL_ = dlyAccR_ = 0.0f;
            const float tl = std::clamp(baseT * pentad::exp2f(std::clamp(gDlyT_[i], -4.0f, 4.0f)), 0.005f, maxTime);
            const float tr = std::clamp(tl + spc, 0.005f, maxTime);
            const float tgt[2] = {tl * static_cast<float>(dlyRate_), tr * static_cast<float>(dlyRate_)};
            const float fb = gDlyFb_[i];
            float y[2];
            for (int ch = 0; ch < 2; ++ch) {
                if (dlyTimeCur_[ch] < 0.0f) dlyTimeCur_[ch] = tgt[ch];
                dlyTimeCur_[ch] += (tgt[ch] - dlyTimeCur_[ch]) * slew;
                const float dl = std::clamp(dlyTimeCur_[ch], 2.0f, static_cast<float>(dlyN_ - 4));
                const float yc = readLine(ch, dl);
                if (digital) y[ch] = yc;
                else
                    y[ch] = post_[ch].tick(yc * readGain(ch, dl), gPre[ch], kq); // expander + reconstruction filter
                dlyY_[ch] = y[ch];
            }
            float inL, inR;
            if (ping) {
                inL = 0.5f * (xl + xr) + fb * y[1];
                inR = fb * y[0];
            } else {
                inL = xl + fb * y[0];
                inR = xr + fb * y[1];
            }
            const float in[2] = {inL, inR};
            float* b = dlyBuf_.get();
            for (int ch = 0; ch < 2; ++ch) {
                float wv = in[ch];
                wv = wv / (1.0f + std::fabs(wv) * 0.35f); // overload
                float gi = 1.0f;
                if (!digital) { // anti-alias filter + 2:1 compressor + hiss (the expander undoes the gain, not the hiss)
                    wv = pre_[ch].tick(wv, gPre[ch], kq);
                    const float a = std::fabs(wv);
                    envIn_[ch] += (a - envIn_[ch]) * (a > envIn_[ch] ? envA : envR);
                    const float sq = std::sqrt(std::max(envIn_[ch], 1e-6f));
                    wv = wv * (0.25f / sq) + 2.5e-4f * dlyRng_.bi();
                    gi = sq * 4.0f;
                }
                if (!std::isfinite(wv)) wv = 0.0f;
                b[ch * dlyN_ + dlyW_] = wv;
                b[(2 + ch) * dlyN_ + dlyW_] = gi;
                if (wv != 0.0f) dlyDirty_ = true;
            }
            dlyW_ = (dlyW_ + 1) & (dlyN_ - 1);
            dlyPrev_[0] = dlyCur_[0];
            dlyPrev_[1] = dlyCur_[1];
            dlyCur_[0] = y[0];
            dlyCur_[1] = y[1];
        }
        const float fr = D > 1 ? static_cast<float>(dlyPhase_ + 1) / static_cast<float>(D) : 1.0f;
        const float wl = dlyPrev_[0] + (dlyCur_[0] - dlyPrev_[0]) * fr;
        const float wr = dlyPrev_[1] + (dlyCur_[1] - dlyPrev_[1]) * fr;
        const float mx = gDlyMix_[i];
        dsL_[i] += mx * wl;
        dsR_[i] += mx * wr;
    }
}

void Consort::publishTelemetry() {
    const int st = structMode();
    tele_[ScMode].store(static_cast<float>(st), std::memory_order_relaxed);
    tele_[ScActive].store(static_cast<float>(activeCount_), std::memory_order_relaxed);
    tele_[ScPeakL].store(peakL_, std::memory_order_relaxed);
    tele_[ScPeakR].store(peakR_, std::memory_order_relaxed);
    tele_[ScCpu].store(telemetryCpuLoad(), std::memory_order_relaxed);
    tele_[ScOs].store(static_cast<float>(osCur_), std::memory_order_relaxed);
    tele_[ScRate].store(static_cast<float>(sampleRate_), std::memory_order_relaxed);
    tele_[ScStep].store(seqRun_ ? static_cast<float>(curIdx_) : -1.0f, std::memory_order_relaxed);
    tele_[ScBpm].store(
        tSpb_ > 1.0 ? static_cast<float>(60.0 * sampleRate_ / tSpb_) : 120.0f, std::memory_order_relaxed);
    tele_[ScLfo].store(lfoVal_, std::memory_order_relaxed);
    Voice& F = voices_[focus_];
    tele_[ScEnv1].store(F.active ? F.fenv : 0.0f, std::memory_order_relaxed);
    tele_[ScEnv2].store(F.active ? F.aenv : 0.0f, std::memory_order_relaxed);
    publishRcEnvTele(tele_ + ScEnvTele, F.active, F.fst, &F.fsh, F.fenv, pn_[FSustain].load(std::memory_order_relaxed));
    publishRcEnvTele(tele_ + ScEnvTele + kEnvTeleFloats, F.active, F.ast, &F.ash, F.aenv,
        pn_[ASustain].load(std::memory_order_relaxed));
    if (st == 3) { // the four most recent sounding voices
        int idx[kOsc] = {-1, -1, -1, -1};
        for (int v = 0; v < kMaxVoices; ++v) {
            if (!voices_[v].active) continue;
            for (int j = 0; j < kOsc; ++j) {
                if (idx[j] < 0 || voices_[v].order > voices_[idx[j]].order) {
                    for (int q = kOsc - 1; q > j; --q) idx[q] = idx[q - 1];
                    idx[j] = v;
                    break;
                }
            }
        }
        for (int j = 0; j < kOsc; ++j) {
            tele_[ScOscNote + j].store(
                idx[j] >= 0 ? static_cast<float>(voices_[idx[j]].note) : -1.0f, std::memory_order_relaxed);
            tele_[ScOscLvl + j].store(idx[j] >= 0 ? voices_[idx[j]].level : 0.0f, std::memory_order_relaxed);
        }
    } else {
        const Voice& V = voices_[0];
        const int S = slotsOf(st);
        for (int k = 0; k < kOsc; ++k) {
            const int note = slotNote_[slotOfOsc(k, S)];
            const bool on = V.active && note >= 0 && V.gT[k] > 0.0f;
            tele_[ScOscNote + k].store(on ? static_cast<float>(note) : -1.0f, std::memory_order_relaxed);
            tele_[ScOscLvl + k].store(on ? V.aenv * V.g[k] : 0.0f, std::memory_order_relaxed);
        }
    }
    tele_[ScCutA].store(pentad::exp2f(F.cutA), std::memory_order_relaxed);
    tele_[ScCutB].store(pentad::exp2f(F.cutB), std::memory_order_relaxed);
    const float r = static_cast<float>(dlyRate_);
    tele_[ScDlyL].store(dlyTimeCur_[0] > 0.0f ? dlyTimeCur_[0] / r * 1000.0f : 0.0f, std::memory_order_relaxed);
    tele_[ScDlyR].store(dlyTimeCur_[1] > 0.0f ? dlyTimeCur_[1] / r * 1000.0f : 0.0f, std::memory_order_relaxed);
    tele_[ScSeqNote].store(static_cast<float>(seqNote_), std::memory_order_relaxed);
}

} // namespace nota
