// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Sf2TestFiles — writes small SoundFont 2 files for Nota Mosaic's SF2 tests
// (specs/134, 138), so no binary fixture is checked in. A file holds one looped sine sample
// (1 kHz at the root key, 44.1 kHz, 16-bit) and the presets the test asks for; the broken
// variants are built from a valid file. Test targets only.

#pragma once

#include <nota/math/Constants.h>

#include <cmath>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <string>
#include <utility>
#include <vector>

namespace nota::test::sf2 {

inline constexpr int32_t kUnset = INT32_MIN; // a generator left out of the zone

// One instrument zone. Tuning and loop offsets are written only when not 0; pan only when hasPan.
struct Zone {
    int32_t keyLo = 0, keyHi = 127, velLo = 0, velHi = 127;
    int32_t loopMode = 1;
    int32_t releaseTc = -3986; // ≈ 0.1 s
    int32_t attenuationCb = 0;
    int32_t pan = 0; // −500 … +500
    int32_t exclusiveClass = 0;
    int32_t rootKey = -1; // overridingRootKey; −1 = the sample header's (83)
    int32_t sampleId = 0; // 1 = the right side of the stereo pair (build(…, stereo = true))
    int32_t coarseTune = 0, fineTune = 0;
    int32_t loopStartOffset = 0, loopEndOffset = 0, loopStartCoarse = 0;
    int32_t decayTc = kUnset, sustainCb = kUnset; // written only when set
    bool hasPan = true;
};

struct Preset {
    std::string name = "Sine";
    int32_t bank = 0, program = 0;
    std::vector<Zone> zones{Zone{}};
    std::vector<std::pair<uint16_t, int32_t>> gens; // preset-level generators, added to the zone's
    int32_t instrument = -1;                        // the instrument record it names; −1 = its own
};

// The sample: 1 kHz at 44.1 kHz is 44.1 samples a cycle; 441 samples hold exactly 10 cycles,
// so a loop of whole multiples of 441 is seamless.
inline constexpr int32_t kRate = 44100;
inline constexpr int32_t kFrames = 44100;
inline constexpr int32_t kLoopStart = 441 * 10, kLoopEnd = 441 * 90;
inline constexpr int32_t kRootKey = 83; // the key that plays the sample at its recorded pitch

namespace detail {
inline void u16(std::vector<uint8_t>& b, uint32_t v) {
    b.push_back(static_cast<uint8_t>(v));
    b.push_back(static_cast<uint8_t>(v >> 8));
}
inline void u32(std::vector<uint8_t>& b, uint32_t v) {
    u16(b, v & 0xffffu);
    u16(b, v >> 16);
}
inline void name20(std::vector<uint8_t>& b, const std::string& s) {
    for (size_t i = 0; i < 20; ++i) b.push_back(i < s.size() ? static_cast<uint8_t>(s[i]) : 0);
}
inline std::vector<uint8_t> chunk(const char* id, const std::vector<uint8_t>& data) {
    std::vector<uint8_t> b(id, id + 4);
    u32(b, static_cast<uint32_t>(data.size()));
    b.insert(b.end(), data.begin(), data.end());
    if (data.size() & 1u) b.push_back(0);
    return b;
}
inline std::vector<uint8_t> list(const char* type, const std::vector<std::vector<uint8_t>>& chunks) {
    std::vector<uint8_t> d(type, type + 4);
    for (const auto& c : chunks) d.insert(d.end(), c.begin(), c.end());
    return chunk("LIST", d);
}
inline void gen(std::vector<uint8_t>& b, uint16_t oper, int32_t amount) {
    u16(b, oper);
    u16(b, static_cast<uint16_t>(amount));
}
} // namespace detail

// A valid SF2 file's bytes. versionMajor 3 makes an "SF3" (refused as unsupported).
// stereo: two sample headers over the same data, linked as a left / right pair.
// padInstruments: that many empty instrument records after the real ones (huge indices).
inline std::vector<uint8_t> build(
    const std::vector<Preset>& presets, int32_t versionMajor = 2, bool stereo = false, int32_t padInstruments = 0) {
    using namespace detail;
    std::vector<uint8_t> ifil, inam(std::begin("Nota test"), std::end("Nota test"));
    u16(ifil, static_cast<uint32_t>(versionMajor));
    u16(ifil, 1);

    std::vector<uint8_t> smpl;
    for (int32_t i = 0; i < kFrames + 46; ++i) {
        const double s = i < kFrames ? std::sin(2.0 * nota::math::pi<double> * 1000.0 * i / kRate) : 0.0;
        u16(smpl, static_cast<uint16_t>(static_cast<int16_t>(std::lround(s * 16000.0))));
    }

    // One instrument per preset, so each preset's zones stay its own.
    std::vector<uint8_t> phdr, pbag, pmod, pgen, inst, ibag, imod, igen, shdr;
    uint32_t pBags = 0, pGens = 0, iBags = 0, iGens = 0;
    for (size_t p = 0; p < presets.size(); ++p) {
        name20(phdr, presets[p].name);
        u16(phdr, static_cast<uint32_t>(presets[p].program));
        u16(phdr, static_cast<uint32_t>(presets[p].bank));
        u16(phdr, pBags);
        u32(phdr, 0), u32(phdr, 0), u32(phdr, 0);
        u16(pbag, pGens), u16(pbag, 0);
        for (const auto& [oper, amount] : presets[p].gens) gen(pgen, oper, amount), ++pGens;
        gen(pgen, 41, presets[p].instrument >= 0 ? presets[p].instrument : static_cast<int32_t>(p)); // instrument
        ++pBags, ++pGens;

        name20(inst, presets[p].name);
        u16(inst, iBags);
        for (const Zone& z : presets[p].zones) {
            u16(ibag, iGens), u16(ibag, 0);
            const uint32_t before = static_cast<uint32_t>(igen.size());
            gen(igen, 43, z.keyLo | (z.keyHi << 8));
            gen(igen, 44, z.velLo | (z.velHi << 8));
            if (z.loopStartOffset != 0) gen(igen, 2, z.loopStartOffset);
            if (z.loopEndOffset != 0) gen(igen, 3, z.loopEndOffset);
            if (z.loopStartCoarse != 0) gen(igen, 45, z.loopStartCoarse);
            if (z.hasPan) gen(igen, 17, z.pan);
            if (z.coarseTune != 0) gen(igen, 51, z.coarseTune);
            if (z.fineTune != 0) gen(igen, 52, z.fineTune);
            if (z.decayTc != kUnset) gen(igen, 36, z.decayTc);
            if (z.sustainCb != kUnset) gen(igen, 37, z.sustainCb);
            gen(igen, 38, z.releaseTc);
            gen(igen, 48, z.attenuationCb);
            gen(igen, 54, z.loopMode);
            gen(igen, 57, z.exclusiveClass);
            if (z.rootKey >= 0) gen(igen, 58, z.rootKey);
            gen(igen, 53, z.sampleId); // sampleID: last
            iGens += (static_cast<uint32_t>(igen.size()) - before) / 4u;
            ++iBags;
        }
    }
    name20(phdr, "EOP");
    u16(phdr, 0), u16(phdr, 0), u16(phdr, pBags);
    u32(phdr, 0), u32(phdr, 0), u32(phdr, 0);
    u16(pbag, pGens), u16(pbag, 0);
    gen(pgen, 0, 0);
    for (int32_t i = 0; i < padInstruments; ++i) name20(inst, "Pad"), u16(inst, iBags);
    name20(inst, "EOI");
    u16(inst, iBags);
    u16(ibag, iGens), u16(ibag, 0);
    gen(igen, 0, 0);
    pmod.assign(10, 0), imod.assign(10, 0);

    auto sample = [&](const char* name, uint32_t link, uint32_t type) {
        name20(shdr, name);
        u32(shdr, 0), u32(shdr, kFrames), u32(shdr, kLoopStart), u32(shdr, kLoopEnd), u32(shdr, kRate);
        shdr.push_back(static_cast<uint8_t>(kRootKey));
        shdr.push_back(0); // no pitch correction: key 83 plays the sample at its own speed (1 kHz)
        u16(shdr, link), u16(shdr, type);
    };
    if (stereo) sample("Sine L", 1, 4), sample("Sine R", 0, 2); // leftSample, rightSample
    else
        sample("Sine", 0, 1); // monoSample
    name20(shdr, "EOS");
    for (int i = 0; i < 26; ++i) shdr.push_back(0);

    std::vector<uint8_t> body(std::begin("sfbk"), std::begin("sfbk") + 4);
    for (const auto& l : {list("INFO", {chunk("ifil", ifil), chunk("INAM", inam)}), list("sdta", {chunk("smpl", smpl)}),
             list("pdta", {chunk("phdr", phdr), chunk("pbag", pbag), chunk("pmod", pmod), chunk("pgen", pgen),
                              chunk("inst", inst), chunk("ibag", ibag), chunk("imod", imod), chunk("igen", igen),
                              chunk("shdr", shdr)})})
        body.insert(body.end(), l.begin(), l.end());
    return chunk("RIFF", body);
}

inline std::vector<uint8_t> single() {
    return build({Preset{}});
}
inline std::vector<uint8_t> threePresets() {
    return build({{"Zero", 0, 0, {Zone{}}}, {"One", 0, 1, {Zone{}}}, {"Drums", 128, 0, {Zone{}}}});
}

// Broken variants.
inline std::vector<uint8_t> wrongMagic() {
    auto b = single();
    std::memcpy(b.data() + 8, "WAVE", 4);
    return b;
}
inline std::vector<uint8_t> truncated() {
    auto b = single();
    b.resize(b.size() / 2); // cuts the file in the middle of smpl
    return b;
}
inline std::vector<uint8_t> sf3() {
    return build({Preset{}}, 3);
}

// Writes `bytes` under the system temp folder and returns the UTF-8 path.
inline std::string write(const std::string& name, const std::vector<uint8_t>& bytes) {
    const auto dir = std::filesystem::temp_directory_path() / "nota-sf2-tests";
    std::filesystem::create_directories(dir);
    const auto p = dir / name;
    std::ofstream(p, std::ios::binary)
        .write(reinterpret_cast<const char*>(bytes.data()), static_cast<std::streamsize>(bytes.size()));
    const auto u8 = p.u8string();
    return std::string(u8.begin(), u8.end());
}

} // namespace nota::test::sf2
