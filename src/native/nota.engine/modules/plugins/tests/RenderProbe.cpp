// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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
#include <memory>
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

int64_t nowNs() noexcept {
    return std::chrono::duration_cast<std::chrono::nanoseconds>(std::chrono::steady_clock::now().time_since_epoch())
        .count();
}

struct ProbeTelemetry {
    std::atomic<bool> inProcess{false};
    std::atomic<bool> concurrentPrepare{false};
    std::atomic<int> prepareCount{0};
    std::atomic<int> releaseCount{0};
    std::atomic<int64_t> processExitNs{0};
    std::atomic<int64_t> lastPrepareNs{0};
    std::atomic<int64_t> lastReleaseNs{0};
};

class HoldParam final : public juce::AudioParameterInt {
  public:
    explicit HoldParam(std::shared_ptr<ProbeTelemetry> telemetry)
        : juce::AudioParameterInt({"hold", 1}, "Callback hold ms", 0, 5000, 0), telemetry_(std::move(telemetry)) {}

    juce::String getText(float, int maximumLength) const override {
        const int64_t exitNs = telemetry_->processExitNs.load(std::memory_order_acquire);
        const int64_t prepNs = telemetry_->lastPrepareNs.load(std::memory_order_acquire);
        const int64_t relNs = telemetry_->lastReleaseNs.load(std::memory_order_acquire);
        const bool after = exitNs > 0 && prepNs >= exitNs && relNs >= exitNs;
        const juce::String s = juce::String::formatted("in=%d|r=%d|a=%d|p=%d|l=%d",
            telemetry_->inProcess.load(std::memory_order_acquire) ? 1 : 0,
            telemetry_->concurrentPrepare.load(std::memory_order_acquire) ? 1 : 0, after ? 1 : 0,
            telemetry_->prepareCount.load(std::memory_order_acquire),
            telemetry_->releaseCount.load(std::memory_order_acquire));
        return s.substring(0, maximumLength);
    }

  private:
    std::shared_ptr<ProbeTelemetry> telemetry_;
};
} // namespace

class RenderProbe final : public juce::AudioProcessor {
  public:
    RenderProbe() : AudioProcessor(probeBuses()), telemetry_(std::make_shared<ProbeTelemetry>()) {
        addParameter(work_ = new juce::AudioParameterInt({"work", 1}, "Work", 0, 4096, 0));
        addParameter(gain_ = new juce::AudioParameterFloat({"gain", 1}, "Gain", 0.0f, 1.0f, 0.5f));
        addParameter(partitionSensitive_ = new juce::AudioParameterBool({"partition", 1}, "Partition signal", false));
        addParameter(offlineSignal_ = new juce::AudioParameterBool({"offline", 1}, "Offline signal", false));
        addParameter(holdMs_ = new HoldParam(telemetry_));
        addParameter(blockState_ = new juce::AudioParameterBool({"blockstate", 1}, "State from block", false));
    }
    const juce::String getName() const override { return "Nota Render Probe"; }
    void prepareToPlay(double rate, int) override {
        if (telemetry_->inProcess.load(std::memory_order_acquire))
            telemetry_->concurrentPrepare.store(true, std::memory_order_release);
        telemetry_->lastPrepareNs.store(nowNs(), std::memory_order_release);
        telemetry_->prepareCount.fetch_add(1, std::memory_order_release);
        rate_ = rate;
        phase_ = 0;
        bendSignal_ = 0.0f;
        state_ = 0.1;
        notes_.fill(false);
    }
    void releaseResources() override {
        if (telemetry_->inProcess.load(std::memory_order_acquire))
            telemetry_->concurrentPrepare.store(true, std::memory_order_release);
        telemetry_->lastReleaseNs.store(nowNs(), std::memory_order_release);
        telemetry_->releaseCount.fetch_add(1, std::memory_order_release);
    }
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
        // JUCE's processor and controller share one object, so an edit is in the state at once. With
        // "State from block" on, only what a block brought is, as in a plug-in that keeps the two apart.
        const float gain = blockState_->get() ? blockGain_.load(std::memory_order_acquire) : gain_->get();
        const float values[]{float(work_->get()), gain, float(partitionSensitive_->get()), float(offlineSignal_->get()),
            float(holdMs_->get())};
        out.replaceAll(values, sizeof values);
    }
    void setStateInformation(const void* data, int size) override {
        if (size != 2 * sizeof(float) && size != 3 * sizeof(float) && size != 4 * sizeof(float) &&
            size != 5 * sizeof(float))
            return;
        float values[5]{};
        std::memcpy(values, data, static_cast<size_t>(size));
        *holdMs_ = juce::roundToInt(values[4]);
        *offlineSignal_ = values[3] > 0.5f;
        *partitionSensitive_ = values[2] > 0.5f;
        *work_ = juce::roundToInt(values[0]);
        *gain_ = values[1];
        blockGain_.store(values[1], std::memory_order_release);
    }
    void processBlock(juce::AudioBuffer<float>& buffer, juce::MidiBuffer& midi) override {
        if (processing_.test_and_set(std::memory_order_acquire)) {
            for (int c = 0; c < buffer.getNumChannels(); ++c)
                juce::FloatVectorOperations::fill(
                    buffer.getWritePointer(c), std::numeric_limits<float>::quiet_NaN(), buffer.getNumSamples());
            return;
        }
        struct ProcessScope {
            ProbeTelemetry& t;
            explicit ProcessScope(ProbeTelemetry& telemetry) : t(telemetry) {
                t.inProcess.store(true, std::memory_order_seq_cst);
            }
            ~ProcessScope() {
                t.processExitNs.store(nowNs(), std::memory_order_release);
                t.inProcess.store(false, std::memory_order_release);
            }
        } inProcessGuard(*telemetry_);
        const int holdMs = holdMs_->get();
        if (holdMs > 0) std::this_thread::sleep_for(std::chrono::milliseconds(holdMs));
        if (telemetry_->concurrentPrepare.load(std::memory_order_acquire)) {
            for (int c = 0; c < buffer.getNumChannels(); ++c)
                juce::FloatVectorOperations::fill(
                    buffer.getWritePointer(c), std::numeric_limits<float>::quiet_NaN(), buffer.getNumSamples());
            processing_.clear(std::memory_order_release);
            return;
        }
        const int work = work_->get();
        const float gain = gain_->get();
        blockGain_.store(gain, std::memory_order_release);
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
    std::shared_ptr<ProbeTelemetry> telemetry_;
    juce::AudioParameterInt* holdMs_ = nullptr;
    juce::AudioParameterBool* blockState_ = nullptr;
    std::atomic<float> blockGain_{0.5f};
};

juce::AudioProcessor* JUCE_CALLTYPE createPluginFilter() {
    return new RenderProbe();
}
