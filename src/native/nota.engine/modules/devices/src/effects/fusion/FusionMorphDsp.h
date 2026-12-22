// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionMorphDsp — dual-path click-free switching coordinator over FusionMorphPath.

#pragma once

#include "FusionMorphPath.h"
#include "FusionParams.h"

#include <algorithm>
#include <array>
#include <cstddef>
#include <cstdint>
#include <vector>

namespace nota::devices::fusion {

class FusionMorphDsp {
    friend struct FusionStageProbe;

  public:
    FusionMorphDsp() = default;

    void prepare(double sr);
    void reset() noexcept;
    void syncClock(uint64_t clock) noexcept { sample_ = clock; }
    [[nodiscard]] uint64_t clock() const noexcept { return sample_; }
    [[nodiscard]] int32_t activeLatency() const noexcept { return paths_[static_cast<size_t>(activeIdx_)].activeWin(); }
    [[nodiscard]] float effectiveLatency() const noexcept { return effLat_; }
    [[nodiscard]] bool isTransitioning() const noexcept { return state_ != State::Steady || hasPending_; }

    void processSample(float aL, float aR, float bL, float bR, const MorphControls& ctl, float& outU_L, float& outU_R,
        float& outV_L, float& outV_R) noexcept;

    void readContour(float* dst, int32_t count) const noexcept;

  private:
    static constexpr size_t kDelayCap = static_cast<size_t>(kMaxWindow + 64);

    enum class State : uint8_t {
        Steady = 0,
        Warming = 1,
        Fading = 2,
        SettlingDelay = 3,
    };

    struct DelayRing4 {
        std::vector<float> buf;
        uint64_t writePos = 0;

        void prepare() {
            buf.assign(kDelayCap * 4u, 0.0f);
            writePos = 0;
        }
        void reset() noexcept {
            std::fill(buf.begin(), buf.end(), 0.0f);
            writePos = 0;
        }
        void push(float uL, float uR, float vL, float vR) noexcept {
            const size_t slot = static_cast<size_t>(writePos % kDelayCap) * 4u;
            buf[slot] = uL;
            buf[slot + 1u] = uR;
            buf[slot + 2u] = vL;
            buf[slot + 3u] = vR;
            ++writePos;
        }
        void read(float delaySamples, float& uL, float& uR, float& vL, float& vR) const noexcept;
    };

    void beginWarming(int32_t algo, int32_t res) noexcept;

    double sr_ = 44100.0;
    bool prepared_ = false;
    bool freshInit_ = true;
    uint64_t sample_ = 0;

    FusionSharedState shared_{};
    std::array<FusionMorphPath, 2> paths_{};
    std::array<DelayRing4, 2> delayRings_{};

    int32_t activeIdx_ = 0;
    State state_ = State::Steady;

    int32_t fadeTotal_ = 384;
    int32_t fadeRem_ = 0;
    float fadeCorr_ = 1.0f;
    float activeExtraDelay_ = 0.0f;
    float targetOldExtra_ = 0.0f;
    float destExtraDelay_ = 0.0f;
    float alignLat_ = 2048.0f;
    float effLat_ = 2048.0f;
    uint64_t destWarmRecorded_ = 0;

    bool hasPending_ = false;
    int32_t pendingAlgo_ = AlgoSpectral;
    int32_t pendingRes_ = 1;
};

} // namespace nota::devices::fusion
