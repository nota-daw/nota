// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The custom device module's self-tests (specs/127 T079, T084): the verifier refuses every
// broken shape, the interpreter computes what the instructions say, and the host swaps
// programs, carries parameters, keeps state, and faults safely; a MIDI program places its
// notes on the right sample and releases what it started (step 5); an instrument plays one
// voice per note, steals as the built-ins do, follows MPE per note and plays loaded samples
// (step 6). The smoke test runs them through nota_engine_custom_self_test.

#include "devices/CustomAudioEffect.h"
#include "devices/CustomInstrument.h"
#include "devices/CustomMidiEffect.h"
#include "intrinsics/IntrinsicRegistry.h"
#include "nota/customdevice/CustomDeviceApi.h"
#include "program/Builder.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <limits>
#include <random>
#include <string>
#include <vector>

namespace nota::customdevice {

namespace {

using B = ProgramBuilder;

struct Report {
    std::string& text;
    int32_t failures = 0;
    void check(bool ok, const char* what) {
        text += ok ? "PASS " : "FAIL ";
        text += what;
        text += '\n';
        if (!ok) ++failures;
    }
};

ProgramPtr load(const ProgramBuilder& b, LoadError& e, double sr = 48000.0) {
    const auto bytes = b.bytes();
    return loadProgram(bytes.data(), static_cast<int32_t>(bytes.size()), sr, e);
}

ErrorCode refusal(const ProgramBuilder& b) {
    LoadError e;
    return load(b, e) ? ErrorCode::None : e.code;
}

// out = in * gain parameter (slot 0, 0..2).
ProgramBuilder gainProgram(uint32_t paramId = 7) {
    B b;
    b.param(paramId, 0, 0.0, 2.0, 1.0, Curve::Linear, false, "Gain");
    b.entry(Role::Process, 4,
        {B::op(Op::Ldp, 0, 0, 0, 0), B::op(Op::Ldin, 1, 0, 0, 0), B::op(Op::Ldin, 2, 0, 0, 1),
            B::op(Op::Stoutm, 1, 0, 0, 0), B::op(Op::Stoutm, 2, 0, 0, 1)});
    return b;
}

void runBlock(CustomAudioEffect& d, std::vector<float>& buf) {
    d.process(buf.data(), static_cast<int32_t>(buf.size() / 2));
}

void verifierCases(Report& r) {
    {
        auto bytes = gainProgram().bytes();
        bytes[0] = 'X';
        LoadError e;
        r.check(
            !loadProgram(bytes.data(), static_cast<int32_t>(bytes.size()), 48000, e) && e.code == ErrorCode::BadHeader,
            "a wrong magic is refused");
        auto cut = gainProgram().bytes();
        cut.resize(cut.size() - 5);
        r.check(!loadProgram(cut.data(), static_cast<int32_t>(cut.size()), 48000, e) && e.code == ErrorCode::BadSection,
            "a truncated program is refused");
    }
    {
        B b;
        b.entry(Role::Process, 2, {B::op(Op::Ldin, 0), B::op(Op::Jmpf, 0, 0, 0, 0)});
        r.check(refusal(b) == ErrorCode::BadJump, "a jump that does not move forward is refused");
    }
    {
        B b;
        b.entry(Role::Process, 2, {B::op(Op::Jmpf, 0, 0, 0, 5), B::op(Op::Nop)});
        r.check(refusal(b) == ErrorCode::BadJump, "a jump out of its entry is refused");
    }
    {
        B b;
        b.entry(Role::Process, 2, {B::op(Op::Loop, 0, 0, 0, (1u << 16) | 257u), B::op(Op::Nop)});
        r.check(refusal(b) == ErrorCode::BadLoop, "a loop over 256 is refused");
    }
    {
        B b;
        std::vector<Instr> code;
        for (int i = 0; i < 5; ++i) code.push_back(B::op(Op::Loop, 0, 0, 0, (static_cast<uint32_t>(5 - i) << 16) | 2u));
        code.push_back(B::op(Op::Nop));
        b.entry(Role::Process, 2, code);
        r.check(refusal(b) == ErrorCode::BadLoop, "loops nested five deep are refused");
    }
    {
        B b;
        b.entry(Role::Process, 2,
            {B::op(Op::Loop, 0, 0, 0, (2u << 16) | 256u), B::op(Op::Loop, 1, 0, 0, (1u << 16) | 256u),
                B::op(Op::Sin, 0, 0)});
        r.check(refusal(b) == ErrorCode::OverCost, "process() over 4,096 per sample is refused");
    }
    {
        B b;
        b.entry(Role::Process, 2, {B::op(static_cast<Op>(200))});
        r.check(refusal(b) == ErrorCode::BadOpcode, "an unknown opcode is refused");
    }
    {
        B b;
        b.entry(Role::Process, 2, {B::op(Op::Add, 0, 1, 9)});
        r.check(refusal(b) == ErrorCode::BadIndex, "a register out of range is refused");
    }
    {
        B b;
        b.entry(Role::Process, 2, {B::op(Op::Ldc, 0, 0, 0, 3)});
        r.check(refusal(b) == ErrorCode::BadIndex, "a constant out of range is refused");
    }
    {
        B b;
        b.site("no-such-function");
        b.entry(Role::Process, 2, {B::op(Op::Call, 0, 1, 0, 0)});
        r.check(refusal(b) == ErrorCode::BadIntrinsic, "an unknown intrinsic is refused");
    }
    {
        B b;
        b.site("lowpass");
        b.entry(Role::Process, 2, {B::op(Op::Call, 0, 1, 0, 0)});
        r.check(refusal(b) == ErrorCode::BadIntrinsic, "an intrinsic whose arguments do not fit is refused");
    }
    {
        B b;
        b.entry(Role::Block, 2, {B::op(Op::Nop)});
        r.check(refusal(b) == ErrorCode::BadEntry, "an audio effect without process() is refused");
    }
    {
        B b;
        b.entry(Role::Process, 2, {B::op(Op::Nop)});
        b.entry(Role::OnNote, 2, {B::op(Op::Nop)});
        r.check(refusal(b) == ErrorCode::BadEntry, "a MIDI entry in an audio effect is refused");
    }
    {
        B b;
        b.buffer(0, 2, 30.0);
        b.entry(Role::Process, 2, {B::op(Op::Nop)});
        r.check(refusal(b) == ErrorCode::OverMemory, "a buffer over 1 MiB is refused");
    }
    {
        B b;
        b.entry(Role::Process, 2, {B::op(Op::Send)});
        r.check(refusal(b) == ErrorCode::BadOpcode, "send() in an audio effect is refused");
    }
    r.check(refusal(gainProgram()) == ErrorCode::None, "a well-formed program loads");
    const std::string json = intrinsicsJson(0);
    r.check(json.find("\"lowpass\"") != std::string::npos && json.find("\"spin\"") == std::string::npos,
        "the intrinsic catalogue lists lowpass and hides test-only functions");
}

void fuzzCases(Report& r) {
    // Random mutations of a valid program must be refused or run without crashing (T084).
    B b = gainProgram();
    b.site("lowpass");
    b.buffer(0, 1, 0.01);
    const auto seed = b.bytes();
    std::mt19937 rng(127);
    int32_t loaded = 0;
    for (int i = 0; i < 4000; ++i) {
        auto bytes = seed;
        const int flips = 1 + static_cast<int>(rng() % 4);
        for (int f = 0; f < flips; ++f) bytes[rng() % bytes.size()] = static_cast<uint8_t>(rng());
        if (rng() % 8 == 0) bytes.resize(rng() % bytes.size());
        LoadError e;
        ProgramPtr p = loadProgram(bytes.data(), static_cast<int32_t>(bytes.size()), 48000, e);
        if (!p) continue;
        ++loaded;
        CustomAudioEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 64);
        d.setProgram(std::move(p));
        std::vector<float> buf(128, 0.5f);
        runBlock(d, buf);
        runBlock(d, buf);
    }
    r.check(true, ("4,000 mutated programs neither crash nor hang (" + std::to_string(loaded) + " loaded)").c_str());
}

void interpreterCases(Report& r) {
    LoadError e;
    {
        CustomAudioEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 64);
        d.setProgram(load(gainProgram(), e));
        d.setParam(0, 0.25f); // 0.5 in display units
        std::vector<float> buf(64, 0.8f);
        runBlock(d, buf);
        r.check(std::fabs(buf[10] - 0.4f) < 1e-6f, "a gain program multiplies by its parameter");
        double display = 0;
        d.paramDisplay(0, &display);
        r.check(std::fabs(display - 0.5) < 1e-9 && std::fabs(d.paramDefault(0) - 0.5f) < 1e-6f,
            "parameters map between normalised and display units");
        r.check(std::string(d.paramName(0)) == "Gain" && d.paramCount() == 1,
            "parameter names and count come from the program");
    }
    {
        // A one-sample-later echo through a delay buffer: out = in + 0.5 * delay(in, 3).
        B b;
        const uint32_t half = b.constant(0.5);
        const uint32_t three = b.constant(3.0);
        b.buffer(0, 1, 0.001);
        b.entry(Role::Process, 4,
            {B::op(Op::Ldin, 0, 0, 0, 0), B::op(Op::Bwrite, 0, 0, 0, 0), B::op(Op::Ldc, 1, 0, 0, three),
                B::op(Op::Bread, 2, 1, 0, 0), B::op(Op::Mulc, 2, 2, 0, half), B::op(Op::Add, 3, 0, 2),
                B::op(Op::Stout, 3, 0, 0, 0), B::op(Op::Stout, 3, 0, 0, 1)});
        CustomAudioEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 64);
        d.setProgram(load(b, e));
        std::vector<float> buf(32, 0.0f);
        buf[0] = buf[1] = 1.0f;
        runBlock(d, buf);
        r.check(buf[0] == 1.0f && buf[6] == 0.5f && buf[4] == 0.0f, "a delay buffer echoes three samples later");
    }
    {
        // A loop sums its index: 0 + 1 + … + 9 = 45 into state, then out = state.
        B b;
        b.deviceState({0.0});
        b.entry(Role::Process, 4,
            {B::op(Op::Lds, 1, 0, 0, 0), B::op(Op::Loop, 0, 0, 0, (1u << 16) | 10u), B::op(Op::Add, 1, 1, 0),
                B::op(Op::Stout, 1, 0, 0, 0), B::op(Op::Stout, 1, 0, 0, 1)});
        CustomAudioEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 64);
        d.setProgram(load(b, e));
        std::vector<float> buf(2, 0.0f);
        runBlock(d, buf);
        r.check(buf[0] == 45.0f, "a bounded loop runs its body with its index");
    }
    {
        // Tremolo: out = in * (0.5 + 0.5 * lfo(5 Hz)).
        B b;
        const uint32_t hz = b.constant(5.0);
        const uint32_t half = b.constant(0.5);
        const uint32_t sine = b.constant(0.0);
        const uint32_t lfo = b.site("lfo");
        b.entry(Role::Process, 6,
            {B::op(Op::Ldc, 0, 0, 0, hz), B::op(Op::Ldc, 1, 0, 0, sine), B::op(Op::Call, 0, 2, 0, lfo),
                B::op(Op::Mulc, 2, 2, 0, half), B::op(Op::Addc, 2, 2, 0, half), B::op(Op::Ldin, 3, 0, 0, 0),
                B::op(Op::Stoutm, 3, 2, 0, 0), B::op(Op::Ldin, 3, 0, 0, 1), B::op(Op::Stoutm, 3, 2, 0, 1)});
        CustomAudioEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        auto p = load(b, e);
        r.check(p != nullptr, "a tremolo program loads");
        d.setProgram(std::move(p));
        float lo = 1, hi = 0;
        for (int blk = 0; blk < 20; ++blk) {
            std::vector<float> buf(1024, 1.0f);
            runBlock(d, buf);
            for (const float v : buf) {
                lo = std::min(lo, v);
                hi = std::max(hi, v);
            }
        }
        r.check(lo < 0.05f && hi > 0.95f, "a tremolo swings between silence and full level");
    }
}

