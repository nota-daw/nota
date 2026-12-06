// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "nota/dsp/rt/AutomationTypes.h"
#include "nota/dsp/rt/TransportInfo.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <span>

namespace nota::dsp {

class Device;
class Instrument;
class MidiDevice;

// A slice of the song clock. Borrowed tempo data stays valid for the render.
struct AutomationRenderClock {
    double startSample = 0.0;
    double samplesPerBeat = 0.0;
    const void* mappedClock = nullptr;
    double (*beatAtSample)(const void*, double) = nullptr;
    bool rolling = false;
    double (*sampleAtBeat)(const void*, double) = nullptr;
    const void* transport = nullptr;
    TransportInfo (*transportInfoAtSample)(const void*, double) = nullptr;

    double sampleAtOffset(int32_t offset) const { return startSample + (rolling ? offset : 0); }

    double beatAtPosition(double sample) const {
        return mappedClock ? beatAtSample(mappedClock, sample) : sample / samplesPerBeat;
    }

    double beatAtOffset(int32_t offset) const { return beatAtPosition(sampleAtOffset(offset)); }

    double positionAtBeat(double beat) const {
        return mappedClock ? sampleAtBeat(mappedClock, beat) : beat * samplesPerBeat;
    }

    double pieceSamplesPerBeat(int32_t offset, int32_t frames) const {
        if (!mappedClock || frames <= 0) return samplesPerBeat;
        const double b0 = beatAtOffset(offset);
        const double b1 = beatAtOffset(offset + frames);
        return b1 > b0 ? static_cast<double>(frames) / (b1 - b0) : samplesPerBeat;
    }

    bool hasTransportInfo() const noexcept { return transport != nullptr && transportInfoAtSample != nullptr; }

    TransportInfo transportInfoAtOffset(int32_t offset) const {
        return transportInfoAtSample(transport, sampleAtOffset(offset));
    }
};

using AutomationLaneVisitor = void (*)(void*, const AutomationLane&);
using PluginAutomationLaneVisitor = AutomationLaneVisitor;

inline constexpr double kAutomationBeatTolerance = 1e-10;
inline constexpr double kAutomationGridFrames = 64.0;
inline constexpr double kAutomationSampleTolerance = 1e-7;

// The engine owns the transport and the immutable lane snapshot.
struct AutomationRenderContext {
    const void* parameters;
    const AutomationLane* (*parameterLane)(const void*, const Device*, const Instrument*, int32_t);
    void (*visitLanes)(const void*, const Device*, const Instrument*, const MidiDevice*, void*, AutomationLaneVisitor);
    AutomationRenderClock clock;

    const AutomationLane* laneFor(const Device& device, int32_t index) const {
        return parameterLane(parameters, &device, nullptr, index);
    }

    const AutomationLane* laneFor(const Instrument& instrument, int32_t index) const {
        return parameterLane(parameters, nullptr, &instrument, index);
    }

    void visit(const Device& device, void* visitorContext, AutomationLaneVisitor visitor) const {
        if (visitLanes) visitLanes(parameters, &device, nullptr, nullptr, visitorContext, visitor);
    }

    void visit(const Instrument& instrument, void* visitorContext, AutomationLaneVisitor visitor) const {
        if (visitLanes) visitLanes(parameters, nullptr, &instrument, nullptr, visitorContext, visitor);
    }

    void visit(const MidiDevice& midiDevice, void* visitorContext, AutomationLaneVisitor visitor) const {
        if (visitLanes) visitLanes(parameters, nullptr, nullptr, &midiDevice, visitorContext, visitor);
    }
};

// Reads consecutive samples. Search only when crossing a breakpoint or
// rewinding. At a same-beat pair, the outgoing value takes effect on the
// first sample at that beat. Arrangement editing keeps its own valueAt rules.
class AutomationRenderCursor {
  public:
    explicit AutomationRenderCursor(std::span<const AutomationPoint> points = {}) : points_(points) {}

    float valueAt(double beat) {
        if (points_.empty()) return 0.0f;
        // A mapped beat and its inverse can differ by a few floating-point ulps.
        const double boundary = beat + kAutomationBeatTolerance;
        if (!initialized_ || (next_ > 0 && boundary < points_[next_ - 1].beat) ||
            (next_ < points_.size() && boundary >= points_[next_].beat))
            seek(boundary);
        if (next_ == 0) return points_.front().value;
        const auto& from = points_[next_ - 1];
        if (next_ == points_.size()) return from.value;
        const auto& to = points_[next_];
        const double t = std::max(0.0, beat - from.beat) * inverseSpan_;
        const double shaped = exponent_ != 0.0 ? std::expm1(exponent_ * t) * inverseShape_ : t;
        return static_cast<float>(from.value + static_cast<double>(to.value - from.value) * shaped);
    }

