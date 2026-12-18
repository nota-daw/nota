// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionFileSource — concatenative audio file & factory bank resynthesizer with 5 modes, 3 zones & tempo grid sync.

#pragma once

#include "FusionParams.h"
#include "nota/math/Fft.h"

#include <array>
#include <atomic>
#include <complex>
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

namespace nota::devices::fusion {

struct ZoneSpec {
    bool on = true;
    bool mute = false;
    float inPos = 0.0f;
    float inWidth = 0.34f;
    float sliceMin = 0.0f;
    float sliceMax = 0.33f;
};

struct FileSourceControls {
    int32_t bank = 0; // 0 = User file, 1..8 = Built-in factory models
    int32_t mode = ModeLevel;
    int32_t sliceSize = 2; // 0=Min..4=Max, 5=1/16
    float minSlice = 0.0f;
    float maxSlice = 1.0f;
    float inertia = 0.3f;
    float sliceFade = 0.25f;
    bool skipSilence = true;
    float triggerThreshDb = -58.8f;
    int32_t spectralRange = 0;   // 0=Wide, 1=Speech, 2=Full
    float typedBpm = 0.0f;       // 0 = Auto
    int32_t zoneInFeature = 0;   // 0=Level, 1=Peak, 2=Brightness
    int32_t zoneSortFeature = 0; // 0=Level, 1=Peak, 2=Brightness, 3=Time
    std::array<ZoneSpec, 3> zones{};
    double hostBpm = 120.0;
    double hostPpq = 0.0;
    bool hostPlaying = false;
};

struct RawUserAudio {
    std::string name;
    std::string originPath;
    double sampleRate = 44100.0;
    int32_t channels = 2;
    int32_t frames = 0;
    float metadataBpm = 0.0f;
    std::vector<float> samples; // interleaved
    std::vector<uint8_t> cachedStateBlob;
};

struct FileSlice {
    int32_t start = 0;
    int32_t length = 0;
    std::array<float, 5> feature{}; // Level, peak and brightness in each of the three spectral ranges.
    bool silent = false;
};

struct FileSliceTable {
    std::vector<FileSlice> slices;
    std::array<std::vector<int32_t>, 5> sorted;
};

struct PreparedFileModel {
    uint64_t id = 0;
    std::string name;
    double sampleRate = 44100.0;
    int32_t frames = 0;
    int32_t chunkFrames = 256;
    int32_t chunkCount = 0;
    float autoBpm = 120.0f;
    std::vector<float> stereo; // interleaved L, R at project sr
    std::vector<double> prefixSq;
    std::vector<float> chunkPeak;
    std::array<std::vector<double>, 3> prefixMoment;
    std::array<std::vector<double>, 3> prefixMagnitude;
    std::array<float, 256> waveOverview{};
    std::vector<FileSliceTable> sliceTables;
};

// Shared by the off-thread file analysis and the live guide. Each range
// accumulates a first spectral moment and its corresponding magnitude.
struct BrightnessFrame {
    std::array<double, 3> moment{}, magnitude{};
    [[nodiscard]] float value(size_t range) const noexcept;
};

class BrightnessAnalyzer {
  public:
    void prepare(double rate, int32_t frames);
    void reset() noexcept { cursor_ = 0; }
    bool push(float sample, BrightnessFrame& frame) noexcept {
        samples_[cursor_] = sample * window_[cursor_];
        if (++cursor_ < window_.size()) return false;
        frame = analyse();
        cursor_ = 0;
        return true;
    }

  private:
    BrightnessFrame analyse() noexcept;
    math::RealFft fft_;
    std::vector<float> samples_, window_;
    std::vector<std::complex<float>> spectrum_;
    std::array<size_t, 3> first_{}, end_{};
    size_t cursor_ = 0;
    double binHz_ = 0;
};

class FusionFileSource {
  public:
    void prepare(double sr);
    void reset() noexcept;
    void beginBlock(const FileSourceControls& controls) noexcept;
    [[nodiscard]] bool hasModel() const noexcept { return activeModel_ != nullptr; }

    bool loadUserFile(const std::string& path);
    void clearUserFile();
    void markMissing(const std::string& name, const std::string& path);

    [[nodiscard]] std::vector<uint8_t> serializeState() const;
    void deserializeState(const uint8_t* data, int32_t size);
    void copyUserStateFrom(const FusionFileSource& other);

    void processSample(float inAL, float inAR, const FileSourceControls& ctl, float& outL, float& outR,
        bool& hasValidAudio, int32_t& fileStatus, float& activeSliceNorm, int32_t& sliceCount, float& fileSec,
        float& effBpm) noexcept;

    int32_t readWaveform(int32_t bank, float* dst, int32_t maxSamples) const noexcept;
    [[nodiscard]] std::string displayName(int32_t bank) const;
    [[nodiscard]] std::string userPath() const;

  private:
    static constexpr int32_t kSlotCount = 8;
    static constexpr int32_t kFactoryCount = 8;

    static std::shared_ptr<PreparedFileModel> buildPreparedModel(const RawUserAudio& raw, double targetSr, uint64_t id);
    static void encodeStateBlob(RawUserAudio& raw);
    void publishPreparedUser(std::shared_ptr<const PreparedFileModel> model);
    static int32_t sliceCountFor(const PreparedFileModel& model, int32_t size, double bpm) noexcept;
    static void prepareSliceTables(PreparedFileModel& model);
    void selectSliceTable(const FileSourceControls& controls) noexcept;
    int32_t chooseNextSlice(const FileSourceControls& ctl, float featLevel, float featPeak, float featBright) noexcept;

    double sr_ = 44100.0;
    bool prepared_ = false;
    float rmsPole_ = 0.0f;

    mutable std::mutex userMu_;
    std::shared_ptr<RawUserAudio> rawUser_;
    std::string missingName_;
    std::string missingPath_;
    std::atomic<int32_t> userStatus_{0}; // 0=Empty, 2=Ready, 3=Missing, 4=TooLong
    std::atomic<uint64_t> nextModelId_{kFactoryCount + 1};

    // Lock-free 8-slot snapshot table so the audio thread never allocates, locks, or frees
    std::array<std::shared_ptr<const PreparedFileModel>, kSlotCount> userSlots_{};
    std::atomic<int32_t> publishedSlot_{-1};
    std::atomic<int32_t> pinnedSlot_{-1};
    const PreparedFileModel* activeModel_ = nullptr;

    std::array<std::shared_ptr<const PreparedFileModel>, kFactoryCount> factoryModels_{};

    uint64_t slicedModelId_ = 0;
    const FileSliceTable* sliceTable_ = nullptr;
    float effectiveBpm_ = 120.0f;
    int32_t numSlices_ = 0;
    int32_t curSlice_ = -1;
    int32_t curOffset_ = 0;
    int32_t nextSearchSamples_ = 0;
    int32_t prevSlice_ = -1;
    int32_t prevOffset_ = 0;
    int32_t fadeLen_ = 64;
    int32_t fadePos_ = 64;
    int32_t loopCursor_ = 0;
    int64_t lastSixteenthIdx_ = -1;

    // Input-A feature followers
    float inRmsSq_ = 0.0f;
    float inPeak_ = 0.0f;
    BrightnessAnalyzer analyzer_;
    BrightnessFrame brightness_;
};

} // namespace nota::devices::fusion
