// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "fixtures/FakeAsioDriver.h"
#include "nota/core/ConfigFile.h"
#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/dsp/rt/MidiControllerTypes.h"
#include "nota/io/audio/AudioConfigStore.h"
#include "nota/io/audio/AudioDriverRegistry.h"
#include "nota/io/audio/AudioIoTypes.h"
#include "nota/io/audio/MiniaudioBufferPolicy.h"
#include "nota/io/audio/NullAudioDriver.h"
#include "nota/io/audio/asio/AsioDriverApi.h"
#include "nota/io/audio/OutputRouter.h"
#include "nota/io/audio/asio/AsioDriverList.h"
#include "nota/io/audio/asio/AsioSampleFormat.h"
#include "nota/io/audio/asio/AsioSession.h"
#include "nota/io/gamepad/GamepadInput.h"
#include "nota/io/gamepad/GamepadTypes.h"
#include "nota/io/gamepad/IGamepadDriver.h"
#include "nota/io/midi/MidiDriverRegistry.h"
#include "nota/io/midi/MidiParser.h"
#include "nota/io/midi/MidiTypes.h"
#include "nota/io/midi/MpeInput.h"
#include "nota/io/midi/NullMidiDriver.h"

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <filesystem>
#include <memory>
#include <string>
#include <system_error>
#include <string_view>
#include <thread>
#include <utility>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

namespace audio = nota::io::audio;
namespace asio = nota::io::audio::asio;
namespace midi = nota::io::midi;
namespace gamepad = nota::io::gamepad;

using nota::test::FakeAsioDriver;

double sampleLsb(asio::SampleType t) {
    switch (t) {
    case asio::SampleType::Int16LSB:
    case asio::SampleType::Int32LSB16: return 1.0 / 32768.0;
    case asio::SampleType::Int32LSB18: return 1.0 / 131072.0;
    case asio::SampleType::Int32LSB20: return 1.0 / 524288.0;
    case asio::SampleType::Int24LSB:
    case asio::SampleType::Int32LSB24: return 1.0 / 8388608.0;
    case asio::SampleType::Int32LSB: return 1.0 / 2147483648.0;
    default: return 0.0;
    }
}

struct Rig {
    asio::AsioSession session;
    FakeAsioDriver* fake = nullptr;
    bool open(
        FakeAsioDriver::Config cfg, asio::AsioSession::Options opt = {}, void (*tweak)(FakeAsioDriver&) = nullptr) {
        auto d = std::make_unique<FakeAsioDriver>(std::move(cfg));
        fake = d.get();
        if (tweak) tweak(*d);
        return session.open(std::move(d), opt);
    }
};

TEST_CASE("IO: Audio registry and null driver") {
    SECTION("Audio registry") {
        audio::registerBuiltinAudioDrivers();
        auto& reg = audio::AudioDriverRegistry::instance();
        CHECK(reg.find("null") != nullptr);
        CHECK(reg.defaultDriver() != nullptr);
        (void)asio::enumerateAsioDrivers();
    }

    SECTION("Null driver") {
        audio::NullAudioDriver nullDrv;
        auto devs = nullDrv.enumerateDevices(false);
        CHECK((devs.size() == 1 && devs[0].uid == "null:out"));
        CHECK(nullDrv.effectiveDeviceUid("missing", true) == "null:in");

        auto out = nullDrv.createOutputStream();
        auto in = nullDrv.createInputStream();
        REQUIRE(out != nullptr);
        REQUIRE(in != nullptr);
        audio::OutputStreamConfig cfg;
        cfg.sampleRate = 48000.0;
        cfg.bufferFrames = 512;
        CHECK(out->start([](float*, float*, int32_t) {}, cfg));
        CHECK((out->isRunning() && out->silentFallback()));
        CHECK((out->sampleRate() == 48000.0 && out->bufferFrames() == 512));
        CHECK(out->createCoupledInputStream() == nullptr);
        out->stop();
        CHECK(!out->isRunning());

        CHECK(in->start([](const float*, int32_t, int32_t) {}, 0, 44100.0));
        CHECK((in->isRunning() && in->channelCount() == 2 && in->channelName(0) == "Null In 1"));
        in->stop();
        CHECK((!in->isRunning() && in->channelCount() == 0));
    }
}

