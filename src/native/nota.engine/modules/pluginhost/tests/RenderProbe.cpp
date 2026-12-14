// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Deterministic real VST3 fixture for the hosted render pool. Independent instances
// own all DSP state. Expensive, bounded DSP makes missed scheduling measurable;
// a reentrant process call poisons the output instead of silently passing a test.

#include <juce_audio_processors/juce_audio_processors.h>
#include <nota/math/Constants.h>
#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdlib>
#include <cstring>
#include <limits>
#include <thread>

// A binary that blocks while it loads (#979, specs/113): with NOTA_RENDER_PROBE_LOAD_DELAY_MS
// set, loading this module sleeps that long in a static initialiser — where a copy-protection
// wrapper runs — so tests can check the host stays responsive meanwhile.
namespace {
[[maybe_unused]] const bool kLoadDelay = [] {
    if (const char* ms = std::getenv("NOTA_RENDER_PROBE_LOAD_DELAY_MS"); ms != nullptr && *ms != '\0')
        std::this_thread::sleep_for(std::chrono::milliseconds(std::strtol(ms, nullptr, 10)));
    return true;
}();
} // namespace

class RenderProbe final : public juce::AudioProcessor {
  public:
    RenderProbe() : AudioProcessor(probeBuses()) {
        addParameter(work_ = new juce::AudioParameterInt({"work", 1}, "Work", 0, 4096, 0));
        addParameter(gain_ = new juce::AudioParameterFloat({"gain", 1}, "Gain", 0.0f, 1.0f, 0.5f));
        addParameter(partitionSensitive_ = new juce::AudioParameterBool({"partition", 1}, "Partition signal", false));
        addParameter(offlineSignal_ = new juce::AudioParameterBool({"offline", 1}, "Offline signal", false));
    }
    const juce::String getName() const override { return "Nota Render Probe"; }
    void prepareToPlay(double rate, int) override {
        rate_ = rate;
        phase_ = 0;
        bendSignal_ = 0.0f;
        state_ = 0.1;
        notes_.fill(false);
    }
    void releaseResources() override {}
    bool acceptsMidi() const override { return true; }
    bool producesMidi() const override { return false; }
    bool isMidiEffect() const override { return false; }
    double getTailLengthSeconds() const override { return 0; }
    bool hasEditor() const override { return false; }
    juce::AudioProcessorEditor* createEditor() override { return nullptr; }
    int getNumPrograms() override { return 1; }
    int getCurrentProgram() override { return 0; }
    void setCurrentProgram(int) override {}
    const juce::String getProgramName(int) override { return {}; }
    void changeProgramName(int, const juce::String&) override {}
    void getStateInformation(juce::MemoryBlock& out) override {
        const float values[]{
            float(work_->get()), gain_->get(), float(partitionSensitive_->get()), float(offlineSignal_->get())};
        out.replaceAll(values, sizeof values);
    }
    void setStateInformation(const void* data, int size) override {
        if (size != 2 * sizeof(float) && size != 3 * sizeof(float) && size != 4 * sizeof(float)) return;
        float values[4]{};
        std::memcpy(values, data, static_cast<size_t>(size));
        *offlineSignal_ = values[3] > 0.5f;
        *partitionSensitive_ = values[2] > 0.5f;
        *work_ = juce::roundToInt(values[0]);
        *gain_ = values[1];
    }
    void processBlock(juce::AudioBuffer<float>& buffer, juce::MidiBuffer& midi) override {
        if (processing_.test_and_set(std::memory_order_acquire)) {
            for (int c = 0; c < buffer.getNumChannels(); ++c)
                juce::FloatVectorOperations::fill(
                    buffer.getWritePointer(c), std::numeric_limits<float>::quiet_NaN(), buffer.getNumSamples());
            return;
        }
        const int work = work_->get();
        const float gain = gain_->get();
        // Encode the call length in audible PCM so a host that forwards arbitrary
        // external partitions cannot pass merely because the default DSP streams.
        const float callSignal =
            partitionSensitive_->get() ? static_cast<float>(buffer.getNumSamples()) / 65536.0f : 0.0f;
        // Encode host offline-processing mode (VST3 kOffline / AU kAudioUnitProperty_OfflineRender)
        // in audible PCM when enabled, so export/freeze tests can verify the real plug-in ABI.
        const float offlineOffset = (offlineSignal_->get() && isNonRealtime()) ? 0.25f : 0.0f;
        auto event = midi.cbegin();
        for (int i = 0; i < buffer.getNumSamples(); ++i) {
            while (event != midi.cend() && (*event).samplePosition <= i) {
                const auto msg = (*event).getMessage();
                // Encode the first MPE member's pitch in the output for live edit tests.
                if (msg.isPitchWheel() && msg.getChannel() == 2)
                    bendSignal_ = static_cast<float>(msg.getPitchWheelValue() - 8192) / 32768.0f;
                if (msg.isNoteOn()) {
                    notes_[static_cast<size_t>(msg.getNoteNumber())] = true;
                    pitch_ = msg.getNoteNumber();
                }
                if (msg.isNoteOff()) notes_[static_cast<size_t>(msg.getNoteNumber())] = false;
                if (msg.isAllNotesOff() || msg.isAllSoundOff()) notes_.fill(false);
                ++event;
            }
            for (int k = 0; k < work; ++k) state_ = std::sin(state_ + 0.01);
            const bool sounding = std::any_of(notes_.begin(), notes_.end(), [](bool n) { return n; });
            const float tone = sounding ? static_cast<float>(0.04 * std::sin(phase_)) : 0.0f;
            if (sounding) {
                phase_ += nota::math::tau<double> * juce::MidiMessage::getMidiNoteInHertz(pitch_) / rate_;
                if (phase_ >= nota::math::tau<double>) phase_ -= nota::math::tau<double>;
            }
            const float side = buffer.getNumChannels() > 2 ? buffer.getReadPointer(2)[i] * 0.1f : 0.0f;
            for (int c = 0; c < std::min(2, buffer.getNumChannels()); ++c) {
                buffer.getWritePointer(c)[i] = buffer.getReadPointer(c)[i] * gain + tone * gain + side +
                                               (sounding ? bendSignal_ : 0.0f) + static_cast<float>(state_ * 1e-9) +
                                               callSignal + offlineOffset;
            }
        }
        for (int c = 2; c < buffer.getNumChannels(); ++c) {
            juce::FloatVectorOperations::fill(buffer.getWritePointer(c), 0.125f, buffer.getNumSamples());
        }
        processing_.clear(std::memory_order_release);
    }

  private:
    static BusesProperties probeBuses() {
        auto buses = BusesProperties()
                         .withInput("Input", juce::AudioChannelSet::stereo(), true)
                         .withInput("Sidechain", juce::AudioChannelSet::stereo(), false)
                         .withOutput("Output", juce::AudioChannelSet::stereo(), true);
        for (int i = 1; i < 28; ++i) {
            buses = buses.withOutput("Aux " + juce::String(i), juce::AudioChannelSet::stereo(), true);
        }
        return buses;
    }
    juce::AudioParameterInt* work_ = nullptr;
    juce::AudioParameterFloat* gain_ = nullptr;
    std::atomic_flag processing_ = ATOMIC_FLAG_INIT;
    std::array<bool, 128> notes_{};
    double rate_ = 48000;
    double phase_ = 0;
    double state_ = 0.1;
    int pitch_ = 60;
    float bendSignal_ = 0.0f;
    juce::AudioParameterBool* partitionSensitive_ = nullptr;
    juce::AudioParameterBool* offlineSignal_ = nullptr;
};

juce::AudioProcessor* JUCE_CALLTYPE createPluginFilter() {
    return new RenderProbe();
}
