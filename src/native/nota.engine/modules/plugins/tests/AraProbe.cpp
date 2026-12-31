// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// ARA 2 fixture (specs/155). Plays its regions exactly as they are in the recording, stretched ones
// by reading faster or slower, so a test can compare them with the clip Nota plays itself. "Invert"
// edits the version that is selected and is stored in its archive; "Hold" keeps analysis from
// finishing, "Refuse to store" makes it fail to store its edits, "One pitch" gives all its notes the
// same pitch, and "Text field" puts a field in the editors it opens next. An archive that doesn't
// start with its mark is one it can't read. Like Melodyne it can't be left playing without a region:
// after a quarter of a second of that it is silent for good (Melodyne never returns).
// NOTA_ARA_PROBE_EDITOR=640x220 sets the size its editor insists on.

#include <juce_audio_formats/juce_audio_formats.h>
#include <juce_audio_processors/juce_audio_processors.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdlib>
#include <map>
#include <memory>
#include <set>
#include <string>
#include <utility>
#include <vector>

namespace {

constexpr int kLatency = 37;
constexpr const char* kArchiveMark = "nota-ara-probe-1";

struct Version final : juce::ARAAudioModification {
    Version(juce::ARAAudioSource* source, ARA::ARAAudioModificationHostRef ref, const juce::ARAAudioModification* from)
        : ARAAudioModification(source, ref, from) {
        if (from != nullptr) inverted = static_cast<const Version*>(from)->inverted.load();
    }
    std::atomic<bool> inverted{false};
};

struct Note final : ARA::PlugIn::ContentReader {
    std::vector<ARA::ARAContentNote> notes;
    ARA::ARAInt32 getEventCount() noexcept override { return static_cast<ARA::ARAInt32>(notes.size()); }
    const void* getDataForEvent(ARA::ARAInt32 i) noexcept override { return &notes[static_cast<size_t>(i)]; }
};

class Renderer final : public juce::ARAPlaybackRenderer {
  public:
    using ARAPlaybackRenderer::ARAPlaybackRenderer;

    void prepareToPlay(double rate, int, int, juce::AudioProcessor::ProcessingPrecision, AlwaysNonRealtime) override {
        rate_ = rate;
        for (const auto* region : getPlaybackRegions()) {
            auto* source = region->getAudioModification()->getAudioSource();
            if (audio_.count(source) != 0) continue;
            juce::ARAAudioSourceReader reader(source);
            auto& buffer = audio_[source];
            const int frames = static_cast<int>(source->getSampleCount());
            buffer.setSize(2, frames);
            reader.read(&buffer, 0, frames, 0, true, true);
            if (source->getChannelCount() == 1) buffer.copyFrom(1, 0, buffer, 0, 0, frames);
        }
        delay_.setSize(2, kLatency);
        delay_.clear();
        delayAt_ = 0;
    }
    void releaseResources() override { audio_.clear(); }

    bool processBlock(juce::AudioBuffer<float>& out, juce::AudioProcessor::Realtime,
        const juce::AudioPlayHead::PositionInfo& at) noexcept override {
        out.clear();
        idle_ = at.getIsPlaying() && getPlaybackRegions().empty() ? idle_ + out.getNumSamples() : 0;
        if (idle_ > rate_ * 0.25) stuck_ = true;
        if (at.getIsPlaying() && !stuck_) {
            const auto first = static_cast<double>(at.getTimeInSamples().orFallback(0));
            for (const auto* region : getPlaybackRegions()) render(*region, out, first);
        }
        for (int i = 0; i < out.getNumSamples(); ++i) {
            for (int c = 0; c < std::min(2, out.getNumChannels()); ++c) {
                const float now = out.getSample(c, i);
                out.setSample(c, i, delay_.getSample(c, delayAt_));
                delay_.setSample(c, delayAt_, now);
            }
            delayAt_ = (delayAt_ + 1) % kLatency;
        }
        return true;
    }
    using ARAPlaybackRenderer::processBlock;

