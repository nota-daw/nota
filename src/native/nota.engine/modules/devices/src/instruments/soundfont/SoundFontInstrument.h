// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFontInstrument — built-in instrument kind 21 (specs/134-soundfont-instruments). Each
// .sf2 file in the user's SoundFont folders is offered as an instrument of its own; all of
// them are this one device, told which file and preset to play by its state blob
// (contracts/state-blob.md). The card's controls are the common built-in set: ADSR that
// sets the envelope (starting from the file's own), volume, pan, transpose and fine tune.
//
// Threads. setState / getState / clone / scopeRead run on the message thread. The file and
// preset reach the audio thread as an immutable Selection published through a
// SnapshotHistory; the bank itself loads on a thread of its own and is read only once ready.

#pragma once

#include "instruments/soundfont/SoundFontBank.h"
#include "instruments/soundfont/SoundFontParams.h"
#include "instruments/soundfont/SoundFontVoice.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/dsp/rt/SnapshotHistory.h"

#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::soundfont {

// What the track plays: a file (by path) and a preset in it. −1 / −1 means the first preset.
struct Selection {
    std::string path;
    int32_t bank = -1, program = -1;
    std::shared_ptr<SoundFontBank> data;
};

class SoundFontInstrument final : public dsp::Instrument {
  public:
    static constexpr int32_t kVoices = 64;     // the voice limit
    static constexpr int32_t kFadePool = 16;   // extra slots stolen voices fade out in
    static constexpr int32_t kTeleFloats = 24; // data-model.md § Telemetry

    SoundFontInstrument();

    int32_t kind() const override { return 21; }
    const char* displayName() const override;

    void setSampleRate(double sr) override;
    void noteOn(int32_t pitch, float velocity) override;
    void noteOff(int32_t pitch) override;
    void allNotesOff() override;
    void noteExpression(int32_t pitch, int32_t dim, float value) override;
    void render(float* out, int32_t frames) override;

    bool hasTail() const override { return true; }
    bool isIdle() const override { return gate_.isSleeping() && !needsIdleRender(); }
    // Also while the envelope waits for the file to load, so the controls take its values unasked.
    bool needsIdleRender() const override {
        return selection_.hasPendingRetire() ||
               (seedPending_.load(std::memory_order_relaxed) && loading_.load(std::memory_order_relaxed));
    }
    void wake() override { gate_.wake(); }
    void setSleepMode(dsp::PluginSleepMode mode) override {
        Instrument::setSleepMode(mode);
        gate_.setSleepMode(mode);
    }
    int32_t activeVoiceCount() const override { return activeVoices_.load(std::memory_order_relaxed); }
    int32_t scopeRead(float* out, int32_t maxN) const override;

    int32_t pluginParamCount() const override { return kNumParams; }
    std::string pluginParamId(int32_t i) const override { return paramId(i); }
    std::string pluginParamName(int32_t i) const override { return paramName(i); }
    float pluginParamDefault(int32_t i) const override { return paramDefault(i); }
    float pluginParamGet(int32_t i) const override {
        return i >= 0 && i < kNumParams ? pn_[i].load(std::memory_order_relaxed) : 0.0f;
    }
    void pluginParamSet(int32_t i, float v) override;
    int32_t pluginParamIndexOfId(const std::string& id) const override { return paramIndexOf(id.c_str()); }

    std::vector<uint8_t> getState() const override;
    void setState(const uint8_t* data, int32_t size) override;
    std::vector<uint8_t> editState() const override { return getState(); }
    void setEditState(const uint8_t* data, int32_t size) override { setState(data, size); }
    std::shared_ptr<Instrument> clone() const override;

    // The file in use (message thread).
    const std::string& sourcePath() const { return path_; }

  private:
    float get(int32_t p) const noexcept { return pn_[p].load(std::memory_order_relaxed); }
    void select(std::string path, int32_t bank, int32_t program);
    SoundFontVoice* freeSlot() noexcept;
    // Picks up a new selection, or its bank finishing loading (audio thread).
    void sync() noexcept;
    // The envelope controls as multipliers on the zones' own envelopes, given the preset's
    // representative zone (the one the controls show).
    EnvAdjust adjust(const EnvSpec& rep) const noexcept;
    // Whether an envelope time control still sits at the file's value, and the time it plays.
    bool atFile(int32_t param, double fileSeconds) const noexcept;
    double effectiveSeconds(int32_t param, double fileSeconds) const noexcept;
    // Hands envelope edits to the notes already playing (audio thread, once per block).
    void followEnvelope() noexcept;
    // Sets the envelope controls to the representative zone's own values (audio thread).
    void seed(const EnvSpec& rep) noexcept;

    std::array<std::atomic<float>, kNumParams> pn_{};
    // The envelope controls are to take the file's values once its preset resolves.
    std::atomic<bool> seedPending_{false};
    std::array<float, 4> lastEnv_{}; // the envelope controls voices last heard (audio thread)
    int32_t lastEnvPreset_ = -1;
    uint64_t presetFromAge_ = 0; // voices older than this started under an earlier preset
    // The selected file is still loading (audio thread writes, needsIdleRender reads).
    std::atomic<bool> loading_{false};
    // Message thread.
    std::string path_, name_;
    int32_t bank_ = -1, program_ = -1;
    std::shared_ptr<SoundFontBank> data_;
    // Audio thread.
    dsp::SnapshotHistory<Selection> selection_;
    const Selection* lastSel_ = nullptr;
    bool lastReady_ = false;
    int32_t preset_ = -1; // index into the bank's presets, resolved once the bank is ready
    std::array<SoundFontVoice, kVoices + kFadePool> voices_{};
    uint64_t age_ = 0;
    double sr_ = 48000.0;
    float bend_ = 0.0f; // −1 … +1, ±2 semitones
    float gl_ = 0.0f, gr_ = 0.0f;
    dsp::SilenceGate gate_{0};
    // Telemetry written by the audio thread, read by scopeRead.
    std::atomic<int32_t> activeVoices_{0};
    std::atomic<int32_t> presetFound_{0};
    std::atomic<int32_t> playingBank_{-1}, playingProgram_{-1};
    mutable std::atomic<float> peak_{0.0f};
    std::atomic<int32_t> voiceStage_{static_cast<int32_t>(SoundFontVoice::Stage::Off)};
    std::atomic<float> voiceProgress_{0.0f};
};

} // namespace nota::soundfont
