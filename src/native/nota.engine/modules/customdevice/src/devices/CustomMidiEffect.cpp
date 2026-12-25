// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// CustomMidiEffect, message-thread side: making one, finding it, cloning it.

#include "devices/CustomMidiEffect.h"

namespace nota::customdevice {

ICustomDevice* asCustomDevice(dsp::MidiDevice* device) noexcept {
    if (device == nullptr || device->midiKind() != kCustomMidiEffectKind) return nullptr;
    return static_cast<CustomMidiEffect*>(device);
}

std::shared_ptr<dsp::MidiDevice> makeCustomMidiEffect() {
    return std::make_shared<CustomMidiEffect>();
}

CustomMidiEffect::~CustomMidiEffect() {
    // The engine destroys a device only once the audio thread is done with it.
    freeProgram(current_);
}

std::shared_ptr<dsp::MidiDevice> CustomMidiEffect::clone() const {
    auto copy = std::make_shared<CustomMidiEffect>();
    copyInto(*copy);
    copy->setBypassed(bypassed());
    return copy;
}

} // namespace nota::customdevice
