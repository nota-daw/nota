// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// IntrinsicRegistry — the library a device program calls (research R16): an OOP registry of
// intrinsics, each with a name, its arguments (some with defaults), its outputs, the state a
// call site keeps, a rate, a static cost and a kernel. Families register themselves in a
// fixed order; an intrinsic's id is its place in that order, so ids only ever get appended.
// The managed compiler reads the catalogue as JSON, so the editor, the checker and the engine
// always agree.

#pragma once

#include <cstdint>
#include <initializer_list>
#include <string>
#include <string_view>
#include <vector>

namespace nota::customdevice {

/// A sample an instrument loaded into one of its slots (nota_engine_custom_buffer_set).
struct SampleView {
    const float* data = nullptr; // channel-major: channel k starts at data + k * frames
    int64_t frames = 0;
    int32_t channels = 0;
    double rate = 48000.0;
};

/// What a kernel may read besides its arguments and its state. Real-time safe.
struct IntrinsicContext {
    double sampleRate = 48000.0;
    void (*tapWrite)(void* user, int32_t tap, float value) noexcept = nullptr;
    void* tapUser = nullptr;
    const SampleView* samples = nullptr; // kMaxSamples of them (instruments), or null
};

using Kernel = void (*)(const double* in, double* out, double* state, const IntrinsicContext& ctx) noexcept;

// Optional planar kernel. Inputs and outputs may alias, as in the scalar interpreter.
using ChunkKernel = void (*)(
    const double* in, double* out, double* state, const IntrinsicContext& ctx, int32_t n) noexcept;

struct IntrinsicArg {
    std::string_view name;
    double def = 0.0;
    bool optional = false;
};

enum class Rate : uint8_t { Any = 0, Sample = 1, Event = 2, Block = 3 };

struct Intrinsic {
    uint16_t id = 0;
    std::string_view name;
    std::string_view family;
    std::vector<IntrinsicArg> args;
    uint8_t outputs = 1;
    uint16_t state = 0;
    Rate rate = Rate::Any;
    uint16_t cost = 1;
    uint8_t kinds = 0b111; // bit 0 audio, 1 MIDI, 2 instrument
    bool testOnly = false; // listed and accepted only with NOTA_CUSTOM_TEST_INTRINSICS=1
    std::string_view description;
    Kernel kernel = nullptr;
    ChunkKernel chunk = nullptr;

    uint8_t inputs() const noexcept { return static_cast<uint8_t>(args.size()); }
};

class IntrinsicRegistry {
  public:
    static const IntrinsicRegistry& instance();

    const Intrinsic* find(uint16_t id) const noexcept { return id < all_.size() ? &all_[id] : nullptr; }
    const Intrinsic* findByName(std::string_view name) const noexcept {
        for (const auto& i : all_)
            if (i.name == name) return &i;
        return nullptr;
    }
    /// Whether a program may call `id` (test-only intrinsics need the switch below).
    bool usable(uint16_t id) const noexcept;
    /// Accept test-only intrinsics (NOTA_CUSTOM_TEST_INTRINSICS=1 sets it at start-up).
    static void enableTestIntrinsics(bool on) noexcept;
    const std::vector<Intrinsic>& all() const noexcept { return all_; }
    std::string json(int32_t kind) const;

    /// Used by the family files while the registry is built.
    void add(std::string_view family, std::string_view name, std::initializer_list<IntrinsicArg> args, uint8_t outputs,
        uint16_t state, uint16_t cost, Kernel kernel, std::string_view description, Rate rate = Rate::Any,
        bool testOnly = false, ChunkKernel chunk = nullptr);

  private:
    IntrinsicRegistry();
    std::vector<Intrinsic> all_;
};

// The families, in registration order. Append new families at the end only.
void registerMath(IntrinsicRegistry& r);
void registerSmoothing(IntrinsicRegistry& r);
void registerFilters(IntrinsicRegistry& r);
void registerOscillators(IntrinsicRegistry& r);
void registerDynamics(IntrinsicRegistry& r);
void registerTaps(IntrinsicRegistry& r);
void registerTesting(IntrinsicRegistry& r);
void registerMidi(IntrinsicRegistry& r);
void registerVoice(IntrinsicRegistry& r);

} // namespace nota::customdevice
