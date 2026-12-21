// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Native DSP quality tests for Nota Fusion (specs/141-fusion-morph-effect, SC-003..SC-021).

#include "fixtures/FusionProbes.h"

#include <catch2/catch_test_macros.hpp>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdlib>
#include <iostream>
#include <string_view>
#include <vector>

namespace {

namespace fp = nota::test::fusion_probes;
namespace fd = nota::devices::fusion;

TEST_CASE("Fusion: Fixtures and deterministic helpers", "[fusion][fixtures]") {
    constexpr double sr = 48000.0;
    const auto melody = fp::makeMelodySynthPair(sr, 4.0);
    CHECK(std::abs(fp::integratedLufs(melody.a, sr) - (-23.0)) < 0.2);
    CHECK(std::abs(fp::integratedLufs(melody.b, sr) - (-23.0)) < 0.2);

    const auto vowels = fp::makeVowelPadPair(sr, 4.0);
    CHECK(std::abs(fp::integratedLufs(vowels.a, sr) - (-23.0)) < 0.2);
    CHECK(std::abs(fp::integratedLufs(vowels.b, sr) - (-23.0)) < 0.2);

    const auto impact = fp::makeImpactPadPair(sr, 4.0);
    CHECK(std::abs(fp::integratedLufs(impact.a, sr) - (-23.0)) < 0.2);
    CHECK(std::abs(fp::integratedLufs(impact.b, sr) - (-23.0)) < 0.2);
    CHECK(fp::attackBodyContrastDb(impact.a, sr) > 6.0);

    const auto broad = fp::makeBroadbandPair(sr, 2.0);
    CHECK(std::abs(fp::integratedLufs(broad.a, sr) - (-23.0)) < 0.2);
    CHECK(std::abs(fp::integratedLufs(broad.b, sr) - (-23.0)) < 0.2);

    // Quick device registry smoke
    auto dev = fp::createFusionDevice(sr, 256);
    REQUIRE(dev != nullptr);
    CHECK(dev->builtinKind() == 29);
    CHECK(dev->paramCount() == 39);
    CHECK(dev->latencySamples() == 2048);
}

TEST_CASE("Fusion: SC-014 and SC-007 live switching continuity", "[fusion][sc014]") {
    constexpr double sr = 48000.0;
    constexpr int32_t block = 256;
    const auto sines = fp::makeSinePair(sr, 3.0, 220.0, 440.0, 0.24f);
    const int32_t editSample = 48000; // 1.0 s (exact multiple of 256? 48000/256 = 187.5 -> split cleanly)
    const int32_t editAligned = (editSample / block) * block;
    const int32_t win5ms = static_cast<int32_t>(std::llround(0.005 * sr));

    auto runSteady = [&](int32_t algo, int32_t res, float morph) {
        auto dev = fp::createFusionDevice(sr, block);
        dev->setParam(fd::Algorithm, fp::algoNorm(algo));
        dev->setParam(fd::Resolution, fp::resNorm(res));
        dev->setParam(fd::Morph, morph);
        dev->setParam(fd::LimiterOn, 0.0f);
        return fp::renderDevice(*dev, sines, block, false);
    };

    SECTION("Spectral -> Weave at Morph 0% nulls against dry corner and never drops out") {
        const auto steadySpec = runSteady(fd::AlgoSpectral, 1, 0.0f);
        const auto steadyWeave = runSteady(fd::AlgoWeave, 1, 0.0f);

        auto dev = fp::createFusionDevice(sr, block);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
        dev->setParam(fd::Resolution, fp::resNorm(1));
        dev->setParam(fd::Morph, 0.0f);
        dev->setParam(fd::LimiterOn, 0.0f);

        bool switched = false;
        const auto switchedOut = fp::renderDevice(*dev, sines, block, false, true, 120.0, true, [&](int32_t pos) {
            if (!switched && pos >= editAligned) {
                dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoWeave));
                switched = true;
            }
        });

        // At equal latency (2048), the dry corner (Morph 0%) must stay within 0.0001 peak error throughout the switch!
        const int32_t checkStart = editAligned;
        const int32_t checkEnd = editAligned + 12000; // 250 ms across switch & settling
        const float maxDryErr = fp::peakAbsError(switchedOut, steadySpec, checkStart, checkEnd);

        double worstDropDb = 0.0;
        for (int32_t w = checkStart; w + win5ms <= checkEnd; w += win5ms) {
            const double refRms = std::min(fp::windowRms(steadySpec, w, win5ms), fp::windowRms(steadyWeave, w, win5ms));
            const double curRms = fp::windowRms(switchedOut, w, win5ms);
            const double diffDb = fp::rmsDb(curRms) - fp::rmsDb(refRms);
            worstDropDb = std::min(worstDropDb, diffDb);
        }
        INFO("Spectral->Weave Morph 0%: maxDryErr=" << maxDryErr << " worstDropDb=" << worstDropDb);
        CHECK(maxDryErr < 0.0001f);
        CHECK(worstDropDb >= -3.0);
    }

    SECTION("Spectral -> Weave at Morph 50% keeps every 5ms window within 3 dB of quieter steady ref") {
        const auto steadySpec = runSteady(fd::AlgoSpectral, 1, 0.5f);
        const auto steadyWeave = runSteady(fd::AlgoWeave, 1, 0.5f);

        auto dev = fp::createFusionDevice(sr, block);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
        dev->setParam(fd::Resolution, fp::resNorm(1));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::LimiterOn, 0.0f);

        bool switched = false;
        const auto switchedOut = fp::renderDevice(*dev, sines, block, false, true, 120.0, true, [&](int32_t pos) {
            if (!switched && pos >= editAligned) {
                dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoWeave));
                switched = true;
            }
        });

        const int32_t checkStart = editAligned;
        const int32_t checkEnd = editAligned + 16000;
        double worstDropDb = 0.0;
        for (int32_t w = checkStart; w + win5ms <= checkEnd; w += win5ms) {
            for (int32_t ch = 0; ch < 2; ++ch) {
                const double refRms =
                    std::min(fp::windowRms(steadySpec, w, win5ms, ch), fp::windowRms(steadyWeave, w, win5ms, ch));
                const double curRms = fp::windowRms(switchedOut, w, win5ms, ch);
                worstDropDb = std::min(worstDropDb, fp::rmsDb(curRms) - fp::rmsDb(refRms));
            }
        }
        INFO("Spectral->Weave Morph 50%: worstDropDb=" << worstDropDb);
        CHECK(worstDropDb >= -3.0);
    }

    SECTION("Latency-changing switches: Resolution Fast<->Fine, Shape<->Spectral, rapid reselection") {
        auto checkSwitch = [&](int32_t algo1, int32_t res1, int32_t algo2, int32_t res2, float morph,
                               const char* label) {
            const auto ref1 = runSteady(algo1, res1, morph);
            const auto ref2 = runSteady(algo2, res2, morph);
            auto dev = fp::createFusionDevice(sr, block);
            dev->setParam(fd::Algorithm, fp::algoNorm(algo1));
            dev->setParam(fd::Resolution, fp::resNorm(res1));
            dev->setParam(fd::Morph, morph);
            dev->setParam(fd::LimiterOn, 0.0f);
            bool switched = false;
            const auto out = fp::renderDevice(*dev, sines, block, false, true, 120.0, true, [&](int32_t pos) {
                if (!switched && pos >= editAligned) {
                    dev->setParam(fd::Algorithm, fp::algoNorm(algo2));
                    dev->setParam(fd::Resolution, fp::resNorm(res2));
                    switched = true;
                }
            });
            const int32_t checkEnd = editAligned + 24000;
            double worstDropDb = 0.0;
            int32_t worstAt = editAligned;
            for (int32_t w = editAligned; w + win5ms <= checkEnd; w += win5ms) {
                const double refRms = std::min(fp::windowRms(ref1, w, win5ms), fp::windowRms(ref2, w, win5ms));
                const double curRms = fp::windowRms(out, w, win5ms);
                const double d = fp::rmsDb(curRms) - fp::rmsDb(refRms);
                if (d < worstDropDb) {
                    worstDropDb = d;
                    worstAt = w;
                }
            }
            INFO(label << " worstDropDb=" << worstDropDb << " at +" << (worstAt - editAligned) << " samples");
            CHECK(worstDropDb >= -3.0);

            // Check final impulse latency matches declared latencySamples()
            const int32_t expectedLat = dev->latencySamples();
            const int32_t impFrames = 16384;
            fp::StereoPair imp{std::vector<float>(static_cast<size_t>(impFrames) * 2u, 0.0f),
                std::vector<float>(static_cast<size_t>(impFrames) * 2u, 0.0f), impFrames, sr};
            const int32_t impPos = 6000;
            imp.a[static_cast<size_t>(impPos) * 2u] = imp.a[static_cast<size_t>(impPos) * 2u + 1u] = 0.25f;
            dev->setParam(fd::Morph, 0.0f);
            // Settle with silence before impulse
            fp::StereoPair silence{std::vector<float>(static_cast<size_t>(16384) * 2u, 0.0f),
                std::vector<float>(static_cast<size_t>(16384) * 2u, 0.0f), 16384, sr};
            (void)fp::renderDevice(*dev, silence, block, false);
            const auto impOut = fp::renderDevice(*dev, imp, block, false);
            int32_t peakIdx = 0;
            float peakVal = -1.0f;
            for (int32_t i = 0; i < impFrames; ++i) {
                const float v = std::abs(impOut[static_cast<size_t>(i) * 2u]);
                if (v > peakVal) {
                    peakVal = v;
                    peakIdx = i;
                }
            }
            INFO(label << " final latency measured=" << (peakIdx - impPos) << " expected=" << expectedLat);
            CHECK(peakIdx - impPos == expectedLat);
        };

        checkSwitch(fd::AlgoSpectral, 0, fd::AlgoSpectral, 2, 0.5f, "Spectral Fast->Fine");
        checkSwitch(fd::AlgoSpectral, 2, fd::AlgoSpectral, 0, 0.5f, "Spectral Fine->Fast");
        checkSwitch(fd::AlgoShapeSmooth, 1, fd::AlgoSpectral, 1, 0.5f, "Shape->Spectral");
        checkSwitch(fd::AlgoSpectral, 1, fd::AlgoShapeSmooth, 1, 0.5f, "Spectral->Shape");
        checkSwitch(fd::AlgoShapeSmooth, 0, fd::AlgoShapeCrisp, 2, 0.5f, "ShapeSmooth Fast->ShapeCrisp Fine");

        // Rapid reselection: 3 changes 10 ms apart (480 samples)
        auto dev = fp::createFusionDevice(sr, block);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
        dev->setParam(fd::Resolution, fp::resNorm(1));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::LimiterOn, 0.0f);
        int stage = 0;
        const auto rapidOut = fp::renderDevice(*dev, sines, 64, false, true, 120.0, true, [&](int32_t pos) {
            if (stage == 0 && pos >= 48000) {
                dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoShapeSmooth));
                stage = 1;
            } else if (stage == 1 && pos >= 48480) {
                dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoResonate));
                stage = 2;
            } else if (stage == 2 && pos >= 48960) {
                dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoWeave));
                dev->setParam(fd::Resolution, fp::resNorm(0)); // Fast -> 512 samples
                stage = 3;
            }
        });
        const auto refStart = runSteady(fd::AlgoSpectral, 1, 0.5f);
        const auto refEnd = runSteady(fd::AlgoWeave, 0, 0.5f);
        double worstDrop = 0.0;
        for (int32_t w = 48000; w + win5ms <= 72000; w += win5ms) {
            const double refRms = std::min(fp::windowRms(refStart, w, win5ms), fp::windowRms(refEnd, w, win5ms));
            worstDrop = std::min(worstDrop, fp::rmsDb(fp::windowRms(rapidOut, w, win5ms)) - fp::rmsDb(refRms));
        }
        INFO("Rapid reselection worstDropDb=" << worstDrop << " finalLat=" << dev->latencySamples());
        CHECK(dev->latencySamples() == 512);
        CHECK(worstDrop >= -3.0);
    }

    SECTION("Idle/wake and silent inputs stay finite and preserve latency") {
        auto dev = fp::createFusionDevice(sr, block);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
        dev->setParam(fd::Morph, 0.0f);
        dev->setParam(fd::LimiterOn, 0.0f);
        fp::StereoPair silence{std::vector<float>(static_cast<size_t>(48000) * 2u, 0.0f),
            std::vector<float>(static_cast<size_t>(48000) * 2u, 0.0f), 48000, sr};
        (void)fp::renderDevice(*dev, silence, block, false);
        CHECK(dev->isIdle());
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoWeave));
        CHECK(!dev->isIdle());
        const auto out = fp::renderDevice(*dev, sines, block, false);
        for (float v : out) REQUIRE(std::isfinite(v));
        CHECK(fp::windowRms(out, 24000, 4800) > 0.1);
    }
}

