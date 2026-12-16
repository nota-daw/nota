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

TEST_CASE("SoundFont: an instrument index past 32767 is read as unsigned, not as a crash") {
    // 65,535 empty records after the real one: index 65535 passes the reader's count check and
    // must not turn negative (wrapping the bounds check) on the way to the zones.
    sf2::Preset p;
    p.instrument = 65535;
    const auto path = sf2::write("huge-index.sf2", sf2::build({p}, 2, false, 65535));
    auto inst = make();
    const auto b = blob(path);
    inst->setState(b.data(), static_cast<int32_t>(b.size()));
    CHECK(settle(*inst) == Unplayable); // an empty instrument: nothing to play
    CHECK(tele(*inst)[Reason] == 4.0f);
}

TEST_CASE("SoundFont: layers keep their own decays while Decay is at the file's value") {
    sf2::Zone held, fading; // the shown zone holds at full level; the other decays to silence
    held.pan = -500;
    fading.pan = 500;
    fading.decayTc = -1200;  // 0.5 s to the sustain level
    fading.sustainCb = 1000; // −100 dB
    auto inst = loaded(
        sf2::write("layer-decays.sf2", sf2::build({{"Layers", 0, 0, {held, fading}}})), -1, -1, defaults(), kSeed);
    inst->noteOn(60, 1.0f);
    const auto out = renderSeconds(*inst, 1.0);
    CHECK(rms(out, 1, 0.05, 0.1) > 0.01);                         // still sounding, not cut at once
    CHECK(rms(out, 1, 0.9, 1.0) < rms(out, 1, 0.05, 0.1) * 0.05); // and decayed by its own time
    CHECK(rms(out, 0, 0.9, 1.0) > 0.01);                          // the held layer holds
}

TEST_CASE("SoundFont: a held note follows envelope changes") {
    auto inst = loaded(sf2::write("live-env.sf2", sf2::single()));
    inst->noteOn(sf2::kRootKey, 1.0f);
    const auto before = renderSeconds(*inst, 0.2);
    inst->pluginParamSet(Sustain, 0.1f); // −20 dB, while the note is held
    const auto after = renderSeconds(*inst, 0.5);
    CHECK(rms(after, 0, 0.3, 0.5) / rms(before, 0, 0.1, 0.2) == Approx(0.1).epsilon(0.1));

    auto p = defaults();
    p[Release] = timeValue(3.0);
    auto tail = loaded(sf2::write("live-release.sf2", sf2::single()), -1, -1, p);
    tail->noteOn(sf2::kRootKey, 1.0f);
    renderSeconds(*tail, 0.1);
    tail->noteOff(sf2::kRootKey);
    renderSeconds(*tail, 0.05);
    tail->pluginParamSet(Release, timeValue(0.05)); // shortened during the tail
    const auto end = renderSeconds(*tail, 0.5);
    CHECK(rms(end, 0, 0.3, 0.5) < 1e-4);
}

TEST_CASE("SoundFont: raising Sustain while a note decays takes it to the new level") {
    auto p = defaults();
    p[Sustain] = 0.1f;         // −20 dB
    p[Decay] = timeValue(1.0); // a slow fall, so the note is still decaying
    auto inst = loaded(sf2::write("raise-sustain.sf2", sf2::single()), -1, -1, p);
    inst->noteOn(sf2::kRootKey, 1.0f);
    renderSeconds(*inst, 0.3);
    inst->pluginParamSet(Sustain, 1.0f);
    const auto out = renderSeconds(*inst, 0.3);

    auto full = loaded(sf2::write("raise-sustain.sf2", sf2::single()));
    full->noteOn(sf2::kRootKey, 1.0f);
    const auto ref = renderSeconds(*full, 0.3);
    CHECK(rms(out, 0, 0.1, 0.3) / rms(ref, 0, 0.1, 0.3) == Approx(1.0).epsilon(0.03));
}

TEST_CASE("SoundFont: picking another preset leaves the tails already ringing as they were") {
    const auto path = sf2::write("tails.sf2", sf2::threePresets()); // each preset releases in 0.1 s
    auto p = defaults();
    p[Release] = timeValue(3.0);
    auto inst = loaded(path, 0, 0, p);
    inst->noteOn(sf2::kRootKey, 1.0f);
    renderSeconds(*inst, 0.1);
    inst->noteOff(sf2::kRootKey);
    renderSeconds(*inst, 0.05);
    const auto pick = blob(path, 0, 1, p, kSeed); // as the preset picker does: the file's envelope
    inst->setState(pick.data(), static_cast<int32_t>(pick.size()));
    const auto out = renderSeconds(*inst, 0.5);
    CHECK(inst->pluginParamGet(Release) == Approx(timeValue(0.1)).margin(0.002)); // the new preset's
    CHECK(rms(out, 0, 0.3, 0.5) > 1e-3); // the old note still rings out over its 3 s
}
