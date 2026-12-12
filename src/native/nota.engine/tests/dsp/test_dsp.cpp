// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/dsp/Device.h"
#include <nota/math/Constants.h>
#include "nota/dsp/DeviceRegistry.h"
#include "nota/dsp/EditorPreview.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/MidiDevice.h"
#include "nota/dsp/MidiTypes.h"
#include "nota/dsp/capabilities/ISampleInstrument.h"
#include "nota/dsp/capabilities/IWavetableInstrument.h"
#include "nota/dsp/poly/PolyVoiceManager.h"
#include "nota/dsp/poly/SynthVoice.h"
#include "nota/dsp/primitives/BiquadCascade.h"
#include "nota/dsp/primitives/Convolution.h"
#include "nota/dsp/primitives/Oversampler.h"
#include "nota/dsp/primitives/SpectrumAnalyzer.h"
#include "nota/dsp/rt/OutputRouting.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/dsp/rt/SnapshotHistory.h"
#include "nota/dsp/rt/SpscRingBuffer.h"
#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <memory>
#include <utility>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

class DummyDevice final : public nota::dsp::Device {
  public:
    void setSampleRate(double /*sr*/, int32_t /*maxBlock*/) override {}
    void process(float* /*buf*/, int32_t /*frames*/) override {}
    int32_t builtinKind() const override { return 99; }
};

class DummyInstrument final : public nota::dsp::Instrument, public nota::dsp::capabilities::ISampleInstrument {
  public:
    void setSampleRate(double /*sr*/) override {}
    void noteOn(int32_t /*pitch*/, float /*vel*/) override {}
    void noteOff(int32_t /*pitch*/) override {}
    void allNotesOff() override {}
    void render(float* /*out*/, int32_t /*frames*/) override {}
    int32_t kind() const override { return 77; }

    void setSample(std::shared_ptr<nota::media::SampleBuffer> s, int32_t r, bool l) override {
        smp_ = std::move(s);
        root_ = r;
        loop_ = l;
    }
    void setRoot(int32_t r) override { root_ = r; }
    std::shared_ptr<nota::media::SampleBuffer> sample() const override { return smp_; }
    int32_t rootNote() const override { return root_; }
    bool loopEnabled() const override { return loop_; }

  private:
    std::shared_ptr<nota::media::SampleBuffer> smp_;
    int32_t root_ = 60;
    bool loop_ = false;
};

class DummyMidi final : public nota::dsp::MidiDevice {
  public:
    void process(const nota::dsp::MidiEv* /*in*/, int /*nIn*/, nota::dsp::MidiEv* /*out*/, int& nOut, int /*maxOut*/,
        int32_t /*frames*/, double /*beatStart*/, double /*spb*/, bool /*playing*/) override {
        nOut = 0;
    }
    int32_t midiKind() const override { return 55; }
};

TEST_CASE("DSP: Device registry and capabilities") {
    nota::dsp::DeviceRegistry::clearForTests();
    nota::dsp::DeviceRegistry::registerAudioEffect(99, [] { return std::make_shared<DummyDevice>(); }, true);
    nota::dsp::DeviceRegistry::registerInstrument(77, [] { return std::make_shared<DummyInstrument>(); });
    nota::dsp::DeviceRegistry::registerMidiEffect(55, [] { return std::make_shared<DummyMidi>(); });

    auto d = nota::dsp::DeviceRegistry::createAudioEffect(99);
    auto dc = nota::dsp::DeviceRegistry::createChainEffect(99);
    auto i = nota::dsp::DeviceRegistry::createInstrument(77);
    auto m = nota::dsp::DeviceRegistry::createMidiEffect(55);

    SECTION("Device registry") {
        CHECK(nota::dsp::DeviceRegistry::hasAudioEffect(99));
        CHECK(nota::dsp::DeviceRegistry::hasChainEffect(99));
        CHECK(nota::dsp::DeviceRegistry::hasInstrument(77));
        CHECK(nota::dsp::DeviceRegistry::hasMidiEffect(55));
        CHECK((d != nullptr && d->builtinKind() == 99));
        CHECK((dc != nullptr && dc->builtinKind() == 99));
        CHECK((i != nullptr && i->kind() == 77));
        CHECK((m != nullptr && m->midiKind() == 55));
    }

    SECTION("Capabilities") {
        auto* cap = dynamic_cast<nota::dsp::capabilities::ISampleInstrument*>(i.get());
        REQUIRE(cap != nullptr);
        cap->setRoot(48);
        CHECK(cap->rootNote() == 48);
    }

    nota::dsp::DeviceRegistry::clearForTests();
}

