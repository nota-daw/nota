// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Tests for nota::devices module: registration, slugs, capabilities, racks & DSP self-tests.

#include "fixtures/BuiltinDevices.h"
#include "nota/devices/DeviceIds.h"
#include <nota/math/Constants.h>
#include "nota/devices/Register.h"
#include "nota/devices/racks/DrumRack.h"
#include "nota/devices/racks/MidiRack.h"
#include "nota/devices/racks/RackDevice.h"
#include "nota/devices/racks/RackInstrument.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/dsp/MidiTypes.h"
#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/dsp/capabilities/IMosaicInstrument.h"
#include "nota/dsp/capabilities/IRhythmInstrument.h"
#include "nota/dsp/capabilities/ISampleInstrument.h"
#include "nota/dsp/capabilities/ISlotAnnotationDevice.h"
#include "nota/dsp/capabilities/IWavetableInstrument.h"
#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <memory>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

using nota::dsp::DeviceRegistry;
namespace caps = nota::dsp::capabilities;
namespace devices = nota::devices;

TEST_CASE("Fossil touch changes timbre and expression follows only the addressed pitch") {
    devices::registerBuiltinDevices();
    auto instrument = DeviceRegistry::createInstrument(devices::instrumentKindFromSlug("fossil"));
    REQUIRE(instrument);
    REQUIRE(instrument->supportsMpe());
    auto play = [&](float velocity, int pitch, int dim) {
        instrument->noteOn(60, velocity);
        if (dim >= 0) instrument->noteExpression(pitch, dim, 1);
        std::vector<float> data(8192);
        instrument->render(data.data(), 4096);
        instrument->allNotesOff();
        return data;
    };
    auto hard = play(1, 60, -1);
    auto soft = play(.25f, 60, -1);
    for (auto& x : soft) x *= 4;
    CHECK(soft != hard);
    for (int dim = 0; dim < nota::dsp::kExprDims; dim++) {
        CHECK(play(1, 64, dim) == hard);
        CHECK(play(1, 60, dim) != hard);
        CHECK(play(1, -1, dim) != hard);
        CHECK(play(1, 60, -1) == hard);
    }
    instrument->controller(1, 1);
    CHECK(play(1, 60, -1) != hard);
}

TEST_CASE("Fossil layers, state and deterministic rendering") {
    devices::registerBuiltinDevices();
    auto synth = DeviceRegistry::createInstrument(devices::instrumentKindFromSlug("fossil"));
    REQUIRE(synth);
    auto render = [](auto& inst, int block) {
        std::vector<float> result(8192);
        inst->setSampleRate(48000);
        inst->noteOn(64, .8f);
        inst->noteOn(71, .6f);
        for (int i = 0; i < 4096; i += block) inst->render(result.data() + 2 * i, std::min(block, 4096 - i));
        inst->allNotesOff();
        return result;
    };
    const auto init = synth->getState();
    auto original = render(synth, 128);
    REQUIRE(original == render(synth, 37));
    for (auto id : {"strikeon", "bodyon", "harmonicson", "tailon"})
        synth->pluginParamSet(synth->pluginParamIndexOfId(id), 0);
    CHECK(render(synth, 64) == std::vector<float>(8192));
    for (auto id : {"strikeon", "bodyon", "harmonicson", "tailon"}) {
        int index = synth->pluginParamIndexOfId(id);
        REQUIRE(index >= 0);
        synth->pluginParamSet(index, 1);
        auto samples = render(synth, 64);
        CHECK(std::all_of(samples.begin(), samples.end(), [](float v) { return std::isfinite(v); }));
        CHECK(std::any_of(samples.begin(), samples.end(), [](float v) { return std::abs(v) > .0001f; }));
        synth->pluginParamSet(index, 0);
    }
    synth->setState(init.data(), static_cast<int32_t>(init.size()));
    auto clone = synth->clone();
    CHECK(original == render(clone, 256));
    synth->pluginParamSet(synth->pluginParamIndexOfId("release"), 0);
    synth->noteOn(52, .9f);
    std::vector<float> block(512);
    synth->render(block.data(), 256);
    synth->noteOff(52);
    for (int i = 0; i < 64; i++) synth->render(block.data(), 256);
    CHECK(synth->isIdle());
}