TEST_CASE("IO: miniaudio buffer policy") {
    // The miniaudio driver hands this count to every device it opens (#1385). On Linux the
    // PulseAudio/ALSA backends derive the stream's target length from it, and a single period
    // avoids the rounding that crackles some interfaces under pipewire-pulse; Windows keeps
    // WASAPI's long-standing three-period default.
    SECTION("Period count is a sane, platform-stable value") {
        STATIC_REQUIRE(audio::MiniaudioBufferPolicy::periods >= 1);
        STATIC_REQUIRE(audio::MiniaudioBufferPolicy::periods <= 4);
#if defined(_WIN32)
        STATIC_REQUIRE(audio::MiniaudioBufferPolicy::periods == 3);
#else
        STATIC_REQUIRE(audio::MiniaudioBufferPolicy::periods == 1);
#endif
    }
}

TEST_CASE("IO: ASIO formats") {
    const asio::SampleType types[] = {asio::SampleType::Int16LSB, asio::SampleType::Int24LSB,
        asio::SampleType::Int32LSB, asio::SampleType::Float32LSB, asio::SampleType::Float64LSB,
        asio::SampleType::Int32LSB16, asio::SampleType::Int32LSB18, asio::SampleType::Int32LSB20,
        asio::SampleType::Int32LSB24};
    std::vector<float> src{-1.0f, -0.5f, 0.0f, 0.5f, 1.0f};
    for (int i = 0; i < 64; ++i) src.push_back(0.8f * std::sin(static_cast<float>(i) * 0.37f));
    const auto n = static_cast<int32_t>(src.size());
    for (asio::SampleType t : types) {
        CHECK(asio::isSupported(t));
        std::vector<uint8_t> raw(static_cast<std::size_t>(n) * 8u);
        std::vector<float> back(static_cast<std::size_t>(n) * 2u, 7.0f);
        asio::fromFloat(src.data(), 1, t, raw.data(), n);
        asio::toFloat(raw.data(), t, back.data(), n, 2);
        for (int32_t i = 0; i < n; ++i) {
            CHECK_THAT(back[static_cast<std::size_t>(i) * 2u],
                Catch::Matchers::WithinAbs(src[static_cast<std::size_t>(i)], sampleLsb(t) * 1.01 + 1e-7));
        }
        CHECK(back[1] == 7.0f);
    }
    for (asio::SampleType t : {asio::SampleType::Int16MSB, asio::SampleType::Int24MSB, asio::SampleType::Int32MSB,
             asio::SampleType::Float32MSB, asio::SampleType::Float64MSB, asio::SampleType::Int32MSB16,
             asio::SampleType::Int32MSB24, asio::SampleType::DSDInt8LSB1, asio::SampleType::DSDInt8MSB1,
             asio::SampleType::DSDInt8NER8}) {
        CHECK(!asio::isSupported(t));
    }
}

