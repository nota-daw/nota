// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CustomMidiEffect — the built-in MIDI effect that runs a user's DSP script (specs/127 step 5,
// US6). The program handover, parameters, state and faults are CustomDeviceCore's. Per block
// the program's onTick runs once, then onNote / onNoteOff for each incoming note in order;
// every send() is a note at a sample position, now or in a later block (a preallocated queue;
// what does not fit is counted and dropped). With no onNote a note passes through; with no
// onNoteOff each note-on onNote sent is released when its input note ends, keeping its delay
// (a note-on that could not be tracked for that is dropped and counted, never left hanging).
// Every note the device started is tracked, so a new program, a bypass, a stop or a fault
// releases them: nothing hangs (FR-023).

#pragma once

#include "devices/CustomDeviceCore.h"
#include "nota/dsp/MidiDevice.h"
#include "vm/Interpreter.h"

#include <array>
#include <atomic>
#include <memory>

namespace nota::customdevice {

/// The engine's MidiEffectKind::Custom; Registration.cpp checks the two agree.
inline constexpr int32_t kCustomMidiEffectKind = 7;

class CustomMidiEffect final : public dsp::MidiDevice, public CustomDeviceCore {
  public:
    CustomMidiEffect() = default;
    ~CustomMidiEffect() override;
    CustomMidiEffect(const CustomMidiEffect&) = delete;
    CustomMidiEffect& operator=(const CustomMidiEffect&) = delete;

    // dsp::MidiDevice
    void setSampleRate(double sr, int32_t maxBlock) override { setRate(sr); }
    void process(const dsp::MidiEv* in, int nIn, dsp::MidiEv* out, int& nOut, int maxOut, int32_t frames,
        double beatStart, double spb, bool playing) override;
    void reset() override { releaseRequested_.store(true, std::memory_order_release); }
    bool isIdle() const override { return idle_.load(std::memory_order_relaxed); }
    int32_t midiKind() const override { return kCustomMidiEffectKind; }
    const char* displayName() const override { return "Custom"; }
    int32_t paramCount() const override { return slotCount(); }
    const char* paramName(int32_t index) const override { return slotName(index); }
    float paramMin(int32_t) const override { return 0.0f; }
    float paramMax(int32_t) const override { return 1.0f; }
    float getParam(int32_t index) const override { return slotValue(index); }
    void setParam(int32_t index, float value) override { setSlotValue(index, value); }
    std::shared_ptr<dsp::MidiDevice> clone() const override;
    std::vector<uint8_t> getState() const override { return saveState(); }
    void setState(const uint8_t* data, int32_t size) override { restoreState(data, size); }
    int32_t programKind() const noexcept override { return 1; }

    /// Notes sent that did not fit the queue or the block's output, since the device was made.
    int32_t dropped() const noexcept { return dropped_.load(std::memory_order_relaxed); }

  private:
    static constexpr int32_t kQueue = 512;    // notes waiting for a later block
    static constexpr int32_t kPerInput = 16;  // notes one input note's onNote may start
    static constexpr int32_t kInputs = 128;   // input notes held at once, with no onNoteOff
    static constexpr int32_t kSounding = 512; // notes this device has started and not yet ended

    struct Queued {
        int64_t at = 0; // absolute sample
        dsp::MidiEv ev{};
    };
    struct Started { // a note an input note's onNote started, released with it
        int32_t pitch = 0;
        int64_t delay = 0;
        dsp::NoteRoute route{};
    };
    struct Input { // one held input note (with no onNoteOff): the notes its onNote started
        uint32_t seq = 0;
        int32_t pitch = 0;
        dsp::NoteRoute route{};
        uint8_t n = 0;
        std::array<Started, kPerInput> started{};
    };
    struct Sounding { // a note-on that reached the output and has had no note-off yet
        int32_t pitch = 0;
        dsp::NoteRoute route{};
    };

    // Audio thread.
    void adoptPending() noexcept;
    static void onSend(void* self, const double* record) noexcept;
    bool emit(int64_t at, const dsp::MidiEv& ev) noexcept;
    void orphan(const dsp::MidiEv& on) noexcept;
    bool takeOrphan(const dsp::MidiEv& off) noexcept;
    bool deliver(const dsp::MidiEv& e) noexcept;
    bool releaseInstead(const dsp::MidiEv& off) noexcept;
    void releaseAll() noexcept;
    static int32_t findSounding(const Sounding* notes, int32_t n, const dsp::MidiEv& off) noexcept;
    void settle(dsp::MidiEv* out, int& nOut, int maxOut) noexcept;
    void passThrough(const dsp::MidiEv* in, int nIn) noexcept;
    bool runNote(const dsp::MidiEv& e, Frame& f, int64_t& budget, int32_t& faultAt) noexcept;
    Input* openInput(const dsp::MidiEv& e) noexcept;
    void closeInput(const dsp::MidiEv& e) noexcept;

    LoadedProgram* current_ = nullptr; // audio thread
    int64_t clock_ = 0;                // the block's first sample
    int32_t frames_ = 0;
    double beat_ = 0.0, beatsPerSample_ = 0.0;

    // This block's output, then put in time order into the caller's buffer.
    std::array<dsp::MidiEv, 1024> outBuf_{};
    int32_t outN_ = 0;
    std::array<Queued, kQueue> queue_{};
    int32_t queued_ = 0;

    // Per output pitch: note-ons sent (now or queued) minus note-offs. A note-off needs one.
    std::array<uint16_t, 128> sent_{};
    // The notes sounding at the output, each with the routing to release it by. Only what
    // reached the output counts, so a release still in the queue does not hide its note.
    std::array<Sounding, kSounding> sounding_{};
    int32_t soundingN_ = 0;
    // While a block is made, sounding_ follows the events as they are sent; at its end it is
    // made again from the block's start, in the order the output plays them (settle()).
    std::array<Sounding, kSounding> blockStart_{};
    int32_t blockStartN_ = 0;
    // Note-offs the caller's buffer had no room for: they end their notes first next block.
    std::array<dsp::MidiEv, kSounding> carry_{};
    int32_t carryN_ = 0;
    // Note-ons accepted, then dropped on the way out (a full block for a queued note, no room
    // in the caller's buffer): their note-offs end nothing, never another note of their pitch.
    std::array<Sounding, kSounding> orphans_{};
    int32_t orphansN_ = 0;
    // Held input notes, each tracked by pitch and routing so overlapping notes keep apart.
    std::array<Input, kInputs> inputs_{};
    int32_t inputsN_ = 0;
    // Per pitch: held input notes that did not fit inputs_ (their notes were dropped). Their
    // note-offs are matched here, so they never release another input's notes.
    std::array<uint16_t, 128> untracked_{};
    uint32_t inputSeq_ = 0;
    // The input note the current call handles (its route and start), for send().
    const dsp::MidiEv* source_ = nullptr;
    Input* recordInto_ = nullptr; // sends from onNote are remembered here (no onNoteOff)
    bool recording_ = false;
    bool wasRunning_ = false;

    std::atomic<bool> releaseRequested_{false};
    std::atomic<bool> idle_{true};
    std::atomic<int32_t> dropped_{0};
};

} // namespace nota::customdevice