TEST_CASE("Devices: Registration and slugs") {
    devices::registerBuiltinDevices();
    CHECK(devices::builtinDevicesRegistered());
    devices::registerBuiltinDevices(); // idempotent
    CHECK(devices::builtinDevicesRegistered());

    const auto fxKinds = DeviceRegistry::audioEffectKinds();
    const auto chainFxKinds = DeviceRegistry::chainEffectKinds();
    const auto instKinds = DeviceRegistry::instrumentKinds();
    const auto midiKinds = DeviceRegistry::midiEffectKinds();

    SECTION("Registration") {
        CHECK(fxKinds.size() == 32u);
        CHECK(chainFxKinds.size() == 31u);
        CHECK(devices::audioEffectKindFromSlug("shifter") == static_cast<int32_t>(devices::AudioEffectKind::Shifter));
        CHECK(DeviceRegistry::createChainEffect(static_cast<int32_t>(devices::AudioEffectKind::Shifter)) != nullptr);
        CHECK(
            devices::audioEffectKindFromSlug("transient") == static_cast<int32_t>(devices::AudioEffectKind::Transient));
        CHECK(DeviceRegistry::createChainEffect(static_cast<int32_t>(devices::AudioEffectKind::Transient)) != nullptr);
        CHECK(DeviceRegistry::createChainEffect(static_cast<int32_t>(devices::AudioEffectKind::Custom)) != nullptr);
        CHECK(instKinds.size() == 22u);
        CHECK(midiKinds.size() == 8u);
        CHECK(DeviceRegistry::createChainEffect(static_cast<int32_t>(devices::AudioEffectKind::EffectRack)) == nullptr);
    }

    SECTION("Audio effect slugs and factories") {
        for (const int32_t k : fxKinds) {
            const auto slug = devices::audioEffectSlug(k);
            CHECK(!slug.empty());
            CHECK(devices::audioEffectKindFromSlug(slug) == k);
            auto dev = DeviceRegistry::createAudioEffect(k);
            REQUIRE(dev != nullptr);
            dev->setSampleRate(48000.0, 256);
            std::vector<float> buf(256u * 2u, 0.0f);
            dev->process(buf.data(), 256);
            for (float v : buf) CHECK(std::isfinite(v));
        }
    }

    SECTION("Instrument slugs and factories") {
        for (const int32_t k : instKinds) {
            const auto slug = devices::instrumentSlug(k);
            CHECK(!slug.empty());
            CHECK(devices::instrumentKindFromSlug(slug) == k);
            auto inst = DeviceRegistry::createInstrument(k);
            REQUIRE(inst != nullptr);
            inst->setSampleRate(48000.0);
            inst->noteOn(60, 0.8f);
            std::vector<float> buf(256u * 2u, 0.0f);
            inst->render(buf.data(), 256);
            inst->noteOff(60);
            inst->allNotesOff();
            for (float v : buf) CHECK(std::isfinite(v));
        }
    }

    SECTION("MIDI effect slugs and factories") {
        for (const int32_t k : midiKinds) {
            const auto slug = devices::midiEffectSlug(k);
            CHECK(!slug.empty());
            CHECK(devices::midiEffectKindFromSlug(slug) == k);
            auto md = DeviceRegistry::createMidiEffect(k);
            REQUIRE(md != nullptr);
            md->setSampleRate(48000.0, 256);
            nota::dsp::MidiEv in[2] = {{0, true, 60, 0.9f, 0.0f}, {128, false, 60, 0.0f, 0.0f}};
            nota::dsp::MidiEv out[32] = {};
            int nOut = 0;
            md->process(in, 2, out, nOut, 32, 256, 0.0, 24000.0, false);
            CHECK((nOut >= 0 && nOut <= 32));
            md->reset();
        }
    }
}