TEST_CASE("IO: ASIO routing and duplex") {
    SECTION("Routing") {
        for (asio::SampleType t : {asio::SampleType::Int32LSB, asio::SampleType::Float32LSB}) {
            Rig rig;
            FakeAsioDriver::Config cfg;
            cfg.inputs = 0;
            cfg.outputs = 8;
            cfg.outputType = t;
            asio::AsioSession::Options opt;
            opt.outputPair = 2;
            CHECK(rig.open(cfg, opt));
            rig.session.setRenderCallback([](float* out, float*, int32_t n) {
                for (int32_t i = 0; i < n; ++i) {
                    out[i * 2] = 0.25f;
                    out[i * 2 + 1] = -0.5f;
                }
            });
            CHECK(rig.session.start());
            rig.fake->pump(100);
            const auto& l = rig.fake->written(2);
            const auto& r = rig.fake->written(3);
            CHECK((l.size() == 100u * 64u && r.size() == l.size()));
            for (std::size_t i = 0; i < l.size(); ++i) {
                CHECK_THAT(l[i], Catch::Matchers::WithinAbs(0.25f, sampleLsb(t)));
                CHECK_THAT(r[i], Catch::Matchers::WithinAbs(-0.5f, sampleLsb(t)));
            }
            for (int32_t ch : {0, 1, 4, 5, 6, 7}) CHECK(!rig.fake->nonZeroBytes(ch));
            CHECK(rig.fake->outputReadyCalls() == 100);
            rig.session.close();
        }

        Rig mono;
        FakeAsioDriver::Config cfg;
        cfg.inputs = 0;
        cfg.outputs = 1;
        CHECK(mono.open(cfg));
        mono.session.setRenderCallback([](float* out, float*, int32_t n) {
            for (int32_t i = 0; i < n; ++i) {
                out[i * 2] = 0.2f;
                out[i * 2 + 1] = 0.6f;
            }
        });
        CHECK(mono.session.start());
        mono.fake->pump(4);
        const auto& m = mono.fake->written(0);
        REQUIRE(!m.empty());
        CHECK_THAT(m.front(), Catch::Matchers::WithinAbs(0.4f, 1e-6f));
        CHECK_THAT(m.back(), Catch::Matchers::WithinAbs(0.4f, 1e-6f));

        Rig cueRig;
        FakeAsioDriver::Config c6;
        c6.inputs = 0;
        c6.outputs = 6;
        CHECK(cueRig.open(c6));
        cueRig.session.setRenderCallback([](float* main, float* cue, int32_t n) {
            for (int32_t i = 0; i < n; ++i) {
                main[i * 2] = 0.25f;
                main[i * 2 + 1] = 0.25f;
                cue[i * 2] = -0.5f;
                cue[i * 2 + 1] = -0.5f;
            }
        });
        cueRig.session.setOutputRouting(audio::OutputRouting{0, 2, 4, 2});
        CHECK(cueRig.session.start());
        cueRig.fake->pump(2);
        REQUIRE(!cueRig.fake->written(0).empty());
        REQUIRE(!cueRig.fake->written(4).empty());
        CHECK_THAT(cueRig.fake->written(0).back(), Catch::Matchers::WithinAbs(0.25f, 1e-6f));
        CHECK_THAT(cueRig.fake->written(4).back(), Catch::Matchers::WithinAbs(-0.5f, 1e-6f));
        CHECK((!cueRig.fake->nonZeroBytes(2) && !cueRig.fake->nonZeroBytes(3)));
        cueRig.session.setOutputRouting(audio::OutputRouting{0, 2, 6, 2});
        cueRig.fake->pump(1);
        REQUIRE(!cueRig.fake->written(0).empty());
        CHECK_THAT(cueRig.fake->written(0).back(), Catch::Matchers::WithinAbs(0.25f, 1e-6f));
        cueRig.session.close();
    }

    SECTION("Duplex") {
        Rig duplex;
        FakeAsioDriver::Config dcfg;
        dcfg.inputs = 4;
        dcfg.outputs = 2;
        dcfg.inputType = asio::SampleType::Int24LSB;
        dcfg.inputSignal = [](int32_t ch, int64_t) { return 0.1f * static_cast<float>(ch + 1); };
        asio::AsioSession::Options dopt;
        dopt.inputPair = 2;
        CHECK(duplex.open(dcfg, dopt));
        std::vector<char> order;
        float got[4]{};
        int32_t gotChannels = 0;
        const audio::InputCallback inCb = [&](const float* s, int32_t, int32_t channels) {
            order.push_back('i');
            gotChannels = channels;
            for (int32_t c = 0; c < 4; ++c) got[c] = c < channels ? s[c] : -1.0f;
        };
        duplex.session.setRenderCallback([&](float*, float*, int32_t) { order.push_back('r'); });
        CHECK(duplex.session.setInputCallback(&inCb));
        CHECK(duplex.session.start());
        duplex.fake->pump(3);
        CHECK((order == std::vector<char>{'i', 'r', 'i', 'r', 'i', 'r'}));
        CHECK(gotChannels == 4);
        CHECK_THAT(got[0], Catch::Matchers::WithinAbs(0.1f, 1e-6f));
        CHECK_THAT(got[3], Catch::Matchers::WithinAbs(0.4f, 1e-6f));
        CHECK(duplex.session.setInputCallback(nullptr));
        duplex.fake->pump(1);
        CHECK(order.size() == 7);
        duplex.session.close();
    }
}

