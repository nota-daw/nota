// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Exercise the public device interface with deterministic steps. A single band
// isolates macro timing and metering from crossover phase and ringing.

#include "fixtures/BuiltinDevices.h"
#include <nota/devices/DeviceIds.h>
#include <nota/dsp/Device.h>
#include <nota/dsp/DeviceRegistry.h>
#include <nota/math/Constants.h>

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>

#include <catch2/catch_test_macros.hpp>

namespace {

TEST_CASE("Prism: dynamics and telemetry", "[prism]") {
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    auto device =
        nota::dsp::DeviceRegistry::createAudioEffect(static_cast<int32_t>(nota::devices::AudioEffectKind::Prism));
    REQUIRE(device);
    constexpr int frames = 480; // 10 ms
    constexpr int bands = 2, mid = 26, belowOn = mid + 5, belowRatio = mid + 7, time = 53, input = 56;
    constexpr int reduction = 1, lift = 4, detector = 7, inPeak = 21, wetPeak = 24;
    std::array<float, frames * 2> samples{};
    float scope[26]{};
    device->setParam(bands, 1.0f);
    auto step = [&](float level, int blocks = 1) {
        for (int i = 0; i < blocks; ++i) {
            samples.fill(level);
            device->process(samples.data(), frames);
        }
        REQUIRE(device->scopeRead(scope, 26) == 26);
    };

    SECTION("Time scales both detector paths and leaves band times intact") {
        device->setParam(belowOn, 1.0f);
        device->setParam(belowRatio, 0.0f);
        const auto attack = device->getParam(mid + 2);
        const auto release = device->getParam(mid + 9);
        auto response = [&](float t) {
            device->setParam(time, t);
            device->setSampleRate(48000, frames);
            step(0.0f, 20);
            step(1.0f);
            const auto compressed = scope[reduction];
            step(1.0f, 60);
            step(0.001f, 40);
            return std::array{compressed, scope[lift]};
        };
        const auto slow = response(1.0f);
        const auto fast = response(0.0f);
        CHECK(fast[0] > slow[0] + 3.5f);
        CHECK(fast[1] > slow[1] + 6.0f);
        CHECK(device->getParam(mid + 2) == attack);
        CHECK(device->getParam(mid + 9) == release);
    }

    SECTION("Peaks follow program audio when a louder external key drives the detector") {
        device->setSampleRate(48000, frames);
        std::array<float, frames * 2> key{};
        key.fill(1.0f);
        device->setParam(input, 0.625f); // +6 dB
        for (int i = 0; i < 50; ++i) {
            device->setSidechain(key.data(), frames);
            step(0.01f);
        }
        CHECK(std::abs(scope[detector]) < 0.1f);
        CHECK(std::abs(scope[inPeak] + 34.0f) < 0.1f);
        CHECK(std::abs(scope[wetPeak] + 43.0f) < 0.1f);
        CHECK(scope[inPeak - 1] <= -120.0f);
        CHECK(scope[wetPeak + 1] <= -120.0f);
    }

    SECTION("Extreme upward compression stays silent through sleep") {
        device->setSampleRate(48000, frames);
        device->setParam(belowOn, 1.0f);
        device->setParam(belowRatio, 0.0f);
        device->setParam(mid + 10, 1.0f);
        step(0.0f, 50);
        CHECK(device->isIdle());
        CHECK(std::all_of(samples.begin(), samples.end(), [](float v) { return v == 0.0f; }));
        CHECK(scope[inPeak] <= -120.0f);
        CHECK(scope[wetPeak] <= -120.0f);
    }

    SECTION("Infinite ratio with lookahead and band gain keeps wet meter at or below threshold") {
        device->setSampleRate(48000, frames);
        device->setParam(6, 0.2f);        // 2 ms lookahead
        device->setParam(mid + 0, 0.5f);  // −30 dB above threshold
        device->setParam(mid + 1, 1.0f);  // ∞:1 ratio
        device->setParam(mid + 4, 0.75f); // +12 dB band gain (must not push the dynamics meter past threshold)
        device->setParam(mid + 11, 0.0f); // hard knee (0 dB)
        device->setParam(belowOn, 0.0f);
        step(0.5f, 30);
        CHECK(scope[inPeak] > -10.0f);
        CHECK(scope[wetPeak] <= -29.85f);
        CHECK(std::abs((scope[wetPeak] - scope[inPeak]) + scope[reduction]) < 0.25f);
    }

    SECTION("Bypassing a band passes its audio cleanly without losing its settings") {
        device->setSampleRate(48000, frames);
        device->setParam(mid + 0, 0.4f);  // −36 dB
        device->setParam(mid + 1, 0.9f);  // 10:1
        device->setParam(mid + 4, 0.75f); // +12 dB gain
        device->setParam(58, 1.0f);       // Mid On
        step(0.5f, 20);
        CHECK(scope[reduction] > 6.0f);

        device->setParam(58, 0.0f); // Bypass Mid
        step(0.5f, 60);
        CHECK(scope[reduction] < 0.1f);
        CHECK(std::abs(samples.back() - 0.5f) < 0.02f);
        CHECK(device->getParam(mid + 1) == 0.9f);
        CHECK(device->getParam(mid + 4) == 0.75f);

        device->setParam(58, 1.0f); // Re-enable Mid
        step(0.5f, 20);
        CHECK(scope[reduction] > 6.0f);
    }

    SECTION("Stereo L/R peak telemetry separates left and right channels") {
        device->setParam(mid + 1, 0.0f); // 1:1
        device->setParam(belowOn, 0.0f);
        device->setSampleRate(48000, frames);
        for (int blk = 0; blk < 3; ++blk) {
            for (int i = 0; i < frames; ++i) {
                samples[static_cast<size_t>(i * 2)] = 0.5f;
                samples[static_cast<size_t>(i * 2 + 1)] = 0.0f;
            }
            device->process(samples.data(), frames);
        }
        float stereoScope[38]{};
        REQUIRE(device->scopeRead(stereoScope, 38) == 38);
        CHECK(stereoScope[27] > -7.0f);   // Mid In L (~−6 dB)
        CHECK(stereoScope[30] <= -119.f); // Mid In R (silent)
        CHECK(stereoScope[33] > -7.0f);   // Mid Wet L
        CHECK(stereoScope[36] <= -119.f); // Mid Wet R
    }

    SECTION("Rapid knee and floor sweeps stay finite and coherent") {
        device->setSampleRate(48000, frames);
        device->setParam(belowOn, 1.0f);
        device->setParam(belowRatio, 0.0f);
        for (int k = 0; k < 20; ++k) {
            device->setParam(mid + 10, (k & 1) ? 1.0f : 0.0f);
            device->setParam(mid + 11, (k & 1) ? 0.0f : 1.0f);
            step((k % 3 == 0) ? 0.005f : 0.4f);
            CHECK(std::all_of(samples.begin(), samples.end(), [](float v) { return std::isfinite(v); }));
            CHECK(std::isfinite(scope[inPeak]));
            CHECK(std::isfinite(scope[wetPeak]));
        }
    }

    SECTION("Infinite ratio holds AC sine wave at threshold in audio and stereo L/R meters") {
        device->setSampleRate(48000, frames);
        device->setParam(mid + 0, 0.5f);  // −30 dB above threshold
        device->setParam(mid + 1, 1.0f);  // ∞:1 ratio
        device->setParam(mid + 11, 0.0f); // hard knee
        device->setParam(belowOn, 0.0f);
        const double w = 2.0 * nota::math::pi<double> * 400.0 / 48000.0;
        double ph = 0.0;
        float maxOut = 0.0f;
        for (int blk = 0; blk < 40; ++blk) {
            for (int i = 0; i < frames; ++i) {
                const float x = 0.5f * static_cast<float>(std::sin(ph));
                ph += w;
                samples[static_cast<size_t>(i * 2)] = x;
                samples[static_cast<size_t>(i * 2 + 1)] = x;
            }
            device->process(samples.data(), frames);
            if (blk >= 25) {
                for (float v : samples) maxOut = std::max(maxOut, std::abs(v));
            }
        }
        float stereoScope[38]{};
        REQUIRE(device->scopeRead(stereoScope, 38) == 38);
        const float outDb = 20.0f * std::log10(std::max(1e-9f, maxOut));
        CHECK(outDb <= -29.3f);           // steady AC audio holds at −30 dB (zero 2–3 dB droop overshoot)
        CHECK(stereoScope[33] <= -29.3f); // Mid Wet L meter matches actual AC peak (0.15 dB peak droop)
        CHECK(stereoScope[36] <= -29.3f); // Mid Wet R meter matches actual AC peak (0.15 dB peak droop)
    }

    SECTION("Below-to-Above transient never gets upward-boosted past threshold") {
        device->setSampleRate(48000, frames);
        device->setParam(6, 0.3f);       // 3 ms lookahead
        device->setParam(mid + 0, 0.5f); // −30 dB above threshold
        device->setParam(mid + 1, 1.0f); // ∞:1
        device->setParam(mid + 2, 0.0f); // 0.1 ms fast above attack
        device->setParam(belowOn, 1.0f);
        device->setParam(mid + 6, 0.5f);    // −40 dB below threshold
        device->setParam(belowRatio, 0.0f); // +4:1 upward lift
        device->setParam(mid + 8, 0.8f);    // slow below attack
        device->setParam(mid + 11, 0.0f);   // hard knee
        step(0.002f, 40);                   // settle deep in upward boost
        CHECK(scope[lift] > 6.0f);
        // Sudden loud hit: must not be boosted past −30 dB.
        samples.fill(0.5f);
        device->process(samples.data(), frames);
        float peakOut = 0.0f;
        for (float v : samples) peakOut = std::max(peakOut, std::abs(v));
        const float peakDb = 20.0f * std::log10(std::max(1e-9f, peakOut));
        CHECK(peakDb <= -29.5f);
    }

    SECTION("Lookahead sliding window catches a short 1 ms transient") {
        device->setParam(6, 0.5f);        // 5 ms lookahead (240 samples)
        device->setParam(mid + 0, 0.5f);  // −30 dB threshold
        device->setParam(mid + 1, 1.0f);  // ∞:1
        device->setParam(mid + 2, 0.0f);  // 0.1 ms attack
        device->setParam(mid + 3, 0.0f);  // 5 ms fast release (would decay before 5 ms in old 2-point lookahead)
        device->setParam(mid + 11, 0.0f); // hard knee
        device->setParam(belowOn, 0.0f);
        device->setSampleRate(48000, frames);
        step(0.0f, 5);
        samples.fill(0.0f);
        // 1 ms burst (48 samples) at sample 0; exits lookahead at sample 240.
        for (int i = 0; i < 48; ++i) {
            samples[static_cast<size_t>(i * 2)] = 0.8f;
            samples[static_cast<size_t>(i * 2 + 1)] = 0.8f;
        }
        device->process(samples.data(), frames);
        float maxOut = 0.0f;
        for (float v : samples) maxOut = std::max(maxOut, std::abs(v));
        const float peakDb = 20.0f * std::log10(std::max(1e-9f, maxOut));
        CHECK(peakDb <= -29.5f);
    }

    SECTION("OTT detector curve, 2-sample sync, Depth weights, and even reverb tails") {
        // Low band OTT parameters: D = −33.8 dB, U = −40.8 dB, slopeA = 0.999, u = 0.75,
        // tA = 7.17 ms, tR = 70.5 ms, Floor = 36 dB, Knee = 0, 2-sample detector sync, Depth pre/post weights.
        device->setParam(bands, 1.0f);         // single band (Mid) for direct static curve verification
        device->setParam(5, 0.5f);             // Detect = OTT
        device->setParam(mid + 0, 26.2f / 60); // −33.8 dB
        device->setParam(mid + 1, 0.999f);     // 1000:1 (s = 0.001)
        device->setParam(mid + 2, 0.533637f);  // 7.17 ms rise
        device->setParam(mid + 3, 0.413663f);  // 70.5 ms fall
        device->setParam(belowOn, 1.0f);
        device->setParam(mid + 6, 39.2f / 80);  // −40.8 dB
        device->setParam(belowRatio, 0.0f);     // +4:1 (u = 0.75)
        device->setParam(mid + 10, 36.0f / 48); // 36 dB uniform ceiling
        device->setParam(mid + 11, 0.0f);       // hard knee
        device->setSampleRate(48000, frames);
        CHECK(device->latencySamples() == 2);

        // First 2 samples after reset are 0 due to 2-sample detector-ahead sync; sample 2 is non-zero.
        samples.fill(0.25f);
        device->process(samples.data(), frames);
        CHECK(samples[0] == 0.0f);
        CHECK(samples[1] == 0.0f);
        CHECK(samples[2] == 0.0f);
        CHECK(samples[3] == 0.0f);
        CHECK(std::abs(samples[4]) > 1e-4f);

        auto measureGainDb = [&](float targetDetectorDb) {
            // Pre-boost at Depth=1 is 1.52×; stereo power q = l² + r² adds √2 for equal L=R DC.
            const float dcAmp = std::pow(10.0f, targetDetectorDb / 20.0f) / (1.52f * nota::math::sqrt2<float>);
            step(dcAmp, 90);
            return scope[lift] > scope[reduction] ? scope[lift] : -scope[reduction];
        };
        // Static curve verification points: −96, −60, −38, −20, 0 dB.
        CHECK(std::abs(measureGainDb(-96.0f) - 36.0f) < 0.25f);
        CHECK(std::abs(measureGainDb(-60.0f) - 14.4f) < 0.25f);
        CHECK(std::abs(measureGainDb(-38.0f)) < 0.15f);
        CHECK(std::abs(measureGainDb(-20.0f) + 13.78f) < 0.25f);
        CHECK(std::abs(measureGainDb(0.0f) + 33.76f) < 0.35f);

        // Depth pre/post weights: neutral ratios + Depth 0% => unity; Depth 100% => Mid +9.34 dB.
        device->setParam(mid + 1, 0.0f); // 1:1 above
        device->setParam(belowOn, 0.0f); // no below lift
        device->setParam(0, 0.0f);       // Depth 0%
        device->setSampleRate(48000, frames);
        step(0.1f, 30);
        CHECK(std::abs(samples.back() - 0.1f) < 1e-3f);

        device->setParam(0, 1.0f); // Depth 100%: 1.52 * (1 + 0.927525) = 2.9298× (+9.34 dB) on Mid
        device->setSampleRate(48000, frames);
        step(0.1f, 30);
        const float midGainDb = 20.0f * std::log10(std::max(1e-9f, std::abs(samples.back()) / 0.1f));
        CHECK(std::abs(midGainDb - 9.337f) < 0.15f);

        // Even 3-band decay: a −94 dB stereo reverb tail holds full +36 dB lift across Low, Mid and High.
        device->setParam(bands, 0.0f); // 3 bands
        for (int b = 0; b < 3; ++b) {
            const int base = 13 + b * 13;
            device->setParam(base + 0, 26.2f / 60);
            device->setParam(base + 1, 0.99f);
            device->setParam(base + 2, b == 0 ? 0.533637f : (b == 1 ? 0.438966f : 0.375720f));
            device->setParam(base + 3, b == 2 ? 0.294996f : 0.413663f);
            device->setParam(base + 5, 1.0f);
            device->setParam(base + 6, 39.2f / 80);
            device->setParam(base + 7, 0.0f);
            device->setParam(base + 10, 36.0f / 48);
            device->setParam(base + 11, 0.0f);
        }
        device->setSampleRate(48000, frames);
        const double wL = 2.0 * nota::math::pi<double> * 50.0 / 48000.0;
        const double wM = 2.0 * nota::math::pi<double> * 500.0 / 48000.0;
        const double wH = 2.0 * nota::math::pi<double> * 6000.0 / 48000.0;
        const float tailAmp = std::pow(10.0f, -94.0f / 20.0f);
        double pL = 0, pM = 0, pH = 0;
        for (int blk = 0; blk < 80; ++blk) {
            for (int i = 0; i < frames; ++i) {
                const float x = tailAmp * static_cast<float>(std::sin(pL) + std::sin(pM) + std::sin(pH));
                pL += wL;
                pM += wM;
                pH += wH;
                samples[static_cast<size_t>(i * 2)] = x;
                samples[static_cast<size_t>(i * 2 + 1)] = x;
            }
            device->process(samples.data(), frames);
        }
        REQUIRE(device->scopeRead(scope, 26) == 26);
        CHECK(scope[3] > 35.0f);                     // Low boost
        CHECK(scope[4] > 35.0f);                     // Mid boost
        CHECK(scope[5] > 35.0f);                     // High boost
        CHECK(std::abs(scope[3] - scope[5]) < 0.5f); // even across bands!
    }

    SECTION("Stereo Link, Mid/Side with Low-Side suppress, Feedback, Delta, and Depth Scale work cleanly") {
        constexpr int stereoLink = 60, midSide = 61, lowSideSup = 62, feedback = 63, delta = 64, depthScale = 65;

        // Unlinked stereo: loud left does not compress quiet right.
        device->setSampleRate(48000, frames);
        device->setParam(stereoLink, 0.0f);
        device->setParam(mid + 0, 0.5f); // −30 dB
        device->setParam(mid + 1, 0.9f); // 10:1
        device->setParam(belowOn, 0.0f);
        for (int blk = 0; blk < 20; ++blk) {
            for (int i = 0; i < frames; ++i) {
                samples[static_cast<size_t>(i * 2)] = 0.5f;
                samples[static_cast<size_t>(i * 2 + 1)] = 0.01f;
            }
            device->process(samples.data(), frames);
        }
        const float unlinkedR = samples.back();
        CHECK(std::abs(unlinkedR - 0.01f) < 0.002f);

        // Linked stereo: loud left pulls quiet right down.
        device->setParam(stereoLink, 1.0f);
        for (int blk = 0; blk < 20; ++blk) {
            for (int i = 0; i < frames; ++i) {
                samples[static_cast<size_t>(i * 2)] = 0.5f;
                samples[static_cast<size_t>(i * 2 + 1)] = 0.01f;
            }
            device->process(samples.data(), frames);
        }
        CHECK(std::abs(samples.back()) < 0.003f);

        // Mid/Side neutral sums to exact unity; Low-Side suppress blocks upward boost on Low Side.
        device->setParam(bands, 0.0f); // 3 bands
        device->setParam(midSide, 1.0f);
        device->setParam(stereoLink, 0.0f);
        device->setParam(lowSideSup, 1.0f);
        device->setParam(13 + 1, 0.0f);  // Low Above 1:1
        device->setParam(13 + 5, 1.0f);  // Low Below On
        device->setParam(13 + 6, 0.75f); // Low Below −20 dB
        device->setParam(13 + 7, 0.0f);  // Low Below +4:1 lift
        device->setParam(mid + 1, 0.0f);
        device->setParam(39 + 1, 0.0f);
        device->setSampleRate(48000, frames);
        // Pure side DC/low-freq signal (L = +0.01, R = −0.01) stays unboosted when Low-Side Suppress is ON.
        for (int blk = 0; blk < 30; ++blk) {
            for (int i = 0; i < frames; ++i) {
                samples[static_cast<size_t>(i * 2)] = 0.01f;
                samples[static_cast<size_t>(i * 2 + 1)] = -0.01f;
            }
            device->process(samples.data(), frames);
        }
        const float supL = std::abs(samples[samples.size() - 2]);
        CHECK(supL < 0.015f);
        device->setParam(lowSideSup, 0.0f);
        for (int blk = 0; blk < 30; ++blk) {
            for (int i = 0; i < frames; ++i) {
                samples[static_cast<size_t>(i * 2)] = 0.01f;
                samples[static_cast<size_t>(i * 2 + 1)] = -0.01f;
            }
            device->process(samples.data(), frames);
        }
        CHECK(std::abs(samples[samples.size() - 2]) > supL * 2.0f);

        // Feedback, Delta, Depth Scale + 2× Oversampled Soft Clip stay finite and behave as expected.
        device->setParam(bands, 1.0f); // 1 band
        device->setParam(midSide, 0.0f);
        device->setParam(stereoLink, 1.0f);
        device->setParam(feedback, 1.0f);
        device->setParam(mid + 0, 0.5f);
        device->setParam(mid + 1, 0.8f);
        device->setSampleRate(48000, frames);
        step(0.5f, 20);
        CHECK(scope[reduction] > 4.0f);

        // Delta on neutral dynamics cancels to ~0.
        device->setParam(feedback, 0.0f);
        device->setParam(mid + 1, 0.0f);
        device->setParam(delta, 1.0f);
        step(0.5f, 20);
        CHECK(std::abs(samples.back()) < 1e-3f);
        device->setParam(delta, 0.0f);

        // Depth Scale brings Output back to unity when Amount = 0.
        device->setParam(1, 0.75f); // Output +12 dB
        device->setParam(depthScale, 1.0f);
        device->setParam(0, 0.0f); // Amount 0%
        step(0.25f, 20);
        CHECK(std::abs(samples.back() - 0.25f) < 0.01f);

        // 2× oversampled Soft Clip bounds hot output cleanly below 1.0.
        device->setParam(depthScale, 0.0f);
        device->setParam(0, 1.0f);
        device->setParam(8, 1.0f); // Soft Clip ON
        step(0.8f, 10);
        for (float v : samples) CHECK(std::isfinite(v));
        CHECK(std::abs(samples.back()) <= 0.98f);
    }

    SECTION("Threshold-clamped envelopes snap immediately without distorting sub-threshold metering or soft knee") {
        device->setParam(bands, 1.0f);     // 1 band
        device->setParam(mid + 0, 0.5f);   // −30 dB above threshold
        device->setParam(mid + 1, 1.0f);   // ∞:1
        device->setParam(mid + 2, 0.66f);  // 20 ms attack
        device->setParam(mid + 11, 0.25f); // 6 dB soft knee (−33..−27 dB)
        device->setParam(belowOn, 0.0f);
        device->setSampleRate(48000, frames);
        // Signal at −40 dB (well below −33 dB knee start): 0 dB GR, unclamped meter reads −40 dB.
        step(0.01f, 20);
        CHECK(scope[reduction] < 0.01f);
        CHECK(std::abs(scope[detector] + 40.0f) < 0.5f);
        // Sudden jump to −6 dB (0.5f): parked envelope fires immediately on the first 10 ms block.
        step(0.5f, 1);
        CHECK(scope[reduction] > 18.0f);
    }

    SECTION("Review regressions: silent SC OTT, M/S switch with lookahead, clip state reset, dry bypass, stereo bars") {
        // 1. Silent external sidechain in OTT with 1:1 Below (slopeB == 0) must leave program audio untouched.
        device->setParam(bands, 1.0f);
        device->setParam(5, 0.5f); // Detect = OTT
        device->setParam(0, 0.0f); // Depth = 0 (slopeA == slopeB == 0)
        device->setParam(mid + 1, 0.0f);
        device->setParam(belowOn, 1.0f);
        device->setParam(belowRatio, 0.5f);     // 1:1
        device->setParam(mid + 10, 36.0f / 48); // 36 dB floor
        device->setSampleRate(48000, frames);
        std::array<float, frames * 2> silentKey{};
        for (int blk = 0; blk < 60; ++blk) {
            samples.fill(0.25f);
            device->setSidechain(silentKey.data(), frames);
            device->process(samples.data(), frames);
        }
        CHECK(std::abs(samples.back() - 0.25f) < 1e-3f);

        // 2. Switching Mid/Side with Lookahead active clears delayed samples (no L->R bleed).
        device->setParam(5, 0.0f); // Peak
        device->setParam(6, 0.5f); // 5 ms lookahead
        device->setParam(0, 0.0f); // unity
        device->setParam(61, 0.0f);
        device->setSampleRate(48000, frames);
        for (int i = 0; i < frames; ++i) {
            samples[static_cast<size_t>(i * 2)] = 0.5f;
            samples[static_cast<size_t>(i * 2 + 1)] = 0.0f;
        }
        device->process(samples.data(), frames);
        device->setParam(61, 1.0f); // switch to M/S
        samples.fill(0.0f);
        device->process(samples.data(), frames);
        float maxBleed = 0.0f;
        for (float v : samples) maxBleed = std::max(maxBleed, std::abs(v));
        CHECK(maxBleed < 1e-5f);

        // 3. Re-enabling Soft Clip after silence emits no stale oversampler filter audio.
        device->setParam(61, 0.0f);
        device->setParam(6, 0.0f);
        device->setParam(8, 1.0f); // Soft Clip ON
        device->setSampleRate(48000, frames);
        step(0.95f, 5);
        device->setParam(8, 0.0f); // Soft Clip OFF during silence
        step(0.0f, 5);
        device->setParam(8, 1.0f); // Soft Clip ON again on silence
        samples.fill(0.0f);
        device->process(samples.data(), frames);
        float stale = 0.0f;
        for (float v : samples) stale = std::max(stale, std::abs(v));
        CHECK(stale < 1e-6f);

        // 4. Bypassing a band in OTT with Lookahead and Mix 0% produces zero dry jump.
        device->setParam(5, 0.5f);  // OTT
        device->setParam(0, 1.0f);  // Depth 100%
        device->setParam(6, 0.5f);  // 5 ms lookahead
        device->setParam(12, 0.0f); // Mix 0%
        device->setParam(58, 1.0f); // Mid On
        device->setSampleRate(48000, frames);
        step(0.25f, 10);
        device->setParam(58, 0.0f); // Mid Off while delay holds samples
        samples.fill(0.25f);
        device->process(samples.data(), frames);
        for (float v : samples) CHECK(std::abs(v - 0.25f) < 1e-3f);

        // 5. Left-only signal in linked OTT lights only Left input bar (Right stays silent).
        device->setParam(58, 1.0f);
        device->setParam(6, 0.0f);
        device->setParam(12, 1.0f);
        device->setParam(60, 1.0f); // Stereo Link 100%
        device->setSampleRate(48000, frames);
        for (int blk = 0; blk < 20; ++blk) {
            for (int i = 0; i < frames; ++i) {
                samples[static_cast<size_t>(i * 2)] = 0.3f;
                samples[static_cast<size_t>(i * 2 + 1)] = 0.0f;
            }
            device->process(samples.data(), frames);
        }
        float stScope[38]{};
        REQUIRE(device->scopeRead(stScope, 38) == 38);
        CHECK(stScope[27] > -20.0f);  // Mid In L active
        CHECK(stScope[30] < -100.0f); // Mid In R silent

        // 6. Lowering Stereo Link from 100% after sustained linked Peak compression must not raise R.
        device->setParam(5, 0.0f);       // Peak
        device->setParam(60, 1.0f);      // Stereo Link 100% (hits fast path)
        device->setParam(mid + 0, 0.5f); // −30 dB
        device->setParam(mid + 1, 1.0f); // ∞:1
        device->setParam(mid + 11, 0.0f);
        device->setParam(belowOn, 0.0f);
        device->setSampleRate(48000, frames);
        step(0.5f, 30);
        const float linkedR = std::abs(samples.back());
        device->setParam(60, 0.0f); // unlink immediately
        samples.fill(0.5f);
        device->process(samples.data(), frames);
        float maxUnlinkedR = 0.0f;
        for (int i = 0; i < frames; ++i)
            maxUnlinkedR = std::max(maxUnlinkedR, std::abs(samples[static_cast<size_t>(i * 2 + 1)]));
        CHECK(maxUnlinkedR <= linkedR * 1.15f);
    }
}

} // namespace
