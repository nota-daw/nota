// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// CustomInstrument, message-thread side: making one, finding it, cloning it, parameter ids and
// loading samples into its slots.

#include "devices/CustomInstrument.h"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace nota::customdevice {

namespace {
// A sample is limited by its length, not its frames, so a 96 or 192 kHz file gets the same ten
// minutes (and a little over) as a 48 kHz one; the rate is bounded so the frames stay in range.
constexpr double kMaxSampleSeconds = 660.0;
constexpr double kMaxSampleRate = 384000.0;
} // namespace

ICustomDevice* asCustomDevice(dsp::Instrument* device) noexcept {
    if (device == nullptr || device->kind() != kCustomInstrumentKind) return nullptr;
    return static_cast<CustomInstrument*>(device);
}

std::shared_ptr<dsp::Instrument> makeCustomInstrument() {
    return std::make_shared<CustomInstrument>();
}

CustomInstrument::~CustomInstrument() {
    // The engine destroys an instrument only once the audio thread is done with it.
    freeProgram(current_);
    freeProgram(fading_);
}

std::shared_ptr<dsp::Instrument> CustomInstrument::clone() const {
    auto copy = std::make_shared<CustomInstrument>();
    copyInto(*copy);
    copy->setBypassed(bypassed());
    copy->loadedDigest_ = loadedDigest_;
    copy->wantedDigest_ = wantedDigest_;
    for (int32_t s = 0; s < kMaxSamples; ++s) {
        const auto& sample = slotSamples_[static_cast<size_t>(s)];
        if (!sample) continue;
        copy->slotSamples_[static_cast<size_t>(s)] = sample;
        copy->keptSamples_.push_back({sample});
        copy->pendingSample_[static_cast<size_t>(s)].store(sample.get(), std::memory_order_seq_cst);
    }
    return copy;
}

std::string CustomInstrument::pluginParamId(int32_t index) const {
    const ProgramImage* img = image();
    const ParamDef* p = img != nullptr ? img->paramAtSlot(index) : nullptr;
    return p != nullptr ? p->name : "slot" + std::to_string(index);
}

int32_t CustomInstrument::pluginParamIndexOfId(const std::string& id) const {
    const ProgramImage* img = image();
    if (img != nullptr)
        for (const auto& p : img->params)
            if (p.name == id) return p.slot;
    if (id.rfind("slot", 0) == 0) {
        const int32_t slot = std::atoi(id.c_str() + 4);
        return slot >= 0 && slot < kMaxParams ? slot : -1;
    }
    return -1;
}

// The saved state: the core's, then the sample slots' fingerprints after a marker.
namespace {
constexpr uint8_t kSampleMarker[4] = {'S', 'M', 'P', 'L'};
constexpr size_t kSampleTail = 4 + 32 * static_cast<size_t>(kMaxSamples);
} // namespace

std::vector<uint8_t> CustomInstrument::getState() const {
    auto out = saveState();
    out.insert(out.end(), kSampleMarker, kSampleMarker + 4);
    for (const auto& d : wantedDigest_) out.insert(out.end(), d.begin(), d.end());
    return out;
}

void CustomInstrument::setState(const uint8_t* data, int32_t size) {
    restoreState(data, size);
    wantedDigest_ = {};
    if (data == nullptr || size < 0 || static_cast<size_t>(size) < kSampleTail) return;
    const uint8_t* tail = data + (static_cast<size_t>(size) - kSampleTail);
    if (std::memcmp(tail, kSampleMarker, 4) != 0) return;
    for (size_t s = 0; s < wantedDigest_.size(); ++s) std::memcpy(wantedDigest_[s].data(), tail + 4 + s * 32, 32);
}

bool CustomInstrument::sampleFingerprint(int32_t slot, int32_t which, uint8_t* out32) const {
    if (slot < 0 || slot >= kMaxSamples || out32 == nullptr) return false;
    const auto& d = (which == 0 ? wantedDigest_ : loadedDigest_)[static_cast<size_t>(slot)];
    std::memcpy(out32, d.data(), 32);
    return true;
}

bool CustomInstrument::setSample(int32_t slot, const float* interleaved, int32_t frames, int32_t channels, double rate,
    const uint8_t* fingerprint32) {
    if (slot < 0 || slot >= kMaxSamples || frames < 0) return false;
    if (frames > 0 && (interleaved == nullptr || channels < 1 || channels > 2 || !(rate > 0.0) ||
                          !(rate <= kMaxSampleRate) || static_cast<double>(frames) > kMaxSampleSeconds * rate))
        return false;
    // Free what the audio thread no longer reads: replaced before a block it has finished since,
    // and neither waiting nor playing.
    const uint64_t epoch = sampleEpoch_.load(std::memory_order_seq_cst);
    std::erase_if(keptSamples_, [&](const Kept& k) {
        if (k.replacedAt == UINT64_MAX || epoch < k.replacedAt + 2) return false;
        for (int32_t i = 0; i < kMaxSamples; ++i) {
            const auto at = static_cast<size_t>(i);
            if (pendingSample_[at].load(std::memory_order_seq_cst) == k.sample.get() ||
                activeSample_[at].load(std::memory_order_seq_cst) == k.sample.get())
                return false;
        }
        return true;
    });
    auto sample = std::make_shared<SampleData>();
    if (frames > 0) {
        sample->data.resize(static_cast<size_t>(frames) * static_cast<size_t>(channels));
        for (int32_t ch = 0; ch < channels; ++ch)
            for (int32_t i = 0; i < frames; ++i) {
                const float x = interleaved[static_cast<size_t>(i) * channels + ch];
                sample->data[static_cast<size_t>(ch) * frames + i] = std::isfinite(x) ? x : 0.0f;
            }
        sample->view.data = sample->data.data();
        sample->view.frames = frames;
        sample->view.channels = channels;
        sample->view.rate = rate;
    }
    const auto at = static_cast<size_t>(slot);
    for (auto& k : keptSamples_)
        if (k.sample == slotSamples_[at] && k.replacedAt == UINT64_MAX) k.replacedAt = epoch;
    slotSamples_[at] = sample;
    // Silence with a fingerprint stands in for audio that is missing here: the state still names
    // it, so it loads once it is found, while nothing plays the slot's earlier audio.
    Digest digest{};
    if (fingerprint32 != nullptr) std::memcpy(digest.data(), fingerprint32, 32);
    wantedDigest_[at] = digest;
    loadedDigest_[at] = frames > 0 ? digest : Digest{};
    keptSamples_.push_back({sample});
    pendingSample_[at].store(sample.get(), std::memory_order_seq_cst);
    return true;
}

} // namespace nota::customdevice
