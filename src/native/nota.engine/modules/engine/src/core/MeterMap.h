// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "nota/engine/Transport.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <iterator>
#include <limits>
#include <optional>
#include <span>
#include <vector>

namespace nota::detail {

using engine::MeterMarker;

struct MeterRegion {
    MeterMarker marker;
    double startBeat;
    int64_t startPulse;

    double beatsPerBar() const { return 4.0 * marker.numerator / marker.denominator; }
    int pulsesPerBar() const { return marker.clickCount > 0 ? marker.clickCount : marker.numerator; }
};

// Build on the authoring thread. Lookup is read-only and allocation-free.
class MeterMap {
  public:
    static std::optional<MeterMap> build(std::span<const MeterMarker> markers) {
        if (markers.empty() || markers.front().bar != 0) return std::nullopt;
        MeterMap result;
        result.regions_.reserve(markers.size());
        for (const auto& marker : markers) {
            if (marker.numerator <= 0 || marker.denominator <= 0) return std::nullopt;
            if (marker.clickCount < 0 || marker.clickCount > 32) return std::nullopt;
            if (marker.gridCount < 0 || marker.gridCount > 32) return std::nullopt;
            if (marker.gridCount < 32 && (marker.gridAccents >> marker.gridCount) != 0) return std::nullopt;
            for (int i = 0; i < marker.clickCount; ++i)
                if (((marker.clickAccents >> (i * 2)) & 3) == 3) return std::nullopt;
            double start = 0.0;
            int64_t pulse = 0;
            if (!result.regions_.empty()) {
                const auto& previous = result.regions_.back();
                if (marker.bar <= previous.marker.bar) return std::nullopt;
                start = previous.startBeat + (marker.bar - previous.marker.bar) * previous.beatsPerBar();
                pulse = previous.startPulse +
                        static_cast<int64_t>(marker.bar - previous.marker.bar) * previous.pulsesPerBar();
            }
            result.regions_.push_back({marker, start, pulse});
        }
        return result;
    }

    const MeterRegion& atBar(int32_t bar) const {
        const auto end = std::upper_bound(regions_.begin(), regions_.end(), std::max(0, bar),
            [](int32_t key, const MeterRegion& region) { return key < region.marker.bar; });
        return *std::prev(end);
    }

    const MeterRegion& atBeat(double beat) const {
        const auto end = std::upper_bound(regions_.begin(), regions_.end(), std::max(0.0, beat),
            [](double key, const MeterRegion& region) { return key < region.startBeat; });
        return *std::prev(end);
    }

    double beatAtBar(int32_t bar) const {
        if (bar <= 0) return 0.0;
        const auto& region = atBar(bar);
        return region.startBeat + (bar - region.marker.bar) * region.beatsPerBar();
    }

    int32_t barAtBeat(double beat) const {
        if (!std::isfinite(beat) || beat <= 0.0) return 0;
        const auto& region = atBeat(beat);
        const double bar = region.marker.bar + std::floor((beat - region.startBeat) / region.beatsPerBar());
        return static_cast<int32_t>(std::min(bar, static_cast<double>(std::numeric_limits<int32_t>::max())));
    }

    double snapBeatToBar(double beat) const {
        if (!std::isfinite(beat) || beat <= 0.0) return 0.0;
        const auto& region = atBeat(beat);
        const double length = region.beatsPerBar();
        return region.startBeat + std::round((beat - region.startBeat) / length) * length;
    }

    std::span<const MeterRegion> regions() const { return regions_; }

  private:
    MeterMap() = default;
    std::vector<MeterRegion> regions_;
};

} // namespace nota::detail