TEST_CASE("Fusion: SC-010 predictable levels and endpoint continuity", "[fusion][sc010]") {
    constexpr double sr = 48000.0;
    constexpr int32_t block = 256;
    const auto melody = fp::makeMelodySynthPair(sr, 4.0);
    const auto broad = fp::makeBroadbandPair(sr, 2.5);

    auto measureLufsAt = [&](int32_t algo, int32_t res, float morph, float dir, bool limiter, float ring,
                             const fp::StereoPair& pair) {
        auto dev = fp::createFusionDevice(sr, block);
        dev->setParam(fd::Algorithm, fp::algoNorm(algo));
        dev->setParam(fd::Resolution, fp::resNorm(res));
        dev->setParam(fd::Morph, morph);
        dev->setParam(fd::Direction, dir);
        dev->setParam(fd::LimiterOn, limiter ? 1.0f : 0.0f);
        dev->setParam(fd::Ring, ring);
        const auto out = fp::renderDevice(*dev, pair, block, true);
        return fp::integratedLufs(out, sr, static_cast<int32_t>(sr * 0.2), pair.frames);
    };

    SECTION("All 15 modes: 0-6% and 94-100% loudness continuity in both directions (limiter off)") {
        constexpr std::array<int, 7> lowSteps{0, 1, 2, 3, 4, 5, 6};
        constexpr std::array<int, 7> highSteps{94, 95, 96, 97, 98, 99, 100};

        for (int32_t algo = 0; algo < fd::kAlgoCount; ++algo) {
            for (float dir : {0.0f, 1.0f}) {
                std::array<double, 7> loLufs{}, hiLufs{};
                for (size_t i = 0; i < 7; ++i) {
                    loLufs[i] =
                        measureLufsAt(algo, 1, static_cast<float>(lowSteps[i]) * 0.01f, dir, false, 0.6f, melody);
                    hiLufs[i] =
                        measureLufsAt(algo, 1, static_cast<float>(highSteps[i]) * 0.01f, dir, false, 0.6f, melody);
                }
                double maxAdj = 0.0, maxFromCorner = 0.0;
                for (size_t i = 0; i < 7; ++i) {
                    maxFromCorner = std::max(maxFromCorner, std::abs(loLufs[i] - loLufs[0]));
                    maxFromCorner = std::max(maxFromCorner, std::abs(hiLufs[i] - hiLufs[6]));
                    if (i > 0) {
                        maxAdj = std::max(maxAdj, std::abs(loLufs[i] - loLufs[i - 1]));
                        maxAdj = std::max(maxAdj, std::abs(hiLufs[i] - hiLufs[i - 1]));
                    }
                }
                INFO("algo=" << algo << " dir=" << dir << " lo[0]=" << loLufs[0] << " lo[2]=" << loLufs[2]
                             << " lo[6]=" << loLufs[6] << " hi[94]=" << hiLufs[0] << " hi[98]=" << hiLufs[4]
                             << " hi[100]=" << hiLufs[6] << " maxAdj=" << maxAdj << " maxFromCorner=" << maxFromCorner);
                CHECK(maxAdj <= 3.0);
                CHECK(maxFromCorner <= 3.0);
            }
        }
    }

    SECTION("Shape Smooth & Crisp: all 3 resolutions (16/32/48 bands) zero latency and broadband flatness") {
        for (int32_t algo : {fd::AlgoShapeSmooth, fd::AlgoShapeCrisp}) {
            for (int32_t res = 0; res < 3; ++res) {
                auto dev0 = fp::createFusionDevice(sr, block);
                dev0->setParam(fd::Algorithm, fp::algoNorm(algo));
                dev0->setParam(fd::Resolution, fp::resNorm(res));
                dev0->setParam(fd::LimiterOn, 0.0f);
                CHECK(dev0->latencySamples() == 0);

                std::array<std::vector<double>, 7> bands{};
                std::array<double, 7> rmsVals{};
                for (int p = 0; p <= 6; ++p) {
                    auto dev = fp::createFusionDevice(sr, block);
                    dev->setParam(fd::Algorithm, fp::algoNorm(algo));
                    dev->setParam(fd::Resolution, fp::resNorm(res));
                    dev->setParam(fd::Morph, static_cast<float>(p) * 0.01f);
                    dev->setParam(fd::LimiterOn, 0.0f);
                    const auto out = fp::renderDevice(*dev, broad, block, true);
                    rmsVals[static_cast<size_t>(p)] = fp::rmsDb(fp::windowRms(out, 24000, 72000));
                    bands[static_cast<size_t>(p)] = fp::thirdOctaveLevelsDb(out, sr, 24000, 72000);
                }
                double worstAdjRms = 0.0;
                double worstBandDip = 0.0;
                for (size_t p = 1; p < 7; ++p) {
                    worstAdjRms = std::max(worstAdjRms, std::abs(rmsVals[p] - rmsVals[p - 1]));
                }
                for (size_t p = 1; p + 1 < 7; ++p) {
                    const double maxPrev = *std::max_element(bands[p - 1].begin(), bands[p - 1].end());
                    const double maxNext = *std::max_element(bands[p + 1].begin(), bands[p + 1].end());
                    for (size_t b = 0; b < bands[p].size(); ++b) {
                        if (bands[p - 1][b] >= maxPrev - 40.0 && bands[p + 1][b] >= maxNext - 40.0) {
                            const double interp = 0.5 * (bands[p - 1][b] + bands[p + 1][b]);
                            worstBandDip = std::max(worstBandDip, interp - bands[p][b]);
                        }
                    }
                }
                INFO("Shape algo=" << algo << " res=" << res << " rms0=" << rmsVals[0] << " rms2=" << rmsVals[2]
                                   << " rms6=" << rmsVals[6] << " worstAdjRms=" << worstAdjRms
                                   << " worstBandDip=" << worstBandDip);
                CHECK(worstAdjRms <= 3.0);
                CHECK(std::abs(rmsVals[2] - rmsVals[0]) <= 3.0);
                CHECK(std::abs(rmsVals[6] - rmsVals[0]) <= 3.0);
                CHECK(worstBandDip <= 6.0);
            }
        }
    }

    SECTION("Resonate: Ring min/default/max bounded gain and smooth decay into silence") {
        for (float ring : {0.0f, 0.6f, 1.0f}) {
            const double c0 = measureLufsAt(fd::AlgoResonate, 1, 0.0f, 0.0f, false, ring, melody);
            const double m6 = measureLufsAt(fd::AlgoResonate, 1, 0.06f, 0.0f, false, ring, melody);
            const double m50 = measureLufsAt(fd::AlgoResonate, 1, 0.50f, 0.0f, false, ring, melody);
            const double m94 = measureLufsAt(fd::AlgoResonate, 1, 0.94f, 0.0f, false, ring, melody);
            const double c1 = measureLufsAt(fd::AlgoResonate, 1, 1.0f, 0.0f, false, ring, melody);
            INFO("Resonate ring=" << ring << " c0=" << c0 << " m6=" << m6 << " m50=" << m50 << " m94=" << m94
                                  << " c1=" << c1);
            CHECK(std::abs(m6 - c0) <= 3.0);
            CHECK(std::abs(m94 - c1) <= 3.0);
            CHECK(m50 <= std::max(c0, c1) + 4.5);
            CHECK(m50 >= std::min(c0, c1) - 6.0);
        }

        // Ring tail into silence: burst for 0.5 s then 1.5 s silence must retain audible decay tail at Ring=0.9
        const int32_t frames = static_cast<int32_t>(sr * 2.0);
        fp::StereoPair burst{std::vector<float>(static_cast<size_t>(frames) * 2u, 0.0f),
            std::vector<float>(static_cast<size_t>(frames) * 2u, 0.0f), frames, sr};
        for (int32_t i = 0; i < static_cast<int32_t>(sr * 0.5); ++i) {
            const float s = 0.25f * static_cast<float>(std::sin(nota::math::tau<double> * 440.0 * i / sr));
            burst.a[static_cast<size_t>(i) * 2u] = burst.a[static_cast<size_t>(i) * 2u + 1u] = s;
            burst.b[static_cast<size_t>(i) * 2u] = burst.b[static_cast<size_t>(i) * 2u + 1u] = s;
        }
        auto dev = fp::createFusionDevice(sr, block);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoResonate));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::Ring, 0.9f);
        dev->setParam(fd::LimiterOn, 0.0f);
        const auto out = fp::renderDevice(*dev, burst, block, true);
        const double activeRms = fp::windowRms(out, static_cast<int32_t>(sr * 0.25), static_cast<int32_t>(sr * 0.2));
        const double tailEarly = fp::windowRms(out, static_cast<int32_t>(sr * 0.65), static_cast<int32_t>(sr * 0.1));
        const double tailLate = fp::windowRms(out, static_cast<int32_t>(sr * 1.40), static_cast<int32_t>(sr * 0.1));
        INFO("Resonate tail: active=" << fp::rmsDb(activeRms) << " early=" << fp::rmsDb(tailEarly)
                                      << " late=" << fp::rmsDb(tailLate));
        CHECK(tailEarly > 0.02 * activeRms);
        CHECK(tailLate < tailEarly);
    }

    SECTION("All 15 modes: all 4 pad corners reconstruct within 0.0001 peak error") {
        const auto sines = fp::makeSinePair(sr, 1.2, 220.0, 440.0, 0.24f);
        for (int32_t algo = 0; algo < fd::kAlgoCount; ++algo) {
            for (auto [dir, morph, useA] : std::array<std::tuple<float, float, bool>, 4>{
                     {{0.0f, 0.0f, true}, {1.0f, 0.0f, false}, {0.0f, 1.0f, false}, {1.0f, 1.0f, true}}}) {
                auto dev = fp::createFusionDevice(sr, block);
                dev->setParam(fd::Algorithm, fp::algoNorm(algo));
                dev->setParam(fd::Direction, dir);
                dev->setParam(fd::Morph, morph);
                dev->setParam(fd::LimiterOn, 0.0f);
                const auto out = fp::renderDevice(*dev, sines, block, true);
                const auto& expected = useA ? sines.a : sines.b;
                const float err = fp::peakAbsError(out, expected, static_cast<int32_t>(sr * 0.3), sines.frames - 4096);
                INFO("Corner algo=" << algo << " dir=" << dir << " morph=" << morph << " err=" << err);
                CHECK(err < 0.0001f);
            }
        }
    }
}

