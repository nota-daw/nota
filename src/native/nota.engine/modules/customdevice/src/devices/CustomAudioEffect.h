// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CustomAudioEffect — the built-in device that runs a user's DSP script (specs/127 step 4,
// research R13/R22). It owns a current program and, while a new one fades in over 10 ms,
// the previous one. The message thread hands over a new program through a one-slot atomic
// mailbox; the audio thread adopts it at the next block and hands the old one back through
// a lock-free retire queue, which the message thread empties and frees. Parameters are
// normalised 0..1 (automation, macros, presets work as for any built-in) and carry over to a
// new program by their stable id. A non-finite sample, a block that took longer than the
// block lasts (a dropout) or an exhausted interpreter budget stops the program: the device
// passes audio through and reports the fault until it is cleared.

#pragma once

#include "nota/customdevice/CustomDeviceApi.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/rt/SpscRingBuffer.h"
#include "program/Program.h"
#include "vm/Interpreter.h"

#include <array>
#include <atomic>
#include <memory>
#include <utility>
#include <vector>

namespace nota::customdevice {

/// The engine's AudioEffectKind::Custom; Registration.cpp checks the two agree.
inline constexpr int32_t kCustomAudioEffectKind = 28;

/// True while an OfflineRenderGuard lives.
bool offlineRender() noexcept;

class CustomAudioEffect final : public dsp::Device, public ICustomDevice {
  public:
    CustomAudioEffect();
    ~CustomAudioEffect() override;
    CustomAudioEffect(const CustomAudioEffect&) = delete;
    CustomAudioEffect& operator=(const CustomAudioEffect&) = delete;

    // dsp::Device
    void setSampleRate(double sr, int32_t maxBlock) override;
    void process(float* buf, int32_t frames) override;
    int32_t latencySamples() const override;
    std::vector<uint8_t> getState() const override;
    void setState(const uint8_t* data, int32_t size) override;
    const char* displayName() const override { return "Custom"; }
    int32_t builtinKind() const override { return kCustomAudioEffectKind; }
    int32_t paramCount() const override;
    const char* paramName(int32_t index) const override;
    float getParam(int32_t index) const override;
    void setParam(int32_t index, float value) override;
    uint32_t paramFlags(int32_t index) const override;
    std::shared_ptr<dsp::Device> clone() const override;
    int32_t scopeRead(float* out, int32_t maxSamples) const override { return tapRead(0, out, maxSamples); }
    void setTransport(double beatStart, double samplesPerBeat, bool playing) override;
    void setTransportInfo(const dsp::TransportInfo& info) override;

    // ICustomDevice
    void setProgram(ProgramPtr program) override;
    Fault fault(double* atBeat, float* overrunMs, int32_t* codeOffset) const override;
    void clearFault() override;
    void setTrusted(bool trusted) override;
    int32_t tapRead(int32_t tapId, float* out, int32_t maxN) const override;
    float load() const override { return load_.load(std::memory_order_relaxed); }
    void fingerprint(uint8_t out[32]) const override;
    void runningFingerprint(uint8_t out[32]) const override;
    float paramDefault(int32_t slot) const override;
    void paramDisplay(int32_t slot, double* value) const override;

    /// For the self-tests: when false, a long block is never a dropout (the default follows
    /// OfflineRenderGuard).
    void setDropoutCheck(bool on) noexcept { dropoutCheck_.store(on, std::memory_order_relaxed); }

  private:
    static constexpr int32_t kTapLength = 512;
    struct Tap {
        std::array<float, kTapLength> data{};
        std::atomic<uint32_t> written{0};
    };

    // Message thread.
    void drainRetired();
    void raiseFault(Fault f, int32_t offset, float overrunMs) noexcept;
    static void writeTap(void* self, int32_t tap, float value) noexcept;

    // Audio thread.
    void adoptPending() noexcept;
    void retire(LoadedProgram* p) noexcept;
    // Run p over one chunk of cf's inputs into outL / outR: a chunk at a time when the program
    // allows it, else sample by sample.
    bool runChunk(LoadedProgram& p, Frame& f, ChunkFrame& cf, double* outL, double* outR, int64_t& budget,
        int32_t& faultAt) noexcept;
    void updateTargets(const LoadedProgram& p) noexcept;
    void smoothParams(LoadedProgram& p) noexcept;

    // Program handover: owned raw pointers, freed through ProgramPtr on the message thread.
    std::atomic<LoadedProgram*> pending_{nullptr};
    dsp::SpscRingBuffer<LoadedProgram*, 32> retired_;
    LoadedProgram* current_ = nullptr; // audio thread
    LoadedProgram* fading_ = nullptr;  // audio thread
    int32_t fadeLeft_ = 0, fadeLength_ = 480;

    // The program as the message thread knows it (names, ranges, defaults, fingerprint).
    std::shared_ptr<const ProgramImage> image_, previousImage_;
    VerifiedLayout layout_;
    std::array<uint8_t, 32> restoredFingerprint_{};
    bool restoredPending_ = false;                           // restored state names a program not set yet
    std::vector<std::pair<uint32_t, float>> restoredValues_; // id → normalised, waiting for a program

    std::array<std::atomic<float>, kMaxParams> norm_{};
    std::array<double, kMaxParams> targets_{}; // audio thread: display units

    std::atomic<double> sampleRate_{48000.0};
    std::atomic<bool> trusted_{true};
    std::atomic<bool> dropoutCheck_{true};
    std::atomic<bool> resetRequested_{false};
    std::atomic<int32_t> fault_{0};
    std::atomic<int32_t> faultOffset_{-1};
    std::atomic<float> faultOverrunMs_{0.0f};
    std::atomic<float> load_{0.0f};
    std::atomic<double> faultBeat_{0.0};

    // Transport (audio thread).
    double beat_ = 0.0, bpm_ = 120.0, beatsPerSample_ = 0.0;
    bool playing_ = false;

    std::array<Tap, kMaxTaps> taps_;

    // One chunk's samples (audio thread).
    struct Scratch {
        std::array<double, kChunk> inL{}, inR{}, zero{}, outL{}, outR{}, fadeL{}, fadeR{}, beat{};
    };
    Scratch scratch_;
};

} // namespace nota::customdevice
