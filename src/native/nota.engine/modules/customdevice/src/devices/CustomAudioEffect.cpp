// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CustomAudioEffect, message-thread side: the rate, latency, parameter flags and clones.

#include "devices/CustomAudioEffect.h"

#include <algorithm>

namespace nota::customdevice {

ICustomDevice* asCustomDevice(dsp::Device* device) noexcept {
    if (device == nullptr || device->builtinKind() != kCustomAudioEffectKind) return nullptr;
    return static_cast<CustomAudioEffect*>(device);
}

std::shared_ptr<dsp::Device> makeCustomAudioEffect() {
    return std::make_shared<CustomAudioEffect>();
}

CustomAudioEffect::~CustomAudioEffect() {
    // The engine destroys a device only once the audio thread is done with it.
    freeProgram(current_);
    freeProgram(fading_);
}

void CustomAudioEffect::setSampleRate(double sr, int32_t /*maxBlock*/) {
    if (!(sr > 0)) return;
    fadeLength_ = std::max(1, static_cast<int32_t>(sr * 0.010));
    setRate(sr);
}

int32_t CustomAudioEffect::latencySamples() const {
    return image() != nullptr ? static_cast<int32_t>(image()->latency) : 0;
}

uint32_t CustomAudioEffect::paramFlags(int32_t index) const {
    return slotUsed(index) ? dsp::kParamSound : dsp::kParamEditorView; // a gap is a retired empty slot
}

std::shared_ptr<dsp::Device> CustomAudioEffect::clone() const {
    auto copy = std::make_shared<CustomAudioEffect>();
    copy->fadeLength_ = fadeLength_;
    copyInto(*copy);
    copy->setBypassed(bypassed());
    return copy;
}

} // namespace nota::customdevice
