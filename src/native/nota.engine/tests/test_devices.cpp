// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Tests for nota::devices module: registration, slugs, capabilities, racks & DSP self-tests.

#include "nota/devices/DeviceIds.h"
#include <nota/math/Constants.h>
#include "nota/devices/Register.h"
#include "nota/devices/racks/DrumRack.h"
#include "nota/devices/racks/MidiRack.h"
#include "nota/devices/racks/RackDevice.h"
#include "nota/devices/racks/RackInstrument.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/dsp/MidiTypes.h"
#include "nota/dsp/capabilities/IMosaicInstrument.h"
#include "nota/dsp/capabilities/IRhythmInstrument.h"
#include "nota/dsp/capabilities/ISampleInstrument.h"
#include "nota/dsp/capabilities/ISlotAnnotationDevice.h"
#include "nota/dsp/capabilities/IWavetableInstrument.h"
#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <memory>
#include <tuple>
#include <vector>

namespace {

int gFailures = 0;

void expect(bool cond, const char* msg) {
    if (!cond) {
        std::fprintf(stderr, "FAIL: %s\n", msg);
        ++gFailures;
    }
}

using namespace nota::devices;
using nota::dsp::DeviceRegistry;
namespace caps = nota::dsp::capabilities;

void testRegistrationAndSlugs() {
    registerBuiltinDevices();
    expect(builtinDevicesRegistered(), "devices registered");
    registerBuiltinDevices(); // idempotent
    expect(builtinDevicesRegistered(), "devices still registered after second call");

    const auto fxKinds = DeviceRegistry::audioEffectKinds();
    const auto chainFxKinds = DeviceRegistry::chainEffectKinds();
    const auto instKinds = DeviceRegistry::instrumentKinds();
    const auto midiKinds = DeviceRegistry::midiEffectKinds();

    expect(fxKinds.size() == 28u, "28 audio effect kinds registered");
    expect(chainFxKinds.size() == 27u, "27 chain audio effect kinds registered (EffectRack excluded)");
    expect(instKinds.size() == 20u, "20 instrument kinds registered");
    expect(midiKinds.size() == 7u, "7 MIDI effect kinds registered");

    expect(DeviceRegistry::createChainEffect(static_cast<int32_t>(AudioEffectKind::EffectRack)) == nullptr,
        "EffectRack excluded from chain effect factory");

    for (const int32_t k : fxKinds) {
        const auto slug = audioEffectSlug(k);
        expect(!slug.empty(), "audio effect slug non-empty");
        expect(audioEffectKindFromSlug(slug) == k, "audio effect slug round-trip");
        auto dev = DeviceRegistry::createAudioEffect(k);
        expect(dev != nullptr, "createAudioEffect returns instance");
        dev->setSampleRate(48000.0, 256);
        std::vector<float> buf(256u * 2u, 0.0f);
        dev->process(buf.data(), 256);
        for (float v : buf) expect(std::isfinite(v), "effect output finite");
    }

    for (const int32_t k : instKinds) {
        const auto slug = instrumentSlug(k);
        expect(!slug.empty(), "instrument slug non-empty");
        expect(instrumentKindFromSlug(slug) == k, "instrument slug round-trip");
        auto inst = DeviceRegistry::createInstrument(k);
        expect(inst != nullptr, "createInstrument returns instance");
        inst->setSampleRate(48000.0);
        inst->noteOn(60, 0.8f);
        std::vector<float> buf(256u * 2u, 0.0f);
        inst->render(buf.data(), 256);
        inst->noteOff(60);
        inst->allNotesOff();
        for (float v : buf) expect(std::isfinite(v), "instrument render finite");
    }

    for (const int32_t k : midiKinds) {
        const auto slug = midiEffectSlug(k);
        expect(!slug.empty(), "midi effect slug non-empty");
        expect(midiEffectKindFromSlug(slug) == k, "midi effect slug round-trip");
        auto md = DeviceRegistry::createMidiEffect(k);
        expect(md != nullptr, "createMidiEffect returns instance");
        md->setSampleRate(48000.0, 256);
        nota::dsp::MidiEv in[2] = {{0, true, 60, 0.9f, 0.0f}, {128, false, 60, 0.0f, 0.0f}};
        nota::dsp::MidiEv out[32] = {};
        int nOut = 0;
        md->process(in, 2, out, nOut, 32, 256, 0.0, 24000.0, false);
        expect(nOut >= 0 && nOut <= 32, "midi process output count bounded");
        md->reset();
    }
}

void testAudioPartitions() {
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
                if (peak > 1e-6f) {
                    std::fprintf(stderr, "FAIL: %s partition %d peak %g\n",
                        (instrument ? instrumentSlug(kind) : audioEffectSlug(kind)).data(), block, peak);
                    ++gFailures;
                }
            }
        }
    }
}