  private:
    void render(const juce::ARAPlaybackRegion& r, juce::AudioBuffer<float>& out, double first) noexcept {
        const auto* version = r.getAudioModification<Version>();
        const auto found = audio_.find(version->getAudioSource());
        if (found == audio_.end()) return;
        const auto& audio = found->second;
        const double sourceRate = version->getAudioSource()->getSampleRate();
        const double start = r.getStartInPlaybackTime() * rate_;
        const double end = start + r.getDurationInPlaybackTime() * rate_;
        const double speed =
            r.isTimestretchEnabled() ? r.getDurationInAudioModificationTime() / r.getDurationInPlaybackTime() : 1.0;
        const float sign = version->inverted.load(std::memory_order_relaxed) ? -1.0f : 1.0f;
        for (int i = 0; i < out.getNumSamples(); ++i) {
            const double at = first + i;
            if (at < start - 1.0e-6 || at >= end - 1.0e-6) continue;
            const double pos =
                std::max(0.0, (r.getStartInAudioModificationTime() + (at - start) / rate_ * speed) * sourceRate);
            const int a = static_cast<int>(pos + 1.0e-6);
            if (a >= audio.getNumSamples()) continue;
            const int b = std::min(a + 1, audio.getNumSamples() - 1);
            const auto f = static_cast<float>(std::max(0.0, pos - a));
            for (int c = 0; c < std::min(2, out.getNumChannels()); ++c) {
                const float* s = audio.getReadPointer(c);
                out.addSample(c, i, sign * (s[a] + (s[b] - s[a]) * f));
            }
        }
    }

    double rate_ = 48000.0;
    std::map<const juce::ARAAudioSource*, juce::AudioBuffer<float>> audio_;
    juce::AudioBuffer<float> delay_;
    int delayAt_ = 0;
    int idle_ = 0; // frames played without a region
    bool stuck_ = false;
};

class Document final : public juce::ARADocumentControllerSpecialisation {
  public:
    using ARADocumentControllerSpecialisation::ARADocumentControllerSpecialisation;

    std::atomic<bool> refuses{false}; // to store its edits
    std::atomic<bool> onePitch{false};

    void hold(bool on) {
        held_ = on;
        if (on) return;
        for (auto* source : std::exchange(waiting_, {})) finish(source);
    }

    ARA::PlugIn::ContentReader* doCreatePlaybackRegionContentReader(
        ARA::PlugIn::PlaybackRegion* region, ARA::ARAContentType, const ARA::ARAContentTimeRange*) noexcept override {
        // Half a second each, one semitone up from the last, from the start of the recording.
        auto reader = std::make_unique<Note>();
        const double from = region->getStartInAudioModificationTime();
        const double to = from + region->getDurationInAudioModificationTime();
        const double slower = region->getDurationInPlaybackTime() / region->getDurationInAudioModificationTime();
        for (int n = 0; n * 0.5 < to; ++n) {
            if ((n + 1) * 0.5 <= from) continue;
            ARA::ARAContentNote note{};
            note.pitchNumber = onePitch ? 60 : 60 + n;
            note.frequency = 440.0f * std::pow(2.0f, static_cast<float>(n - 9) / 12.0f);
            note.volume = 0.5f;
            note.startPosition = region->getStartInPlaybackTime() + (n * 0.5 - from) * slower;
            note.noteDuration = note.signalDuration = 0.5 * slower;
            reader->notes.push_back(note);
        }
        return reader.release();
    }
    bool doIsPlaybackRegionContentAvailable(
        const ARA::PlugIn::PlaybackRegion*, ARA::ARAContentType type) noexcept override {
        return type == ARA::kARAContentTypeNotes;
    }
    ARA::ARAContentGrade doGetPlaybackRegionContentGrade(
        const ARA::PlugIn::PlaybackRegion*, ARA::ARAContentType) noexcept override {
        return ARA::kARAContentGradeDetected;
    }
    bool doIsAudioSourceContentAnalysisIncomplete(
        const ARA::PlugIn::AudioSource* source, ARA::ARAContentType) noexcept override {
        return std::find(waiting_.begin(), waiting_.end(), source) != waiting_.end();
    }
    void doRequestAudioSourceContentAnalysis(
        ARA::PlugIn::AudioSource* source, std::vector<ARA::ARAContentType> const&) noexcept override {
        getDocumentController()->notifyAudioSourceAnalysisProgressStarted(source);
        getDocumentController()->notifyAudioSourceAnalysisProgressUpdated(source, 0.25f);
        if (held_) waiting_.push_back(source);
        else
            finish(source);
    }