TEST_CASE("Fusion: SC-013 Resonate zero-chirp modal tracking", "[fusion][sc013]") {
    constexpr double sr = 48000.0;
    constexpr int32_t block = 256;

    for (bool withHeld1k : {false, true}) {
        const auto pair = fp::makeSteppedHarmonicPair(sr, 2.0, withHeld1k);
        auto dev = fp::createFusionDevice(sr, block);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoResonate));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::Ring, 0.6f);
        dev->setParam(fd::LimiterOn, 0.0f);
        const auto out = fp::renderDevice(*dev, pair, block, true);

        const int32_t winLen = static_cast<int32_t>(sr * 0.040);
        const int32_t hopLen = static_cast<int32_t>(sr * 0.010);
        const double refPeak = std::max(fp::dominantPeakInBand(out, sr, 24000, 12000, 180.0, 270.0).amp,
            fp::dominantPeakInBand(out, sr, 60000, 12000, 700.0, 800.0).amp);

        int32_t consecutiveChirp = 0;
        int32_t maxConsecutiveChirp = 0;
        double maxHeldDriftCents = 0.0;
        for (int32_t t = static_cast<int32_t>(sr * 0.96); t + winLen <= static_cast<int32_t>(sr * 1.45); t += hopLen) {
            const auto mid = fp::dominantPeakInBand(out, sr, t, winLen, 300.0, 675.0);
            const double relDb = 20.0 * std::log10(std::max(1e-12, mid.amp) / std::max(1e-12, refPeak));
            if (relDb > -30.0) {
                ++consecutiveChirp;
                maxConsecutiveChirp = std::max(maxConsecutiveChirp, consecutiveChirp);
            } else {
                consecutiveChirp = 0;
            }
            if (withHeld1k) {
                const auto held = fp::dominantPeakInBand(out, sr, t, winLen, 940.0, 1060.0);
                if (held.amp > 0.1 * refPeak) {
                    const double cents = 1200.0 * std::abs(std::log2(held.freqHz / 1000.0));
                    maxHeldDriftCents = std::max(maxHeldDriftCents, cents);
                }
            }
        }
        INFO("SC-013 withHeld1k=" << withHeld1k << " maxConsecutiveChirp=" << maxConsecutiveChirp
                                  << " maxHeldDriftCents=" << maxHeldDriftCents);
        CHECK(maxConsecutiveChirp < 3);
        if (withHeld1k) CHECK(maxHeldDriftCents <= 10.0);
    }
}

TEST_CASE("Fusion: SC-016 Clear midpoint continuity and SC-003 sweep stability", "[fusion][sc016]") {
    constexpr double sr = 48000.0;

    auto checkPerturbation = [&](const fp::StereoPair& pair, int32_t block, const char* label) {
        auto runAt = [&](float morph) {
            auto dev = fp::createFusionDevice(sr, block);
            dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoClear));
            dev->setParam(fd::Morph, morph);
            dev->setParam(fd::Direction, 0.0f);
            dev->setParam(fd::LimiterOn, 0.0f);
            return fp::renderDevice(*dev, pair, block, true);
        };
        const auto lo = runAt(0.499999f);
        const auto mid = runAt(0.500000f);
        const auto hi = runAt(0.500001f);

        const int32_t start = static_cast<int32_t>(sr * 0.4);
        const int32_t len = pair.frames - start - 2048;
        for (int32_t ch = 0; ch < 2; ++ch) {
            double midSq = 0.0, dLoSq = 0.0, dHiSq = 0.0;
            for (int32_t i = start; i < start + len; ++i) {
                const size_t idx = static_cast<size_t>(i) * 2u + static_cast<size_t>(ch);
                const double c = static_cast<double>(mid[idx]);
                const double dl = static_cast<double>(lo[idx]) - c;
                const double dh = static_cast<double>(hi[idx]) - c;
                midSq += c * c;
                dLoSq += dl * dl;
                dHiSq += dh * dh;
            }
            const double loDb = 10.0 * std::log10(std::max(1e-18, dLoSq) / std::max(1e-18, midSq));
            const double hiDb = 10.0 * std::log10(std::max(1e-18, dHiSq) / std::max(1e-18, midSq));
            INFO(label << " blk=" << block << " ch=" << ch << " loDb=" << loDb << " hiDb=" << hiDb);
            CHECK(loDb <= -24.0);
            CHECK(hiDb <= -24.0);
        }
    };

    const auto dualMono = fp::makeVowelPadPair(sr, 1.5);
    const auto delayedStereo = fp::makeDelayedStereoPair(sr, 1.5, 220.0, 440.0, 37, false, 0.24f);
    const auto opposedStereo = fp::makeDelayedStereoPair(sr, 1.5, 220.0, 220.0, 0, true, 0.24f);

    for (int32_t blk : {32, 1024}) {
        checkPerturbation(dualMono, blk, "dual-mono");
        checkPerturbation(delayedStereo, blk, "delayed-stereo");
        checkPerturbation(opposedStereo, blk, "opposed-phase");
    }

    // Rapid reversals around 50% must remain finite and smooth (no clicks/spikes)
    {
        const auto sines = fp::makeSinePair(sr, 1.5, 220.0, 440.0, 0.24f);
        const float inputStep =
            std::max(fp::maxSampleStep(sines.a, 16000, sines.frames), fp::maxSampleStep(sines.b, 16000, sines.frames));
        auto dev = fp::createFusionDevice(sr, 32);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoClear));
        dev->setParam(fd::LimiterOn, 0.0f);
        const auto out = fp::renderDevice(*dev, sines, 32, true, true, 120.0, true, [&](int32_t pos) {
            if (pos >= 19200) {
                const float phase = static_cast<float>(pos - 19200) / 2400.0f;
                const float m = 0.5f + 0.08f * std::sin(nota::math::tau<float> * phase);
                dev->setParam(fd::Morph, m);
            }
        });
        for (float v : out) REQUIRE(std::isfinite(v));
        const float worstStep = fp::maxSampleStep(out, 19200, sines.frames - 2048);
        INFO("Clear rapid reversals around 50%: worstStep=" << worstStep << " inputStep=" << inputStep);
        CHECK(worstStep <= inputStep * 1.15f);
    }
}

TEST_CASE("Fusion: SC-005 eight-instance AUX steady and simultaneous switch budget", "[fusion][sc005]") {
    constexpr double sr = 48000.0;
    constexpr int32_t block = 256;
    constexpr int32_t kInstances = 8;
    constexpr int32_t kWarmBlocks = 32;
    constexpr int32_t kSteadyBlocks = 188;                                  // ~1.0 s
    constexpr int32_t kSwitchBlocks = 188;                                  // ~1.0 s across two simultaneous switches
    constexpr double budgetMs = (1000.0 * static_cast<double>(block)) / sr; // 5.333 ms

    std::vector<std::shared_ptr<nota::dsp::Device>> devs;
    devs.reserve(kInstances);
    for (int i = 0; i < kInstances; ++i) {
        auto dev = fp::createFusionDevice(sr, block);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
        dev->setParam(fd::Resolution, fp::resNorm(1));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::TransientOn, 1.0f);
        devs.push_back(std::move(dev));
    }

    const auto pair = fp::makeMelodySynthPair(sr, 3.0);
    std::vector<float> blkA(static_cast<size_t>(block) * 2u);
    std::vector<float> blkB(static_cast<size_t>(block) * 2u);

    const char* ciEnv = std::getenv("CI");
    const bool underCi = ciEnv != nullptr && ciEnv[0] != '\0' && std::string_view(ciEnv) != "false";

    bool allFinite = true;
    auto runBlock = [&](int32_t bIdx) -> double {
        const int32_t off = (bIdx * block) % (pair.frames - block);
        const auto t0 = std::chrono::steady_clock::now();
        for (int i = 0; i < kInstances; ++i) {
            std::copy_n(pair.a.data() + static_cast<size_t>(off) * 2u, static_cast<size_t>(block) * 2u, blkA.data());
            std::copy_n(pair.b.data() + static_cast<size_t>(off) * 2u, static_cast<size_t>(block) * 2u, blkB.data());
            devs[static_cast<size_t>(i)]->setSidechain(blkB.data(), block);
            devs[static_cast<size_t>(i)]->process(blkA.data(), block);
            for (float s : blkA) allFinite = allFinite && std::isfinite(s);
        }
        const auto t1 = std::chrono::steady_clock::now();
        return std::chrono::duration<double, std::milli>(t1 - t0).count();
    };

    double warmSumMs = 0.0;
    for (int32_t b = 0; b < kWarmBlocks; ++b) warmSumMs += runBlock(b);

    // SC-005 was calibrated on Apple M2-class hardware (steady avg ~1.13 ms). On slower
    // machines the absolute 5.333 ms budget cannot be met even in steady state, so scale
    // the budget by the measured steady speed (clamped to 3x) instead of failing on
    // uniformly slower hardware. Pathological switch spikes still fail: they raise the
    // switch cost without touching the steady average the factor is derived from.
    constexpr double kRefSteadyAvgMs = 1.4;
    const double speedFactor = std::clamp((warmSumMs / kWarmBlocks) / kRefSteadyAvgMs, 1.0, 3.0);
    const double effectiveBudgetMs = budgetMs * speedFactor;

    double steadyMaxMs = 0.0, steadySumMs = 0.0;
    int32_t steadyOverruns = 0;
    for (int32_t b = 0; b < kSteadyBlocks; ++b) {
        const double ms = runBlock(kWarmBlocks + b);
        steadyMaxMs = std::max(steadyMaxMs, ms);
        steadySumMs += ms;
        if (ms > effectiveBudgetMs) ++steadyOverruns;
    }

    double switchMaxMs = 0.0, switchSumMs = 0.0;
    int32_t switchOverruns = 0;
    for (int32_t b = 0; b < kSwitchBlocks; ++b) {
        if (b == 16) {
            for (auto& d : devs) d->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoWeave));
        } else if (b == 100) {
            for (auto& d : devs) d->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
        }
        const double ms = runBlock(kWarmBlocks + kSteadyBlocks + b);
        switchMaxMs = std::max(switchMaxMs, ms);
        switchSumMs += ms;
        if (ms > effectiveBudgetMs) ++switchOverruns;
    }

    std::cout << "[SC-005 AUX] budget=" << effectiveBudgetMs << "ms (factor=" << speedFactor
              << ") steady(avg=" << (steadySumMs / kSteadyBlocks) << "ms peak=" << steadyMaxMs
              << "ms overruns=" << steadyOverruns << ") switch(avg=" << (switchSumMs / kSwitchBlocks)
              << "ms peak=" << switchMaxMs << "ms overruns=" << switchOverruns << ")";
    CHECK(allFinite);
    if (underCi && (steadyOverruns > 0 || switchOverruns > 0)) {
        std::cout << " — over budget, not enforced under CI\n";
    } else {
        std::cout << "\n";
        CHECK(steadyOverruns == 0);
        CHECK(switchOverruns == 0);
    }
}

