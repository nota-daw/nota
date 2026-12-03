// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include <algorithm>
#include <cmath>
#include <optional>

namespace nota::detail {

struct ClipLoopSpan {
    double instanceBegin;
    double instanceEnd;
    double sourceBegin;
};

struct ClipLoopRegion {
    double sourceBegin;
    double sourceEnd;
    double offset;

    // Return the full occurrence containing the requested instance-local beat.
    std::optional<ClipLoopSpan> occurrence(double duration, double beat) const noexcept {
        const double period = sourceEnd - sourceBegin;
        if (!std::isfinite(period) || period <= 0.0 || !std::isfinite(offset) || !std::isfinite(duration) ||
            !std::isfinite(beat) || beat < 0.0 || beat >= duration)
            return std::nullopt;

        double phase = std::fmod(offset, period);
        if (phase < 0.0) phase += period;
        const double firstEnd = period - phase;
        if (beat < firstEnd) return ClipLoopSpan{0.0, std::min(duration, firstEnd), sourceBegin + phase};

        const double index = std::floor((beat - firstEnd) / period);
        double begin = std::fma(index, period, firstEnd);
        double end = std::fma(index + 1.0, period, firstEnd);
        if (begin > beat) {
            end = begin;
            begin = std::fma(index - 1.0, period, firstEnd);
        } else if (end <= beat) {
            begin = end;
            end = std::fma(index + 2.0, period, firstEnd);
        }
        if (!(begin <= beat && beat < end)) return std::nullopt;
        return ClipLoopSpan{begin, std::min(duration, end), sourceBegin};
    }

    // Return the first contiguous span in the requested instance-local range.
    // A caller can resume at instanceEnd to visit subsequent occurrences.
    std::optional<ClipLoopSpan> span(double duration, double begin, double end) const noexcept {
        if (!std::isfinite(begin) || !std::isfinite(end)) return std::nullopt;
        begin = std::max(0.0, begin);
        if (begin >= end) return std::nullopt;
        auto hit = occurrence(duration, begin);
        if (!hit) return std::nullopt;
        hit->sourceBegin += begin - hit->instanceBegin;
        hit->instanceBegin = begin;
        hit->instanceEnd = std::min(end, hit->instanceEnd);
        return hit;
    }
};

} // namespace nota::detail
