// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// VST2 pluginhost tests: native backend end-to-end against the VST2 probe plugin.

#include "nota/plugins/PluginHostBackendRegistry.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/Device.h"     // IWYU pragma: keep (complete returned device)
#include "nota/dsp/Instrument.h" // IWYU pragma: keep (complete returned instrument)
#include "nota/plugins/PluginDescriptor.h"
#include "fixtures/FakeCatalog.h"
#include "fixtures/HostTestHelpers.h"
#include "fixtures/MockClapHostBackend.h"

#include "nota/core/Utf8Path.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/PluginHostImpl.h"
#include "nota/plugins/PluginSystem.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <memory>
#include <string>
#include <system_error>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

using nota::test::waitLoaded;

TEST_CASE("Pluginhost: Native VST2 backend end to end") {
    nota::plugins::registerBuiltinHostBackends();
    const auto formats = nota::plugins::PluginHostBackendRegistry::instance().listFormats();
    bool hasVst2 = false;
    bool hasVst3 = false;
    for (const auto& f : formats) {
        if (f.id == "VST2" && f.isFileBased) hasVst2 = true;
        if (f.id == "VST3" && f.isFileBased) hasVst3 = true;
    }
    CHECK(hasVst2);
    CHECK(hasVst3);

#if defined(NOTA_TEST_VST2_PROBE_DIR)
    const std::filesystem::path probeDir(NOTA_TEST_VST2_PROBE_DIR);
    if (!std::filesystem::exists(probeDir)) {
        INFO("VST2 probe artifacts not built; end-to-end VST2 backend test skipped");
        SKIP();
    }
    std::string probePath;
    for (const auto& entry : std::filesystem::directory_iterator(probeDir)) {
        probePath = entry.path().string();
        break;
    }
    if (probePath.empty()) {
        INFO("VST2 probe directory is empty; end-to-end VST2 backend test skipped");
        SKIP();
    }

    auto cat = std::make_shared<nota::test::FakeCatalog>();
    nota::plugins::PluginDescriptor d;
    d.identifier = "VST2-Nota VST2 Probe-1-4e563250";
    d.name = "Nota VST2 Probe";
    d.formatName = "VST2";
    d.format = nota::plugins::PluginFormatKind::Vst2;
    d.fileOrIdentifier = probePath;
    d.uniqueId = 0x4E563250;
    d.isInstrument = true;
    cat->addEntry(d);

    auto host = nota::plugins::createPluginHost(cat);
    REQUIRE(host != nullptr);
    auto inst = host->createInstrumentById(d.identifier, 48000.0, 256);
    REQUIRE(inst != nullptr);
    CHECK(waitLoaded(*host, [&] { return inst->pluginLoadState(); }));

    CHECK(inst->pluginParamCount() == 2);
    CHECK(inst->pluginParamName(0) == "Work");
    CHECK(inst->pluginParamName(1) == "Gain");
    CHECK(inst->pluginParamIndexOfId("vst2-p1") == 1);

    inst->pluginParamSet(1, 0.8f);
    nota::dsp::TransportInfo ti{};
    ti.bpm = 135.0;
    ti.isPlaying = true;
    inst->setTransportInfo(ti);
    inst->noteOn(69, 1.0f);

    std::vector<float> audio(2 * 1024, 0.0f); // Exercises long-block splitting (1024 > maxBlock 256)
    inst->render(audio.data(), 1024);
    float peak = 0.0f;
    for (float s : audio) peak = std::max(peak, std::abs(s));
    CHECK(peak > 1e-3f);

    // Clone preserves VST2 chunk state across instances.
    const auto saved = inst->getState();
    CHECK(!saved.empty());
    auto cloned = inst->clone();
    REQUIRE(cloned != nullptr);
    CHECK(waitLoaded(*host, [&] { return cloned->pluginLoadState(); }));
    CHECK_THAT(cloned->pluginParamGet(1), Catch::Matchers::WithinAbs(0.8f, 1e-5f));

    // Fix #4: full bank chunks preserve multiple VST2 programs across clones.
    {
        auto bankInst = cloned->clone();
        REQUIRE(bankInst != nullptr);
        CHECK(waitLoaded(*host, [&] { return bankInst->pluginLoadState(); }));
        std::array<float, 256 * 2> scratch{};
        bankInst->programChange(0);
        bankInst->render(scratch.data(), 256);
        bankInst->pluginParamSet(1, 0.8f);

        bankInst->programChange(1);
        bankInst->render(scratch.data(), 256);
        bankInst->pluginParamSet(1, 0.25f);

        auto bankClone = bankInst->clone();
        REQUIRE(bankClone != nullptr);
        CHECK(waitLoaded(*host, [&] { return bankClone->pluginLoadState(); }));
        CHECK_THAT(bankClone->pluginParamGet(1), Catch::Matchers::WithinAbs(0.25f, 1e-5f));

        bankClone->programChange(0);
        bankClone->render(scratch.data(), 256);
        CHECK_THAT(bankClone->pluginParamGet(1), Catch::Matchers::WithinAbs(0.8f, 1e-5f));
    }

    // Dense blocks (>2,048 combined MIDI events) and overflowing queues (>4,096) preserve trailing note releases.
    {
        auto midiInst = cloned->clone();
        REQUIRE(midiInst != nullptr);
        CHECK(waitLoaded(*host, [&] { return midiInst->pluginLoadState(); }));
        midiInst->noteOn(69, 1.0f);
        for (int32_t i = 0; i < 2600; ++i) midiInst->controller(1, 0.5f);
        midiInst->noteOff(69);

        std::array<float, 256 * 2> block{};
        midiInst->render(block.data(), 256);
        block.fill(0.0f);
        midiInst->render(block.data(), 256);
        float maxTail = 0.0f;
        for (float s : block) maxTail = std::max(maxTail, std::abs(s));
        CHECK(maxTail < 1e-5f);

        // Force queue overflow (>4,096) and verify the trailing noteOff still silences the voice.
        midiInst->noteOn(69, 1.0f);
        for (int32_t i = 0; i < 4500; ++i) midiInst->controller(1, 0.25f);
        midiInst->noteOff(69);

        midiInst->render(block.data(), 256);
        block.fill(0.0f);
        midiInst->render(block.data(), 256);
        float overflowTail = 0.0f;
        for (float s : block) overflowTail = std::max(overflowTail, std::abs(s));
        CHECK(overflowTail < 1e-5f);
    }

    auto vst2Backend = host->backendRegistry().find("VST2");
    REQUIRE(vst2Backend != nullptr);
    {
        std::string err;
        auto rawVst2 = vst2Backend->createInstance(d, 48000.0, 256, &err);
        CHECK((rawVst2 != nullptr && err.empty()));
        REQUIRE(rawVst2 != nullptr);
        rawVst2->prepare(48000.0, 256);

        std::vector<nota::dsp::HostedMidiEvent> bigBatch(2200);
        bigBatch[0] = {0, 3, {0x90, 69, 100, 0}};
        for (size_t i = 1; i + 1 < bigBatch.size(); ++i) bigBatch[i] = {0, 3, {0xB0, 1, 64, 0}};
        bigBatch.back() = {0, 3, {0x80, 69, 0, 0}};

        std::array<float, 256> chL{};
        std::array<float, 256> chR{};
        float* chans[2] = {chL.data(), chR.data()};
        rawVst2->process(chans, 2, 256, bigBatch.data(), static_cast<int32_t>(bigBatch.size()), nullptr);

        chL.fill(0.0f);
        chR.fill(0.0f);
        rawVst2->process(chans, 2, 256, nullptr, 0, nullptr);
        float maxTail = 0.0f;
        for (int32_t f = 0; f < 256; ++f) {
            maxTail = std::max(maxTail, std::abs(chL[static_cast<size_t>(f)]));
            maxTail = std::max(maxTail, std::abs(chR[static_cast<size_t>(f)]));
        }
        CHECK(maxTail < 1e-5f);

        // Fix #5: editor parameter edits & gestures notify IHostedPluginListener.
        struct CountingListener final : public nota::plugins::IHostedPluginListener {
            int32_t paramCount = 0;
            int32_t lastParamIndex = -1;
            float lastParamValue = -1.0f;
            int32_t gestureBegins = 0;
            int32_t lastBeginIndex = -1;
            int32_t gestureEnds = 0;
            int32_t lastEndIndex = -1;

            void onParameterChanged(int32_t index, float normalizedValue) override {
                ++paramCount;
                lastParamIndex = index;
                lastParamValue = normalizedValue;
            }
            void onGestureBegin(int32_t index) override {
                ++gestureBegins;
                lastBeginIndex = index;
            }
            void onGestureEnd(int32_t index) override {
                ++gestureEnds;
                lastEndIndex = index;
            }
        } listener;

        rawVst2->setListener(&listener);
        CHECK(rawVst2->listener() == &listener);
        rawVst2->beginParamGesture(1);
        rawVst2->paramEditFromEditor(1, 0.42f);
        rawVst2->endParamGesture(1);
        rawVst2->setListener(nullptr);

        CHECK((listener.gestureBegins == 1 && listener.lastBeginIndex == 1));
        CHECK((listener.paramCount == 1 && listener.lastParamIndex == 1));
        CHECK_THAT(listener.lastParamValue, Catch::Matchers::WithinAbs(0.42f, 1e-5f));
        CHECK((listener.gestureEnds == 1 && listener.lastEndIndex == 1));
        CHECK_THAT(rawVst2->paramGet(1), Catch::Matchers::WithinAbs(0.42f, 1e-5f));

        // Base-class fallback on MockClapInstance also uses listener().
        nota::test::MockClapInstance clapInst(d);
        CountingListener clapListener;
        clapInst.setListener(&clapListener);
        CHECK(clapInst.listener() == &clapListener);
        clapInst.beginParamGesture(0);
        clapInst.paramEditFromEditor(0, 0.33f);
        clapInst.endParamGesture(0);
        clapInst.setListener(nullptr);
        CHECK((clapListener.gestureBegins == 1 && clapListener.paramCount >= 1 && clapListener.gestureEnds == 1));
        CHECK_THAT(clapInst.paramGet(0), Catch::Matchers::WithinAbs(0.33f, 1e-5f));

        rawVst2->release();
    }

    // Fix #2: hosting backend loads a VST2 plugin from a UTF-8 non-ASCII directory and filename.
    {
        std::error_code ec;
        const auto utf8Base = std::filesystem::temp_directory_path() / "nota_vst2_host_utf8";
        std::filesystem::remove_all(utf8Base, ec);
        const auto utf8Dir = utf8Base / nota::core::utf8ToPath("VST2_Café_żółć");
        std::filesystem::create_directories(utf8Dir, ec);
        const auto srcPath = nota::core::utf8ToPath(d.fileOrIdentifier);
        const auto dstPath =
            utf8Dir / nota::core::utf8ToPath("Nota_Café_żółć" + nota::core::pathToUtf8(srcPath.extension()));
        std::filesystem::copy(srcPath, dstPath,
            std::filesystem::copy_options::recursive | std::filesystem::copy_options::overwrite_existing, ec);
        CHECK(!ec);

        auto utf8Desc = d;
        utf8Desc.fileOrIdentifier = nota::core::pathToUtf8(dstPath);
        std::string utf8Err;
        auto utf8Inst = vst2Backend->createInstance(utf8Desc, 48000.0, 256, &utf8Err);
        CHECK((utf8Inst != nullptr && utf8Err.empty()));
        REQUIRE(utf8Inst != nullptr);
        utf8Inst->prepare(48000.0, 256);
        std::array<float, 256> chL{};
        std::array<float, 256> chR{};
        float* chans[2] = {chL.data(), chR.data()};
        const nota::dsp::HostedMidiEvent on{0, 3, {0x90, 69, 100, 0}};
        utf8Inst->process(chans, 2, 256, &on, 1, nullptr);
        float utf8Peak = 0.0f;
        for (float s : chL) utf8Peak = std::max(utf8Peak, std::abs(s));
        CHECK(utf8Peak > 0.01f);
        utf8Inst->release();
        std::filesystem::remove_all(utf8Base, ec);
    }

    // Runtime IO_MODIFIED with unchanged channels preserves delay updates, while expanding channels is
    // rejected and subsequent process() calls stay memory-safe even if the plug-in mutates channel counts.
    {
        std::string ioErr;
        auto ioVst2 = vst2Backend->createInstance(d, 48000.0, 256, &ioErr);
        CHECK((ioVst2 != nullptr && ioErr.empty()));
        REQUIRE(ioVst2 != nullptr);
        ioVst2->prepare(48000.0, 256);

        auto makeIoPayload = [](int32_t inCh, int32_t outCh, int32_t tagDelay) {
            std::array<uint8_t, 16> buf{'N', 'V', '2', 'I'};
            std::memcpy(buf.data() + 4, &inCh, 4);
            std::memcpy(buf.data() + 8, &outCh, 4);
            std::memcpy(buf.data() + 12, &tagDelay, 4);
            return buf;
        };

        const auto sameLayout = makeIoPayload(2, 2, 64);
        ioVst2->setState(sameLayout.data(), static_cast<int32_t>(sameLayout.size()));
        CHECK(ioVst2->latencySamples() == 64);

        const auto expandedLayout = makeIoPayload(8, 8, 42);
        ioVst2->setState(expandedLayout.data(), static_cast<int32_t>(expandedLayout.size()));
        CHECK(ioVst2->latencySamples() == 123);

        std::array<float, 256> chL{};
        std::array<float, 256> chR{};
        chL.fill(0.5f);
        chR.fill(0.5f);
        float* chans[2] = {chL.data(), chR.data()};
        const nota::dsp::HostedMidiEvent on{0, 3, {0x90, 69, 100, 0}};
        ioVst2->process(chans, 2, 256, &on, 1, nullptr);
        float maxAfterReject = 0.0f;
        for (int32_t f = 0; f < 256; ++f) {
            maxAfterReject = std::max(maxAfterReject, std::abs(chL[static_cast<size_t>(f)]));
            maxAfterReject = std::max(maxAfterReject, std::abs(chR[static_cast<size_t>(f)]));
        }
        CHECK(maxAfterReject == 0.0f);
        ioVst2->release();
    }

    // Effect processing mode on stereo buffer.
    auto fx = host->createEffectById(d.identifier, 48000.0, 256);
    REQUIRE(fx != nullptr);
    CHECK(waitLoaded(*host, [&] { return fx->pluginLoadState(); }));
    fx->pluginParamSet(1, 0.25f);
    std::vector<float> fxBuf(2 * 128, 0.8f);
    fx->process(fxBuf.data(), 128);
    // Hosted processors run on a fixed 64-frame call grid; the adapter delays wet and dry alike (#1214).
    constexpr size_t kAdapterLatency = 64;
    CHECK(fxBuf[0] == 0.0f);
    CHECK_THAT(fxBuf[2 * kAdapterLatency], Catch::Matchers::WithinAbs(0.2f, 1e-3f));

    // Offline processing mode reports kVstProcessLevelOffline (4) and restores realtime (2).
    {
        std::string offErr;
        auto offVst2 = vst2Backend->createInstance(d, 48000.0, 256, &offErr);
        REQUIRE(offVst2 != nullptr);
        offVst2->prepare(48000.0, 256);
        std::array<float, 256> chL{}, chR{};
        float* chans[2] = {chL.data(), chR.data()};
        const std::array<uint8_t, 4> queryLevel{'N', 'V', '2', 'O'};

        CHECK(!offVst2->isNonRealtime());
        offVst2->process(chans, 2, 256, nullptr, 0, nullptr);
        offVst2->setState(queryLevel.data(), static_cast<int32_t>(queryLevel.size()));
        CHECK(offVst2->latencySamples() == 2); // VST_HOST_ACTIVE_THREAD_AUDIO (realtime)

        offVst2->setNonRealtime(true);
        CHECK(offVst2->isNonRealtime());
        offVst2->process(chans, 2, 256, nullptr, 0, nullptr);
        offVst2->setState(queryLevel.data(), static_cast<int32_t>(queryLevel.size()));
        CHECK(offVst2->latencySamples() == 4); // kVst2ProcessLevelOffline

        offVst2->setNonRealtime(false);
        CHECK(!offVst2->isNonRealtime());
        offVst2->process(chans, 2, 256, nullptr, 0, nullptr);
        offVst2->setState(queryLevel.data(), static_cast<int32_t>(queryLevel.size()));
        CHECK(offVst2->latencySamples() == 2); // restored to realtime
        offVst2->release();
    }

    if (nota::test::hasDesktopDisplay()) {
        inst->openEditor();
        CHECK(inst->editorOpen());
        inst->closeEditor();
        CHECK(!inst->editorOpen());
        inst->openEditor();
        CHECK(inst->editorOpen());
        inst->closeEditor();
        CHECK(!inst->editorOpen());
    } else {
        INFO("no desktop display; VST2 editor open/close skipped");
        SKIP();
    }
#endif
}

} // namespace
