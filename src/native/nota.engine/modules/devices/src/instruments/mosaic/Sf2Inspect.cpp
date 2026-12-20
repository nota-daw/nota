// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/devices/Sf2Inspect.h"

#include "instruments/mosaic/Sf2Reader.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <iomanip>
#include <locale>
#include <map>
#include <set>
#include <sstream>
#include <string>
#include <tuple>
#include <vector>

namespace nota::soundfont {

namespace {

int32_t writeOut(const std::string& text, char* out, int32_t cap) {
    const int32_t len = static_cast<int32_t>(text.size());
    if (out && cap > 0) {
        const size_t n = std::min<size_t>(text.size(), static_cast<size_t>(cap - 1));
        if (n > 0) std::memcpy(out, text.data(), n);
        out[n] = '\0';
    }
    return len;
}

std::string escape(const std::string& s) {
    std::string out;
    out.reserve(s.size());
    for (unsigned char c : s) {
        if (c == '%' || c == '\t' || c == '\n' || c == '\r') {
            char buf[4];
            std::snprintf(buf, sizeof(buf), "%%%02X", c);
            out += buf;
        } else {
            out += static_cast<char>(c);
        }
    }
    return out;
}

std::string latin1ToUtf8(const std::string& s) {
    size_t a = 0, b = s.size();
    while (a < b && static_cast<unsigned char>(s[a]) <= ' ') ++a;
    while (b > a && static_cast<unsigned char>(s[b - 1]) <= ' ') --b;
    std::string out;
    out.reserve(b - a);
    for (size_t i = a; i < b; ++i) {
        const unsigned char c = static_cast<unsigned char>(s[i]);
        if (c < 0x80) {
            out += static_cast<char>(c);
        } else {
            out += static_cast<char>(0xC0 | (c >> 6));
            out += static_cast<char>(0x80 | (c & 0x3F));
        }
    }
    return out;
}

// 0 = Playable, 1 = Unsupported, 2 = Invalid, 3 = Missing (matches Nota.Application.SoundFont.Sf2Status)
int32_t statusOf(Sf2Error e) {
    switch (e) {
    case Sf2Error::None:
        return 0;
    case Sf2Error::Unsupported:
        return 1;
    case Sf2Error::Missing:
        return 3;
    default:
        return 2;
    }
}

std::string formatHeader(const Sf2ReadResult& r) {
    const int32_t status = statusOf(r.error);
    std::ostringstream oss;
    oss.imbue(std::locale::classic());
    oss << "status " << status << '\t' << escape(latin1ToUtf8(r.file.bankName)) << '\n';
    if (r.error == Sf2Error::None && r.file.presets.size() >= 2) {
        struct Entry {
            uint16_t bank, program;
            size_t index;
            std::string name;
        };
        std::vector<Entry> list;
        list.reserve(r.file.presets.size() - 1);
        for (size_t i = 0; i + 1 < r.file.presets.size(); ++i) {
            const auto& p = r.file.presets[i];
            list.push_back({p.bank, p.program, i, latin1ToUtf8(p.name)});
        }
        std::stable_sort(list.begin(), list.end(), [](const Entry& a, const Entry& b) {
            return std::tie(a.bank, a.program) < std::tie(b.bank, b.program);
        });
        for (const auto& e : list)
            oss << "preset " << e.bank << '\t' << e.program << '\t' << e.index << '\t' << escape(e.name) << '\n';
    }
    return oss.str();
}

const char* familyOf(uint16_t g) {
    switch (g) {
    case 5:
    case 6:
    case 7:
    case 10:
    case 11:
    case 13:
    case 25:
    case 26:
    case 27:
    case 28:
    case 29:
    case 30:
    case 31:
    case 32:
        return "modEnv / modLfo";
    case 9:
        return "filterQ";
    case 21:
    case 22:
    case 23:
    case 24:
        return "vibLfo";
    case 15:
    case 16:
        return "effects";
    default:
        return nullptr;
    }
}

struct Gens {
    std::array<int32_t, gen::Count> v{};
    std::array<bool, gen::Count> set{};
    std::set<std::string> ignored;

