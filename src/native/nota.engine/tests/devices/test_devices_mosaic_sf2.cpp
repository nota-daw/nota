// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Mosaic playing samples that live inside an .sf2 (specs/138): reading one sample out
// of the file, "file … sf2=N" refs in a program, the shared cache, and a program switch
// that lets sounding notes ring out.

#include "Sf2TestFiles.h"
#include "fixtures/BuiltinDevices.h"
#include "nota/devices/DeviceIds.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/capabilities/IMosaicInstrument.h"
#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <chrono>
#include <cmath>
#include <memory>
#include <string>
#include <thread>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace sf2 = nota::test::sf2;
using nota::dsp::capabilities::IMosaicInstrument;

namespace {

constexpr double kSr = 48000.0;

std::shared_ptr<nota::dsp::Instrument> makeMosaic() {
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    auto inst =
        nota::dsp::DeviceRegistry::createInstrument(static_cast<int32_t>(nota::devices::InstrumentKind::Mosaic));
    REQUIRE(inst != nullptr);
    inst->setSampleRate(kSr);
    return inst;
}

IMosaicInstrument& mosaicOf(nota::dsp::Instrument& inst) {
    auto* m = dynamic_cast<IMosaicInstrument*>(&inst);
    REQUIRE(m != nullptr);
    return *m;
}

std::string escape(const std::string& s) {
    std::string o;
    for (char c : s) {
        if (static_cast<unsigned char>(c) <= ' ' || c == '%' || c == '=') {
            static const char* hex = "0123456789ABCDEF";
            o += '%';
            o += hex[(static_cast<unsigned char>(c) >> 4) & 15];
            o += hex[static_cast<unsigned char>(c) & 15];
        } else
            o += c;
    }
    return o;
}

// A one-zone program over the whole keyboard reading `index` of `path`, root 83 (1 kHz).
std::string program(const std::string& path, int32_t index, int32_t root = sf2::kRootKey) {
    return "mosaic 1\nsource sf2 " + escape(path) + " 0:0\nfile " + escape(path) + " sf2=" + std::to_string(index) +
           "\ngroup gain=0 tune=0 rr=0 seq=1 name=A\nzone f=0 g=0 root=" + std::to_string(root) +
           " klo=0 khi=127 vlo=0 vhi=127 lm=1 ls=" + std::to_string(sf2::kLoopStart) +
           " le=" + std::to_string(sf2::kLoopEnd) + "\n";
}

// Renders until the program is in (state 2), as the engine would.
nota::dsp::capabilities::MosaicStatus settle(nota::dsp::Instrument& inst) {
    std::vector<float> buf(256 * 2);
    auto s = mosaicOf(inst).mosaicStatus();
    for (int i = 0; i < 500 && s.state == 1; ++i) {
        inst.render(buf.data(), 256);
        std::this_thread::sleep_for(std::chrono::milliseconds(5));
        s = mosaicOf(inst).mosaicStatus();
    }
    inst.render(buf.data(), 256);
    return s;
}

std::vector<float> renderSeconds(nota::dsp::Instrument& inst, double seconds) {
    const auto frames = static_cast<int32_t>(seconds * kSr);
    std::vector<float> out(static_cast<size_t>(frames) * 2, 0.0f);
    for (int32_t i = 0; i < frames; i += 256)
        inst.render(out.data() + static_cast<size_t>(i) * 2, std::min(256, frames - i));
    return out;
}

double frequency(const std::vector<float>& st, double from, double to) {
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

double rms(const std::vector<float>& st, double from, double to) {
    const auto a = static_cast<size_t>(from * kSr), b = static_cast<size_t>(to * kSr);
    double s = 0.0;
    for (size_t i = a; i < b; ++i) s += static_cast<double>(st[i * 2]) * st[i * 2];
    return std::sqrt(s / static_cast<double>(b - a));
}

} // namespace

TEST_CASE("An sf2= file loads one sample's frames at its own rate", "[mosaic][sf2]") {
    const auto path = sf2::write("mosaic-single.sf2", sf2::single());
    auto inst = makeMosaic();
    mosaicOf(*inst).setProgram(program(path, 0));
    REQUIRE(settle(*inst).state == 2);
    const auto b = mosaicOf(*inst).zoneSample(0);
    REQUIRE(b != nullptr);
    CHECK(b->channels == 1);
    CHECK(b->frames == sf2::kFrames);
    CHECK(b->sourceSampleRate == sf2::kRate);
    // The test sample is a 1 kHz sine at 16000 / 32768 of full scale.
    float peak = 0.0f;
    for (float v : b->samples) peak = std::max(peak, std::abs(v));
    CHECK(std::abs(peak - 16000.0f / 32768.0f) < 0.01f);
}

TEST_CASE("sf2= samples that can't be read count as missing, one by one", "[mosaic][sf2]") {
    const auto stereo = sf2::write("mosaic-stereo.sf2", sf2::build({sf2::Preset{}}, 2, true));
    std::string text = "mosaic 1\n";
    for (int idx : {0, 1, 2, 99}) text += "file " + escape(stereo) + " sf2=" + std::to_string(idx) + "\n";
    text += "group\n";
    for (int f = 0; f < 4; ++f) text += "zone f=" + std::to_string(f) + " g=0 root=60\n";
    auto inst = makeMosaic();
    mosaicOf(*inst).setProgram(text);
    const auto s = settle(*inst);
    REQUIRE(s.state == 2);
    CHECK(s.missing == 2); // 2 is the terminal "EOS" record, 99 doesn't exist
    CHECK(mosaicOf(*inst).zoneSample(0) != nullptr);
    CHECK(mosaicOf(*inst).zoneSample(1) != nullptr);
    CHECK(mosaicOf(*inst).zoneSample(0) != mosaicOf(*inst).zoneSample(1));
    for (const auto& bytes : {sf2::sf3(), sf2::wrongMagic()}) {
        auto bad = makeMosaic();
        mosaicOf(*bad).setProgram(program(sf2::write("mosaic-bad.sf2", bytes), 0));
        CHECK(settle(*bad).missing == 1);
    }
}

TEST_CASE("Mosaic plays an sf2= sample at the zone's pitch", "[mosaic][sf2]") {
    const auto path = sf2::write("mosaic-play.sf2", sf2::single());
    auto inst = makeMosaic();
    mosaicOf(*inst).setProgram(program(path, 0));
    const auto s = settle(*inst);
    REQUIRE(s.state == 2);
    CHECK(s.missing == 0);
    inst->noteOn(sf2::kRootKey, 1.0f);
    const auto at = renderSeconds(*inst, 0.3);
    CHECK(std::abs(frequency(at, 0.1, 0.3) - 1000.0) < 5.0);
    inst->noteOff(sf2::kRootKey);
    renderSeconds(*inst, 2.0);
    inst->noteOn(sf2::kRootKey - 12, 1.0f);
    const auto low = renderSeconds(*inst, 0.3);
    CHECK(std::abs(frequency(low, 0.1, 0.3) - 500.0) < 3.0);
}

TEST_CASE("A bad sf2= index counts as missing; the rest of the program plays", "[mosaic][sf2]") {
    const auto path = sf2::write("mosaic-partly.sf2", sf2::single());
    std::string text = program(path, 0);
    text += "file " + escape(path) + " sf2=57\nzone f=1 g=0 root=60 klo=0 khi=10 vlo=0 vhi=127\n";
    auto inst = makeMosaic();
    mosaicOf(*inst).setProgram(text);
    const auto s = settle(*inst);
    REQUIRE(s.state == 2);
    CHECK(s.missing == 1);
    inst->noteOn(sf2::kRootKey, 1.0f);
    CHECK(rms(renderSeconds(*inst, 0.3), 0.1, 0.3) > 0.05);
}

TEST_CASE("Two Mosaics on the same sf2 sample share one buffer", "[mosaic][sf2]") {
    const auto path = sf2::write("mosaic-shared.sf2", sf2::build({sf2::Preset{}}, 2, true));
    auto a = makeMosaic(), b = makeMosaic();
    mosaicOf(*a).setProgram(program(path, 0));
    REQUIRE(settle(*a).state == 2);
    mosaicOf(*b).setProgram(program(path, 0));
    REQUIRE(settle(*b).state == 2);
    CHECK(mosaicOf(*a).zoneSample(0) == mosaicOf(*b).zoneSample(0));
    // Another sample of the same file is its own buffer.
    auto c = makeMosaic();
    mosaicOf(*c).setProgram(program(path, 1));
    REQUIRE(settle(*c).state == 2);
    CHECK(mosaicOf(*c).zoneSample(0) != mosaicOf(*a).zoneSample(0));
}

TEST_CASE("A held note rings on through a switch to another preset", "[mosaic][sf2]") {
    const auto a = sf2::write("mosaic-switch-a.sf2", sf2::single());
    const auto b = sf2::write("mosaic-switch-b.sf2", sf2::single());
    auto inst = makeMosaic();
    mosaicOf(*inst).setProgram(program(a, 0));
    REQUIRE(settle(*inst).state == 2);
    std::weak_ptr<nota::media::SampleBuffer> oldBuf = mosaicOf(*inst).zoneSample(0);
    inst->noteOn(sf2::kRootKey, 1.0f);
    renderSeconds(*inst, 0.1);

    // Another file, an octave lower root: the held note must not stop, loaded or not.
    mosaicOf(*inst).setProgram(program(b, 0, sf2::kRootKey - 12));
    const auto through = renderSeconds(*inst, 0.3);
    CHECK(rms(through, 0.0, 0.01) > 0.05);
    CHECK(rms(through, 0.1, 0.3) > 0.05);
    CHECK(std::abs(frequency(through, 0.1, 0.3) - 1000.0) < 5.0); // still the old preset's note
    REQUIRE(settle(*inst).state == 2);
    CHECK(!oldBuf.expired()); // the ringing voice keeps the old sample

    // Released and rung out: the old program goes, and new notes play the new preset.
    inst->noteOff(sf2::kRootKey);
    renderSeconds(*inst, 2.0);
    for (int i = 0; i < 4; ++i) {
        renderSeconds(*inst, 0.01);
        (void)mosaicOf(*inst).mosaicStatus(); // reaps, as the editor's poll does
    }
    CHECK(oldBuf.expired());
    inst->noteOn(sf2::kRootKey, 1.0f);
    CHECK(std::abs(frequency(renderSeconds(*inst, 0.3), 0.1, 0.3) - 2000.0) < 10.0);
}

TEST_CASE("A zone edit keeps the same files and the note plays on", "[mosaic][sf2]") {
    const auto path = sf2::write("mosaic-edit.sf2", sf2::single());
    auto inst = makeMosaic();
    mosaicOf(*inst).setProgram(program(path, 0));
    REQUIRE(settle(*inst).state == 2);
    const auto before = mosaicOf(*inst).zoneSample(0);
    inst->noteOn(sf2::kRootKey, 1.0f);
    renderSeconds(*inst, 0.1);
    mosaicOf(*inst).setProgram(program(path, 0, sf2::kRootKey - 12));
    CHECK(rms(renderSeconds(*inst, 0.2), 0.0, 0.2) > 0.05);
    CHECK(mosaicOf(*inst).zoneSample(0) == before); // the buffer is reused, not read again
}

TEST_CASE("Mosaics loading one sf2 at the same time share one buffer", "[mosaic][sf2]") {
    // A project opening: every track starts its load before any has finished.
    const auto path = sf2::write("mosaic-shared-burst.sf2", sf2::build({sf2::Preset{}}, 2, true));
    std::vector<std::shared_ptr<nota::dsp::Instrument>> insts;
    for (int i = 0; i < 8; ++i) insts.push_back(makeMosaic());
    for (auto& inst : insts) mosaicOf(*inst).setProgram(program(path, 0));
    for (auto& inst : insts) REQUIRE(settle(*inst).state == 2);
    const auto first = mosaicOf(*insts.front()).zoneSample(0);
    REQUIRE(first != nullptr);
    for (auto& inst : insts) CHECK(mosaicOf(*inst).zoneSample(0) == first);
}

TEST_CASE("An sf2= sample takes the frames its pre= and post= name", "[mosaic][sf2]") {
    // A zone's offsets may reach past the sample header into the neighbouring data.
    const auto path = sf2::write("mosaic-extent.sf2", sf2::single());
    auto withExtent = [&](const std::string& extra) {
        std::string text = program(path, 0);
        const std::string ref = " sf2=0";
        text.insert(text.find(ref) + ref.size(), extra);
        return text;
    };
    auto inst = makeMosaic();
    mosaicOf(*inst).setProgram(withExtent(" post=40"));
    REQUIRE(settle(*inst).state == 2);
    const auto b = mosaicOf(*inst).zoneSample(0);
    REQUIRE(b != nullptr);
    CHECK(b->frames == sf2::kFrames + 40);
    CHECK(b->samples.back() == 0.0f); // the zero frames after the sample
    // Frames before the start of the data can't be read: the sample counts as missing.
    auto before = makeMosaic();
    mosaicOf(*before).setProgram(withExtent(" pre=1"));
    REQUIRE(settle(*before).state == 2);
    CHECK(mosaicOf(*before).mosaicStatus().missing == 1);
}

TEST_CASE("A ringing old note keeps only its own program, not every preset browsed since", "[mosaic][sf2]") {
    const auto a = sf2::write("mosaic-browse-a.sf2", sf2::single());
    const auto b = sf2::write("mosaic-browse-b.sf2", sf2::single());
    const auto c = sf2::write("mosaic-browse-c.sf2", sf2::single());
    auto inst = makeMosaic();
    mosaicOf(*inst).setProgram(program(a, 0));
    REQUIRE(settle(*inst).state == 2);
    std::weak_ptr<nota::media::SampleBuffer> held = mosaicOf(*inst).zoneSample(0);
    inst->noteOn(sf2::kRootKey, 1.0f); // a looping note at full sustain: it never ends on its own
    renderSeconds(*inst, 0.1);
    mosaicOf(*inst).setProgram(program(b, 0));
    REQUIRE(settle(*inst).state == 2);
    std::weak_ptr<nota::media::SampleBuffer> browsed = mosaicOf(*inst).zoneSample(0);
    mosaicOf(*inst).setProgram(program(c, 0));
    REQUIRE(settle(*inst).state == 2);
    for (int i = 0; i < 4; ++i) {
        renderSeconds(*inst, 0.01);
        (void)mosaicOf(*inst).mosaicStatus(); // reaps, as the editor's poll does
    }
    CHECK(!held.expired());   // the held note still rings on it
    CHECK(browsed.expired()); // nothing plays the preset browsed past
}

TEST_CASE("Mosaic clears retired samples on all notes off and protects a reused slot", "[mosaic][sf2]") {
    const auto a = sf2::write("mosaic-reuse-a.sf2", sf2::single());
    const auto b = sf2::write("mosaic-reuse-b.sf2", sf2::single());
    auto inst = makeMosaic();
    auto& mosaic = mosaicOf(*inst);
    mosaic.setProgram(program(a, 0));
    REQUIRE(settle(*inst).state == 2);

    for (const auto& next : {b, a}) {
        std::weak_ptr<nota::media::SampleBuffer> previous = mosaic.zoneSample(0);
        inst->noteOn(sf2::kRootKey, 1.0f);
        renderSeconds(*inst, 0.01);
        mosaic.setProgram(program(next, 0));
        REQUIRE(settle(*inst).state == 2);
        renderSeconds(*inst, 0.05);
        (void)mosaic.mosaicStatus();
        REQUIRE_FALSE(previous.expired());

        inst->allNotesOff();
        renderSeconds(*inst, 0.05);
        (void)mosaic.mosaicStatus();
        CHECK(previous.expired());
    }
}

TEST_CASE("Mosaic reports the absolute peak across both channels and resets it on read", "[mosaic]") {
    auto inst = makeMosaic();
    float block[] = {-0.75f, 0.0f, 0.25f, 0.0f, 0.0f, 0.5f};
    float scope[7]{};
    inst->render(block, 3);
    REQUIRE(inst->scopeRead(scope, 7) == 7);
    CHECK(scope[6] == 0.75f);
    block[0] = 0.0f;
    block[5] = -0.5f;
    inst->render(block, 3);
    REQUIRE(inst->scopeRead(scope, 7) == 7);
    CHECK(scope[6] == 0.5f);
}
