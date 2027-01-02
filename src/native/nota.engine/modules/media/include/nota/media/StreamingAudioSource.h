// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/media/AudioSource.h"
#include "nota/media/Export.h"

#include <array>
#include <atomic>
#include <condition_variable>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace nota::media {

class IAudioDecoder;
class StreamingAudioSource;

class NOTA_MEDIA_API StreamingIoScheduler {
  public:
    static std::shared_ptr<StreamingIoScheduler> shared();
    StreamingIoScheduler();
    ~StreamingIoScheduler();

    StreamingIoScheduler(const StreamingIoScheduler&) = delete;
    StreamingIoScheduler& operator=(const StreamingIoScheduler&) = delete;

    void registerSource(const std::shared_ptr<StreamingAudioSource>& src);
    void unregisterSource(const StreamingAudioSource* src);
    void wake() noexcept;

  private:
    struct Entry {
        std::weak_ptr<StreamingAudioSource> weak;
        const StreamingAudioSource* key = nullptr;
    };

    struct State {
        std::mutex mu;
        std::condition_variable cv;
        std::vector<Entry> sources;
        bool stop = false;
        bool dirty = false;
    };

    static void runLoop(std::shared_ptr<State> st);

    std::shared_ptr<State> state_;
    std::thread worker_;
};

class NOTA_MEDIA_API StreamingAudioSource final : public AudioSource,
                                                  public std::enable_shared_from_this<StreamingAudioSource> {
  private:
    struct PrivateTag {
        explicit PrivateTag() = default;
    };

  public:
    explicit StreamingAudioSource(PrivateTag);
    static constexpr int64_t kPageFrames = 8192;
    static constexpr int32_t kNumSets = 8;
    static constexpr int32_t kWays = 4;
    static constexpr int32_t kRingPages = kNumSets * kWays; // 32 slots
    static constexpr int32_t kHeadPages = 2;

    ~StreamingAudioSource() override;

    [[nodiscard]] static std::shared_ptr<StreamingAudioSource> open(const std::string& path,
        std::vector<float>* outPeakTable = nullptr, std::vector<float>* outRmsTable = nullptr,
        const float* seededPeaks = nullptr, int64_t seededPeakCount = 0, std::vector<float>* outPeakTableL = nullptr,
        std::vector<float>* outPeakTableR = nullptr, std::vector<float>* outRmsTableL = nullptr,
        std::vector<float>* outRmsTableR = nullptr);

    [[nodiscard]] static bool probeHeader(
        const std::string& path, int32_t& outChannels, int64_t& outFrames, double& outSampleRate);

    int32_t channels() const noexcept override { return channels_; }
    int64_t frames() const noexcept override { return frames_; }
    double sampleRate() const noexcept override { return sampleRate_; }
    bool isStreaming() const noexcept override { return true; }
    int64_t memoryBytes() const noexcept override;
    const std::string& path() const noexcept override { return path_; }

    float at(int64_t frame, int32_t ch) const noexcept override;
    void readStereo(int64_t frame, float& l, float& r) const noexcept override;
    void readStereoHinted(
        int64_t frame, int32_t& slotHint, bool allowSyncFill, float& l, float& r) const noexcept override;

    void preparePlaybackWindow(
        int64_t minFrame, int64_t maxFrame, bool reverse, bool allowSyncFill) const noexcept override;
    void primeAround(int64_t frame, bool reverse = false) const override;
    std::unique_ptr<IAudioDecoder> openCopyDecoder() const;
    int64_t readFramesAt(int64_t start, float* out, int64_t frames) const;
    int64_t readAllInterleaved(float* out, int64_t capFloats) const override;
    int64_t readMono(int64_t first, int64_t count, float* out) const override;

    StreamRuntimeStats runtimeStats() const noexcept override;
    void setPlaybackActive(bool active) const noexcept override;

    bool servicePrefetchStep();
    bool hasPendingPrefetch() const noexcept;
    bool isPlaybackActive() const noexcept { return playbackActive_.load(std::memory_order_acquire); }

  private:
    struct alignas(64) PageSlot {
        static constexpr uint32_t kWriting = uint32_t{1} << 31;
        mutable std::atomic<uint32_t> access{0};
        std::atomic<int64_t> pageIdx{-1};
        std::atomic<uint64_t> stamp{0};
        std::vector<float> data;

        bool tryRead(int64_t page, std::size_t offset, std::size_t rightOffset, float& l, float& r) const noexcept;
    };

    bool findSlotLockFree(int64_t page, int32_t& slotHint, int64_t inPage, float& l, float& r) const noexcept;
    bool findSlotExactCh(int64_t page, int64_t inPage, int32_t ch, float& outVal) const noexcept;
    bool fillPageLocked(IAudioDecoder& dec, int64_t page, bool isAsync);
    void fillPageSync(int64_t page) const;
    // Hold ioMu_ through the sample copy so another fill cannot evict the page in between.
    bool ensurePageLocked(int64_t page) const;
    PageSlot* claimVictimSlot(int64_t page) noexcept;
    bool isPageResident(int64_t page, bool touch = false) const noexcept;
    void requestPage(int64_t page) const noexcept;

    std::string path_;
    std::array<uint64_t, 2> fileId_{};
    int32_t channels_ = 0;
    int64_t frames_ = 0;
    double sampleRate_ = 0.0;
    int64_t headFrames_ = 0;
    int64_t cacheBytes_ = 0;
    std::vector<float> headSamples_;
    mutable std::vector<PageSlot> slots_;
    // Each cache set has its own bounded mailbox shared by all render workers.
    static constexpr std::size_t kRequestsPerSet = 8;
    mutable std::array<std::atomic<int64_t>, kNumSets * kRequestsPerSet> requests_{};
    std::size_t nextRequest_ = 0; // under ioMu_
    mutable std::atomic<bool> playbackActive_{false};
    mutable std::atomic<bool> needsPrefetch_{false};
    mutable std::atomic<uint64_t> accessStamp_{1};

    mutable std::atomic<int64_t> pagesFaulted_{0};
    mutable std::atomic<int64_t> pagesServedAsync_{0};
    mutable std::atomic<int64_t> pagesServedSync_{0};
    mutable std::atomic<int64_t> rtUnderruns_{0};

    std::shared_ptr<StreamingIoScheduler> scheduler_;
    std::unique_ptr<IAudioDecoder> asyncDec_;
    mutable std::unique_ptr<IAudioDecoder> syncDec_;
    mutable std::vector<float> asyncScratch_;
    mutable std::vector<float> syncScratch_;
    mutable std::mutex ioMu_;
};

} // namespace nota::media
