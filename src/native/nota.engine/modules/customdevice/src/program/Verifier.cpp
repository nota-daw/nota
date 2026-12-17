// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "program/Verifier.h"

#include "intrinsics/IntrinsicRegistry.h"

#include <algorithm>
#include <cmath>

namespace nota::customdevice {

namespace {

// Which operand fields an opcode reads as registers, what its immediate indexes, and its cost.
enum Imm : uint8_t {
    ImmNone,
    ImmConst,
    ImmSlot,
    ImmState,
    ImmIn,
    ImmOut,
    ImmGlobal,
    ImmJump,
    ImmLoop,
    ImmSite,
    ImmBuffer,
    ImmTable,
    ImmEvent,
    ImmSend,
    ImmVoice
};

struct Shape {
    bool a, b, c;
    Imm imm;
    uint8_t cost;
    bool valid;
};

constexpr Shape kNone{false, false, false, ImmNone, 0, false};

constexpr Shape shapeOf(Op op) noexcept {
    switch (op) {
    case Op::Nop: return {false, false, false, ImmNone, 0, true};
    case Op::Mov: return {true, true, false, ImmNone, 1, true};
    case Op::Ldc: return {true, false, false, ImmConst, 1, true};
    case Op::Ldp:
    case Op::Ldps: return {true, false, false, ImmSlot, 1, true};
    case Op::Lds:
    case Op::Sts: return {true, false, false, ImmState, 1, true};
    case Op::Ldin: return {true, false, false, ImmIn, 1, true};
    case Op::Stout: return {true, false, false, ImmOut, 1, true};
    case Op::Stoutm: return {true, true, false, ImmOut, 1, true};
    case Op::Ldg: return {true, false, false, ImmGlobal, 1, true};
    case Op::Add:
    case Op::Sub:
    case Op::Mul:
    case Op::Min:
    case Op::Max:
    case Op::Lt:
    case Op::Le:
    case Op::Eq:
    case Op::Ne:
    case Op::And:
    case Op::Or:
    case Op::Fma:
    case Op::Sel:
    case Op::Clamp: return {true, true, true, ImmNone, 1, true};
    case Op::Div:
    case Op::Mod:
    case Op::Wrap:
    case Op::Fold: return {true, true, true, ImmNone, 2, true};
    case Op::Pow: return {true, true, true, ImmNone, 4, true};
    case Op::Neg:
    case Op::Abs:
    case Op::Not:
    case Op::Floor:
    case Op::Ceil:
    case Op::Round: return {true, true, false, ImmNone, 1, true};
    case Op::Sqrt: return {true, true, false, ImmNone, 2, true};
    case Op::Sin:
    case Op::Cos:
    case Op::Tan:
    case Op::Tanh:
    case Op::Exp:
    case Op::Log: return {true, true, false, ImmNone, 4, true};
    case Op::Jmpf: return {false, false, false, ImmJump, 1, true};
    case Op::Jz: return {true, false, false, ImmJump, 1, true};
    case Op::Loop: return {true, false, false, ImmLoop, 1, true};
    case Op::Ret: return {false, false, false, ImmNone, 1, true};
    case Op::Call: return {false, false, false, ImmSite, 0, true};
    case Op::Bread: return {true, true, false, ImmBuffer, 4, true};
    case Op::Bwrite: return {true, false, false, ImmBuffer, 1, true};
    case Op::Tat:
    case Op::Tset: return {true, true, false, ImmTable, 2, true};
    case Op::Mulc:
    case Op::Addc: return {true, true, false, ImmConst, 1, true};
    case Op::Ldev: return {true, false, false, ImmEvent, 1, true};
    case Op::Send: return {false, false, false, ImmSend, 4, true};
    case Op::Ldv:
    case Op::Stv: return {true, false, false, ImmVoice, 1, true};
    case Op::Stev:
    case Op::Count:
    default: return kNone;
    }
}

bool refuse(LoadError& e, ErrorCode code, int32_t at, std::string message) {
    e.code = code;
    e.codeOffset = at;
    e.message = std::move(message);
    return false;
}

bool roleFits(uint8_t kind, Role r) noexcept {
    if (kind == 0) return r == Role::Init || r == Role::Block || r == Role::Process;
    if (kind == 1) // controllers do not reach MIDI effects yet: no onCC
        return r == Role::Init || r == Role::OnNote || r == Role::OnNoteOff || r == Role::OnTick;
    return r == Role::Init || r == Role::Block || r == Role::VoiceOn || r == Role::VoiceOff || r == Role::VoiceProcess;
}

bool voiceRole(Role r) noexcept {
    return r == Role::VoiceOn || r == Role::VoiceOff || r == Role::VoiceProcess;
}

struct Ctx {
    const ProgramImage& img;
    const IntrinsicRegistry& reg;
    LoadError& err;
    Role role = Role::Init;
};

// Verify the instructions in [begin, end) as one block at loop `depth`; adds its cost
// (each loop body counted `count` times) to `cost`.
bool verifyBlock(Ctx& c, uint32_t begin, uint32_t end, uint32_t regs, int depth, int64_t& cost) {
    const auto& img = c.img;
    uint32_t pc = begin;
    while (pc < end) {
        const Instr& in = img.code[pc];
        const auto at = static_cast<int32_t>(pc);
        const Shape s = shapeOf(in.op);
        if (!s.valid) return refuse(c.err, ErrorCode::BadOpcode, at, "Unknown instruction.");
        if ((s.a && in.a >= regs) || (s.b && in.b >= regs) || (s.c && in.c >= regs))
            return refuse(c.err, ErrorCode::BadIndex, at, "A register is out of range.");
        int64_t here = s.cost;
        // Audio in belongs to audio effects and out to them and an instrument's voice.process();
        // events to MIDI effects and the voice's note to the voice entries; voice state to those.
        const bool voice = img.kind == 2 && voiceRole(c.role);
        bool allowed = true;
        switch (in.op) {
        case Op::Ldin: allowed = img.kind == 0; break;
        case Op::Stout:
        case Op::Stoutm: allowed = img.kind == 0 || (img.kind == 2 && c.role == Role::VoiceProcess); break;
        case Op::Ldev: allowed = img.kind == 1 || voice; break;
        case Op::Send: allowed = img.kind == 1; break;
        case Op::Ldv:
        case Op::Stv: allowed = voice; break;
        default: break;
        }
        if (!allowed)
            return refuse(c.err, ErrorCode::BadOpcode, at, "This instruction is not allowed for the device kind.");
        switch (s.imm) {
        case ImmConst:
            if (in.imm >= img.constants.size()) return refuse(c.err, ErrorCode::BadIndex, at, "No such constant.");
            break;
        case ImmSlot:
            if (in.imm >= static_cast<uint32_t>(kMaxParams) || img.paramAtSlot(static_cast<int32_t>(in.imm)) == nullptr)
                return refuse(c.err, ErrorCode::BadIndex, at, "No such parameter.");
            break;
        case ImmState:
            if (in.imm >= img.deviceSlots) return refuse(c.err, ErrorCode::BadIndex, at, "No such state.");
            break;
        case ImmIn:
            if (in.imm >= 4) return refuse(c.err, ErrorCode::BadIndex, at, "No such input.");
            break;
        case ImmOut:
            if (in.imm >= 2) return refuse(c.err, ErrorCode::BadIndex, at, "No such output.");
            break;
        case ImmGlobal:
            if (in.imm >= static_cast<uint32_t>(Global::Count))
                return refuse(c.err, ErrorCode::BadIndex, at, "No such value.");
            break;
        case ImmJump:
            if (in.imm == 0 || static_cast<uint64_t>(pc) + in.imm > end)
                return refuse(c.err, ErrorCode::BadJump, at, "A jump goes backward or out of its block.");
            break;
        case ImmBuffer:
        case ImmTable: {
            if (in.imm >= img.buffers.size()) return refuse(c.err, ErrorCode::BadIndex, at, "No such buffer.");
            const auto& b = img.buffers[in.imm];
            if ((s.imm == ImmTable) != (b.type == 1))
                return refuse(c.err, ErrorCode::BadIndex, at, "A table is used as a buffer, or a buffer as a table.");
            if (in.c >= b.channels) return refuse(c.err, ErrorCode::BadIndex, at, "No such buffer channel.");
            break;
        }
        case ImmSite: {
            if (in.imm >= img.sites.size()) return refuse(c.err, ErrorCode::BadIndex, at, "No such call site.");
            const auto& site = img.sites[in.imm];
            const Intrinsic* fn = c.reg.find(site.intrinsic);
            if (fn == nullptr || !c.reg.usable(site.intrinsic) || (fn->kinds & (1u << img.kind)) == 0)
                return refuse(c.err, ErrorCode::BadIntrinsic, at, "This function is not available here.");
            if (site.stateSize != fn->state)
                return refuse(c.err, ErrorCode::BadIntrinsic, at, "A function's state does not match.");
            if (static_cast<uint32_t>(in.a) + fn->inputs() > regs || static_cast<uint32_t>(in.b) + fn->outputs > regs)
                return refuse(c.err, ErrorCode::BadIntrinsic, at, "A function's arguments do not fit.");
            here = fn->cost;
            break;
        }
        case ImmLoop: {
            const uint32_t count = in.imm & 0xffffu;
            const uint32_t body = in.imm >> 16;
            if (count == 0 || count > static_cast<uint32_t>(kMaxLoopCount))
                return refuse(c.err, ErrorCode::BadLoop, at, "A loop runs more than 256 times.");
            if (depth + 1 > kMaxLoopDepth) return refuse(c.err, ErrorCode::BadLoop, at, "Loops are nested too deep.");
            if (body == 0 || static_cast<uint64_t>(pc) + 1 + body > end)
                return refuse(c.err, ErrorCode::BadJump, at, "A loop body runs out of its block.");
            int64_t inner = 0;
            if (!verifyBlock(c, pc + 1, pc + 1 + body, regs, depth + 1, inner)) return false;
            cost += here + inner * count;
            pc += 1 + body;
            continue;
        }
        case ImmEvent:
            if (in.imm >= static_cast<uint32_t>(img.kind == 2 ? static_cast<int32_t>(NoteField::Count) : kEventFields))
                return refuse(c.err, ErrorCode::BadIndex, at, "No such event field.");
            break;
        case ImmSend:
            if (static_cast<uint32_t>(in.a) + kRecordFields > regs)
                return refuse(c.err, ErrorCode::BadIndex, at, "An event record does not fit the registers.");
            break;
        case ImmVoice:
            if (in.imm >= img.voiceSlots) return refuse(c.err, ErrorCode::BadIndex, at, "No such voice state.");
            break;
        case ImmNone:
        default: break;
        }
        cost += here;
        ++pc;
    }
    return true;
}

} // namespace

int64_t bufferLength(const BufferDef& b, double sampleRate) noexcept {
    // A delay buffer keeps a few samples beyond its length for interpolation; a table at least one.
    const int64_t least = b.type == 0 ? 4 : 1;
    if (!std::isfinite(b.size) || b.size <= 0) return least;
    const double n = b.type == 0 ? std::ceil(b.size * sampleRate) + 4.0 : std::ceil(b.size);
    return n > 1e9 ? static_cast<int64_t>(1e9) : std::max<int64_t>(least, static_cast<int64_t>(n));
}

bool verifyProgram(const ProgramImage& img, double sampleRate, VerifiedLayout& layout, LoadError& error) {
    const auto& reg = IntrinsicRegistry::instance();
    if (img.kind > 2) return refuse(error, ErrorCode::BadEntry, -1, "Unknown device kind.");
    if (img.kind == 2 && (img.voices < 1 || img.voices > kMaxVoices))
        return refuse(error, ErrorCode::BadEntry, -1, "An instrument has 1 to 64 voices.");
    if (img.kind != 2 && (img.voiceSlots != 0 || img.voices != 0))
        return refuse(error, ErrorCode::BadEntry, -1, "An effect has no voices.");
    if (img.kind == 2 && img.latency != 0)
        return refuse(error, ErrorCode::BadEntry, -1, "An instrument has no latency.");
    if (img.kind == 1 && img.latency != 0)
        return refuse(error, ErrorCode::BadEntry, -1, "A MIDI effect has no latency.");

    // Parameters: unique ids and slots, sane ranges.
    for (size_t i = 0; i < img.params.size(); ++i) {
        const auto& p = img.params[i];
        if (p.slot >= kMaxParams) return refuse(error, ErrorCode::BadIndex, -1, "A parameter slot is out of range.");
        if (!std::isfinite(p.min) || !std::isfinite(p.max) || !std::isfinite(p.def) || p.max < p.min)
            return refuse(error, ErrorCode::BadSection, -1, "A parameter's range is broken.");
        for (size_t j = 0; j < i; ++j)
            if (img.params[j].id == p.id || img.params[j].slot == p.slot)
                return refuse(error, ErrorCode::BadSection, -1, "Two parameters share an id or a slot.");
    }
    if (img.stateInit.size() != img.deviceSlots || img.voiceInit.size() != img.voiceSlots)
        return refuse(error, ErrorCode::BadSection, -1, "State is malformed.");
    for (const auto& b : img.buffers)
        if (b.type > 1 || b.channels == 0 || b.channels > 2 ||
            (!b.init.empty() &&
                (b.type != 1 || static_cast<int64_t>(b.init.size()) != bufferLength(b, sampleRate) * b.channels)))
            return refuse(error, ErrorCode::BadSection, -1, "A buffer is malformed.");

    // Call sites: their state must not overlap and must fit.
    uint32_t siteSlots = 0;
    for (const auto& s : img.sites) {
        // Every site, called or not: the instance resolves each one's kernel at load.
        const Intrinsic* fn = reg.find(s.intrinsic);
        if (fn == nullptr || !reg.usable(s.intrinsic) || (fn->kinds & (1u << img.kind)) == 0)
            return refuse(error, ErrorCode::BadIntrinsic, -1, "This function is not available here.");
        if (s.stateSize != fn->state)
            return refuse(error, ErrorCode::BadIntrinsic, -1, "A function's state does not match.");
        if (static_cast<uint64_t>(s.stateOffset) + s.stateSize > (1u << 20))
            return refuse(error, ErrorCode::OverMemory, -1, "Too much state.");
        siteSlots = std::max(siteSlots, s.stateOffset + s.stateSize);
    }
    {
        std::vector<uint8_t> used(siteSlots, 0);
        for (const auto& s : img.sites)
            for (uint32_t k = 0; k < s.stateSize; ++k) {
                if (used[s.stateOffset + k] != 0)
                    return refuse(error, ErrorCode::BadIntrinsic, -1, "Two call sites share state.");
                used[s.stateOffset + k] = 1;
            }
    }

    // Memory: state, call-site state and buffers for one instance.
    int64_t samples = 0;
    for (const auto& b : img.buffers) samples += bufferLength(b, std::max(sampleRate, 48000.0)) * b.channels;
    // An instrument's voices each keep their own voice state and call-site state.
    const int64_t perVoice = img.kind == 2 ? (static_cast<int64_t>(img.voiceSlots) + siteSlots) * img.voices : 0;
    const int64_t bytes = (static_cast<int64_t>(img.deviceSlots) + siteSlots + perVoice) * 8 + samples * 4;
    if (bytes > kMaxInstanceBytes)
        return refuse(error, ErrorCode::OverMemory, -1, "The device needs more than 1 MiB of memory.");

    // Entries.
    if (img.kind == 0 && img.entry(Role::Process) == nullptr)
        return refuse(error, ErrorCode::BadEntry, -1, "An audio effect needs process().");
    if (img.kind == 2 && img.entry(Role::VoiceProcess) == nullptr)
        return refuse(error, ErrorCode::BadEntry, -1, "An instrument needs voice.process().");
    uint32_t maxRegs = 1;
    int64_t perSample = 0;
    Ctx ctx{img, reg, error, Role::Init};
    for (size_t i = 0; i < img.entries.size(); ++i) {
        const auto& e = img.entries[i];
        if (e.role >= Role::Count || !roleFits(img.kind, e.role))
            return refuse(error, ErrorCode::BadEntry, -1, "An entry point does not fit the device kind.");
        for (size_t j = 0; j < i; ++j)
            if (img.entries[j].role == e.role) return refuse(error, ErrorCode::BadEntry, -1, "An entry appears twice.");
        if (e.registers == 0 || e.registers > kMaxRegisters)
            return refuse(error, ErrorCode::BadIndex, -1, "An entry needs too many registers.");
        if (static_cast<uint64_t>(e.codeOffset) + e.length > img.code.size())
            return refuse(error, ErrorCode::BadSection, -1, "An entry runs past the code.");
        int64_t cost = 0;
        ctx.role = e.role;
        if (!verifyBlock(ctx, e.codeOffset, e.codeOffset + e.length, e.registers, 0, cost)) return false;
        const bool perSampleRole = e.role == Role::Process || e.role == Role::VoiceProcess;
        if (cost > (perSampleRole ? kMaxCostPerSample : kMaxCostPerCall))
            return refuse(error, ErrorCode::OverCost, static_cast<int32_t>(e.codeOffset),
                perSampleRole ? "process() does too much work for each sample." : "An entry does too much work.");
        if (perSampleRole) perSample = cost;
        maxRegs = std::max<uint32_t>(maxRegs, e.registers);
    }

    layout.siteSlots = siteSlots;
    layout.maxRegisters = maxRegs;
    layout.bufferSamples = samples;
    layout.costPerSample = perSample;
    return true;
}

} // namespace nota::customdevice
