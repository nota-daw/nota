// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CustomDeviceCore — what every custom device kind shares (specs/127 steps 4–5): the program
// handover, parameters carried over by id, the saved state, trust, faults, the CPU share and
// the taps. The message thread hands a new program over through a one-slot atomic mailbox;
// the audio thread takes it at its next block and hands the old one back through a lock-free
// retire queue, which the message thread empties and frees. Parameters are normalised 0..1
// (automation, macros and presets work as for any built-in). The device kinds (audio effect,
// MIDI effect) run the program; this class never touches the audio they process.

#pragma once

#include "nota/customdevice/CustomDeviceApi.h"
#include "nota/dsp/rt/SpscRingBuffer.h"
#include "program/Program.h"

#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <utility>
#include <vector>

namespace nota::customdevice {

/// True while an OfflineRenderGuard lives.
bool offlineRender() noexcept;

class CustomDeviceCore : public ICustomDevice {
  public:
    CustomDeviceCore();
    ~CustomDeviceCore() override;
    CustomDeviceCore(const CustomDeviceCore&) = delete;
    CustomDeviceCore& operator=(const CustomDeviceCore&) = delete;

    // ICustomDevice
    bool setProgram(ProgramPtr program) override;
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

  protected:
    // Message thread: what the device kinds forward their dsp interface to.
    void setRate(double sr);
    double rate() const noexcept { return sampleRate_.load(std::memory_order_relaxed); }
    const ProgramImage* image() const noexcept { return image_.get(); }
    int32_t slotCount() const;
    const char* slotName(int32_t index) const;
    float slotValue(int32_t index) const;
    void setSlotValue(int32_t index, float value);
    bool slotUsed(int32_t index) const;
    std::vector<uint8_t> saveState() const;
    void restoreState(const uint8_t* data, int32_t size);
    /// Copy what a clone carries (rate, trust, restored state, the program, values) into `copy`.
    void copyInto(CustomDeviceCore& copy) const;
    void drainRetired();

    // Audio thread.
    LoadedProgram* takePending() noexcept { return pending_.exchange(nullptr, std::memory_order_acq_rel); }
    bool hasPending() const noexcept { return pending_.load(std::memory_order_relaxed) != nullptr; }
    void retire(LoadedProgram* p) noexcept;
    bool takeReset() noexcept { return resetRequested_.exchange(false, std::memory_order_acq_rel); }
    bool trusted() const noexcept { return trusted_.load(std::memory_order_relaxed); }
    bool faulted() const noexcept { return fault_.load(std::memory_order_acquire) != 0; }
    /// Clears a fault, returning whether there was one (a new program does not inherit it).
    bool takeFault() noexcept { return fault_.exchange(0, std::memory_order_acq_rel) != 0; }
    void raiseFault(Fault f, int32_t offset, float overrunMs, double atBeat) noexcept;
    bool dropoutCheck() const noexcept { return dropoutCheck_.load(std::memory_order_relaxed); }
    void setLoad(float v) noexcept { load_.store(v, std::memory_order_relaxed); }
    /// Each parameter's display value from its normalised one (the program's targets).
    void updateTargets(const LoadedProgram& p) noexcept;
    static void writeTap(void* self, int32_t tap, float value) noexcept;

    std::array<double, kMaxParams> targets_{}; // audio thread: display units

  private:
    static constexpr int32_t kTapLength = 512;
    struct Tap {
        std::array<float, kTapLength> data{};
        std::atomic<uint32_t> written{0};
    };

    // Program handover: owned raw pointers, freed through ProgramPtr on the message thread.
    std::atomic<LoadedProgram*> pending_{nullptr};
    dsp::SpscRingBuffer<LoadedProgram*, 32> retired_;

    // The program as the message thread knows it (names, ranges, defaults, fingerprint).
    std::shared_ptr<const ProgramImage> image_, previousImage_;
    VerifiedLayout layout_;
    std::array<uint8_t, 32> restoredFingerprint_{};
    bool restoredPending_ = false;                           // restored state names a program not set yet
    std::vector<std::pair<uint32_t, float>> restoredValues_; // id → normalised, waiting for a program

    std::array<std::atomic<float>, kMaxParams> norm_{};

    std::atomic<double> sampleRate_{48000.0};
    std::atomic<bool> trusted_{true};
    std::atomic<bool> dropoutCheck_{true};
    std::atomic<bool> resetRequested_{false};
    std::atomic<int32_t> fault_{0};
    std::atomic<int32_t> faultOffset_{-1};
    std::atomic<float> faultOverrunMs_{0.0f};
    std::atomic<float> load_{0.0f};
    std::atomic<double> faultBeat_{0.0};

    std::array<Tap, kMaxTaps> taps_;
};

/// Free a program the audio thread no longer holds (message thread).
void freeProgram(LoadedProgram* p) noexcept;

} // namespace nota::customdevice
