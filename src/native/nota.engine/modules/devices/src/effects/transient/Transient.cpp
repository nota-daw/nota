// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Transient.h"
#include "TransientDetector.h"
#include "TransientParams.h"
#include <nota/dsp/Device.h>
#include <nota/dsp/primitives/SvfFilter.h>
#include <nota/math/BufferOps.h>
#include <nota/math/Constants.h>
#include <nota/math/FastMath.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <memory>
#include <string>

namespace nota::devices {
using namespace transient;

namespace {
constexpr float kButterworthQ = math::invSqrt2<float>; // 1/sqrt(2), a Butterworth stage

// Research R5: straight up to 0.7, then a tanh shoulder that never passes full scale.
float softClip(float x) {
    const float a = std::fabs(x);
    if (a <= 0.7f) return x;
    return std::copysign(0.7f + 0.3f * math::tanh((a - 0.7f) / 0.3f), x);
}

float dbToGain(float db) {
    return db == 0.0f ? 1.0f : math::dbToLin(db);
}

float decayPeak(float held, float now) {
    return now > held ? now : held * 0.86f;
}

// The larger-magnitude of two signed values.
float louder(float a, float b) {
    return std::fabs(b) > std::fabs(a) ? b : a;
}

// One channel through one Focus mode (research R3): the band under / over Split takes the
// gain, the dry path is low + high so Dry/wet blends two signals with the same phase.
struct Shaper {
    float lin, out, mix, clip;
    bool anyClip = false;

