// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the engine and an ARA 2 plug-in tell each other about a track's audio clips (specs/155).
// No ARA or JUCE types here: the document itself lives in modules/pluginhost.

#pragma once

#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::dsp {

/// Audio a plug-in may read, from any of its own threads, for as long as it holds it.
class AraAudio {
  public:
    virtual ~AraAudio() = default;
    AraAudio() = default;
    AraAudio(const AraAudio&) = delete;
    AraAudio& operator=(const AraAudio&) = delete;

    /// The same recording has the same id in every session, wherever its file is.
    [[nodiscard]] virtual const std::string& id() const = 0;
    [[nodiscard]] virtual const std::string& name() const = 0;
    [[nodiscard]] virtual int32_t channels() const noexcept = 0;
    [[nodiscard]] virtual int64_t frames() const noexcept = 0;
    [[nodiscard]] virtual double sampleRate() const noexcept = 0;
    /// Silence outside the recording. False when it couldn't be read.
    virtual bool read(int64_t start, int64_t count, float* const* out, int32_t channels) const noexcept = 0;
};

enum class AraClipState : int32_t {
    AsRecorded = 0, // the plug-in doesn't play it
    Analysing = 1,  // it will, once it knows the audio
    Playing = 2,
    Failed = 3, // it couldn't read the audio
};

/// One edited version of one recording. A clip and the parts split off it share it, and every
/// graph snapshot that holds them. The state is written on the message thread and read anywhere.
struct AraVersion {
    AraVersion(int32_t versionId, uint64_t playerId, std::shared_ptr<const AraAudio> source)
        : id(versionId), owner(playerId), audio(std::move(source)) {}

    const int32_t id;     // saved in the project
    const uint64_t owner; // the player it belongs to, 0 = read from a project, no player yet
    const std::shared_ptr<const AraAudio> audio;
    std::shared_ptr<AraVersion> startsFrom; // whose edits a copy begins with; cleared when it has them
    std::atomic<AraClipState> state{AraClipState::AsRecorded};
    std::atomic<float> progress{0.0f};
};

/// Which part of a version plays, and when. Times are in seconds.
struct AraRegion {
    std::shared_ptr<AraVersion> version;
    std::string name;
    double sourceStart = 0.0, sourceLength = 0.0;
    double songStart = 0.0, songLength = 0.0;
    bool operator==(const AraRegion&) const = default;
};

struct AraTempoPoint {
    double seconds = 0.0, quarter = 0.0;
    bool operator==(const AraTempoPoint&) const = default;
};
struct AraMeter {
    int32_t numerator = 4, denominator = 4;
    double quarter = 0.0;
    bool operator==(const AraMeter&) const = default;
};

/// Everything the plug-in knows about the track.
struct AraArrangement {
    std::vector<AraRegion> regions;
    /// Copies that don't have the edits they begin with yet. One needs them without a region too: a
    /// clip that is turned off is saved with its edits.
    std::vector<std::shared_ptr<AraVersion>> copies;
    std::vector<AraTempoPoint> tempo; // two or more
    std::vector<AraMeter> meter;      // one or more
    std::string trackName;
    bool operator==(const AraArrangement&) const = default;
};

struct AraNote {
    double startSeconds = 0.0, lengthSeconds = 0.0; // song time
    int32_t pitch = 60;
    float velocity = 0.8f;
    bool cutAtStart = false, cutAtEnd = false; // it goes on past the times that were asked for
};

/// What the plug-in's own transport buttons ask for.
struct AraTransportRequest {
    enum class Kind : int32_t { None = 0, Start = 1, Stop = 2, Seek = 3 };
    Kind kind = Kind::None;
    double seconds = 0.0;
};

/// A device that has an ARA document. Message thread unless noted.
class IAraPlayer {
  public:
    virtual ~IAraPlayer() = default;

    [[nodiscard]] virtual uint64_t playerId() const noexcept = 0;
    /// Another one each time the plug-in was loaded: the document then starts empty.
    [[nodiscard]] virtual uint64_t documentId() const noexcept = 0;
    /// False for a plug-in that knows the clips but still processes the track's own sound.
    [[nodiscard]] virtual bool playsClips() const noexcept = 0;
    [[nodiscard]] virtual bool canStretch() const noexcept = 0;
    [[nodiscard]] virtual bool sharesNotes() const noexcept = 0;

    /// The version with this id and recording that the document has, if any.
    [[nodiscard]] virtual std::shared_ptr<AraVersion> findVersion(int32_t id, const AraAudio& audio) const = 0;
    /// Whether edits for this id were loaded and wait for a clip to claim them.
    [[nodiscard]] virtual bool hasStoredEdits(int32_t id) const = 0;

    /// Whether the plug-in failed to store its edits when the device's state was last asked for.
    [[nodiscard]] virtual bool editsUnsaved() const noexcept = 0;

    /// Lets version `id`, once a clip brings it, begin with the edits another track's plug-in has.
    virtual void adoptEdits(int32_t id, IAraPlayer& from, const AraVersion& version) = 0;

    virtual void arrange(const AraArrangement& arrangement) = 0;
    /// Takes in what the plug-in reported since the last call. True when a clip's state changed.
    virtual bool service() = 0;
    [[nodiscard]] virtual int32_t pendingAnalyses() const = 0;
    virtual void showVersion(const AraVersion& version, double songStart, double songEnd) = 0;
    [[nodiscard]] virtual std::vector<AraNote> notes(const AraVersion& version, double songStart, double songEnd) = 0;
    [[nodiscard]] virtual AraTransportRequest takeTransportRequest() = 0;

    /// Audio thread, before the device's process(): the gain of the clips the plug-in plays, as
    /// interleaved stereo for `frames`, for the engine to fill. Null while the plug-in can't
    /// render; every clip then plays as recorded.
    [[nodiscard]] virtual float* beginClipGain(int32_t frames) noexcept = 0;
};

} // namespace nota::dsp