TEST_CASE("IO: ASIO resets and failures") {
    SECTION("Resets") {
        Rig rig;
        FakeAsioDriver::Config cfg;
        asio::AsioSession::Options opt;
        opt.sampleRate = 96000.0;
        CHECK(rig.open(cfg, opt));
        CHECK((rig.session.sampleRateRefused() && rig.session.sampleRate() == 48000.0));
        CHECK(rig.session.start());
        for (int32_t sel : {asio::kResetRequest, asio::kBufferSizeChange, asio::kLatenciesChanged}) {
            CHECK(rig.fake->sendMessage(sel) == 1);
            CHECK(rig.session.pollEvent() == asio::AsioSession::kEventResetRequested);
            CHECK(rig.session.pollEvent() == asio::AsioSession::kEventNone);
        }
        rig.fake->changeSampleRate(44100.0);
        CHECK(rig.session.pollEvent() == asio::AsioSession::kEventResetRequested);
        CHECK(rig.session.driverChangedRate() == 44100.0);
        rig.fake->pump(3);
        CHECK(rig.session.pollEvent() == asio::AsioSession::kEventNone);
        rig.fake->setPositionStep(64 + 37);
        rig.fake->pump(2);
        CHECK(rig.session.pollEvent() == asio::AsioSession::kEventResetRequested);

        rig.fake->setPositionStep(0);
        rig.session.setWatchdogTimeout(std::chrono::milliseconds(30));
        rig.fake->setPanelOpen(true);
        rig.fake->sendMessage(asio::kResetRequest);
        std::this_thread::sleep_for(std::chrono::milliseconds(60));
        CHECK(rig.session.pollEvent() == asio::AsioSession::kEventNone);
        rig.fake->setPanelOpen(false);
        CHECK(rig.session.pollEvent() == asio::AsioSession::kEventResetRequested);
    }

    SECTION("Failures") {
        Rig busy;
        FakeAsioDriver::Config cfg;
        cfg.initFails = true;
        CHECK((!busy.open(cfg) && busy.session.failure() == asio::AsioSession::Failure::InitFailed));

        Rig msb;
        CHECK((!msb.open(FakeAsioDriver::Config{}, {}, [](FakeAsioDriver& d) {
            d.setOutputType(1, asio::SampleType::Int32MSB);
        }) && msb.session.failure() == asio::AsioSession::Failure::UnsupportedFormat));

        Rig none;
        FakeAsioDriver::Config noOut;
        noOut.outputs = 0;
        CHECK((!none.open(noOut) && none.session.failure() == asio::AsioSession::Failure::NoOutputs));

        Rig silent;
        CHECK(silent.open(FakeAsioDriver::Config{}));
        silent.session.setWatchdogTimeout(std::chrono::milliseconds(40));
        CHECK(silent.session.start());
        silent.fake->setStopsCallingBack(true);
        std::this_thread::sleep_for(std::chrono::milliseconds(80));
        CHECK(silent.session.pollEvent() == asio::AsioSession::kEventDriverFailed);
        silent.session.close();

        asio::AsioSession stuck;
        auto drv = std::make_unique<FakeAsioDriver>(FakeAsioDriver::Config{});
        FakeAsioDriver* fake = drv.get();
        CHECK(stuck.open(std::move(drv), {}));
        std::atomic<bool> inRender{false};
        std::atomic<bool> release{false};
        stuck.setRenderCallback([&](float* out, float*, int32_t n) {
            inRender.store(true);
            while (!release.load()) std::this_thread::sleep_for(std::chrono::milliseconds(1));
            std::fill(out, out + static_cast<std::size_t>(n) * 2u, 0.5f);
        });
        CHECK(stuck.start());
        std::thread audio([fake] { fake->pump(1); });
        while (!inRender.load()) std::this_thread::sleep_for(std::chrono::milliseconds(1));
        stuck.close();
        CHECK(stuck.wedged());
        release.store(true);
        audio.join();
        CHECK((!fake->written(0).empty() && fake->written(0).front() == 0.5f));
        CHECK((!stuck.open(std::make_unique<FakeAsioDriver>(FakeAsioDriver::Config{}), {}) &&
               stuck.failure() == asio::AsioSession::Failure::Timeout));
    }
}

