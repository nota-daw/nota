// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// CLAP pluginhost tests: injected mock backend without SDK coupling, editor attach/detach.

#include "nota/plugins/PluginDescriptor.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "fixtures/FakeCatalog.h"
#include "fixtures/HostTestHelpers.h"
#include "fixtures/MockClapHostBackend.h"

#include "nota/core/DynamicModule.h"
#include "nota/core/Utf8Path.h"
#include "nota/devices/DeviceIds.h"
#include "nota/devices/Register.h"
#include "nota/devices/racks/RackDevice.h"
#include "nota/devices/racks/RackInstrument.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/dsp/MidiTypes.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/MidiControllerTypes.h"
#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/PluginHostImpl.h"
#include "nota/plugins/PluginSystem.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <filesystem>
#include <memory>
#include <string>
#include <system_error>
#include <utility>
#include <vector>

#if defined(__linux__) || defined(__FreeBSD__)
#include <X11/Xlib.h>
#endif

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

using nota::test::waitLoaded;

TEST_CASE("Hosted note routes survive MIDI transformations and scheduled releases") {
    nota::devices::registerBuiltinDevices();
    using Kind = nota::devices::MidiEffectKind;
    for (auto kind : {Kind::MidiRandom, Kind::MidiNoteLength, Kind::Arpeggiator, Kind::MidiScale, Kind::MidiVelocity}) {
        CAPTURE(static_cast<int32_t>(kind));
        auto effect = nota::dsp::DeviceRegistry::createMidiEffect(static_cast<int32_t>(kind));
        REQUIRE(effect);
        effect->setSampleRate(48000, 256);
        if (kind == Kind::MidiRandom) {
            effect->setParam(0, 1.0f); // always randomize
            effect->setParam(3, 1.0f); // include timing
        }
        const nota::dsp::NoteRoute route{48 << 5, 1234};
        int starts = 0, ends = 0;
        for (int i = 0; i < 500; ++i) {
            const nota::dsp::MidiEv input{0, i == 0, 60, i == 0 ? 0.9f : 0.0f, 1.0f, route};
            nota::dsp::MidiEv events[64];
            int count = 0;
            effect->process(
                &input, (i == 0 || i == 94) ? 1 : 0, events, count, 64, 256, i * 256.0 / 24000, 24000, true);
            for (int j = 0; j < count; ++j) {
                REQUIRE(events[j].route.packed == route.packed);
                REQUIRE(events[j].route.noteId == route.noteId);
                if (events[j].on) ++starts;
                else
                    ++ends;
            }
        }
        CHECK(starts > 0);
        CHECK(ends > 0);
    }
}

