// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SF2 inheritance (SoundFont 2.04 § 9.4): an instrument zone's value comes from the zone,
// else the instrument's global zone, else the format default; the preset level then *adds*
// its zone (else global zone) value to most generators, and key / velocity ranges intersect.
// Generators that only make sense on samples (addresses, sample modes, exclusive class, root
// key, fixed key / velocity) are ignored at the preset level, as the format requires.

#include "instruments/soundfont/SoundFontRegions.h"

#include <algorithm>
#include <cmath>

namespace nota::soundfont {

namespace {

struct Gens {
    std::array<int32_t, gen::Count> v{};
    std::array<bool, gen::Count> set{};
    void apply(const Sf2Gen& g) {
        if (g.oper >= gen::Count) return;
        // Ranges (two bytes) and record indices are unsigned; the rest are signed amounts.
        const bool raw =
            g.oper == gen::KeyRange || g.oper == gen::VelRange || g.oper == gen::Instrument || g.oper == gen::SampleID;
        v[g.oper] = raw ? static_cast<int32_t>(g.amount) : static_cast<int32_t>(static_cast<int16_t>(g.amount));
        set[g.oper] = true;
    }
};

Gens defaults() {
    Gens d;
    for (auto t : {gen::DelayVolEnv, gen::AttackVolEnv, gen::HoldVolEnv, gen::DecayVolEnv, gen::ReleaseVolEnv})
        d.v[t] = -12000;
    d.v[gen::KeyRange] = d.v[gen::VelRange] = 127 << 8; // lo 0, hi 127
    d.v[gen::ScaleTuning] = 100;
    d.v[gen::OverridingRootKey] = d.v[gen::Keynum] = d.v[gen::Velocity] = -1;
    return d;
}

// Generators this instrument doesn't model (LFOs, mod envelope, filter, effects sends).
bool ignored(uint16_t g) {
    return (g >= 5 && g <= 16) || (g >= 18 && g <= 32);
}

int32_t lo(int32_t range) {
    return range & 0xff;
}
int32_t hi(int32_t range) {
    return (range >> 8) & 0xff;
}

// The zones [first, last) of header i.
template <class H> void zonesOf(const std::vector<H>& headers, size_t i, size_t& first, size_t& last) {
    first = headers[i].bagIndex;
    last = headers[i + 1].bagIndex;
}
Gens zoneGens(
    const std::vector<Sf2Bag>& bags, const std::vector<Sf2Gen>& gs, size_t z, const Gens& base, int32_t* ignoredCount) {
    Gens g = base;
    for (size_t k = bags[z].genIndex; k < bags[z + 1].genIndex && k < gs.size(); ++k) {
        if (ignoredCount && ignored(gs[k].oper)) ++*ignoredCount;
        g.apply(gs[k]);
    }
    return g;
}
bool endsWith(const std::vector<Sf2Bag>& bags, const std::vector<Sf2Gen>& gs, size_t z, uint16_t terminal) {
    const size_t a = bags[z].genIndex, b = bags[z + 1].genIndex;
    return b > a && b <= gs.size() && gs[b - 1].oper == terminal;
}

void addRegion(const Sf2File& f, const Gens& ig, const Gens& pg, int32_t keyLo, int32_t keyHi, int32_t velLo,
    int32_t velHi, PresetRegions& out) {
    const int32_t sid = ig.v[gen::SampleID];
    if (sid < 0 || static_cast<size_t>(sid) + 1 >= f.samples.size()) return;
    const Sf2SampleHeader& s = f.samples[static_cast<size_t>(sid)];
    if (s.sampleType & 0x8000u) return; // ROM sample: not in the file
    const int64_t frames = f.sampleFrames;
    auto add = [&](uint16_t g) { return ig.v[g] + (pg.set[g] ? pg.v[g] : 0); };

    Region r;
    r.keyLo = keyLo, r.keyHi = keyHi, r.velLo = velLo, r.velHi = velHi;
    r.sample = sid;
    r.start = static_cast<int64_t>(s.start) + ig.v[gen::StartAddrsOffset] + 32768LL * ig.v[gen::StartAddrsCoarseOffset];
    r.end = static_cast<int64_t>(s.end) + ig.v[gen::EndAddrsOffset] + 32768LL * ig.v[gen::EndAddrsCoarseOffset];
    r.loopStart = static_cast<int64_t>(s.loopStart) + ig.v[gen::StartloopAddrsOffset] +
                  32768LL * ig.v[gen::StartloopAddrsCoarseOffset];
    r.loopEnd =
        static_cast<int64_t>(s.loopEnd) + ig.v[gen::EndloopAddrsOffset] + 32768LL * ig.v[gen::EndloopAddrsCoarseOffset];
    r.start = std::clamp<int64_t>(r.start, 0, std::max<int64_t>(0, frames - 1));
    r.end = std::clamp<int64_t>(r.end, r.start, frames);
    if (r.end - r.start < 4) return; // nothing to play
    const int32_t mode = ig.v[gen::SampleModes] & 3;
    r.loopMode = (mode == 1 || mode == 3) ? mode : 0;
    if (r.loopMode != 0 && !(r.loopStart >= r.start && r.loopEnd <= r.end && r.loopEnd - r.loopStart >= 2))
        r.loopMode = 0; // many files carry junk loop points on unlooped samples

    r.rootKey = ig.v[gen::OverridingRootKey] >= 0 ? ig.v[gen::OverridingRootKey]
                                                  : (s.originalPitch <= 127 ? s.originalPitch : 60);
    r.fixedKey = ig.v[gen::Keynum];
    r.fixedVel = ig.v[gen::Velocity];
    // SF2 2.04 § 8.1.3 ranges; a malformed file can carry anything in these 16-bit fields.
    r.tuneCents = static_cast<float>(std::clamp(add(gen::CoarseTune), -120, 120) * 100 +
                                     std::clamp(add(gen::FineTune), -99, 99) + s.pitchCorrection);
    r.scaleTuning = static_cast<float>(std::clamp(add(gen::ScaleTuning), 0, 1200));
    r.attenCb = static_cast<float>(std::clamp(add(gen::InitialAttenuation), 0, 1440));
    r.pan = static_cast<float>(std::clamp(add(gen::Pan), -500, 500)) / 500.0f;
    // One side of a linked stereo pair with no pan of its own plays on its side (FR-010).
    if (!ig.set[gen::Pan] && !pg.set[gen::Pan]) {
        if (s.sampleType & 4u) r.pan = -1.0f; // leftSample
        else if (s.sampleType & 2u)
            r.pan = 1.0f; // rightSample
    }
    r.exclusiveClass = ig.v[gen::ExclusiveClass];
    r.sampleRate = s.sampleRate > 0 ? static_cast<float>(s.sampleRate) : 44100.0f;
    r.env.delayTc = add(gen::DelayVolEnv);
    r.env.attackTc = add(gen::AttackVolEnv);
    r.env.holdTc = add(gen::HoldVolEnv);
    r.env.decayTc = add(gen::DecayVolEnv);
    r.env.releaseTc = add(gen::ReleaseVolEnv);
    r.env.keyToHold = add(gen::KeynumToVolEnvHold);
    r.env.keyToDecay = add(gen::KeynumToVolEnvDecay);
    r.env.sustainCb = std::clamp(add(gen::SustainVolEnv), 0, 1440);
    out.regions.push_back(r);
}

void index(PresetRegions& p) {
    std::array<uint32_t, 128> count{};
    for (const auto& r : p.regions)
        for (int32_t k = r.keyLo; k <= r.keyHi; ++k) ++count[static_cast<size_t>(k)];
    p.keyStart[0] = 0;
    for (size_t k = 0; k < 128; ++k) p.keyStart[k + 1] = p.keyStart[k] + count[k];
    p.keyList.assign(p.keyStart[128], 0);
    std::array<uint32_t, 128> fill{};
    for (size_t i = 0; i < p.regions.size() && i <= 0xffff; ++i)
        for (int32_t k = p.regions[i].keyLo; k <= p.regions[i].keyHi; ++k) {
            const auto key = static_cast<size_t>(k);
            p.keyList[p.keyStart[key] + fill[key]++] = static_cast<uint16_t>(i);
        }
    p.representative = p.regions.front().env;
    for (const auto& r : p.regions)
        if (r.keyLo <= 60 && r.keyHi >= 60 && r.velLo <= 100 && r.velHi >= 100) {
            p.representative = r.env;
            break;
        }
}

} // namespace

double timecentsToSeconds(int32_t tc) {
    return std::pow(2.0, std::clamp(tc, -12000, 8000) / 1200.0);
}

double decayToSustainSeconds(const EnvSpec& e, int32_t key) {
    const double fall = std::clamp(e.sustainCb, 0, 1000) / 1000.0; // the share of 100 dB it falls
    return timecentsToSeconds(e.decayTc + e.keyToDecay * (60 - key)) * fall;
}

std::vector<PresetRegions> buildPresets(const Sf2File& f) {
    std::vector<PresetRegions> out;
    if (f.presets.size() < 2 || f.instruments.size() < 2) return out;
    const Gens none;
    for (size_t pi = 0; pi + 1 < f.presets.size(); ++pi) {
        PresetRegions pr;
        pr.name = f.presets[pi].name;
        pr.bank = f.presets[pi].bank;
        pr.program = f.presets[pi].program;
        size_t pFirst = 0, pLast = 0;
        zonesOf(f.presets, pi, pFirst, pLast);
        Gens pGlobal = none;
        if (pLast > pFirst && !endsWith(f.presetBags, f.presetGens, pFirst, gen::Instrument))
            pGlobal = zoneGens(f.presetBags, f.presetGens, pFirst++, none, &pr.ignoredGenerators);
        for (size_t pz = pFirst; pz < pLast; ++pz) {
            if (!endsWith(f.presetBags, f.presetGens, pz, gen::Instrument)) continue;
            Gens pg = zoneGens(f.presetBags, f.presetGens, pz, pGlobal, &pr.ignoredGenerators);
            const int32_t pKey = pg.set[gen::KeyRange] ? pg.v[gen::KeyRange] : (127 << 8);
            const int32_t pVel = pg.set[gen::VelRange] ? pg.v[gen::VelRange] : (127 << 8);
            const int32_t inst = pg.v[gen::Instrument];
            if (inst < 0 || static_cast<size_t>(inst) >= f.instruments.size() - 1) continue; // not the terminal
            const auto ii = static_cast<size_t>(inst);
            size_t iFirst = 0, iLast = 0;
            zonesOf(f.instruments, ii, iFirst, iLast);
            Gens iGlobal = defaults();
            if (iLast > iFirst && !endsWith(f.instBags, f.instGens, iFirst, gen::SampleID))
                iGlobal = zoneGens(f.instBags, f.instGens, iFirst++, defaults(), &pr.ignoredGenerators);
            for (size_t iz = iFirst; iz < iLast; ++iz) {
                if (!endsWith(f.instBags, f.instGens, iz, gen::SampleID)) continue;
                const Gens ig = zoneGens(f.instBags, f.instGens, iz, iGlobal, &pr.ignoredGenerators);
                const int32_t kLo = std::max(lo(pKey), lo(ig.v[gen::KeyRange]));
                const int32_t kHi = std::min({hi(pKey), hi(ig.v[gen::KeyRange]), 127});
                const int32_t vLo = std::max(lo(pVel), lo(ig.v[gen::VelRange]));
                const int32_t vHi = std::min({hi(pVel), hi(ig.v[gen::VelRange]), 127});
                if (kLo > kHi || vLo > vHi) continue;
                addRegion(f, ig, pg, kLo, kHi, vLo, vHi, pr);
            }
        }
        if (pr.regions.empty()) continue;
        index(pr);
        out.push_back(std::move(pr));
    }
    std::stable_sort(out.begin(), out.end(), [](const PresetRegions& a, const PresetRegions& b) {
        return a.bank != b.bank ? a.bank < b.bank : a.program < b.program;
    });
    return out;
}

} // namespace nota::soundfont
