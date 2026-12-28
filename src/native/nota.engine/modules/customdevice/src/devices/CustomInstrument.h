// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// CustomInstrument — the built-in instrument that runs a user's DSP script (specs/127 step 6,
// US8). The user writes one voice; this class plays it polyphonically: the program's voice
// count (1–64), the same stealing rule as the built-in instruments (a held pitch retriggers its
// voice, then a free voice, then the oldest released voice, then the oldest), MPE pitch,
// pressure and slide per note. Each voice keeps its own state and its own copy of every call
// site's state in the program's memory, so nothing is allocated while it plays. A released
// voice ends once it has been silent for 50 ms. A new program takes over with no voices while
// the old one's fade out over 10 ms (FR-023). Samples load into up to eight slots off the audio
// thread and are handed over through a mailbox per slot. The program handover, parameters,
// state and faults are CustomDeviceCore's.

#pragma once

#include "devices/CustomDeviceCore.h"
#include "nota/dsp/Instrument.h"
#include "vm/Interpreter.h"

#include <array>
#include <atomic>
#include <memory>
#include <string>
#include <vector>

namespace nota::customdevice {

/// The engine's InstrumentKind::Custom; Registration.cpp checks the two agree.
inline constexpr int32_t kCustomInstrumentKind = 20;

/// A sample loaded into a slot: its frames, channel-major.
struct SampleData {
    std::vector<float> data;
    SampleView view;
};

class CustomInstrument final : public dsp::Instrument, public CustomDeviceCore {
  public:
    CustomInstrument() = default;
    ~CustomInstrument() override;
    CustomInstrument(const CustomInstrument&) = delete;
    CustomInstrument& operator=(const CustomInstrument&) = delete;

    // dsp::Instrument
    void setSampleRate(double sr) override { setRate(sr); }
    void noteOn(int32_t pitch, float velocity) override;
    void noteOff(int32_t pitch) override;
    void allNotesOff() override;
    void noteExpression(int32_t pitch, int32_t dim, float value) override;
    bool supportsMpe() const override { return true; }
    void render(float* out, int32_t frames) override;
    void setTransport(double beatStart, double samplesPerBeat, bool playing) override;
    void setTransportInfo(const dsp::TransportInfo& info) override;
    bool hasTail() const override { return true; }
    bool isIdle() const override { return idle_.load(std::memory_order_relaxed); }
    int32_t activeVoiceCount() const override { return active_.load(std::memory_order_relaxed); }
    int32_t kind() const override { return kCustomInstrumentKind; }
    const char* displayName() const override { return "Custom"; }
    int32_t pluginParamCount() const override { return slotCount(); }
    std::string pluginParamId(int32_t index) const override;
    std::string pluginParamName(int32_t index) const override { return slotName(index); }
    float pluginParamGet(int32_t index) const override { return slotValue(index); }
    void pluginParamSet(int32_t index, float value) override { setSlotValue(index, value); }
    float pluginParamDefault(int32_t index) const override { return paramDefault(index); }
    int32_t pluginParamIndexOfId(const std::string& id) const override;
    int32_t scopeRead(float* out, int32_t maxN) const override { return tapRead(0, out, maxN); }
    std::vector<uint8_t> getState() const override;
    void setState(const uint8_t* data, int32_t size) override;
    std::shared_ptr<dsp::Instrument> clone() const override;

    // ICustomDevice
    int32_t programKind() const noexcept override { return 2; }
    bool setSample(int32_t slot, const float* interleaved, int32_t frames, int32_t channels, double rate,
        const uint8_t* fingerprint32) override;
    bool sampleFingerprint(int32_t slot, int32_t which, uint8_t* out32) const override;

  private:
    struct Voice {
        bool active = false, released = false;
        int32_t pitch = 0;
        double velocity = 0, bend = 0, pressure = 0, slide = 0;
        uint64_t order = 0; // when it started: the smallest is the oldest
        int32_t quiet = 0;  // samples below the silence threshold since it was released
    };
    using Voices = std::array<Voice, kMaxVoices>;

    // Audio thread.
    void adoptPending() noexcept;
    void adoptSamples() noexcept;
    void fillNote(const Voice& v, double* event) const noexcept;
    Frame frameFor(LoadedProgram& p) noexcept;
    bool runVoiceEntry(LoadedProgram& p, int32_t index, Role role) noexcept;
    int32_t pickVoice(int32_t pitch) noexcept;
    // Run every active voice of p over [start, start + n) into the scratch sums, with its
    // parameters heading for targets.
    bool renderVoices(LoadedProgram& p, Voices& voices, const double* targets, ChunkFrame& cf, Frame& f, int32_t n,
        int64_t& budget, int32_t& faultAt) noexcept;
    void stopAll() noexcept;
    // A reset asked for (a cleared fault, a transport stop): voices and program state start over.
    void applyReset() noexcept;

    LoadedProgram* current_ = nullptr; // audio thread
    LoadedProgram* fading_ = nullptr;  // audio thread
    Voices voices_{};                  // current_'s
    Voices fadeVoices_{};              // fading_'s
    // fading_'s parameter values as they were when it was replaced: the new program's values,
    // in its own ranges, would make the fading voices jump.
    std::array<double, kMaxParams> fadeTargets_{};
    // The channel's bend, pressure and slide (a note expression with no pitch): a held control
    // applies to the notes that start while it is held, until a note's own expression replaces it.
    std::array<double, 3> channel_{};
    int32_t fadeLeft_ = 0, fadeLength_ = 480;
    uint64_t order_ = 0;

    // Transport (audio thread).
    double beat_ = 0.0, bpm_ = 120.0, beatsPerSample_ = 0.0;
    bool playing_ = false;

    // One chunk's samples (audio thread).
    struct Scratch {
        std::array<double, kChunk> zero{}, outL{}, outR{}, sumL{}, sumR{}, beat{};
    };
    Scratch scratch_;

    // Samples: the message thread keeps each alive until the audio thread has finished a block
    // since it was replaced and does not play it; the audio thread reads `views_`.
    struct Kept {
        std::shared_ptr<const SampleData> sample;
        uint64_t replacedAt = UINT64_MAX; // the audio thread's sample epoch when it was replaced
    };
    std::array<std::atomic<const SampleData*>, kMaxSamples> pendingSample_{};
    std::array<std::atomic<const SampleData*>, kMaxSamples> activeSample_{};
    std::atomic<uint64_t> sampleEpoch_{0};                                   // audio thread: blocks that took samples
    std::array<SampleView, kMaxSamples> views_{};                            // audio thread
    std::vector<Kept> keptSamples_;                                          // message thread
    std::array<std::shared_ptr<const SampleData>, kMaxSamples> slotSamples_; // message thread: the latest
    using Digest = std::array<uint8_t, 32>;
    std::array<Digest, kMaxSamples> loadedDigest_{}, wantedDigest_{}; // message thread

    std::atomic<bool> idle_{true};
    std::atomic<int32_t> active_{0};
};

} // namespace nota::customdevice