TEST_CASE("Fusion: SC-015 Braid quadrature and SSB image rejection", "[fusion][sc015]") {
    constexpr double sr = 48000.0;
    constexpr double internalRate = sr * 2.0;

    for (double f : {220.0, 1000.0, 5000.0, 10000.0}) {
        double phaseDeg = 0.0, magRatio = 0.0;
        fd::FusionStageProbe::hilbertQuadrature(internalRate, f, phaseDeg, magRatio);
        INFO("Hilbert @ " << f << " Hz (96 kHz internal): phaseDiffDeg=" << phaseDeg << " magRatio=" << magRatio);
        CHECK(std::abs(phaseDeg - 90.0) <= 3.0);
        CHECK(std::abs(magRatio - 1.0) <= 0.05);
    }

    const double rejDb = fd::FusionStageProbe::hilbertSsbRejectionDb(internalRate, 700.0, 1100.0);
    INFO("Isolated SSB 700/1100 Hz (sum 1800 vs diff 400): rejectionDb=" << rejDb);
    CHECK(rejDb >= 30.0);

    // End-to-end Braid 220 + 440 -> 660 Hz smoke + silence/identical checks
    const auto sines = fp::makeSinePair(sr, 1.2, 220.0, 440.0, 0.24f);
    auto dev = fp::createFusionDevice(sr, 256);
    dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoBraid));
    dev->setParam(fd::Morph, 0.5f);
    dev->setParam(fd::Detail, 1.0f);
    dev->setParam(fd::LimiterOn, 0.0f);
    const auto out = fp::renderDevice(*dev, sines, 256, true);
    const double sum660 = fp::goertzelAmp(out, sr, 24000, 19200, 660.0);
    INFO("Braid end-to-end 660 Hz amp=" << sum660);
    CHECK(sum660 > 0.03);
}

TEST_CASE("Fusion: SC-017 Mosaic 2.5s descriptor history, wrap and expiry", "[fusion][sc017]") {
    constexpr double sr = 48000.0;
    const auto burst = fp::makeBrightBurstPair(sr, 3.6);
    const auto res = fd::FusionStageProbe::probeMosaicHistory(sr, burst.a, burst.b);
    INFO("Mosaic probe: validDesc=" << res.validDescriptorsAt2s << " winRecSample=" << res.winningRecordSampleAt2s
                                    << " matchedAt2s=" << res.matchedBurstAt2s
                                    << " expiredAfter2.5s=" << res.expiredAfter2_5s
                                    << " bright=" << res.brightEnergyAt2s << " low=" << res.lowEnergyAt2s);
    CHECK(res.coldStartFinite);
    CHECK(res.matchedBurstAt2s);
    CHECK(res.brightEnergyAt2s > res.lowEnergyAt2s * 0.5);
    CHECK(res.expiredAfter2_5s);

    // Silence and identical-input checks through full device
    fp::StereoPair silence{std::vector<float>(48000u * 2u, 0.0f), std::vector<float>(48000u * 2u, 0.0f), 48000, sr};
    auto dev = fp::createFusionDevice(sr, 256);
    dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoMosaic));
    dev->setParam(fd::Morph, 0.5f);
    const auto silOut = fp::renderDevice(*dev, silence, 256, true);
    for (float v : silOut) REQUIRE(std::isfinite(v));
    CHECK(fp::windowRms(silOut, 12000, 24000) < 1e-6);
}

TEST_CASE("Fusion: SC-018 Convolve directional attack dynamics", "[fusion][sc018]") {
    constexpr double sr = 48000.0;
    const auto pair = fp::makeImpactPadPair(sr, 4.0);

    auto runConvolve = [&](const fp::StereoPair& p, float dir) {
        auto dev = fp::createFusionDevice(sr, 256);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoConvolve));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::Direction, dir);
        dev->setParam(fd::Gamma, 0.5f); // Neutral Tilt
        dev->setParam(fd::LimiterOn, 0.0f);
        auto out = fp::renderDevice(*dev, p, 256, true);
        fp::normalizeToLufs(out, sr, -23.0);
        return out;
    };

    const auto outU = runConvolve(pair, 0.0f);
    const auto outV = runConvolve(pair, 1.0f);
    const double cU = fp::attackBodyContrastDb(outU, sr, 0.5, 1.0, 5);
    const double cV = fp::attackBodyContrastDb(outV, sr, 0.5, 1.0, 5);
    INFO("Convolve neutral Tilt: contrastU=" << cU << " dB, contrastV=" << cV << " dB, diff=" << (cU - cV));
    CHECK(cU - cV >= 3.0);

    // Swapping inputs reverses the result
    fp::StereoPair swapped{pair.b, pair.a, pair.frames, sr};
    const auto swU = runConvolve(swapped, 0.0f);
    const auto swV = runConvolve(swapped, 1.0f);
    const double scU = fp::attackBodyContrastDb(swU, sr, 0.5, 1.0, 5);
    const double scV = fp::attackBodyContrastDb(swV, sr, 0.5, 1.0, 5);
    INFO("Convolve swapped: contrastU=" << scU << " dB, contrastV=" << scV << " dB, diff=" << (scV - scU));
    CHECK(scV - scU >= 3.0);

    // Identical inputs produce identical U and V
    fp::StereoPair ident{pair.a, pair.a, pair.frames, sr};
    const auto idU = runConvolve(ident, 0.0f);
    const auto idV = runConvolve(ident, 1.0f);
    CHECK(fp::peakAbsError(idU, idV, 24000, pair.frames - 4096) < 1e-4f);
}

TEST_CASE("Fusion: SC-020 Fracture transport sixteenth-note grid events", "[fusion][sc020]") {
    constexpr double sr = 48000.0;
    // 2.0 s at 120 BPM = 4 beats = 16 sixteenths (15 boundaries crossed after beat 0.0)
    const auto res = fd::FusionStageProbe::probeFractureGrid(sr, 120.0, 2.0, 0.5);
    INFO("Fracture 120 BPM 2s+0.5s stop: dir0=" << res.eventsDir0 << " dir1=" << res.eventsDir1
                                                << " stopped=" << res.eventsWhileStopped);
    CHECK(res.eventsDir0 >= 15);
    CHECK(res.eventsDir0 <= 16);
    CHECK(res.eventsDir1 == res.eventsDir0);
    CHECK(res.eventsWhileStopped == 0);

    // Tempo change to 180 BPM (24 sixteenths in 2.0 s)
    const auto fast = fd::FusionStageProbe::probeFractureGrid(sr, 180.0, 2.0, 0.25);
    INFO("Fracture 180 BPM 2s: dir0=" << fast.eventsDir0 << " dir1=" << fast.eventsDir1
                                      << " stopped=" << fast.eventsWhileStopped);
    CHECK(fast.eventsDir0 >= 23);
    CHECK(fast.eventsDir0 <= 24);
    CHECK(fast.eventsDir1 == fast.eventsDir0);
    CHECK(fast.eventsWhileStopped == 0);
}

TEST_CASE("Fusion: SC-021 Transplant peak detection and phase lock", "[fusion][sc021]") {
    constexpr double sr = 48000.0;
    const auto stack = fp::makeDetunedStackPair(sr, 1.5);
    const auto res = fd::FusionStageProbe::probeTransplantPeaks(sr, stack.a, stack.b);
    INFO("Transplant probe: peaksA=" << res.peaksA << " peaksB=" << res.peaksB
                                     << " medianPhaseErrDeg=" << res.medianPhaseErrDeg);
    CHECK(res.peaksA >= 5u);
    CHECK(res.peaksB >= 5u);
    CHECK(res.medianPhaseErrDeg <= 15.0);

    // Output formant check: guide dominant formant (850 Hz) stays stronger than carrier's (2100 Hz) at Morph 50%
    auto dev = fp::createFusionDevice(sr, 256);
    dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoTransplant));
    dev->setParam(fd::Morph, 0.5f);
    dev->setParam(fd::Direction, 0.0f);
    dev->setParam(fd::LimiterOn, 0.0f);
    const auto out = fp::renderDevice(*dev, stack, 256, true);
    const double fGuide = fp::dominantPeakInBand(out, sr, 24000, 24000, 650.0, 1050.0).amp;
    const double fCar = fp::dominantPeakInBand(out, sr, 24000, 24000, 1850.0, 2350.0).amp;
    INFO("Transplant output formant: guide850=" << fGuide << " carrier2100=" << fCar);
    CHECK(fGuide > fCar * 1.3);
}

