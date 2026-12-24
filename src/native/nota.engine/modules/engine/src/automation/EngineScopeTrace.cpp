// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Scope display preparation runs on the authoring thread for live and held samples.

#include "api/ApiImpl.h"
#include "automation/AutomationOps.h"
#include "automation/Modulation.h"
#include "core/EngineRuntime.h"
#include "nota/engine/Engine.h"
#include "nota/engine/Modulation.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <span>

namespace nota::detail {
namespace {

// Age is measured backwards from the newest sample. Use the latest crossing
// with enough recorded time on its right to fill the window.
size_t findTrigger(engine::ScopeHistoryView history, double window, double& ageCross, double& ageBefore) {
    double age = 0.0;
    for (size_t i = history.values.size() - 1; i > 0; --i) {
        const double dt = history.deltaSeconds[i];
        const double previous = age + dt;
        const float left = history.values[i - 1];
        const float right = history.values[i];
        if (left < 0.f && right >= 0.f) {
            const double fraction = -left / static_cast<double>(right - left);
            const double crossing = previous - fraction * dt;
            if (crossing >= window) {
                ageCross = crossing;
                ageBefore = previous;
                return i;
            }
        }
        age = previous;
    }
    return 0;
}

void prepareTrace(engine::ScopeHistoryView history, bool trigger, std::span<double> x, std::span<float> y,
    engine::ScopeTraceInfo& info) {
    const size_t count = std::min(history.values.size(), history.deltaSeconds.size());
    const size_t capacity = std::min(x.size(), y.size());
    if (count < 2 || capacity == 0 || !(info.windowSeconds > 0)) return;
    history.values = history.values.first(count);
    const double window = info.windowSeconds;
    double age = 0.0;
    double origin = window;
    const size_t crossing = trigger ? findTrigger(history, window, origin, age) : 0;
    info.triggered = crossing != 0;
    size_t start = count - 1;
    if (info.triggered) {
        start = crossing - 1;
    } else {
        while (start > 0 && age < window) {
            age += history.deltaSeconds[start];
            --start;
        }
    }

    size_t written = 0;
    for (size_t i = start; i < count && written < capacity; ++i) {
        if (i > start) age -= history.deltaSeconds[i];
        const double coordinate = info.triggered ? (origin - age) / window : 1.0 - age / window;
        x[written] = coordinate;
        y[written] = history.values[i];
        ++written;
        if (info.triggered && coordinate >= 1.0) break;
    }
    info.count = static_cast<int32_t>(written);
}

} // namespace

engine::ScopeTraceInfo AutomationOps::scopeTrace(int32_t trackId, int32_t modId, std::span<double> x,
    std::span<float> y, const engine::ScopeHistoryView* held) const {
    const auto track = rt_.findTrackAuthoring(trackId);
    const auto* mod = track ? modulatorPtr(*track, modId) : nullptr;
    if (!mod || mod->kind != ModulatorKind::Scope) return {};

    engine::ScopeTraceInfo info;
    info.zoom = mod->scopeZoom.load(std::memory_order_relaxed);
    info.windowSeconds = mod->scopeSync.load(std::memory_order_relaxed)
                             ? mod->scopeWindowBeats.load(std::memory_order_relaxed) * 60.0 / std::max(1.0, rt_.bpm())
                             : mod->scopeWindowMs.load(std::memory_order_relaxed) / 1000.0;
    if (x.empty() || y.empty()) return info;
    const bool trigger = mod->scopeTrigger.load(std::memory_order_relaxed) != 0;
    if (held) {
        prepareTrace(*held, trigger, x, y, info);
    } else {
        std::array<float, kScopeLen> values;
        std::array<float, kScopeLen> deltaSeconds;
        const auto count = static_cast<size_t>(mod->readScope(values.data(), deltaSeconds.data(), kScopeLen));
        prepareTrace({std::span(values).first(count), std::span(deltaSeconds).first(count)}, trigger, x, y, info);
    }
    return info;
}

} // namespace nota::detail

namespace nota {

int32_t Engine::Modulator::scopeHistoryCapacity() noexcept {
    return detail::kScopeLen;
}

engine::ScopeTraceInfo Engine::Modulator::scopeTrace(
    std::span<double> x, std::span<float> y, const engine::ScopeHistoryView* held) const {
    auto p = impl_.lock();
    return p ? p->runtime.automation().scopeTrace(trackId_, modId_, x, y, held) : engine::ScopeTraceInfo{};
}

} // namespace nota
