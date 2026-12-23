// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "program/Format.h"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace nota::customdevice {

namespace {

// A bounds-checked little-endian reader over one span of bytes.
class Reader {
  public:
    Reader(const uint8_t* p, size_t n) noexcept : p_(p), n_(n) {}
    bool ok() const noexcept { return ok_; }
    size_t left() const noexcept { return ok_ ? n_ - at_ : 0; }
    bool done() const noexcept { return ok_ && at_ == n_; }

    template <typename T> T get() noexcept {
        T v{};
        if (!ok_ || n_ - at_ < sizeof(T)) {
            ok_ = false;
            return v;
        }
        std::memcpy(&v, p_ + at_, sizeof(T));
        at_ += sizeof(T);
        return v;
    }
    std::string text() {
        const auto len = get<uint8_t>();
        if (!ok_ || n_ - at_ < len) {
            ok_ = false;
            return {};
        }
        std::string s(reinterpret_cast<const char*>(p_ + at_), len);
        at_ += len;
        return s;
    }
    void bytes(uint8_t* out, size_t len) noexcept {
        if (!ok_ || n_ - at_ < len) {
            ok_ = false;
            return;
        }
        std::memcpy(out, p_ + at_, len);
        at_ += len;
    }
    // A count whose items need at least `each` bytes: refuse counts the span cannot hold, so a
    // corrupted count never makes us allocate gigabytes.
    template <typename T> uint32_t count(size_t each) noexcept {
        const auto n = static_cast<uint32_t>(get<T>());
        if (ok_ && each > 0 && static_cast<uint64_t>(n) * each > left()) ok_ = false;
        return ok_ ? n : 0;
    }

  private:
    const uint8_t* p_;
    size_t n_;
    size_t at_ = 0;
    bool ok_ = true;
};

bool fail(LoadError& e, ErrorCode code, std::string message) {
    e.code = code;
    e.codeOffset = -1;
    e.message = std::move(message);
    return false;
}

constexpr uint32_t tag(const char (&s)[5]) noexcept {
    return static_cast<uint32_t>(static_cast<uint8_t>(s[0])) | static_cast<uint32_t>(static_cast<uint8_t>(s[1])) << 8 |
           static_cast<uint32_t>(static_cast<uint8_t>(s[2])) << 16 |
           static_cast<uint32_t>(static_cast<uint8_t>(s[3])) << 24;
}

bool readParams(Reader& r, ProgramImage& img) {
    const uint32_t n = r.count<uint16_t>(38);
    for (uint32_t i = 0; i < n && r.ok(); ++i) {
        ParamDef p;
        p.id = r.get<uint32_t>();
        p.slot = r.get<uint8_t>();
        p.curve = static_cast<Curve>(r.get<uint8_t>());
        p.smoothed = (r.get<uint8_t>() & 1u) != 0;
        p.min = r.get<double>();
        p.max = r.get<double>();
        p.def = r.get<double>();
        p.smoothingMs = r.get<float>();
        p.name = r.text();
        p.unit = r.text();
        const uint32_t choices = r.count<uint8_t>(1);
        for (uint32_t c = 0; c < choices && r.ok(); ++c) p.choices.push_back(r.text());
        img.params.push_back(std::move(p));
    }
    return r.done();
}

bool readSection(uint32_t t, Reader& r, ProgramImage& img) {
    if (t == tag("PARM")) return readParams(r, img);
    if (t == tag("CNST")) {
        const uint32_t n = r.count<uint32_t>(8);
        img.constants.reserve(n);
        for (uint32_t i = 0; i < n && r.ok(); ++i) img.constants.push_back(r.get<double>());
        return r.done();
    }
    if (t == tag("STAT")) {
        img.deviceSlots = r.get<uint32_t>();
        img.voiceSlots = r.get<uint32_t>();
        if (!r.ok() || (static_cast<uint64_t>(img.deviceSlots) + img.voiceSlots) * 8 != r.left()) return false;
        for (uint32_t i = 0; i < img.deviceSlots; ++i) img.stateInit.push_back(r.get<double>());
        for (uint32_t i = 0; i < img.voiceSlots; ++i) img.voiceInit.push_back(r.get<double>());
        return r.done();
    }
    if (t == tag("BUFF")) {
        const uint32_t n = r.count<uint16_t>(14);
        for (uint32_t i = 0; i < n && r.ok(); ++i) {
            BufferDef b;
            b.type = r.get<uint8_t>();
            b.channels = r.get<uint8_t>();
            b.size = r.get<double>();
            const uint32_t values = r.count<uint32_t>(4);
            b.init.reserve(values);
            for (uint32_t v = 0; v < values && r.ok(); ++v) b.init.push_back(r.get<float>());
            img.buffers.push_back(std::move(b));
        }
        return r.done();
    }
    if (t == tag("INTR")) {
        const uint32_t n = r.count<uint16_t>(10);
        for (uint32_t i = 0; i < n && r.ok(); ++i) {
            SiteDef s;
            s.intrinsic = r.get<uint16_t>();
            s.stateOffset = r.get<uint32_t>();
            s.stateSize = r.get<uint32_t>();
            img.sites.push_back(s);
        }
        return r.done();
    }
    if (t == tag("ENTR")) {
        const uint32_t n = r.count<uint8_t>(15);
        for (uint32_t i = 0; i < n && r.ok(); ++i) {
            EntryDef e;
            e.role = static_cast<Role>(r.get<uint8_t>());
            e.registers = r.get<uint16_t>();
            e.codeOffset = r.get<uint32_t>();
            e.length = r.get<uint32_t>();
            e.cost = r.get<uint32_t>();
            img.entries.push_back(e);
        }
        return r.done();
    }
    if (t == tag("CODE")) {
        const uint32_t n = r.count<uint32_t>(8);
        img.code.reserve(n);
        for (uint32_t i = 0; i < n && r.ok(); ++i) {
            Instr in;
            in.op = static_cast<Op>(r.get<uint8_t>());
            in.a = r.get<uint8_t>();
            in.b = r.get<uint8_t>();
            in.c = r.get<uint8_t>();
            in.imm = r.get<uint32_t>();
            img.code.push_back(in);
        }
        return r.done();
    }
    if (t == tag("LINE")) {
        const uint32_t n = r.count<uint32_t>(12);
        for (uint32_t i = 0; i < n && r.ok(); ++i) {
            LineDef l;
            l.codeOffset = r.get<uint32_t>();
            l.line = r.get<uint32_t>();
            l.column = r.get<uint32_t>();
            img.lines.push_back(l);
        }
        return r.done();
    }
    if (t == tag("META")) {
        r.bytes(img.fingerprint.data(), img.fingerprint.size());
        img.compilerVersion = r.get<uint32_t>();
        return r.done();
    }
    return true; // a section this version does not know is skipped
}

} // namespace

