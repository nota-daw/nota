// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Prepared on the authoring thread; only delay-line cursors change during rendering.

#pragma once
#include "nota/dsp/rt/RtAttributes.h"
#include <cstdint>
#include <memory>
#include <vector>

namespace nota::detail {
// Exact prepared length: cumulative routing delays can exceed the flat-track PDC
// primitive's 65535-frame ceiling. Storage is proportional to the requested delay,
// allocated and zeroed before publication, never grown or cleared by the callback.
class MainAudioDelay {
  public:
    explicit MainAudioDelay(int32_t frames) : frames_(frames), samples_(static_cast<size_t>(frames) * 2, 0.0f) {}
    int32_t delay() const { return frames_; }
    void process(float* buffer, int32_t frames) NOTA_RT_SAFE {
        for (int32_t f = 0; f < frames; ++f) {
            const size_t at = static_cast<size_t>(cursor_) * 2;
            const float l = samples_[at], r = samples_[at + 1];
            samples_[at] = buffer[f * 2];
            samples_[at + 1] = buffer[f * 2 + 1];
            buffer[f * 2] = l;
            buffer[f * 2 + 1] = r;
            if (++cursor_ == frames_) cursor_ = 0;
        }
    }

  private:
    int32_t frames_, cursor_ = 0;
    std::vector<float> samples_;
};

struct MainAudioPlan {
    struct Edge {
        size_t to;            // tracks.size() denotes Master
        int32_t sendBus = -1; // -1 main output, otherwise a parallel post-fader send
        int32_t delaySamples = 0;
        std::shared_ptr<MainAudioDelay> delay;
    };
    struct Node {
        int32_t id = -1;
        int32_t ownLatency = 0, effectLatency = 0, inputLatency = 0, outputLatency = 0;
        bool incoming = false;
        size_t incomingCount = 0;
        std::shared_ptr<MainAudioDelay> ownDelay;
        std::vector<Edge> edges;
    };
    std::vector<Node> nodes;
    std::vector<size_t> order;
    int32_t masterLatency = 0;
    bool valid = true;
};
} // namespace nota::detail