    static Gens defaults() {
        Gens d;
        for (uint16_t t : {gen::DelayVolEnv, gen::AttackVolEnv, gen::HoldVolEnv, gen::DecayVolEnv, gen::ReleaseVolEnv})
            d.v[t] = -12000;
        d.v[gen::KeyRange] = 127 << 8;
        d.v[gen::VelRange] = 127 << 8;
        d.v[gen::ScaleTuning] = 100;
        d.v[gen::FilterFc] = 13500;
        d.v[gen::OverridingRootKey] = -1;
        d.v[gen::Keynum] = -1;
        d.v[gen::Velocity] = -1;
        return d;
    }

    void apply(uint16_t oper, uint16_t amount) {
        if (oper >= gen::Count) return;
        const bool raw = oper == gen::KeyRange || oper == gen::VelRange || oper == gen::Instrument || oper == gen::SampleID;
        v[oper] = raw ? static_cast<int32_t>(amount) : static_cast<int32_t>(static_cast<int16_t>(amount));
        set[oper] = true;
        if (const char* fam = familyOf(oper)) ignored.insert(fam);
    }
};

bool endsWith(const std::vector<Sf2Bag>& bags, const std::vector<Sf2Gen>& gens, size_t z, uint16_t oper) {
    if (z + 1 >= bags.size()) return false;
    const size_t first = bags[z].genIndex, last = bags[z + 1].genIndex;
    return last > first && last <= gens.size() && gens[last - 1].oper == oper;
}

Gens zoneGens(const std::vector<Sf2Bag>& bags, const std::vector<Sf2Gen>& gens, size_t z, const Gens& base) {
    Gens g = base;
    if (z + 1 < bags.size()) {
        for (size_t k = bags[z].genIndex; k < bags[z + 1].genIndex && k < gens.size(); ++k)
            g.apply(gens[k].oper, gens[k].amount);
        if (bags[z + 1].modIndex > bags[z].modIndex) g.ignored.insert("modulators");
    }
    return g;
}

double secondsFromTc(int32_t tc) {
    return std::pow(2.0, std::clamp(tc, -12000, 8000) / 1200.0);
}

struct FlatZone {
    int32_t keyLo = 0, keyHi = 127, velLo = 0, velHi = 127;
    int32_t instrument = 0, sample = -1;
    int64_t start = 0, end = 0, loopStart = 0, loopEnd = 0;
    int32_t sampleMode = 0, rootKey = 60, exclusiveClass = 0;
    double tuneCents = 0, attenCb = 0, pan = 0;
    int32_t scaleTuning = 100;
    int32_t delayTc = -12000, attackTc = -12000, holdTc = -12000, decayTc = -12000, releaseTc = -12000, sustainCb = 0;
    int32_t filterFc = 13500;
    std::set<std::string> ignored;
};

bool buildZone(const Sf2File& f, const Gens& ig, const Gens& pg, int32_t instrument, FlatZone& z) {
    const int32_t sid = ig.v[gen::SampleID];
    if (sid < 0 || static_cast<size_t>(sid) + 1 >= f.samples.size()) return false;
    const auto& s = f.samples[static_cast<size_t>(sid)];
    if ((s.sampleType & 0x8000u) != 0 || (s.sampleType & 0x10u) != 0) return false;
    auto add = [&](uint16_t g) { return ig.v[g] + (pg.set[g] ? pg.v[g] : 0); };

    z = FlatZone{};
    z.instrument = instrument;
    z.sample = sid;
    const int64_t maxStart = std::max<int64_t>(0, f.sampleFrames - 1);
    z.start = std::clamp<int64_t>(
        static_cast<int64_t>(s.start) + ig.v[gen::StartAddrsOffset] + 32768LL * ig.v[gen::StartAddrsCoarseOffset], 0,
        maxStart);
    z.end = std::clamp<int64_t>(
        static_cast<int64_t>(s.end) + ig.v[gen::EndAddrsOffset] + 32768LL * ig.v[gen::EndAddrsCoarseOffset], z.start,
        f.sampleFrames);
    if (z.end - z.start < 4) return false;
    z.loopStart = static_cast<int64_t>(s.loopStart) + ig.v[gen::StartloopAddrsOffset] +
                  32768LL * ig.v[gen::StartloopAddrsCoarseOffset];
    z.loopEnd = static_cast<int64_t>(s.loopEnd) + ig.v[gen::EndloopAddrsOffset] +
                32768LL * ig.v[gen::EndloopAddrsCoarseOffset];
    z.sampleMode = ig.v[gen::SampleModes] & 3;
    if ((z.sampleMode == 1 || z.sampleMode == 3) &&
        !(z.loopStart >= z.start && z.loopEnd <= z.end && z.loopEnd - z.loopStart >= 2))
        z.sampleMode = 0;
    z.rootKey = ig.v[gen::OverridingRootKey] >= 0 ? ig.v[gen::OverridingRootKey]
                                                  : (s.originalPitch <= 127 ? s.originalPitch : 60);
    z.tuneCents = std::clamp(add(gen::CoarseTune), -120, 120) * 100 + std::clamp(add(gen::FineTune), -99, 99) +
                  s.pitchCorrection;
    z.scaleTuning = std::clamp(add(gen::ScaleTuning), 0, 1200);
    z.attenCb = std::clamp(add(gen::InitialAttenuation), 0, 1440);
    z.pan = std::clamp(add(gen::Pan), -500, 500) / 500.0;
    if (!ig.set[gen::Pan] && !pg.set[gen::Pan])
        z.pan = (s.sampleType & 4u) != 0 ? -1.0 : ((s.sampleType & 2u) != 0 ? 1.0 : z.pan);
    z.exclusiveClass = ig.v[gen::ExclusiveClass];
    z.delayTc = add(gen::DelayVolEnv);
    z.attackTc = add(gen::AttackVolEnv);
    z.holdTc = add(gen::HoldVolEnv);
    z.decayTc = add(gen::DecayVolEnv);
    z.releaseTc = add(gen::ReleaseVolEnv);
    z.sustainCb = std::clamp(add(gen::SustainVolEnv), 0, 1440);
    z.filterFc = std::clamp(add(gen::FilterFc), 1500, 13500);
    z.ignored.insert(ig.ignored.begin(), ig.ignored.end());
    z.ignored.insert(pg.ignored.begin(), pg.ignored.end());
    if (ig.v[gen::KeynumToVolEnvHold] != 0 || ig.v[gen::KeynumToVolEnvDecay] != 0 ||
        pg.v[gen::KeynumToVolEnvHold] != 0 || pg.v[gen::KeynumToVolEnvDecay] != 0)
        z.ignored.insert("keynumTo*");
    if (ig.v[gen::Keynum] >= 0 || ig.v[gen::Velocity] >= 0) z.ignored.insert("fixed key/velocity");
    if (z.scaleTuning != 100) z.ignored.insert("scaleTuning");
    if (z.sampleMode == 3) z.ignored.insert("releaseLoop");
    if (z.delayTc > -12000 || z.holdTc > -12000) z.ignored.insert("delay / hold");
    return true;
}

std::string errorLine(const char* kind, const std::string& msg) {
    return std::string("error ") + kind + "\t" + escape(msg) + "\n";
}

} // namespace

int32_t inspectHeader(const char* pathUtf8, char* out, int32_t cap) {
    if (!pathUtf8) return writeOut(formatHeader({Sf2Error::Missing, {}}), out, cap);
    return writeOut(formatHeader(readSf2(pathUtf8)), out, cap);
}

int32_t inspectHeaderBytes(const uint8_t* data, size_t size, char* out, int32_t cap) {
    return writeOut(formatHeader(readSf2Bytes(data, size)), out, cap);
}

int32_t importPreset(
    const char* pathUtf8, int32_t bank, int32_t program, int32_t presetIndex, char* out, int32_t cap) {
    if (!pathUtf8) return writeOut(errorLine("missing", "missing file path"), out, cap);
    const auto r = readSf2(pathUtf8);
    if (r.error == Sf2Error::Missing) return writeOut(errorLine("missing", "file not found"), out, cap);
    if (r.error == Sf2Error::Unsupported)
        return writeOut(errorLine("unsupported", "SF3 (compressed samples) is not supported"), out, cap);
    if (r.error == Sf2Error::NotSf2) return writeOut(errorLine("invalid", "not an SF2 file"), out, cap);
    if (r.error == Sf2Error::Truncated) return writeOut(errorLine("invalid", "truncated"), out, cap);
    if (r.error != Sf2Error::None) return writeOut(errorLine("invalid", "inconsistent SF2 data"), out, cap);

    const auto& f = r.file;
    if (f.presets.size() < 2) return writeOut(errorLine("invalid", "the file has no presets"), out, cap);
    const size_t realCount = f.presets.size() - 1;

    int64_t pi = -1;
    if (presetIndex >= 0 && static_cast<size_t>(presetIndex) < realCount) {
        pi = presetIndex;
    } else if (bank < 0) {
        size_t best = 0;
        for (size_t i = 1; i < realCount; ++i)
            if (std::tie(f.presets[i].bank, f.presets[i].program) <
                std::tie(f.presets[best].bank, f.presets[best].program))
                best = i;
        pi = static_cast<int64_t>(best);
    } else {
        for (size_t i = 0; i < realCount; ++i)
            if (f.presets[i].bank == bank && f.presets[i].program == program) {
                pi = static_cast<int64_t>(i);
                break;
            }
    }
    if (pi < 0) {
        char buf[64];
        std::snprintf(buf, sizeof(buf), "no preset %03d:%03d", bank, program);
        return writeOut(errorLine("nopreset", buf), out, cap);
    }

    const auto& chosen = f.presets[static_cast<size_t>(pi)];
    const int32_t outBank = chosen.bank, outProgram = chosen.program;
    std::vector<FlatZone> zones;
    int32_t skipped = 0;

    Gens none;
    size_t pFirst = f.presets[static_cast<size_t>(pi)].bagIndex;
    const size_t pLast = f.presets[static_cast<size_t>(pi) + 1].bagIndex;
    Gens pGlobal = none;
    if (pLast > pFirst && !endsWith(f.presetBags, f.presetGens, pFirst, gen::Instrument))
        pGlobal = zoneGens(f.presetBags, f.presetGens, pFirst++, none);

    for (size_t pz = pFirst; pz < pLast; ++pz) {
        if (!endsWith(f.presetBags, f.presetGens, pz, gen::Instrument)) continue;
        const Gens pg = zoneGens(f.presetBags, f.presetGens, pz, pGlobal);
        const int32_t pKey = pg.set[gen::KeyRange] ? pg.v[gen::KeyRange] : (127 << 8);
        const int32_t pVel = pg.set[gen::VelRange] ? pg.v[gen::VelRange] : (127 << 8);
        const int32_t ii = pg.v[gen::Instrument];
        if (ii < 0 || static_cast<size_t>(ii) + 1 >= f.instruments.size()) continue;
        size_t iFirst = f.instruments[static_cast<size_t>(ii)].bagIndex;
        const size_t iLast = f.instruments[static_cast<size_t>(ii) + 1].bagIndex;
        Gens iGlobal = Gens::defaults();
        if (iLast > iFirst && !endsWith(f.instBags, f.instGens, iFirst, gen::SampleID))
            iGlobal = zoneGens(f.instBags, f.instGens, iFirst++, Gens::defaults());
        for (size_t iz = iFirst; iz < iLast; ++iz) {
            if (!endsWith(f.instBags, f.instGens, iz, gen::SampleID)) continue;
            const Gens ig = zoneGens(f.instBags, f.instGens, iz, iGlobal);
            const int32_t kLo = std::max(pKey & 0xff, ig.v[gen::KeyRange] & 0xff);
            const int32_t kHi = std::min(std::min((pKey >> 8) & 0xff, (ig.v[gen::KeyRange] >> 8) & 0xff), 127);
            const int32_t vLo = std::max(pVel & 0xff, ig.v[gen::VelRange] & 0xff);
            const int32_t vHi = std::min(std::min((pVel >> 8) & 0xff, (ig.v[gen::VelRange] >> 8) & 0xff), 127);
            if (kLo > kHi || vLo > vHi) continue;
            FlatZone z;
            if (buildZone(f, ig, pg, ii, z)) {
                z.keyLo = kLo;
                z.keyHi = kHi;
                z.velLo = vLo;
                z.velHi = vHi;
                zones.push_back(std::move(z));
            } else {
                ++skipped;
            }
        }
    }

    std::map<std::tuple<int32_t, int64_t, int64_t>, int32_t> fileOf;
    std::vector<std::tuple<int32_t, int64_t, int64_t>> files;
    std::map<int32_t, int32_t> groupOf;
    std::vector<std::string> groups;
    std::map<std::string, int32_t> ignored;

    std::ostringstream oss;
    oss.imbue(std::locale::classic());
    oss << std::setprecision(15);
    oss << "meta " << outBank << '\t' << outProgram << '\t' << skipped << '\t' << (static_cast<int32_t>(zones.size()) + skipped) << '\t' << pi << '\n';

    std::ostringstream zoneLines;
    zoneLines.imbue(std::locale::classic());
    zoneLines << std::setprecision(15);

    for (const auto& z : zones) {
        const auto& s = f.samples[static_cast<size_t>(z.sample)];
        const int64_t pre = std::max<int64_t>(0, static_cast<int64_t>(s.start) - z.start);
        const int64_t post = std::max<int64_t>(0, z.end - static_cast<int64_t>(s.end));
        const auto fkey = std::make_tuple(z.sample, pre, post);
        auto fit = fileOf.find(fkey);
        int32_t fileIdx = 0;
        if (fit == fileOf.end()) {
            fileIdx = static_cast<int32_t>(files.size());
            fileOf[fkey] = fileIdx;
            files.push_back(fkey);
        } else {
            fileIdx = fit->second;
        }
        auto git = groupOf.find(z.instrument);
        int32_t groupIdx = 0;
        if (git == groupOf.end()) {
            groupIdx = static_cast<int32_t>(groups.size());
            groupOf[z.instrument] = groupIdx;
            groups.push_back(latin1ToUtf8(f.instruments[static_cast<size_t>(z.instrument)].name));
        } else {
            groupIdx = git->second;
        }
        const int64_t origin = static_cast<int64_t>(s.start) - pre;
        const int64_t length = static_cast<int64_t>(s.end) + post - origin;
        const bool loop = z.sampleMode == 1 || z.sampleMode == 3;
        const int64_t start = std::clamp<int64_t>(z.start - origin, 0, length);
        const int64_t end = std::clamp<int64_t>(z.end - origin, start, length);
        const int64_t loopStart = loop ? std::clamp<int64_t>(z.loopStart - origin, 0, length) : -1;
        const int64_t loopEnd = loop ? std::clamp<int64_t>(z.loopEnd - origin, 0, length) : -1;
        zoneLines << "zone " << fileIdx << '\t' << groupIdx << '\t' << std::clamp(z.rootKey, 0, 127) << '\t'
                  << z.keyLo << '\t' << z.keyHi << '\t' << z.velLo << '\t' << z.velHi << '\t'
                  << z.tuneCents << '\t' << (-z.attenCb * 0.04) << '\t' << z.pan << '\t'
                  << start << '\t' << (end >= length ? -1 : end) << '\t' << (loop ? 1 : 0) << '\t'
                  << loopStart << '\t' << loopEnd << '\t' << z.exclusiveClass << '\t' << z.exclusiveClass << '\n';
        for (const auto& fam : z.ignored) ignored[fam]++;
    }

    if (!zones.empty()) {
        size_t repIdx = 0;
        for (size_t i = 0; i < zones.size(); ++i) {
            if (zones[i].keyLo <= 60 && zones[i].keyHi >= 60 && zones[i].velLo <= 100 && zones[i].velHi >= 100) {
                repIdx = i;
                break;
            }
        }
        const auto& rep = zones[repIdx];
        const double attack = secondsFromTc(rep.attackTc);
        const double sustainCb = std::clamp(rep.sustainCb, 0, 1000);
        const double sustain = std::pow(10.0, -sustainCb / 200.0);
        const double decay = sustainCb <= 0 ? 0.0 : secondsFromTc(rep.decayTc) * (sustainCb / 1000.0) / (1.0 - sustain);
        const double release = secondsFromTc(rep.releaseTc);
        const double cutoff = rep.filterFc < 13500 ? 8.176 * std::pow(2.0, rep.filterFc / 1200.0) : -1.0;
        oss << "env " << attack << '\t' << decay << '\t' << sustain << '\t' << release << '\t' << cutoff << '\n';
        int32_t otherEnv = 0, otherFilter = 0;
        for (const auto& z : zones) {
            if (z.attackTc != rep.attackTc || z.decayTc != rep.decayTc || z.sustainCb != rep.sustainCb ||
                z.releaseTc != rep.releaseTc || z.delayTc != rep.delayTc || z.holdTc != rep.holdTc)
                ++otherEnv;
            if (z.filterFc != rep.filterFc) ++otherFilter;
        }
        if (otherEnv > 0) ignored["otherEnvelope"] = otherEnv;
        if (otherFilter > 0) ignored["otherFilter"] = otherFilter;
    }

    for (const auto& [fam, n] : ignored) oss << "ignored " << escape(fam) << '\t' << n << '\n';
    for (const auto& g : groups) oss << "group " << escape(g) << '\n';
    for (const auto& [sid, pre, post] : files) oss << "file " << sid << '\t' << pre << '\t' << post << '\n';
    oss << zoneLines.str();
    return writeOut(oss.str(), out, cap);
}

} // namespace nota::soundfont
