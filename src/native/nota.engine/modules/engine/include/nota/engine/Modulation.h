// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/engine/Engine.h"
#include "nota/engine/Export.h"
#include "nota/engine/ModulationTypes.h"

#include <cstdint>
#include <memory>
#include <span>
#include <utility>

namespace nota {

namespace engine {

struct ScopeHistoryView {
    std::span<const float> values;
    std::span<const float> deltaSeconds;
};

struct ScopeTraceInfo {
    double windowSeconds = 0.0;
    int32_t count = 0;
    int32_t zoom = 1;
    bool triggered = false;
};

} // namespace engine

class NOTA_ENGINE_CORE_API Engine::Modulator {
  public:
    Modulator() = default;
    Modulator(std::weak_ptr<Engine::Impl> impl, int32_t trackId, int32_t modId) noexcept
        : impl_(std::move(impl)), trackId_(trackId), modId_(modId) {}

    int32_t trackId() const noexcept { return trackId_; }
    int32_t id() const noexcept { return modId_; }
    bool isValid() const noexcept;
    explicit operator bool() const noexcept { return isValid(); }

    int32_t kind() const;
    float get(int32_t field) const;
    void set(int32_t field, float value);
    float value() const;
    int32_t scope(float* values, float* dts, int32_t cap) const;
    static int32_t scopeHistoryCapacity() noexcept;
    // Authoring-thread read. A supplied history is laid out with the current
    // Scope settings and transport tempo, even while the recording is held.
    engine::ScopeTraceInfo scopeTrace(
        std::span<double> x, std::span<float> y, const engine::ScopeHistoryView* held = nullptr) const;
    bool remove();

    // specs/170
    int32_t replace(int32_t kind); // cables lost, or -1 when refused
    bool shape(engine::ModulatorShape& out) const;
    bool setShape(const engine::ModulatorShape& shape, std::span<const int32_t> warpsFrom);
    bool table(engine::ModulatorTable& out) const;
    bool setTable(engine::ModulatorTable table);
    float live(int32_t field) const; // as its cables move it
    double place() const;            // cycles so far
    int32_t preview(int32_t warps, std::span<float> out) const;

  private:
    std::weak_ptr<Engine::Impl> impl_;
    int32_t trackId_ = -1;
    int32_t modId_ = 0;
};

class NOTA_ENGINE_CORE_API Engine::CvLink {
  public:
    CvLink() = default;
    CvLink(std::weak_ptr<Engine::Impl> impl, int32_t trackId, int32_t index) noexcept
        : impl_(std::move(impl)), trackId_(trackId), index_(index) {}

    int32_t trackId() const noexcept { return trackId_; }
    int32_t index() const noexcept { return index_; }
    bool isValid() const noexcept;
    explicit operator bool() const noexcept { return isValid(); }

    int32_t source() const;
    int32_t sourceKind() const;
    int32_t sourceDevice() const;
    int32_t sourceParam() const;
    int32_t targetKind() const;
    int32_t targetTrack() const;
    int32_t device() const;
    int32_t param() const;
    float depth() const;
    int32_t mode() const;
    float base() const;
    void setDepth(float depth);
    void setMode(int32_t mode);
    void setBase(float base);
    bool path(int32_t* srcChain, int32_t* srcSlot, int32_t* tgtChain, int32_t* tgtSlot) const;
    bool remove();

  private:
    std::weak_ptr<Engine::Impl> impl_;
    int32_t trackId_ = -1;
    int32_t index_ = -1;
};

} // namespace nota