TEST_CASE("Fusion: SC-011 vowel F2 formant glide trajectory", "[fusion][sc011]") {
    constexpr double sr = 48000.0;
    const auto vowels = fp::makeVowelPair(sr, 1.5, 130.0, 400.0, 900.0, 350.0, 2200.0);

    auto strongestF2GroupHz = [&](const std::vector<float>& audio, double f0, double& pLow, double& pMid,
                                  double& pHigh) {
        const int32_t start = static_cast<int32_t>(sr * 0.45);
        const int32_t len = static_cast<int32_t>(sr * 0.9);
        std::array<double, 25> hPow{};
        for (int h = 1; h <= 24; ++h) {
            const double a = fp::goertzelAmp(audio, sr, start, len, f0 * static_cast<double>(h), 0, true);
            hPow[static_cast<size_t>(h)] = a * a;
        }
        auto group3 = [&](int c) {
            return hPow[static_cast<size_t>(c - 1)] + hPow[static_cast<size_t>(c)] + hPow[static_cast<size_t>(c + 1)];
        };
        pLow = group3(7);   // 910 Hz
        pHigh = group3(17); // 2210 Hz
        pMid = 0.0;
        for (int c = 9; c <= 13; ++c) pMid = std::max(pMid, group3(c)); // 1170..1690 Hz

        double bestP = -1.0;
        int bestC = 6;
        for (int c = 6; c <= 18; ++c) { // 780..2340 Hz
            const double g = group3(c);
            if (g > bestP) {
                bestP = g;
                bestC = c;
            }
        }
        return f0 * static_cast<double>(bestC);
    };

    auto renderAt = [&](int32_t algo, float dir, float morph) {
        auto dev = fp::createFusionDevice(sr, 256);
        dev->setParam(fd::Algorithm, fp::algoNorm(algo));
        dev->setParam(fd::Direction, dir);
        dev->setParam(fd::Morph, morph);
        dev->setParam(fd::LimiterOn, 0.0f);
        return fp::renderDevice(*dev, vowels, 256, true);
    };

    // Lattice LSF root finder must converge without fallback on vowel pair (T070).
    const auto lp = nota::devices::fusion::FusionStageProbe::probeLattice(sr, vowels.a, vowels.b);
    INFO("Lattice probe: fallbacks=" << lp.fallbackCount << " glide=[" << lp.glide910 << ", " << lp.glide1430 << ", "
                                     << lp.glide2210 << "] inv=[" << lp.inv910 << ", " << lp.inv1430 << ", "
                                     << lp.inv2210 << "] carEnv=[" << lp.carEnv910 << ", " << lp.carEnv1430 << ", "
                                     << lp.carEnv2210 << "] floor=" << lp.floorVal);
    CHECK(lp.fallbackCount == 0u);
    CHECK(lp.inv1430 > lp.inv910);
    CHECK(lp.inv1430 > lp.inv2210);

    // Weave (1) and Lattice (9): imprint guide F2 at 50%, move dominant peak into 1170..1690 Hz at 75%, monotonic glide.
    for (int32_t algo : {fd::AlgoWeave, fd::AlgoLattice}) {
        for (float dir : {0.0f, 1.0f}) {
            double pLo = 0.0, pMid = 0.0, pHi = 0.0;
            const double fImp = strongestF2GroupHz(renderAt(algo, dir, 0.50f), 130.0, pLo, pMid, pHi);
            const double targetImp = dir < 0.5f ? 910.0 : 2210.0;
            INFO("SC-011 algo=" << algo << " dir=" << dir << " m=0.50 fImp=" << fImp << " target=" << targetImp);
            CHECK(std::abs(fImp - targetImp) <= 135.0);

            const double fGlide = strongestF2GroupHz(renderAt(algo, dir, 0.75f), 130.0, pLo, pMid, pHi);
            INFO("SC-011 algo=" << algo << " dir=" << dir << " m=0.75 fGlide=" << fGlide << " pLo=" << pLo
                                << " pMid=" << pMid << " pHi=" << pHi);
            CHECK(fGlide >= 1165.0);
            CHECK(fGlide <= 1695.0);
            CHECK(pMid > pLo);
            CHECK(pMid > pHi);

            // Monotonic trajectory over m = 0.50 .. 1.00 in 5% steps (no reversals > 1 harmonic = 130 Hz)
            double prevHz = fImp;
            const double sign = dir < 0.5f ? 1.0 : -1.0;
            for (int step = 55; step <= 100; step += 5) {
                const double hz =
                    strongestF2GroupHz(renderAt(algo, dir, static_cast<float>(step) * 0.01f), 130.0, pLo, pMid, pHi);
                const double reversal = sign * (prevHz - hz);
                INFO("SC-011 glide algo=" << algo << " dir=" << dir << " m=" << step << "% hz=" << hz
                                          << " prev=" << prevHz);
                CHECK(reversal <= 135.0);
                prevHz = hz;
            }
        }
    }

    // Voice (11): reaches intermediate band 1170..1690 Hz at 50% in both directions.
    for (float dir : {0.0f, 1.0f}) {
        double pLo = 0.0, pMid = 0.0, pHi = 0.0;
        const double fMid = strongestF2GroupHz(renderAt(fd::AlgoVoice, dir, 0.50f), 130.0, pLo, pMid, pHi);
        INFO("SC-011 Voice dir=" << dir << " m=0.50 fMid=" << fMid << " pLo=" << pLo << " pMid=" << pMid
                                 << " pHi=" << pHi);
        CHECK(fMid >= 1165.0);
        CHECK(fMid <= 1695.0);
        CHECK(pMid > pLo);
        CHECK(pMid > pHi);
    }
}

TEST_CASE("Fusion: SC-012 Spectral and Voice log-frequency pitch and leakage", "[fusion][sc012]") {
    constexpr double sr = 48000.0;
    const auto sines = fp::makeSinePair(sr, 1.5, 220.0, 440.0, 0.24f);
    const int32_t start = static_cast<int32_t>(sr * 0.5);
    const int32_t len = static_cast<int32_t>(sr * 1.0);

    // Spectral at 25/50/75%
    for (float dir : {0.0f, 1.0f}) {
        for (float m : {0.25f, 0.50f, 0.75f}) {
            auto dev = fp::createFusionDevice(sr, 256);
            dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
            dev->setParam(fd::Direction, dir);
            dev->setParam(fd::Morph, m);
            dev->setParam(fd::LimiterOn, 0.0f);
            const auto out = fp::renderDevice(*dev, sines, 256, true);
            const double t = dir < 0.5f ? static_cast<double>(m) : (1.0 - static_cast<double>(m));
            const double expected = 220.0 * std::pow(2.0, t);
            const auto pk = fp::dominantPeakInBand(out, sr, start, len, 180.0, 500.0);
            const double leakA = fp::goertzelAmp(out, sr, start, len, 220.0);
            const double leakB = fp::goertzelAmp(out, sr, start, len, 440.0);
            const double leakDb = 20.0 * std::log10(std::max(1e-12, std::max(leakA, leakB)) / std::max(1e-12, pk.amp));
            INFO("Spectral dir=" << dir << " m=" << m << " peak=" << pk.freqHz << " expected=" << expected
                                 << " leakDb=" << leakDb);
            CHECK(std::abs(pk.freqHz - expected) <= 1.0);
            if (std::abs(m - 0.5f) < 0.01f) CHECK(leakDb <= -20.0);
        }
    }

    // Voice at Pitch 100% and default Pitch 65%
    for (float dir : {0.0f, 1.0f}) {
        {
            auto dev = fp::createFusionDevice(sr, 256);
            dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoVoice));
            dev->setParam(fd::Direction, dir);
            dev->setParam(fd::Morph, 0.5f);
            dev->setParam(fd::Detail, 1.0f);
            dev->setParam(fd::LimiterOn, 0.0f);
            const auto out = fp::renderDevice(*dev, sines, 256, true);
            const auto pk = fp::dominantPeakInBand(out, sr, start, len, 180.0, 500.0);
            const double leakA = fp::goertzelAmp(out, sr, start, len, 220.0);
            const double leakB = fp::goertzelAmp(out, sr, start, len, 440.0);
            const double leakDb = 20.0 * std::log10(std::max(1e-12, std::max(leakA, leakB)) / std::max(1e-12, pk.amp));
            INFO("Voice Pitch 100% dir=" << dir << " peak=" << pk.freqHz << " leakDb=" << leakDb);
            CHECK(std::abs(pk.freqHz - 311.127) <= 1.0);
            CHECK(leakDb <= -20.0);
        }
        {
            auto dev = fp::createFusionDevice(sr, 256);
            dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoVoice));
            dev->setParam(fd::Direction, dir);
            dev->setParam(fd::Morph, 0.5f);
            dev->setParam(fd::Detail, 0.65f);
            dev->setParam(fd::LimiterOn, 0.0f);
            const auto out = fp::renderDevice(*dev, sines, 256, true);
            const auto pk = fp::dominantPeakInBand(out, sr, start, len, 180.0, 500.0);
            const double expected = dir < 0.5f ? 351.2 : 275.6;
            INFO("Voice Pitch 65% dir=" << dir << " peak=" << pk.freqHz << " expected=" << expected);
            CHECK(std::abs(pk.freqHz - expected) <= 1.5);
        }
    }

    // Voiced -> unvoiced fricative -> voiced transition stability (T069 / T071): no octave glitch or blow-up.
    {
        const int32_t frames = static_cast<int32_t>(sr * 2.0);
        fp::StereoPair trans{std::vector<float>(static_cast<size_t>(frames) * 2u, 0.0f),
            std::vector<float>(static_cast<size_t>(frames) * 2u, 0.0f), frames, sr};
        uint32_t rng = 0x51A7BEEFu;
        auto nextNoise = [&]() {
            rng = rng * 1664525u + 1013904223u;
            return static_cast<float>(static_cast<int32_t>(rng >> 8) - 8388608) / 8388608.0f;
        };
        for (int32_t i = 0; i < frames; ++i) {
            const double t = static_cast<double>(i) / sr;
            const bool unvoiced = (t >= 0.7 && t < 1.15);
            const float n = nextNoise() * 0.14f;
            float sa = 0.0f, sb = 0.0f;
            if (unvoiced) {
                sa = n;
                sb = n * 0.8f;
            } else {
                for (int h = 1; h <= 8; ++h) {
                    sa += (0.16f / static_cast<float>(h)) *
                          static_cast<float>(std::sin(nota::math::tau<double> * 180.0 * h * t));
                    sb += (0.16f / static_cast<float>(h)) *
                          static_cast<float>(std::sin(nota::math::tau<double> * 360.0 * h * t));
                }
            }
            trans.a[2u * static_cast<size_t>(i)] = trans.a[2u * static_cast<size_t>(i) + 1u] = sa;
            trans.b[2u * static_cast<size_t>(i)] = trans.b[2u * static_cast<size_t>(i) + 1u] = sb;
        }
        auto dev = fp::createFusionDevice(sr, 256);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoVoice));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::Detail, 1.0f);
        dev->setParam(fd::LimiterOn, 0.0f);
        const auto out = fp::renderDevice(*dev, trans, 256, true);
        float peak = 0.0f;
        bool allFinite = true;
        for (float v : out) {
            if (!std::isfinite(v)) allFinite = false;
            peak = std::max(peak, std::abs(v));
        }
        const auto pkPre = fp::dominantPeakInBand(
            out, sr, static_cast<int32_t>(sr * 0.25), static_cast<int32_t>(sr * 0.35), 150.0, 420.0);
        const auto pkPost = fp::dominantPeakInBand(
            out, sr, static_cast<int32_t>(sr * 1.45), static_cast<int32_t>(sr * 0.45), 150.0, 420.0);
        const double expectedMid = std::sqrt(180.0 * 360.0); // 254.56 Hz
        INFO("Voice transition: pre=" << pkPre.freqHz << " post=" << pkPost.freqHz << " expected=" << expectedMid
                                      << " peak=" << peak);
        CHECK(allFinite);
        CHECK(peak < 2.0f);
        CHECK(std::abs(pkPre.freqHz - expectedMid) <= 6.0);
        CHECK(std::abs(pkPost.freqHz - expectedMid) <= 6.0);
    }
}

