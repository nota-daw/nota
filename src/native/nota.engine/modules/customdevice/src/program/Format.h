// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Format — the device program's byte layout (contracts/device-program.md): the header, the
// sections, the fixed 8-byte instructions and their opcodes. Parsing only reads and bounds-
// checks; the Verifier decides whether the program is safe to run.

#pragma once

#include "nota/customdevice/CustomDeviceApi.h"

#include <array>
#include <cstdint>
#include <string>
#include <vector>

namespace nota::customdevice {

inline constexpr uint16_t kFormatVersion = 1;
inline constexpr int32_t kMaxRegisters = 256;
inline constexpr int32_t kMaxLoopCount = 256;
inline constexpr int32_t kMaxLoopDepth = 4;
inline constexpr int64_t kMaxCostPerSample = 4096;
inline constexpr int64_t kMaxCostPerCall = 65536;
inline constexpr int64_t kMaxInstanceBytes = 1 << 20;
inline constexpr int32_t kMaxParams = 64;
inline constexpr int32_t kMaxTaps = 4;
inline constexpr int32_t kMaxVoices = 64;
inline constexpr int32_t kMaxSamples = 8; // sample slots an instrument can load (buffer_set)

/// An event record in registers (MIDI programs): `send a` reads kRecordFields registers from
/// a. The incoming event `ldev` reads has the same fields, then the tick's.
enum class EventField : uint32_t {
    On = 0,       // 1 a note-on, 0 a note-off
    Pitch = 1,    // 0..127
    Velocity = 2, // 0..1
    Channel = 3,  // 1..16 (read only: a sent note keeps its input's routing)
    At = 4,       // samples into the block; later blocks for a delayed note
    Id = 5,       // the input note's id (read only)
    TickFrom = 6, // onTick: the block's start in beats
    TickTo = 7,   // onTick: its end in beats
    Count = 8,
};
inline constexpr int32_t kRecordFields = 6;

/// The voice's note an instrument's voice entries read with `ldev` (contracts/dsp-script.md).
enum class NoteField : uint32_t {
    Pitch = 0,    // 0..127
    Hz = 1,       // with the note's MPE bend
    Velocity = 2, // 0..1
    Gate = 3,     // 1 while held, 0 once released
    Pressure = 4, // MPE pressure 0..1
    Slide = 5,    // MPE slide 0..1
    Count = 6,
};
inline constexpr int32_t kEventFields = static_cast<int32_t>(EventField::Count);

/// Opcodes. Append only: the managed emitter writes these numbers.
enum class Op : uint8_t {
    Nop = 0,
    Mov = 1,   // a = b
    Ldc = 2,   // a = const[imm]
    Ldp = 3,   // a = parameter[imm] in display units
    Ldps = 4,  // a = smoothed parameter[imm]
    Lds = 5,   // a = deviceState[imm]
    Sts = 6,   // deviceState[imm] = a
    Ldin = 7,  // a = input channel imm (0 l, 1 r, 2 sidechain l, 3 sidechain r)
    Stout = 8, // output channel imm = a
    Ldg = 9,   // a = global imm (Global)
    Add = 10,
    Sub = 11,
    Mul = 12,
    Div = 13, // 0 when b / 0
    Mod = 14, // 0 when b mod 0
    Neg = 15,
    Abs = 16,
    Min = 17,
    Max = 18,
    Fma = 19, // a = a + b * c
    Lt = 20,
    Le = 21,
    Eq = 22,
    Ne = 23,
    Sel = 24, // a = a != 0 ? b : c
    And = 25,
    Or = 26,
    Not = 27, // a = b == 0
    Sin = 28,
    Cos = 29,
    Tan = 30,
    Tanh = 31,
    Exp = 32,
    Log = 33, // 0 when b <= 0
    Pow = 34,
    Sqrt = 35, // 0 when b < 0
    Floor = 36,
    Ceil = 37,
    Round = 38,
    Clamp = 39, // a = clamp(a, b, c)
    Wrap = 40,  // a = b wrapped into [0, c); 0 when c == 0
    Fold = 41,  // a = b folded into [-c, c]
    Jmpf = 42,  // pc += imm (forward, imm >= 1)
    Jz = 43,    // if a == 0: pc += imm
    Loop = 44,  // repeat the next (imm >> 16) instructions (imm & 0xffff) times; a = the index
    Ret = 45,
    Call = 46,   // intrinsic site imm: inputs from a.., outputs to b..
    Bread = 47,  // a = buffer imm, channel c: delay by b samples (buffer) or at index b (table), interpolated
    Bwrite = 48, // buffer imm, channel c: write a at the head
    Tat = 49,    // a = table imm [b], interpolated, wrapped
    Tset = 50,   // table imm [b] = a (wrapped)
    Send = 51,   // send the event record in registers a .. a + kRecordFields − 1 (MIDI only)
    Ldev = 52,   // a = field imm of the event this call handles (MIDI only)
    Stev = 53,   // reserved; refused
    Mulc = 54,   // a = b * const[imm]
    Addc = 55,   // a = b + const[imm]
    Stoutm = 56, // output channel imm = a * b
    Ldv = 57,    // a = voiceState[imm] (instrument voice entries)
    Stv = 58,    // voiceState[imm] = a (instrument voice entries)
    Count = 59,
};

/// What `ldg` reads.
enum class Global : uint32_t {
    SampleRate = 0,
    Bpm = 1,
    Beat = 2,    // the playhead in beats at this sample
    Playing = 3, // 0 or 1
    BlockSize = 4,
    Count = 5,
};

/// Entry-point roles.
enum class Role : uint8_t {
    Init = 0,
    Block = 1,
    Process = 2,
    OnNote = 3,
    OnNoteOff = 4,
    OnCc = 5,
    OnTick = 6,
    VoiceOn = 7,
    VoiceOff = 8,
    VoiceProcess = 9,
    Count = 10,
};

/// Parameter curves (display value from the normalised 0..1 value).
enum class Curve : uint8_t { Linear = 0, Exponential = 1, Stepped = 2, Toggle = 3 };

struct Instr {
    Op op = Op::Nop;
    uint8_t a = 0, b = 0, c = 0;
    uint32_t imm = 0;
};

struct ParamDef {
    uint32_t id = 0; // stable, from the parameter's name
    uint8_t slot = 0;
    Curve curve = Curve::Linear;
    bool smoothed = false;
    double min = 0, max = 1, def = 0; // display units
    float smoothingMs = 20.0f;
    std::string name, unit;
    std::vector<std::string> choices;
};

struct BufferDef {
    uint8_t type = 0; // 0 delay buffer (size in seconds), 1 table (size in entries)
    uint8_t channels = 1;
    double size = 0;
    std::vector<float> init; // tables: every entry, channel-major, filled at load; empty = zeros
};

struct SiteDef {
    uint16_t intrinsic = 0;
    uint32_t stateOffset = 0, stateSize = 0;
};

struct EntryDef {
    Role role = Role::Process;
    uint16_t registers = 0;
    uint32_t codeOffset = 0, length = 0, cost = 0;
};

struct LineDef {
    uint32_t codeOffset = 0, line = 0, column = 0;
};

/// A parsed program: every section read and bounds-checked, nothing verified yet.
struct ProgramImage {
    uint8_t kind = 0, flags = 0, voices = 0;
    uint32_t latency = 0;
    std::vector<ParamDef> params;
    std::vector<double> constants;
    uint32_t deviceSlots = 0, voiceSlots = 0;
    std::vector<double> stateInit, voiceInit;
    std::vector<BufferDef> buffers;
    std::vector<SiteDef> sites;
    uint32_t siteStateSlots = 0;
    std::vector<EntryDef> entries;
    std::vector<Instr> code;
    std::vector<LineDef> lines;
    std::array<uint8_t, 32> fingerprint{};
    uint32_t compilerVersion = 0;

    const EntryDef* entry(Role r) const noexcept {
        for (const auto& e : entries)
            if (e.role == r) return &e;
        return nullptr;
    }
    const ParamDef* paramAtSlot(int32_t slot) const noexcept {
        for (const auto& p : params)
            if (p.slot == slot) return &p;
        return nullptr;
    }
};

/// Read the bytes into `out`. False with `error` set when the layout is broken.
bool parseProgram(const uint8_t* bytes, int32_t length, ProgramImage& out, LoadError& error);

/// The display value of a parameter from its normalised value (and back).
double paramDisplay(const ParamDef& p, double normalized) noexcept;
double paramNormalized(const ParamDef& p, double display) noexcept;

} // namespace nota::customdevice
