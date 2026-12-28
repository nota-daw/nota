// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

// AraOps — keeps the clips of a track and the ARA document of its plug-in in step (specs/155):
// which device may have one, which edited version each clip has, and what the plug-in is told.

#include "nota/dsp/AraContracts.h"
#include "nota/engine/ModelTypes.h"

#include <atomic>
#include <cstdint>
#include <functional>
#include <map>
#include <memory>
#include <string>
#include <vector>

namespace nota::dsp {
class Device;
}

namespace nota::detail {

class EngineRuntime;
class Track;
struct AudioClip;
struct Graph;
class MeterMap;
class TempoMap;

/// The device that plays the track's clips now: any thread, on a track that is being rendered or
/// is the message thread's.
dsp::Device* araPlayingDevice(const Track& t) noexcept;

class AraOps {
  public:
    explicit AraOps(EngineRuntime& rt) noexcept : rt_(rt) {}
    AraOps(const AraOps&) = delete;
    AraOps& operator=(const AraOps&) = delete;

    /// A plug-in with a document is or was on a track. Until then nothing here runs. Any thread.
    [[nodiscard]] bool used() const noexcept { return used_.load(std::memory_order_relaxed); }

    // Publication (EngineRuntime::publishRaw). `own` copies a restored graph before it changes.
    void settleLinks(std::shared_ptr<Graph>& g, bool restored, const std::function<void()>& own);
    void arrange(const Graph& g);

    // UI tick, before and after the plug-in loader's.
    void chooseDevices();
    /// The device that is to have the track's clips. Every other one works on the sound.
    [[nodiscard]] static dsp::Device* chosenDevice(const Track& t) noexcept;
    /// Counts up whenever something the clips show changed.
    int32_t service();
    [[nodiscard]] int32_t revision() const noexcept { return revision_; }

    [[nodiscard]] int32_t deviceIndex(int32_t trackId) const; // -1: none has a document
    [[nodiscard]] engine::AraDeviceInfo deviceInfo(int32_t trackId, int32_t deviceIndex) const;
    [[nodiscard]] engine::AraClipInfo clipInfo(int32_t trackId, int32_t clipIndex) const;
    [[nodiscard]] int32_t pendingClips() const;
    bool showClip(int32_t trackId, int32_t clipIndex);
    [[nodiscard]] std::vector<engine::AraClipNote> clipNotes(int32_t trackId, int32_t clipIndex) const;

    // Project files. Restoring makes no undo step.
    [[nodiscard]] int32_t clipVersion(int32_t trackId, int32_t clipIndex) const;
    [[nodiscard]] int32_t takeVersion(int32_t trackId, int32_t takeId) const;
    bool restoreClipVersion(int32_t trackId, int32_t clipIndex, int32_t version);
    bool restoreTakeVersion(int32_t trackId, int32_t takeId, int32_t version);

  private:
    struct Arranged {
        std::weak_ptr<const Track> track;
        const TempoMap* tempo = nullptr;
        const MeterMap* meter = nullptr;
        double bpm = 0.0;
        int32_t numerator = 0, denominator = 0;
        uint64_t document = 0;
    };
    struct Links;
    Links planLinks(const Track& t, const Track* before, dsp::IAraPlayer& player);
    std::shared_ptr<const dsp::AraAudio> audioFor(const AudioClip& clip);
    std::shared_ptr<dsp::AraVersion> versionFor(
        const AudioClip& clip, std::shared_ptr<const dsp::AraAudio> audio, dsp::IAraPlayer& player);
    dsp::IAraPlayer* playerById(uint64_t id) const;
    void arrangeTrack(const Graph& g, const std::shared_ptr<Track>& t);
    void takeTransportRequests(dsp::IAraPlayer& player);

    EngineRuntime& rt_;
    std::atomic<bool> used_{false};
    int32_t nextVersion_ = 0;
    int32_t revision_ = 0;
    bool latencyChanged_ = false;
    std::vector<std::weak_ptr<const dsp::AraAudio>> audio_;
    std::map<int32_t, Arranged> arranged_; // by track id
};

} // namespace nota::detail