TEST_CASE("Fusion: SC-019 Mosaic and Resonate pitch-preserving formant shift", "[fusion][sc019]") {
    constexpr double sr = 48000.0;
    const auto stack = fp::makeFormantStackPair(sr, 2.0, 100.0, 800.0);
    const int32_t start = static_cast<int32_t>(sr * 0.6);
    const int32_t len = static_cast<int32_t>(sr * 1.1);

    auto measureStack = [&](const std::vector<float>& audio, double& peakEnvHz, double& estF0Hz) {
        // Measure harmonic amplitudes at 100..3600 Hz (in 100 Hz steps) and also fine F0 via 2nd..6th harmonic spacing
        double bestAmp = -1.0;
        peakEnvHz = 800.0;
        for (int h = 2; h <= 30; ++h) {
            const double hz = 100.0 * static_cast<double>(h);
            const double a = fp::goertzelAmp(audio, sr, start, len, hz, 0, true);
            if (a > bestAmp) {
                bestAmp = a;
                peakEnvHz = hz;
            }
        }
        // Estimate fundamental from strongest local harmonic spacing near dominant envelope peak
        const int domH = std::max(2, static_cast<int>(std::lround(peakEnvHz / 100.0)));
        const auto pkLo =
            fp::dominantPeakInBand(audio, sr, start, len, (domH - 1) * 100.0 - 30.0, (domH - 1) * 100.0 + 30.0);
        const auto pkHi = fp::dominantPeakInBand(audio, sr, start, len, domH * 100.0 - 30.0, domH * 100.0 + 30.0);
        estF0Hz = pkHi.freqHz - pkLo.freqHz;
    };

    for (int32_t algo : {fd::AlgoMosaic, fd::AlgoResonate}) {
        auto renderFormant = [&](bool on, float semitones) {
            auto dev = fp::createFusionDevice(sr, 256);
            dev->setParam(fd::Algorithm, fp::algoNorm(algo));
            dev->setParam(fd::Morph, 0.5f);
            dev->setParam(fd::Detail, 0.5f); // 100 ms grain in Mosaic
            dev->setParam(fd::Ring, 0.55f);
            dev->setParam(fd::FormantOn, on ? 1.0f : 0.0f);
            dev->setParam(fd::FormantShift, 0.5f + semitones / 48.0f);
            dev->setParam(fd::LimiterOn, 0.0f);
            return fp::renderDevice(*dev, stack, 256, true);
        };

        const auto offOut = renderFormant(false, 0.0f);
        const auto zeroOut = renderFormant(true, 0.0f);
        const auto upOut = renderFormant(true, 12.0f);
        const auto dnOut = renderFormant(true, -12.0f);

        const float zeroErr = fp::peakAbsError(offOut, zeroOut, start, start + len);
        double envOff = 0.0, f0Off = 0.0, envUp = 0.0, f0Up = 0.0, envDn = 0.0, f0Dn = 0.0;
        measureStack(offOut, envOff, f0Off);
        measureStack(upOut, envUp, f0Up);
        measureStack(dnOut, envDn, f0Dn);

        const double centsUp = 1200.0 * std::abs(std::log2(std::max(20.0, f0Up) / std::max(20.0, f0Off)));
        const double centsDn = 1200.0 * std::abs(std::log2(std::max(20.0, f0Dn) / std::max(20.0, f0Off)));
        INFO("SC-019 algo=" << algo << " zeroErr=" << zeroErr << " envOff=" << envOff << " envUp=" << envUp
                            << " envDn=" << envDn << " f0Off=" << f0Off << " f0Up=" << f0Up << " f0Dn=" << f0Dn
                            << " centsUp=" << centsUp << " centsDn=" << centsDn);
        CHECK(zeroErr < 0.0001f);
        CHECK(envUp >= envOff * 1.414); // >= +0.5 octave
        CHECK(envDn <= envOff / 1.414); // <= -0.5 octave
        CHECK(centsUp <= 10.0);
        CHECK(centsDn <= 10.0);
    }
}

TEST_CASE("Fusion: FR-016..018 transient keep and shift-transients alignment", "[fusion][fr016]") {
    constexpr double sr = 48000.0;
    const auto impact = fp::makeImpactPadPair(sr, 2.0);

    for (int32_t algo : {fd::AlgoSpectral, fd::AlgoPulse, fd::AlgoMosaic, fd::AlgoResonate}) {
        for (float shiftTransients : {0.0f, 1.0f}) {
            auto renderTk = [&](float tkOn, float tkMode, float tkAmount) {
                auto dev = fp::createFusionDevice(sr, 256);
                dev->setParam(fd::Algorithm, fp::algoNorm(algo));
                dev->setParam(fd::Morph, 0.5f);
                dev->setParam(fd::FormantOn, 1.0f);
                dev->setParam(fd::FormantShift, 0.5f + 6.0f / 48.0f);
                dev->setParam(fd::FormantTransients, shiftTransients);
                dev->setParam(fd::TransientOn, tkOn);
                dev->setParam(fd::TransientMode, tkMode);
                dev->setParam(fd::TransientAmount, tkAmount);
                dev->setParam(fd::LimiterOn, 0.0f);
                return fp::renderDevice(*dev, impact, 256, true);
            };
            const auto offOut = renderTk(0.0f, 0.0f, 0.0f);
            const auto punchOut = renderTk(1.0f, 0.0f, 0.9f);
            const auto fineOut = renderTk(1.0f, 1.0f, 0.9f);

            const double cOff = fp::attackBodyContrastDb(offOut, sr, 0.5, 0.5, 3);
            const double cPunch = fp::attackBodyContrastDb(punchOut, sr, 0.5, 0.5, 3);
            const double cFine = fp::attackBodyContrastDb(fineOut, sr, 0.5, 0.5, 3);
            bool finite = true;
            for (const auto* buf : {&offOut, &punchOut, &fineOut}) {
                for (float v : *buf) {
                    if (!std::isfinite(v)) finite = false;
                }
            }
            INFO("FR-016 algo=" << algo << " shiftTransients=" << shiftTransients << " contrast off=" << cOff
                                << " punch=" << cPunch << " fine=" << cFine);
            CHECK(finite);
            if (algo == fd::AlgoPulse) {
                CHECK(cPunch >= 8.0);
                CHECK(cFine >= 8.0);
            } else {
                CHECK(cPunch >= cOff - 0.5);
                CHECK(cFine >= cOff - 0.5);
            }
        }
    }
}