    juce::ARAAudioModification* doCreateAudioModification(juce::ARAAudioSource* source,
        ARA::ARAAudioModificationHostRef ref, const juce::ARAAudioModification* from) noexcept override {
        return new Version(source, ref, from);
    }
    juce::ARAPlaybackRenderer* doCreatePlaybackRenderer() noexcept override {
        return new Renderer(getDocumentController());
    }

    bool doRestoreObjectsFromStream(
        juce::ARAInputStream& in, const juce::ARARestoreObjectsFilter* filter) noexcept override {
        if (in.readString() != kArchiveMark) return false;
        const auto count = in.readInt64();
        for (juce::int64 i = 0; i < count && !in.failed(); ++i) {
            const auto id = in.readString();
            const bool inverted = in.readBool();
            if (auto* v = filter->getAudioModificationToRestoreStateWithID<Version>(id.toRawUTF8()))
                v->inverted = inverted;
        }
        return !in.failed();
    }
    bool doStoreObjectsToStream(
        juce::ARAOutputStream& out, const juce::ARAStoreObjectsFilter* filter) noexcept override {
        if (refuses) return false;
        const auto& versions = filter->getAudioModificationsToStore<Version>();
        out.writeString(kArchiveMark);
        out.writeInt64(static_cast<juce::int64>(versions.size()));
        for (const auto* v : versions) {
            out.writeString(v->getPersistentID());
            out.writeBool(v->inverted);
        }
        return true;
    }

  private:
    void finish(ARA::PlugIn::AudioSource* source) {
        getDocumentController()->notifyAudioSourceAnalysisProgressCompleted(source);
    }
    bool held_ = false;
    std::vector<ARA::PlugIn::AudioSource*> waiting_;
};

class Processor;

class Editor final : public juce::AudioProcessorEditor, private juce::AudioProcessorEditorARAExtension {
  public:
    Editor(juce::AudioProcessor& p, bool withField) : AudioProcessorEditor(p), AudioProcessorEditorARAExtension(&p) {
        if (withField) {
            field_.setBounds(12, 40, 160, 24);
            addAndMakeVisible(field_);
        }
        int w = 640, h = 220;
        if (const char* size = std::getenv("NOTA_ARA_PROBE_EDITOR"); size != nullptr)
            std::sscanf(size, "%dx%d", &w, &h);
        setResizable(true, false);
        setResizeLimits(w, h, 4000, 3000);
        setSize(w, h);
    }
    juce::AudioProcessorEditorARAExtension* getARAClientExtensions() override { return this; }
    void paint(juce::Graphics& g) override {
        g.fillAll(juce::Colour(0xff26343c));
        g.setColour(juce::Colour(0xff5fb0a8));
        for (int i = 0; i < 9; ++i)
            g.fillRoundedRectangle(static_cast<float>(24 + i * getWidth() / 10),
                static_cast<float>(getHeight()) * (0.35f + 0.25f * std::sin(static_cast<float>(i) * 1.3f)),
                static_cast<float>(getWidth()) / 13.0f, 14.0f, 4.0f);
        g.setColour(juce::Colours::white);
        g.drawText("Nota ARA Probe", getLocalBounds().reduced(12), juce::Justification::topLeft);
    }