    float operator()(FocusMode mode, float x, float low, float high) {
        float dry = x, wet = lin * x;
        if (mode == FocusMode::Low) {
            dry = low + high;
            wet = lin * low + high;
        } else if (mode == FocusMode::High) {
            dry = low + high;
            wet = low + lin * high;
        }
        float y = wet * out;
        if (clip > 0.0f) {
            const float c = softClip(y);
            if (c != y) anyClip = true;
            y += clip * (c - y);
        }
        return mix >= 1.0f ? y : dry + mix * (y - dry);
    }
};
} // namespace

Transient::Transient() {
    for (int32_t i = 0; i < Count; ++i)
        params_[static_cast<std::size_t>(i)].store(spec(i).initial, std::memory_order_relaxed);
    setSampleRate(48000.0, 0);
}

const char* Transient::paramName(int32_t i) const {
    return i >= 0 && i < Count ? spec(i).name : "";
}

float Transient::paramMin(int32_t i) const {
    return i >= 0 && i < Count ? spec(i).min : 0.0f;
}

float Transient::paramMax(int32_t i) const {
    return i >= 0 && i < Count ? spec(i).max : 1.0f;
}

float Transient::getParam(int32_t i) const {
    return i >= 0 && i < Count ? get(i) : 0.0f;
}

void Transient::setParam(int32_t i, float v) {
    if (i < 0 || i >= Count) return;
    params_[static_cast<std::size_t>(i)].store(sanitize(i, v), std::memory_order_relaxed);
}

std::shared_ptr<dsp::Device> Transient::clone() const {
    auto copy = std::make_shared<Transient>();
    for (int32_t i = 0; i < Count; ++i) copy->setParam(i, getParam(i));
    copy->setSidechainSourceTrackId(sidechainSourceTrackId());
    copy->setSampleRate(sr_, 0);
    return copy;
}

void Transient::setSampleRate(double sr, int32_t) {
    sr_ = sr >= 8000.0 ? sr : 48000.0;
    detector_.setSampleRate(sr_);
    for (auto& s : split_) s.setSampleRate(sr_);
    for (auto& stage : keyHp_)
        for (auto& f : stage) f.setSampleRate(sr_);
    splitHz_ = keyHz_ = -1.0f;
    keyStages_ = 0;
    splitLive_ = false;
    focus_ = focusPrev_ = focusOf(get(Focus));
    fadeLeft_ = 0;
    envDecim_ = std::max(1, static_cast<int32_t>(std::lround(sr_ * kEnvMs * 0.001)));
    envCnt_ = 0;
    laN_ = static_cast<int32_t>(std::lround(sr_ * kLookaheadMs * 0.001));
    laMax_ = laN_ + 2;
    laIn_.assign(static_cast<std::size_t>(laMax_) * 2u, 0.0f);
    laKey_.assign(static_cast<std::size_t>(laMax_) * 2u, 0.0f);
    laAtk_.assign(static_cast<std::size_t>(laMax_), 0.0f);
    laSus_.assign(static_cast<std::size_t>(laMax_), 0.0f);
    laW_ = 0;
    preRamp_.setSampleRate(sr_);
    quietSamples_ = 0;
    idle_ = false;
}

void Transient::wake() {
    // A restart or un-bypass starts from silence, not from a level heard long ago.
    detector_.reset();
    for (auto& s : split_) s.reset();
    for (auto& stage : keyHp_)
        for (auto& f : stage) f.reset();
    for (auto* line : {&laIn_, &laKey_, &laAtk_, &laSus_}) std::fill(line->begin(), line->end(), 0.0f);
    laW_ = 0;
    preRamp_.reset();
    quietSamples_ = 0;
    idle_ = false;
}

void Transient::updateFilters() {
    const FocusMode focus = focusOf(get(Focus));
    if (focus != focus_) {
        focusPrev_ = fadeLeft_ > 0 ? focusPrev_ : focus_;
        focus_ = focus;
        fadeLeft_ = kFocusFade;
    }
    const bool needSplit = focus_ != FocusMode::Full || (fadeLeft_ > 0 && focusPrev_ != FocusMode::Full);
    if (needSplit && !splitLive_)
        for (auto& s : split_) s.reset();
    splitLive_ = needSplit;
    const float split = std::min(get(Split), static_cast<float>(sr_ * 0.45));
    if (needSplit && split != splitHz_) {
        splitHz_ = split;
        for (auto& s : split_) s.setCutoff(split);
    }

    const float hz = std::min(get(KeyHp), static_cast<float>(sr_ * 0.45));
    const int32_t stages = hz <= kKeyHpOff ? 0 : isOn(get(KeySlope)) ? 2 : 1;
    if (stages > keyStages_)
        for (int32_t s = keyStages_; s < stages; ++s)
            for (auto& f : keyHp_[static_cast<std::size_t>(s)]) f.reset();
    if (stages > 0 && (hz != keyHz_ || stages != keyStages_))
        for (auto& stage : keyHp_)
            for (auto& f : stage) f.setParams(hz, kButterworthQ, dsp::SvfFilter::Mode::HighPass);
    keyHz_ = hz;
    keyStages_ = stages;
}

void Transient::idleTelemetry() {
    atkA_.store(0.0f, std::memory_order_relaxed);
    susA_.store(0.0f, std::memory_order_relaxed);
    gainA_.store(0.0f, std::memory_order_relaxed);
    clipA_.store(0.0f, std::memory_order_relaxed);
    inPkA_.store(decayPeak(inPkA_.load(std::memory_order_relaxed), 0.0f), std::memory_order_relaxed);
    outPkA_.store(decayPeak(outPkA_.load(std::memory_order_relaxed), 0.0f), std::memory_order_relaxed);
    keyPkA_.store(decayPeak(keyPkA_.load(std::memory_order_relaxed), 0.0f), std::memory_order_relaxed);
}

void Transient::clearHistory() {
    for (auto* ring : {&envMax_, &envMin_, &envAtk_, &envSus_})
        for (auto& v : *ring) v.store(0.0f, std::memory_order_relaxed);
    for (auto& v : keyRing_) v.store(0.0f, std::memory_order_relaxed);
}

void Transient::process(float* buf, int32_t frames) {
    if (frames <= 0) return;
    const float* sc = scBuf_ && scFrames_ >= frames ? scBuf_ : nullptr;
    const bool selfSilent = math::isSilent(buf, frames * 2);
    const bool keySilent = sc == nullptr ? selfSilent : math::isSilent(sc, frames * 2);
    extA_.store(sc ? 1.0f : 0.0f, std::memory_order_relaxed);
    if (selfSilent && keySilent && idle_) {
        scBuf_ = nullptr;
        idleTelemetry();
        return;
    }
    idle_ = false;

    updateFilters();
    detector_.setTimes(get(Speed), get(Release));
    // Lookahead (research R10): the sound and both gain parts are read laN_ back. Off, Rise is
    // the detector's attack rise; on, the attack contour stays instant and the pre-ramp looks Rise
    // ahead of the sound, so a coming boost or cut is fully in on the hit's first sample.
    const bool lookahead = isOn(get(Lookahead));
    detector_.setRise(lookahead ? 0.0f : get(Rise));
    const int32_t delay = lookahead ? laN_ : 0;
    const int32_t riseN = lookahead ? std::min(delay, static_cast<int32_t>(std::lround(get(Rise) * 0.001 * sr_))) : 0;
    if (lookahead != laOn_) {
        laOn_ = lookahead;
        preRamp_.reset();
    }
    const auto back = [this](int32_t w, int32_t off) {
        const int32_t at = w - off;
        return static_cast<std::size_t>(at < 0 ? at + laMax_ : at);
    };
    const float attack = get(Attack) * 0.01f, sustain = get(Sustain) * 0.01f;
    const bool listen = isOn(get(Listen));
    const float gainTarget = dbToGain(get(Gain)), mixTarget = get(DryWet) * 0.01f;
    const float clipTarget = isOn(get(Clip)) ? 1.0f : 0.0f;
    const int32_t glide = std::max(
        {gainRamp_.begin(gainTarget, frames), mixRamp_.begin(mixTarget, frames), clipRamp_.begin(clipTarget, frames)});
    const float* key = sc ? sc : buf; // read before the same frame of buf is written
    Shaper shape{1.0f, gainTarget, mixTarget, clipTarget};
    float inPk = 0.0f, outPk = 0.0f, keyPk = 0.0f, blockAtk = 0.0f, blockSus = 0.0f;
    int32_t kw = keyW_.load(std::memory_order_relaxed);

    for (int32_t i = 0; i < frames; ++i) {
        const auto at = static_cast<std::size_t>(i) * 2u;
        float kl = key[at], kr = key[at + 1];
        const float raw = std::max(std::fabs(kl), std::fabs(kr));
        keyRing_[static_cast<std::size_t>(kw)].store(0.5f * (kl + kr), std::memory_order_relaxed);
        if (++kw >= kKeyN) kw = 0;
        for (int32_t s = 0; s < keyStages_; ++s) {
            kl = keyHp_[static_cast<std::size_t>(s)][0].process(kl);
            kr = keyHp_[static_cast<std::size_t>(s)][1].process(kr);
        }
        const float level = std::max(std::fabs(kl), std::fabs(kr));
        keyPk = std::max(keyPk, level);
        const auto now = detector_.step(level, raw, attack, sustain);

        // ---- through the lookahead delay (all read at 0 while it is off) ----
        const auto lw = static_cast<std::size_t>(laW_);
        inPk = std::max({inPk, std::fabs(buf[at]), std::fabs(buf[at + 1])});
        laIn_[lw * 2u] = buf[at];
        laIn_[lw * 2u + 1u] = buf[at + 1];
        laKey_[lw * 2u] = kl;
        laKey_[lw * 2u + 1u] = kr;
        laAtk_[lw] = now.attackDb;
        laSus_[lw] = now.sustainDb;
        const std::size_t d = back(laW_, delay);
        const float l = laIn_[d * 2u], r = laIn_[d * 2u + 1u];
        transient::Detector::Gain g;
        g.attackDb = riseN > 0 ? preRamp_.step(laAtk_[d], laAtk_[back(laW_, delay - riseN)], riseN) : laAtk_[d];
        g.sustainDb = laSus_[d];
        if (++laW_ >= laMax_) laW_ = 0;
        blockAtk = louder(blockAtk, g.attackDb);
        blockSus = louder(blockSus, g.sustainDb);

        float yl = laKey_[d * 2u], yr = laKey_[d * 2u + 1u]; // Listen plays the filtered key
        if (!listen) {
            if (i < glide) {
                shape.out = gainRamp_.next();
                shape.mix = mixRamp_.next();
                shape.clip = clipRamp_.next();
            }
            shape.lin = dbToGain(g.totalDb());
            float lowL = 0.0f, highL = 0.0f, lowR = 0.0f, highR = 0.0f;
            if (splitLive_) {
                lowL = split_[0].processLow(l);
                highL = split_[0].processHigh(l);
                lowR = split_[1].processLow(r);
                highR = split_[1].processHigh(r);
            }
            yl = shape(focus_, l, lowL, highL);
            yr = shape(focus_, r, lowR, highR);
            if (fadeLeft_ > 0) {
                const float w = static_cast<float>(fadeLeft_--) / static_cast<float>(kFocusFade);
                yl += w * (shape(focusPrev_, l, lowL, highL) - yl);
                yr += w * (shape(focusPrev_, r, lowR, highR) - yr);
            }
        }
        buf[at] = yl;
        buf[at + 1] = yr;
        outPk = std::max({outPk, std::fabs(yl), std::fabs(yr)});

        // ---- 1 ms rings: the input's extremes and the gain parts ----
        bMax_ = std::max({bMax_, l, r});
        bMin_ = std::min({bMin_, l, r});
        bAtk_ = louder(bAtk_, g.attackDb);
        bSus_ = louder(bSus_, g.sustainDb);
        if (++envCnt_ >= envDecim_) {
            const auto w = static_cast<std::size_t>(envW_.load(std::memory_order_relaxed));
            envMax_[w].store(bMax_, std::memory_order_relaxed);
            envMin_[w].store(bMin_, std::memory_order_relaxed);
            envAtk_[w].store(bAtk_, std::memory_order_relaxed);
            envSus_[w].store(bSus_, std::memory_order_relaxed);
            envW_.store(static_cast<int32_t>((w + 1) % kEnvN), std::memory_order_relaxed);
            envCnt_ = 0;
            bMax_ = bMin_ = bAtk_ = bSus_ = 0.0f;
        }
    }
    keyW_.store(kw, std::memory_order_relaxed);
    scBuf_ = nullptr;

    const auto& g = detector_.gain();
    if (selfSilent && keySilent && std::fabs(g.totalDb()) < 0.01f) quietSamples_ += static_cast<uint64_t>(frames);
    else
        quietSamples_ = 0;
    idle_ = quietSamples_ > kIdleSamples;
    // Asleep, process stops writing the rings: clear them so an old hit does not stay on the card
    // (or in Most boost / Most cut) until the next sound.
    if (idle_) clearHistory();

    atkA_.store(blockAtk, std::memory_order_relaxed);
    susA_.store(blockSus, std::memory_order_relaxed);
    gainA_.store(g.totalDb(), std::memory_order_relaxed);
    clipA_.store(shape.anyClip ? 1.0f : 0.0f, std::memory_order_relaxed);
    inPkA_.store(decayPeak(inPkA_.load(std::memory_order_relaxed), inPk), std::memory_order_relaxed);
    outPkA_.store(decayPeak(outPkA_.load(std::memory_order_relaxed), outPk), std::memory_order_relaxed);
    keyPkA_.store(decayPeak(keyPkA_.load(std::memory_order_relaxed), keyPk), std::memory_order_relaxed);
}

int32_t Transient::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples < kScope) return 0;
    out[S_AtkGain] = atkA_.load(std::memory_order_relaxed);
    out[S_SusGain] = susA_.load(std::memory_order_relaxed);
    out[S_Gain] = gainA_.load(std::memory_order_relaxed);
    out[S_InPk] = inPkA_.load(std::memory_order_relaxed);
    out[S_OutPk] = outPkA_.load(std::memory_order_relaxed);
    out[S_KeyPk] = keyPkA_.load(std::memory_order_relaxed);
    out[S_SampleRate] = static_cast<float>(sr_);
    out[S_ExtKey] = extA_.load(std::memory_order_relaxed);
    out[S_EnvMs] = kEnvMs;
    out[S_Clipping] = clipA_.load(std::memory_order_relaxed);
    int32_t n = kScope;
    const std::array<const std::array<std::atomic<float>, kEnvN>*, 4> rings{&envMax_, &envMin_, &envAtk_, &envSus_};
    const auto w = static_cast<std::size_t>(envW_.load(std::memory_order_relaxed));
    for (const auto* ring : rings) {
        if (maxSamples < n + kEnvN) return n;
        for (std::size_t k = 0; k < static_cast<std::size_t>(kEnvN); ++k)
            out[static_cast<std::size_t>(n) + k] = (*ring)[(w + k) % kEnvN].load(std::memory_order_relaxed);
        n += kEnvN;
    }
    if (maxSamples < n + kKeyN) return n;
    const auto kw = static_cast<std::size_t>(keyW_.load(std::memory_order_relaxed));
    for (std::size_t k = 0; k < static_cast<std::size_t>(kKeyN); ++k)
        out[static_cast<std::size_t>(n) + k] = keyRing_[(kw + k) % kKeyN].load(std::memory_order_relaxed);
    return n + kKeyN;
}

