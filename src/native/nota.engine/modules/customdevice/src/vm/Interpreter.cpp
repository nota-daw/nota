// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "vm/Interpreter.h"

#include "program/Program.h"

#include <algorithm>
#include <cmath>

namespace nota::customdevice {

namespace {

inline double wrapInto(double x, double n) noexcept {
    if (n == 0.0) return 0.0;
    return x - n * std::floor(x / n);
}

inline double foldInto(double x, double c) noexcept {
    if (!(c > 0.0)) return 0.0;
    const double t = wrapInto(x + c, 4.0 * c);
    return t < 2.0 * c ? t - c : 3.0 * c - t;
}

inline double truth(bool b) noexcept {
    return b ? 1.0 : 0.0;
}

inline int64_t wrapIndex(double x, int64_t n) noexcept {
    if (!std::isfinite(x)) return 0;
    auto i = static_cast<int64_t>(std::floor(x)) % n;
    return i < 0 ? i + n : i;
}

struct LoopFrame {
    uint32_t start, end, left;
    uint8_t reg;
};

} // namespace

bool runEntry(LoadedProgram& p, const EntryDef& e, Frame& f, int64_t& budget, int32_t& faultAt) noexcept {
    const ProgramImage& img = p.image();
    const Instr* code = img.code.data();
    const double* k = img.constants.data();
    const SiteDef* sites = img.sites.data();
    const Kernel* kernels = p.kernels();
    double* r = p.registers();
    double* st = p.state();
    double* ss = f.siteState != nullptr ? f.siteState : p.siteState();
    double* vs = f.voice;
    BufferView* bufs = p.buffers();
    const double* smoothed = p.smoothed();

    LoopFrame loops[kMaxLoopDepth];
    int depth = 0;
    uint32_t pc = e.codeOffset;
    const uint32_t end = e.codeOffset + e.length;

    // The backstop budget is charged per straight run, not per instruction: the entry's length
    // once, and a loop body's length each time it repeats (jumps only go forward, so nothing
    // else runs an instruction twice). The verifier already bounds all of it.
    budget -= e.length;
    if (budget < 0) {
        faultAt = static_cast<int32_t>(pc);
        return false;
    }
    for (;;) {
        while (depth > 0 && pc == loops[depth - 1].end) {
            LoopFrame& l = loops[depth - 1];
            if (--l.left > 0) {
                r[l.reg] += 1.0;
                pc = l.start;
                budget -= l.end - l.start;
                if (budget < 0) {
                    faultAt = static_cast<int32_t>(pc);
                    return false;
                }
            } else
                --depth;
        }
        if (pc >= end) return true;
        const Instr in = code[pc++];
        double& a = r[in.a];
        const double b = r[in.b];
        const double c = r[in.c];
        switch (in.op) {
        case Op::Nop: break;
        case Op::Mov: a = b; break;
        case Op::Ldc: a = k[in.imm]; break;
        case Op::Ldp: a = f.params[in.imm]; break;
        case Op::Ldps: a = smoothed[in.imm]; break;
        case Op::Lds: a = st[in.imm]; break;
        case Op::Sts: st[in.imm] = a; break;
        case Op::Ldin: a = f.in[in.imm]; break;
        case Op::Stout: f.out[in.imm] = a; break;
        case Op::Stoutm: f.out[in.imm] = a * b; break;
        case Op::Ldg: a = f.globals[in.imm]; break;
        case Op::Add: a = b + c; break;
        case Op::Sub: a = b - c; break;
        case Op::Mul: a = b * c; break;
        case Op::Div: a = c == 0.0 ? 0.0 : b / c; break;
        case Op::Mod: a = c == 0.0 ? 0.0 : std::fmod(b, c); break;
        case Op::Neg: a = -b; break;
        case Op::Abs: a = std::fabs(b); break;
        case Op::Min: a = std::min(b, c); break;
        case Op::Max: a = std::max(b, c); break;
        case Op::Fma: a = a + b * c; break;
        case Op::Lt: a = truth(b < c); break;
        case Op::Le: a = truth(b <= c); break;
        case Op::Eq: a = truth(b == c); break;
        case Op::Ne: a = truth(b != c); break;
        case Op::Sel: a = a != 0.0 ? b : c; break;
        case Op::And: a = truth(b != 0.0 && c != 0.0); break;
        case Op::Or: a = truth(b != 0.0 || c != 0.0); break;
        case Op::Not: a = truth(b == 0.0); break;
        case Op::Sin: a = std::sin(b); break;
        case Op::Cos: a = std::cos(b); break;
        case Op::Tan: a = std::tan(b); break;
        case Op::Tanh: a = std::tanh(b); break;
        case Op::Exp: a = std::exp(std::min(b, 700.0)); break;
        case Op::Log: a = b > 0.0 ? std::log(b) : 0.0; break;
        case Op::Pow: {
            const double y = std::pow(b, c);
            a = std::isfinite(y) ? y : 0.0;
            break;
        }
        case Op::Sqrt: a = b > 0.0 ? std::sqrt(b) : 0.0; break;
        case Op::Floor: a = std::floor(b); break;
        case Op::Ceil: a = std::ceil(b); break;
        case Op::Round: a = std::round(b); break;
        case Op::Clamp: a = std::max(b, std::min(c, a)); break;
        case Op::Wrap: a = wrapInto(b, c); break;
        case Op::Fold: a = foldInto(b, c); break;
        case Op::Jmpf: pc += in.imm - 1; break;
        case Op::Jz:
            if (a == 0.0) pc += in.imm - 1;
            break;
        case Op::Loop:
            a = 0.0;
            loops[depth++] = LoopFrame{pc, pc + (in.imm >> 16), in.imm & 0xffffu, in.a};
            break;
        case Op::Ret: return true;
        case Op::Call: {
            const SiteDef& s = sites[in.imm];
            kernels[in.imm](&r[in.a], &r[in.b], ss + s.stateOffset, f.intrinsics);
            break;
        }
        case Op::Bread: {
            const BufferView& buf = bufs[in.imm];
            const double d = std::clamp(std::isfinite(b) ? b : 0.0, 0.0, static_cast<double>(buf.length - 2));
            const auto i = static_cast<int64_t>(d);
            const double frac = d - static_cast<double>(i);
            const float* ch = buf.data + static_cast<int64_t>(in.c) * buf.length;
            int64_t i0 = buf.head - i;
            if (i0 < 0) i0 += buf.length;
            const int64_t i1 = i0 == 0 ? buf.length - 1 : i0 - 1;
            a = ch[i0] + frac * (static_cast<double>(ch[i1]) - ch[i0]);
            break;
        }
        case Op::Bwrite: {
            BufferView& buf = bufs[in.imm];
            buf.data[static_cast<int64_t>(in.c) * buf.length + buf.head] =
                std::isfinite(a) ? static_cast<float>(a) : 0.0f;
            break;
        }
        case Op::Tat: { // interpolated, wrapping
            const BufferView& buf = bufs[in.imm];
            const float* ch = buf.data + static_cast<int64_t>(in.c) * buf.length;
            const int64_t i0 = wrapIndex(b, buf.length);
            const int64_t i1 = i0 + 1 == buf.length ? 0 : i0 + 1;
            const double frac = std::isfinite(b) ? b - std::floor(b) : 0.0;
            a = ch[i0] + frac * (static_cast<double>(ch[i1]) - ch[i0]);
            break;
        }
        case Op::Tset: {
            BufferView& buf = bufs[in.imm];
            buf.data[static_cast<int64_t>(in.c) * buf.length + wrapIndex(b, buf.length)] =
                std::isfinite(a) ? static_cast<float>(a) : 0.0f;
            break;
        }
        case Op::Mulc: a = b * k[in.imm]; break;
        case Op::Addc: a = b + k[in.imm]; break;
        case Op::Ldev: a = f.event[in.imm]; break;
        case Op::Ldv: a = vs[in.imm]; break;
        case Op::Stv: vs[in.imm] = a; break;
        case Op::Send:
            if (f.send != nullptr) f.send(f.sendUser, &r[in.a]);
            break;
        case Op::Stev:
        case Op::Count:
        default: break; // refused by the verifier
        }
    }
}

} // namespace nota::customdevice