  private:
    juce::TextEditor field_;
};

class Processor final : public juce::AudioProcessor,
                        private juce::AudioProcessorARAExtension,
                        private juce::AudioProcessorParameter::Listener {
  public:
    Processor()
        : AudioProcessor(BusesProperties()
                  .withInput("Input", juce::AudioChannelSet::stereo())
                  .withOutput("Output", juce::AudioChannelSet::stereo())) {
        addParameter(invert_ = new juce::AudioParameterBool({"invert", 1}, "Invert", false));
        addParameter(hold_ = new juce::AudioParameterBool({"hold", 1}, "Hold", false));
        addParameter(refuse_ = new juce::AudioParameterBool({"refuse", 1}, "Refuse to store", false));
        addParameter(field_ = new juce::AudioParameterBool({"field", 1}, "Text field", false));
        addParameter(onePitch_ = new juce::AudioParameterBool({"onepitch", 1}, "One pitch", false));
        onePitch_->addListener(this);
        refuse_->addListener(this);
        invert_->addListener(this);
        hold_->addListener(this);
        setLatencySamples(kLatency);
    }
    juce::AudioProcessorARAExtension* getARAClientExtensions() override { return this; }
    void prepareToPlay(double rate, int block) override {
        setLatencySamples(kLatency);
        prepareToPlayForARA(rate, block, getMainBusNumOutputChannels(), getProcessingPrecision());
    }
    void releaseResources() override { releaseResourcesForARA(); }
    bool isBusesLayoutSupported(const BusesLayout& l) const override {
        return l.getMainOutputChannelSet() == juce::AudioChannelSet::stereo() &&
               l.getMainInputChannelSet() == juce::AudioChannelSet::stereo();
    }
    void processBlock(juce::AudioBuffer<float>& buffer, juce::MidiBuffer&) override {
        processBlockForARA(buffer, isRealtime(), getPlayHead());
    }
    using AudioProcessor::processBlock;
    const juce::String getName() const override { return "Nota ARA Probe"; }
    bool acceptsMidi() const override { return false; }
    bool producesMidi() const override { return false; }
    double getTailLengthSeconds() const override { return 0.0; }
    int getNumPrograms() override { return 1; }
    int getCurrentProgram() override { return 0; }
    void setCurrentProgram(int) override {}
    const juce::String getProgramName(int) override { return {}; }
    void changeProgramName(int, const juce::String&) override {}
    void getStateInformation(juce::MemoryBlock& out) override { out.append(field_->get() ? "probe1" : "probe0", 6); }
    void setStateInformation(const void* data, int size) override {
        if (size == 6) *field_ = static_cast<const char*>(data)[5] == '1';
    }
    bool hasEditor() const override { return true; }
    juce::AudioProcessorEditor* createEditor() override { return new Editor(*this, field_->get()); }

  private:
    void parameterValueChanged(int index, float value) override {
        auto* view = getEditorView();
        if (view == nullptr) return;
        auto* document = juce::ARADocumentControllerSpecialisation::getSpecialisedDocumentController<Document>(
            view->getDocumentController());
        if (index == hold_->getParameterIndex()) return document->hold(value >= 0.5f);
        if (index == refuse_->getParameterIndex()) {
            document->refuses = value >= 0.5f;
            return;
        }
        if (index == onePitch_->getParameterIndex()) {
            document->onePitch = value >= 0.5f;
            return;
        }
        std::set<Version*> versions;
        for (auto* region : view->getViewSelection().getPlaybackRegions())
            versions.insert(static_cast<Version*>(region->getAudioModification()));
        for (auto* v : versions) v->inverted = value >= 0.5f;
    }
    void parameterGestureChanged(int, bool) override {}

    juce::AudioParameterBool* invert_ = nullptr;
    juce::AudioParameterBool* hold_ = nullptr;
    juce::AudioParameterBool* refuse_ = nullptr;
    juce::AudioParameterBool* field_ = nullptr;
    juce::AudioParameterBool* onePitch_ = nullptr;
};

} // namespace

juce::AudioProcessor* JUCE_CALLTYPE createPluginFilter() {
    return new Processor();
}

const ARA::ARAFactory* JUCE_CALLTYPE createARAFactory() {
    return juce::ARADocumentControllerSpecialisation::createARAFactory<Document>();
}