bool parseProgram(const uint8_t* bytes, int32_t length, ProgramImage& out, LoadError& error) {
    if (bytes == nullptr || length < 15) return fail(error, ErrorCode::BadHeader, "The program is too short.");
    Reader h(bytes, static_cast<size_t>(length));
    uint8_t magic[4];
    h.bytes(magic, 4);
    if (std::memcmp(magic, "NCDP", 4) != 0) return fail(error, ErrorCode::BadHeader, "This is not a device program.");
    if (h.get<uint16_t>() != kFormatVersion)
        return fail(error, ErrorCode::BadHeader, "This device program was made by another version of Nota.");
    out.kind = h.get<uint8_t>();
    out.flags = h.get<uint8_t>();
    out.voices = h.get<uint8_t>();
    out.latency = h.get<uint32_t>();
    const uint16_t sections = h.get<uint16_t>();
    if (out.kind > 2) return fail(error, ErrorCode::BadHeader, "Unknown device kind.");

    const uint32_t required[] = {tag("PARM"), tag("CNST"), tag("STAT"), tag("BUFF"), tag("INTR"), tag("ENTR"),
        tag("CODE"), tag("LINE"), tag("META")};
    uint32_t seen = 0;
    for (uint16_t s = 0; s < sections; ++s) {
        const auto t = h.get<uint32_t>();
        const auto len = h.get<uint32_t>();
        if (!h.ok() || len > h.left()) return fail(error, ErrorCode::BadSection, "A section runs past the end.");
        std::vector<uint8_t> body(len);
        h.bytes(body.data(), len);
        Reader r(body.data(), body.size());
        for (int i = 0; i < 9; ++i) {
            if (required[i] != t) continue;
            if ((seen & (1u << i)) != 0) return fail(error, ErrorCode::BadSection, "A section appears twice.");
            seen |= 1u << i;
        }
        if (!readSection(t, r, out)) {
            char name[5] = {static_cast<char>(t & 0xff), static_cast<char>((t >> 8) & 0xff),
                static_cast<char>((t >> 16) & 0xff), static_cast<char>(t >> 24), 0};
            return fail(error, ErrorCode::BadSection, std::string("The section ") + name + " is malformed.");
        }
    }
    if (!h.done()) return fail(error, ErrorCode::BadSection, "There are bytes after the last section.");
    if (seen != 0x1ffu) return fail(error, ErrorCode::BadSection, "A required section is missing.");
    return true;
}

double paramDisplay(const ParamDef& p, double v) noexcept {
    v = std::clamp(std::isfinite(v) ? v : 0.0, 0.0, 1.0);
    switch (p.curve) {
    case Curve::Exponential:
        if (p.min > 0 && p.max > p.min) return p.min * std::pow(p.max / p.min, v);
        return p.min + (p.max - p.min) * v;
    case Curve::Stepped: return std::round(p.min + (p.max - p.min) * v);
    case Curve::Toggle: return v >= 0.5 ? 1.0 : 0.0;
    case Curve::Linear:
    default: return p.min + (p.max - p.min) * v;
    }
}

double paramNormalized(const ParamDef& p, double x) noexcept {
    if (!(p.max > p.min)) return 0.0;
    double v = 0.0;
    if (p.curve == Curve::Exponential && p.min > 0 && x > 0) v = std::log(x / p.min) / std::log(p.max / p.min);
    else if (p.curve == Curve::Toggle)
        v = x >= 0.5 ? 1.0 : 0.0;
    else
        v = (x - p.min) / (p.max - p.min);
    return std::clamp(std::isfinite(v) ? v : 0.0, 0.0, 1.0);
}

} // namespace nota::customdevice
