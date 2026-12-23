// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "Shifter.h"
#include "ShifterLfo.h"
#include "ShifterParams.h"
#include <nota/dsp/Device.h>
#include <nota/dsp/MidiTypes.h>
#include <nota/dsp/primitives/SvfFilter.h>
#include <nota/math/Constants.h>
#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <utility>

namespace nota::devices {
using namespace shifter;

namespace {
int heldNote(const dsp::MidiKeyNotes& keys, int last) noexcept {
    if (last >= 0 && keys.held[static_cast<std::size_t>(last)]) return last;
    if (keys.mask)
        for (int i = 127; i >= 0; --i)
            if (keys.held[static_cast<std::size_t>(i)]) return i;
    return -1;
}

float readEcho(const dsp::DelayLine& line, float delaySamples) noexcept {
    return delaySamples >= 1.0f ? line.readHermite4p(delaySamples) : line.readLinear(std::max(0.0f, delaySamples));
}

bool isSteppedLfo(int wave) noexcept {
    return wave == 3 || wave == 4 || wave == 5 || wave == 6 || wave == 7 || wave == 9;
}

float dcBlock(float x, float& prevX, float& prevY, float coef) noexcept {
    const float y = x - prevX + coef * prevY;
    prevX = x;
    prevY = std::abs(y) < 1.0e-20f ? 0.0f : y;
    return prevY;
}

void clearOversampler(dsp::Oversampler& os, int32_t targetFactor) noexcept {
    float silence[2]{0.0f, 0.0f};
    os.setActive(1);
    os.process(silence, 1, [](float&, float&, int32_t) {});
    os.setActive(targetFactor);
}
} // namespace

Shifter::Shifter() {
    for (std::size_t i = 0; i < slots.size(); ++i) params_[i].store(slots[i].initial, std::memory_order_relaxed);
}

const char* Shifter::paramName(int32_t i) const {
    return i >= 0 && i < Count ? slots[static_cast<std::size_t>(i)].name : "";
}

float Shifter::getParam(int32_t i) const {
    return i >= 0 && i < Count ? params_[static_cast<std::size_t>(i)].load(std::memory_order_relaxed) : 0.0f;
}

void Shifter::setParam(int32_t i, float v) {
    if (i < 0 || i >= Count) return;
    const auto index = static_cast<std::size_t>(i);
    params_[index].store(
        std::isfinite(v) ? std::clamp(v, 0.0f, 1.0f) : slots[index].initial, std::memory_order_relaxed);
}

Values Shifter::values() const {
    Values p{};
    for (int32_t i = 0; i < Count; ++i) p[static_cast<std::size_t>(i)] = getParam(i);
    return p;
}

std::shared_ptr<dsp::Device> Shifter::clone() const {
    auto copy = std::make_shared<Shifter>();
    for (int32_t i = 0; i < Count; ++i) copy->setParam(i, getParam(i));
    copy->setSidechainSourceTrackId(sidechainSourceTrackId());
    copy->setSampleRate(sr_, 0);
    return copy;
}

void Shifter::resetDelayPath() noexcept {
    for (auto& c : channels_) {
        c.echo.reset();
        c.toneFilter.reset();
        c.fbDcX = c.fbDcY = 0.0f;
    }
}

void Shifter::resetModulationPath(int mode) noexcept {
    if (mode == 0) pitchEngine_.reset();
    clearOversampler(modOversampler_, 2);
    clearOversampler(driveOversampler_, 4);
    for (auto& c : channels_) {
        if (mode == 1) c.hilbert.reset();
        c.carrier = 0.0;
        c.driveDcX = c.driveDcY = 0.0f;
    }
}

void Shifter::setSampleRate(double sr, int32_t) {
    sr_ = sr >= 8000.0 ? sr : 48000.0;
    spb_ = sr_ * 0.5;
    pitchEngine_.prepare(sr_);
    modOversampler_.prepare(kChunk);
    modOversampler_.setActive(2);
    driveOversampler_.prepare(kChunk);
    driveOversampler_.setActive(4);
    for (auto& c : channels_) {
        c.echo.prepare(static_cast<int32_t>(sr_ * 12.0) + 8);
        c.toneFilter.setSampleRate(sr_);
        c.toneFilter.reset();
        c.hilbert.reset();
        c.carrier = 0.0;
        c.detuneSmooth = c.lfoSmooth = c.prevShift = c.shiftedMix = 0.0f;
        c.fbDcX = c.fbDcY = c.driveDcX = c.driveDcY = 0.0f;
        c.previousWet = c.transitionFrom = 0.0f;
    }
    clock_.reset();
    follower_.setSampleRate(sr_);
    cycles_ = spinCycles_ = 0.0;
    key_ = {};
    note_ = -1;
    lastMode_ = -1;
    lastDelay_ = false;
    lastDrive_ = false;
    transition_ = 1.0f;
    glideNote_ = 60.0f;
    baseSmooth_ = wheelSmooth_ = 0.0f;
    lastToneHz_ = -1.0f;
    compDelay_ = 0.0f;
    first_ = true;
    wake();
}

void Shifter::wake() {
    silent_ = 0;
    idle_ = false;
}

void Shifter::setTransport(double beat, double spb, bool playing) {
    if (spb > 1.0) spb_ = spb;
    clock_.transport(beat, spb_, playing);
}

int32_t Shifter::stereoLfoPreview(float* l, float* r, int32_t count, float& phase) const {
    if (!l || !r || count < 2) return 0;
    const Lfo lfo(values());
    const double current = previewCycles_.load(std::memory_order_relaxed);
    const double right = previewSpin_.load(std::memory_order_relaxed);
    const double start = 2.0 * std::floor(current * 0.5);
    phase = static_cast<float>(current - start);
    for (int32_t i = 0; i < count; ++i) {
        const double t = start + 2.0 * static_cast<double>(i) / static_cast<double>(count - 1);
        l[i] = lfo.at(t, false);
        r[i] = lfo.at(lfo.spin > 0.0 ? right + (t - current) * (1.0 + lfo.spin) : t, true);
    }
    return count;
}

void Shifter::process(float* buf, int32_t frames) {
    const auto key = std::exchange(key_, {});
    if (!buf || frames <= 0 || !pitchEngine_.prepared()) return;

    const Values p = values();
    const float sr = static_cast<float>(sr_);
    const int mode = static_cast<int>(std::lround(2.0f * p[Mode]));
    const bool pitch = mode == 0;
    const bool delay = p[Delay] >= 0.5f;
    const bool midi = p[Midi] >= 0.5f;
    const bool wide = p[Wide] >= 0.5f;
    const bool driveOn = mode == 2 && p[Drive] >= 0.5f;

    const float coarse = pitch ? std::round(24.0f * bipolar(p[Coarse])) : 10000.0f * signedSquare(p[Frequency]);
    const float fine = pitch ? bipolar(p[Fine]) : 10.0f * bipolar(p[FineHz]);
    const float depth = pitch ? 24.0f * p[Depth] : 10000.0f * p[DepthHz] * p[DepthHz];
    const float env =
        p[Envelope] < 0.5f ? 0.0f : (pitch ? 24.0f * bipolar(p[EnvAmount]) : 10000.0f * signedSquare(p[EnvHz]));
    const float drive = driveOn ? std::pow(10.0f, 1.5f * p[Gain]) : 0.0f;
    // Gentle loudness compensation so toggling Drive avoids large level jumps.
    const float driveComp = driveOn ? 1.0f / (1.0f + 0.18f * std::log1p(std::max(0.0f, drive - 1.0f))) : 1.0f;

    const float paramSmooth = 1.0f - std::exp(-1.0f / (0.003f * sr));
    const float lfoSlew = 1.0f - std::exp(-1.0f / (0.00025f * sr));
    const float delaySmooth = 1.0f - std::exp(-1.0f / (0.035f * sr));
    const float fbHpCoef = static_cast<float>(std::exp(-math::tau<double> * 20.0 / sr_));
    const float driveDcCoef = static_cast<float>(std::exp(-math::tau<double> * 10.0 / sr_));

    const bool toneBypass = p[Tone] >= 0.999f;
    const float toneHz = std::clamp(100.0f * std::pow(220.0f, p[Tone]), 100.0f, 0.45f * sr);
    if (!toneBypass && std::abs(toneHz - lastToneHz_) > 0.5f) {
        for (auto& c : channels_) c.toneFilter.setParams(toneHz, math::invSqrt2<float>, dsp::SvfFilter::Mode::LowPass);
        lastToneHz_ = toneHz;
    }

    const float targetTime = std::clamp(
        p[DelaySync] >= 0.5f ? static_cast<float>(spb_ * beats(p[Division])) : 0.001f * sr * std::pow(2000.0f, p[Time]),
        1.0f, 12.0f * sr);
    const float targetWindow = sr * (0.01f + 0.1f * p[Window]);
    follower_.setTimes(0.0001f * std::pow(10000.0f, p[Attack]), 0.001f * std::pow(10000.0f, p[Release]));

    const Lfo lfo(p);
    const bool steppedLfo = isSteppedLfo(lfo.wave);
    const bool sync = p[Sync] >= 0.5f;
    const double inc =
        sync ? 1.0 / (spb_ * beats(p[Beat])) : 0.01 * std::pow(4000.0, static_cast<double>(p[Rate])) / sr_;
    if (clock_.restart() || (sync && clock_.playing())) {
        cycles_ = clock_.cyclesAt(inc);
        spinCycles_ = cycles_ * (1.0 + lfo.spin);
    }
    clock_.advance(frames);

    const bool routed = midi && key.start && key.sourceTrack >= 0 && key.sourceTrack == renderedSidechainSource();
    auto keys = routed ? *key.start : dsp::MidiKeyNotes{};
    int event = 0;
    note_ = heldNote(keys, note_);
    const float glide = p[Glide] > 0.0f ? 1.0f - std::exp(-1.0f / (sr * 2.0f * p[Glide] * p[Glide])) : 1.0f;
    const float bendRange = std::round(p[Bend] * 24.0f);

    const bool modeSwitched = !first_ && mode != lastMode_;
    const bool delaySwitched = !first_ && delay != lastDelay_;
    if (modeSwitched || delaySwitched) {
        transition_ = 0.0f;
        for (auto& c : channels_) c.transitionFrom = c.previousWet;
        if (modeSwitched) resetModulationPath(mode);
        if (delaySwitched && delay) resetDelayPath();
    }
    if (driveOn && !lastDrive_) {
        clearOversampler(driveOversampler_, 4);
        for (auto& c : channels_) c.driveDcX = c.driveDcY = 0.0f;
    }
    lastMode_ = mode;
    lastDelay_ = delay;
    lastDrive_ = driveOn;

    if (first_) {
        mix_ = p[Wet];
        window_ = targetWindow;
        delaySamples_ = targetTime;
        feedback_ = p[Feedback] * 0.98f;
        baseSmooth_ = midi ? 0.0f : coarse;
        wheelSmooth_ = 0.0f;
        for (std::size_t ch = 0; ch < 2; ++ch) {
            channels_[ch].detuneSmooth = midi ? 0.0f : (ch && wide ? -fine : fine);
            channels_[ch].lfoSmooth = 0.0f;
            channels_[ch].prevShift = baseSmooth_ + channels_[ch].detuneSmooth;
        }
        if (note_ >= 0) glideNote_ = static_cast<float>(note_);
        const bool initiallyActive =
            pitch && (depth > 0.0f || env != 0.0f || midi || std::abs(coarse) > 1.0e-4f || std::abs(fine) > 1.0e-4f);
        compDelay_ = delay && initiallyActive ? pitchEngine_.effectiveGroupDelay(window_) : 0.0f;
    }

    const bool hasMod = depth > 0.0f || env != 0.0f || midi;

    // Chunked processing keeps oversampler buffers bounded (<= kChunk) and respects
    // feedback delay lengths down to 1 sample without allocations.
    std::array<float, 2 * kChunk> workBuf{};
    std::array<float, 2 * kChunk> dryBuf{};
    std::array<float, kChunk> shiftL{}, shiftR{}, mixArr{}, fbArr{}, transArr{}, delayArr{};
    std::array<std::array<float, kChunk>, 2> shiftedMixArr{};

    int32_t offset = 0;
    while (offset < frames) {
        const int32_t remaining = frames - offset;
        int32_t chunk = std::min(kChunk, remaining);
        if (!pitch && delay) {
            const float minD = std::min(delaySamples_, targetTime);
            const int32_t safeDelay = std::max<int32_t>(1, static_cast<int32_t>(std::floor(minD)) - 2);
            chunk = std::min(chunk, safeDelay);
        }

        // 1. Sample-rate control, MIDI, LFO, Envelope Follower, and parameter smoothing.
        for (int32_t k = 0; k < chunk; ++k) {
            const int32_t i = offset + k;
            while (routed && event < key.count && key.events[event].off <= i) {
                const auto& ev = key.events[event++];
                keys.apply(ev);
                const int next = heldNote(keys, ev.on && ev.vel > 0 && ev.pitch < 128 ? ev.pitch : note_);
                if (note_ < 0 && next >= 0) glideNote_ = static_cast<float>(next);
                note_ = next;
            }

            float baseVal = 0.0f;
            if (midi) {
                const float rawWheel = key.wheel ? key.wheel[i] : 0.0f;
                wheelSmooth_ = first_ ? rawWheel : wheelSmooth_ + paramSmooth * (rawWheel - wheelSmooth_);
                if (note_ >= 0) {
                    glideNote_ += glide * (static_cast<float>(note_) - glideNote_);
                    const float note = glideNote_ + wheelSmooth_ * bendRange;
                    baseVal = pitch ? note - 60.0f : 440.0f * std::exp2((note - 69.0f) / 12.0f);
                }
                baseSmooth_ = baseVal;
            } else {
                baseSmooth_ =
                    (first_ || (modeSwitched && i == 0)) ? coarse : baseSmooth_ + paramSmooth * (coarse - baseSmooth_);
                baseVal = baseSmooth_;
            }

            const float xL = buf[2 * i];
            const float xR = buf[2 * i + 1];
            dryBuf[static_cast<std::size_t>(2 * k)] = xL;
            dryBuf[static_cast<std::size_t>(2 * k + 1)] = xR;

            const float envLevel = follower_.process(xL, xR);
            const float follow = env != 0.0f ? envLevel * env : 0.0f;
            mix_ += paramSmooth * (p[Wet] - mix_);
            feedback_ += paramSmooth * (p[Feedback] * 0.98f - feedback_);
            window_ += paramSmooth * (targetWindow - window_);
            delaySamples_ += delaySmooth * (targetTime - delaySamples_);

            mixArr[static_cast<std::size_t>(k)] = mix_;
            fbArr[static_cast<std::size_t>(k)] = feedback_;
            delayArr[static_cast<std::size_t>(k)] = delaySamples_;
            transArr[static_cast<std::size_t>(k)] = transition_;
            transition_ = std::min(1.0f, transition_ + paramSmooth);

            for (std::size_t ch = 0; ch < 2; ++ch) {
                auto& c = channels_[ch];
                const float targetDetune = midi ? 0.0f : (ch && wide ? -fine : fine);
                c.detuneSmooth = (first_ || (modeSwitched && i == 0))
                                     ? targetDetune
                                     : c.detuneSmooth + paramSmooth * (targetDetune - c.detuneSmooth);

                const double cycle = ch && lfo.spin > 0.0 ? spinCycles_ : cycles_;
                const float rawMod = depth > 0.0f ? depth * lfo.at(cycle, ch != 0) : 0.0f;
                const float mod =
                    steppedLfo ? (c.lfoSmooth += lfoSlew * (rawMod - c.lfoSmooth)) : (c.lfoSmooth = rawMod);

                const float target = baseVal + c.detuneSmooth + mod + follow;
                if (ch == 0) shiftL[static_cast<std::size_t>(k)] = target;
                else
                    shiftR[static_cast<std::size_t>(k)] = target;

                // Keep modulation active smoothly through 0 crossings; only bypass when statically 0.
                const bool active = mode == 2 || hasMod || std::abs(target) > 1.0e-4f;
                const float wantShifted = active ? 1.0f : 0.0f;
                c.shiftedMix = first_
                                   ? wantShifted
                                   : c.shiftedMix + std::clamp(wantShifted - c.shiftedMix, -paramSmooth, paramSmooth);
                shiftedMixArr[ch][static_cast<std::size_t>(k)] = c.shiftedMix;
            }

            first_ = false;
            cycles_ += inc;
            spinCycles_ += inc * (1.0 + lfo.spin);
        }

        // 2. Core DSP transform + feedback delay.
        if (pitch) {
            for (int32_t k = 0; k < chunk; ++k) {
                const auto uk = static_cast<std::size_t>(k);
                const float xL = dryBuf[2 * uk];
                const float xR = dryBuf[2 * uk + 1];
                const float activeMix = std::max(shiftedMixArr[0][uk], shiftedMixArr[1][uk]);
                const float targetComp = delay ? pitchEngine_.effectiveGroupDelay(window_) * activeMix : 0.0f;
                compDelay_ += delaySmooth * (targetComp - compDelay_);

                float inL = xL;
                float inR = xR;
                if (delay) {
                    const float effDelay = std::max(1.0f, delayArr[uk] - compDelay_);
                    inL = readEcho(channels_[0].echo, effDelay - 1.0f);
                    inR = readEcho(channels_[1].echo, effDelay - 1.0f);
                }

                float trL = inL;
                float trR = inR;
                if (activeMix > 0.0f) {
                    pitchEngine_.process(inL, inR, shiftL[uk], shiftR[uk], window_, trL, trR);
                } else {
                    pitchEngine_.pushDry(inL, inR);
                }

                const float wetL = std::lerp(inL, trL, shiftedMixArr[0][uk]);
                const float wetR = std::lerp(inR, trR, shiftedMixArr[1][uk]);
                workBuf[2 * uk] = wetL;
                workBuf[2 * uk + 1] = wetR;

                if (delay) {
                    const float fb = fbArr[uk];
                    const std::array<float, 2> wetPair{wetL, wetR};
                    const std::array<float, 2> dryPair{xL, xR};
                    for (std::size_t ch = 0; ch < 2; ++ch) {
                        auto& c = channels_[ch];
                        const float hp = dcBlock(wetPair[ch], c.fbDcX, c.fbDcY, fbHpCoef);
                        const float toned = toneBypass ? hp : c.toneFilter.process(hp);
                        c.echo.push(dryPair[ch] + fb * std::tanh(toned));
                    }
                }
            }
            channels_[0].prevShift = shiftL[static_cast<std::size_t>(chunk - 1)];
            channels_[1].prevShift = shiftR[static_cast<std::size_t>(chunk - 1)];
        } else {
            // Prepare input chunk (from dry or pre-read echo buffer).
            std::array<float, 2 * kChunk> preModBuf{};
            for (int32_t k = 0; k < chunk; ++k) {
                const auto uk = static_cast<std::size_t>(k);
                if (delay) {
                    const float d = std::max(0.0f, delayArr[uk] - 1.0f - static_cast<float>(k));
                    preModBuf[2 * uk] = readEcho(channels_[0].echo, d);
                    preModBuf[2 * uk + 1] = readEcho(channels_[1].echo, d);
                } else {
                    preModBuf[2 * uk] = dryBuf[2 * uk];
                    preModBuf[2 * uk + 1] = dryBuf[2 * uk + 1];
                }
                workBuf[2 * uk] = preModBuf[2 * uk];
                workBuf[2 * uk + 1] = preModBuf[2 * uk + 1];
            }

            // 2x oversampled SSB Frequency Shifter (8+8 double Hilbert) or Ring Modulator.
            const double osSr = sr_ * 2.0;
            int32_t lastBase = -1;
            int32_t sub = 0;
            float prevL = channels_[0].prevShift;
            float prevR = channels_[1].prevShift;
            modOversampler_.process(workBuf.data(), chunk, [&](float& l, float& r, int32_t base) {
                if (base != lastBase) {
                    if (lastBase >= 0) {
                        prevL = shiftL[static_cast<std::size_t>(lastBase)];
                        prevR = shiftR[static_cast<std::size_t>(lastBase)];
                    }
                    lastBase = base;
                    sub = 0;
                }
                const float frac = 0.5f * static_cast<float>(sub + 1);
                ++sub;
                const auto ub = static_cast<std::size_t>(base);
                const double hzL = static_cast<double>(std::lerp(prevL, shiftL[ub], frac));
                const double hzR = static_cast<double>(std::lerp(prevR, shiftR[ub], frac));

                const std::array<double, 2> hz{hzL, hzR};
                const std::array<float*, 2> out{&l, &r};
                for (std::size_t ch = 0; ch < 2; ++ch) {
                    auto& c = channels_[ch];
                    const double angle = math::tau<double> * c.carrier;
                    c.carrier += std::clamp(hz[ch] / osSr, -0.49, 0.49);
                    c.carrier -= std::floor(c.carrier);
                    if (mode == 2) {
                        *out[ch] = static_cast<float>(static_cast<double>(*out[ch]) * std::cos(angle));
                    } else {
                        double re = 0.0;
                        double im = 0.0;
                        c.hilbert.process(static_cast<double>(*out[ch]), re, im);
                        *out[ch] = static_cast<float>(re * std::cos(angle) - im * std::sin(angle));
                    }
                }
            });
            channels_[0].prevShift = shiftL[static_cast<std::size_t>(chunk - 1)];
            channels_[1].prevShift = shiftR[static_cast<std::size_t>(chunk - 1)];

            // Apply shiftedMix bypass blend and push feedback delay before Ring Drive.
            for (int32_t k = 0; k < chunk; ++k) {
                const auto uk = static_cast<std::size_t>(k);
                const float wetL = std::lerp(preModBuf[2 * uk], workBuf[2 * uk], shiftedMixArr[0][uk]);
                const float wetR = std::lerp(preModBuf[2 * uk + 1], workBuf[2 * uk + 1], shiftedMixArr[1][uk]);
                workBuf[2 * uk] = wetL;
                workBuf[2 * uk + 1] = wetR;
                if (delay) {
                    const float fb = fbArr[uk];
                    const std::array<float, 2> wetPair{wetL, wetR};
                    const std::array<float, 2> dryPair{dryBuf[2 * uk], dryBuf[2 * uk + 1]};
                    for (std::size_t ch = 0; ch < 2; ++ch) {
                        auto& c = channels_[ch];
                        const float hp = dcBlock(wetPair[ch], c.fbDcX, c.fbDcY, fbHpCoef);
                        const float toned = toneBypass ? hp : c.toneFilter.process(hp);
                        c.echo.push(dryPair[ch] + fb * std::tanh(toned));
                    }
                }
            }

            // Keep Ring Drive outside the feedback loop, run at 4x oversampling with loudness comp.
            if (driveOn) {
                driveOversampler_.process(workBuf.data(), chunk, [&](float& l, float& r, int32_t) {
                    l = std::tanh(drive * l) * driveComp;
                    r = std::tanh(drive * r) * driveComp;
                });
                for (int32_t k = 0; k < chunk; ++k) {
                    const auto uk = static_cast<std::size_t>(k);
                    workBuf[2 * uk] =
                        dcBlock(workBuf[2 * uk], channels_[0].driveDcX, channels_[0].driveDcY, driveDcCoef);
                    workBuf[2 * uk + 1] =
                        dcBlock(workBuf[2 * uk + 1], channels_[1].driveDcX, channels_[1].driveDcY, driveDcCoef);
                }
            }
        }

        // 3. Mode-switch crossfade, Dry/Wet mix, and idle tracking.
        for (int32_t k = 0; k < chunk; ++k) {
            const auto uk = static_cast<std::size_t>(k);
            const int32_t i = offset + k;
            const float xL = dryBuf[2 * uk];
            const float xR = dryBuf[2 * uk + 1];
            const float wetL = workBuf[2 * uk];
            const float wetR = workBuf[2 * uk + 1];
            const float tr = transArr[uk];
            const float mx = mixArr[uk];

            channels_[0].previousWet = std::lerp(channels_[0].transitionFrom, wetL, tr);
            channels_[1].previousWet = std::lerp(channels_[1].transitionFrom, wetR, tr);
            buf[2 * i] = std::lerp(xL, channels_[0].previousWet, mx);
            buf[2 * i + 1] = std::lerp(xR, channels_[1].previousWet, mx);

            const float activity = std::max({std::abs(xL), std::abs(xR), std::abs(wetL), std::abs(wetR)});
            silent_ = activity > 1.0e-7f ? 0 : std::min(silent_ + 1, static_cast<int32_t>(sr * 14.0f));
        }

        offset += chunk;
    }

    idle_ = static_cast<float>(silent_) >
            (delay ? delaySamples_ : 0.0f) + pitchEngine_.maxLatencySamples(window_) + 0.1f * sr;
    previewCycles_.store(cycles_, std::memory_order_relaxed);
    previewSpin_.store(spinCycles_, std::memory_order_relaxed);
}
} // namespace nota::devices