TEST_CASE("IO: Config stores") {
    namespace fs = std::filesystem;
    const std::string saved = nota::core::cfgfile::dataDirOverride();
    std::error_code ec;
    const fs::path dir =
        fs::temp_directory_path(ec) /
        ("nota-test-io-" + std::to_string(std::chrono::steady_clock::now().time_since_epoch().count()));
    nota::core::cfgfile::setDataDirOverride(dir.string());

    audio::AudioConfig ac;
    ac.outputDeviceUid = "dev-out";
    ac.inputDeviceUid = "dev-in";
    ac.sampleRate = 96000.0;
    ac.bufferFrames = 128;
    ac.asioDriverClsid = "{11111111-2222-3333-4444-555555555555}";
    ac.asioDriverName = "Fake ASIO";
    ac.asioOutputPair = 4;
    ac.asioInputPair = 2;
    audio::saveAudioConfig(ac);
    const audio::AudioConfig ab = audio::loadAudioConfig();
    CHECK((ab.outputDeviceUid == "dev-out" && ab.inputDeviceUid == "dev-in"));
    CHECK((ab.sampleRate == 96000.0 && ab.bufferFrames == 128));
    CHECK((ab.asioOutputPair == 4 && ab.asioInputPair == 2));

    midi::MidiConfig mc;
    mc.disabledInputUids = {"1234", "abcd"};
    mc.mpe = false;
    mc.mpeBendRange = 24;
    midi::saveMidiConfig(mc);
    const midi::MidiConfig mb = midi::loadMidiConfig();
    CHECK((mb.disabledInputUids == mc.disabledInputUids && !mb.mpe && mb.mpeBendRange == 24));

    nota::core::cfgfile::setDataDirOverride(saved);
    fs::remove_all(dir, ec);
}

