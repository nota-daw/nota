// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Flux implementation. Behavioural deltas are the auto-sleep flag plus FastMath on downstream values
// only (drive saturation + output soft-clip via tanhPrecise; Motion/drift LFOs via
// fast_math::sin). The pitch-defining sub-oscillator sine stays std::-exact.

#include "FluxSynth.h"
#include <nota/math/Constants.h>

#include "common/DeviceMath.h"
#include <vector>
#include <string>
#include <memory>
#include <cstring>
#include <cstdint>
#include <cstddef>
#include <cmath>
#include <atomic>
#include <algorithm>
#include <initializer_list>
#include "nota/dsp/rt/SilenceGate.h"

namespace nota {

FluxSynth::FluxSynth() {
    set(VecX, 0.34f);
    set(VecY, 0.28f);
    set(Listen, 0.72f);
    set(Target, 1.0f); // Target: Vector (index 3)
    set(Age, 0.30f);
    set(Motion, 0.45f);
    set(MotRate, 0.40f); // MotRate: 1/4
    set(Filter, 0.62f);
    set(Env, 0.55f);
    set(Space, 0.40f);
    set(Glide, 0.0f);
    set(Tune, 0.5f);
    set(Gain, 0.72f);
}

void FluxSynth::setSampleRate(double sr) {
    sampleRate_ = sr > 0 ? sr : 44100.0;
    verb_.init(sampleRate_);
    controlOffset_ = 0;
    sidechainEnergy_ = sidechainHighEnergy_ = 0;
    wake();
}

void FluxSynth::setTransport(double beatStart, double spb, bool playing) {
    if (spb > 0.0) spb_ = spb;
    beatStart_ = beatStart;
    playing_ = playing;
}

void FluxSynth::wake() {
    gate_.wake();
}

std::string FluxSynth::pluginParamId(int32_t i) const {
    static const char* ids[] = {"vecx", "vecy", "listen", "target", "age", "motion", "motrate", "filter", "env",
        "space", "glide", "tune", "gain"};
    return (i >= 0 && i < kNumParams) ? std::string(ids[i]) : std::string{};
}

std::string FluxSynth::pluginParamName(int32_t i) const {
    static const char* nm[] = {"Vector X", "Vector Y", "Listen", "Target", "Age", "Motion", "Motion Rate", "Filter",
        "Env", "Space", "Glide", "Tune", "Gain"};
    return (i >= 0 && i < kNumParams) ? std::string(nm[i]) : std::string{};
}

void FluxSynth::pluginParamSet(int32_t i, float v) {
    if (i >= 0 && i < kNumParams) pn_[i].store(std::clamp(v, 0.0f, 1.0f), std::memory_order_relaxed);
    wake();
}

int32_t FluxSynth::pluginParamIndexOfId(const std::string& id) const {
    for (int32_t i = 0; i < kNumParams; ++i)
        if (pluginParamId(i) == id) return i;
    return -1;
}

std::vector<uint8_t> FluxSynth::getState() const {
    std::vector<uint8_t> b(kNumParams * sizeof(float));
    for (int i = 0; i < kNumParams; ++i) {
        float v = pn_[i].load(std::memory_order_relaxed);
        std::memcpy(b.data() + static_cast<size_t>(i) * sizeof(float), &v, sizeof(float));
    }
    return b;
}

void FluxSynth::setState(const uint8_t* data, int32_t size) {
    if (!data) return;
    const int n = std::min<int>(kNumParams, size / static_cast<int>(sizeof(float)));
    for (int i = 0; i < n; ++i) {
        float v;
        std::memcpy(&v, data + static_cast<size_t>(i) * sizeof(float), sizeof(float));
        if (std::isfinite(v)) pn_[i].store(std::clamp(v, 0.0f, 1.0f), std::memory_order_relaxed);
    }
    wake();
}

std::shared_ptr<Instrument> FluxSynth::clone() const {
    auto s = std::make_shared<FluxSynth>();
    for (int i = 0; i < kNumParams; ++i)
        s->pn_[i].store(pn_[i].load(std::memory_order_relaxed), std::memory_order_relaxed);
    s->setSampleRate(sampleRate_);
    return s;
}

int32_t FluxSynth::scopeRead(float* out, int32_t maxN) const {
    const int n = std::min(maxN, static_cast<int>(kScopeN));
    for (int i = 0; i < n; ++i) out[i] = scope_[i].load(std::memory_order_relaxed);
    return n;
}

void FluxSynth::noteOn(int32_t pitch, float velocity) {
    const bool glideOn = get(Glide) > 0.001f;
    Voice* v = findFreeVoice();
    v->pitch = pitch;
    v->freqTarget = 440.0 * std::pow(2.0, (pitch - 69) / 12.0);
    v->freqCur = (glideOn && lastFreq_ > 0.0) ? lastFreq_ : v->freqTarget;
    v->vel = velocity;
    v->phM = 0.0;
    v->phMu = noise();
    v->phS = 0.0; // the unison twin starts off-phase
    v->aEnv = 0.0f;
    v->aStage = Stage::Attack;
    v->s1[0] = v->s1[1] = 0.0;
    v->rndDet = noise() * 2.0f - 1.0f;
    v->pan = (noise() * 2.0f - 1.0f);
    v->active = true;
    v->seq = ++noteSeq_;
    lastFreq_ = v->freqTarget;
    wake();
}

void FluxSynth::noteOff(int32_t pitch) {
    Voice* oldest = nullptr;
    for (auto& v : voices_)
        if (v.active && v.pitch == pitch && v.aStage != Stage::Release && (!oldest || v.seq < oldest->seq)) oldest = &v;
    if (oldest) oldest->aStage = Stage::Release;
    wake();
}

void FluxSynth::allNotesOff() {
    for (auto& v : voices_) v.active = false;
    wake();
}

bool FluxSynth::hasActiveSidechainSignal(int32_t frames) const noexcept {
    return renderedSidechainSource() >= 0 && scBuf_ != nullptr && scFrames_ > 0 &&
           !dsp::SilenceGate::isBufferSilent(
               scBuf_, std::min(frames, scFrames_) * 2, dsp::SilenceGate::kDefaultReleaseThreshold);
}

void FluxSynth::render(float* out, int32_t frames) {
    bool skip = false;
    const uint32_t gateEpoch = gate_.beginBlock(&skip);
    // Asleep, Flux keeps every clock a silent block would advance (64-frame grid, Motion,
    // React followers, analog drift, the noise generator) and starts from an empty reverb,
    // so where the gate fell asleep — which depends on the callback size — does not change
    // how the next note sounds. needsIdleRender() keeps the engine calling it while asleep.
    const bool idle = skip && !hasActiveSidechainSignal(frames);
    if (idle && !asleep_) verb_.clear();
    asleep_ = idle;
    hasSource_ = renderedSidechainSource() >= 0;
    bool active = false;
    for (int offset = 0; offset < frames;) {
        const int count = std::min(frames - offset, kControlFrames - controlOffset_);
        const int available = std::clamp(scFrames_ - offset, 0, count);
        scActiveBlock_ = hasSource_ && scBuf_ && available > 0 &&
                         !dsp::SilenceGate::isBufferSilent(
                             scBuf_ + 2 * offset, available * 2, dsp::SilenceGate::kDefaultReleaseThreshold);
        if (controlOffset_ == 0) advanceMotion();
        if (!idle) active |= renderBlock(out + offset * 2, count);
        else
            advanceSilence(count);
        if (hasSource_ && scBuf_ && available) accumulateSidechain(scBuf_ + offset * 2, available);
        offset += count;
        controlOffset_ += count;
        if (controlOffset_ == kControlFrames) {
            const float rms = static_cast<float>(std::sqrt(sidechainEnergy_ / kControlFrames));
            const float high = static_cast<float>(std::sqrt(sidechainHighEnergy_ / kControlFrames));
            updateFollowers(
                rms, hasSource_ ? std::clamp(high / (rms + 1e-5f) * 0.8f, 0.0f, 1.0f) : 0.5f, kControlFrames);
            sidechainEnergy_ = sidechainHighEnergy_ = 0;
            controlOffset_ = 0;
        }
    }
    scBuf_ = nullptr;
    scFrames_ = 0;
    if (!idle) gate_.observe(active, frames, gateEpoch);
}

void FluxSynth::advanceSilence(int32_t frames) {
    // Exactly what renderBlock does per sample with no voice sounding.
    const double driftInc = 0.4 * (1.0 / sampleRate_);
    for (int32_t i = 0; i < frames; ++i) {
        driftPhase_ += driftInc;
        if (driftPhase_ >= 1.0) driftPhase_ -= 1.0;
        noise(); // the two hiss samples
        noise();
    }
}

void FluxSynth::advanceMotion() {
    const int rIdx = std::clamp(static_cast<int>(std::lround(get(MotRate) * 5.0f)), 0, 5);
    motionPhase_ += kControlFrames / std::max(1.0, kMotBeats[rIdx] * spb_);
    motionPhase_ -= std::floor(motionPhase_);
}

bool FluxSynth::renderBlock(float* out, int32_t frames) {
    // ---- 1) React: the followers run on the 64-frame control grid (render) ----
    const int target = std::clamp(static_cast<int>(std::lround(get(Target) * 3.0f)), 0, 3);
    const float react = reactAmt_;
    const float filterReact = target == 0 ? react : 0.0f;
    const float pitchReact = target == 1 ? react : 0.0f;
    const float spaceReact = target == 2 ? react : 0.0f;
    const bool vecReact = target == 3;

    // ---- 2) Motion: tempo-synced internal drift of the vector ----------
    const double motion = get(Motion);
    // Slow vector drift — not pitch, so the fast sine is transparent here.
    const double dx = motion * 0.14 * fast_math::sin(static_cast<float>(motionPhase_));
    const double dy =
        motion * 0.14 * fast_math::sin(static_cast<float>(motionPhase_ * 0.5 + 1.2 / nota::math::tau<double>));

    // ---- 3) Effective vector (base + motion + React) → four-world blend -
    double vx = get(VecX) + dx + (vecReact ? react * 0.32 : 0.0);
    double vy = get(VecY) + dy + (vecReact ? react * ((scTilt_ - 0.5) * 0.6 + 0.10) : 0.0);
    vx = std::clamp(vx, 0.0, 1.0);
    vy = std::clamp(vy, 0.0, 1.0);
    World w = blend(vx, vy);

    // ---- 4) Per-block DSP coefficients from the blended world -----------
    const double cutN =
        std::clamp(w.cutoff * 0.55 + (get(Filter) - 0.5) * 0.9 + w.bright * 0.18 + filterReact * 0.45, 0.02, 0.99);
    const double fc = std::clamp(expMap(cutN, 50.0, 18000.0), 40.0, sampleRate_ * 0.47);
    const double k = std::clamp(2.0 - 1.9 * w.reso, 0.10, 2.0);
    setSvf(a1_, a2_, a3_, fc, k);
    const double drive = 1.0 + w.drive * 7.0;
    const double driveMk = 1.0 / fast_math::tanhPrecise(static_cast<float>(drive));
    const double waveMix = w.wave;
    const double m01 = std::clamp(waveMix * 2.0, 0.0, 1.0); // saw → square
    const double noiseMix = std::clamp((waveMix - 0.5) * 2.0, 0.0, 1.0);
    const float subLvl = static_cast<float>(w.subLvl);
    // Adaptive unison: a twin of the morph oscillator, detuned by the world's spread
    // (and a little more with Age), mixed in at equal power.
    const double uniMix = std::clamp(w.uni, 0.0, 1.0);
    const double uniDet = std::exp2(uniMix * (7.0 + get(Age) * 8.0) / 1200.0);
    const double uniNorm = 1.0 / std::sqrt(1.0 + uniMix * uniMix);

    // amp ADSR from Env macro (pad ⇠⇢ pluck).
    const double e = get(Env);
    const float aA = rateOf(lerp(0.60, 0.002, e));
    const float aD = rateOf(lerp(0.30, 0.16, e));
    const float aS = static_cast<float>(lerp(0.85, 0.0, e));
    const float aR = rateOf(lerp(1.20, 0.22, e));

    const double age = get(Age);
    const double tuneMult = std::exp2((get(Tune) - 0.5) * 100.0 / 1200.0); // ±50 cents
    const double pitchReactMult = std::exp2(pitchReact * 3.0 / 12.0);      // up to +3 semis
    const double glide = get(Glide);
    const double glideCoef = glide > 0.001 ? (1.0 - std::exp(-1.0 / (expMap(glide, 0.005, 0.6) * sampleRate_))) : 1.0;
    const double invSr = 1.0 / sampleRate_;
    const float gain = static_cast<float>(get(Gain) * 0.5); // headroom for polyphony (voices sum below)
    const float space = static_cast<float>(std::clamp(get(Space) + spaceReact * 0.5f, 0.0f, 1.0f));
    const float wetAmt = space * 0.6f;
    const double driftInc = 0.4 * invSr; // ~0.4 Hz analog drift

    float peak = 0.0f;
    for (int32_t i = 0; i < frames; ++i) {
        driftPhase_ += driftInc;
        if (driftPhase_ >= 1.0) driftPhase_ -= 1.0;
        // Analog-drift wobble (±4 cents via exp2 below) — a gain/detune wobble, not pitch itself.
        const double driftLfo = fast_math::sin(static_cast<float>(driftPhase_));

        float mono = 0.0f;
        for (auto& v : voices_) {
            if (!v.active) continue;
            advanceEnv(v.aEnv, v.aStage, aA, aD, aS, aR);
            if (v.aStage == Stage::Off) {
                v.active = false;
                continue;
            }

            if (glideCoef < 1.0) v.freqCur += (v.freqTarget - v.freqCur) * glideCoef;
            else
                v.freqCur = v.freqTarget;
            const double cents = age * (v.rndDet * 6.0 + driftLfo * 4.0);
            const double f = v.freqCur * tuneMult * pitchReactMult * std::exp2(cents / 1200.0);
            const double inc = f * invSr;

            // Morph oscillator: saw → square → noise, with its detuned twin.
            double tone = morph(v.phM, inc, m01);
            if (uniMix > 1e-3) {
                const double inc2 = inc * uniDet;
                tone = (tone + morph(v.phMu, inc2, m01) * uniMix) * uniNorm;
                v.phMu += inc2;
                if (v.phMu >= 1.0) v.phMu -= 1.0;
            }
            tone = tone * (1.0 - noiseMix) + (noise() * 2.0f - 1.0f) * noiseMix;
            v.phM += inc;
            if (v.phM >= 1.0) v.phM -= 1.0;

            // Sub (sine, one octave down — pitch-defining, stays std::-exact).
            const double sub = std::sin(nota::math::tau<double> * v.phS) * subLvl;
            v.phS += inc * 0.5;
            if (v.phS >= 1.0) v.phS -= 1.0;

            double in = tone + sub;
            in = static_cast<double>(
                fast_math::tanhPrecise(static_cast<float>(in * drive)) * static_cast<float>(driveMk)); // saturation
            double y = svf(v.s1, a1_, a2_, a3_, k, in);                                                // low-pass
            mono += static_cast<float>(y) * v.aEnv * (0.4f + 0.6f * v.vel);
        }

        // Space: mini stereo reverb + width, mixed by Space.
        float wl = 0.0f, wr = 0.0f;
        verb_.process(mono, wl, wr);
        float l = mono * (1.0f - wetAmt * 0.5f) + wl * wetAmt;
        float r = mono * (1.0f - wetAmt * 0.5f) + wr * wetAmt;
        // Analog hiss (Age).
        const float hiss = static_cast<float>(age * 0.0025);
        l += (noise() * 2.0f - 1.0f) * hiss;
        r += (noise() * 2.0f - 1.0f) * hiss;
        // Gentle output soft-clip: dense chords + drive can't push past ±1 into overload.
        l = fast_math::tanhPrecise(l * gain);
        r = fast_math::tanhPrecise(r * gain);
        peak = std::max(peak, std::fabs(l));
        peak = std::max(peak, std::fabs(r));
        out[i * 2] += l;
        out[i * 2 + 1] += r;
    }

    int active = 0;
    for (auto& v : voices_)
        if (v.active) ++active;
    activeVoices_.store(active, std::memory_order_relaxed);

    // Publish telemetry for the editor.
    scope_[S_Env].store(scFast_, std::memory_order_relaxed);
    scope_[S_Transient].store(scTransient_, std::memory_order_relaxed);
    scope_[S_Tilt].store(scTilt_, std::memory_order_relaxed);
    scope_[S_React].store(react, std::memory_order_relaxed);
    scope_[S_VecX].store(static_cast<float>(vx), std::memory_order_relaxed);
    scope_[S_VecY].store(static_cast<float>(vy), std::memory_order_relaxed);
    scope_[S_Active].store(static_cast<float>(active), std::memory_order_relaxed);
    scope_[S_Onsets].store(static_cast<float>(onsets_), std::memory_order_relaxed);
    scope_[S_Source].store(hasSource_ ? 1.0f : 0.0f, std::memory_order_relaxed);

    // Auto-sleep flag only (the engine skips render while idle): no voice sounding
    // and this block silent. noteOn/noteOff/setParam wake.
    return active > 0 || peak > 1.0e-5f || scActiveBlock_;
}

FluxSynth::World FluxSynth::blend(double x, double y) {
    const double wt = (1 - x) * (1 - y), gt = x * (1 - y), mt = (1 - x) * y, rt = x * y;
    auto mix = [&](double a, double b, double c, double d) { return a * wt + b * gt + c * mt + d * rt; };
    return {mix(WARM.wave, GLASS.wave, MOOG.wave, GRAIN.wave),
        mix(WARM.subLvl, GLASS.subLvl, MOOG.subLvl, GRAIN.subLvl),
        mix(WARM.cutoff, GLASS.cutoff, MOOG.cutoff, GRAIN.cutoff), mix(WARM.reso, GLASS.reso, MOOG.reso, GRAIN.reso),
        mix(WARM.drive, GLASS.drive, MOOG.drive, GRAIN.drive),
        mix(WARM.bright, GLASS.bright, MOOG.bright, GRAIN.bright), mix(WARM.uni, GLASS.uni, MOOG.uni, GRAIN.uni)};
}

void FluxSynth::accumulateSidechain(const float* input, int frames) {
    for (int i = 0; i < frames; ++i) {
        const float mono = 0.5f * (input[i * 2] + input[i * 2 + 1]);
        scLp_ += 0.06f * (mono - scLp_);
        const float high = mono - scLp_;
        sidechainEnergy_ += static_cast<double>(mono) * mono;
        sidechainHighEnergy_ += static_cast<double>(high) * high;
    }
}

float FluxSynth::coef(int32_t frames, double tauSec) const {
    return static_cast<float>(
        1.0 - std::exp(-static_cast<double>(std::max<int32_t>(1, frames)) / (tauSec * sampleRate_)));
}

void FluxSynth::updateFollowers(float rms, float tilt, int32_t frames) {
    const float prevFast = scFast_;
    scFast_ += (rms - scFast_) * coef(frames, rms > scFast_ ? 0.0117 : 0.128);
    scSlow_ += (rms - scSlow_) * coef(frames, 0.35);
    // Transient = how far the fast follower jumps above the slow one, relative to it, so
    // a quiet source registers its hits as clearly as a loud one (gated at about −50 dB).
    scTransient_ = scFast_ > 0.003f ? std::clamp((scFast_ / (scSlow_ + 1e-3f) - 1.0f) * 0.5f, 0.0f, 1.0f) : 0.0f;
    scTilt_ += (tilt - scTilt_) * coef(frames, 0.066);
    // An onset: the fast follower jumps (by a fifth or more) while standing clear of the
    // slow one. One per hit — it re-arms only once the level has fallen a third below the
    // hit's peak, so the ripple of a low note inside one hit doesn't count twice.
    if (!onsetArmed_) {
        onsetPeak_ = std::max(onsetPeak_, scFast_);
        if (scFast_ < onsetPeak_ * 0.67f) onsetArmed_ = true;
    } else if (scTransient_ > 0.35f && scFast_ > prevFast * 1.2f) {
        ++onsets_;
        onsetArmed_ = false;
        onsetPeak_ = scFast_;
    }
    const float env01 = std::clamp(scFast_ * 3.5f, 0.0f, 1.0f);
    reactAmt_ = hasSource_ ? get(Listen) * env01 : 0.0f;
}

void FluxSynth::advanceEnv(float& env, Stage& st, float atk, float dec, float sus, float rel) {
    switch (st) {
    case Stage::Attack:
        env += atk;
        if (env >= 1.0f) {
            env = 1.0f;
            st = Stage::Decay;
        }
        break;
    case Stage::Decay:
        env -= dec;
        if (env <= sus) {
            env = sus;
            st = Stage::Sustain;
        }
        break;
    case Stage::Sustain: break;
    case Stage::Release:
        env -= rel;
        if (env <= 0.0f) {
            env = 0.0f;
            st = Stage::Off;
        }
        break;
    case Stage::Off: break;
    }
}

void FluxSynth::setSvf(double& a1, double& a2, double& a3, double fc, double k) const {
    const double g = std::tan(nota::math::pi<double> * fc / sampleRate_);
    a1 = 1.0 / (1.0 + g * (g + k));
    a2 = g * a1;
    a3 = g * a2;
}

double FluxSynth::svf(double* st, double a1, double a2, double a3, double k, double in) {
    const double v3 = in - st[1];
    const double v1 = a1 * st[0] + a2 * v3;
    const double v2 = st[1] + a2 * st[0] + a3 * v3;
    st[0] = 2.0 * v1 - st[0];
    st[1] = 2.0 * v2 - st[1];
    (void)k;
    return v2; // low-pass
}

double FluxSynth::morph(double ph, double inc, double m01) {
    const double saw = (2.0 * ph - 1.0) - polyBlep(ph, inc);
    double sq = ph < 0.5 ? 1.0 : -1.0;
    sq += polyBlep(ph, inc);
    double p2 = ph + 0.5;
    if (p2 >= 1.0) p2 -= 1.0;
    sq -= polyBlep(p2, inc);
    return saw + (sq - saw) * m01;
}

double FluxSynth::polyBlep(double t, double dt) {
    if (dt <= 0.0) return 0.0;
    if (t < dt) {
        double x = t / dt;
        return x + x - x * x - 1.0;
    }
    if (t > 1.0 - dt) {
        double x = (t - 1.0) / dt;
        return x * x + x + x + 1.0;
    }
    return 0.0;
}

float FluxSynth::noise() {
    rng_ ^= rng_ << 13;
    rng_ ^= rng_ >> 17;
    rng_ ^= rng_ << 5;
    return static_cast<float>(rng_ & 0xFFFFFFu) / static_cast<float>(0x1000000);
}

FluxSynth::Voice* FluxSynth::findFreeVoice() {
    for (auto& v : voices_)
        if (!v.active) return &v;
    Voice* q = &voices_[0];
    for (auto& v : voices_)
        if (v.aEnv < q->aEnv) q = &v;
    return q;
}

void FluxSynth::MiniVerb::init(double sr) {
    auto mk = [&](std::vector<float>& b, double sec) {
        b.assign(static_cast<size_t>(std::max(1, static_cast<int>(sec * sr))), 0.0f);
    };
    mk(c0L, 0.0297);
    mk(c1L, 0.0371);
    mk(c0R, 0.0411);
    mk(c1R, 0.0437);
    mk(apL, 0.0050);
    mk(apR, 0.0057);
    i0L = i1L = i0R = i1R = iaL = iaR = 0;
}

void FluxSynth::MiniVerb::clear() {
    for (auto* b : {&c0L, &c1L, &c0R, &c1R, &apL, &apR}) std::fill(b->begin(), b->end(), 0.0f);
    i0L = i1L = i0R = i1R = iaL = iaR = 0;
}

float FluxSynth::MiniVerb::comb(std::vector<float>& b, int& idx, float in, float fb) {
    float y = b[static_cast<size_t>(idx)];
    b[static_cast<size_t>(idx)] = in + y * fb;
    if (++idx >= static_cast<int>(b.size())) idx = 0;
    return y;
}

float FluxSynth::MiniVerb::allpass(std::vector<float>& b, int& idx, float in, float g) {
    float bufout = b[static_cast<size_t>(idx)];
    float y = -in + bufout;
    b[static_cast<size_t>(idx)] = in + bufout * g;
    if (++idx >= static_cast<int>(b.size())) idx = 0;
    return y;
}

void FluxSynth::MiniVerb::process(float in, float& l, float& r) {
    const float fb = 0.77f;
    float L = comb(c0L, i0L, in, fb) + comb(c1L, i1L, in, fb);
    float R = comb(c0R, i0R, in, fb) + comb(c1R, i1R, in, fb);
    l = allpass(apL, iaL, L * 0.5f, 0.7f);
    r = allpass(apR, iaR, R * 0.5f, 0.7f);
}

} // namespace nota
