// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// CustomAudioEffect — the built-in device that runs a user's DSP script (specs/127 step 4,
// research R13/R22). The program handover, parameters, state and faults are
// CustomDeviceCore's; this class runs the program over the audio and, while a new program
// fades in over 10 ms, the previous one. A non-finite sample, a block that took longer than
// the block lasts (a dropout) or an exhausted interpreter budget stops the program: the device
// passes audio through and reports the fault until it is cleared.

#pragma once

#include "devices/CustomDeviceCore.h"
#include "nota/dsp/Device.h"
#include "vm/Interpreter.h"

#include <array>
#include <memory>

namespace nota::customdevice {

/// The engine's AudioEffectKind::Custom; Registration.cpp checks the two agree.
inline constexpr int32_t kCustomAudioEffectKind = 28;

class CustomAudioEffect final : public dsp::Device, public CustomDeviceCore {
  public:
    CustomAudioEffect() = default;
    ~CustomAudioEffect() override;
    CustomAudioEffect(const CustomAudioEffect&) = delete;
    CustomAudioEffect& operator=(const CustomAudioEffect&) = delete;

    // dsp::Device
    void setSampleRate(double sr, int32_t maxBlock) override;
    void process(float* buf, int32_t frames) override;
    int32_t latencySamples() const override;
    int32_t programKind() const noexcept override { return 0; }
    std::vector<uint8_t> getState() const override { return saveState(); }
    void setState(const uint8_t* data, int32_t size) override { restoreState(data, size); }
    const char* displayName() const override { return "Custom"; }
    int32_t builtinKind() const override { return kCustomAudioEffectKind; }
    int32_t paramCount() const override { return slotCount(); }
    const char* paramName(int32_t index) const override { return slotName(index); }
    float getParam(int32_t index) const override { return slotValue(index); }
    void setParam(int32_t index, float value) override { setSlotValue(index, value); }
    uint32_t paramFlags(int32_t index) const override;
    std::shared_ptr<dsp::Device> clone() const override;
    int32_t scopeRead(float* out, int32_t maxSamples) const override { return tapRead(0, out, maxSamples); }
    void setTransport(double beatStart, double samplesPerBeat, bool playing) override;
    void setTransportInfo(const dsp::TransportInfo& info) override;

  private:
    // Audio thread.
    void adoptPending() noexcept;
    // Run p over one chunk of cf's inputs into outL / outR: a chunk at a time when the program
    // allows it, else sample by sample.
    bool runChunk(LoadedProgram& p, Frame& f, ChunkFrame& cf, double* outL, double* outR, int64_t& budget,
        int32_t& faultAt) noexcept;
    void smoothParams(LoadedProgram& p) noexcept;

    LoadedProgram* current_ = nullptr; // audio thread
    LoadedProgram* fading_ = nullptr;  // audio thread
    int32_t fadeLeft_ = 0, fadeLength_ = 480;

    // Transport (audio thread).
    double beat_ = 0.0, bpm_ = 120.0, beatsPerSample_ = 0.0;
    bool playing_ = false;

    // One chunk's samples (audio thread).
    struct Scratch {
        std::array<double, kChunk> inL{}, inR{}, zero{}, outL{}, outR{}, fadeL{}, fadeR{}, beat{};
    };
    Scratch scratch_;
};

} // namespace nota::customdevice
