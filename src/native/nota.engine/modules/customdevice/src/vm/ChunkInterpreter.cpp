// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The chunk interpreter (research R22): when a process() carries nothing from one sample to
// the next except through call-site state, each instruction runs over kChunk samples at once,
// so the dispatch is paid once per chunk and the arithmetic loops vectorise. Register k holds
// kChunk values at regs + k * kChunk. Call sites still run sample by sample, in order, each on
// its own state, so a filter or an oscillator computes exactly what the per-sample path does.

#include "vm/Interpreter.h"

#include "program/Program.h"

#include <algorithm>
#include <cmath>

namespace nota::customdevice {

namespace {

constexpr int32_t C = kChunk;
constexpr int32_t kMaxCallArgs = 16;

inline double wrapInto(double x, double n) noexcept {
    if (n == 0.0) return 0.0;
    return x - n * std::floor(x / n);
}

inline double foldInto(double x, double c) noexcept {
    if (!(c > 0.0)) return 0.0;
    const double t = wrapInto(x + c, 4.0 * c);
    return t < 2.0 * c ? t - c : 3.0 * c - t;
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

// The loops below run over the full chunk: lanes past n hold harmless leftovers, and a fixed
// trip count lets the compiler vectorise. Only calls and outputs stop at n.
template <typename F> inline void lanes(double* a, F f) noexcept {
    for (int32_t i = 0; i < C; ++i) a[i] = f(i);
}

} // namespace

bool chunkable(const ProgramImage& img, const EntryDef& e) noexcept {
    const auto& reg = IntrinsicRegistry::instance();
    uint32_t loopEnd = 0;
    for (uint32_t pc = e.codeOffset; pc < e.codeOffset + e.length; ++pc) {
        const Instr& in = img.code[pc];
        switch (in.op) {
        case Op::Sts:
        case Op::Bread:
        case Op::Bwrite:
        case Op::Tset:
        case Op::Jmpf:
        case Op::Jz:
        case Op::Send:
        case Op::Stv:
        case Op::Stev: return false;
        case Op::Loop: loopEnd = std::max(loopEnd, pc + 1u + (in.imm >> 16)); break;
        case Op::Call: {
            // Repeated calls to the same site must advance in sample order, not iteration order.
            if (pc < loopEnd) return false;
            const Intrinsic* fn = reg.find(img.sites[in.imm].intrinsic);
            if (fn == nullptr || fn->inputs() > kMaxCallArgs || fn->outputs > kMaxCallArgs) return false;
            break;
        }
        default: break;
        }
    }
    return true;
}

bool runEntryChunk(LoadedProgram& p, const EntryDef& e, ChunkFrame& f, int64_t& budget, int32_t& faultAt) noexcept {
    const ProgramImage& img = p.image();
    const Instr* code = img.code.data();
    const double* k = img.constants.data();
    const SiteDef* sites = img.sites.data();
    const Kernel* kernels = p.kernels();
    const uint8_t* siteIn = p.siteInputs();
    const uint8_t* siteOut = p.siteOutputs();
    double* R = p.chunkRegisters();
    const double* st = p.state();
    double* ss = f.siteState != nullptr ? f.siteState : p.siteState();
    const BufferView* bufs = p.buffers();
    const int32_t n = f.n;

    LoopFrame loops[kMaxLoopDepth];
    int depth = 0;
    uint32_t pc = e.codeOffset;
    const uint32_t end = e.codeOffset + e.length;
    budget -= e.length;
    if (budget < 0) {
        faultAt = static_cast<int32_t>(pc);
        return false;
    }

    for (;;) {
        while (depth > 0 && pc == loops[depth - 1].end) {
            LoopFrame& l = loops[depth - 1];
            if (--l.left > 0) {
                double* x = R + l.reg * C;
                lanes(x, [&](int32_t i) { return x[i] + 1.0; });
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
        double* a = R + in.a * C;
        const double* b = R + in.b * C;
        const double* c = R + in.c * C;
        switch (in.op) {
        case Op::Nop: break;
        case Op::Mov: lanes(a, [&](int32_t i) { return b[i]; }); break;
        case Op::Ldc: {
            const double v = k[in.imm];
            lanes(a, [&](int32_t) { return v; });
            break;
        }
        case Op::Ldp: {
            const double v = f.params[in.imm];
            lanes(a, [&](int32_t) { return v; });
            break;
        }
        case Op::Ldps: {
            const double* s = f.smoothed + in.imm * C;
            lanes(a, [&](int32_t i) { return s[i]; });
            break;
        }
        case Op::Lds: {
            const double v = st[in.imm];
            lanes(a, [&](int32_t) { return v; });
            break;
        }
        case Op::Ldev: {
            const double v = f.event[in.imm];
            lanes(a, [&](int32_t) { return v; });
            break;
        }
        case Op::Ldv: {
            const double v = f.voice[in.imm];
            lanes(a, [&](int32_t) { return v; });
            break;
        }
        case Op::Ldin: {
            const double* s = f.in[in.imm];
            lanes(a, [&](int32_t i) { return s[i]; });
            break;
        }
        case Op::Stout: std::copy(a, a + n, f.out[in.imm]); break;
        case Op::Stoutm: {
            double* o = f.out[in.imm];
            for (int32_t i = 0; i < n; ++i) o[i] = a[i] * b[i];
            break;
        }
        case Op::Ldg:
            if (in.imm == static_cast<uint32_t>(Global::Beat)) lanes(a, [&](int32_t i) { return f.beat[i]; });
            else {
                const double v = f.globals[in.imm];
                lanes(a, [&](int32_t) { return v; });
            }
            break;
        case Op::Add: lanes(a, [&](int32_t i) { return b[i] + c[i]; }); break;
        case Op::Sub: lanes(a, [&](int32_t i) { return b[i] - c[i]; }); break;
        case Op::Mul: lanes(a, [&](int32_t i) { return b[i] * c[i]; }); break;
        case Op::Div: lanes(a, [&](int32_t i) { return c[i] == 0.0 ? 0.0 : b[i] / c[i]; }); break;
        case Op::Mod: lanes(a, [&](int32_t i) { return c[i] == 0.0 ? 0.0 : std::fmod(b[i], c[i]); }); break;
        case Op::Neg: lanes(a, [&](int32_t i) { return -b[i]; }); break;
        case Op::Abs: lanes(a, [&](int32_t i) { return std::fabs(b[i]); }); break;
        case Op::Min: lanes(a, [&](int32_t i) { return std::min(b[i], c[i]); }); break;
        case Op::Max: lanes(a, [&](int32_t i) { return std::max(b[i], c[i]); }); break;
        case Op::Fma: lanes(a, [&](int32_t i) { return a[i] + b[i] * c[i]; }); break;
        case Op::Lt: lanes(a, [&](int32_t i) { return b[i] < c[i] ? 1.0 : 0.0; }); break;
        case Op::Le: lanes(a, [&](int32_t i) { return b[i] <= c[i] ? 1.0 : 0.0; }); break;
        case Op::Eq: lanes(a, [&](int32_t i) { return b[i] == c[i] ? 1.0 : 0.0; }); break;
        case Op::Ne: lanes(a, [&](int32_t i) { return b[i] != c[i] ? 1.0 : 0.0; }); break;
        case Op::Sel: lanes(a, [&](int32_t i) { return a[i] != 0.0 ? b[i] : c[i]; }); break;
        case Op::And: lanes(a, [&](int32_t i) { return b[i] != 0.0 && c[i] != 0.0 ? 1.0 : 0.0; }); break;
        case Op::Or: lanes(a, [&](int32_t i) { return b[i] != 0.0 || c[i] != 0.0 ? 1.0 : 0.0; }); break;
        case Op::Not: lanes(a, [&](int32_t i) { return b[i] == 0.0 ? 1.0 : 0.0; }); break;
        case Op::Sin: lanes(a, [&](int32_t i) { return std::sin(b[i]); }); break;
        case Op::Cos: lanes(a, [&](int32_t i) { return std::cos(b[i]); }); break;
        case Op::Tan: lanes(a, [&](int32_t i) { return std::tan(b[i]); }); break;
        case Op::Tanh: lanes(a, [&](int32_t i) { return std::tanh(b[i]); }); break;
        case Op::Exp: lanes(a, [&](int32_t i) { return std::exp(std::min(b[i], 700.0)); }); break;
        case Op::Log: lanes(a, [&](int32_t i) { return b[i] > 0.0 ? std::log(b[i]) : 0.0; }); break;
        case Op::Pow:
            lanes(a, [&](int32_t i) {
                const double y = std::pow(b[i], c[i]);
                return std::isfinite(y) ? y : 0.0;
            });
            break;
        case Op::Sqrt: lanes(a, [&](int32_t i) { return b[i] > 0.0 ? std::sqrt(b[i]) : 0.0; }); break;
        case Op::Floor: lanes(a, [&](int32_t i) { return std::floor(b[i]); }); break;
        case Op::Ceil: lanes(a, [&](int32_t i) { return std::ceil(b[i]); }); break;
        case Op::Round: lanes(a, [&](int32_t i) { return std::round(b[i]); }); break;
        case Op::Clamp: lanes(a, [&](int32_t i) { return std::max(b[i], std::min(c[i], a[i])); }); break;
        case Op::Wrap: lanes(a, [&](int32_t i) { return wrapInto(b[i], c[i]); }); break;
        case Op::Fold: lanes(a, [&](int32_t i) { return foldInto(b[i], c[i]); }); break;
        case Op::Loop:
            lanes(a, [&](int32_t) { return 0.0; });
            loops[depth++] = LoopFrame{pc, pc + (in.imm >> 16), in.imm & 0xffffu, in.a};
            break;
        case Op::Ret: return true;
        case Op::Call: {
            const SiteDef& s = sites[in.imm];
            const Kernel kern = kernels[in.imm];
            const int ni = siteIn[in.imm], no = siteOut[in.imm];
            double args[kMaxCallArgs], outs[kMaxCallArgs];
            double* state = ss + s.stateOffset;
            double* out = R + in.b * C; // a call reads its inputs from a.., writes its outputs to b..
            if (auto chunk = p.chunkKernel(in.imm)) {
                chunk(a, out, state, f.intrinsics, n);
                break;
            }
            for (int32_t i = 0; i < n; ++i) {
                for (int j = 0; j < ni; ++j) args[j] = a[j * C + i];
                kern(args, outs, state, f.intrinsics);
                for (int j = 0; j < no; ++j) out[j * C + i] = outs[j];
            }
            break;
        }
        case Op::Tat: { // interpolated, wrapping; tables are not written in a chunked entry
            const BufferView& buf = bufs[in.imm];
            const float* ch = buf.data + static_cast<int64_t>(in.c) * buf.length;
            lanes(a, [&](int32_t i) {
                const int64_t i0 = wrapIndex(b[i], buf.length);
                const int64_t i1 = i0 + 1 == buf.length ? 0 : i0 + 1;
                const double frac = std::isfinite(b[i]) ? b[i] - std::floor(b[i]) : 0.0;
                return ch[i0] + frac * (static_cast<double>(ch[i1]) - ch[i0]);
            });
            break;
        }
        case Op::Mulc: {
            const double v = k[in.imm];
            lanes(a, [&](int32_t i) { return b[i] * v; });
            break;
        }
        case Op::Addc: {
            const double v = k[in.imm];
            lanes(a, [&](int32_t i) { return b[i] + v; });
            break;
        }
        default: break; // not chunkable: chunkable() keeps these entries on the per-sample path
        }
    }
}

} // namespace nota::customdevice