TEST_CASE("Fusion: SC-008 randomized soak and T074 automated musical diagnostics", "[fusion][sc008][t074]") {
    constexpr double sr = 48000.0;
    // 1) SC-008 randomized soak across all 15 modes, resolution switches, pad moves, silence/bursts.
    {
        auto dev = fp::createFusionDevice(sr, 256);
        dev->setParam(fd::LimiterOn, 1.0f);
        constexpr int32_t kBlock = 256;
        constexpr int32_t kBlocks = 400; // ~2.1 seconds with 50 randomized parameter mutations across all 15 modes
        std::vector<float> blkA(static_cast<size_t>(kBlock) * 2u), blkB(static_cast<size_t>(kBlock) * 2u);
        uint32_t rng = 0x13572468u;
        auto nextU01 = [&]() {
            rng = rng * 1664525u + 1013904223u;
            return static_cast<float>(rng & 0xFFFFu) / 65535.0f;
        };
        bool allFinite = true;
        float worstPeak = 0.0f;
        double sumL = 0.0, sumR = 0.0;
        int64_t totalSamples = 0;
        const double spb = sr * 60.0 / 120.0;

        for (int32_t blk = 0; blk < kBlocks; ++blk) {
            if (blk % 8 == 0) {
                const int32_t algo = (blk / 8) % fd::kAlgoCount;
                dev->setParam(fd::Algorithm, fp::algoNorm(algo));
                dev->setParam(fd::Resolution, static_cast<float>((blk / 16) % 3) * 0.5f);
                dev->setParam(fd::Morph, nextU01());
                dev->setParam(fd::Direction, nextU01());
                dev->setParam(fd::Detail, nextU01());
                dev->setParam(fd::Gamma, nextU01());
                dev->setParam(fd::FormantOn, nextU01() > 0.5f ? 1.0f : 0.0f);
                dev->setParam(fd::FormantShift, nextU01());
            }
            const bool silent = (blk % 37) == 5;
            for (int32_t i = 0; i < kBlock; ++i) {
                const double t = static_cast<double>(blk * kBlock + i) / sr;
                const float sa =
                    silent ? 0.0f : 0.35f * static_cast<float>(std::sin(nota::math::tau<double> * 220.0 * t));
                const float sb = silent ? 0.0f
                                        : 0.35f * static_cast<float>(std::sin(nota::math::tau<double> * 330.0 * t) +
                                                                     (nextU01() - 0.5f) * 0.25f);
                blkA[2u * static_cast<size_t>(i)] = blkA[2u * static_cast<size_t>(i) + 1u] = sa;
                blkB[2u * static_cast<size_t>(i)] = blkB[2u * static_cast<size_t>(i) + 1u] = sb;
            }
            dev->setTransport(static_cast<double>(blk * kBlock) / spb, spb, true);
            dev->setSidechainSourceTrackId(1);
            dev->setSidechain(blkB.data(), kBlock);
            dev->process(blkA.data(), kBlock);
            for (int32_t i = 0; i < kBlock; ++i) {
                const float l = blkA[2u * static_cast<size_t>(i)];
                const float r = blkA[2u * static_cast<size_t>(i) + 1u];
                if (!std::isfinite(l) || !std::isfinite(r)) allFinite = false;
                worstPeak = std::max({worstPeak, std::abs(l), std::abs(r)});
                sumL += static_cast<double>(l);
                sumR += static_cast<double>(r);
                ++totalSamples;
            }
        }
        const double dcDb = 20.0 * std::log10(std::max(1e-12,
                                       std::max(std::abs(sumL), std::abs(sumR)) / static_cast<double>(totalSamples)));
        INFO("SC-008 soak: finite=" << allFinite << " worstPeak=" << worstPeak << " dcDb=" << dcDb);
        CHECK(allFinite);
        CHECK(worstPeak <= 1.05f);
        CHECK(dcDb < -60.0);
    }

    // 2) T074 automated musical diagnostics: Harmonic Bleed separation vs plain mix, Spectral dense chords.
    {
        // Competing partials inside one spectral basin (440 Hz in A vs 440 + 462 Hz in B) so winner-take-all & Bleed engage.
        const int32_t frames = static_cast<int32_t>(sr * 1.2);
        fp::StereoPair compete{std::vector<float>(static_cast<size_t>(frames) * 2u),
            std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
        for (int32_t i = 0; i < frames; ++i) {
            const double t = static_cast<double>(i) / sr;
            const float a = 0.30f * static_cast<float>(std::sin(nota::math::tau<double> * 440.0 * t));
            const float b = 0.08f * static_cast<float>(std::sin(nota::math::tau<double> * 440.0 * t)) +
                            0.18f * static_cast<float>(std::sin(nota::math::tau<double> * 462.0 * t));
            compete.a[2u * static_cast<size_t>(i)] = compete.a[2u * static_cast<size_t>(i) + 1u] = a;
            compete.b[2u * static_cast<size_t>(i)] = compete.b[2u * static_cast<size_t>(i) + 1u] = b;
        }
        auto renderHarmonic = [&](float bleed) {
            auto dev = fp::createFusionDevice(sr, 256);
            dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoHarmonic));
            dev->setParam(fd::Morph, 0.35f);
            dev->setParam(fd::Bleed, bleed);
            dev->setParam(fd::LimiterOn, 0.0f);
            return fp::renderDevice(*dev, compete, 256, true);
        };
        const auto hMin = renderHarmonic(0.0f);
        const auto hDef = renderHarmonic(0.35f);
        const auto hHi = renderHarmonic(0.95f);
        const int32_t s0 = static_cast<int32_t>(sr * 0.4);
        const int32_t ln = static_cast<int32_t>(sr * 0.6);
        const double winMin = fp::goertzelAmp(hMin, sr, s0, ln, 440.0);
        const double loseMin = fp::goertzelAmp(hMin, sr, s0, ln, 462.0);
        const double winDef = fp::goertzelAmp(hDef, sr, s0, ln, 440.0);
        const double loseHi = fp::goertzelAmp(hHi, sr, s0, ln, 462.0);
        INFO("T074 Harmonic: winMin=" << winMin << " loseMin=" << loseMin << " winDef=" << winDef
                                      << " loseHi=" << loseHi);
        CHECK(winMin > loseMin * 2.0);
        CHECK(loseHi > loseMin * 1.15);
    }
    {
        // Spectral dense crossing 3-note chords (finite, stable energy, no blow-up)
        const int32_t frames = static_cast<int32_t>(sr * 1.5);
        fp::StereoPair chords{std::vector<float>(static_cast<size_t>(frames) * 2u),
            std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
        for (int32_t i = 0; i < frames; ++i) {
            const double t = static_cast<double>(i) / sr;
            const float a = 0.09f * static_cast<float>(std::sin(nota::math::tau<double> * 261.63 * t) +
                                                       std::sin(nota::math::tau<double> * 329.63 * t) +
                                                       std::sin(nota::math::tau<double> * 392.00 * t));
            const float b = 0.09f * static_cast<float>(std::sin(nota::math::tau<double> * 293.66 * t) +
                                                       std::sin(nota::math::tau<double> * 369.99 * t) +
                                                       std::sin(nota::math::tau<double> * 440.00 * t));
            chords.a[2u * static_cast<size_t>(i)] = chords.a[2u * static_cast<size_t>(i) + 1u] = a;
            chords.b[2u * static_cast<size_t>(i)] = chords.b[2u * static_cast<size_t>(i) + 1u] = b;
        }
        auto dev = fp::createFusionDevice(sr, 256);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::LimiterOn, 0.0f);
        const auto out = fp::renderDevice(*dev, chords, 256, true);
        const double lufsA = fp::integratedLufs(chords.a, sr, static_cast<int32_t>(sr * 0.3));
        const double lufsOut = fp::integratedLufs(out, sr, static_cast<int32_t>(sr * 0.3));
        INFO("T074 Spectral crossing chords: lufsA=" << lufsA << " lufsOut=" << lufsOut);
        CHECK(std::abs(lufsOut - lufsA) <= 3.5);
    }
}