TEST_CASE("Devices: Audio partitions") {
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    constexpr int frames = 8192;
    std::vector<float> input(frames * 2);
    for (size_t i = 0; i < frames; ++i) {
        input[i * 2] = 0.42f * std::sin(static_cast<float>(i) * 0.025f);
        input[i * 2 + 1] = 0.23f * std::cos(static_cast<float>(i) * 0.063f);
    }
    for (bool instrument : {false, true}) {
        for (int kind : instrument ? DeviceRegistry::instrumentKinds() : DeviceRegistry::audioEffectKinds()) {
            auto render = [&](int block) {
                auto output = input;
                if (instrument) {
                    auto inst = DeviceRegistry::createInstrument(kind);
                    REQUIRE(inst != nullptr);
                    inst->setSampleRate(48000);
                    inst->noteOn(60, 0.8f);
                    std::fill(output.begin(), output.end(), 0);
                    for (int i = 0; i < frames; i += block) {
                        const int n = std::min(block, frames - i);
                        inst->setTransport(i / 24000.0, 24000, true);
                        inst->render(output.data() + i * 2, n);
                    }
                } else {
                    auto dev = DeviceRegistry::createAudioEffect(kind);
                    REQUIRE(dev != nullptr);
                    dev->setSampleRate(48000, block);
                    for (int i = 0; i < frames; i += block)
                        dev->process(output.data() + 2 * i, std::min(block, frames - i));
                }
                return output;
            };
            const auto reference = render(64);
            for (int block : {127, 8192}) {
                const auto actual = render(block);
                float peak = 0;
                for (size_t i = 0; i < actual.size(); ++i) peak = std::max(peak, std::abs(reference[i] - actual[i]));
                INFO((instrument ? devices::instrumentSlug(kind) : devices::audioEffectSlug(kind))
                     << " partition " << block << " peak " << peak);
                CHECK(peak <= 1e-6f);
            }
        }
    }
}

// Two Flux notes around a long silence: the gate falls asleep at a callback edge, which
// depends on the partition, and the second note must still sound the same (#1214 review).
// The loop calls render the way the engine does: not at all while idle unless the
// instrument asks for idle renders.
TEST_CASE("Devices: Flux silent gap partitions") {
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    constexpr int total = 48000 * 4, second = 48000 * 3;
    const int kind = [] {
        for (int k : DeviceRegistry::instrumentKinds())
            if (devices::instrumentSlug(k) == "flux") return k;
        return -1;
    }();
    REQUIRE(kind >= 0);
    auto render = [&](int block, bool& slept) {
        auto inst = DeviceRegistry::createInstrument(kind);
        REQUIRE(inst != nullptr);
        inst->setSampleRate(48000);
        inst->pluginParamSet(4, 0.0f); // Age off: no analog hiss, so the silence lets Flux sleep
        std::vector<float> out(static_cast<size_t>(total) * 2, 0.0f);
        const int edges[] = {0, 4800, second, second + 4800};
        int next = 0;
        for (int at = 0; at < total;) {
            while (next < 4 && edges[next] == at) {
                if (next % 2 == 0) inst->noteOn(next == 0 ? 60 : 67, 0.8f);
                else
                    inst->noteOff(next == 1 ? 60 : 67);
                ++next;
            }
            int n = std::min(block - at % block, total - at);
            if (next < 4) n = std::min(n, edges[next] - at);
            slept |= inst->isIdle();
            inst->setTransport(at / 24000.0, 24000, true);
            if (!inst->isIdle() || inst->needsIdleRender()) inst->render(out.data() + static_cast<size_t>(at) * 2, n);
            at += n;
        }
        return out;
    };
    bool slept = false;
    const auto reference = render(64, slept);
    CHECK(slept);
    for (const int block : {127, 509, 8192}) {
        bool ignored = false;
        const auto actual = render(block, ignored);
        float peak = 0;
        for (size_t i = static_cast<size_t>(second) * 2; i < actual.size(); ++i)
            peak = std::max(peak, std::abs(reference[i] - actual[i]));
        INFO("Flux second note after silence, partition " << block << " peak " << peak);
        CHECK(peak <= 1e-6f);
    }
}

