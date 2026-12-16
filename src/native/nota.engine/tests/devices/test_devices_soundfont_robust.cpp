// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFont instrument tests for malformed files, layered zones, files restored after they
// failed, and envelopes longer than the controls' range (specs/134, PR #1307 review).

#include "Sf2TestFiles.h"
#include "SoundFontTestSupport.h"

#include <cmath>
#include <cstdint>
#include <filesystem>
#include <string>
#include <vector>

#include <catch2/catch_approx.hpp>
#include <catch2/catch_test_macros.hpp>

using Catch::Approx;
namespace sf2 = nota::test::sf2;
using namespace nota::test::sfi;

TEST_CASE("SoundFont: an out-of-range tuning neither hangs nor makes noise") {
    sf2::Zone wild;
    wild.coarseTune = 32767; // the spec allows −120 … 120 semitones
    wild.fineTune = -32768;
    auto inst = loaded(sf2::write("wild-tune.sf2", sf2::build({{"Wild", 0, 0, {wild}}})));
    inst->noteOn(sf2::kRootKey, 1.0f);
    const auto out = renderSeconds(*inst, 0.2); // returns: the loop wrap is bounded
    for (float v : out) REQUIRE(std::isfinite(v));
    for (float v : out) CHECK(std::abs(v) <= 4.0f);
}

TEST_CASE("SoundFont: layered zones of one note share an exclusive class without cutting each other") {
    sf2::Zone a, b;
    a.exclusiveClass = b.exclusiveClass = 1;
    a.pan = -500;
    b.pan = 500;
    auto inst = loaded(sf2::write("layered-exclusive.sf2", sf2::build({{"Layers", 0, 0, {a, b}}})));
    inst->noteOn(60, 1.0f);
    const auto first = renderSeconds(*inst, 0.1);
    CHECK(tele(*inst)[Voices] == 2.0f);
    CHECK(rms(first, 0, 0.05, 0.1) > 0.01); // both sides still sound
    CHECK(rms(first, 1, 0.05, 0.1) > 0.01);
    inst->noteOn(62, 1.0f); // a later note still cuts both
    renderSeconds(*inst, 0.05);
    CHECK(tele(*inst)[Voices] == 2.0f);
}

TEST_CASE("SoundFont: a file restored at the same path plays when selected again") {
    const auto path = sf2::write("restored.sf2", sf2::single());
    std::filesystem::remove(path);
    auto inst = make();
    const auto b = blob(path);
    inst->setState(b.data(), static_cast<int32_t>(b.size()));
    CHECK(settle(*inst) == Missing);
    sf2::write("restored.sf2", sf2::single()); // put back where it was, then located
    inst->setState(b.data(), static_cast<int32_t>(b.size()));
    CHECK(settle(*inst) == Ready);

    const auto broken = sf2::write("repaired.sf2", sf2::truncated());
    auto other = make();
    const auto c = blob(broken);
    other->setState(c.data(), static_cast<int32_t>(c.size()));
    CHECK(settle(*other) == Unplayable);
    sf2::write("repaired.sf2", sf2::single());
    other->setState(c.data(), static_cast<int32_t>(c.size()));
    CHECK(settle(*other) == Ready);
}

TEST_CASE("SoundFont: an envelope longer than the controls' range plays in full until changed") {
    sf2::Zone slow;
    slow.releaseTc = 3600; // 1200 · log2(8): an 8 s release
    const auto path = sf2::write("long-release.sf2", sf2::build({{"Slow", 0, 0, {slow}}}));
    auto inst = loaded(path, -1, -1, defaults(), kSeed);
    CHECK(inst->pluginParamGet(Release) == Approx(1.0f)); // the control shows its 3 s end
    CHECK(tele(*inst)[13] == Approx(8.0).epsilon(0.01));  // and the file's 8 s plays
    auto tailAt = [&](nota::dsp::Instrument& i) {
        i.noteOn(sf2::kRootKey, 1.0f);
        renderSeconds(i, 0.1);
        i.noteOff(sf2::kRootKey);
        const auto out = renderSeconds(i, 4.0);
        return rms(out, 0, 3.5, 4.0);
    };
    CHECK(tailAt(*inst) > 1e-4); // a 3 s release would be silent by now

    auto p = defaults();
    p[Release] = timeValue(1.0); // moved: the control's time plays
    auto moved = loaded(path, -1, -1, p);
    CHECK(tele(*moved)[13] == Approx(1.0).epsilon(0.01));
    CHECK(tailAt(*moved) == 0.0);
}
