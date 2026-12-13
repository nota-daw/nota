// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "model/MidiClip.h"
#include <vector>
#include <utility>
#include <memory>
#include <cstdint>
#include <cstddef>
#include <cmath>
#include <algorithm>
#include "core/EnginePrelude.h"

namespace nota::detail {

float NoteExpr::valueAt(int32_t d, double beat) const {
    std::size_t right = 0;
    return valueAt(d, beat, right);
}

float NoteExpr::valueAt(int32_t d, double beat, std::size_t& right) const {
    const auto& p = dim[d];
    if (p.empty()) return d < kExprDims ? kExprNeutral[d] : 0.0f;
    if (beat <= p.front().beat) return p.front().value;
    if (beat >= p.back().beat) return p.back().value;
    // Most 64-sample steps stay in one segment or advance exactly one point.
    // Bound the work on a seek or a dense group of points with a binary search.
    if (right < p.size() && beat >= p[right].beat) ++right;
    if (right == 0 || right >= p.size() || beat < p[right - 1].beat || beat >= p[right].beat) {
        auto it = std::upper_bound(p.begin(), p.end(), beat, [](double b, const ExprPoint& e) { return b < e.beat; });
        right = static_cast<std::size_t>(it - p.begin());
    }
    const ExprPoint& b = p[right];
    const ExprPoint& a = p[right - 1];
    const double t = b.beat > a.beat ? (beat - a.beat) / (b.beat - a.beat) : 1.0;
    return static_cast<float>(a.value + (b.value - a.value) * t);
}

std::vector<ExprPoint> thinExprCurve(const std::vector<ExprPoint>& p, float tol) {
    if (p.size() <= 2) return p;
    std::vector<char> keep(p.size(), 0);
    keep.front() = keep.back() = 1;
    std::vector<std::pair<size_t, size_t>> stack{{0, p.size() - 1}};
    while (!stack.empty()) {
        auto [a, b] = stack.back();
        stack.pop_back();
        if (b <= a + 1) continue;
        float worst = -1.0f;
        size_t at = a;
        for (size_t i = a + 1; i < b; ++i) {
            const float span = p[b].beat - p[a].beat;
            const float t = span > 0.0f ? (p[i].beat - p[a].beat) / span : 0.0f;
            const float d = std::fabs(p[i].value - (p[a].value + (p[b].value - p[a].value) * t));
            if (d > worst) {
                worst = d;
                at = i;
            }
        }
        if (worst > tol) {
            keep[at] = 1;
            stack.push_back({a, at});
            stack.push_back({at, b});
        }
    }
    std::vector<ExprPoint> out;
    for (size_t i = 0; i < p.size(); ++i)
        if (keep[i]) out.push_back(p[i]);
    return out;
}

void MidiClip::setController(int32_t ctl, std::vector<AutomationPoint> pts) {
    normalizeCtlPoints(pts);
    auto it = std::find_if(controllers.begin(), controllers.end(), [&](const auto& c) { return c && c->ctl == ctl; });
    if (pts.empty()) {
        if (it != controllers.end()) controllers.erase(it);
        return;
    }
    auto c = std::make_shared<ControllerCurve>();
    c->ctl = ctl;
    c->points = std::move(pts);
    if (it != controllers.end()) {
        *it = std::move(c);
        return;
    }
    auto at = std::find_if(controllers.begin(), controllers.end(), [&](const auto& x) { return x && x->ctl > ctl; });
    controllers.insert(at, std::move(c));
}

void MidiClip::sliceControllersFrom(const MidiClip& src, double from, double len) {
    controllers.clear();
    for (const auto& c : src.controllers) {
        if (!c) continue;
        std::vector<AutomationPoint> p = sliceCtlPoints(*c, from, from + len);
        // A zero-start slice previously retained explicit rest points. They can still
        // reset a controller inherited from an earlier clip, so do not erase them.
        if (p.empty() && from <= 0.0)
            for (const auto& x : c->points)
                if (x.beat < len) p.push_back(x);
        if (!p.empty()) setController(c->ctl, std::move(p));
    }
}

void MidiClip::shiftControllers(double delta) {
    if (delta == 0.0) return;
    for (auto& c : controllers) {
        if (!c) continue;
        auto n = std::make_shared<ControllerCurve>(*c);
        for (auto& p : n->points) p.beat += delta;
        c = std::move(n);
    }
}

} // namespace nota::detail
