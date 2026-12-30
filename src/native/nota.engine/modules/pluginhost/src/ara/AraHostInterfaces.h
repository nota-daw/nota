// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

// What an ARA plug-in calls in Nota: reading audio, archives, tempo and meter, analysis progress
// and its transport buttons (specs/155). Included by AraDocument.cpp only.

#include "nota/dsp/AraContracts.h"

#include <juce_audio_processors/juce_audio_processors.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <mutex>
#include <type_traits>
#include <vector>

namespace nota::pluginhost::detail {

template <typename T, typename Ref> struct AraHostRef {
    static Ref hostRef(T* object) noexcept {
        return reinterpret_cast<Ref>(const_cast<std::remove_const_t<T>*>(object));
    }
    static T* of(Ref ref) noexcept { return reinterpret_cast<T*>(ref); }
};

struct AraSourceStatus : AraHostRef<AraSourceStatus, ARA::ARAAudioSourceHostRef> {
    const dsp::AraAudio* audio = nullptr;
    std::atomic<bool> running{false};
    std::atomic<bool> failed{false};
    std::atomic<float> progress{0.0f};
};

/// The plug-in reads from its own threads; every reader has its own buffer.
class AraAudioAccess final : public ARA::Host::AudioAccessControllerInterface {
  public:
    struct Reader : AraHostRef<Reader, ARA::ARAAudioReaderHostRef> {
        AraSourceStatus* source = nullptr;
        bool doubles = false;
        std::vector<float> scratch;
    };

    ARA::ARAAudioReaderHostRef createAudioReaderForSource(
        ARA::ARAAudioSourceHostRef source, bool use64BitSamples) noexcept override {
        auto reader = std::make_unique<Reader>();
        reader->source = AraSourceStatus::of(source);
        reader->doubles = use64BitSamples;
        return Reader::hostRef(reader.release());
    }

    bool readAudioSamples(ARA::ARAAudioReaderHostRef ref, ARA::ARASamplePosition position, ARA::ARASampleCount count,
        void* const buffers[]) noexcept override {
        auto& reader = *Reader::of(ref);
        const int32_t channels = reader.source->audio->channels();
        std::array<float*, 2> out{};
        const int32_t used = std::min<int32_t>(channels, static_cast<int32_t>(out.size()));
        bool ok = true;
        if (!reader.doubles) {
            for (int32_t c = 0; c < used; ++c) out[static_cast<size_t>(c)] = static_cast<float*>(buffers[c]);
            ok = reader.source->audio->read(position, count, out.data(), used);
        } else {
            const auto n = static_cast<size_t>(count);
            reader.scratch.resize(n * out.size());
            for (size_t c = 0; c < out.size(); ++c) out[c] = reader.scratch.data() + c * n;
            ok = reader.source->audio->read(position, count, out.data(), used);
            for (int32_t c = 0; c < used; ++c)
                std::copy_n(out[static_cast<size_t>(c)], n, static_cast<double*>(buffers[c]));
        }
        if (!ok) reader.source->failed.store(true, std::memory_order_relaxed);
        return ok;
    }