void hostCases(Report& r) {
    LoadError e;
    {
        // Non-finite output is silenced and reported; audio then passes through.
        B b;
        const uint32_t inf = b.constant(std::numeric_limits<double>::infinity());
        b.entry(Role::Process, 2, {B::op(Op::Ldc, 0, 0, 0, inf), B::op(Op::Stout, 0, 0, 0, 0)});
        CustomAudioEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 64);
        d.setProgram(load(b, e));
        std::vector<float> buf(64, 0.3f);
        runBlock(d, buf);
        r.check(buf[0] == 0.0f && buf[1] == 0.0f, "a non-finite block is silenced");
        r.check(d.fault(nullptr, nullptr, nullptr) == Fault::NonFinite, "a non-finite sample raises fault 1");
        std::vector<float> next(64, 0.3f);
        runBlock(d, next);
        r.check(next[0] == 0.3f, "a faulted device passes audio through");
        d.clearFault();
        r.check(d.fault(nullptr, nullptr, nullptr) == Fault::Running, "clearing a fault runs the program again");
    }
    {
        // A block that takes longer than it lasts is a dropout (fault 2), never offline.
        IntrinsicRegistry::enableTestIntrinsics(true);
        B b;
        const uint32_t ms = b.constant(4.0);
        const uint32_t spin = b.site("spin");
        b.entry(Role::Block, 4, {B::op(Op::Ldc, 0, 0, 0, ms), B::op(Op::Call, 0, 1, 0, spin)});
        b.entry(Role::Process, 2, {B::op(Op::Nop)});
        auto bytes = b.bytes();
        CustomAudioEffect d;
        d.setSampleRate(48000, 64);
        d.setProgram(loadProgram(bytes.data(), static_cast<int32_t>(bytes.size()), 48000, e));
        {
            const OfflineRenderGuard offline;
            std::vector<float> buf(128, 0.1f);
            runBlock(d, buf);
        }
        r.check(d.fault(nullptr, nullptr, nullptr) == Fault::Running, "an offline render never blames a dropout");
        std::vector<float> buf(128, 0.1f);
        runBlock(d, buf);
        float overrun = 0;
        r.check(d.fault(nullptr, &overrun, nullptr) == Fault::Dropout && overrun > 0.0f,
            "a block longer than it lasts raises fault 2 with the overrun");
        IntrinsicRegistry::enableTestIntrinsics(false);
        LoadError refused;
        r.check(!loadProgram(bytes.data(), static_cast<int32_t>(bytes.size()), 48000, refused),
            "test-only intrinsics are refused outside tests");
    }
    {
        // A replaced program keeps parameter values by id; a new parameter starts at its default.
        CustomAudioEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 64);
        d.setProgram(load(gainProgram(7), e));
        d.setParam(0, 0.75f);
        B next = gainProgram(7);
        next.param(9, 1, 0.0, 1.0, 0.25, Curve::Linear, false, "Tone");
        d.setProgram(load(next, e));
        r.check(std::fabs(d.getParam(0) - 0.75f) < 1e-6f && std::fabs(d.getParam(1) - 0.25f) < 1e-6f,
            "parameters carry over by id when the program changes");
        std::vector<float> buf(2048, 1.0f);
        runBlock(d, buf);
        r.check(std::fabs(buf[2046] - 1.5f) < 1e-5f && buf[0] < 1.5f + 1e-5f,
            "the new program fades in and then runs alone");
        d.setProgram(load(gainProgram(11), e));
        r.check(std::fabs(d.getParam(0) - 0.5f) < 1e-6f, "a parameter with a new id starts at its default");
    }
    {
        // State: the fingerprint and values by id survive a round trip, before or after the program.
        CustomAudioEffect a;
        a.setSampleRate(48000, 64);
        a.setProgram(load(gainProgram(7), e));
        a.setParam(0, 0.9f);
        const auto state = a.getState();
        CustomAudioEffect b;
        b.setSampleRate(48000, 64);
        b.setState(state.data(), static_cast<int32_t>(state.size()));
        uint8_t fa[32], fb[32];
        a.fingerprint(fa);
        b.fingerprint(fb);
        r.check(std::equal(fa, fa + 32, fb) && b.fault(nullptr, nullptr, nullptr) == Fault::NoProgram,
            "restored state names its program before the program arrives");
        b.setProgram(load(gainProgram(7), e));
        r.check(std::fabs(b.getParam(0) - 0.9f) < 1e-6f, "restored values apply when the program arrives");
        auto copy = std::static_pointer_cast<CustomAudioEffect>(a.clone());
        r.check(copy && std::fabs(copy->getParam(0) - 0.9f) < 1e-6f && copy->paramCount() == 1,
            "a cloned device runs the same program with the same values");
        // State waiting for another program (a preset or undo naming another script) saves its
        // own values with its fingerprint, not the running program's.
        CustomAudioEffect c;
        c.setSampleRate(48000, 64);
        c.setProgram(load(gainProgram(11), e));
        c.setParam(0, 0.3f);
        c.setState(state.data(), static_cast<int32_t>(state.size()));
        const auto waiting = c.getState();
        CustomAudioEffect w;
        w.setSampleRate(48000, 64);
        w.setState(waiting.data(), static_cast<int32_t>(waiting.size()));
        w.setProgram(load(gainProgram(7), e));
        r.check(waiting == state && std::fabs(w.getParam(0) - 0.9f) < 1e-6f,
            "state waiting for its program saves its own values");
        a.setTrusted(false);
        r.check(a.fault(nullptr, nullptr, nullptr) == Fault::Untrusted, "an untrusted program is not run");
    }
}