std::string Transient::deviceText(int32_t id) const {
    if (id == 1) {
        // The live reading: what the shaper does now and the levels it sees.
        const auto db = [](float lin) { return lin > 1e-6f ? math::linToDb(lin) : -120.0f; };
        char live[200];
        std::snprintf(live, sizeof live,
            "attack %+.1f dB - sustain %+.1f dB - gain %+.1f dB - in %.1f dBFS - out %.1f dBFS - key %.1f "
            "dBFS (%s)%s",
            atkA_.load(std::memory_order_relaxed), susA_.load(std::memory_order_relaxed),
            gainA_.load(std::memory_order_relaxed), db(inPkA_.load(std::memory_order_relaxed)),
            db(outPkA_.load(std::memory_order_relaxed)), db(keyPkA_.load(std::memory_order_relaxed)),
            extA_.load(std::memory_order_relaxed) > 0.5f ? "external" : "own track",
            clipA_.load(std::memory_order_relaxed) > 0.5f ? " - clipping" : "");
        return std::string(live);
    }
    if (id != 0) return {};
    static const char* focus[3] = {"full", "low", "high"};
    char b[320];
    const float keyHp = get(KeyHp);
    char key[48];
    if (keyHp <= kKeyHpOff) std::snprintf(key, sizeof key, "key HP off");
    else
        std::snprintf(key, sizeof key, "key HP %.0f Hz %s", keyHp, isOn(get(KeySlope)) ? "24 dB/oct" : "12 dB/oct");
    std::snprintf(b, sizeof b,
        "attack %+.0f %% - sustain %+.0f %% - speed %.0f ms - rise %.1f ms - release %.0f ms%s - focus %s (split "
        "%.0f Hz) - %s%s - gain %+.1f dB%s - dry/wet %.0f %% - now %+.1f dB",
        get(Attack), get(Sustain), get(Speed), get(Rise), get(Release),
        isOn(get(Lookahead)) ? " - lookahead 20 ms" : "", focus[static_cast<int32_t>(focusOf(get(Focus)))], get(Split),
        key, isOn(get(Listen)) ? " (listening)" : "", get(Gain), isOn(get(Clip)) ? " - clip" : "", get(DryWet),
        gainA_.load(std::memory_order_relaxed));
    return std::string(b);
}
} // namespace nota::devices