    void destroyAudioReader(ARA::ARAAudioReaderHostRef ref) noexcept override {
        const std::unique_ptr<Reader> reader(Reader::of(ref));
    }
};

struct AraArchiveReader : AraHostRef<const AraArchiveReader, ARA::ARAArchiveReaderHostRef> {
    AraArchiveReader(const std::vector<uint8_t>* b, const char* id) : bytes(b), formatId(id) {}
    const std::vector<uint8_t>* bytes;
    const char* formatId;
};

struct AraArchiveWriter : AraHostRef<AraArchiveWriter, ARA::ARAArchiveWriterHostRef> {
    explicit AraArchiveWriter(std::vector<uint8_t>* b) : bytes(b) {}
    std::vector<uint8_t>* bytes;
};

class AraArchiving final : public ARA::Host::ArchivingControllerInterface {
  public:
    ARA::ARASize getArchiveSize(ARA::ARAArchiveReaderHostRef ref) noexcept override {
        return AraArchiveReader::of(ref)->bytes->size();
    }
    bool readBytesFromArchive(ARA::ARAArchiveReaderHostRef ref, ARA::ARASize position, ARA::ARASize length,
        ARA::ARAByte buffer[]) noexcept override {
        const auto& bytes = *AraArchiveReader::of(ref)->bytes;
        if (position > bytes.size() || length > bytes.size() - position) return false;
        std::copy_n(bytes.data() + position, length, buffer);
        return true;
    }
    bool writeBytesToArchive(ARA::ARAArchiveWriterHostRef ref, ARA::ARASize position, ARA::ARASize length,
        const ARA::ARAByte buffer[]) noexcept override {
        auto& bytes = *AraArchiveWriter::of(ref)->bytes;
        if (bytes.size() < position + length) bytes.resize(position + length);
        std::copy_n(buffer, length, bytes.data() + position);
        return true;
    }
    void notifyDocumentArchivingProgress(float) noexcept override {}
    void notifyDocumentUnarchivingProgress(float) noexcept override {}
    ARA::ARAPersistentID getDocumentArchiveID(ARA::ARAArchiveReaderHostRef ref) noexcept override {
        return AraArchiveReader::of(ref)->formatId;
    }
};

/// The song's tempo and meter. Changed only while the document is edited.
class AraMusicalContent final : public ARA::Host::ContentAccessControllerInterface,
                                public AraHostRef<AraMusicalContent, ARA::ARAMusicalContextHostRef> {
  public:
    std::vector<dsp::AraTempoPoint> tempo{{0.0, 0.0}, {0.5, 1.0}};
    std::vector<dsp::AraMeter> meter{{4, 4, 0.0}};

    bool isMusicalContextContentAvailable(ARA::ARAMusicalContextHostRef, ARA::ARAContentType type) noexcept override {
        return type == ARA::kARAContentTypeTempoEntries || type == ARA::kARAContentTypeBarSignatures;
    }
    ARA::ARAContentGrade getMusicalContextContentGrade(
        ARA::ARAMusicalContextHostRef, ARA::ARAContentType) noexcept override {
        return ARA::kARAContentGradeAdjusted;
    }
    // The whole song is given for any range: a range must include the entries around it anyway.
    ARA::ARAContentReaderHostRef createMusicalContextContentReader(
        ARA::ARAMusicalContextHostRef, ARA::ARAContentType type, const ARA::ARAContentTimeRange*) noexcept override {
        auto reader = std::make_unique<Reader>();
        if (type == ARA::kARAContentTypeTempoEntries)
            for (const auto& t : tempo) reader->tempo.push_back({t.seconds, t.quarter});
        else
            for (const auto& m : meter) reader->meter.push_back({m.numerator, m.denominator, m.quarter});
        return Reader::hostRef(reader.release());
    }
    bool isAudioSourceContentAvailable(ARA::ARAAudioSourceHostRef, ARA::ARAContentType) noexcept override {
        return false;
    }
    ARA::ARAContentGrade getAudioSourceContentGrade(ARA::ARAAudioSourceHostRef, ARA::ARAContentType) noexcept override {
        return ARA::kARAContentGradeInitial;
    }
    ARA::ARAContentReaderHostRef createAudioSourceContentReader(
        ARA::ARAAudioSourceHostRef, ARA::ARAContentType, const ARA::ARAContentTimeRange*) noexcept override {
        return nullptr;
    }
    ARA::ARAInt32 getContentReaderEventCount(ARA::ARAContentReaderHostRef ref) noexcept override {
        const auto& r = *Reader::of(ref);
        return static_cast<ARA::ARAInt32>(r.tempo.empty() ? r.meter.size() : r.tempo.size());
    }
    const void* getContentReaderDataForEvent(ARA::ARAContentReaderHostRef ref, ARA::ARAInt32 index) noexcept override {
        const auto& r = *Reader::of(ref);
        const auto i = static_cast<size_t>(index);
        if (!r.tempo.empty()) return &r.tempo[i];
        return &r.meter[i];
    }
    void destroyContentReader(ARA::ARAContentReaderHostRef ref) noexcept override {
        const std::unique_ptr<Reader> reader(Reader::of(ref));
    }

  private:
    struct Reader : AraHostRef<Reader, ARA::ARAContentReaderHostRef> {
        std::vector<ARA::ARAContentTempoEntry> tempo;
        std::vector<ARA::ARAContentBarSignature> meter;
    };
};

class AraModelUpdates final : public ARA::Host::ModelUpdateControllerInterface {
  public:
    void notifyAudioSourceAnalysisProgress(
        ARA::ARAAudioSourceHostRef ref, ARA::ARAAnalysisProgressState state, float value) noexcept override {
        auto& s = *AraSourceStatus::of(ref);
        s.running.store(state != ARA::kARAAnalysisProgressCompleted, std::memory_order_relaxed);
        s.progress.store(std::clamp(value, 0.0f, 1.0f), std::memory_order_relaxed);
    }
    void notifyAudioSourceContentChanged(
        ARA::ARAAudioSourceHostRef, const ARA::ARAContentTimeRange*, ARA::ContentUpdateScopes) noexcept override {}
    void notifyAudioModificationContentChanged(ARA::ARAAudioModificationHostRef, const ARA::ARAContentTimeRange*,
        ARA::ContentUpdateScopes) noexcept override {}
    void notifyPlaybackRegionContentChanged(
        ARA::ARAPlaybackRegionHostRef, const ARA::ARAContentTimeRange*, ARA::ContentUpdateScopes) noexcept override {}
    void notifyDocumentDataChanged() noexcept override {}
};

/// The last thing the plug-in's transport buttons asked for; the engine takes it on its UI tick.
class AraTransport final : public ARA::Host::PlaybackControllerInterface {
  public:
    using Kind = dsp::AraTransportRequest::Kind;
    void requestStartPlayback() noexcept override { put(Kind::Start, 0.0); }
    void requestStopPlayback() noexcept override { put(Kind::Stop, 0.0); }
    void requestSetPlaybackPosition(ARA::ARATimePosition seconds) noexcept override { put(Kind::Seek, seconds); }
    void requestSetCycleRange(ARA::ARATimePosition, ARA::ARATimeDuration) noexcept override {}
    void requestEnableCycle(bool) noexcept override {}

    dsp::AraTransportRequest take() {
        const std::lock_guard<std::mutex> lock(mutex_);
        if (queue_.empty()) return {};
        const auto first = queue_.front();
        queue_.erase(queue_.begin());
        return first;
    }

  private:
    void put(Kind kind, double seconds) noexcept {
        const std::lock_guard<std::mutex> lock(mutex_);
        if (queue_.size() < 16) queue_.push_back({kind, seconds});
    }
    std::mutex mutex_;
    std::vector<dsp::AraTransportRequest> queue_;
};

} // namespace nota::pluginhost::detail
