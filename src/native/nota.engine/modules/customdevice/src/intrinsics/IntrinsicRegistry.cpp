// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "intrinsics/IntrinsicRegistry.h"

#include <atomic>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>

namespace nota::customdevice {

namespace {

void jsonString(std::string& out, std::string_view s) {
    out += '"';
    for (const char ch : s) {
        if (ch == '"' || ch == '\\') {
            out += '\\';
            out += ch;
        } else if (static_cast<unsigned char>(ch) < 0x20) {
            char buf[8];
            std::snprintf(buf, sizeof buf, "\\u%04x", static_cast<unsigned>(static_cast<unsigned char>(ch)));
            out += buf;
        } else
            out += ch;
    }
    out += '"';
}

void jsonNumber(std::string& out, double v) {
    char buf[40];
    std::snprintf(buf, sizeof buf, "%.17g", std::isfinite(v) ? v : 0.0);
    out += buf;
}

const char* rateName(Rate r) {
    switch (r) {
    case Rate::Sample: return "sample";
    case Rate::Event: return "event";
    case Rate::Block: return "block";
    case Rate::Any:
    default: return "any";
    }
}

std::atomic<bool>& testSwitch() noexcept {
    static std::atomic<bool> on{[] {
#if defined(_MSC_VER)
        char* env = nullptr;
        size_t len = 0;
        const bool set =
            _dupenv_s(&env, &len, "NOTA_CUSTOM_TEST_INTRINSICS") == 0 && env != nullptr && std::strcmp(env, "1") == 0;
        std::free(env);
        return set;
#else
        const char* env = std::getenv("NOTA_CUSTOM_TEST_INTRINSICS");
        return env != nullptr && std::strcmp(env, "1") == 0;
#endif
    }()};
    return on;
}

} // namespace

void IntrinsicRegistry::enableTestIntrinsics(bool on) noexcept {
    testSwitch().store(on, std::memory_order_relaxed);
}

IntrinsicRegistry::IntrinsicRegistry() {
    registerMath(*this);
    registerSmoothing(*this);
    registerFilters(*this);
    registerOscillators(*this);
    registerDynamics(*this);
    registerTaps(*this);
    registerTesting(*this);
    registerMidi(*this);
    registerVoice(*this);
}

const IntrinsicRegistry& IntrinsicRegistry::instance() {
    static const IntrinsicRegistry registry;
    return registry;
}

bool IntrinsicRegistry::usable(uint16_t id) const noexcept {
    const auto* i = find(id);
    return i != nullptr && (!i->testOnly || testSwitch().load(std::memory_order_relaxed));
}

void IntrinsicRegistry::add(std::string_view family, std::string_view name, std::initializer_list<IntrinsicArg> args,
    uint8_t outputs, uint16_t state, uint16_t cost, Kernel kernel, std::string_view description, Rate rate,
    bool testOnly, ChunkKernel chunk) {
    Intrinsic i;
    i.id = static_cast<uint16_t>(all_.size());
    i.family = family;
    i.name = name;
    i.args = args;
    i.outputs = outputs;
    i.state = state;
    i.cost = cost;
    i.kernel = kernel;
    i.chunk = chunk;
    i.description = description;
    i.rate = rate;
    i.testOnly = testOnly;
    all_.push_back(std::move(i));
}

std::string IntrinsicRegistry::json(int32_t kind) const {
    std::string out = "[";
    bool first = true;
    for (const auto& i : all_) {
        if ((i.kinds & (1u << (kind & 3))) == 0 || (i.testOnly && !testSwitch().load(std::memory_order_relaxed)))
            continue;
        if (!first) out += ',';
        first = false;
        out += "{\"id\":" + std::to_string(i.id) + ",\"name\":";
        jsonString(out, i.name);
        out += ",\"family\":";
        jsonString(out, i.family);
        out += ",\"args\":[";
        for (size_t a = 0; a < i.args.size(); ++a) {
            if (a > 0) out += ',';
            out += "{\"name\":";
            jsonString(out, i.args[a].name);
            if (i.args[a].optional) {
                out += ",\"default\":";
                jsonNumber(out, i.args[a].def);
            }
            out += '}';
        }
        out += "],\"outputs\":" + std::to_string(i.outputs) + ",\"state\":" + std::to_string(i.state) +
               ",\"cost\":" + std::to_string(i.cost) + ",\"rate\":\"" + rateName(i.rate) + "\",\"description\":";
        jsonString(out, i.description);
        out += '}';
    }
    out += ']';
    return out;
}

} // namespace nota::customdevice