  private:
    void seek(double boundary) {
        const auto it = std::upper_bound(points_.begin(), points_.end(), boundary,
            [](double beat, const AutomationPoint& p) { return beat < p.beat; });
        initialized_ = true;
        next_ = static_cast<std::size_t>(it - points_.begin());
        if (it == points_.begin() || it == points_.end()) return;
        const auto& from = *(it - 1);
        inverseSpan_ = 1.0 / (it->beat - from.beat);
        exponent_ = -static_cast<double>(from.curve) * AutomationLane::kCurveSteepness;
        if (std::abs(exponent_) < 1e-6) exponent_ = 0.0;
        inverseShape_ = exponent_ != 0.0 ? 1.0 / std::expm1(exponent_) : 0.0;
    }

    std::span<const AutomationPoint> points_;
    std::size_t next_ = 0;
    bool initialized_ = false;
    double inverseSpan_ = 0.0;
    double exponent_ = 0.0;
    double inverseShape_ = 0.0;
};

inline int32_t limitAutomationFrames(int32_t frames, double distance) {
    const double count = std::ceil(distance - kAutomationSampleTolerance);
    return count < frames ? static_cast<int32_t>(std::max(1.0, count)) : frames;
}

// Anchors piece-rate automation updates to the song's sample grid and exact
// breakpoint/step boundaries so playback, export and Freeze evaluate identically.
struct AutomationPieceTime {
    const AutomationRenderClock& clock;
    double sample;
    double beat;
    double gridSample;
    double gridBeat;

    AutomationPieceTime(const AutomationRenderClock& renderClock, int32_t offset)
        : clock(renderClock), sample(renderClock.sampleAtOffset(offset)), beat(renderClock.beatAtPosition(sample)),
          gridSample(std::floor((sample + kAutomationSampleTolerance) / kAutomationGridFrames) * kAutomationGridFrames),
          gridBeat(renderClock.beatAtPosition(gridSample)) {}

    float laneValue(const AutomationLane& lane, int32_t& frames) const {
        const auto next = std::upper_bound(lane.points.begin(), lane.points.end(), beat + kAutomationBeatTolerance,
            [](double boundary, const AutomationPoint& point) { return boundary < point.beat; });
        if (next == lane.points.begin()) {
            frames = limitAutomationFrames(frames, clock.positionAtBeat(next->beat) - sample);
            return next->value;
        }
        const auto& from = *(next - 1);
        if (next == lane.points.end()) return from.value;
        frames = limitAutomationFrames(frames, clock.positionAtBeat(next->beat) - sample);
        if (from.value == next->value) return from.value;
        frames = limitAutomationFrames(frames, gridSample + kAutomationGridFrames - sample);
        return AutomationRenderCursor(lane.points).valueAt(std::max(from.beat, gridBeat));
    }
};

template <typename Target, typename IgnoreFn, typename ApplyFn, typename PieceFn>
bool forEachAutomationPiece(const AutomationRenderContext& automation, const Target& target, int32_t offset0,
    int32_t frames, IgnoreFn&& ignoreLane, ApplyFn&& applyLane, PieceFn&& runPiece) {
    if (frames <= 0) return false;
    struct Check {
        IgnoreFn& ignore;
        bool active = false;
    } check{ignoreLane, false};
    automation.visit(target, &check, [](void* state, const AutomationLane& lane) {
        auto& c = *static_cast<Check*>(state);
        if (!c.ignore(lane)) c.active = true;
    });
    if (!check.active) return false;
    for (int32_t off = 0; off < frames;) {
        const AutomationPieceTime time(automation.clock, offset0 + off);
        struct Piece {
            IgnoreFn& ignore;
            ApplyFn& apply;
            const AutomationPieceTime& time;
            int32_t frames;
        } piece{ignoreLane, applyLane, time, frames - off};
        automation.visit(target, &piece, [](void* state, const AutomationLane& lane) {
            auto& p = *static_cast<Piece*>(state);
            if (p.ignore(lane)) return;
            const float value = p.time.laneValue(lane, p.frames);
            if (std::isfinite(value)) p.apply(lane, value);
        });
        const int32_t n = piece.frames;
        runPiece(off, n, time);
        off += n;
    }
    return true;
}

template <typename Target, typename ApplyFn, typename PieceFn>
bool forEachAutomationPiece(const AutomationRenderContext& automation, const Target& target, int32_t offset0,
    int32_t frames, ApplyFn&& applyLane, PieceFn&& runPiece) {
    return forEachAutomationPiece(
        automation, target, offset0, frames, [](const AutomationLane&) { return false; },
        static_cast<ApplyFn&&>(applyLane), static_cast<PieceFn&&>(runPiece));
}

template <typename Target, typename ApplyFn>
void applyAutomationSample(
    const AutomationRenderContext& automation, const Target& target, int32_t offset, ApplyFn&& applyLane) {
    const AutomationPieceTime time(automation.clock, offset);
    struct Point {
        ApplyFn& apply;
        const AutomationPieceTime& time;
    } point{applyLane, time};
    automation.visit(target, &point, [](void* state, const AutomationLane& lane) {
        auto& p = *static_cast<Point*>(state);
        int32_t singleFrame = 1;
        const float value = p.time.laneValue(lane, singleFrame);
        if (std::isfinite(value)) p.apply(lane, value);
    });
}

} // namespace nota::dsp
