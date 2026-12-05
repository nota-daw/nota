// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Monolith implementation. Adds contour-based
// auto-sleep (isIdle/hasTail/wake). DSP verbatim — bit-identical null.

#include "Monolith.h"
#include <nota/math/Constants.h>
#include <vector>
#include <string>
#include <memory>
#include <cstring>
#include <cstdint>
#include <cstddef>
#include <cmath>
#include <atomic>
#include <algorithm>
#include "nota/dsp/Instrument.h"
#include "common/EnvShape.h"
#include "common/DeviceMath.h"

namespace nota {

Monolith::Monolith() {
    // Classic Model-D init: three saws, Osc1 8', Osc2 8' barely detuned, Osc3 8' free
    // is muted; ladder half open with a snappy filter contour and a fast amp contour.
    set(Tune, 0.5f);
    set(Glide, 0.0f);
    set(GlideOn, 0.0f);
    set(ModMix, 0.0f);
    set(OscModOn, 0.0f);
    set(FilterModOn, 0.0f);
    set(Osc3Kbd, 1.0f);
    set(Drift, 0.15f);
    set(Legato, 0.0f);
    set(DecayOn, 0.0f);
    set(A440, 0.0f);
    set(BendRange, 0.0f);
    set(Priority, 1.0f);
    set(Unison, 0.0f);
    set(UniDetune, 0.3f);
    set(Volume, 0.8f);
    set(BassComp, 0.0f);
    set(VelVca, 0.0f);
    set(VelVcf, 0.0f);
    set(Bend, 0.5f);
    set(ModWheel, 0.0f);
    set(O1Range, 0.6f);
    set(O1Wave, 0.4f);
    set(O2Range, 0.6f);
    set(O2Tune, 0.5f);
    set(O2Wave, 0.4f);
    set(O3Range, 0.6f);
    set(O3Tune, 0.5f);
    set(O3Wave, 0.4f);
    set(Mix1Lvl, 0.85f);
    set(Mix1On, 1.0f);
    set(Mix2Lvl, 0.6f);
    set(Mix2On, 0.0f);
    set(Mix3Lvl, 0.5f);
    set(Mix3On, 0.0f);
    set(NoiseLvl, 0.3f);
    set(NoiseOn, 0.0f);
    set(NoiseType, 0.0f);
    set(ExtLvl, 0.0f);
    set(ExtOn, 0.0f);
    set(Feedback, 0.0f);
    set(Cutoff, 0.5f);
    set(Emph, 0.15f);
    set(Contour, 0.5f);
    set(Kbd1, 0.0f);
    set(Kbd2, 0.0f);
    set(FAttack, 0.04f);
    set(FDecay, 0.4f);
    set(FSustain, 0.3f);
    set(AAttack, 0.02f);
    set(ADecay, 0.5f);
    set(ASustain, 0.85f);
    set(FDCurve, 0.5f);
    set(FRCurve, 0.5f);
    set(FEnvExp, 0.0f);
    set(ADCurve, 0.5f);
    set(ARCurve, 0.5f);
    set(AEnvExp, 0.0f); // straight, Lin: old projects keep their contours
}

void Monolith::controller(int32_t ctl, float value) {
    if (ctl == kCtlModWheel) {
        pn_[ModWheel].store(std::clamp(value, 0.0f, 1.0f), std::memory_order_relaxed);
        wake();
    }
    Instrument::controller(ctl, value);
}

int32_t Monolith::heldNotes(int32_t* out, int32_t maxN) const {
    int n = std::min<int>(heldN_, maxN);
    for (int i = 0; i < n; ++i) out[i] = held_[i];
    return n;
}

std::string Monolith::pluginParamId(int32_t i) const {
    static const char* ids[] = {"tune", "glide", "glideon", "modmix", "oscmodon", "filtmodon", "osc3kbd", "drift",
        "legato", "decayon", "a440", "bendrange", "priority", "unison", "unidetune", "volume", "basscomp", "velvca",
        "velvcf", "bend", "modwheel", "o1range", "o1wave", "o2range", "o2tune", "o2wave", "o3range", "o3tune", "o3wave",
        "mix1lvl", "mix1on", "mix2lvl", "mix2on", "mix3lvl", "mix3on", "noiselvl", "noiseon", "noisetype", "extlvl",
        "exton", "feedback", "cutoff", "emph", "contour", "kbd1", "kbd2", "fattack", "fdecay", "fsustain", "aattack",
        "adecay", "asustain", "fdcurve", "frcurve", "fenvexp", "adcurve", "arcurve", "aenvexp"};
    return (i >= 0 && i < kNumParams) ? std::string(ids[i]) : std::string();
}

std::string Monolith::pluginParamName(int32_t i) const {
    static const char* nm[] = {"Master Tune", "Glide Time", "Glide On", "Mod Mix", "Osc-Mod On", "Filter-Mod On",
        "Osc3 Keyboard", "Drift", "Legato Mode", "Decay On", "A-440 Tone", "Bend Range", "Note Priority",
        "Unison Voices", "Unison Detune", "Output Volume", "Bass Compensation", "Velocity Amp", "Velocity Filter",
        "Pitch Bend", "Mod Wheel", "Osc1 Range", "Osc1 Wave", "Osc2 Range", "Osc2 Tune", "Osc2 Wave", "Osc3 Range",
        "Osc3 Tune", "Osc3 Wave", "Mixer Osc1 Level", "Mixer Osc1 On", "Mixer Osc2 Level", "Mixer Osc2 On",
        "Mixer Osc3 Level", "Mixer Osc3 On", "Mixer Noise Level", "Mixer Noise On", "Mixer Noise Type",
        "Mixer External Level", "Mixer External On", "Mixer Feedback", "Filter Cutoff", "Filter Emphasis",
        "Filter Contour", "Filter Keyboard 1/3", "Filter Keyboard 2/3", "Filter-Env Attack", "Filter-Env Decay",
        "Filter-Env Sustain", "Amp-Env Attack", "Amp-Env Decay", "Amp-Env Sustain", "Filter-Env Decay Curve",
        "Filter-Env Release Curve", "Filter-Env Exp", "Amp-Env Decay Curve", "Amp-Env Release Curve", "Amp-Env Exp"};
    return (i >= 0 && i < kNumParams) ? std::string(nm[i]) : std::string();
}

int32_t Monolith::pluginParamIndexOfId(const std::string& id) const {
    for (int32_t i = 0; i < kNumParams; ++i)
        if (pluginParamId(i) == id) return i;
    return -1;
}

std::vector<uint8_t> Monolith::getState() const {
    std::vector<uint8_t> b(kNumParams * sizeof(float));
    for (int i = 0; i < kNumParams; ++i) {
        float v = pn_[i].load(std::memory_order_relaxed);
        std::memcpy(b.data() + static_cast<size_t>(i) * sizeof(float), &v, sizeof(float));
    }
    return b;
}

void Monolith::setState(const uint8_t* data, int32_t size) {
    if (!data) return;
    const int n = std::min<int>(kNumParams, size / static_cast<int>(sizeof(float)));
    for (int i = 0; i < n; ++i) {
        float v;
        std::memcpy(&v, data + static_cast<size_t>(i) * sizeof(float), sizeof(float));
        if (std::isfinite(v)) pn_[i].store(std::clamp(v, 0.0f, 1.0f), std::memory_order_relaxed);
    }
    wake();
}

std::shared_ptr<Instrument> Monolith::clone() const {
    auto s = std::make_shared<Monolith>();
    for (int i = 0; i < kNumParams; ++i)
        s->pn_[i].store(pn_[i].load(std::memory_order_relaxed), std::memory_order_relaxed);
    s->setSampleRate(sampleRate_);
    return s;
}

void Monolith::noteOn(int32_t pitch, float velocity) {
    wake();
    // No key down: a new note, whatever Legato says — the envelopes may be in Release on the
    // same pitch (back-to-back notes: the engine sends the note-off first at a tie), and that
    // note must still be heard (#645). A key struck again while still held (overlapping notes
    // of one pitch) is a new note too, unless Legato is on. Its note-off is not counted: the
    // first note-off of that pitch releases it, as before — counting strikes would leave a note
    // stuck where the engine's sustain pedal folds two note-offs of a pitch into one.
    const bool fresh = (heldN_ == 0);
    bool repeat = false;
    for (int i = 0; i < heldN_; ++i) repeat |= (held_[i] == pitch);
    pushHeld(pitch);
    const bool glideOn = get(GlideOn) > 0.5f;
    const bool legato = get(Legato) > 0.5f;
    const bool wasSilent = (aStage_ == Stage::Off);
    const int sel = selectPitch();
    if (sel < 0) return;
    vel_ = velocity;
    const bool changed = (sel != sounding_) || wasSilent;
    sounding_ = sel;
    freqTarget_ = noteHz(sel);
    if (wasSilent) {
        freqCur_ = (glideOn && lastFreq_ > 0.0) ? lastFreq_ : freqTarget_;
        retrigger();
    } else if (fresh) {
        if (!glideOn) freqCur_ = freqTarget_;
        retrigger();
    } else if (changed) {
        if (!glideOn) freqCur_ = freqTarget_;
        if (!legato) retrigger();
    } else if (repeat && sel == pitch && !legato) {
        retrigger();
    }
    lastFreq_ = freqTarget_;
}

void Monolith::noteOff(int32_t pitch) {
    wake();
    removeHeld(pitch);
    const bool glideOn = get(GlideOn) > 0.5f;
    const bool legato = get(Legato) > 0.5f;
    if (heldN_ == 0) {
        aStage_ = Stage::Release;
        fStage_ = Stage::Release;
        return;
    }
    const int sel = selectPitch();
    if (sel != sounding_) {
        sounding_ = sel;
        freqTarget_ = noteHz(sel);
        if (!glideOn) freqCur_ = freqTarget_;
        if (!legato) retrigger();
        lastFreq_ = freqTarget_;
    }
}

void Monolith::render(float* out, int32_t frames) {
    bool skip = false;
    const uint32_t gateEpoch = gate_.beginBlock(&skip);
    if (skip) return;
    // ---- per-block snapshot ----
    const double invSr = 1.0 / sampleRate_;
    const double masterMult = std::exp2((get(Tune) - 0.5) * 2.0 * 2.5 / 12.0); // ±2.5 st
    const double maxBend = 2.0 + get(BendRange) * 10.0;                        // ±2..±12 st
    const double bendMult = std::exp2((get(Bend) - 0.5) * 2.0 * maxBend / 12.0);
    const int w1 = wave6(O1Wave), w2 = wave6(O2Wave), w3 = wave6(O3Wave);
    const double rm1 = rangeMult(O1Range), rm2 = rangeMult(O2Range), rm3 = rangeMult(O3Range);
    const double det2 = std::exp2((get(O2Tune) - 0.5) * 2.0 * 7.0 / 12.0);
    const double det3 = std::exp2((get(O3Tune) - 0.5) * 2.0 * 7.0 / 12.0);
    const bool osc3Kbd = get(Osc3Kbd) > 0.5f;
    const double freeHz3 = 13.75 * rangeMult(O3Range) * det3; // free-run Osc3 (LFO/drone)

    const bool m1on = get(Mix1On) > 0.5f, m2on = get(Mix2On) > 0.5f, m3on = get(Mix3On) > 0.5f;
    const bool nzOn = get(NoiseOn) > 0.5f, extOn = get(ExtOn) > 0.5f;
    const float l1 = m1on ? get(Mix1Lvl) : 0.0f, l2 = m2on ? get(Mix2Lvl) : 0.0f, l3 = m3on ? get(Mix3Lvl) : 0.0f;
    const float nzLvl = nzOn ? get(NoiseLvl) : 0.0f;
    const bool pink = get(NoiseType) > 0.5f;
    const float feedAmt = get(Feedback) + (extOn ? get(ExtLvl) * 0.5f : 0.0f);

    const bool oscMod = get(OscModOn) > 0.5f, filtMod = get(FilterModOn) > 0.5f;
    const double modMix = get(ModMix);
    const float modWheel = get(ModWheel);

    const double cutBase = expMap(get(Cutoff), 16.0, 20000.0);
    const double reso = get(Emph);
    const double contour = get(Contour);
    const double keyAmt = (get(Kbd1) > 0.5f ? 1.0 / 3.0 : 0.0) + (get(Kbd2) > 0.5f ? 2.0 / 3.0 : 0.0);
    const float velVcf = get(VelVcf), velVca = get(VelVca);
    const bool bassComp = get(BassComp) > 0.5f;

    const bool decayOn = get(DecayOn) > 0.5f;
    const float fA = rateOf(FAttack, 0.001, 10.0), fD = rateOf(FDecay, 0.004, 20.0);
    const float fS = get(FSustain);
    const float aA = rateOf(AAttack, 0.001, 10.0), aD = rateOf(ADecay, 0.004, 20.0);
    const float aS = get(ASustain);
    const float fRel = decayOn ? fD : rateOf2(0.004); // Decay switch off → near-instant release
    const float aRel = decayOn ? aD : rateOf2(0.004);
    const EnvBends fBend = envBends({get(FDCurve), get(FRCurve), get(FEnvExp)});
    const EnvBends aBend = envBends({get(ADCurve), get(ARCurve), get(AEnvExp)});

    const double glide = get(Glide);
    const double glideCoef = (get(GlideOn) > 0.5f && glide > 0.001)
                                 ? (1.0 - std::exp(-1.0 / (expMap(glide, 0.002, 10.0) * sampleRate_)))
                                 : 1.0;

    const float volume = get(Volume);

    // Unison: N detuned copies of the whole oscillator bank.
    const int uN = 1 + static_cast<int>(std::lround(get(Unison) * (kUni - 1)));
    const double uCents = get(UniDetune) * 50.0;
    double uMult[kUni];
    float uPanL[kUni], uPanR[kUni];
    for (int u = 0; u < uN; ++u) {
        double s = uN > 1 ? (2.0 * u / (uN - 1) - 1.0) : 0.0; // -1..+1
        uMult[u] = std::exp2(uCents * s / 1200.0);
        float p = 0.5f + 0.5f * static_cast<float>(s) * static_cast<float>(get(UniDetune)); // spread pan with detune
        uPanL[u] = std::cos(p * 0.5f * static_cast<float>(nota::math::pi<double>));
        uPanR[u] = std::sin(p * 0.5f * static_cast<float>(nota::math::pi<double>));
    }
    const float uGain = 1.0f / std::sqrt(static_cast<float>(uN));

    // Drift: very slow random detune per oscillator, depth from the Drift param.
    const double driftDepth = get(Drift) * 0.012; // up to ~±20 cents
    const double driftInc = 0.7 * invSr;

    const double modWheelD = modWheel;
    int active = 0;

    for (int32_t i = 0; i < frames; ++i) {
        stepEnv(aEnv_, aStage_, aShape_, aA, aD, aS, aRel, aBend);
        stepEnv(fEnv_, fStage_, fShape_, fA, fD, fS, fRel, fBend);
        // A held note follows the Sustain knobs live (automation included), as Monolith's
        // own envelope always did; the shared step leaves the sustain level alone.
        if (aStage_ == Stage::Sustain) aEnv_ = aS;
        if (fStage_ == Stage::Sustain) fEnv_ = fS;

        // Slow drift update.
        driftPhase_ += driftInc;
        if (driftPhase_ >= 1.0) {
            driftPhase_ -= 1.0;
            for (int o = 0; o < 3; ++o) driftTarget_[o] = (noise() * 2.0f - 1.0f);
        }
        for (int o = 0; o < 3; ++o) drift_[o] += 0.0006 * (driftTarget_[o] - drift_[o]);

        // Glide the pitch.
        if (glideCoef < 1.0) freqCur_ += (freqTarget_ - freqCur_) * glideCoef;
        else
            freqCur_ = freqTarget_;

        // Noise source (white or pink via a simple one-pole tilt).
        const float white = noise() * 2.0f - 1.0f;
        pinkState_ += 0.03f * (white - pinkState_);
        const float nz = (pink ? (pinkState_ * 2.2f) : white);

        // Osc3 sample first (it may feed the mixer and/or oscillator/filter modulation).
        const double f3base =
            (osc3Kbd ? freqCur_ * rm3 * det3 * masterMult * bendMult : freeHz3) * std::exp2(drift_[2] * driftDepth);
        double s3 = 0.0;
        {
            const double inc = f3base * invSr;
            s3 = osc3(w3, ph3_[0], inc);
            ph3_[0] += inc;
            if (ph3_[0] >= 1.0) ph3_[0] -= 1.0;
        }
        const double modSrc = s3 * (1.0 - modMix) + nz * modMix;                      // Osc3 ↔ noise
        const double oscModMult = oscMod ? std::exp2(modSrc * modWheelD * 0.5) : 1.0; // ±0.5 oct
        const double filtModOct = filtMod ? modSrc * modWheelD * 2.0 : 0.0;           // ±2 oct

        // Oscillator bank (with unison), Osc1 & Osc2 keyboard-tracked.
        const double f1 = freqCur_ * rm1 * masterMult * bendMult * oscModMult * std::exp2(drift_[0] * driftDepth);
        const double f2 =
            freqCur_ * rm2 * det2 * masterMult * bendMult * oscModMult * std::exp2(drift_[1] * driftDepth);

        float mixL = 0.0f, mixR = 0.0f;
        for (int u = 0; u < uN; ++u) {
            double o1 = 0, o2 = 0;
            if (l1 > 0.0f) {
                double inc = f1 * uMult[u] * invSr;
                o1 = osc12(w1, ph1_[u], inc);
                ph1_[u] += inc;
                if (ph1_[u] >= 1.0) ph1_[u] -= 1.0;
            }
            if (l2 > 0.0f) {
                double inc = f2 * uMult[u] * invSr;
                o2 = osc12(w2, ph2_[u], inc);
                ph2_[u] += inc;
                if (ph2_[u] >= 1.0) ph2_[u] -= 1.0;
            }
            float s = static_cast<float>(o1 * l1 + o2 * l2) +
                      static_cast<float>(s3 * l3 + nz * nzLvl) * (u == 0 ? 1.0f : 0.0f);
            mixL += s * uPanL[u];
            mixR += s * uPanR[u];
        }
        float mix = (mixL * nota::math::rounded::invSqrt2To5Places + mixR * nota::math::rounded::invSqrt2To5Places) *
                    uGain; // collapse to mono into one ladder

        // Feedback / overload: previous output back into the filter input, soft-clipped.
        mix += static_cast<float>(fbState_) * feedAmt * 0.9f;
        mix = std::tanh(mix * (1.0f + feedAmt * 2.0f));

        // Control-rate ladder cutoff.
        if (--modCount_ <= 0) {
            modCount_ = 15;
            const double velF = 1.0f - velVcf + velVcf * vel_;
            const double keyOct = keyAmt * (sounding_ >= 0 ? (sounding_ - 60) / 12.0 : 0.0);
            double oct = (contour * 6.0) * (fEnv_ * velF) + keyOct + filtModOct;
            cutHz_ = std::clamp(cutBase * std::exp2(oct), 16.0, sampleRate_ * 0.48);
            ladderSet(cutHz_, reso);
        }
        double lp = ladder(mix, bassComp);

        float amp = aEnv_ * (1.0f - velVca + velVca * vel_);
        float o = static_cast<float>(lp) * amp;
        fbState_ = o;
        const float outv = o * volume;
        out[i * 2] += outv;
        out[i * 2 + 1] += outv;
    }
    if (aStage_ != Stage::Off) active = 1;
    active_.store(active, std::memory_order_relaxed);
    publishEnvTele(envTele_, true, fStage_, &fShape_, fEnv_, fS);
    publishEnvTele(envTele_ + kEnvTeleFloats, true, aStage_, &aShape_, aEnv_, aS);
    // Sleep: amp contour Off with nothing held means amp is exactly zero.
    gate_.observe(!(aStage_ == Stage::Off && heldN_ == 0), frames, gateEpoch);
}

void Monolith::wake() {
    gate_.wake();
}

double Monolith::rangeMult(Param p) const {
    static const double m[6] = {0.0625, 0.25, 0.5, 1.0, 2.0, 4.0}; // LO,32,16,8,4,2
    return m[std::clamp(static_cast<int>(std::lround(get(p) * 5.0f)), 0, 5)];
}

void Monolith::pushHeld(int pitch) {
    for (int i = 0; i < heldN_; ++i)
        if (held_[i] == pitch) return;
    if (heldN_ < 128) held_[heldN_++] = pitch;
}

void Monolith::removeHeld(int pitch) {
    int w = 0;
    for (int r = 0; r < heldN_; ++r)
        if (held_[r] != pitch) held_[w++] = held_[r];
    heldN_ = w;
}

int Monolith::selectPitch() const {
    if (heldN_ == 0) return -1;
    int mode = std::clamp(static_cast<int>(std::lround(get(Priority) * 2.0f)), 0, 2); // 0 low, 1 high, 2 last
    if (mode == 2) return held_[heldN_ - 1];
    int best = held_[0];
    for (int i = 1; i < heldN_; ++i) {
        if (mode == 0 && held_[i] < best) best = held_[i];
        if (mode == 1 && held_[i] > best) best = held_[i];
    }
    return best;
}

double Monolith::osc12(int w, double ph, double dt) {
    switch (w) {
    case 0: return tri(ph);
    case 1: return 0.55 * tri(ph) + 0.55 * sawB(ph, dt); // shark-tooth
    case 2: return sawB(ph, dt);
    case 3: return pulseB(ph, dt, 0.5);
    case 4: return pulseB(ph, dt, 0.30);
    default: return pulseB(ph, dt, 0.12);
    }
}

double Monolith::osc3(int w, double ph, double dt) {
    switch (w) {
    case 0: return tri(ph);
    case 1: return -sawB(ph, dt); // reverse saw
    case 2: return sawB(ph, dt);
    case 3: return pulseB(ph, dt, 0.5);
    case 4: return pulseB(ph, dt, 0.30);
    default: return pulseB(ph, dt, 0.12);
    }
}

double Monolith::pulseB(double ph, double dt, double duty) {
    double s = ph < duty ? 1.0 : -1.0;
    s += polyBlep(ph, dt);
    double p2 = ph - duty;
    if (p2 < 0.0) p2 += 1.0;
    s -= polyBlep(p2, dt);
    return s;
}

double Monolith::polyBlep(double t, double dt) {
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

float Monolith::noise() {
    rng_ ^= rng_ << 13;
    rng_ ^= rng_ >> 17;
    rng_ ^= rng_ << 5;
    return static_cast<float>(rng_ & 0xFFFFFFu) / static_cast<float>(0x1000000);
}

void Monolith::ladderSet(double fc, double reso) {
    const double srOs = sampleRate_ * 2.0;
    const double fpole = std::min(fc * 1.35, srOs * 0.45);
    ladderF_ = std::clamp(1.0 - std::exp(-nota::math::tau<double> * fpole / srOs), 0.0, 0.995);
    ladderReso_ = std::clamp(reso, 0.0, 1.0);
    ladderFb_ = ladderReso_ * 4.2; // → self-oscillation at max
}

double Monolith::ladder(double x, bool bassComp) {
    const double f = ladderF_, fb = ladderFb_;
    for (int os = 0; os < 2; ++os) {
        const double in = x - fb * ftanh(l4_);
        l1_ += f * (ftanh(in) - ftanh(l1_));
        l2_ += f * (ftanh(l1_) - ftanh(l2_));
        l3_ += f * (ftanh(l2_) - ftanh(l3_));
        l4_ += f * (ftanh(l3_) - ftanh(l4_));
    }
    double y = l4_ * (1.0 + ladderReso_ * 0.7);  // makeup for resonant passband loss
    if (bassComp) y += x * (ladderReso_ * 0.20); // restore low end lost to resonance
    return y;
}

} // namespace nota
