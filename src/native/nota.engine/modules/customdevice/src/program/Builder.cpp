// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "program/Builder.h"

#include "intrinsics/IntrinsicRegistry.h"

namespace nota::customdevice {

namespace {

class Writer {
  public:
    template <typename T> void put(T v) {
        const auto* p = reinterpret_cast<const uint8_t*>(&v);
        out.insert(out.end(), p, p + sizeof(T));
    }
    void text(const std::string& s) {
        const auto n = static_cast<uint8_t>(s.size() > 255 ? 255 : s.size());
        put<uint8_t>(n);
        out.insert(out.end(), s.begin(), s.begin() + n);
    }
    void section(const char (&tag)[5], const Writer& body) {
        out.insert(out.end(), tag, tag + 4);
        put<uint32_t>(static_cast<uint32_t>(body.out.size()));
        out.insert(out.end(), body.out.begin(), body.out.end());
    }
    std::vector<uint8_t> out;
};

} // namespace

uint32_t ProgramBuilder::constant(double v) {
    constants_.push_back(v);
    return static_cast<uint32_t>(constants_.size() - 1);
}

void ProgramBuilder::param(uint32_t id, uint8_t slot, double min, double max, double def, Curve curve, bool smoothed,
    std::string name, std::string unit) {
    ParamDef p;
    p.id = id;
    p.slot = slot;
    p.min = min;
    p.max = max;
    p.def = def;
    p.curve = curve;
    p.smoothed = smoothed;
    p.name = std::move(name);
    p.unit = std::move(unit);
    params_.push_back(std::move(p));
}

uint32_t ProgramBuilder::buffer(uint8_t type, uint8_t channels, double size) {
    BufferDef b;
    b.type = type;
    b.channels = channels;
    b.size = size;
    buffers_.push_back(std::move(b));
    return static_cast<uint32_t>(buffers_.size() - 1);
}

uint32_t ProgramBuilder::site(const char* name) {
    const Intrinsic* fn = IntrinsicRegistry::instance().findByName(name);
    SiteDef s;
    s.intrinsic = fn != nullptr ? fn->id : 0xffff;
    s.stateSize = fn != nullptr ? fn->state : 0;
    s.stateOffset = siteSlots_;
    siteSlots_ += s.stateSize;
    sites_.push_back(s);
    return static_cast<uint32_t>(sites_.size() - 1);
}

void ProgramBuilder::entry(Role role, uint16_t registers, const std::vector<Instr>& code) {
    EntryDef e;
    e.role = role;
    e.registers = registers;
    e.codeOffset = static_cast<uint32_t>(code_.size());
    e.length = static_cast<uint32_t>(code.size());
    entries_.push_back(e);
    code_.insert(code_.end(), code.begin(), code.end());
}

std::vector<uint8_t> ProgramBuilder::bytes() const {
    Writer w;
    w.out = {'N', 'C', 'D', 'P'};
    w.put<uint16_t>(kFormatVersion);
    w.put<uint8_t>(kind_);
    w.put<uint8_t>(0);
    w.put<uint8_t>(voices_);
    w.put<uint32_t>(latency_);
    w.put<uint16_t>(9);

    Writer parm;
    parm.put<uint16_t>(static_cast<uint16_t>(params_.size()));
    for (const auto& p : params_) {
        parm.put<uint32_t>(p.id);
        parm.put<uint8_t>(p.slot);
        parm.put<uint8_t>(static_cast<uint8_t>(p.curve));
        parm.put<uint8_t>(p.smoothed ? 1 : 0);
        parm.put<double>(p.min);
        parm.put<double>(p.max);
        parm.put<double>(p.def);
        parm.put<float>(p.smoothingMs);
        parm.text(p.name);
        parm.text(p.unit);
        parm.put<uint8_t>(static_cast<uint8_t>(p.choices.size()));
        for (const auto& c : p.choices) parm.text(c);
    }
    w.section("PARM", parm);

    Writer cnst;
    cnst.put<uint32_t>(static_cast<uint32_t>(constants_.size()));
    for (const double c : constants_) cnst.put<double>(c);
    w.section("CNST", cnst);

    Writer stat;
    stat.put<uint32_t>(static_cast<uint32_t>(state_.size()));
    stat.put<uint32_t>(static_cast<uint32_t>(voiceState_.size()));
    for (const double v : state_) stat.put<double>(v);
    for (const double v : voiceState_) stat.put<double>(v);
    w.section("STAT", stat);

    Writer buff;
    buff.put<uint16_t>(static_cast<uint16_t>(buffers_.size()));
    for (const auto& b : buffers_) {
        buff.put<uint8_t>(b.type);
        buff.put<uint8_t>(b.channels);
        buff.put<double>(b.size);
        buff.put<uint32_t>(static_cast<uint32_t>(b.init.size()));
        for (const float v : b.init) buff.put<float>(v);
    }
    w.section("BUFF", buff);

    Writer intr;
    intr.put<uint16_t>(static_cast<uint16_t>(sites_.size()));
    for (const auto& s : sites_) {
        intr.put<uint16_t>(s.intrinsic);
        intr.put<uint32_t>(s.stateOffset);
        intr.put<uint32_t>(s.stateSize);
    }
    w.section("INTR", intr);

    Writer entr;
    entr.put<uint8_t>(static_cast<uint8_t>(entries_.size()));
    for (const auto& e : entries_) {
        entr.put<uint8_t>(static_cast<uint8_t>(e.role));
        entr.put<uint16_t>(e.registers);
        entr.put<uint32_t>(e.codeOffset);
        entr.put<uint32_t>(e.length);
        entr.put<uint32_t>(e.cost);
    }
    w.section("ENTR", entr);

    Writer code;
    code.put<uint32_t>(static_cast<uint32_t>(code_.size()));
    for (const auto& in : code_) {
        code.put<uint8_t>(static_cast<uint8_t>(in.op));
        code.put<uint8_t>(in.a);
        code.put<uint8_t>(in.b);
        code.put<uint8_t>(in.c);
        code.put<uint32_t>(in.imm);
    }
    w.section("CODE", code);

    Writer line;
    line.put<uint32_t>(0);
    w.section("LINE", line);

    Writer meta;
    // Not a real SHA-256: a stable stand-in so tests can tell two programs apart.
    uint8_t fp[32] = {};
    for (size_t i = 0; i < w.out.size(); ++i) fp[i % 32] = static_cast<uint8_t>(fp[i % 32] * 31u + w.out[i]);
    for (const uint8_t b : fp) meta.put<uint8_t>(b);
    meta.put<uint32_t>(1);
    w.section("META", meta);
    return w.out;
}

} // namespace nota::customdevice
