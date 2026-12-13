// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CLAP pluginhost tests: injected mock backend without SDK coupling, editor attach/detach.

#include "fixtures/FakeCatalog.h"
#include "fixtures/HostTestHelpers.h"
#include "fixtures/MockClapHostBackend.h"

#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/pluginhost/PluginHostModule.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"

#include <cmath>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#if defined(__linux__) || defined(__FreeBSD__)
#include <X11/Xlib.h>
#endif

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

using nota::test::waitLoaded;

TEST_CASE("Pluginhost: Injected custom backend without SDK coupling") {
    auto cat = std::make_shared<nota::test::FakeCatalog>();
    nota::dsp::PluginDescriptor clapDesc;
    clapDesc.identifier = "CLAP-MockSynth-1";
    clapDesc.name = "MockSynth";
    clapDesc.formatName = "CLAP";
    clapDesc.format = nota::dsp::PluginFormatKind::Clap;
    clapDesc.isInstrument = true;
    cat->addEntry(clapDesc);

    nota::pluginhost::PluginHostBackendRegistry registry;
    registry.registerBackend(std::make_shared<nota::test::MockClapHostBackend>());
    CHECK(registry.listFormats().size() == 1);
    CHECK(registry.find("CLAP") != nullptr);

    auto host = nota::pluginhost::createPluginHost(cat, &registry);
    REQUIRE(host != nullptr);
    auto inst = host->createInstrumentById(clapDesc.identifier, 48000.0, 256);
    REQUIRE(inst != nullptr);
    CHECK(waitLoaded(*host, [&] { return inst->pluginLoadState(); }));

    inst->noteOn(60, 0.8f);
    std::vector<float> audio(2 * 256, 0.0f);
    inst->render(audio.data(), 256);
    const int adapterLatency = inst->latencySamples() - 12;
    CHECK(adapterLatency == 64);
    CHECK(audio[0] == 0.0f);
    CHECK_THAT(audio[2 * static_cast<size_t>(adapterLatency)], Catch::Matchers::WithinAbs(0.1f, 1e-5f));

    using nota::test::MockClapInstance;
    // Two unison voices receive independent MPE bend, then release on their original members.
    MockClapInstance::receivedCount = 0;
    inst->eventRoute = {48 << 5, 1};
    inst->noteOn(67, 1.0f);
    inst->eventRoute = {48 << 5, 2};
    inst->noteOn(67, 1.0f);
    inst->noteExpression(67, nota::dsp::ExprBend, 48.0f);
    inst->eventRoute = {48 << 5, 1};
    inst->noteExpression(67, nota::dsp::ExprBend, -48.0f);
    inst->noteOff(67);
    inst->eventRoute = {48 << 5, 2};
    inst->noteOff(67);
    // Conventional wheel on channel 5 and bipolar CC21 on channel 16.
    inst->eventRoute = {5 | (2 << 5), 3};
    inst->noteOn(70, 1.0f);
    inst->noteExpression(70, nota::dsp::ExprBend, 1.0f);
    inst->noteOff(70);
    inst->eventRoute = {16 | (1 << 5) | (22 << 12), 4};
    inst->noteOn(72, 1.0f);
    inst->noteExpression(72, nota::dsp::ExprBend, -1.0f);
    inst->noteOff(72);
    inst->eventRoute = {};
    inst->render(audio.data(), 256);
    const auto& received = MockClapInstance::received;
    CHECK(MockClapInstance::receivedCount == 16);
    auto check = [&](size_t i, int status, int a, int b) {
        CHECK(received[i].data[0] == status);
        CHECK(received[i].data[1] == a);
        CHECK(received[i].data[2] == b);
    };
    check(0, 0x91, 67, 127);
    check(1, 0x92, 67, 127);
    check(2, 0xe2, 127, 127);
    check(3, 0xe1, 0, 0);
    check(4, 0x81, 67, 0);
    check(5, 0xe1, 0, 64);
    check(6, 0x82, 67, 0);
    check(7, 0xe2, 0, 64);
    check(8, 0x94, 70, 127);
    check(9, 0xe4, 127, 95);
    check(11, 0xe4, 0, 64);
    check(12, 0x9f, 72, 127);
    check(13, 0xbf, 21, 0);
    check(15, 0xbf, 21, 64);

    MockClapInstance::receivedCount = 0;
    inst->eventRoute = {48 << 5, 5};
    inst->noteOn(69, 1.0f);
    inst->eventRoute = {};
    inst->noteOff(69); // graph switch synthesizes an untagged release
    inst->render(audio.data(), 256);
    CHECK(MockClapInstance::receivedCount == 3);
    check(0, 0x91, 69, 127);
    check(1, 0x81, 69, 0);
    check(2, 0xe1, 0, 64);

    inst->pluginParamSet(0, 0.75f);
    CHECK(inst->lastTouchedPluginParam() == 0);
    auto cloned = inst->clone();
    REQUIRE(cloned != nullptr);
    CHECK(waitLoaded(*host, [&] { return cloned->pluginLoadState(); }));
    CHECK_THAT(cloned->pluginParamGet(0), Catch::Matchers::WithinAbs(0.75f, 1e-5f));

    auto fx = host->createEffectById(clapDesc.identifier, 48000.0, 256);
    REQUIRE(fx != nullptr);
    CHECK(waitLoaded(*host, [&] { return fx->pluginLoadState(); }));
    fx->pluginParamSet(0, 0.25f);
    std::vector<float> fxBuf(2 * 128, 0.8f);
    fx->process(fxBuf.data(), 128);
    CHECK(fxBuf[0] == 0.0f);
    CHECK_THAT(fxBuf[2 * static_cast<size_t>(adapterLatency)], Catch::Matchers::WithinAbs(0.2f, 1e-5f));

    if (nota::test::hasDesktopDisplay()) {
        nota::test::MockClapInstance::EditorCounters counters;
        nota::pluginhost::PluginHostBackendRegistry edRegistry;
        edRegistry.registerBackend(std::make_shared<nota::test::MockClapHostBackend>(true, &counters));
        auto edHost = nota::pluginhost::createPluginHost(cat, &edRegistry);
        REQUIRE(edHost != nullptr);
        auto edInst = edHost->createInstrumentById(clapDesc.identifier, 48000.0, 256);
        REQUIRE(edInst != nullptr);
        CHECK(waitLoaded(*edHost, [&] { return edInst->pluginLoadState(); }));

#if defined(__linux__) || defined(__FreeBSD__)
        const std::unique_ptr<Display, decltype(&XCloseDisplay)> display(XOpenDisplay(nullptr), XCloseDisplay);
        REQUIRE(display != nullptr);
#endif
        for (int openCount = 1; openCount <= 2; ++openCount) {
            edInst->openEditor();
            CHECK(edInst->editorOpen());
            CHECK(counters.attachCount == openCount);
            CHECK(counters.lastParentHandle != nullptr);
#if defined(__linux__) || defined(__FreeBSD__)
            // A non-null XID can refer to a window destroyed during desktop peer recreation.
            const auto parentWindow = reinterpret_cast<Window>(counters.lastParentHandle);
            XWindowAttributes attributes{};
            CHECK(XGetWindowAttributes(display.get(), parentWindow, &attributes) != 0);
            // The window manager may still be mapping the top-level ancestor.
            CHECK(attributes.map_state != IsUnmapped);
#endif
            edInst->closeEditor();
            CHECK(!edInst->editorOpen());
            CHECK(counters.detachCount == openCount);
        }
    } else {
        INFO("no desktop display; native editor attach/detach skipped");
        SKIP();
    }
}

} // namespace
