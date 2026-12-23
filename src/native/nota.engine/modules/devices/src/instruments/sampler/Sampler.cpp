// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Sampler render loop, modulation (LFO, pitch env, drive, spread), and state cloning.

#include "Sampler.h"

#include "common/EnvShape.h"
#include <nota/math/Constants.h>

#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <memory>
#include <utility>

namespace nota {
namespace {

constexpr std::array<double, 8> kLfoBeatDivs{8.0, 4.0, 2.0, 1.0, 0.5, 0.25, 0.125, 0.0625};

int lfoShapeOf(float normalized) noexcept {
    return std::clamp(static_cast<int>(std::lround(normalized * 4.0f)), 0, 4);
}

float evalLfoShape(int shape, double phase, float hold) noexcept {
    switch (shape) {
    case 0: return static_cast<float>(std::sin(2.0 * nota::math::pi<double> * phase));
    case 1: return static_cast<float>(1.0 - 4.0 * std::abs(phase - 0.5));
    case 2: return static_cast<float>(1.0 - 2.0 * phase);
    case 3: return phase < 0.5 ? 1.0f : -1.0f;
    default: return hold;
    }
}

} // namespace

int32_t Sampler::lfoPreview(int32_t part, int32_t side, int32_t lfo, float* output, int32_t count,
    dsp::capabilities::LfoPreviewPosition& position) const {
    if (part != 0 || side != 0 || lfo != 0 || !output || count <= 0) return 0;
    const int shape = lfoShapeOf(pn_[LfoShape].load(std::memory_order_relaxed));
    const auto live = lfoPosition_.load(std::memory_order_relaxed);
    uint32_t previewRandom = kRandomSeed;
    const float held = live.phase >= 0.0f ? live.held : randomSigned(previewRandom);
    position = {live.phase, live.phase >= 0.0f ? evalLfoShape(shape, live.phase, held) : 0.0f};
    for (int32_t i = 0; i < count; ++i) output[i] = evalLfoShape(shape, static_cast<double>(i) / count, held);
    return count;
}

void Sampler::render(float* out, int32_t frames) {
    dsp::SnapshotHistory<SamplerProgram>::RenderScope scope(program_);
    dsp::SnapshotHistory<SamplerStretchBank>::RenderScope stretchScope(stretch_);
    const auto* program = program_.live();
    auto* stretchBank = stretch_.live();

    const int queued = preview_.exchange(0, std::memory_order_relaxed);
    editorAuditionStarted = queued > 0;
    if (editorAuditionStarted) startVoice(queued - 1, 1.0f, true);

    if (!isPedalDown()) {
        for (auto& v : voices_)
            if (v.active && v.sustained) {
                v.sustained = false;
                v.stage = Stage::Release;
                v.fStage = Stage::Release;
            }
    }

    if (idle_) return;
    if (!sample_ || sample_->empty()) {
        publishIdle();
        quietSamples_ += static_cast<uint64_t>(frames);
        if (quietSamples_ > kIdleSamples) idle_ = true;
        return;
    }

    const double N = static_cast<double>(sample_->frames);
    double startF = std::clamp(pn_[Start].load(std::memory_order_relaxed), 0.0f, 1.0f) * N;
    double endF = std::clamp(pn_[End].load(std::memory_order_relaxed), 0.0f, 1.0f) * N;
    if (endF <= startF + 1) endF = std::min(N, startF + 1);
    double loopA = std::clamp(pn_[LoopStart].load(std::memory_order_relaxed), 0.0f, 1.0f) * N;
    double loopB = std::clamp(pn_[LoopEnd].load(std::memory_order_relaxed), 0.0f, 1.0f) * N;
    loopA = std::clamp(loopA, startF, endF);
    loopB = std::clamp(loopB, startF, endF);
    if (loopB <= loopA + 1) loopB = std::min(endF, loopA + 1);
    const int loopMode = loopModeOf();
    const double loopLen = loopB - loopA;
    double xf = pn_[LoopXfade].load(std::memory_order_relaxed) * 0.2 * sampleRate_;
    xf = std::clamp(xf, 0.0, loopLen * 0.5);

    const int32_t root = rootNote_.load(std::memory_order_relaxed);
    const double pitchOff = (pn_[Transpose].load(std::memory_order_relaxed) - 0.5) * 48.0 +
                            (pn_[Detune].load(std::memory_order_relaxed) - 0.5) * 1.0;
    const double pTrack = pn_[PitchTrack].load(std::memory_order_relaxed);
    const double srcRatio = sample_->sourceSampleRate / sampleRate_;
    const float gain = pn_[Volume].load(std::memory_order_relaxed) *
                       static_cast<float>(std::pow(10.0, gainDb(pn_[Gain].load(std::memory_order_relaxed)) / 20.0)) *
                       pn_[Output].load(std::memory_order_relaxed);
    const double pan = pn_[Pan].load(std::memory_order_relaxed) * 2.0 - 1.0;
    const float gl = static_cast<float>(std::cos((pan + 1.0) * nota::math::pi<double> / 4.0));
    const float gr = static_cast<float>(std::sin((pan + 1.0) * nota::math::pi<double> / 4.0));

    const float atkRate = static_cast<float>(1.0 / (secOf(Attack, 0.0005, 4.0) * sampleRate_));
    const float decRate = static_cast<float>(1.0 / (secOf(Decay, 0.002, 6.0) * sampleRate_));
    const float relRate = static_cast<float>(1.0 / (secOf(Release, 0.002, 6.0) * sampleRate_));
    const float sustain = pn_[Sustain].load(std::memory_order_relaxed);
    const EnvBends bend = envBends({pn_[DCurve].load(std::memory_order_relaxed),
        pn_[RCurve].load(std::memory_order_relaxed), pn_[EnvExp].load(std::memory_order_relaxed)});
    const float velAmt = pn_[VelAmount].load(std::memory_order_relaxed);

    const double glideSec = glideSeconds(pn_[Glide].load(std::memory_order_relaxed));
    const double glideK = glideSec > 0.0 ? 1.0 - std::exp(-static_cast<double>(kCtl) / (glideSec * sampleRate_)) : 1.0;

    const int fType = filterTypeOf();
    const bool fSlope24 = pn_[FilterSlope].load(std::memory_order_relaxed) >= 0.5f;
    const double baseCut = expMap(pn_[Cutoff].load(std::memory_order_relaxed), 20.0, 20000.0);
    const double kTrack = pn_[FilterKeyTrack].load(std::memory_order_relaxed);
    const double k = 2.0 - 1.9 * pn_[Resonance].load(std::memory_order_relaxed);
    const bool envOn = pn_[EnvCutoff].load(std::memory_order_relaxed) > 0.5f;
    const double envOct = envOn ? envOctaves(pn_[EnvAmount].load(std::memory_order_relaxed)) : 0.0;
    const double velFiltOct = envOctaves(pn_[VelFilter].load(std::memory_order_relaxed));
    const float fAtkRate = static_cast<float>(1.0 / (secOf(FAttack, 0.0005, 4.0) * sampleRate_));
    const float fDecRate = static_cast<float>(1.0 / (secOf(FDecay, 0.002, 6.0) * sampleRate_));
    const float fRelRate = static_cast<float>(1.0 / (secOf(FRelease, 0.002, 6.0) * sampleRate_));
    const float fSustain = pn_[FSustain].load(std::memory_order_relaxed);
    const float driveGain =
        pn_[FilterDrive].load(std::memory_order_relaxed) > 0.001f
            ? static_cast<float>(std::pow(10.0, filterDriveDb(pn_[FilterDrive].load(std::memory_order_relaxed)) / 20.0))
            : 1.0f;

    // Modulation parameters (LFO, Pitch Envelope, Spread, Pan Random, Pitch Bend & Mod Wheel).
    const double bendRange = bendSemis(pn_[BendRange].load(std::memory_order_relaxed));
    const double paramBendSt = (pn_[Bend].load(std::memory_order_relaxed) - 0.5) * 2.0 * bendRange;
    const float modWheel = pn_[ModWheel].load(std::memory_order_relaxed);
    const float wheelLfoAmt = pn_[WheelLfo].load(std::memory_order_relaxed);
    const float lfoScale = 1.0f - wheelLfoAmt + wheelLfoAmt * modWheel;
    const double wheelCutOct = envOctaves(pn_[WheelCutoff].load(std::memory_order_relaxed)) * modWheel;
    const double mpePressCut = (pn_[MpePressure].load(std::memory_order_relaxed) - 0.5) * 8.0;
    const float mpePressLvl = pn_[PressureLevel].load(std::memory_order_relaxed);
    const double mpeSlideCut = (pn_[MpeSlide].load(std::memory_order_relaxed) - 0.5) * 8.0;
    float exAdd[dsp::kExprDims];
    gexpr_.offsets(static_cast<float>(bendRange), exAdd);
    const float exCoef = dsp::exprSmoothCoef(sampleRate_);

    const bool lfoSync = pn_[LfoSync].load(std::memory_order_relaxed) > 0.5f;
    const int lfoShape = lfoShapeOf(pn_[LfoShape].load(std::memory_order_relaxed));
    const double spbFallback = samplesPerBeat_ > 0.0 ? samplesPerBeat_ : sampleRate_ * 0.5;
    const double lfoInc =
        lfoSync ? static_cast<double>(kCtl) /
                      (kLfoBeatDivs[static_cast<std::size_t>(std::clamp<int>(
                           static_cast<int>(std::lround(pn_[LfoRate].load(std::memory_order_relaxed) * 7.0f)), 0, 7))] *
                          spbFallback)
                : lfoRateHz(pn_[LfoRate].load(std::memory_order_relaxed)) * kCtl / sampleRate_;
    const double lfoPitch = lfoPitchSt(pn_[LfoPitch].load(std::memory_order_relaxed)) * lfoScale;
    const double lfoCutoff = lfoOctaves(pn_[LfoCutoff].load(std::memory_order_relaxed)) * lfoScale;
    const float lfoVol = pn_[LfoVol].load(std::memory_order_relaxed) * lfoScale;
    const double lfoPan = pn_[LfoPan].load(std::memory_order_relaxed) * lfoScale;
    const float pAtkInc = static_cast<float>(kCtl / (secOf(PitchEnvAtt, 0.0005, 4.0) * sampleRate_));
    const float pDecInc = static_cast<float>(kCtl / (secOf(PitchEnvDec, 0.002, 6.0) * sampleRate_));
    const double pEnvAmt = pitchEnvSt(pn_[PitchEnvAmt].load(std::memory_order_relaxed));
    const float spread = pn_[Spread].load(std::memory_order_relaxed);
    const double panRandAmt = pn_[PanRandom].load(std::memory_order_relaxed);

    const bool gated = program && program->policy == SamplerSlicePolicy::Gate;
    const bool explicitTrigger = program && program->oneShotPad;
    const bool canOneShot = !gated && loopMode == 0 && (explicitTrigger || voiceModeOf() != 1);
    int nActive = 0;
    float peak = 0.0f, ownPeak = 0.0f;
    for (auto& v : voices_) {
        if (!v.active) continue;
        const bool wet = v.playback != SamplerPlayback::Repitch && stretchBank != nullptr;
        const bool bounded = wet || v.sliced;
        const auto voiceIndex = static_cast<int>(&v - voices_);
        double tempoRatio = v.playback == SamplerPlayback::Sync && v.sourceBpm > 0.0 && samplesPerBeat_ > 0.0
                                ? 60.0 * sampleRate_ / (samplesPerBeat_ * v.sourceBpm)
                                : 1.0;
        if (v.keyUp && !(v.sliced ? v.trigger : canOneShot) && v.stage != Stage::Release) {
            v.stage = Stage::Release;
            v.fStage = Stage::Release;
        }
        ++nActive;

        double inc = 0.0, a1 = 0.0, a2 = 0.0, a3 = 0.0;
        float vgl = gl, vgr = gr, lfoAmp = 1.0f, pressAmp = 1.0f;
        const double length = std::max(1.0, v.end - v.start);
        const bool loopingSlice = v.sliced && v.sliceLoop != SamplerSliceLoop::Off;

        for (int32_t i = 0; i < frames; ++i) {
            v.ex.tick(exAdd, exCoef);
            if ((i % kCtl) == 0) {
                v.lfoPhase += lfoInc;
                if (v.lfoPhase >= 1.0) {
                    v.lfoPhase -= std::floor(v.lfoPhase);
                    v.lfoHold = nextRandomSigned();
                }
                v.lfoVal = evalLfoShape(lfoShape, v.lfoPhase, v.lfoHold);
                if (v.pStage == PitchStage::Attack) {
                    v.pEnv += pAtkInc;
                    if (v.pEnv >= 1.0f) {
                        v.pEnv = 1.0f;
                        v.pStage = PitchStage::Decay;
                    }
                } else if (v.pStage == PitchStage::Decay) {
                    v.pEnv -= pDecInc;
                    if (v.pEnv <= 0.0f) {
                        v.pEnv = 0.0f;
                        v.pStage = PitchStage::Off;
                    }
                }

                v.note += (v.pitch - v.note) * (v.sliced ? 1.0 : glideK);
                if (std::abs(v.pitch - v.note) < 1e-4) v.note = v.pitch;
                const double playedNote = v.sliced ? root : v.note;
                const double modSt = paramBendSt + v.ex.bend() + v.lfoVal * lfoPitch + v.pEnv * pEnvAmt;
                const double pitch = ((playedNote - root) * pTrack + pitchOff + modSt) / 12.0;
                inc = std::pow(2.0, pitch) * srcRatio;

                if (wet) {
                    const double pitchScale = std::exp2(std::clamp(pitch, -4.0, 4.0));
                    const int32_t chunk = std::min(frames - i, SamplerStretchBank::kChunk);
                    double localRatio = tempoRatio;
                    if (v.warped && program && program->warpCount >= 2) {
                        const double srcBpm = v.sourceBpm > 0.0 ? v.sourceBpm : 120.0;
                        const double stretchSpb = sampleRate_ * (60.0 / srcBpm);
                        const double spb = (v.playback == SamplerPlayback::Sync && samplesPerBeat_ > 0.0)
                                               ? samplesPerBeat_
                                               : stretchSpb;
                        const double fpb =
                            v.sourceBpm > 0.0 ? sample_->sourceSampleRate * 60.0 / v.sourceBpm : spb * srcRatio;
                        if (!v.beatInit) {
                            const double entry = v.dir < 0 ? v.end : v.start;
                            v.beatCursor = program->warpBeatAtFrame(entry, fpb) - program->warpMarkers[0].beat;
                            v.beatInit = true;
                        }
                        const double f0 = program->warpFrameAtBeat(v.beatCursor, fpb);
                        v.beatCursor += static_cast<double>(v.dir) * (static_cast<double>(chunk) / spb);
                        const double f1 = program->warpFrameAtBeat(v.beatCursor, fpb);
                        localRatio = std::clamp(
                            ((f1 - f0) * static_cast<double>(v.dir)) / (static_cast<double>(chunk) * srcRatio), 0.1,
                            10.0);
                        tempoRatio = localRatio;
                    }
                    if (v.prime || v.bank != stretchBank) {
                        stretchBank->begin(voiceIndex, srcRatio, v.cursor / std::max(1e-6, srcRatio));
                        v.bank = stretchBank;
                        v.prime = false;
                    }
                    stretchBank->render(
                        voiceIndex, *sample_, v.start, v.end, v.dir, localRatio, pitchScale, v.formantShift, chunk);
                }

                if (fType > 0) {
                    double fc = baseCut;
                    if (kTrack > 0.0) fc *= std::pow(2.0, kTrack * (v.note - root) / 12.0);
                    if (envOn) fc *= std::pow(2.0, envOct * v.fEnv);
                    if (std::abs(velFiltOct) > 1e-4) fc *= std::pow(2.0, velFiltOct * v.velocity);
                    if (std::abs(lfoCutoff) > 1e-4) fc *= std::pow(2.0, lfoCutoff * v.lfoVal);
                    if (std::abs(wheelCutOct) > 1e-4) fc *= std::pow(2.0, wheelCutOct);
                    if (std::abs(mpePressCut) > 1e-4) fc *= std::pow(2.0, v.ex.pressure() * mpePressCut);
                    if (std::abs(mpeSlideCut) > 1e-4) fc *= std::pow(2.0, v.ex.slide() * mpeSlideCut);
                    v.cutoff = std::clamp(fc, 20.0, sampleRate_ * 0.49);
                    const double g = std::tan(nota::math::pi<double> * v.cutoff / sampleRate_);
                    a1 = 1.0 / (1.0 + g * (g + k));
                    a2 = g * a1;
                    a3 = g * a2;
                }

                lfoAmp = lfoVol > 0.001f ? std::max(0.0f, 1.0f + v.lfoVal * lfoVol * 0.5f - lfoVol * 0.5f) : 1.0f;
                pressAmp = 1.0f + v.ex.pressure() * (mpePressLvl * 2.0f);
                const double spreadBias = spread > 0.001f ? ((voiceIndex & 1) ? 0.35 : -0.35) * spread : 0.0;
                const double vp = std::clamp(pan + v.panBias * panRandAmt + v.lfoVal * lfoPan + spreadBias, -1.0, 1.0);
                vgl = static_cast<float>(std::cos((vp + 1.0) * nota::math::pi<double> / 4.0));
                vgr = static_cast<float>(std::sin((vp + 1.0) * nota::math::pi<double> / 4.0));
            }

            stepEnv(v.env, v.stage, v.shape, atkRate, decRate, sustain, relRate, bend);
            if (fType > 0 && envOn) stepEnv(v.fEnv, v.fStage, v.fShape, fAtkRate, fDecRate, fSustain, fRelRate, bend);
            if (v.stage == Stage::Off) v.active = false;
            if (!v.active) break;

            float ls, rs;
            if (wet) {
                ls = stretchBank->left(voiceIndex, i % SamplerStretchBank::kChunk);
                rs = stretchBank->right(voiceIndex, i % SamplerStretchBank::kChunk);
            } else if (v.sliced) {
                readSlice(v, ls, rs);
            } else {
                readInterp(v.pos, ls, rs);
            }

            if (spread > 0.001f) {
                const float mid = 0.5f * (ls + rs);
                const float side = 0.5f * (ls - rs) * (1.0f + spread * 0.75f);
                ls = mid + side;
                rs = mid - side;
            }

            if (!bounded && loopMode == 1 && xf > 1.0 && v.dir > 0 && v.pos > loopB - xf) {
                const double t = (v.pos - (loopB - xf)) / xf;
                float hl, hr;
                readInterp(v.pos - loopLen, hl, hr);
                ls = static_cast<float>(ls * (1.0 - t) + hl * t);
                rs = static_cast<float>(rs * (1.0 - t) + hr * t);
            }

            if (fType > 0) {
                if (driveGain > 1.001f) {
                    ls = std::tanh(ls * driveGain);
                    rs = std::tanh(rs * driveGain);
                }
                ls = svf(v.ic1L, v.ic2L, ls, a1, a2, a3, k, fType);
                rs = svf(v.ic1R, v.ic2R, rs, a1, a2, a3, k, fType);
                if (fSlope24) {
                    ls = svf(v.ic1L2, v.ic2L2, ls, a1, a2, a3, k, fType);
                    rs = svf(v.ic1R2, v.ic2R2, rs, a1, a2, a3, k, fType);
                }
            }

            const double advance = wet ? srcRatio * tempoRatio : inc;
            float edge = 1.0f;
            if (bounded) {
                const double fadeIn = std::min(length * 0.5, advance * sampleRate_ * v.fadeInSec);
                if (fadeIn > 0.0 && v.cursor < fadeIn) edge *= static_cast<float>(v.cursor / fadeIn);
                if (!loopingSlice) {
                    const double fadeOut = std::min(length * 0.5, advance * sampleRate_ * v.fadeOutSec);
                    if (fadeOut > 0.0 && length - v.cursor < fadeOut)
                        edge *= static_cast<float>((length - v.cursor) / fadeOut);
                }
            }
            const float amp = v.env * (velAmt * v.velocity + (1.0f - velAmt)) * gain * edge * lfoAmp * pressAmp;
            out[i * 2] += ls * amp * vgl;
            out[i * 2 + 1] += rs * amp * vgr;
            ownPeak = std::max(ownPeak, std::max(std::fabs(ls * amp * vgl), std::fabs(rs * amp * vgr)));

            if (bounded) {
                v.cursor += advance;
                if (loopingSlice) {
                    if (v.cursor >= length) {
                        const double wraps = std::floor(v.cursor / length);
                        v.cursor -= wraps * length;
                        if (v.sliceLoop == SamplerSliceLoop::PingPong && (static_cast<int64_t>(wraps) & 1) != 0)
                            v.dir = -v.dir;
                        if (wet) v.prime = true;
                    }
                    v.pos = v.dir > 0 ? v.start + v.cursor : std::max(v.start, v.end - 1.0 - v.cursor);
                    continue;
                }
                v.pos = v.dir > 0 ? v.start + v.cursor : std::max(v.start, v.end - 1.0 - v.cursor);
                if (v.cursor >= length) {
                    v.active = false;
                    break;
                }
                continue;
            }
            v.pos += inc * v.dir;
            if (loopMode == 1) {
                if (v.dir > 0) {
                    if (v.pos >= loopB) v.pos -= loopLen;
                } else {
                    if (v.pos <= loopA) v.pos += loopLen;
                }
            } else if (loopMode == 2) {
                if (v.pos >= loopB) {
                    v.pos = loopB - (v.pos - loopB);
                    v.dir = -1;
                } else if (v.pos <= loopA) {
                    v.pos = loopA + (loopA - v.pos);
                    v.dir = 1;
                }
            } else {
                if (v.pos >= endF || v.pos < startF) {
                    v.active = false;
                    break;
                }
            }
        }
    }
    globalLfoPhase_ += lfoInc * (static_cast<double>(frames) / kCtl);
    globalLfoPhase_ -= std::floor(globalLfoPhase_);

    for (int32_t i = 0; i < frames * 2; ++i) peak = std::max(peak, std::abs(out[i]));
    Voice* best = nullptr;
    int still = 0;
    for (auto& v : voices_)
        if (v.active) {
            ++still;
            if (!best || v.env > best->env) best = &v;
        }
    playPos_.store(best ? static_cast<float>(best->pos / N) : -1.0f, std::memory_order_relaxed);
    activeVoices_.store(nActive, std::memory_order_relaxed);
    tele_[0].store(static_cast<float>(nActive), std::memory_order_relaxed);
    tele_[1].store(best ? static_cast<float>(best->pos / N) : -1.0f, std::memory_order_relaxed);
    tele_[2].store(best ? best->env : 0.0f, std::memory_order_relaxed);
    tele_[3].store(best ? static_cast<float>(static_cast<int>(best->stage)) : -1.0f, std::memory_order_relaxed);
    tele_[4].store(best ? static_cast<float>(best->note) : -1.0f, std::memory_order_relaxed);
    tele_[5].store(best && fType > 0 ? static_cast<float>(best->cutoff) : -1.0f, std::memory_order_relaxed);
    if (peak > tele_[6].load(std::memory_order_relaxed)) tele_[6].store(peak, std::memory_order_relaxed);
    tele_[7].store(static_cast<float>(heldN_), std::memory_order_relaxed);
    lfoPosition_.store(best ? LfoVoicePosition{static_cast<float>(best->lfoPhase), best->lfoHold} : LfoVoicePosition{},
        std::memory_order_relaxed);
    publishEnvTele(tele_ + 8, best != nullptr, best ? best->stage : Stage::Off, best ? &best->shape : nullptr,
        best ? best->env : 0.0f, sustain);

    if (still == 0 && ownPeak <= 1.0e-5f) {
        quietSamples_ += static_cast<uint64_t>(frames);
        if (quietSamples_ > kIdleSamples) idle_ = true;
    } else {
        quietSamples_ = 0;
        idle_ = false;
    }
}

} // namespace nota