// onNote: send the note, then a fifth up at half velocity `delay` samples later (no onNoteOff).
ProgramBuilder fifthProgram(double delay) {
    B b(1);
    const uint32_t d = b.constant(delay), fifth = b.constant(7.0), half = b.constant(0.5);
    std::vector<Instr> code;
    for (uint8_t i = 0; i < kRecordFields; ++i) code.push_back(B::op(Op::Ldev, i, 0, 0, i));
    code.push_back(B::op(Op::Send, 0));
    code.push_back(B::op(Op::Addc, 1, 1, 0, fifth));
    code.push_back(B::op(Op::Mulc, 2, 2, 0, half));
    code.push_back(B::op(Op::Addc, 4, 4, 0, d));
    code.push_back(B::op(Op::Send, 0));
    b.entry(Role::OnNote, 6, code);
    return b;
}

struct MidiRun {
    std::vector<dsp::MidiEv> out; // offsets made absolute
};

void runMidi(CustomMidiEffect& d, int64_t& clock, const std::vector<dsp::MidiEv>& in, MidiRun& run,
    int32_t frames = 512, int maxOut = 1024) {
    std::vector<dsp::MidiEv> out(1024);
    int n = 0;
    d.process(in.data(), static_cast<int>(in.size()), out.data(), n, maxOut, frames, 0.0, 24000.0, true);
    for (int i = 0; i < n; ++i) {
        auto e = out[static_cast<size_t>(i)];
        e.off += static_cast<int32_t>(clock);
        run.out.push_back(e);
    }
    clock += frames;
}