TEST_CASE("Pluginhost: Injected custom backend without SDK coupling") {
    auto cat = std::make_shared<nota::test::FakeCatalog>();
    nota::plugins::PluginDescriptor clapDesc;
    clapDesc.identifier = "CLAP-MockSynth-1";
    clapDesc.name = "MockSynth";
    clapDesc.formatName = "CLAP";
    clapDesc.format = nota::plugins::PluginFormatKind::Clap;
    clapDesc.isInstrument = true;
    cat->addEntry(clapDesc);

    nota::plugins::PluginHostBackendRegistry registry;
    auto backend = std::make_shared<nota::test::MockClapHostBackend>();
    registry.registerBackend(backend);
    CHECK(registry.listFormats().size() == 1);
    CHECK(registry.find("CLAP") != nullptr);

    auto host = nota::plugins::createPluginHost(cat, &registry);
    REQUIRE(host != nullptr);
    backend->latencyChanged = true;
    CHECK(host->servicePluginLoads().latencyChanged);
    CHECK_FALSE(host->servicePluginLoads().latencyChanged);
    auto inst = host->createInstrumentById(clapDesc.identifier, 48000.0, 256);
    REQUIRE(inst != nullptr);
    CHECK(waitLoaded(*host, [&] { return inst->pluginLoadState(); }));
    CHECK(backend->preparations == 1);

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

    // The engine compares these channels before suppressing a Remote pedal release (#1158).
    CHECK(inst->controllerChannel(0) == 1);
    CHECK(inst->controllerChannel(1) == 1);
    CHECK(inst->controllerChannel(2) == 2);
    CHECK(inst->controllerChannel(16) == 16);
    for (int pedal : {64, 66}) {
        MockClapInstance::receivedCount = 0;
        for (float value : {1.0f, 0.0f}) {
            for (int channel : {1, 2}) {
                inst->eventChannel = channel;
                inst->controller(pedal, value);
            }
        }
        inst->eventChannel = 0;
        inst->render(audio.data(), 256);
        REQUIRE(MockClapInstance::receivedCount == 4);
        check(0, 0xb0, pedal, 127);
        check(1, 0xb1, pedal, 127);
        check(2, 0xb0, pedal, 0);
        check(3, 0xb1, pedal, 0);
    }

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

    // A preview replaces its curve and can change the bend range and target
    // without retriggering the key. Neutralize the previous controller.
    MockClapInstance::receivedCount = 0;
    inst->eventRoute = {48 << 5, 6};
    inst->noteOn(65, 1.0f);
    inst->noteExpression(65, nota::dsp::ExprBend, 48.0f);
    inst->eventRoute = {(2 << 5) | (22 << 12), 6};
    inst->noteExpression(65, nota::dsp::ExprBend, -2.0f);
    inst->noteOff(65);
    inst->render(audio.data(), 256);
    REQUIRE(MockClapInstance::receivedCount == 6);
    check(0, 0x91, 65, 127);
    check(1, 0xe1, 127, 127);
    check(2, 0xe1, 0, 64);
    check(3, 0xb1, 21, 0);
    check(4, 0x81, 65, 0);
    check(5, 0xb1, 21, 64);

    // Repeating a key while the pedal holds its previous voice needs a fresh member.
    MockClapInstance::receivedCount = 0;
    inst->eventRoute = {48 << 5, 7};
    inst->noteOn(67, 1.0f);
    inst->noteExpression(67, nota::dsp::ExprBend, 48.0f);
    inst->controller(nota::dsp::kCtlSustain, 1.0f);
    inst->noteOff(67);
    inst->noteOn(67, 1.0f);
    inst->noteExpression(67, nota::dsp::ExprBend, -48.0f);
    inst->render(audio.data(), 256);
    REQUIRE(MockClapInstance::receivedCount == 6);
    check(2, 0xb0, 64, 127);
    check(3, 0x81, 67, 0);
    check(4, 0x92, 67, 127);
    check(5, 0xe2, 0, 0);
    inst->controller(nota::dsp::kCtlSustain, 0.0f);
    inst->noteOff(67);
    inst->render(audio.data(), 256);
    REQUIRE(MockClapInstance::receivedCount == 10);
    check(6, 0xb0, 64, 0);
    check(7, 0xe1, 0, 64);
    check(8, 0x82, 67, 0);
    check(9, 0xe2, 0, 64);

    // A solo receiver listens only on channel 5. The pedal holds the first
    // note, but the next key takes over that channel's shared pitch wheel.
    MockClapInstance::receivedCount = 0;
    inst->eventRoute = {5 | (2 << 5), 9};
    inst->noteOn(60, 1.0f);
    inst->noteExpression(60, nota::dsp::ExprBend, 2.0f);
    inst->controller(nota::dsp::kCtlSustain, 1.0f);
    inst->noteOff(60);
    inst->render(audio.data(), 256);
    REQUIRE(MockClapInstance::receivedCount == 5);
    check(0, 0x94, 60, 127);
    check(1, 0xe4, 127, 127);
    check(3, 0xb4, 64, 127);
    check(4, 0x84, 60, 0);
    inst->eventRoute = {5 | (2 << 5), 10};
    inst->noteOn(62, 1.0f);
    inst->noteExpression(62, nota::dsp::ExprBend, -2.0f);
    inst->controller(nota::dsp::kCtlSustain, 0.0f);
    inst->noteOff(62);
    inst->render(audio.data(), 256);
    REQUIRE(MockClapInstance::receivedCount == 12);
    check(5, 0xe4, 0, 64);
    check(6, 0x94, 62, 127);
    check(7, 0xe4, 0, 0);
    check(8, 0xb0, 64, 0);
    check(9, 0xb4, 64, 0);
    check(10, 0x84, 62, 0);
    check(11, 0xe4, 0, 64);

    // The master pedal was copied to a conventional route. Releasing either
    // holder must leave the note and its pitch bend intact until both let go.
    for (int first : {0, 5}) {
        MockClapInstance::receivedCount = 0;
        inst->eventRoute = {5 | (2 << 5), 13};
        inst->noteOn(60, 1.0f);
        inst->controller(nota::dsp::kCtlSustain, 1.0f);
        inst->noteOff(60);
        inst->eventChannel = 5;
        inst->controller(nota::dsp::kCtlSustain, 1.0f);
        inst->eventChannel = first;
        inst->controller(nota::dsp::kCtlSustain, 0.0f);
        inst->render(audio.data(), 256);
        REQUIRE(MockClapInstance::receivedCount == (first == 0 ? 6 : 5));
        inst->eventChannel = first == 0 ? 5 : 0;
        inst->controller(nota::dsp::kCtlSustain, 0.0f);
        inst->eventChannel = 0;
        inst->render(audio.data(), 256);
        REQUIRE(MockClapInstance::receivedCount == 8);
        check(5, 0xb0, 64, 0);
        check(6, 0xb4, 64, 0);
        check(7, 0xe4, 0, 64);
    }

    // On channel 1 a fallback sounds, but loses its controller mapping.
    MockClapInstance::receivedCount = 0;
    inst->eventRoute = {1 | (2 << 5) | (22 << 12), 11};
    inst->noteOn(63, 1.0f);
    inst->controller(nota::dsp::kCtlSustain, 1.0f);
    inst->noteOff(63);
    inst->eventRoute = {1 | (2 << 5) | (22 << 12), 12};
    inst->noteOn(63, 1.0f);
    inst->noteExpression(63, nota::dsp::ExprBend, 2.0f);
    inst->noteOff(63);
    inst->controller(nota::dsp::kCtlSustain, 0.0f);
    inst->render(audio.data(), 256);
    REQUIRE(MockClapInstance::receivedCount == 9);
    check(3, 0xb0, 21, 64);
    check(4, 0x90, 63, 127);
    check(5, 0xb0, 21, 127);
    check(6, 0x80, 63, 0);
    check(7, 0xb0, 64, 0);
    check(8, 0xb0, 21, 64);

    // Exercise a real Chord device in front of the hosted instrument, including
    // the bypass and the default 30 ms strum crossing a block boundary.
    nota::devices::registerBuiltinDevices();
    auto chord =
        nota::dsp::DeviceRegistry::createMidiEffect(static_cast<int32_t>(nota::devices::MidiEffectKind::MidiChord));
    REQUIRE(chord);
    chord->setSampleRate(48000, 256);
    const nota::dsp::NoteRoute route{48 << 5, 8};
    nota::dsp::MidiEv key{0, true, 60, 1.0f, 2.0f, route};
    nota::dsp::MidiEv events[16];
    int count = 0;
    chord->setBypassed(true);
    chord->process(&key, 1, events, count, 16, 256, 0.0, 24000.0, true);
    REQUIRE(count == 1);
    CHECK(events[0].route.noteId == route.noteId);
    CHECK(events[0].route.packed == route.packed);
    chord->setBypassed(false);
    MockClapInstance::receivedCount = 0;
    for (int block = 0; block < 6; ++block) {
        chord->process(&key, block == 0 ? 1 : 0, events, count, 16, 256, block * 256.0 / 24000, 24000, true);
        for (int j = 0; j < count; ++j) {
            inst->eventRoute = events[j].route;
            inst->noteOn(events[j].pitch, events[j].vel);
        }
    }
    inst->eventRoute = route;
    inst->noteExpression(60, nota::dsp::ExprBend, 48.0f);
    inst->render(audio.data(), 256);
    REQUIRE(MockClapInstance::receivedCount == 4);
    check(0, 0x91, 60, 127);
    check(1, 0x92, 64, 127);
    check(2, 0xe1, 127, 127);
    check(3, 0xe2, 127, 127);
    key.on = false;
    chord->process(&key, 1, events, count, 16, 256, 0.064, 24000, true);
    REQUIRE(count == 2);
    for (int j = 0; j < count; ++j) {
        CHECK_FALSE(events[j].on);
        CHECK(events[j].route.noteId == route.noteId);
        inst->eventRoute = events[j].route;
        inst->noteOff(events[j].pitch);
    }
    inst->eventRoute = {};
    inst->render(audio.data(), 256);
    REQUIRE(MockClapInstance::receivedCount == 8);
    check(4, 0x81, 60, 0);
    check(6, 0x82, 64, 0);

    // allNotesOff() must emit one explicit Note-Off (0x80 | ch) per held attack on each channel
    // (including overlapping attacks on the same channel and pitch) before CC 123 fallback.
    inst->allNotesOff();
    inst->render(audio.data(), 256);
    MockClapInstance::receivedCount = 0;
    inst->eventChannel = 1;
    inst->noteOn(60, 0.8f);
    inst->noteOn(60, 0.6f); // overlapping attack on the same channel and pitch
    inst->noteOn(64, 0.7f);
    inst->eventChannel = 4;
    inst->noteOn(67, 0.9f);
    inst->eventChannel = 1;
    inst->render(audio.data(), 256);
    REQUIRE(MockClapInstance::receivedCount == 4);
    MockClapInstance::receivedCount = 0;
    inst->allNotesOff();
    inst->render(audio.data(), 256);
    int ch0_60_offs = 0, ch0_64_offs = 0, ch3_67_offs = 0;
    bool sawCc123Ch0 = false, sawCc123Ch3 = false;
    for (size_t i = 0; i < MockClapInstance::receivedCount; ++i) {
        const auto& ev = MockClapInstance::received[i];
        if (ev.data[0] == 0x80 && ev.data[1] == 60) ++ch0_60_offs;
        if (ev.data[0] == 0x80 && ev.data[1] == 64) ++ch0_64_offs;
        if (ev.data[0] == 0x83 && ev.data[1] == 67) ++ch3_67_offs;
        if (ev.data[0] == 0xB0 && ev.data[1] == 123) sawCc123Ch0 = true;
        if (ev.data[0] == 0xB3 && ev.data[1] == 123) sawCc123Ch3 = true;
    }
    CHECK(ch0_60_offs == 2);
    CHECK(ch0_64_offs == 1);
    CHECK(ch3_67_offs == 1);
    CHECK(sawCc123Ch0);
    CHECK(sawCc123Ch3);
    // A second allNotesOff() after counts were cleared must not emit duplicate note-offs.
    MockClapInstance::receivedCount = 0;
    inst->allNotesOff();
    inst->render(audio.data(), 256);
    for (size_t i = 0; i < MockClapInstance::receivedCount; ++i) {
        CHECK((MockClapInstance::received[i].data[0] & 0xF0u) != 0x80u);
    }

    inst->pluginParamSet(0, 0.75f);
    CHECK(inst->lastTouchedPluginParam() == 0);
    auto cloned = inst->clone();
    REQUIRE(cloned != nullptr);
    CHECK(waitLoaded(*host, [&] { return cloned->pluginLoadState(); }));
    CHECK(backend->preparations == 2);
    CHECK_THAT(cloned->pluginParamGet(0), Catch::Matchers::WithinAbs(0.75f, 1e-5f));

    auto fx = host->createEffectById(clapDesc.identifier, 48000.0, 256);
    REQUIRE(fx != nullptr);
    CHECK(waitLoaded(*host, [&] { return fx->pluginLoadState(); }));
    CHECK(backend->preparations == 3);

    const auto missing = host->createMissingEffect("CLAP-Rescanned", "Rescanned", 48000.0, 256);
    REQUIRE(missing);
    CHECK(missing->pluginLoadState() == static_cast<int32_t>(nota::dsp::PluginLoadState::Failed));
    CHECK(backend->preparations == 3);
    auto rescanned = clapDesc;
    rescanned.identifier = "CLAP-Rescanned";
    rescanned.isInstrument = false;
    cat->addEntry(rescanned);
    missing->pluginLoadAction(static_cast<int32_t>(nota::dsp::PluginLoadAction::Retry));
    REQUIRE(waitLoaded(*host, [&] { return missing->pluginLoadState(); }));
    CHECK(backend->preparations == 4);

    const auto missingInst = host->createMissingInstrument("CLAP-Rescanned-Inst", "Rescanned", 48000.0, 256);
    REQUIRE(missingInst);
    CHECK(missingInst->pluginLoadState() == static_cast<int32_t>(nota::dsp::PluginLoadState::Failed));
    auto rescannedInst = clapDesc;
    rescannedInst.identifier = "CLAP-Rescanned-Inst";
    cat->addEntry(rescannedInst);
    missingInst->pluginLoadAction(static_cast<int32_t>(nota::dsp::PluginLoadAction::Retry));
    REQUIRE(waitLoaded(*host, [&] { return missingInst->pluginLoadState(); }));
    CHECK(backend->preparations == 5);

    fx->pluginParamSet(0, 0.25f);
    std::vector<float> fxBuf(2 * 128, 0.8f);
    fx->process(fxBuf.data(), 128);
    CHECK(fxBuf[0] == 0.0f);
    CHECK_THAT(fxBuf[2 * static_cast<size_t>(adapterLatency)], Catch::Matchers::WithinAbs(0.2f, 1e-5f));

    if (nota::test::hasDesktopDisplay()) {
        nota::test::MockClapInstance::EditorCounters counters;
        nota::plugins::PluginHostBackendRegistry edRegistry;
        edRegistry.registerBackend(std::make_shared<nota::test::MockClapHostBackend>(true, &counters));
        auto edHost = nota::plugins::createPluginHost(cat, &edRegistry);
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

#ifdef NOTA_TEST_CLAP_DIR
namespace {
// Keep the probe mapped across Catch2 sections. On macOS, ASan can register clap_entry
// twice when the same instrumented binary is unloaded and reopened at the same address.
// Each section still creates, initializes and tears down its own CLAP instances.
struct ClapProbeFixture {
    const std::string probePath = NOTA_TEST_CLAP_DIR "/nota-clap-probe.clap";
    nota::core::DynamicModule binary;
    std::string loadError;
    ClapProbeFixture() { binary.open(probePath, nota::core::isDirectoryUtf8(probePath), loadError); }
};
} // namespace

TEST_CASE_PERSISTENT_FIXTURE(
    ClapProbeFixture, "CLAP factory loads both products independently and preserves sample offsets") {
    INFO(loadError);
    REQUIRE(binary.isLoaded());
    using namespace nota::plugins;
    registerBuiltinHostBackends();
    auto backend = PluginHostBackendRegistry::instance().find("CLAP");
    REQUIRE(backend);
    nota::plugins::PluginDescriptor d;
    d.formatName = "CLAP";
    d.format = nota::plugins::PluginFormatKind::Clap;
    d.fileOrIdentifier = probePath;
    d.identifier = "CLAP:org.nota.probe.synth";
    d.isInstrument = true;
    std::string err;
    auto inst = backend->createInstance(d, 48000, 64, &err);
    INFO(err);
    REQUIRE(inst);
    REQUIRE(inst->prepare(48000, 64));
    d.identifier = "CLAP:org.nota.probe.gain";
    d.isInstrument = false;
    auto fx = backend->createInstance(d, 48000, 64, &err);
    REQUIRE(fx);
    REQUIRE(fx->prepare(48000, 64));
    CHECK(fx->latencySamples() == 17);
    float l[64]{}, r[64]{};
    float* channels[] = {l, r};
    const nota::dsp::HostedMidiEvent events[] = {{1, 3, {0x90, 60, 100}}, {4, 3, {0x80, 60, 0}}};
    inst->process(channels, 2, 64, events, 2, nullptr);
    CHECK(l[0] == 0.0f);
    CHECK(l[1] == 0.25f);
    CHECK(r[4] == 0.0f);
    fx->process(channels, 2, 64, nullptr, 0, nullptr);
    CHECK(l[17] == 0.0f);
    CHECK(l[18] == 0.25f);
    CHECK(r[21] == 0.0f);
    CHECK(fx->paramId(0) == "123456");
    fx->paramSet(0, 0.25f);
    auto bytes = fx->getState();
    REQUIRE_FALSE(bytes.empty());
    inst->setState(bytes.data(), static_cast<int32_t>(bytes.size()));
    CHECK(inst->paramGet(0) == 0.25f);
    CHECK_FALSE(inst->restoreState(bytes.data(), 1));
    CHECK(inst->paramGet(0) == 0.25f);

    SECTION("native note ports defer note-off until the matching pedal is released") {
        const nota::dsp::HostedMidiEvent pedal[] = {{0, 3, {0x90, 60, 90}}, {1, 3, {0xb0, 64, 127}},
            {2, 3, {0x80, 60, 0}}, {3, 3, {0xb1, 64, 0}}, {7, 3, {0xb0, 64, 0}}};
        inst->process(channels, 2, 64, pedal, 5, nullptr);
        CHECK(l[6] == 0.125f);
        CHECK(l[7] == 0.0f);
    }

    SECTION("a sleeping synth receives playback start without notes") {
        nota::dsp::TransportInfo t{};
        inst->paramSet(1, 0.0f);
        inst->process(channels, 2, 64, nullptr, 0, &t);
        CHECK(l[0] == 0.0f);
        t.isPlaying = true;
        inst->process(channels, 2, 64, nullptr, 0, &t);
        CHECK(l[0] == 0.125f);
    }

    auto loadProbe = [&] {
        auto catalog = std::make_shared<nota::test::FakeCatalog>();
        catalog->addEntry(d);
        auto host = createPluginHost(catalog);
        auto effect = host->createEffectById(d.identifier, 48000, 64);
        return std::pair{std::move(host), std::move(effect)};
    };

    SECTION("a rejected patch survives another load attempt") {
        auto [host, effect] = loadProbe();
        REQUIRE(effect);
        const std::vector<uint8_t> invalid{0x42};
        effect->setState(invalid.data(), 1);
        const auto failed = static_cast<int32_t>(nota::dsp::PluginLoadState::Failed);
        auto waitFailed = [&] {
            return waitLoaded(*host, [&] { return effect->pluginLoadState() == failed ? 0 : 1; });
        };
        REQUIRE(waitFailed());
        CHECK(effect->getState() == invalid);
        effect->pluginLoadAction(static_cast<int32_t>(nota::dsp::PluginLoadAction::Retry));
        REQUIRE(waitFailed());
        CHECK(effect->getState() == invalid);
    }

    SECTION("a refused save keeps the live effect in memory") {
        auto [host, effect] = loadProbe();
        REQUIRE(effect);
        REQUIRE(waitLoaded(*host, [&] { return effect->pluginLoadState(); }));
        effect->pluginParamSet(0, 0.0f);
        REQUIRE(effect->setPluginResident(false) == nota::dsp::PluginResidency::ReleaseDue);
        CHECK_FALSE(effect->releasePlugin());
        effect->setPluginResident(true);
        CHECK(effect->pluginParamGet(0) == 0.0f);
    }

    SECTION("nested rack capture is atomic with and without editor previews") {
        auto [host, effect] = loadProbe();
        REQUIRE(effect);
        REQUIRE(waitLoaded(*host, [&] { return effect->pluginLoadState(); }));
        auto inner = std::make_shared<nota::devices::RackDevice>();
        REQUIRE(inner->addChainDeviceInstance(inner->addChain(-1), effect) >= 0);
        auto outer = std::make_unique<nota::devices::RackInstrument>();
        REQUIRE(outer->addChainDeviceInstance(outer->addChain(-1), inner) >= 0);
        std::vector<uint8_t> saved;
        REQUIRE(outer->tryGetState(saved));
        REQUIRE_FALSE(saved.empty());
        auto previous = saved;
        effect->pluginParamSet(0, 0.0f);
        CHECK_FALSE(outer->tryGetState(saved));
        CHECK_FALSE(outer->tryGetState(saved, false));
        CHECK(saved == previous);
        CHECK_FALSE(outer->clone());
        CHECK_FALSE(effect->clone());
        effect->pluginParamSet(0, 0.5f);
        CHECK(outer->tryGetState(saved));
        CHECK(outer->tryGetState(saved, false));
    }

    SECTION("a failed live effect can retry after the graph has retired its render") {
        auto [host, effect] = loadProbe();
        REQUIRE(effect);
        REQUIRE(waitLoaded(*host, [&] { return effect->pluginLoadState(); }));
        effect->pluginParamSet(0, 0.0f);
        effect->pluginParamSet(1, 0.0f);
        float input[512]{};
        effect->process(input, 256);
        host->servicePluginLoads();
        REQUIRE(effect->pluginLoadState() == static_cast<int32_t>(nota::dsp::PluginLoadState::Failed));
        const auto patch = effect->getState();
        REQUIRE_FALSE(patch.empty());
        effect->pluginLoadAction(static_cast<int32_t>(nota::dsp::PluginLoadAction::Retry));
        REQUIRE(effect->setPluginResident(true) == nota::dsp::PluginResidency::ReleaseDue);
        REQUIRE(effect->releasePlugin());
        REQUIRE(waitLoaded(*host, [&] { return effect->pluginLoadState(); }));
        CHECK(effect->getState() == patch);
    }

    SECTION("a rejected save is different from a missing state extension") {
        fx->paramSet(0, 0.0f);
        auto saved = bytes;
        CHECK_FALSE(fx->tryGetState(saved));
        CHECK(saved == bytes);
        fx->paramSet(0, 0.5f);
        REQUIRE(fx->tryGetState(saved));
        CHECK_FALSE(saved.empty());
    }

    SECTION("a restart changes reported latency on the control thread") {
        auto host = createPluginHost(std::make_shared<nota::test::FakeCatalog>());
        fx->paramSet(0, 1.0f);
        fx->process(channels, 2, 64, nullptr, 0, nullptr);
        CHECK(fx->latencySamples() == 17);
        PluginHostBackendRegistry isolated;
        const auto other = createPluginHost(nullptr, &isolated);
        CHECK_FALSE(other->servicePluginLoads().latencyChanged);
        CHECK(fx->latencySamples() == 17);
        CHECK(host->servicePluginLoads().latencyChanged);
        CHECK(fx->latencySamples() == 113);
        CHECK_FALSE(host->servicePluginLoads().latencyChanged);
    }

    SECTION("a stopped editor gesture reaches the host once through callback and flush") {
        struct Listener final : IHostedPluginListener {
            int begins = 0, values = 0, ends = 0;
            void onGestureBegin(int32_t index) override {
                if (index == 0) ++begins;
            }
            void onParameterChanged(int32_t index, float value) override {
                if (index == 0 && value == 0.75f) ++values;
            }
            void onGestureEnd(int32_t index) override {
                if (index == 0) ++ends;
            }
        } listener;
        auto host = createPluginHost(std::make_shared<nota::test::FakeCatalog>());
        inst->setListener(&listener);
        REQUIRE(inst->openEditorWindow({}));
        for (int i = 0; i < 3; ++i) host->servicePluginLoads();
        CHECK(listener.begins == 1);
        CHECK(listener.values == 1);
        CHECK(listener.ends == 1);
        CHECK(inst->paramGet(0) == 0.75f);
        inst->setListener(nullptr);
        inst->detachNativeEditor();
    }

    SECTION("the floating editor closes once per session and the effect has no GUI") {
        CHECK_FALSE(fx->hasEditor());
        CHECK_FALSE(fx->openEditorWindow({}));
        int closed = 0;
        for (int i = 1; i <= 10; ++i) {
            REQUIRE(inst->openEditorWindow([&closed] { ++closed; }));
            inst->detachNativeEditor();
            inst->detachNativeEditor();
            CHECK(closed == i);
        }
    }

    SECTION("removing an open instance cancels its pending main-thread callback") {
        auto host = createPluginHost(std::make_shared<nota::test::FakeCatalog>());
        int closed = 0;
        REQUIRE(inst->openEditorWindow([&closed] { ++closed; }));
        inst.reset();
        host->servicePluginLoads();
        CHECK(closed == 1);
        return;
    }

    SECTION("stepped parameters filter non-automatable controls and survive rescan reorder, addition, or removal") {
        struct Listener final : IHostedPluginListener {
            int timingChanges = 0;
            int paramChanges = 0;
            int32_t lastParamCount = 0;
            void onParameterChanged(int32_t, float) override {}
            void onGestureBegin(int32_t) override {}
            void onGestureEnd(int32_t) override {}
            void onTimingChanged() override { ++timingChanges; }
            void onParametersChanged(int32_t count) override {
                ++paramChanges;
                lastParamCount = count;
            }
        } listener;
        auto host = createPluginHost(std::make_shared<nota::test::FakeCatalog>());
        fx->setListener(&listener);
        CHECK(fx->paramCount() == 2);
        CHECK(fx->paramId(0) == "123456");
        CHECK(fx->paramId(1) == "234567");
        CHECK(fx->paramIndexOfId("345678") < 0);
        CHECK(fx->paramIndexOfId("456789") < 0);

        // Stepped value rounds cleanly to integer steps 0..3, appends param 567890, and grows tail.
        fx->paramSet(1, 0.6f); // 0.6 * 3 = 1.8 -> 2 -> triggers rescan with reversed order + new param + tail change
        CHECK_THAT(fx->paramGet(1), Catch::Matchers::WithinAbs(2.0f / 3.0f, 1e-5f));
        fx->process(channels, 2, 64, nullptr, 0, nullptr);
        host->servicePluginLoads();
        CHECK(fx->paramIndexOfId("123456") == 0);
        CHECK(fx->paramIndexOfId("234567") == 1);
        CHECK(fx->paramIndexOfId("567890") == 2);
        CHECK(listener.paramChanges == 1);
        CHECK(listener.lastParamCount == 3);
        CHECK(listener.timingChanges == 1);
        CHECK_THAT(fx->tailSeconds(), Catch::Matchers::WithinAbs(0.1, 1e-5));

        // Trigger removal of parameter 234567; its old slot stays inert and cannot redirect edits.
        fx->paramSet(1, 1.0f); // step 3 -> hides 234567
        fx->process(channels, 2, 64, nullptr, 0, nullptr);
        host->servicePluginLoads();
        CHECK(fx->paramIndexOfId("234567") < 0);
        CHECK(fx->paramId(1).empty());
        const float gainBefore = fx->paramGet(0);
        fx->paramSet(1, 0.25f);
        CHECK(fx->paramGet(0) == gainBefore);
        fx->setListener(nullptr);
    }

    SECTION("CLAP_EVENT_DONT_RECORD updates value without notifying the automation recorder") {
        struct Listener final : IHostedPluginListener {
            int events = 0;
            void onGestureBegin(int32_t) override { ++events; }
            void onParameterChanged(int32_t, float) override { ++events; }
            void onGestureEnd(int32_t) override { ++events; }
        } listener;
        auto host = createPluginHost(std::make_shared<nota::test::FakeCatalog>());
        inst->paramSet(1, 0.0f); // steps == 0 sets CLAP_EVENT_DONT_RECORD on next editor flush
        inst->process(channels, 2, 64, nullptr, 0, nullptr);
        inst->setListener(&listener);
        REQUIRE(inst->openEditorWindow({}));
        for (int i = 0; i < 3; ++i) host->servicePluginLoads();
        CHECK(listener.events == 0);
        CHECK(inst->paramGet(0) == 0.75f);
        inst->setListener(nullptr);
        inst->detachNativeEditor();
    }

    SECTION("sleep wakes on new note, offline render mode switches cleanly, and process error fails safely") {
        // Offline render mode via CLAP_EXT_RENDER.
        fx->setNonRealtime(true, true);
        CHECK(fx->isNonRealtime());
        CHECK(fx->paramText(0).find("offline") != std::string::npos);
        fx->setNonRealtime(false, true);
        CHECK_FALSE(fx->isNonRealtime());

        // Instrument returns CLAP_PROCESS_SLEEP when idle with steps == 0, then wakes on
        // an idle-flushed host parameter edit as well as on note-on.
        auto host = createPluginHost(std::make_shared<nota::test::FakeCatalog>());
        inst->paramSet(1, 0.0f);
        inst->process(channels, 2, 64, nullptr, 0, nullptr); // enters CLAP_PROCESS_SLEEP
        inst->paramSet(0, 0.5f);                             // edit while sleeping
        host->servicePluginLoads();                          // first tick sees prior render
        host->servicePluginLoads();                          // second tick delivers via idle flush
        const nota::dsp::HostedMidiEvent wakeNote[] = {{0, 3, {0x90, 60, 100}}};
        inst->process(channels, 2, 64, wakeNote, 1, nullptr);
        CHECK(l[0] == 0.25f);

        // Effect returning CLAP_PROCESS_ERROR leaves dry input untouched and marks instance unready.
        fx->paramSet(0, 0.0f);
        fx->paramSet(1, 0.0f);
        std::fill_n(l, 64, 0.5f);
        std::fill_n(r, 64, 0.5f);
        fx->process(channels, 2, 64, nullptr, 0, nullptr);
        CHECK(l[0] == 0.5f);
        host->servicePluginLoads();
        CHECK_FALSE(fx->ready());
    }

    SECTION("plug-in without CLAP_EXT_STATE returns empty state and still plays") {
        namespace fs = std::filesystem;
        const auto tmp = fs::temp_directory_path() / "nota-clap-nostate-test";
        std::error_code ec;
        fs::remove_all(tmp, ec);
        fs::create_directories(tmp);
        const auto noStatePath = tmp / "nota-no-state.clap";
        fs::copy(fs::path(NOTA_TEST_CLAP_DIR) / "nota-clap-probe.clap", noStatePath, fs::copy_options::recursive);
        nota::plugins::PluginDescriptor nsDesc = d;
        nsDesc.fileOrIdentifier = noStatePath.string();
        nsDesc.identifier = "CLAP:org.nota.probe.synth";
        nsDesc.isInstrument = true;
        auto nsInst = backend->createInstance(nsDesc, 48000, 64, &err);
        REQUIRE(nsInst != nullptr);
        REQUIRE(nsInst->prepare(48000, 64));
        auto saved = bytes;
        REQUIRE(nsInst->tryGetState(saved));
        CHECK(saved.empty());
        const uint8_t dummy[8]{};
        CHECK_FALSE(nsInst->restoreState(dummy, sizeof(dummy)));
        nsInst->process(channels, 2, 64, events, 2, nullptr);
        CHECK(l[1] == 0.25f);
        nsInst->release();
        nsInst.reset();
        fs::remove_all(tmp, ec);
    }

    d.identifier = "CLAP:missing";
    CHECK_FALSE(backend->createInstance(d, 48000, 64, &err));
    fx->release();
    inst->release();
}
#endif