void testArpEventTiming() {
    for (const int block : {64, 127, 256, 8192}) {
        auto arp = DeviceRegistry::createMidiEffect(static_cast<int32_t>(MidiEffectKind::Arpeggiator));
        arp->setSampleRate(48000, block);
        arp->setParam(9, 0); // Retrig Off keeps the grid anchored at beat zero.
        std::vector<int> ons, offs;
        for (int start = 0; start < 12000; start += block) {
            const int frames = std::min(block, 12000 - start);
            nota::dsp::MidiEv input[2]{};
            int count = 0;
            for (const int at : {128, 6128}) {
                if (at >= start && at < start + frames) input[count++] = {at - start, at == 128, 60, 1.0f, 0.0f};
            }
            nota::dsp::MidiEv output[16]{};
            int produced = 0;
            arp->process(input, count, output, produced, 16, frames, start / 24000.0, 24000.0, true);
            for (int i = 0; i < produced; ++i) (output[i].on ? ons : offs).push_back(start + output[i].off);
        }
        expect(ons == std::vector<int>{6000}, "Arp uses the chord held at the grid step");
        expect(offs == std::vector<int>{11400}, "Arp emits the gate end at the same sample in every partition");
    }
}

// Two Flux notes around a long silence: the gate falls asleep at a callback edge, which
// depends on the partition, and the second note must still sound the same (#1214 review).
// The loop calls render the way the engine does: not at all while idle unless the
// instrument asks for idle renders.
void testFluxSilentGapPartitions() {
    constexpr int total = 48000 * 4, second = 48000 * 3;
    const int kind = [] {
        for (int k : DeviceRegistry::instrumentKinds())
            if (instrumentSlug(k) == "flux") return k;
        return -1;
    }();
    expect(kind >= 0, "Flux is registered");
    if (kind < 0) return;
    auto render = [&](int block, bool& slept) {
        auto inst = DeviceRegistry::createInstrument(kind);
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
    expect(slept, "Flux falls asleep in the gap");
    for (const int block : {127, 509, 8192}) {
        bool ignored = false;
        const auto actual = render(block, ignored);
        float peak = 0;
        for (size_t i = static_cast<size_t>(second) * 2; i < actual.size(); ++i)
            peak = std::max(peak, std::abs(reference[i] - actual[i]));
        if (peak > 1e-6f) {
            std::fprintf(stderr, "FAIL: Flux second note after silence, partition %d peak %g\n", block, peak);
            ++gFailures;
        }
    }
}

// Overlapping gates and ratchets: a later step must cancel a pending release the same way
// whether the steps land in one call or many (#1214 review).
void testArpOverlapPartitions() {
    struct Event {
        int at, pitch;
        bool on;
        bool operator==(const Event&) const = default;
    };
    constexpr int total = 48000;
    auto render = [](int block) {
        auto arp = DeviceRegistry::createMidiEffect(static_cast<int32_t>(MidiEffectKind::Arpeggiator));
        arp->setSampleRate(48000, block);
        arp->setParam(9, 0);               // Retrig Off: the grid stays anchored at beat zero
        arp->setParam(3, 1.2f);            // Gate 1.2: each note overlaps the next step
        arp->setParam(13 + 3 * 16 + 1, 3); // step 2 ratchets three times
        std::vector<Event> events;
        for (int start = 0; start < total; start += block) {
            const int frames = std::min(block, total - start);
            nota::dsp::MidiEv input[4]{};
            int count = 0;
            for (const auto& [at, on, pitch] : {std::tuple{128, true, 60}, std::tuple{128, true, 64},
                     std::tuple{30001, false, 60}, std::tuple{30001, false, 64}}) {
                if (at >= start && at < start + frames) input[count++] = {at - start, on, pitch, 1.0f, 0.0f};
            }
            nota::dsp::MidiEv output[256]{};
            int produced = 0;
            arp->process(input, count, output, produced, 256, frames, start / 24000.0, 24000.0, true);
            for (int i = 0; i < produced; ++i) events.push_back({start + output[i].off, output[i].pitch, output[i].on});
        }
        std::stable_sort(events.begin(), events.end(), [](const Event& a, const Event& b) { return a.at < b.at; });
        return events;
    };
    const auto reference = render(64);
    expect(reference.size() > 8u, "Arp overlap scenario plays notes");
    for (const int block : {1, 127, 509, 8192, 48000})
        expect(render(block) == reference,
            "Arp overlapping gates and ratchets match the 64-frame MIDI in every partition");
}

// Chord order over five octaves with eight ratchets queues 160 repeats in one step: none may
// be dropped, in one call or many (#1214 review).
void testArpChordRatchetCapacity() {
    constexpr int total = 24000, perStep = 4 * 5 * 8;
    auto render = [](int block) {
        auto arp = DeviceRegistry::createMidiEffect(static_cast<int32_t>(MidiEffectKind::Arpeggiator));
        arp->setSampleRate(48000, block);
        arp->setParam(9, 0);                                                        // Retrig Off
        arp->setParam(4, 5);                                                        // Octaves 5
        arp->setParam(6, 5);                                                        // Order: Chord
        for (int step = 0; step < 16; ++step) arp->setParam(13 + 3 * 16 + step, 8); // 8 ratchets everywhere
        std::vector<int> ons;
        std::vector<nota::dsp::MidiEv> output(4096);
        for (int start = 0; start < total; start += block) {
            const int frames = std::min(block, total - start);
            nota::dsp::MidiEv input[4]{};
            int count = 0;
            if (start == 0)
                for (const int pitch : {48, 52, 55, 59}) input[count++] = {0, true, pitch, 1.0f, 0.0f};
            int produced = 0;
            arp->process(input, count, output.data(), produced, static_cast<int>(output.size()), frames,
                start / 24000.0, 24000.0, true);
            for (int i = 0; i < produced; ++i)
                if (output[i].on) ons.push_back(start + output[i].off);
        }
        return ons;
    };
    const auto reference = render(64);
    expect(!reference.empty() && reference.size() % perStep == 0, "Arp Chord ratchets play every repeat of each step");
    for (const int block : {1, 509, 24000})
        expect(render(block) == reference, "Arp Chord ratchets match in every partition");
}

void testCapabilities() {
    // ISlotAnnotationDevice (Eq)
    {
        auto eq = DeviceRegistry::createAudioEffect(static_cast<int32_t>(AudioEffectKind::Eq));
        auto* ann = dynamic_cast<caps::ISlotAnnotationDevice*>(eq.get());
        expect(ann != nullptr && ann->slotAnnotationCount() == 8, "Eq exposes 8 slot annotations");
        ann->setSlotAnnotationText(0, "Body", "Warm low shelf");
        expect(ann->slotAnnotationLabel(0) == "Body", "Eq slot label preserved");
        expect(ann->slotAnnotationNote(0) == "Warm low shelf", "Eq slot note preserved");
        const auto state = eq->getState();
        auto eq2 = DeviceRegistry::createAudioEffect(static_cast<int32_t>(AudioEffectKind::Eq));
        eq2->setState(state.data(), static_cast<int32_t>(state.size()));
        auto* ann2 = dynamic_cast<caps::ISlotAnnotationDevice*>(eq2.get());
        expect(ann2 && ann2->slotAnnotationLabel(0) == "Body", "Eq annotation survives state round-trip");
    }

    // ISampleInstrument (Sampler & GrainSynth)
    {
        auto buf = std::make_shared<nota::media::SampleBuffer>();
        buf->channels = 1;
        buf->frames = 512;
        buf->sourceSampleRate = 48000.0;
        buf->samples.assign(512u, 0.25f);
        buf->buildPeakTable();

        auto smp = DeviceRegistry::createInstrument(static_cast<int32_t>(InstrumentKind::Sampler));
        auto* cap = dynamic_cast<caps::ISampleInstrument*>(smp.get());
        expect(cap != nullptr, "Sampler exposes ISampleInstrument");
        cap->setSample(buf, 62, true);
        expect(cap->sample() == buf && cap->rootNote() == 62 && cap->loopEnabled(), "Sampler capability round-trip");

        auto gr = DeviceRegistry::createInstrument(static_cast<int32_t>(InstrumentKind::GrainSynth));
        auto* gcap = dynamic_cast<caps::ISampleInstrument*>(gr.get());
        expect(gcap != nullptr, "GrainSynth exposes ISampleInstrument");
        gcap->setSample(buf, 64, false);
        expect(gcap->sample() == buf && gcap->rootNote() == 64 && !gcap->loopEnabled(), "Grain capability round-trip");
    }

    // IMosaicInstrument
    {
        setMosaicRoot("samples", "/tmp/nonexistent-samples");
        auto mos = DeviceRegistry::createInstrument(static_cast<int32_t>(InstrumentKind::Mosaic));
        auto* mcap = dynamic_cast<caps::IMosaicInstrument*>(mos.get());
        expect(mcap != nullptr, "Mosaic exposes IMosaicInstrument");
        mcap->setProgram("mosaic 1\n");
        expect(!mcap->programText().empty(), "Mosaic stores program text");
    }

    // IWavetableInstrument
    {
        auto wt = DeviceRegistry::createInstrument(static_cast<int32_t>(InstrumentKind::WavetableSynth));
        auto* wcap = dynamic_cast<caps::IWavetableInstrument*>(wt.get());
        expect(wcap != nullptr, "WavetableSynth exposes IWavetableInstrument");
        std::vector<float> sine(static_cast<size_t>(nota::dsp::WavetableAsset::kSize), 0.0f);
        for (size_t i = 0; i < sine.size(); ++i)
            sine[i] = std::sin(2.0f * nota::math::pi<float> * static_cast<float>(i) / static_cast<float>(sine.size()));
        std::shared_ptr<const nota::dsp::WavetableAsset> asset;
        const auto rc = nota::dsp::WavetableAsset::buildFromFrames(
            sine.data(), 1, "TestSine", nota::dsp::WavetableAsset::SingleCycle, asset);
        expect(rc == nota::dsp::WavetableAsset::Ok && asset != nullptr, "build WavetableAsset");
        wcap->setWavetable(0, asset);
        expect(wcap->wavetable(0) == asset && wcap->usesCustomWavetable(0), "Wavetable set and selected");
        const auto state = wcap->serializeState(true);
        expect(!state.empty(), "Wavetable state serialized");
    }

    // IRhythmInstrument
    {
        auto rh = DeviceRegistry::createInstrument(static_cast<int32_t>(InstrumentKind::RhythmMachine));
        auto* rcap = dynamic_cast<caps::IRhythmInstrument*>(rh.get());
        expect(rcap != nullptr && rcap->rhythmVoiceCount() == 8, "Rhythm exposes IRhythmInstrument");
        rcap->setKitName("Factory 909");
        expect(rcap->kitName() == "Factory 909", "Rhythm kit name set");
        const int32_t devIdx = rcap->addVoiceDevice(0, static_cast<int32_t>(AudioEffectKind::Eq));
        expect(devIdx == 0 && rcap->voiceDeviceCount(0) == 1 && rcap->voiceDevice(0, 0) != nullptr,
            "Rhythm voice FX created via DeviceRegistry");
        const int32_t mapIdx = rcap->addMacroMapping(0, 0, 0, 2, 100.0f, 5000.0f);
        caps::RhythmMacroMap m{};
        expect(mapIdx == 0 && rcap->macroMapping(0, m) && m.device == 0 && m.param == 2,
            "Rhythm macro mapping round-trip");
        expect(rcap->removeVoiceDevice(0, 0) && rcap->voiceDeviceCount(0) == 0, "Rhythm voice FX removed");
    }
}

void testRacksAndHelpers() {
    auto rackDev = std::make_shared<RackDevice>();
    expect(rackDev->asRackCapability() != nullptr, "RackDevice implements IRack");
    const int32_t c0 = rackDev->addChain(-1);
    expect(c0 == 0 && rackDev->chainCount() == 1, "RackDevice adds chain");
    const int32_t d0 = rackDev->addChainDevice(c0, static_cast<int32_t>(AudioEffectKind::Delay));
    expect(d0 == 0 && rackDev->chainDeviceCount(c0) == 1, "RackDevice adds chain Delay");
    const auto blob = rackDev->getState();

    auto rackDev2 = std::make_shared<RackDevice>();
    rackDev2->setState(blob.data(), static_cast<int32_t>(blob.size()));
    expect(rackDev2->chainCount() == 1 && rackDev2->chainDeviceCount(0) == 1, "RackDevice state round-trip");

    auto instRack = std::make_shared<RackInstrument>();
    const int32_t ic0 = instRack->addChain(static_cast<int32_t>(InstrumentKind::Synth));
    expect(ic0 == 0 && instRack->chainInstrumentKind(0) == 0, "RackInstrument chain Synth");
    expect(instRack->addChain(static_cast<int32_t>(InstrumentKind::InstrumentRack)) == -1 ||
               instRack->chainInstrument(1) == nullptr,
        "InstrumentRack never nests inside another rack");

    auto drumRack = std::make_shared<DrumRack>();
    const int32_t pad0 = drumRack->addChain(static_cast<int32_t>(InstrumentKind::Sampler));
    drumRack->setChainTriggerNote(pad0, 36);
    drumRack->setChainChoke(pad0, 1);
    drumRack->setSampleRate(48000.0);
    drumRack->noteOn(36, 0.9f);
    std::vector<float> out(256u * 2u, 0.0f);
    drumRack->render(out.data(), 256);
    drumRack->allNotesOff();

    auto midiRack = std::make_shared<MidiRack>();
    expect(midiRack->chainCount() == 1, "MidiRack starts with one chain");
    expect(midiRack->addChainMidiDevice(0, static_cast<int32_t>(MidiEffectKind::MidiScale)) == 0,
        "MidiRack adds chain MIDI effect");

    expect(twinParamFromV1(0) == 0, "twinParamFromV1 global index preserved");
    expect(twinParamFromV1(600) > 600, "twinParamFromV1 shifts post-v1 indices");
    expect(reverbCombWrapSelfTest(), "Reverb comb wrap self-test passes");
    expect(runBuiltinFxSelfTest(), "Built-in FX + SIMD self-test passes");

    {
        auto findFlag = [](nota::dsp::Device& dev, const char* target) -> uint32_t {
            for (int32_t i = 0; i < dev.paramCount(); ++i)
                if (std::strcmp(dev.paramName(i), target) == 0) return dev.paramFlags(i);
            return 0xffffffffu;
        };
        auto eq = DeviceRegistry::createAudioEffect(static_cast<int32_t>(AudioEffectKind::Eq));
        expect(eq != nullptr, "create Eq for paramFlags");
        if (eq) {
            expect(findFlag(*eq, "View") == nota::dsp::kParamEditorView, "Eq View flag");
            expect(findFlag(*eq, "Analyzer") == nota::dsp::kParamDisplayState, "Eq Analyzer flag");
            expect(findFlag(*eq, "Solo Band") == (nota::dsp::kParamDisplayState | nota::dsp::kParamNoPreset),
                "Eq Solo Band flag");
            expect(findFlag(*eq, "Phase Mode") == nota::dsp::kParamConfig, "Eq Phase Mode flag");
            expect(findFlag(*eq, "Linear Quality") == nota::dsp::kParamConfig, "Eq Linear Quality flag");
            expect(findFlag(*eq, "Labels") == nota::dsp::kParamDisplayState, "Eq Labels flag");
            expect(findFlag(*eq, "Analyzer Tilt") == nota::dsp::kParamDisplayState, "Eq Analyzer Tilt flag");
            expect(findFlag(*eq, "Output") == nota::dsp::kParamSound, "Eq Output sound flag");
        }
        auto dyn = DeviceRegistry::createAudioEffect(static_cast<int32_t>(AudioEffectKind::DynamicEq));
        if (dyn) {
            expect(findFlag(*dyn, "View") == nota::dsp::kParamEditorView, "DynEq View flag");
            expect(findFlag(*dyn, "Solo") == (nota::dsp::kParamDisplayState | nota::dsp::kParamNoPreset),
                "DynEq Solo flag");
            expect(findFlag(*dyn, "Lookahead") == nota::dsp::kParamConfig, "DynEq Lookahead flag");
            expect(findFlag(*dyn, "Collision") == nota::dsp::kParamDisplayState, "DynEq Collision flag");
            expect(findFlag(*dyn, "Piano Ruler") == nota::dsp::kParamDisplayState, "DynEq Piano Ruler flag");
            expect(findFlag(*dyn, "Output") == nota::dsp::kParamSound, "DynEq Output sound flag");
        }
        auto color = DeviceRegistry::createAudioEffect(static_cast<int32_t>(AudioEffectKind::Color));
        if (color) {
            expect(findFlag(*color, "View") == nota::dsp::kParamEditorView, "Color View flag");
            expect(findFlag(*color, "") == nota::dsp::kParamEditorView, "Color retired slot flag");
            expect(findFlag(*color, "FFT size") == (nota::dsp::kParamConfig | nota::dsp::kParamNoPreset),
                "Color FFT size flag");
            expect(findFlag(*color, "Gate") == nota::dsp::kParamConfig, "Color Gate flag");
            expect(findFlag(*color, "Pre enabled") == nota::dsp::kParamConfig, "Color Pre enabled flag");
            expect(findFlag(*color, "Mix") == nota::dsp::kParamSound, "Color Mix sound flag");
        }
        auto lens = DeviceRegistry::createAudioEffect(static_cast<int32_t>(AudioEffectKind::Lens));
        if (lens) {
            expect(findFlag(*lens, "View") == nota::dsp::kParamEditorView, "Lens View flag");
            expect(findFlag(*lens, "Graph") == nota::dsp::kParamDisplayState, "Lens Graph flag");
        }
        auto prism = DeviceRegistry::createAudioEffect(static_cast<int32_t>(AudioEffectKind::Prism));
        if (prism) {
            expect(findFlag(*prism, "View") == nota::dsp::kParamEditorView, "Prism View flag");
            expect(findFlag(*prism, "Solo") == nota::dsp::kParamDisplayState, "Prism Solo flag");
        }
    }
}

} // namespace

int main() {
    testRegistrationAndSlugs();
    testArpEventTiming();
    testArpOverlapPartitions();
    testArpChordRatchetCapacity();
    testFluxSilentGapPartitions();
    testAudioPartitions();
    testCapabilities();
    testRacksAndHelpers();
    return gFailures == 0 ? EXIT_SUCCESS : EXIT_FAILURE;
}
