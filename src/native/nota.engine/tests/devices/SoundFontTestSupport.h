// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Shared helpers for the SoundFont instrument tests (kind 21, specs/134): the state blob,
// telemetry, waiting for a file to load, rendering and measuring the output.

#pragma once

#include "fixtures/BuiltinDevices.h"
#include "nota/devices/DeviceIds.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/dsp/Instrument.h"

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <memory>
#include <string>
#include <thread>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace nota::test::sfi {

using nota::dsp::DeviceRegistry;

inline constexpr int32_t kKind = static_cast<int32_t>(nota::devices::InstrumentKind::SoundFont);
inline constexpr double kSr = 48000.0;
inline constexpr int32_t kParams = 8;
enum { Volume, Pan, Transpose, Fine, Attack, Decay, Sustain, Release };
enum { Status, Progress, Voices, Found, Bank, Program, Peak, Reason };
enum StatusCode { Empty = 0, Loading = 1, Ready = 2, Missing = 3, Unplayable = 4 };

inline void putU32(std::vector<uint8_t>& b, uint32_t v) {
    for (int i = 0; i < 4; ++i) b.push_back(static_cast<uint8_t>(v >> (8 * i)));
}

inline std::vector<float> defaults() {
    return {0.70710678f, 0.5f, 0.5f, 0.5f, 0.22378f, 0.71279f, 1.0f, 0.71279f};
}

// The Attack / Decay / Release value for a time: 0 … 3 s, log.
inline float timeValue(double seconds) {
    return static_cast<float>(std::log(seconds * 1000.0 + 1.0) / std::log(3001.0));
}

inline constexpr uint32_t kSeed = 1; // state flag: take the envelope controls from the file

inline std::vector<uint8_t> blob(const std::string& path, int32_t bank = -1, int32_t program = -1,
    const std::vector<float>& params = defaults(), uint32_t flags = kSeed) {
    std::vector<uint8_t> b{'N', 'S', 'F', '1'};
    putU32(b, 2);
    putU32(b, static_cast<uint32_t>(params.size()));
    for (float v : params) {
        uint32_t u = 0;
        std::memcpy(&u, &v, 4);
        putU32(b, u);
    }
    putU32(b, static_cast<uint32_t>(path.size()));
    b.insert(b.end(), path.begin(), path.end());
    putU32(b, static_cast<uint32_t>(bank));
    putU32(b, static_cast<uint32_t>(program));
    putU32(b, flags);
    return b;
}

inline std::shared_ptr<nota::dsp::Instrument> make() {
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    auto inst = DeviceRegistry::createInstrument(kKind);
    REQUIRE(inst != nullptr);
    inst->setSampleRate(kSr);
    return inst;
}

inline std::vector<float> tele(const nota::dsp::Instrument& inst) {
    std::vector<float> t(24, 0.0f);
    t.resize(static_cast<size_t>(inst.scopeRead(t.data(), 24)));
    return t;
}

// Waits (rendering, as the engine would) until the file has finished loading or failed.
inline int32_t settle(nota::dsp::Instrument& inst) {
    std::vector<float> buf(256 * 2);
    for (int i = 0; i < 500; ++i) {
        inst.render(buf.data(), 256);
        const auto t = tele(inst);
        const auto s = static_cast<int32_t>(t[Status]);
        if (s != Loading) {
            inst.render(buf.data(), 256); // the render that sees it ready
            return s;
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    return Loading;
}

inline std::shared_ptr<nota::dsp::Instrument> loaded(const std::string& path, int32_t bank = -1, int32_t program = -1,
    const std::vector<float>& params = defaults(), uint32_t flags = 0) {
    auto inst = make();
    const auto b = blob(path, bank, program, params, flags);
    inst->setState(b.data(), static_cast<int32_t>(b.size()));
    REQUIRE(settle(*inst) == Ready);
    return inst;
}

inline std::vector<float> renderSeconds(nota::dsp::Instrument& inst, double seconds) {
    const auto frames = static_cast<int32_t>(seconds * kSr);
    std::vector<float> out(static_cast<size_t>(frames) * 2, 0.0f);
    for (int32_t i = 0; i < frames; i += 256)
        inst.render(out.data() + static_cast<size_t>(i) * 2, std::min(256, frames - i));
    return out;
}

// Frequency of the left channel from rising zero crossings in [from, to) seconds.
inline double frequency(const std::vector<float>& st, double from, double to) {
    const auto a = static_cast<size_t>(from * kSr), b = static_cast<size_t>(to * kSr);
    int32_t n = 0;
    size_t first = 0, last = 0;
    for (size_t i = a + 1; i < b; ++i)
        if (st[(i - 1) * 2] < 0.0f && st[i * 2] >= 0.0f) {
            if (n == 0) first = i;
            last = i;
            ++n;
        }
    return n > 1 ? (n - 1) * kSr / static_cast<double>(last - first) : 0.0;
}

inline double rms(const std::vector<float>& st, int ch, double from, double to) {
    const auto a = static_cast<size_t>(from * kSr), b = static_cast<size_t>(to * kSr);
    double s = 0.0;
    for (size_t i = a; i < b; ++i)
        s += static_cast<double>(st[i * 2 + static_cast<size_t>(ch)]) * st[i * 2 + static_cast<size_t>(ch)];
    return std::sqrt(s / static_cast<double>(b - a));
}

} // namespace nota::test::sfi
