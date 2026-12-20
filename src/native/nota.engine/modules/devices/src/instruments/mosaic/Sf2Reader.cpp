// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The RIFF walk behind readSf2: chunk sizes are checked against the file before anything is
// read, record lists are checked for the sizes and terminal records the format requires, and
// every bag / generator / instrument / sample index is range-checked once here so the region
// builder can index without checks. Little-endian hosts only (every Nota target).

#include "instruments/mosaic/Sf2Reader.h"

#include "nota/core/Utf8Path.h"

#include <algorithm>
#include <cstring>
#include <fstream>

namespace nota::soundfont {

namespace {

uint16_t u16(const uint8_t* p) {
    return static_cast<uint16_t>(p[0] | (p[1] << 8));
}
uint32_t u32(const uint8_t* p) {
    return static_cast<uint32_t>(p[0]) | (static_cast<uint32_t>(p[1]) << 8) | (static_cast<uint32_t>(p[2]) << 16) |
           (static_cast<uint32_t>(p[3]) << 24);
}
std::string name20(const uint8_t* p) {
    size_t n = 0;
    while (n < 20 && p[n] != 0) ++n;
    return std::string(reinterpret_cast<const char*>(p), n);
}

constexpr uint32_t kMaxChunkBytes = 64u * 1024u * 1024u;

struct Chunk {
    char id[4] = {};
    uint32_t size = 0;
    std::streamoff data = 0; // file offset of the chunk's data
};

class Reader {
  public:
    explicit Reader(std::istream& in, std::streamoff fileSize) : in_(in), size_(fileSize) {}

    // Reads the chunk header at `at`; false if it doesn't fit in [at, end).
    bool chunk(std::streamoff at, std::streamoff end, Chunk& c) {
        if (at + 8 > end) return false;
        uint8_t h[8];
        if (!bytes(at, h, 8)) return false;
        std::memcpy(c.id, h, 4);
        c.size = u32(h + 4);
        c.data = at + 8;
        return true;
    }
    bool bytes(std::streamoff at, void* out, size_t n) {
        if (at < 0 || at + static_cast<std::streamoff>(n) > size_) return false;
        in_.clear();
        in_.seekg(at);
        in_.read(static_cast<char*>(out), static_cast<std::streamsize>(n));
        return static_cast<size_t>(in_.gcount()) == n;
    }
    bool blob(const Chunk& c, std::vector<uint8_t>& out) {
        if (c.size > kMaxChunkBytes) return false;
        out.resize(c.size);
        if (c.size > 0 && !bytes(c.data, out.data(), c.size)) {
            out.clear();
            return false;
        }
        return true;
    }
    std::streamoff size() const { return size_; }

  private:
    std::istream& in_;
    std::streamoff size_;
};

class MemoryBuf : public std::streambuf {
  public:
    MemoryBuf(const uint8_t* data, size_t size) {
        char* p = const_cast<char*>(reinterpret_cast<const char*>(data));
        setg(p, p, p + size);
    }