TEST_CASE("DSP: Single process counters") {
    CHECK(!nota::dsp::anyOpenPluginEditor());
    CHECK(!nota::dsp::anyNeverSleepDevice());
    CHECK(!nota::dsp::heldMidiKeysRead());

    {
        nota::dsp::HeldMidiKeyReader reader;
        CHECK(nota::dsp::heldMidiKeysRead());
        nota::dsp::SilenceGate gate(128);
        gate.setHoldAwake(true);
        CHECK(nota::dsp::anyOpenPluginEditor());

        DummyDevice dev;
        dev.setSleepMode(nota::dsp::PluginSleepMode::Never);
        CHECK(nota::dsp::anyNeverSleepDevice());
    }

    CHECK(!nota::dsp::heldMidiKeysRead());
    CHECK(!nota::dsp::anyOpenPluginEditor());
    CHECK(!nota::dsp::anyNeverSleepDevice());

    const uint64_t l1 = nota::dsp::nextDeviceLineage();
    const uint64_t l2 = nota::dsp::nextDeviceLineage();
    CHECK(l2 > l1);

    const auto p1 = nota::dsp::EditorPreview::make({1, 2, 3});
    const auto p2 = nota::dsp::EditorPreview::make({4, 5});
    CHECK((!p1.empty() && p2.serial > p1.serial));
}

TEST_CASE("DSP: RT containers and routing") {
    SECTION("RT containers") {
        nota::dsp::CommandQueue q;
        CHECK(q.push({nota::dsp::CommandType::TransportPlay, 1, 2, 120.0, 0.0, 0.5f}));
        nota::dsp::Command cmd;
        CHECK((q.pop(cmd) && cmd.type == nota::dsp::CommandType::TransportPlay && cmd.i0 == 1));
        CHECK(!q.pop(cmd));

        nota::dsp::SnapshotHistory<int> hist;
        hist.publish(std::make_shared<int>(42));
        CHECK((hist.live() != nullptr && *hist.live() == 42));
        {
            nota::dsp::SnapshotHistory<int>::RenderScope scope(hist);
            CHECK(!hist.hasPendingRetire());
        }
        hist.publish(std::make_shared<int>(99));
        CHECK((*hist.live() == 99 && hist.hasPendingRetire()));
        { nota::dsp::SnapshotHistory<int>::RenderScope s1(hist); }
        { nota::dsp::SnapshotHistory<int>::RenderScope s2(hist); }
        CHECK(!hist.hasPendingRetire());
    }

    SECTION("Routing") {
        const nota::dsp::OutputRouting r{0, 2, 2, 2};
        CHECK(nota::dsp::validRouting(r));
        const auto resolved = nota::dsp::resolveRouting(r, 4);
        CHECK((resolved.mainWidth == 2 && resolved.cueFirst == 2 && resolved.cueWidth == 2 && resolved.flags == 0));
    }
}