TEST_CASE("IO: MIDI and MPE") {
    SECTION("MIDI") {
        midi::registerBuiltinMidiDrivers();
        CHECK(midi::MidiDriverRegistry::instance().find("null") != nullptr);
        midi::NullMidiDriver nullMidi;
        auto in = nullMidi.createInput();
        auto out = nullMidi.createOutput();
        REQUIRE(in != nullptr);
        REQUIRE(out != nullptr);
        CHECK(in->open([](int32_t, int32_t, int32_t, int32_t, int32_t) {}, {}));
        in->close();
        CHECK((!out->open("") && out->open("loop") && !out->send(nullptr, 0)));

        midi::MidiParser parser;
        int notes = 0;
        int sysexLen = 0;
        const uint8_t stream[] = {0x90, 60, 100, 64, 90, 0xF0, 0x7E, 0xF8, 0x06, 0x01, 0xF7};
        parser.feed(
            stream, sizeof(stream),
            [&](int status, int, int, int) {
                if (status == 0x90) ++notes;
            },
            [&](const uint8_t*, int32_t len) { sysexLen = len; });
        CHECK((notes == 2 && sysexLen == 5));
    }

    SECTION("MPE") {
        struct Rec final : midi::MpeInput::Sink {
            int notesOn = 0;
            int notesOff = 0;
            float lastBend = 0.0f;
            float lastPressure = 0.0f;
            float lastSustain = 0.0f;
            void mpeNoteOn(int32_t, float) override { ++notesOn; }
            void mpeNoteOff(int32_t) override { ++notesOff; }
            void mpeExpression(int32_t, int32_t dim, float v) override {
                if (dim == nota::dsp::ExprBend) lastBend = v;
                else if (dim == nota::dsp::ExprPressure)
                    lastPressure = v;
            }
            void mpeController(int32_t ctl, float v) override {
                if (ctl == nota::dsp::kCtlSustain) lastSustain = v;
            }
        };

        midi::MpeInput mpe;
        mpe.configure(true, 48);
        Rec rec;
        mpe.message(0xE0, 1, 0x7F, 0x7F, rec);
        mpe.message(0xD0, 1, 64, 0, rec);
        mpe.message(0x90, 1, 60, 127, rec);
        mpe.message(0xB0, 1, 64, 127, rec);
        CHECK((rec.notesOn == 1 && rec.lastBend > 47.0f && rec.lastPressure > 0.49f && rec.lastSustain == 1.0f));
        mpe.message(0x90, 1, 60, 0, rec);
        CHECK(rec.notesOff == 1);
    }
}

class MockGamepadDriver final : public gamepad::IGamepadDriver {
  public:
    std::string_view id() const noexcept override { return "mock"; }
    std::string_view displayName() const noexcept override { return "Mock Pad"; }
    bool start(gamepad::GamepadSink& sink) override {
        sink_ = &sink;
        sink_->onPadsChanged({gamepad::GamepadDeviceInfo{"mock-1", "Mock Controller"}});
        sink_->onAxisValue(0, gamepad::GamepadAxis::LeftX, 127);
        sink_->onAxisValue(0, gamepad::GamepadAxis::RightTrigger, 80);
        sink_->onButtonEdge(0, 1, true);
        sink_->onButtonEdge(0, gamepad::GamepadButton::DpadUp, false);
        return true;
    }
    void stop() override {
        if (sink_) sink_->onPadsChanged({});
        sink_ = nullptr;
    }

  private:
    gamepad::GamepadSink* sink_ = nullptr;
};

TEST_CASE("IO: Gamepad") {
    auto drv = std::make_unique<MockGamepadDriver>();
    gamepad::GamepadInput gp(std::move(drv));
    gp.start();
    CHECK(gp.padCount() == 1);
    const char* uid = nullptr;
    const char* name = nullptr;
    gp.padInfo(0, &uid, &name);
    CHECK((std::string(uid) == "mock-1" && std::string(name) == "Mock Controller"));

    gamepad::GamepadButtonEvent ev[4]{};
    const int32_t n = gp.pollEvents(ev, 4);
    CHECK(n == 2);
    CHECK((ev[0].pressed == 1 && ev[0].buttonId == 1 && ev[0].pad == 0));
    CHECK((ev[1].pressed == 0 && ev[1].buttonId == gamepad::GamepadButton::DpadUp));

    int32_t axes[gamepad::GamepadAxis::Count]{};
    CHECK(gp.axisValues(0, axes, gamepad::GamepadAxis::Count) == gamepad::GamepadAxis::Count);
    CHECK(axes[gamepad::GamepadAxis::LeftX] == 127);
    CHECK(axes[gamepad::GamepadAxis::LeftY] == 64);
    CHECK(axes[gamepad::GamepadAxis::RightTrigger] == 80);

    gp.stop();
    CHECK(gp.padCount() == 0);
}

} // namespace
