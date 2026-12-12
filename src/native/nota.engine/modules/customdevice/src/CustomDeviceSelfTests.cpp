// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The custom device module's self-tests (specs/127 T079, T084): the verifier refuses every
// broken shape, the interpreter computes what the instructions say, and the host swaps
// programs, carries parameters, keeps state, and faults safely. The smoke test runs them
// through nota_engine_custom_self_test.

#include "devices/CustomAudioEffect.h"
#include "intrinsics/IntrinsicRegistry.h"
#include "nota/customdevice/CustomDeviceApi.h"
#include "program/Builder.h"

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
        a.setTrusted(false);
        r.check(a.fault(nullptr, nullptr, nullptr) == Fault::Untrusted, "an untrusted program is not run");
    }
}

} // namespace

int32_t runSelfTests(std::string& report) {
    Report r{report};
    verifierCases(r);
    interpreterCases(r);
    hostCases(r);
    fuzzCases(r);
    return r.failures;
}

} // namespace nota::customdevice