TEST_CASE("DSP: Primitives and wavetable") {
    SECTION("Primitives") {
        // Biquad + SVF + Ladder + DelayLine + Oversampler + TruePeakMeter
        nota::dsp::BiquadCascade eq;
        eq.setStages(1);
        eq.setSection(0, nota::dsp::BiquadCascade::lowpass(48000.0, 1000.0, nota::math::rounded::invSqrt2To4Places));
        std::array<float, 64> stereo{};
        stereo[0] = 1.0f;
        stereo[1] = 1.0f;
        eq.processBlock(stereo.data(), 32, nota::dsp::BiquadChannel::Stereo);
        CHECK((std::isfinite(stereo[0]) && stereo[0] > 0.0f && stereo[0] < 1.0f));

        nota::dsp::Oversampler os;
        os.prepare(32);
        os.setActive(4);
        std::array<float, 64> osBuf{};
        osBuf[0] = 0.5f;
        osBuf[1] = -0.5f;
        os.process(osBuf.data(), 32, [](float& l, float& r, int32_t) {
            l *= 0.5f;
            r *= 0.5f;
        });
        CHECK((std::isfinite(osBuf[0]) && std::fabs(osBuf[0]) < 1.0f));

        // ConvKernel impulse response test (delta kernel => output matches input)
        std::vector<std::vector<float>> ir(1, std::vector<float>(256, 0.0f));
        ir[0][0] = 1.0f;
        auto kernel = nota::dsp::ConvKernel::build(ir, {{0, 0, 0}, {0, 1, 0}}, 1, false, true, 128, 48000.0);
        REQUIRE(kernel != nullptr);
        CHECK(kernel->latency == 0);
        std::array<float, 128> inL{}, inR{}, outL{}, outR{};
        inL[0] = 0.75f;
        kernel->process(inL.data(), inR.data(), outL.data(), outR.data(), 128);
        CHECK_THAT(outL[0], Catch::Matchers::WithinAbs(0.75f, 1e-4f));
        CHECK_THAT(outR[0], Catch::Matchers::WithinAbs(0.75f, 1e-4f));

        // SpectrumAnalyzer 1 kHz sine peak
        nota::dsp::SpectrumAnalyzer spec;
        spec.prepare(48000.0);
        const uint32_t kRing = static_cast<uint32_t>(spec.fftSize());
        std::vector<float> ring(kRing, 0.0f);
        for (uint32_t i = 0; i < kRing; ++i) {
            ring[i] = std::sin(2.0f * nota::math::pi<float> * 1000.0f * static_cast<float>(i) / 48000.0f);
        }
        spec.analyse(ring.data(), kRing - 1u, kRing, 0.0, false);
        CHECK(spec.valid());
        int32_t maxIdx = 0;
        for (int32_t i = 1; i < nota::dsp::SpectrumAnalyzer::kPoints; ++i) {
            if (spec.curve()[i] > spec.curve()[maxIdx]) maxIdx = i;
        }
        CHECK((maxIdx > 100 && maxIdx < 180));

        // SpectrumAnalyzer pink noise flatness (100 Hz - 15 kHz) matching 8192-pt / 1/8-oct resolution
        nota::dsp::SpectrumAnalyzer pinkSpec;
        pinkSpec.prepare(44100.0);
        const uint32_t pRing = static_cast<uint32_t>(pinkSpec.fftSize());
        std::vector<float> pBuf(pRing, 0.0f);
        std::vector<double> pSum(static_cast<std::size_t>(nota::dsp::SpectrumAnalyzer::kPoints), 0.0);
        uint32_t rng = 0x12345678u;
        double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
        uint32_t wPos = 0;
        const int kFrames = 30;
        for (int f = 0; f < kFrames; ++f) {
            const int hop = f == 0 ? static_cast<int>(pRing) : 1470;
            for (int i = 0; i < hop; ++i) {
                rng = rng * 1664525u + 1013904223u;
                double white = (static_cast<double>(rng) / 4294967296.0) * 2.0 - 1.0;
                b0 = 0.99886 * b0 + white * 0.0555179;
                b1 = 0.99332 * b1 + white * 0.0750759;
                b2 = 0.96900 * b2 + white * 0.1538520;
                b3 = 0.86650 * b3 + white * 0.3104856;
                b4 = 0.55000 * b4 + white * 0.5329522;
                b5 = -0.7616 * b5 - white * 0.0168980;
                double pink = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.05;
                b6 = white * 0.115926;
                pBuf[wPos & (pRing - 1u)] = static_cast<float>(pink);
                ++wPos;
            }
            pinkSpec.analyse(pBuf.data(), pRing - 1u, wPos, 0.033, false);
            for (int32_t i = 0; i < nota::dsp::SpectrumAnalyzer::kPoints; ++i)
                pSum[static_cast<std::size_t>(i)] += pinkSpec.curve()[i];
        }
        double pMin = 1e9, pMax = -1e9;
        std::vector<double> pBand;
        for (int32_t i = 0; i < nota::dsp::SpectrumAnalyzer::kPoints; ++i) {
            double hz = nota::dsp::SpectrumAnalyzer::kLo *
                        std::pow(nota::dsp::SpectrumAnalyzer::kHi / nota::dsp::SpectrumAnalyzer::kLo,
                            static_cast<double>(i) / static_cast<double>(nota::dsp::SpectrumAnalyzer::kPoints - 1));
            if (hz >= 100.0 && hz <= 15000.0) {
                double v = pSum[static_cast<std::size_t>(i)] / kFrames;
                pMin = std::min(pMin, v);
                pMax = std::max(pMax, v);
                pBand.push_back(v);
            }
        }
        std::sort(pBand.begin(), pBand.end());
        double pMid = pBand[pBand.size() / 2u];
        CHECK(((pMin - pMid) > -3.0 && (pMax - pMid) < 3.0));

        // PolyVoiceManager
        nota::dsp::PolyVoiceManager<nota::dsp::SynthVoice, 8> pvm;
        auto* v = pvm.noteOn(60, 0.8f);
        CHECK((v != nullptr && v->pitch == 60 && pvm.activeCount() == 1));
        pvm.noteOff(60);
        CHECK(pvm.voices()[0].released);
    }

    SECTION("Wavetable") {
        // WavetableAsset round-trip
        std::vector<float> cycle(2048, 0.0f);
        for (std::size_t i = 0; i < cycle.size(); ++i) {
            cycle[i] = std::sin(2.0f * nota::math::pi<float> * static_cast<float>(i) / 2048.0f);
        }
        std::shared_ptr<const nota::dsp::WavetableAsset> wt;
        const int32_t res = nota::dsp::WavetableAsset::buildFromMono(
            cycle.data(), static_cast<int64_t>(cycle.size()), 2048, "sine", false, wt);
        CHECK(res == nota::dsp::WavetableAsset::Ok);
        CHECK((wt != nullptr && wt->frames == 1));
    }
}

} // namespace
