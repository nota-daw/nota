// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "ara/AraClipPlayer.h"

#include "ara/AraDocument.h"
#include "hosting/PluginCommon.h"
#include "nota/dsp/AraContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/pluginhost/IHostedPluginInstance.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdlib>
#include <cstddef>
#include <cstdint>
#include <functional>
#include <memory>
#include <thread>
#include <utility>
#include <vector>

namespace nota::pluginhost::detail {

namespace {
uint64_t nextDocumentId() noexcept {
    static std::atomic<uint64_t> last{0};
    return ++last;
}
} // namespace

std::unique_ptr<AraClipPlayer> AraClipPlayer::bind(IHostedPluginInstance& plugin, uint64_t playerId) {
    auto document = AraDocument::bind(plugin);
    if (!document) return nullptr;
    return std::make_unique<AraClipPlayer>(plugin, std::move(document), playerId);
}

AraClipPlayer::AraClipPlayer(IHostedPluginInstance& plugin, std::unique_ptr<AraDocument> document, uint64_t playerId)
    : plugin_(plugin), document_(std::move(document)), id_(playerId), documentId_(nextDocumentId()) {}

void AraClipPlayer::prepared(int32_t maxBlock) {
    channelCount_ = std::clamp(std::max({2, plugin_.totalInputChannelCount(), plugin_.totalOutputChannelCount(),
                                   plugin_.minProcessChannels(kNoAllocChans)}),
        2, kMaxChans);
    for (int32_t c = 0; c < channelCount_; ++c) {
        channels_[static_cast<size_t>(c)].assign(static_cast<size_t>(maxBlock), 0.0f);
        channelPtrs_[static_cast<size_t>(c)] = channels_[static_cast<size_t>(c)].data();
    }
    delay_.assign(kDelayFrames, {});
    delayAt_ = 0;
    latencyChanged();
    gain_.assign(static_cast<size_t>(maxBlock) * 2, 0.0f);
    gainAt_ = gainFrames_ = 0;
    nextSample_ = -1;
}

void AraClipPlayer::latencyChanged() noexcept {
    const auto length = static_cast<size_t>(HostedProcessBuffer::framesPerCall + std::max(0, plugin_.latencySamples()));
    delayLength_.store(std::min(length, kDelayFrames - 1), std::memory_order_relaxed);
}

// With no regions, a plug-in that plays clips is silent whatever it is given.
void AraClipPlayer::probe() {
    constexpr int32_t kBlock = HostedProcessBuffer::framesPerCall;
    const int32_t blocks = std::min(plugin_.latencySamples() / kBlock + 32, 2048);
    dsp::TransportInfo time;
    time.isPlaying = true;
    uint32_t noise = 0x1234567u;
    float peak = 0.0f;
    for (int32_t b = 0; b < blocks; ++b) {
        for (int32_t c = 0; c < channelCount_; ++c)
            for (int32_t i = 0; i < kBlock; ++i) {
                noise = noise * 1664525u + 1013904223u;
                channelPtrs_[static_cast<size_t>(c)][i] =
                    c < 2 ? static_cast<float>(noise >> 16) / 131072.0f - 0.25f : 0.0f;
            }
        plugin_.process(channelPtrs_.data(), channelCount_, kBlock, nullptr, 0, &time);
        for (int32_t c = 0; c < std::min(2, plugin_.mainOutputChannelCount()); ++c)
            for (int32_t i = 0; i < kBlock; ++i)
                peak = std::max(peak, std::fabs(channelPtrs_[static_cast<size_t>(c)][i]));
        advanceTransport(time, kBlock, plugin_.sampleRate());
    }
    playsClips_.store(peak < 1.0e-5f, std::memory_order_release);
}

void AraClipPlayer::unbind() {
    withoutRendering([this] {
        document_->removeRegions();
        hasRegions_.store(false, std::memory_order_relaxed);
    });
    arranged_ = {};
}

bool AraClipPlayer::enter() noexcept {
    inUse_.store(true, std::memory_order_seq_cst);
    if (!closed_.load(std::memory_order_seq_cst)) return true;
    inUse_.store(false, std::memory_order_release);
    return false;
}

void AraClipPlayer::withoutRendering(const std::function<void()>& change) {
    closed_.store(true, std::memory_order_seq_cst);
    while (inUse_.load(std::memory_order_seq_cst)) std::this_thread::yield(); // the block in progress
    plugin_.release();
    change();
    if (prepareAgain) prepareAgain();
    closed_.store(false, std::memory_order_seq_cst);
}

void AraClipPlayer::adoptEdits(int32_t id, dsp::IAraPlayer& from, const dsp::AraVersion& version) {
    if (auto* other = dynamic_cast<AraClipPlayer*>(&from);
        other != nullptr && other->plugin_.identifier() == plugin_.identifier())
        document_->adopt(other->document_->exportVersion(version), id);
}

void AraClipPlayer::arrange(const dsp::AraArrangement& arrangement) {
    if (arrangement == arranged_) return;
    if (document_->changesRegions(arrangement))
        withoutRendering([&] {
            document_->arrange(arrangement);
            hasRegions_.store(!arrangement.regions.empty(), std::memory_order_relaxed);
        });
    else
        document_->arrange(arrangement);
    arranged_ = arrangement;
}

float* AraClipPlayer::beginClipGain(int32_t frames) noexcept {
    gainAt_ = gainFrames_ = 0;
    if (!playsClips() || closed_.load(std::memory_order_acquire) || static_cast<size_t>(frames) * 2 > gain_.size())
        return nullptr;
    gainFrames_ = frames;
    return gain_.data();
}

void AraClipPlayer::process(float* interleaved, int32_t frames, const dsp::TransportInfo& time,
    HostedProcessBuffer& host, bool rendering) noexcept {
    dsp::TransportInfo now = time;
    const int32_t maxBlock = static_cast<int32_t>(gain_.size() / 2);
    const size_t length = delayLength_.load(std::memory_order_relaxed);
    for (int32_t off = 0; off < frames && maxBlock > 0;) {
        const int32_t n = std::min(frames - off, maxBlock);
        float* io = interleaved + static_cast<ptrdiff_t>(off) * 2;
        for (int32_t c = 0; c < channelCount_; ++c) std::fill_n(channelPtrs_[static_cast<size_t>(c)], n, 0.0f);
        if (rendering) {
            // Without a clip the song stands still for it: Melodyne 5.4 never returns from a block after
            // playing about 63,000 frames of nothing.
            dsp::TransportInfo heard = now;
            heard.isPlaying = now.isPlaying && hasRegions_.load(std::memory_order_relaxed);
            // A jump, or a start: what is left of the last block still belongs to the old position.
            const bool jumped = heard.isPlaying != wasPlaying_ ||
                                (heard.isPlaying && std::llabs(heard.timeInSamples - nextSample_) > 1);
            if (jumped) host.flush(plugin_);
            host.process(plugin_, channelPtrs_.data(), channelCount_, n, nullptr, 0, heard);
            wasPlaying_ = heard.isPlaying;
        }
        nextSample_ = now.timeInSamples + (now.isPlaying ? n : 0);

        const float* wetLeft = channelPtrs_[0];
        const float* wetRight = plugin_.mainOutputChannelCount() > 1 ? channelPtrs_[1] : wetLeft;
        // Without clips of its own to play it is heard only while the song stands still: the notes
        // it sounds while they are edited.
        const float idle = now.isPlaying ? 0.0f : 1.0f;
        for (int32_t i = 0; i < n; ++i) {
            DelayFrame in{io[i * 2], io[i * 2 + 1], idle, idle};
            if (gainAt_ < gainFrames_) {
                in.gainLeft = gain_[static_cast<size_t>(gainAt_) * 2];
                in.gainRight = gain_[static_cast<size_t>(gainAt_) * 2 + 1];
                ++gainAt_;
            }
            delay_[delayAt_] = in;
            const DelayFrame out = delay_[(delayAt_ - length) & (kDelayFrames - 1)];
            delayAt_ = (delayAt_ + 1) & (kDelayFrames - 1);
            io[i * 2] = out.left + wetLeft[i] * out.gainLeft;
            io[i * 2 + 1] = out.right + wetRight[i] * out.gainRight;
        }
        off += n;
        if (off < frames) advanceTransport(now, n, plugin_.sampleRate());
    }
}

} // namespace nota::pluginhost::detail