TEST_CASE("Devices: Capabilities") {
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    SECTION("ISlotAnnotationDevice") {
        auto eq = DeviceRegistry::createAudioEffect(static_cast<int32_t>(devices::AudioEffectKind::Eq));
        REQUIRE(eq != nullptr);
        auto* ann = dynamic_cast<caps::ISlotAnnotationDevice*>(eq.get());
        REQUIRE(ann != nullptr);
        CHECK(ann->slotAnnotationCount() == 8);
        ann->setSlotAnnotationText(0, "Body", "Warm low shelf");
        CHECK(ann->slotAnnotationLabel(0) == "Body");
        CHECK(ann->slotAnnotationNote(0) == "Warm low shelf");
        const auto state = eq->getState();
        auto eq2 = DeviceRegistry::createAudioEffect(static_cast<int32_t>(devices::AudioEffectKind::Eq));
        REQUIRE(eq2 != nullptr);
        eq2->setState(state.data(), static_cast<int32_t>(state.size()));
        auto* ann2 = dynamic_cast<caps::ISlotAnnotationDevice*>(eq2.get());
        REQUIRE(ann2 != nullptr);
        CHECK(ann2->slotAnnotationLabel(0) == "Body");
    }

    SECTION("ISampleInstrument") {
        auto buf = std::make_shared<nota::media::SampleBuffer>();
        buf->channels = 1;
        buf->frames = 512;
        buf->sourceSampleRate = 48000.0;
        buf->samples.assign(512u, 0.25f);
        buf->buildPeakTable();

        auto smp = DeviceRegistry::createInstrument(static_cast<int32_t>(devices::InstrumentKind::Sampler));
        REQUIRE(smp != nullptr);
        auto* cap = dynamic_cast<caps::ISampleInstrument*>(smp.get());
        REQUIRE(cap != nullptr);
        cap->setSample(buf, 62, true);
        CHECK((cap->sample() == buf && cap->rootNote() == 62 && cap->loopEnabled()));

        auto gr = DeviceRegistry::createInstrument(static_cast<int32_t>(devices::InstrumentKind::GrainSynth));
        REQUIRE(gr != nullptr);
        auto* gcap = dynamic_cast<caps::ISampleInstrument*>(gr.get());
        REQUIRE(gcap != nullptr);
        gcap->setSample(buf, 64, false);
        CHECK((gcap->sample() == buf && gcap->rootNote() == 64 && !gcap->loopEnabled()));
    }

    SECTION("IMosaicInstrument") {
        devices::setMosaicRoot("samples", "/tmp/nonexistent-samples");
        auto mos = DeviceRegistry::createInstrument(static_cast<int32_t>(devices::InstrumentKind::Mosaic));
        REQUIRE(mos != nullptr);
        auto* mcap = dynamic_cast<caps::IMosaicInstrument*>(mos.get());
        REQUIRE(mcap != nullptr);
        mcap->setProgram("mosaic 1\n");
        CHECK(!mcap->programText().empty());
    }

    SECTION("IWavetableInstrument") {
        auto wt = DeviceRegistry::createInstrument(static_cast<int32_t>(devices::InstrumentKind::WavetableSynth));
        REQUIRE(wt != nullptr);
        auto* wcap = dynamic_cast<caps::IWavetableInstrument*>(wt.get());
        REQUIRE(wcap != nullptr);
        std::vector<float> sine(static_cast<size_t>(nota::dsp::WavetableAsset::kSize), 0.0f);
        for (size_t i = 0; i < sine.size(); ++i)
            sine[i] = std::sin(2.0f * nota::math::pi<float> * static_cast<float>(i) / static_cast<float>(sine.size()));
        std::shared_ptr<const nota::dsp::WavetableAsset> asset;
        const auto rc = nota::dsp::WavetableAsset::buildFromFrames(
            sine.data(), 1, "TestSine", nota::dsp::WavetableAsset::SingleCycle, asset);
        CHECK((rc == nota::dsp::WavetableAsset::Ok && asset != nullptr));
        wcap->setWavetable(0, asset);
        CHECK((wcap->wavetable(0) == asset && wcap->usesCustomWavetable(0)));
        const auto state = wcap->serializeState(true);
        CHECK(!state.empty());
    }

    SECTION("IRhythmInstrument") {
        auto rh = DeviceRegistry::createInstrument(static_cast<int32_t>(devices::InstrumentKind::RhythmMachine));
        REQUIRE(rh != nullptr);
        auto* rcap = dynamic_cast<caps::IRhythmInstrument*>(rh.get());
        REQUIRE(rcap != nullptr);
        CHECK(rcap->rhythmVoiceCount() == 8);
        rcap->setKitName("Factory 909");
        CHECK(rcap->kitName() == "Factory 909");
        const int32_t devIdx = rcap->addVoiceDevice(0, static_cast<int32_t>(devices::AudioEffectKind::Eq));
        CHECK((devIdx == 0 && rcap->voiceDeviceCount(0) == 1 && rcap->voiceDevice(0, 0) != nullptr));
        const int32_t mapIdx = rcap->addMacroMapping(0, 0, 0, 2, 100.0f, 5000.0f);
        caps::RhythmMacroMap m{};
        CHECK((mapIdx == 0 && rcap->macroMapping(0, m) && m.device == 0 && m.param == 2));
        CHECK((rcap->removeVoiceDevice(0, 0) && rcap->voiceDeviceCount(0) == 0));
    }
}