dsp::MidiEv note(bool on, int32_t pitch, float vel, int32_t off) {
    dsp::MidiEv e{};
    e.off = off;
    e.on = on;
    e.pitch = pitch;
    e.vel = vel;
    return e;
}

bool has(const MidiRun& run, bool on, int32_t pitch, int32_t at, float vel = -1.0f) {
    for (const auto& e : run.out)
        if (e.on == on && e.pitch == pitch && e.off == at && (vel < 0 || std::fabs(e.vel - vel) < 1e-5f)) return true;
    return false;
}

void midiCases(Report& r) {
    LoadError e;
    {
        B audio;
        audio.entry(Role::Process, 6, {B::op(Op::Send, 0)});
        r.check(refusal(audio) == ErrorCode::BadOpcode, "an audio program cannot send notes");
        B tick(1);
        tick.entry(Role::OnTick, 2, {B::op(Op::Ldev, 0, 0, 0, kEventFields)});
        r.check(refusal(tick) == ErrorCode::BadIndex, "an event field past the record is refused");
        B wide(1);
        wide.entry(Role::OnNote, 4, {B::op(Op::Send, 0)});
        r.check(refusal(wide) != ErrorCode::None, "a send whose record runs past the registers is refused");
        B process(1);
        process.entry(Role::Process, 2, {B::op(Op::Ldin, 0, 0, 0, 0)});
        r.check(refusal(process) != ErrorCode::None, "a MIDI program cannot process audio");
        B cc(1);
        cc.entry(Role::OnCc, 2, {B::op(Op::Nop)});
        r.check(refusal(cc) != ErrorCode::None, "onCC is refused in this version");
        r.check(refusal(fifthProgram(6000)) == ErrorCode::None, "a MIDI program with onNote and send loads");
    }
    {
        CustomMidiEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        int64_t clock = 0;
        MidiRun run;
        runMidi(d, clock, {note(true, 60, 0.8f, 10)}, run);
        r.check(has(run, true, 60, 10, 0.8f) && run.out.size() == 1, "with no program notes pass through");
        runMidi(d, clock, {note(false, 60, 0.0f, 3)}, run);
        r.check(has(run, false, 60, 512 + 3), "and so do their note-offs");

        d.setProgram(load(fifthProgram(6000), e));
        run.out.clear();
        runMidi(d, clock, {note(true, 60, 0.8f, 10)}, run); // starts at 1024
        for (int i = 0; i < 24; ++i)
            runMidi(d, clock, i == 8 ? std::vector{note(false, 60, 0.0f, 100)} : std::vector<dsp::MidiEv>{}, run);
        // The note-off arrives at 1024 + 9 * 512 + 100 = 5732.
        r.check(has(run, true, 60, 1034, 0.8f), "the note itself plays on its sample");
        r.check(has(run, true, 67, 7034, 0.4f), "the fifth plays 6000 samples later at half velocity");
        r.check(has(run, false, 60, 5732), "the note is released with its note-off");
        r.check(has(run, false, 67, 11732), "the fifth is released as late as it started");
        r.check(run.out.size() == 4, "nothing else is sent");
        r.check(d.isIdle(), "once its notes end the device is idle");

        // A note held across a swap is released when the new program arrives.
        run.out.clear();
        runMidi(d, clock, {note(true, 62, 1.0f, 0)}, run);
        const int64_t swapAt = clock;
        d.setProgram(load(fifthProgram(48000), e));
        runMidi(d, clock, {}, run);
        r.check(has(run, false, 62, static_cast<int32_t>(swapAt)), "a held note is released when the program changes");
        r.check(
            !has(run, true, 69, static_cast<int32_t>(swapAt - 512 + 6000)), "what the old program queued never plays");

        // A release still in the queue does not hide its note: a swap before it plays ends it.
        d.setProgram(load(fifthProgram(6000), e));
        runMidi(d, clock, {}, run);
        run.out.clear();
        runMidi(d, clock, {note(true, 64, 1.0f, 0)}, run);
        for (int i = 0; i < 13; ++i) runMidi(d, clock, {}, run); // the fifth (71) is sounding now
        runMidi(d, clock, {note(false, 64, 0.0f, 0)}, run);      // its release is queued 6000 later
        const int64_t secondSwap = clock;
        d.setProgram(load(fifthProgram(6000), e));
        runMidi(d, clock, {}, run);
        r.check(has(run, true, 71, static_cast<int32_t>(secondSwap - 15 * 512 + 6000)) &&
                    has(run, false, 71, static_cast<int32_t>(secondSwap)),
            "a note whose release was still queued is ended when the program changes");
        r.check(d.isIdle(), "and nothing is left sounding");

        // Overlapping notes of one pitch keep their own releases.
        d.setProgram(load(fifthProgram(0), e));
        runMidi(d, clock, {}, run);
        run.out.clear();
        auto a = note(true, 50, 1.0f, 0), b = note(true, 50, 1.0f, 5);
        a.route.noteId = 1;
        b.route.noteId = 2;
        runMidi(d, clock, {a, b}, run);
        auto aOff = note(false, 50, 0.0f, 0);
        aOff.route.noteId = 1;
        run.out.clear();
        runMidi(d, clock, {aOff}, run);
        const bool onlyFirst =
            run.out.size() == 2 && std::all_of(run.out.begin(), run.out.end(),
                                       [](const dsp::MidiEv& m) { return !m.on && m.route.noteId == 1; });
        r.check(onlyFirst, "a note-off releases only the notes its own input started");
        auto bOff = note(false, 50, 0.0f, 0);
        bOff.route.noteId = 2;
        run.out.clear();
        runMidi(d, clock, {bOff}, run);
        r.check(run.out.size() == 2 && d.isIdle(), "and the other input's notes end with it");
        auto copy = d.clone();
        r.check(copy != nullptr && copy->midiKind() == kCustomMidiEffectKind && asCustomDevice(copy.get()) != nullptr,
            "a cloned MIDI device is a custom device too");
    }
    {
        // A note sent past the queue is counted, not lost silently; out-of-range pitches never play.
        B b(1);
        const uint32_t far = b.constant(1e6), high = b.constant(200.0);
        std::vector<Instr> code;
        for (uint8_t i = 0; i < kRecordFields; ++i) code.push_back(B::op(Op::Ldev, i, 0, 0, i));
        code.push_back(B::op(Op::Addc, 4, 4, 0, far));
        // 256 × 3 = 768 sends, more than the queue holds.
        code.push_back(B::op(Op::Loop, 6, 0, 0, 256u | (2u << 16)));
        code.push_back(B::op(Op::Loop, 7, 0, 0, 3u | (1u << 16)));
        code.push_back(B::op(Op::Send, 0));
        code.push_back(B::op(Op::Ldc, 1, 0, 0, high));
        code.push_back(B::op(Op::Send, 0));
        b.entry(Role::OnNote, 8, code);
        CustomMidiEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        LoadError le;
        auto p = load(b, le);
        r.check(p != nullptr, "a nested send loop within the cost limit loads");
        if (p) {
            d.setProgram(std::move(p));
            int64_t clock = 0;
            MidiRun run;
            runMidi(d, clock, {note(true, 60, 0.5f, 0)}, run);
            r.check(d.dropped() > 0, "notes past the queue are counted as dropped");
            r.check(std::none_of(run.out.begin(), run.out.end(), [](const dsp::MidiEv& m) { return m.pitch > 127; }),
                "a pitch past 127 never plays");
        }
    }
    {
        // A full queue still ends every note: a release that does not fit cancels its queued note.
        B b(1);
        const uint32_t far = b.constant(100000.0), one = b.constant(1.0);
        std::vector<Instr> code;
        for (uint8_t i = 0; i < kRecordFields; ++i) code.push_back(B::op(Op::Ldev, i, 0, 0, i));
        code.push_back(B::op(Op::Addc, 4, 4, 0, far));
        code.push_back(B::op(Op::Loop, 6, 0, 0, 16u | (2u << 16)));
        code.push_back(B::op(Op::Send, 0));
        code.push_back(B::op(Op::Addc, 1, 1, 0, one));
        b.entry(Role::OnNote, 7, code);
        CustomMidiEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        LoadError le;
        auto p = load(b, le);
        r.check(p != nullptr, "a program queuing 16 far notes per input loads");
        if (p) {
            d.setProgram(std::move(p));
            int64_t clock = 0;
            MidiRun run;
            std::vector<dsp::MidiEv> ons, offs;
            for (int32_t k = 0; k < 32; ++k) {
                ons.push_back(note(true, k, 1.0f, 0));
                offs.push_back(note(false, k, 0.0f, 0));
            }
            runMidi(d, clock, ons, run);  // 512 notes wait in a full queue
            runMidi(d, clock, offs, run); // their releases do not fit
            for (int i = 0; i < 400; ++i) runMidi(d, clock, {}, run);
            const auto started =
                std::count_if(run.out.begin(), run.out.end(), [](const dsp::MidiEv& m) { return m.on; });
            const auto ended =
                std::count_if(run.out.begin(), run.out.end(), [](const dsp::MidiEv& m) { return !m.on; });
            r.check(started == ended && d.isIdle(), "a release past a full queue leaves no note sounding");
        }
    }
    {
        // A pitch that rounds below 0 never plays (lround(-0.5) is -1).
        B b(1);
        const uint32_t low = b.constant(-0.5);
        std::vector<Instr> code;
        for (uint8_t i = 0; i < kRecordFields; ++i) code.push_back(B::op(Op::Ldev, i, 0, 0, i));
        code.push_back(B::op(Op::Ldc, 1, 0, 0, low));
        code.push_back(B::op(Op::Send, 0));
        b.entry(Role::OnNote, 6, code);
        CustomMidiEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        LoadError le;
        auto p = load(b, le);
        if (p) {
            d.setProgram(std::move(p));
            int64_t clock = 0;
            MidiRun run;
            runMidi(d, clock, {note(true, 60, 1.0f, 0)}, run);
            r.check(run.out.empty(), "a pitch of -0.5 never plays");
        }
    }
    {
        // A note-off sent before its note-on but timed earlier ends nothing: the note stays
        // known, so a reset still ends it.
        CustomMidiEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        int64_t clock = 0;
        MidiRun run;
        runMidi(d, clock, {note(true, 60, 0.8f, 100), note(false, 60, 0.0f, 0)}, run);
        const bool onlyOn = run.out.size() == 1 && has(run, true, 60, 100);
        d.reset();
        runMidi(d, clock, {}, run);
        r.check(onlyOn && has(run, false, 60, 512) && d.isIdle(),
            "the held notes follow the output's time order, so a reset ends a reordered note");
    }
    {
        // Note-offs the caller has no room for wait for the next block instead of being lost.
        CustomMidiEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        int64_t clock = 0;
        MidiRun run;
        runMidi(
            d, clock, {note(true, 60, 1, 0), note(true, 62, 1, 0), note(true, 64, 1, 0), note(true, 65, 1, 0)}, run);
        run.out.clear();
        runMidi(d, clock, {note(false, 60, 0, 5), note(false, 62, 0, 5), note(false, 64, 0, 5), note(false, 65, 0, 5)},
            run, 512, 2);
        const bool two = run.out.size() == 2;
        runMidi(d, clock, {}, run);
        const auto offs = std::count_if(run.out.begin(), run.out.end(), [](const dsp::MidiEv& m) { return !m.on; });
        r.check(two && offs == 4 && has(run, false, 64, 1024) && has(run, false, 65, 1024) && d.isIdle(),
            "note-offs past the caller's room end their notes at the start of the next block");
    }
    {
        // A note-on dropped for the caller's room ends nothing later: its note-off never ends
        // another note of its pitch that is still held.
        CustomMidiEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        int64_t clock = 0;
        MidiRun run;
        auto a = note(true, 60, 1, 0);
        a.route.noteId = 1;
        runMidi(d, clock, {a}, run);
        auto b = note(true, 60, 1, 0);
        b.route.noteId = 2;
        auto filler = note(true, 62, 1, 0);
        runMidi(d, clock, {filler, b}, run, 512, 1); // only the filler fits
        auto bOff = note(false, 60, 0, 0);
        bOff.route.noteId = 2;
        run.out.clear();
        runMidi(d, clock, {bOff}, run);
        const bool kept = run.out.empty();
        auto aOff = note(false, 60, 0, 0);
        aOff.route.noteId = 1;
        runMidi(d, clock, {aOff}, run);
        r.check(kept && run.out.size() == 1 && run.out[0].route.noteId == 1,
            "a dropped note-on's note-off never ends another held note of its pitch");
    }
    {
        // Past the held-input limit, a note-off of an untracked input never releases another's notes.
        CustomMidiEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        d.setProgram(load(fifthProgram(0), e));
        int64_t clock = 0;
        MidiRun run;
        std::vector<dsp::MidiEv> held;
        auto first = note(true, 60, 1.0f, 0);
        first.route.noteId = 1;
        held.push_back(first);
        for (int32_t k = 0; k < 127; ++k) {
            auto n = note(true, k < 60 ? k : k + 1, 1.0f, 0);
            n.route.noteId = static_cast<uint32_t>(100 + k);
            held.push_back(n);
        }
        auto extra = note(true, 60, 1.0f, 1);
        extra.route.noteId = 2;
        held.push_back(extra);
        runMidi(d, clock, held, run);
        auto extraOff = note(false, 60, 0.0f, 0);
        extraOff.route.noteId = 2;
        run.out.clear();
        runMidi(d, clock, {extraOff}, run);
        r.check(run.out.empty(), "a note-off of an input past the limit releases nothing");
        auto firstOff = note(false, 60, 0.0f, 0);
        firstOff.route.noteId = 1;
        run.out.clear();
        runMidi(d, clock, {firstOff}, run);
        r.check(run.out.size() == 2 && std::all_of(run.out.begin(), run.out.end(),
                                           [](const dsp::MidiEv& m) { return !m.on && m.route.noteId == 1; }),
            "and the tracked input of that pitch still releases its own notes");
    }
    {
        // With no onNoteOff, every note onNote plays ends with its input: past what can be
        // remembered for that, a note-on is dropped rather than left hanging.
        B b(1);
        const uint32_t one = b.constant(1.0);
        std::vector<Instr> code;
        for (uint8_t i = 0; i < kRecordFields; ++i) code.push_back(B::op(Op::Ldev, i, 0, 0, i));
        code.push_back(B::op(Op::Loop, 6, 0, 0, 20u | (2u << 16)));
        code.push_back(B::op(Op::Send, 0));
        code.push_back(B::op(Op::Addc, 1, 1, 0, one));
        b.entry(Role::OnNote, 7, code);
        CustomMidiEffect d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000, 512);
        LoadError le;
        auto p = load(b, le);
        r.check(p != nullptr, "a program sending 20 notes per input loads");
        if (p) {
            d.setProgram(std::move(p));
            int64_t clock = 0;
            MidiRun run;
            runMidi(d, clock, {note(true, 40, 0.5f, 0)}, run);
            runMidi(d, clock, {note(false, 40, 0.0f, 0)}, run);
            const auto ons = std::count_if(run.out.begin(), run.out.end(), [](const dsp::MidiEv& m) { return m.on; });
            r.check(ons == 16 && run.out.size() == 32 && d.isIdle() && d.dropped() == 4,
                "notes past the 16 an input can release are dropped; the rest all end");
        }
    }
}