  protected:
    pos_type seekoff(off_type off, std::ios_base::seekdir dir, std::ios_base::openmode) override {
        char* target = dir == std::ios_base::beg ? eback() + off
                     : dir == std::ios_base::cur ? gptr() + off
                                                 : egptr() + off;
        if (target < eback() || target > egptr()) return pos_type(off_type(-1));
        setg(eback(), target, egptr());
        return pos_type(gptr() - eback());
    }
    pos_type seekpos(pos_type pos, std::ios_base::openmode mode) override {
        return seekoff(off_type(pos), std::ios_base::beg, mode);
    }
};

bool is(const Chunk& c, const char* id) {
    return std::memcmp(c.id, id, 4) == 0;
}
std::streamoff next(const Chunk& c) {
    return c.data + static_cast<std::streamoff>(c.size + (c.size & 1u));
}

// A list of fixed-size records: the size must divide evenly and hold `minCount` records.
bool records(const std::vector<uint8_t>& b, size_t recSize, size_t minCount) {
    return b.size() % recSize == 0 && b.size() / recSize >= minCount;
}

std::vector<Sf2Bag> bags(const std::vector<uint8_t>& b) {
    std::vector<Sf2Bag> out(b.size() / 4);
    for (size_t i = 0; i < out.size(); ++i) out[i] = {u16(&b[i * 4]), u16(&b[i * 4 + 2])};
    return out;
}
std::vector<Sf2Gen> gens(const std::vector<uint8_t>& b) {
    std::vector<Sf2Gen> out(b.size() / 4);
    for (size_t i = 0; i < out.size(); ++i) out[i] = {u16(&b[i * 4]), u16(&b[i * 4 + 2])};
    return out;
}

// Bag indices must not go backwards and must stay inside the bag list; the same for each
// bag's generator index against the generator list.
template <class H> bool zonesOk(const std::vector<H>& headers, const std::vector<Sf2Bag>& bagList, size_t genCount) {
    for (size_t i = 0; i + 1 < headers.size(); ++i)
        if (headers[i].bagIndex > headers[i + 1].bagIndex) return false;
    if (headers.back().bagIndex >= bagList.size()) return false;
    for (size_t i = 0; i + 1 < bagList.size(); ++i)
        if (bagList[i].genIndex > bagList[i + 1].genIndex) return false;
    return bagList.back().genIndex <= genCount;
}

Sf2ReadResult parse(Reader& rd) {
    Sf2ReadResult r;
    if (rd.size() < 12) {
        r.error = Sf2Error::NotSf2;
        return r;
    }

    Chunk riff;
    char form[4] = {};
    if (!rd.chunk(0, rd.size(), riff) || !is(riff, "RIFF") || !rd.bytes(8, form, 4) ||
        std::memcmp(form, "sfbk", 4) != 0) {
        r.error = Sf2Error::NotSf2;
        return r;
    }
    if (next(riff) > rd.size() + 1) { // the RIFF header promises more than the file holds
        r.error = Sf2Error::Truncated;
        return r;
    }

    Sf2File& f = r.file;
    std::vector<uint8_t> phdr, pbag, pgen, inst, ibag, igen, shdr;
    Chunk smpl{}, sm24{};
    bool haveSmpl = false, haveSm24 = false;
    const std::streamoff riffEnd = std::min<std::streamoff>(next(riff), rd.size());

    for (std::streamoff at = 12; at + 8 <= riffEnd;) {
        Chunk list;
        if (!rd.chunk(at, riffEnd, list)) break;
        if (list.data + static_cast<std::streamoff>(list.size) > rd.size()) {
            r.error = Sf2Error::Truncated;
            return r;
        }
        char type[4] = {};
        if (is(list, "LIST") && list.size >= 4 && rd.bytes(list.data, type, 4)) {
            const std::streamoff end = list.data + static_cast<std::streamoff>(list.size);
            for (std::streamoff s = list.data + 4; s + 8 <= end;) {
                Chunk c;
                if (!rd.chunk(s, end, c)) break;
                if (c.data + static_cast<std::streamoff>(c.size) > end) {
                    r.error = Sf2Error::Truncated;
                    return r;
                }
                if (std::memcmp(type, "INFO", 4) == 0) {
                    if (is(c, "ifil") && c.size >= 4) {
                        std::vector<uint8_t> b;
                        if (rd.blob(c, b) && b.size() >= 4) f.versionMajor = u16(&b[0]), f.versionMinor = u16(&b[2]);
                    } else if (is(c, "INAM") && c.size < 4096) {
                        std::vector<uint8_t> b;
                        if (rd.blob(c, b))
                            f.bankName.assign(b.begin(), std::find(b.begin(), b.end(), uint8_t{0}));
                    }
                } else if (std::memcmp(type, "sdta", 4) == 0) {
                    if (is(c, "smpl")) smpl = c, haveSmpl = true;
                    else if (is(c, "sm24"))
                        sm24 = c, haveSm24 = true;
                } else if (std::memcmp(type, "pdta", 4) == 0) {
                    bool ok = true;
                    if (is(c, "phdr")) ok = rd.blob(c, phdr);
                    else if (is(c, "pbag"))
                        ok = rd.blob(c, pbag);
                    else if (is(c, "pgen"))
                        ok = rd.blob(c, pgen);
                    else if (is(c, "inst"))
                        ok = rd.blob(c, inst);
                    else if (is(c, "ibag"))
                        ok = rd.blob(c, ibag);
                    else if (is(c, "igen"))
                        ok = rd.blob(c, igen);
                    else if (is(c, "shdr"))
                        ok = rd.blob(c, shdr);
                    if (!ok) {
                        r.error = Sf2Error::Inconsistent;
                        return r;
                    }
                }
                s = next(c);
            }
        }
        at = next(list);
    }

    if (f.versionMajor >= 3) {
        r.error = Sf2Error::Unsupported;
        return r;
    }
    if (!haveSmpl || !records(phdr, 38, 2) || !records(pbag, 4, 1) || !records(pgen, 4, 1) || !records(inst, 22, 2) ||
        !records(ibag, 4, 1) || !records(igen, 4, 1) || !records(shdr, 46, 2)) {
        r.error = Sf2Error::Inconsistent;
        return r;
    }

    for (size_t i = 0; i < phdr.size() / 38; ++i) {
        const uint8_t* p = &phdr[i * 38];
        f.presets.push_back({name20(p), u16(p + 20), u16(p + 22), u16(p + 24)});
    }
    for (size_t i = 0; i < inst.size() / 22; ++i) {
        const uint8_t* p = &inst[i * 22];
        f.instruments.push_back({name20(p), u16(p + 20)});
    }
    for (size_t i = 0; i < shdr.size() / 46; ++i) {
        const uint8_t* p = &shdr[i * 46];
        Sf2SampleHeader s;
        s.name = name20(p);
        s.start = u32(p + 20), s.end = u32(p + 24), s.loopStart = u32(p + 28), s.loopEnd = u32(p + 32);
        s.sampleRate = u32(p + 36);
        s.originalPitch = p[40];
        s.pitchCorrection = static_cast<int8_t>(p[41]);
        s.sampleLink = u16(p + 42), s.sampleType = u16(p + 44);
        f.samples.push_back(std::move(s));
    }
    f.presetBags = bags(pbag), f.instBags = bags(ibag);
    f.presetGens = gens(pgen), f.instGens = gens(igen);

    if (!zonesOk(f.presets, f.presetBags, f.presetGens.size()) ||
        !zonesOk(f.instruments, f.instBags, f.instGens.size())) {
        r.error = Sf2Error::Inconsistent;
        return r;
    }
    // Generators that point at other records must point at real ones (not the terminal one).
    for (const auto& g : f.presetGens)
        if (g.oper == gen::Instrument && g.amount + 1u >= f.instruments.size()) {
            r.error = Sf2Error::Inconsistent;
            return r;
        }
    for (const auto& g : f.instGens)
        if (g.oper == gen::SampleID && g.amount + 1u >= f.samples.size()) {
            r.error = Sf2Error::Inconsistent;
            return r;
        }
    size_t playableSamples = 0;
    for (size_t i = 0; i + 1 < f.samples.size(); ++i) {
        if (f.samples[i].sampleType & 0x10u) { // compressed (SF3-style) sample data
            r.error = Sf2Error::Unsupported;
            return r;
        }
        if ((f.samples[i].sampleType & 0x8000u) == 0) ++playableSamples;
    }
    if (f.samples.size() > 1 && playableSamples == 0) {
        r.error = Sf2Error::Unsupported;
        return r;
    }

    f.sampleFrames = static_cast<int64_t>(smpl.size / 2);
    f.smplOffset = static_cast<int64_t>(smpl.data);
    if (haveSm24 && static_cast<int64_t>(sm24.size) >= f.sampleFrames && f.sampleFrames > 0)
        f.sm24Offset = static_cast<int64_t>(sm24.data);
    return r;
}

} // namespace

Sf2ReadResult readSf2(const std::string& path) {
    Sf2ReadResult r;
    std::ifstream in(core::utf8ToPath(path), std::ios::binary);
    if (!in) {
        r.error = Sf2Error::Missing;
        return r;
    }
    in.seekg(0, std::ios::end);
    Reader rd(in, static_cast<std::streamoff>(in.tellg()));
    return parse(rd);
}

Sf2ReadResult readSf2Bytes(const uint8_t* data, size_t size) {
    if (!data && size > 0) {
        Sf2ReadResult r;
        r.error = Sf2Error::NotSf2;
        return r;
    }
    MemoryBuf buf(data, size);
    std::istream in(&buf);
    Reader rd(in, static_cast<std::streamoff>(size));
    return parse(rd);
}

} // namespace nota::soundfont