TEST_CASE("Devices: Racks and helpers") {
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    SECTION("Racks") {
        auto rackDev = std::make_shared<devices::RackDevice>();
        CHECK(rackDev->asRackCapability() != nullptr);
        const int32_t c0 = rackDev->addChain(-1);
        CHECK((c0 == 0 && rackDev->chainCount() == 1));
        const int32_t d0 = rackDev->addChainDevice(c0, static_cast<int32_t>(devices::AudioEffectKind::Delay));
        CHECK((d0 == 0 && rackDev->chainDeviceCount(c0) == 1));
        const auto blob = rackDev->getState();

        auto rackDev2 = std::make_shared<devices::RackDevice>();
        rackDev2->setState(blob.data(), static_cast<int32_t>(blob.size()));
        CHECK((rackDev2->chainCount() == 1 && rackDev2->chainDeviceCount(0) == 1));

        auto instRack = std::make_shared<devices::RackInstrument>();
        const int32_t ic0 = instRack->addChain(static_cast<int32_t>(devices::InstrumentKind::Synth));
        CHECK((ic0 == 0 && instRack->chainInstrumentKind(0) == 0));
        CHECK((instRack->addChain(static_cast<int32_t>(devices::InstrumentKind::InstrumentRack)) == -1 ||
               instRack->chainInstrument(1) == nullptr));

        auto drumRack = std::make_shared<devices::DrumRack>();
        const int32_t pad0 = drumRack->addChain(static_cast<int32_t>(devices::InstrumentKind::Sampler));
        drumRack->setChainTriggerNote(pad0, 36);
        drumRack->setChainChoke(pad0, 1);
        drumRack->setSampleRate(48000.0);
        drumRack->noteOn(36, 0.9f);
        std::vector<float> out(256u * 2u, 0.0f);
        drumRack->render(out.data(), 256);
        drumRack->allNotesOff();

        auto midiRack = std::make_shared<devices::MidiRack>();
        CHECK(midiRack->chainCount() == 1);
        CHECK(midiRack->addChainMidiDevice(0, static_cast<int32_t>(devices::MidiEffectKind::MidiScale)) == 0);
    }

    SECTION("Helpers") {
        CHECK(devices::twinParamFromV1(0) == 0);
        CHECK(devices::twinParamFromV1(600) > 600);
        CHECK(devices::reverbCombWrapSelfTest());
        CHECK(devices::runBuiltinFxSelfTest());
    }

    SECTION("Param flags") {
        auto findFlag = [](nota::dsp::Device& dev, const char* target) -> uint32_t {
            for (int32_t i = 0; i < dev.paramCount(); ++i)
                if (std::strcmp(dev.paramName(i), target) == 0) return dev.paramFlags(i);
            return 0xffffffffu;
        };
        auto eq = DeviceRegistry::createAudioEffect(static_cast<int32_t>(devices::AudioEffectKind::Eq));
        REQUIRE(eq != nullptr);
        CHECK(findFlag(*eq, "View") == nota::dsp::kParamEditorView);
        CHECK(findFlag(*eq, "Analyzer") == nota::dsp::kParamDisplayState);
        CHECK(findFlag(*eq, "Solo Band") == (nota::dsp::kParamDisplayState | nota::dsp::kParamNoPreset));
        CHECK(findFlag(*eq, "Phase Mode") == nota::dsp::kParamConfig);
        CHECK(findFlag(*eq, "Linear Quality") == nota::dsp::kParamConfig);
        CHECK(findFlag(*eq, "Labels") == nota::dsp::kParamDisplayState);
        CHECK(findFlag(*eq, "Analyzer Tilt") == nota::dsp::kParamDisplayState);
        CHECK(findFlag(*eq, "Output") == nota::dsp::kParamSound);

        auto dyn = DeviceRegistry::createAudioEffect(static_cast<int32_t>(devices::AudioEffectKind::DynamicEq));
        REQUIRE(dyn != nullptr);
        CHECK(findFlag(*dyn, "View") == nota::dsp::kParamEditorView);
        CHECK(findFlag(*dyn, "Solo") == (nota::dsp::kParamDisplayState | nota::dsp::kParamNoPreset));
        CHECK(findFlag(*dyn, "Lookahead") == nota::dsp::kParamConfig);
        CHECK(findFlag(*dyn, "Collision") == nota::dsp::kParamDisplayState);
        CHECK(findFlag(*dyn, "Piano Ruler") == nota::dsp::kParamDisplayState);
        CHECK(findFlag(*dyn, "Output") == nota::dsp::kParamSound);

        auto color = DeviceRegistry::createAudioEffect(static_cast<int32_t>(devices::AudioEffectKind::Color));
        REQUIRE(color != nullptr);
        CHECK(findFlag(*color, "View") == nota::dsp::kParamEditorView);
        CHECK(findFlag(*color, "") == nota::dsp::kParamEditorView);
        CHECK(findFlag(*color, "FFT size") == (nota::dsp::kParamConfig | nota::dsp::kParamNoPreset));
        CHECK(findFlag(*color, "Gate") == nota::dsp::kParamConfig);
        CHECK(findFlag(*color, "Pre enabled") == nota::dsp::kParamConfig);
        CHECK(findFlag(*color, "Mix") == nota::dsp::kParamSound);

        auto lens = DeviceRegistry::createAudioEffect(static_cast<int32_t>(devices::AudioEffectKind::Lens));
        REQUIRE(lens != nullptr);
        CHECK(findFlag(*lens, "View") == nota::dsp::kParamEditorView);
        CHECK(findFlag(*lens, "Graph") == nota::dsp::kParamDisplayState);

        auto prism = DeviceRegistry::createAudioEffect(static_cast<int32_t>(devices::AudioEffectKind::Prism));
        REQUIRE(prism != nullptr);
        CHECK(findFlag(*prism, "View") == nota::dsp::kParamEditorView);
        CHECK(findFlag(*prism, "Solo") == nota::dsp::kParamDisplayState);
    }
}

} // namespace
