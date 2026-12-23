// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Sampler.h"

#include "nota/dsp/rt/MidiControllerTypes.h"
#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <cmath>

namespace nota {

void Sampler::controller(int32_t ctl, float value) {
    if (ctl == dsp::kCtlModWheel) pn_[ModWheel].store(std::clamp(value, 0.0f, 1.0f), std::memory_order_relaxed);
    dsp::Instrument::controller(ctl, value);
    wake();
}

void Sampler::noteExpression(int32_t pitch, int32_t dim, float value) {
    wake();
    if (pitch < 0) {
        if (dim == dsp::ExprSustain) cc64_ = value >= 0.5f;
        else
            gexpr_.set(dim, value);
        return;
    }
    if (dim < 0 || dim >= dsp::kExprDims) return;
    float add[dsp::kExprDims];
    gexpr_.offsets(static_cast<float>(bendSemis(pn_[BendRange].load(std::memory_order_relaxed))), add);
    for (auto& v : voices_)
        if (v.active && !v.sustained && v.stage != Stage::Release && v.pitch == pitch) v.ex.set(dim, value, add);
}

void Sampler::noteOn(int32_t pitch, float velocity) {
    startVoice(pitch, velocity, false);
}

void Sampler::startVoice(int32_t pitch, float velocity, bool preview) {
    if (!sample_ || sample_->empty()) return;
    const auto* program = program_.live();
    const bool sliced = program && program->sliced;
    const auto playback = program ? program->playback : SamplerPlayback::Repitch;
    const auto policy = program ? program->policy : SamplerSlicePolicy::Trigger;
    const bool bounded = sliced || playback != SamplerPlayback::Repitch;
    const double n = static_cast<double>(sample_->frames);
    double startF = pn_[Start].load(std::memory_order_relaxed) * n;
    double endF = pn_[End].load(std::memory_order_relaxed) * n;
    const int dir = pn_[Reverse].load(std::memory_order_relaxed) > 0.5f ? -1 : 1;

    if (bounded) {
        startF = std::clamp(std::round(startF), 0.0, n - 1.0);
        endF = std::clamp(std::round(endF), startF + 1.0, n);
        if (sliced) {
            double sliceStart = startF, sliceEnd = endF;
            if (!program->bounds(pitch, sliceStart, sliceEnd)) return;
            startF = (policy == SamplerSlicePolicy::Thru && dir < 0) ? startF : sliceStart;
            endF = (policy == SamplerSlicePolicy::Thru && dir > 0) ? endF : sliceEnd;
        }
    } else {
        startF = pn_[Start].load(std::memory_order_relaxed) * static_cast<float>(n);
        endF = pn_[End].load(std::memory_order_relaxed) * static_cast<float>(n);
    }

    const double velStart = (pn_[VelStart].load(std::memory_order_relaxed) - 0.5) * 2.0;
    const double randAmt = pn_[RandStart].load(std::memory_order_relaxed);
    if ((std::abs(velStart) > 0.001 || randAmt > 0.001) && endF > startF + 2.0) {
        double frac = 0.0;
        if (velStart > 0.001) frac += velStart * velocity;
        else if (velStart < -0.001)
            frac += (-velStart) * (1.0 - velocity);
        if (randAmt > 0.001) frac += randAmt * 0.5 * (static_cast<double>(nextRandomSigned()) + 1.0);
        frac = std::clamp(frac, 0.0, 0.95);
        const double shift = std::floor((endF - startF) * frac);
        if (dir < 0) endF = std::max(startF + 1.0, endF - shift);
        else
            startF = std::min(endF - 1.0, startF + shift);
    }

    wake();
    const int vm = voiceModeOf();
    const bool glide = !sliced && pn_[Glide].load(std::memory_order_relaxed) > 0.001f;
    const double from = lastNote_ >= 0 ? static_cast<double>(lastNote_) : static_cast<double>(pitch);
    lastNote_ = pitch;
    if (vm == 1) {
        if (!sliced) pushHeld(pitch);
        if (glide && !bounded) {
            for (auto& v : voices_)
                if (v.active && !v.sliced && v.playback == SamplerPlayback::Repitch && v.stage != Stage::Release) {
                    v.pitch = pitch;
                    v.velocity = velocity;
                    v.keyUp = false;
                    return;
                }
        }
        for (auto& v : voices_)
            if (v.active && v.stage != Stage::Release) {
                v.stage = Stage::Release;
                v.fStage = Stage::Release;
            }
    } else if (vm == 2) {
        for (auto& v : voices_) v.active = false;
    }
    if (preview)
        for (auto& v : voices_)
            if (v.preview) v.active = false;

    const int cap = std::clamp(program ? program->voiceLimit : kVoices, 1, kVoices);
    const int limit = playback == SamplerPlayback::Repitch ? cap : std::min(cap, SamplerStretchBank::kVoices);
    auto& voice = *findFreeVoice(limit);
    voice = {};
    voice.active = true;
    voice.pitch = pitch;
    voice.velocity = velocity;
    voice.dir = dir;
    voice.note = glide ? from : static_cast<double>(pitch);
    voice.pos = voice.dir < 0 ? std::max(startF, endF - 1.0) : startF;
    voice.start = startF;
    voice.end = endF;
    voice.sliced = sliced;
    voice.playback = playback;
    voice.sourceBpm = program ? program->sourceBpm : 0.0;
    voice.fadeInSec = program ? program->fadeInSec : 0.001f;
    voice.fadeOutSec = program ? program->fadeOutSec : 0.001f;
    voice.formantShift = program ? program->formantShift : 0.0f;
    voice.sliceLoop =
        (sliced && program && policy == SamplerSlicePolicy::Gate) ? program->sliceLoop : SamplerSliceLoop::Off;
    voice.trigger = preview || (sliced && policy != SamplerSlicePolicy::Gate);
    voice.preview = preview;
    voice.prime = playback != SamplerPlayback::Repitch;
    voice.warped = !sliced && playback != SamplerPlayback::Repitch && program && program->warpCount >= 2;
    voice.lfoPhase = pn_[LfoRetrig].load(std::memory_order_relaxed) > 0.5f ? 0.0 : globalLfoPhase_;
    voice.lfoHold = nextRandomSigned();
    voice.pStage = PitchStage::Attack;
    voice.panBias = nextRandomSigned();
    float exAdd[dsp::kExprDims];
    gexpr_.offsets(static_cast<float>(bendSemis(pn_[BendRange].load(std::memory_order_relaxed))), exAdd);
    voice.ex.reset(exAdd);
}

void Sampler::noteOff(int32_t pitch) {
    wake();
    if (voiceModeOf() == 1) {
        const bool top = heldN_ > 0 && held_[heldN_ - 1] == pitch;
        popHeld(pitch);
        if (top && heldN_ > 0 && pn_[Glide].load(std::memory_order_relaxed) > 0.001f) {
            const int32_t back = held_[heldN_ - 1];
            for (auto& v : voices_)
                if (v.active && !v.sliced && v.playback == SamplerPlayback::Repitch && v.stage != Stage::Release &&
                    v.pitch == pitch) {
                    v.pitch = back;
                    lastNote_ = back;
                    return;
                }
        }
    }
    const bool pedal = isPedalDown();
    for (auto& v : voices_)
        if (v.active && !v.trigger && !v.sustained && v.pitch == pitch && v.stage != Stage::Release) {
            if (pedal) v.sustained = true;
            else {
                v.stage = Stage::Release;
                v.fStage = Stage::Release;
            }
        }
}

void Sampler::noteOffHeldBack(int32_t pitch) {
    for (auto& v : voices_)
        if (v.active && v.pitch == pitch) v.keyUp = true;
}

void Sampler::allNotesOff() {
    wake();
    for (auto& v : voices_) v.active = false;
    heldN_ = 0;
    cc64_ = false;
    gexpr_.reset();
    editorAuditionStarted = false;
}

Sampler::Voice* Sampler::findFreeVoice(int limit) {
    Voice* quietest = &voices_[0];
    for (int i = 0; i < limit; ++i) {
        auto& voice = voices_[i];
        if (!voice.active) return &voice;
        if (voice.env < quietest->env) quietest = &voice;
    }
    return quietest;
}

void Sampler::readSlice(const Voice& v, float& left, float& right) const {
    const auto frame = static_cast<int64_t>(v.pos);
    const auto next = std::min(frame + 1, static_cast<int64_t>(v.end) - 1);
    float l1, r1;
    int32_t page = -1;
    sample_->readStereoFast(frame, page, false, left, right);
    sample_->readStereoFast(next, page, false, l1, r1);
    const auto mix = static_cast<float>(v.pos - static_cast<double>(frame));
    left += (l1 - left) * mix;
    right += (r1 - right) * mix;
}

float Sampler::nextRandomSigned() noexcept {
    return randomSigned(rngState_);
}

float Sampler::randomSigned(uint32_t& state) noexcept {
    state = state * 1664525u + 1013904223u;
    const uint32_t bits = (state >> 8) & 0x00ffffffu;
    return static_cast<float>(bits) / 8388607.5f - 1.0f;
}

void Sampler::readInterp(double pos, float& l, float& r) const {
    const int64_t i0 = static_cast<int64_t>(pos);
    float l0, r0, l1, r1;
    sample_->readStereo(std::clamp<int64_t>(i0, 0, sample_->frames - 1), l0, r0);
    sample_->readStereo(std::clamp<int64_t>(i0 + 1, 0, sample_->frames - 1), l1, r1);
    const double frac = pos - static_cast<double>(i0);
    l = static_cast<float>(l0 + (l1 - l0) * frac);
    r = static_cast<float>(r0 + (r1 - r0) * frac);
}

float Sampler::svf(double& ic1, double& ic2, float xf, double a1, double a2, double a3, double k, int type) {
    const double x = xf;
    const double v3 = x - ic2, v1 = a1 * ic1 + a2 * v3, v2 = ic2 + a2 * ic1 + a3 * v3;
    ic1 = 2.0 * v1 - ic1;
    ic2 = 2.0 * v2 - ic2;
    if (type == 1) return static_cast<float>(v2);
    if (type == 2) return static_cast<float>(x - k * v1 - v2);
    if (type == 4) return static_cast<float>(x - k * v1);
    return static_cast<float>(v1);
}

} // namespace nota
