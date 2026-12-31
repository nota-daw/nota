// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Proves the CLAP host backend compiles, links, loads, and processes audio
// without JUCE or nota_pluginhost, with zero audio-thread heap allocations.

#include "nota/plugins/PluginDescriptor.h"
#include "backends/clap/ClapHostBackend.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/IPluginHostBackend.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <cstdint>
#include <cstdlib>
#include <memory>
#include <string>
#include <string_view>
#include <utility>

#include <catch2/catch_test_macros.hpp>

#if defined(__SANITIZE_ADDRESS__)
#define NOTA_HAS_ASAN 1
#elif defined(__has_feature)
#if __has_feature(address_sanitizer)
#define NOTA_HAS_ASAN 1
#else
#define NOTA_HAS_ASAN 0
#endif
#else
#define NOTA_HAS_ASAN 0
#endif

#if !NOTA_HAS_ASAN
#include <atomic>
#include <cstddef>
#include <new>

namespace {
std::atomic<bool> g_countAllocations{false};
std::atomic<uint64_t> g_allocationCount{0};
} // namespace

void* operator new(std::size_t size) {
    if (g_countAllocations.load(std::memory_order_relaxed)) {
        g_allocationCount.fetch_add(1, std::memory_order_relaxed);
    }
    if (void* ptr = std::malloc(size ? size : 1)) return ptr;
    throw std::bad_alloc();
}

void operator delete(void* ptr) noexcept {
    std::free(ptr);
}

void operator delete(void* ptr, std::size_t) noexcept {
    std::free(ptr);
}
#endif

namespace nota::plugins {
IHostedPluginListener::~IHostedPluginListener() = default;
IHostedPluginInstance::~IHostedPluginInstance() = default;
IPluginHostBackend::~IPluginHostBackend() = default;

void PluginHostBackendRegistry::registerBackend(std::shared_ptr<IPluginHostBackend> backend) {
    backends_.push_back(std::move(backend));
}

std::shared_ptr<IPluginHostBackend> PluginHostBackendRegistry::find(std::string_view formatId) const {
    for (const auto& b : backends_) {
        if (b && b->descriptor().id == formatId) return b;
    }
    return {};
}
} // namespace nota::plugins

namespace {

TEST_CASE("CLAP host backend runs without JUCE and allocates zero bytes on audio render") {
    nota::plugins::PluginHostBackendRegistry registry;
    nota::plugins::detail::registerClapHostBackend(registry);

    const auto backend = registry.find("CLAP");
    REQUIRE(backend != nullptr);
    backend->prepareOnMainThread();
    CHECK_FALSE(backend->serviceMainThread());

    nota::plugins::PluginDescriptor synthDesc;
    synthDesc.formatName = "CLAP";
    synthDesc.format = nota::plugins::PluginFormatKind::Clap;
    synthDesc.fileOrIdentifier = NOTA_TEST_CLAP_DIR "/nota-clap-probe.clap";
    synthDesc.identifier = "CLAP:org.nota.probe.synth";
    synthDesc.isInstrument = true;

    std::string error;
    REQUIRE(backend->preloadBinary(synthDesc, error));
    auto inst = backend->createInstance(synthDesc, 48000.0, 64, &error);
    INFO(error);
    REQUIRE(inst != nullptr);

    nota::dsp::TransportInfo transport{};
    transport.bpm = 120.0;
    transport.tsNum = 4;
    transport.tsDenom = 4;
    transport.isPlaying = true;

    for (double rate : {44100.0, 48000.0}) {
        REQUIRE(inst->prepare(rate, 64));
        float left[64]{};
        float right[64]{};
        float* channels[] = {left, right};

        // Prime processing before counting allocations.
        inst->process(channels, 2, 64, nullptr, 0, &transport);

#if !NOTA_HAS_ASAN
        g_allocationCount.store(0, std::memory_order_relaxed);
        g_countAllocations.store(true, std::memory_order_relaxed);
#endif
        for (int32_t block = 1; block <= 64; ++block) {
            const nota::dsp::HostedMidiEvent on{0, 3, {0x90, 60, 100}};
            const nota::dsp::HostedMidiEvent off{block - 1, 3, {0x80, 60, 0}};
            const nota::dsp::HostedMidiEvent events[] = {on, off};
            inst->process(channels, 2, block, events, block > 1 ? 2 : 1, &transport);
            if (block > 1) {
                CHECK(left[0] == 0.25f);
                CHECK(right[block - 1] == 0.0f);
            }
        }
#if !NOTA_HAS_ASAN
        g_countAllocations.store(false, std::memory_order_relaxed);
        CHECK(g_allocationCount.load(std::memory_order_relaxed) == 0);
#endif
        inst->release();
    }
}

} // namespace