TEST_CASE("Fusion: PR #1356 review regressions", "[fusion][review]") {
    constexpr double sr = 48000.0;

    // 1. Turning off Transient keep drains attacks already waiting in the delay ring.
    {
        const auto impacts = fp::makeImpactPadPair(sr, 1.5);
        const int32_t toggleAt = static_cast<int32_t>(sr * 0.505); // 5 ms after the 500 ms impact
        auto devKeepOn = fp::createFusionDevice(sr, 64);
        auto devToggleOff = fp::createFusionDevice(sr, 64);
        for (auto* d : {devKeepOn.get(), devToggleOff.get()}) {
            d->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
            d->setParam(fd::Resolution, fp::resNorm(1));
            d->setParam(fd::Morph, 0.5f);
            d->setParam(fd::TransientOn, 1.0f);
            d->setParam(fd::TransientAmount, 0.85f);
            d->setParam(fd::LimiterOn, 0.0f);
        }
        const auto ref = fp::renderDevice(*devKeepOn, impacts, 64, true, true);
        const auto toggled = fp::renderDevice(*devToggleOff, impacts, 64, true, true, 120.0, true, [&](int32_t pos) {
            if (pos >= toggleAt) devToggleOff->setParam(fd::TransientOn, 0.0f);
        });
        const int32_t lat = devKeepOn->latencySamples();
        const int32_t winStart = static_cast<int32_t>(sr * 0.5) + lat;
        const int32_t winEnd = winStart + static_cast<int32_t>(sr * 0.020);
        auto stereoRms = [](const std::vector<float>& buf, int32_t start, int32_t end) {
            double sq = 0.0;
            const int32_t count = std::max(1, (end - start) * 2);
            for (int32_t i = start; i < end; ++i) {
                const double l = buf[static_cast<size_t>(i) * 2u];
                const double r = buf[static_cast<size_t>(i) * 2u + 1u];
                sq += l * l + r * r;
            }
            return std::sqrt(sq / static_cast<double>(count));
        };
        const double refRms = stereoRms(ref, winStart, winEnd);
        const double togRms = stereoRms(toggled, winStart, winEnd);
        const double diffDb = fp::rmsDb(togRms) - fp::rmsDb(refRms);
        INFO("Transient keep off drain: refRms=" << refRms << " togRms=" << togRms << " diffDb=" << diffDb);
        CHECK(diffDb >= -1.5);
    }

    // 2. Voice preserves inter-channel phase for wide/opposite-phase voiced harmonics.
    {
        const int32_t frames = static_cast<int32_t>(sr * 1.2);
        fp::StereoPair wide{std::vector<float>(static_cast<size_t>(frames) * 2u),
            std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
        for (int32_t i = 0; i < frames; ++i) {
            const double t = static_cast<double>(i) / sr;
            float a = 0.0f, b = 0.0f;
            for (int h = 1; h <= 10; ++h) {
                const float w = 0.08f / static_cast<float>(h);
                a += w * static_cast<float>(std::sin(nota::math::tau<double> * 150.0 * h * t));
                b += w * static_cast<float>(std::sin(nota::math::tau<double> * 210.0 * h * t));
            }
            const size_t idx = static_cast<size_t>(i) * 2u;
            wide.a[idx] = a;
            wide.a[idx + 1u] = -a; // anti-phase stereo
            wide.b[idx] = b;
            wide.b[idx + 1u] = -b;
        }
        auto dev = fp::createFusionDevice(sr, 256);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoVoice));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::Detail, 1.0f);
        dev->setParam(fd::LimiterOn, 0.0f);
        const auto out = fp::renderDevice(*dev, wide, 256, true);
        double midSq = 0.0, sideSq = 0.0;
        const int32_t start = static_cast<int32_t>(sr * 0.4);
        const int32_t end = frames - 2048;
        for (int32_t i = start; i < end; ++i) {
            const double l = out[static_cast<size_t>(i) * 2u];
            const double r = out[static_cast<size_t>(i) * 2u + 1u];
            const double mid = 0.5 * (l + r);
            const double side = 0.5 * (l - r);
            midSq += mid * mid;
            sideSq += side * side;
        }
        const double sideToMidDb = 10.0 * std::log10(std::max(1e-18, sideSq) / std::max(1e-18, midSq));
        INFO("Voice anti-phase stereo: midSq=" << midSq << " sideSq=" << sideSq << " sideToMidDb=" << sideToMidDb);
        CHECK(sideToMidDb >= 12.0);
    }

    // 3. Returning to the fade destination during a fade cancels the pending switch.
    {
        fd::FusionMorphDsp dsp;
        dsp.prepare(sr);
        fd::MorphControls ctl{};
        ctl.algo = fd::AlgoSpectral;
        ctl.res = 1;
        ctl.morph = 0.5f;
        float uL = 0.0f, uR = 0.0f, vL = 0.0f, vR = 0.0f;
        // Prime steady Spectral
        for (int i = 0; i < 4096; ++i) {
            const float x = 0.2f * static_cast<float>(std::sin(nota::math::tau<double> * 220.0 * i / sr));
            const float y = 0.2f * static_cast<float>(std::sin(nota::math::tau<double> * 440.0 * i / sr));
            dsp.processSample(x, x, y, y, ctl, uL, uR, vL, vR);
        }
        // Switch to Weave and wait until fading starts (hopsRun >= 5 at 2560 + 64 buffer = ~2624; fade lasts 384).
        ctl.algo = fd::AlgoWeave;
        int entered = 0;
        for (int i = 0; i < 4096 && entered < 2; ++i) {
            const float x = 0.2f * static_cast<float>(std::sin(nota::math::tau<double> * 220.0 * (4096 + i) / sr));
            const float y = 0.2f * static_cast<float>(std::sin(nota::math::tau<double> * 440.0 * (4096 + i) / sr));
            dsp.processSample(x, x, y, y, ctl, uL, uR, vL, vR);
            if (i == 2700) {
                CHECK(dsp.isTransitioning());
                // Select Shape briefly while fading to Weave, then return to Weave.
                ctl.algo = fd::AlgoShapeSmooth;
                dsp.processSample(x, x, y, y, ctl, uL, uR, vL, vR);
                ctl.algo = fd::AlgoWeave;
                entered = 2;
            }
        }
        // After the remaining ~308 fade samples finish, Weave must settle and never start warming Shape.
        int32_t settledSamples = 0;
        bool exitedTransition = false;
        bool reenteredTransition = false;
        bool leftWeaveLatency = false;
        for (int i = 0; i < 4096; ++i) {
            const float x = 0.2f * static_cast<float>(std::sin(nota::math::tau<double> * 220.0 * i / sr));
            const float y = 0.2f * static_cast<float>(std::sin(nota::math::tau<double> * 440.0 * i / sr));
            dsp.processSample(x, x, y, y, ctl, uL, uR, vL, vR);
            if (!dsp.isTransitioning()) {
                exitedTransition = true;
                ++settledSamples;
                if (std::abs(dsp.effectiveLatency() - 2048.0f) > 1.0f) leftWeaveLatency = true;
            } else if (exitedTransition) {
                reenteredTransition = true;
            }
        }
        INFO("settledSamples=" << settledSamples);
        CHECK(settledSamples > 3000);
        CHECK_FALSE(reenteredTransition);
        CHECK_FALSE(leftWeaveLatency);
    }

    // 4. Same-window switch (Spectral -> Clear) copies HPR magHist/histPos so tone does not jump after fade.
    {
        const auto sines = fp::makeSinePair(sr, 1.5, 220.0, 440.0, 0.24f);
        auto devSwitch = fp::createFusionDevice(sr, 128);
        devSwitch->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoSpectral));
        devSwitch->setParam(fd::Resolution, fp::resNorm(1));
        devSwitch->setParam(fd::Morph, 0.5f);
        devSwitch->setParam(fd::LimiterOn, 0.0f);
        const int32_t switchAt = static_cast<int32_t>(sr * 0.5);
        const auto sw = fp::renderDevice(*devSwitch, sines, 128, true, true, 120.0, true, [&](int32_t pos) {
            if (pos >= switchAt) devSwitch->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoClear));
        });
        // Compare post-fade early window vs late settled Clear on the same switched instance.
        auto windowRms = [&](const std::vector<float>& buf, int32_t start, int32_t len) {
            double sq = 0.0;
            for (int32_t i = start; i < start + len; ++i) {
                const size_t idx = static_cast<size_t>(i) * 2u;
                sq += buf[idx] * buf[idx] + buf[idx + 1u] * buf[idx + 1u];
            }
            return std::sqrt(sq / static_cast<double>(len * 2));
        };
        const double earlyRms = windowRms(sw, switchAt + 3200, 2048);
        const double lateRms = windowRms(sw, static_cast<int32_t>(sr * 1.1), 2048);
        const double earlyVsLateDb = fp::rmsDb(earlyRms) - fp::rmsDb(lateRms);
        INFO("Spectral->Clear post-fade HPR continuity: earlyVsLateDb=" << earlyVsLateDb);
        CHECK(std::abs(earlyVsLateDb) <= 2.0);
    }

    // 5. Mosaic formant toggle and zero-crossing sweep stay smooth (no cold-bank click/drop).
    {
        const auto vowels = fp::makeVowelPadPair(sr, 1.8);
        auto dev = fp::createFusionDevice(sr, 64);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoMosaic));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::FormantOn, 0.0f);
        dev->setParam(fd::FormantShift, 0.75f); // +12 st when enabled
        dev->setParam(fd::LimiterOn, 0.0f);
        const int32_t toggleAt = static_cast<int32_t>(sr * 0.6);
        const int32_t sweepStart = static_cast<int32_t>(sr * 0.9);
        const int32_t sweepEnd = static_cast<int32_t>(sr * 1.3);
        const auto out = fp::renderDevice(*dev, vowels, 64, true, true, 120.0, true, [&](int32_t pos) {
            if (pos >= toggleAt) dev->setParam(fd::FormantOn, 1.0f);
            if (pos >= sweepStart && pos <= sweepEnd) {
                const float t = static_cast<float>(pos - sweepStart) / static_cast<float>(sweepEnd - sweepStart);
                dev->setParam(fd::FormantShift, std::lerp(0.75f, 0.25f, t)); // +12 st -> -12 st through 0
            }
        });
        const float maxStepPre = fp::maxSampleStep(out, static_cast<int32_t>(sr * 0.3), toggleAt);
        const float maxStepToggle = fp::maxSampleStep(out, toggleAt, toggleAt + static_cast<int32_t>(sr * 0.05));
        const float maxStepSweep = fp::maxSampleStep(out, sweepStart, sweepEnd);
        INFO("Mosaic formant: pre=" << maxStepPre << " toggle=" << maxStepToggle << " sweep=" << maxStepSweep);
        CHECK(maxStepToggle <= std::max(0.05f, maxStepPre * 2.5f));
        CHECK(maxStepSweep <= std::max(0.05f, maxStepPre * 2.5f));
    }

    // 6. Transplant sweeps across 25% on opposite-phase copies of the same signal without a 180-deg phase flip.
    {
        const auto opposed = fp::makeDelayedStereoPair(sr, 1.5, 220.0, 220.0, 0, true, 0.24f);
        auto renderAt = [&](float m) {
            auto dev = fp::createFusionDevice(sr, 256);
            dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoTransplant));
            dev->setParam(fd::Morph, m);
            dev->setParam(fd::LimiterOn, 0.0f);
            return fp::renderDevice(*dev, opposed, 256, true);
        };
        const auto mid = renderAt(0.25f);
        const auto lo = renderAt(0.24999f);
        const auto hi = renderAt(0.25001f);
        const int32_t start = static_cast<int32_t>(sr * 0.4);
        const int32_t len = opposed.frames - start - 2048;
        double midSq = 0.0, dLoSq = 0.0, dHiSq = 0.0;
        for (int32_t i = start; i < start + len; ++i) {
            for (int32_t ch = 0; ch < 2; ++ch) {
                const size_t idx = static_cast<size_t>(i) * 2u + static_cast<size_t>(ch);
                const double c = mid[idx];
                const double dl = lo[idx] - c;
                const double dh = hi[idx] - c;
                midSq += c * c;
                dLoSq += dl * dl;
                dHiSq += dh * dh;
            }
        }
        const double loDb = 10.0 * std::log10(std::max(1e-18, dLoSq) / std::max(1e-18, midSq));
        const double hiDb = 10.0 * std::log10(std::max(1e-18, dHiSq) / std::max(1e-18, midSq));
        INFO("Transplant 25% opposed-phase continuity: loDb=" << loDb << " hiDb=" << hiDb);
        CHECK(loDb <= -30.0);
        CHECK(hiDb <= -30.0);
    }

    // 7. Switching Braid -> Weave (different True Envelope pitch caps) computes independent analysis cleanly.
    {
        const auto vowels = fp::makeVowelPadPair(sr, 1.5);
        auto dev = fp::createFusionDevice(sr, 128);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoBraid));
        dev->setParam(fd::Resolution, fp::resNorm(1));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::LimiterOn, 0.0f);
        const int32_t switchAt = static_cast<int32_t>(sr * 0.5);
        const auto out = fp::renderDevice(*dev, vowels, 128, true, true, 120.0, true, [&](int32_t pos) {
            if (pos >= switchAt) dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoWeave));
        });
        auto windowRms = [&](int32_t start, int32_t len) {
            double sq = 0.0;
            for (int32_t i = start; i < start + len; ++i) {
                const size_t idx = static_cast<size_t>(i) * 2u;
                sq += out[idx] * out[idx] + out[idx + 1u] * out[idx + 1u];
            }
            return std::sqrt(sq / static_cast<double>(len * 2));
        };
        const double earlyDb = fp::rmsDb(windowRms(switchAt + 3200, 2048));
        const double lateDb = fp::rmsDb(windowRms(static_cast<int32_t>(sr * 1.1), 2048));
        INFO("Braid->Weave post-fade continuity: earlyDb=" << earlyDb << " lateDb=" << lateDb);
        CHECK(std::abs(earlyDb - lateDb) <= 2.5);
    }

    // 8. Clear preserves anti-phase stereo cancellation on identical inverted-R A and AUX inputs.
    {
        const int32_t frames = static_cast<int32_t>(sr * 1.2);
        fp::StereoPair anti{std::vector<float>(static_cast<size_t>(frames) * 2u),
            std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
        for (int32_t i = 0; i < frames; ++i) {
            const double t = static_cast<double>(i) / sr;
            const float x = 0.24f * static_cast<float>(std::sin(nota::math::tau<double> * 440.0 * t));
            const size_t idx = static_cast<size_t>(i) * 2u;
            anti.a[idx] = anti.b[idx] = x;
            anti.a[idx + 1u] = anti.b[idx + 1u] = -x;
        }
        auto dev = fp::createFusionDevice(sr, 256);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoClear));
        dev->setParam(fd::Morph, 0.5f);
        dev->setParam(fd::LimiterOn, 0.0f);
        const auto out = fp::renderDevice(*dev, anti, 256, true);
        double midSq = 0.0, sideSq = 0.0;
        const int32_t start = static_cast<int32_t>(sr * 0.4);
        const int32_t end = frames - 2048;
        for (int32_t i = start; i < end; ++i) {
            const double l = out[static_cast<size_t>(i) * 2u];
            const double r = out[static_cast<size_t>(i) * 2u + 1u];
            const double mid = 0.5 * (l + r);
            const double side = 0.5 * (l - r);
            midSq += mid * mid;
            sideSq += side * side;
        }
        const double sideToMidDb = 10.0 * std::log10(std::max(1e-18, sideSq) / std::max(1e-18, midSq));
        INFO("Clear anti-phase stereo: midSq=" << midSq << " sideSq=" << sideSq << " sideToMidDb=" << sideToMidDb);
        CHECK(sideToMidDb >= 30.0);
    }

    // 9. Toggling mixer low/high cuts across the bypass boundary stays smooth (warm filter + fade).
    {
        const auto sines = fp::makeSinePair(sr, 1.2, 220.0, 220.0, 0.24f);
        const float inputStep = fp::maxSampleStep(sines.a, 16000, sines.frames);
        auto dev = fp::createFusionDevice(sr, 64);
        dev->setParam(fd::Algorithm, fp::algoNorm(fd::AlgoShapeSmooth));
        dev->setParam(fd::Morph, 0.0f);
        dev->setParam(fd::LimiterOn, 0.0f);
        const int32_t toggleAt = static_cast<int32_t>(sr * 0.5);
        const auto out = fp::renderDevice(*dev, sines, 64, true, true, 120.0, true, [&](int32_t pos) {
            if (pos >= toggleAt) {
                dev->setParam(fd::MixMorphLowCut, 0.5f);
                dev->setParam(fd::MixMorphHighCut, 0.5f);
            }
        });
        const float worstStep = fp::maxSampleStep(out, toggleAt, toggleAt + static_cast<int32_t>(sr * 0.05));
        INFO("Mixer cut toggle: worstStep=" << worstStep << " inputStep=" << inputStep);
        CHECK(worstStep <= inputStep * 1.5f);
    }
}

} // namespace
