// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "automation/LfoRateCurve.h"

#include "core/TempoMap.h"
#include "nota/dsp/rt/AutomationTypes.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <initializer_list>
#include <iterator>
#include <memory>
#include <vector>

namespace nota::detail {

namespace {
// A value that runs from `v0` to `v1` between two beats, shaped as lanes and tempo segments are,
// and held to lo..hi on its way, as the control it drives is.
struct Ramp {
    double from = 0.0, to = 0.0, v0 = 0.0, v1 = 0.0;
    float curve = 0.0f;
    double lo = -HUGE_VAL, hi = HUGE_VAL;
    double at(double beat) const {
        if (v0 == v1 || to <= from) return std::clamp(v1, lo, hi);
        const double t = dsp::AutomationLane::shape(std::clamp((beat - from) / (to - from), 0.0, 1.0), curve);
        return std::clamp(v0 + (v1 - v0) * t, lo, hi);
    }
    // Where it passes `value` on its way, or its end.
    double beatOf(double value) const {
        if (!(std::min(v0, v1) < value && value < std::max(v0, v1))) return to;
        const double f = (value - v0) / (v1 - v0),
                     k = -static_cast<double>(curve) * dsp::AutomationLane::kCurveSteepness;
        return from + (to - from) * (std::fabs(k) < 1e-6 ? f : std::log1p(f * std::expm1(k)) / k);
    }
};

// The tempo from `beat` on: its ramp, up to the next tempo point.
Ramp tempoRamp(const TempoMap& tempo, double beat) {
    const auto& p = tempo.points;
    const auto next = std::upper_bound(
        p.begin(), p.end(), beat, [](double b, const TempoMap::Point& point) { return b < point.beat; });
    if (next == p.begin()) return {beat, next->beat, next->bpm, next->bpm, 0.0f};
    const auto& a = *std::prev(next);
    if (next == p.end()) return {a.beat, HUGE_VAL, a.bpm, a.bpm, 0.0f};
    return {a.beat, next->beat, a.bpm, next->incomingBpm, a.curve};
}

bool nearly(double a, double b) {
    return std::max(a, b) <= 1.25 * std::min(a, b);
}
} // namespace

std::shared_ptr<const LfoRateCurve> LfoRateCurve::build(
    const std::vector<dsp::AutomationPoint>& points, bool synced, float lo, float hi, const TempoMap* tempo) {
    if (points.empty()) return nullptr;
    auto curve = std::make_shared<LfoRateCurve>();
    curve->perSecond_ = !synced && !tempo;
    if (synced) tempo = nullptr; // beats per cycle: the tempo plays no part
    auto& pieces = curve->pieces_;
    double cycles = 0.0;

    // Cycles per beat.
    auto slope = [&](double rate, double bpm) { return synced ? 1.0 / rate : tempo ? rate * 60.0 / bpm : rate; };
    // Split until the rate is nearly even across a piece and its cubic meets the integral and the rate
    // halfway too, however long the piece is and however it bends.
    auto add = [&](auto&& self, double a, double b, const Ramp& rate, const Ramp& bpm, int depth) -> void {
        const double r0 = rate.at(a), r1 = rate.at(b);
        const double t0 = tempo ? bpm.at(a) : 1.0, t1 = tempo ? bpm.at(b) : 1.0;
        const bool exact = curve->perSecond_ && rate.curve == 0.0f; // a parabola: one cubic is exact
        // Gauss–Legendre, five points.
        static constexpr double kX[] = {0.0, 0.5384693101056831, 0.9061798459386640};
        static constexpr double kW[] = {0.5688888888888889, 0.4786286704993665, 0.2369268850561891};
        auto at = [&](double beat) { return slope(rate.at(beat), tempo ? bpm.at(beat) : 1.0); };
        auto integral = [&](double from, double to) {
            const double half = 0.5 * (to - from), centre = 0.5 * (from + to);
            double sum = kW[0] * at(centre);
            for (int i = 1; i < 3; ++i) sum += kW[i] * (at(centre - half * kX[i]) + at(centre + half * kX[i]));
            return sum * half;
        };
        const double gain = integral(a, b), s0 = slope(r0, t0), s1 = slope(r1, t1);
        if (!exact && depth < 16) {
            const double mid = 0.5 * (a + b), rateMid = at(mid);
            const double cubic = 0.5 * gain + (b - a) * (s0 - s1) / 8.0;
            const double cubicRate = 1.5 * gain / (b - a) - 0.25 * (s0 + s1);
            if (!nearly(r0, r1) || !nearly(t0, t1) || std::fabs(cubic - integral(a, mid)) > 1e-4 ||
                std::fabs(cubicRate - rateMid) > 0.002 * rateMid) {
                self(self, a, mid, rate, bpm, depth + 1);
                self(self, mid, b, rate, bpm, depth + 1);
                return;
            }
        }
        pieces.push_back({a, b - a, cycles, gain, s0, s1});
        cycles += gain;
    };
    auto span = [&](const Ramp& rate) {
        for (double a = rate.from; a < rate.to;) {
            const Ramp bpm = tempo ? tempoRamp(*tempo, a) : Ramp{};
            double b = tempo ? std::min(rate.to, bpm.to) : rate.to;
            for (const double bend : {rate.beatOf(rate.lo), rate.beatOf(rate.hi)}) // pieces end where it is held
                if (bend > a) b = std::min(b, bend);
            add(add, a, b, rate, bpm, 0);
            a = b;
        }
    };

    const double min = lo, max = hi;
    const double first = std::clamp<double>(points.front().value, min, max);
    const double last = std::clamp<double>(points.back().value, min, max);
    if (points.front().beat > 0.0) span({0.0, points.front().beat, first, first, 0.0f});
    for (std::size_t i = 1; i < points.size(); ++i) {
        const auto &p = points[i - 1], &next = points[i];
        span({p.beat, next.beat, p.value, next.value, p.curve, min, max});
    }
    double end = std::max(0.0, points.back().beat);
    if (tempo && tempo->points.back().beat > end) {
        span({end, tempo->points.back().beat, last, last, 0.0f});
        end = tempo->points.back().beat;
    } else if (points.back().beat < 0.0) {
        span({points.back().beat, 0.0, last, last, 0.0f});
    }
    curve->endBeat_ = end;
    curve->endCycles_ = cycles;
    curve->endSlope_ = slope(last, tempo ? tempo->points.back().bpm : 1.0);
    curve->origin_ = curve->rawCyclesAt(0.0);
    return curve;
}

double LfoRateCurve::rawCyclesAt(double beat) const {
    if (pieces_.empty() || beat >= endBeat_) return endCycles_ + (beat - endBeat_) * endSlope_;
    const auto next = std::upper_bound(
        pieces_.begin(), pieces_.end(), beat, [](double b, const Piece& piece) { return b < piece.beat; });
    if (next == pieces_.begin()) return next->cycles + (beat - next->beat) * next->slope0; // before the start
    const Piece& p = *std::prev(next);
    const double t = (beat - p.beat) / p.length, t2 = t * t, t3 = t2 * t;
    return p.cycles + p.gain * (3.0 * t2 - 2.0 * t3) +
           p.length * (p.slope0 * (t3 - 2.0 * t2 + t) + p.slope1 * (t3 - t2));
}

double LfoRateCurve::cyclesAt(double beat, double seconds) const {
    const double cycles = rawCyclesAt(beat) - origin_;
    if (!perSecond_) return cycles;
    return std::fabs(beat) > 1e-12 ? cycles * (seconds / beat) : 0.0;
}

} // namespace nota::detail