// An instrument whose voice plays note field `field` (times its gate when `gated`), on 4 voices.
ProgramBuilder voiceProgram(NoteField field, bool gated = true, uint8_t voices = 4) {
    B b(2);
    b.voices(voices);
    std::vector<Instr> code{B::op(Op::Ldev, 0, 0, 0, static_cast<uint32_t>(field))};
    if (gated) {
        code.push_back(B::op(Op::Ldev, 1, 0, 0, static_cast<uint32_t>(NoteField::Gate)));
        code.push_back(B::op(Op::Mul, 0, 0, 1));
    }
    code.push_back(B::op(Op::Stout, 0, 0, 0, 0));
    code.push_back(B::op(Op::Stout, 0, 0, 0, 1));
    b.entry(Role::VoiceProcess, 2, code);
    return b;
}

// The left channel of `frames` rendered samples (the last one when `last`).
float renderLeft(CustomInstrument& d, int32_t frames, bool last = true) {
    std::vector<float> out(static_cast<size_t>(frames) * 2, 0.0f);
    d.render(out.data(), frames);
    return last ? out[out.size() - 2] : out[0];
}

void instrumentCases(Report& r) {
    LoadError e;
    {
        B none(2);
        none.voices(4);
        none.entry(Role::Init, 1, {B::op(Op::Nop)});
        r.check(refusal(none) == ErrorCode::BadEntry, "an instrument needs voice.process()");
        B zero = voiceProgram(NoteField::Pitch, false, 0);
        r.check(refusal(zero) == ErrorCode::BadEntry, "an instrument has at least one voice");
        B many = voiceProgram(NoteField::Pitch, false, 65);
        r.check(refusal(many) == ErrorCode::BadEntry, "an instrument has at most 64 voices");
        B input(2);
        input.voices(4);
        input.entry(Role::VoiceProcess, 1, {B::op(Op::Ldin, 0, 0, 0, 0)});
        r.check(refusal(input) == ErrorCode::BadOpcode, "an instrument has no audio input");
        B initVoice(2);
        initVoice.voices(4);
        initVoice.voiceState({0.0});
        initVoice.entry(Role::Init, 1, {B::op(Op::Ldv, 0, 0, 0, 0)});
        initVoice.entry(Role::VoiceProcess, 1, {B::op(Op::Nop)});
        r.check(refusal(initVoice) == ErrorCode::BadOpcode, "voice state belongs to the voice entries");
        B pastVoice(2);
        pastVoice.voices(4);
        pastVoice.voiceState({0.0});
        pastVoice.entry(Role::VoiceProcess, 1, {B::op(Op::Ldv, 0, 0, 0, 1)});
        r.check(refusal(pastVoice) == ErrorCode::BadIndex, "voice state past its slots is refused");
        B outOn(2);
        outOn.voices(4);
        outOn.entry(Role::VoiceOn, 1, {B::op(Op::Stout, 0, 0, 0, 0)});
        outOn.entry(Role::VoiceProcess, 1, {B::op(Op::Nop)});
        r.check(refusal(outOn) == ErrorCode::BadOpcode, "only voice.process() plays audio");
        B effect;
        effect.voices(4);
        effect.entry(Role::Process, 1, {B::op(Op::Nop)});
        r.check(refusal(effect) == ErrorCode::BadEntry, "an effect has no voices");
        r.check(refusal(voiceProgram(NoteField::Velocity)) == ErrorCode::None, "a voice program loads");
    }
    {
        CustomInstrument d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000);
        d.noteOn(60, 1.0f);
        r.check(renderLeft(d, 64) == 0.0f && d.isIdle(), "with no program the instrument is silent");
        d.setProgram(load(voiceProgram(NoteField::Velocity), e));
        d.noteOn(60, 0.5f);
        r.check(std::fabs(renderLeft(d, 64) - 0.5f) < 1e-6f && d.activeVoiceCount() == 1, "a note plays one voice");
        d.noteOn(62, 0.5f);
        d.noteOn(64, 0.5f);
        d.noteOn(65, 0.5f);
        r.check(
            std::fabs(renderLeft(d, 64) - 2.0f) < 1e-6f && d.activeVoiceCount() == 4, "four notes play four voices");
        d.noteOn(67, 0.25f);
        r.check(std::fabs(renderLeft(d, 64) - 1.75f) < 1e-6f && d.activeVoiceCount() == 4,
            "a fifth note steals the oldest voice");
        d.noteOn(62, 1.0f);
        r.check(std::fabs(renderLeft(d, 64) - 2.25f) < 1e-6f && d.activeVoiceCount() == 4,
            "a held pitch retriggers its own voice");
        d.noteOff(64);
        d.noteOn(69, 0.125f);
        r.check(std::fabs(renderLeft(d, 64) - 1.875f) < 1e-6f, "a released voice is stolen before a held one");
        for (int32_t p : {62, 65, 67, 69}) d.noteOff(p);
        r.check(renderLeft(d, 64) == 0.0f && !d.isIdle(), "released voices go quiet but still run");
        renderLeft(d, 2400);
        r.check(d.isIdle() && d.activeVoiceCount() == 0, "released voices end after 50 ms of silence");
        auto copy = d.clone();
        r.check(copy != nullptr && copy->kind() == kCustomInstrumentKind && asCustomDevice(copy.get()) != nullptr,
            "a cloned instrument is a custom device too");
    }
    {
        // MPE: a note's bend moves only its own voice.
        CustomInstrument d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000);
        d.setProgram(load(voiceProgram(NoteField::Hz, false), e));
        d.noteOn(69, 1.0f);
        d.noteOn(57, 1.0f);
        r.check(std::fabs(renderLeft(d, 32) - 660.0f) < 1e-3f, "a voice's note.hz follows its pitch");
        d.noteExpression(69, 0, 12.0f);
        r.check(std::fabs(renderLeft(d, 32) - 1100.0f) < 1e-3f, "MPE bend moves only its own note");
    }
    {
        // Voice state: noteOn keeps the pitch, process plays it; each voice has its own.
        B b(2);
        b.voices(2);
        b.voiceState({0.0});
        b.entry(Role::VoiceOn, 1, {B::op(Op::Ldev, 0, 0, 0, 0), B::op(Op::Stv, 0, 0, 0, 0)});
        b.entry(Role::VoiceProcess, 1, {B::op(Op::Ldv, 0, 0, 0, 0), B::op(Op::Stout, 0, 0, 0, 0)});
        CustomInstrument d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000);
        d.setProgram(load(b, e));
        d.noteOn(10, 1.0f);
        d.noteOn(20, 1.0f);
        r.check(std::fabs(renderLeft(d, 32) - 30.0f) < 1e-6f, "each voice keeps its own state");
    }
    {
        // A loaded sample plays from its start for each note; an empty slot is silent.
        B b(2);
        b.voices(1);
        const uint32_t slot = b.constant(0.0), speed = b.constant(1.0);
        const uint32_t site = b.site("samplePlay");
        b.entry(Role::VoiceProcess, 4,
            {B::op(Op::Ldc, 0, 0, 0, slot), B::op(Op::Ldc, 1, 0, 0, speed), B::op(Op::Ldc, 2, 0, 0, slot),
                B::op(Op::Call, 0, 3, 0, site), B::op(Op::Stout, 3, 0, 0, 0)});
        CustomInstrument d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000);
        d.setProgram(load(b, e));
        d.noteOn(60, 1.0f);
        r.check(renderLeft(d, 8) == 0.0f, "an empty sample slot is silent");
        std::vector<float> ramp(100);
        for (size_t i = 0; i < ramp.size(); ++i) ramp[i] = static_cast<float>(i) / 100.0f;
        uint8_t named[32] = {7, 1, 2};
        r.check(d.setSample(0, ramp.data(), 100, 1, 48000.0, named), "a sample loads into slot 0");
        r.check(!d.setSample(8, ramp.data(), 100, 1, 48000.0, nullptr), "there are eight slots");
        {
            uint8_t fp[32] = {};
            const auto state = d.getState();
            CustomInstrument restored;
            restored.setState(state.data(), static_cast<int32_t>(state.size()));
            r.check(restored.sampleFingerprint(0, 0, fp) && fp[0] == 7 && fp[2] == 2,
                "the saved state names the sample it played");
            r.check(restored.sampleFingerprint(0, 1, fp) && fp[0] == 0, "a restored state loads no audio by itself");
        }
        d.noteOn(62, 1.0f);
        std::vector<float> out(20, 0.0f);
        d.render(out.data(), 10);
        r.check(std::fabs(out[0]) < 1e-6f && std::fabs(out[18] - 0.09f) < 1e-6f,
            "a new note plays the sample from its start");
    }
    {
        // A new program takes over: the old voices fade out over 10 ms, then nothing hangs.
        CustomInstrument d;
        d.setDropoutCheck(false);
        d.setSampleRate(48000);
        d.setProgram(load(voiceProgram(NoteField::Velocity), e));
        d.noteOn(60, 1.0f);
        renderLeft(d, 64);
        d.setProgram(load(voiceProgram(NoteField::Velocity, true, 8), e));
        const float fading = renderLeft(d, 64, false);
        renderLeft(d, 480);
        r.check(fading > 0.9f && renderLeft(d, 64) == 0.0f, "the old program's voices fade out on a swap");
    }
}

} // namespace

int32_t runSelfTests(std::string& report) {
    Report r{report};
    verifierCases(r);
    interpreterCases(r);
    hostCases(r);
    midiCases(r);
    instrumentCases(r);
    fuzzCases(r);
    return r.failures;
}

} // namespace nota::customdevice
