// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "ara/AraArchive.h"
#include "ara/AraDocument.h"
#include "hosting/PluginCommon.h"
#include "nota/dsp/AraContracts.h"
#include "nota/dsp/rt/TransportInfo.h"

#include <array>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <functional>
#include <memory>
#include <vector>

namespace nota::pluginhost {
class IHostedPluginInstance;
}

namespace nota::pluginhost::detail {

/// Plays a track's clips through a plug-in's ARA document (specs/155, research R4 and R5).
///
/// The renderer ignores its input, so the track's own sound — clips the plug-in doesn't have yet,
/// monitoring, Session clips — goes past it, delayed by as much as the plug-in takes, and the
/// plug-in's output is scaled by the clip gain the engine filled in.
class AraClipPlayer final : public dsp::IAraPlayer {
  public:
    /// Null when the plug-in has no ARA 2. Before anything else is asked of the instance.
    static std::unique_ptr<AraClipPlayer> bind(IHostedPluginInstance& plugin, uint64_t playerId);

    AraClipPlayer(IHostedPluginInstance& plugin, std::unique_ptr<AraDocument> document, uint64_t playerId);

    /// The plug-in is prepared, and no render is running. `maxBlock` is the longest process().
    void prepared(int32_t maxBlock);
    /// The plug-in was prepared again: its latency can differ. Any time.
    void latencyChanged() noexcept;
    /// Finds out whether it plays clips or works on the track's sound. Needs a prepared plug-in.
    void probe();
    /// How the owner prepares the instance again after its regions changed.
    std::function<void()> prepareAgain;

    [[nodiscard]] AraDocument& document() noexcept { return *document_; }
    /// Before the instance is destroyed.
    void unbind();

    // Audio thread. enter() is false while the regions change; the plug-in must not be called then.
    bool enter() noexcept;
    void leave() noexcept { inUse_.store(false, std::memory_order_release); }
    /// Between enter() and leave(), or on its own with `rendering` false.
    void process(float* interleaved, int32_t frames, const dsp::TransportInfo& time, HostedProcessBuffer& host,
        bool rendering) noexcept;

    uint64_t playerId() const noexcept override { return id_; }
    uint64_t documentId() const noexcept override { return documentId_; }
    bool playsClips() const noexcept override { return playsClips_.load(std::memory_order_acquire); }
    bool canStretch() const noexcept override { return document_->canStretch(); }
    bool sharesNotes() const noexcept override { return document_->sharesNotes(); }
    std::shared_ptr<dsp::AraVersion> findVersion(int32_t id, const dsp::AraAudio& audio) const override {
        return document_->findVersion(id, audio);
    }
    bool hasStoredEdits(int32_t id) const override { return document_->hasStoredEdits(id); }
    bool editsUnsaved() const noexcept override { return document_->editsUnsaved(); }
    void adoptEdits(int32_t id, dsp::IAraPlayer& from, const dsp::AraVersion& version) override;
    void arrange(const dsp::AraArrangement& arrangement) override;
    bool service() override { return document_->service(); }
    int32_t pendingAnalyses() const override { return document_->pendingAnalyses(); }
    void showVersion(const dsp::AraVersion& version, double songStart, double songEnd) override {
        document_->show(version, songStart, songEnd);
    }
    std::vector<dsp::AraNote> notes(const dsp::AraVersion& version, double songStart, double songEnd) override {
        return document_->notes(version, songStart, songEnd);
    }
    dsp::AraTransportRequest takeTransportRequest() override { return document_->takeTransportRequest(); }
    float* beginClipGain(int32_t frames) noexcept override;

  private:
    struct DelayFrame {
        float left = 0.0f, right = 0.0f, gainLeft = 0.0f, gainRight = 0.0f;
    };
    void withoutRendering(const std::function<void()>& change);

    IHostedPluginInstance& plugin_;
    std::unique_ptr<AraDocument> document_;
    const uint64_t id_;
    const uint64_t documentId_;
    std::atomic<bool> playsClips_{false};
    dsp::AraArrangement arranged_;

    std::atomic<bool> hasRegions_{false}; // changes only while nothing renders
    std::atomic<bool> closed_{false};
    std::atomic<bool> inUse_{false};

    // Audio thread, sized in prepared().
    std::array<std::vector<float>, kMaxChans> channels_;
    std::array<float*, kMaxChans> channelPtrs_{};
    int32_t channelCount_ = 0;
    // As long as the longest latency it can match; a shorter one reads less far back.
    static constexpr size_t kDelayFrames = size_t{1} << 17;
    std::vector<DelayFrame> delay_;
    size_t delayAt_ = 0;
    std::atomic<size_t> delayLength_{0};
    std::vector<float> gain_;
    int32_t gainAt_ = 0, gainFrames_ = 0;
    int64_t nextSample_ = 0;
    bool wasPlaying_ = false;
};

/// The audio thread's turn with a plug-in that may have a document; always open without one.
class AraTurn {
  public:
    explicit AraTurn(AraClipPlayer* player) noexcept : player_(player), open_(player == nullptr || player->enter()) {}
    ~AraTurn() {
        if (player_ != nullptr && open_) player_->leave();
    }
    AraTurn(const AraTurn&) = delete;
    AraTurn& operator=(const AraTurn&) = delete;
    [[nodiscard]] bool open() const noexcept { return open_; }

  private:
    AraClipPlayer* player_;
    const bool open_;
};

} // namespace nota::pluginhost::detail
