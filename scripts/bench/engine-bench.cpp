// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// engine-bench — measures one engine scenario through the public C ABI and prints
// one CSV row. Built and driven by scripts/bench-engine.sh, which links it against
// each engine build being compared (so it only uses functions every compared build
// exports — keep it to long-standing ABI).
//
//   engine-bench idle
//   engine-bench <audio|inst|bend|flux|consort|pentad|keyed|rack|ceiling|eq|dyneq|prism|cv> <tracks> <offline|rt|export> <clip.wav> [block]
//
// idle     — engine created, nothing playing: process CPU over 5 s (% of one core).
// audio    — <tracks> audio tracks, each a WAV clip + Reverb.
// inst     — <tracks> instrument tracks (Nota Synth), each a MIDI clip of chords.
// bend     — the same chords with a dense per-note pitch curve.
// flux     — the same chords on Nota Flux tracks (its control runs on a 64-frame grid).
// consort / pentad — sparse notes with silent gaps and late note-ons in 64-frame blocks.
// keyed    — audio tracks as above; every track after the first also gets a Compressor keyed
//            off the first (sidechain pumping: the keyed tracks render after their key, #676).
// rack     — audio tracks with parallel chains and 2 ms compressor lookahead.
// ceiling  — audio tracks with Nota Ceiling in True Peak mode.
// eq       — audio tracks with Nota EQ-8 (4 active bands).
// dyneq    — audio tracks with Nota Dynamic EQ-8 (4 active dynamic bands).
// prism    — audio tracks with Nota Prism (active 3-band upward + downward dynamics, soft clip).
// cv       — audio tracks as in audio, each with an LFO modulating its Reverb (Modular CV
//            renders the graph on a 64-frame control grid).
// offline  — 10 s rendered back-to-back in <block>-frame blocks (default 512; a bounce).
// rt       — the same blocks paced like a <block> @ 48 kHz device callback, through
//            nota_engine_render_device_block when the build exports it (the callback's
//            own path), else nota_engine_render_offline (builds before it existed).
// export   — offline in <block>-frame chunks (default 8192, the app's AudioExporter and
//            TrackFreezer) with 2 ms between chunks, where the app encodes the last one.
//            wall_ms_per_s counts the render calls only.
//
// Row: scenario,tracks,mode,block,cpu_ms_per_s,wall_ms_per_s,cpu_pct,misses
// (per second of audio; misses = rt blocks that took longer than their buffer period;
// idle reports cpu_pct only).

#include "nota/nota_engine.h"

#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <thread>
#include <vector>

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#else
#include <dlfcn.h>
#include <sys/resource.h>
#endif

namespace {

#ifdef _WIN32
double processCpuSeconds() {
    FILETIME created{}, exited{}, kernel{}, user{};
    GetProcessTimes(GetCurrentProcess(), &created, &exited, &kernel, &user);
    auto seconds = [](const FILETIME& t) {
        return ((static_cast<unsigned long long>(t.dwHighDateTime) << 32) | t.dwLowDateTime) * 1e-7;
    };
    return seconds(kernel) + seconds(user);
}

void* engineSymbol(const char* name) {
    return reinterpret_cast<void*>(GetProcAddress(GetModuleHandleA("nota_engine.dll"), name));
}
#else
double processCpuSeconds() {
    rusage u{};
    getrusage(RUSAGE_SELF, &u);
    return u.ru_utime.tv_sec + u.ru_utime.tv_usec * 1e-6 + u.ru_stime.tv_sec + u.ru_stime.tv_usec * 1e-6;
}

void* engineSymbol(const char* name) {
    return dlsym(RTLD_DEFAULT, name);
}
#endif

int usage() {
    std::fprintf(stderr, "usage: engine-bench idle | engine-bench "
                         "<audio|inst|bend|flux|consort|pentad|keyed|rack|ceiling|eq|dyneq|prism|cv> "
                         "<tracks> <offline|rt|export> <clip.wav> [block]\n");
    return 2;
}

} // namespace

int main(int argc, char** argv) {
    if (argc < 2) return usage();
    const std::string scenario = argv[1];
    using Clock = std::chrono::steady_clock;

    NotaEngine* e = nota_engine_create();
    if (!e) return 1;

    if (scenario == "idle") {
        std::this_thread::sleep_for(std::chrono::seconds(1)); // let threads settle
        const double c0 = processCpuSeconds();
        const auto t0 = Clock::now();
        std::this_thread::sleep_for(std::chrono::seconds(5));
        const double wall = std::chrono::duration<double>(Clock::now() - t0).count();
        std::printf("idle,0,idle,,,,%.1f,\n", 100.0 * (processCpuSeconds() - c0) / wall);
        nota_engine_destroy(e);
        return 0;
    }

    if (argc < 5) return usage();
    const int tracks = std::atoi(argv[2]);
    const std::string mode = argv[3];
    const char* clip = argv[4];
    const bool sleepWake = scenario == "consort" || scenario == "pentad";
    if ((!sleepWake && scenario != "audio" && scenario != "inst" && scenario != "flux" && scenario != "keyed" &&
            scenario != "rack" && scenario != "ceiling" && scenario != "eq" && scenario != "dyneq" &&
            scenario != "prism" && scenario != "cv" && scenario != "bend") ||
        (mode != "offline" && mode != "rt" && mode != "export") || tracks <= 0)
        return usage();

    const int rate = 48000, seconds = 10;
    if (sleepWake) nota_transport_set_bpm(e, 120.0);

    int32_t expression = 0;
    if (scenario == "bend") {
        // Resolve on demand so older engines can still run the other scenarios.
        auto create = reinterpret_cast<decltype(&nota_note_expr_create)>(engineSymbol("nota_note_expr_create"));
        if (!create) return usage();
        std::vector<NotaExprPoint> points;
        for (int j = 0; j < 128; ++j) {
            const int phase = j % 32;
            points.push_back({0, j / 128.0f, (phase < 16 ? phase - 8 : 24 - phase) * 0.04f});
        }
        expression = create(e, points.data(), static_cast<int32_t>(points.size()));
        if (expression <= 0) return usage();
    }
    int32_t key = -1; // keyed: the first track
    for (int i = 0; i < tracks; ++i) {
        if (scenario == "audio" || scenario == "keyed" || scenario == "rack" || scenario == "ceiling" ||
            scenario == "eq" || scenario == "dyneq" || scenario == "prism" || scenario == "cv") {
            const int32_t t = nota_engine_add_audio_track(e);
            nota_track_add_audio_clip(e, t, clip, 0.0);
            if (scenario == "rack") {
                const int32_t rack = nota_track_add_builtin_device(e, t, 5);
                const int32_t chain = nota_rackdev_add_chain(e, t, rack, -1);
                const int32_t comp = nota_rackdev_add_chain_device(e, t, rack, chain, 1);
                nota_rackdev_chain_device_param_set(e, t, rack, chain, comp, 7, 2.0f);
                nota_rackdev_set_drywet(e, t, rack, 0.5f);
            } else if (scenario == "ceiling") {
                const int32_t limiter = nota_track_add_builtin_device(e, t, 14);
                nota_device_set_param(e, t, limiter, 7, 1.0f);
            } else if (scenario == "eq") {
                const int32_t eq = nota_track_add_builtin_device(e, t, 0);
                const int types[4] = {0, 1, 2, 4};
                const float freqs[4] = {80.0f, 220.0f, 1200.0f, 6500.0f};
                const float gains[4] = {0.0f, 3.0f, -4.0f, 2.0f};
                const float qs[4] = {0.707f, 0.707f, 1.8f, 0.707f};
                for (int b = 0; b < 4; ++b) {
                    const int o = b * 5;
                    nota_device_set_param(e, t, eq, o + 0, 1.0f);
                    nota_device_set_param(e, t, eq, o + 1, static_cast<float>(types[b]));
                    nota_device_set_param(e, t, eq, o + 2, freqs[b]);
                    nota_device_set_param(e, t, eq, o + 3, gains[b]);
                    nota_device_set_param(e, t, eq, o + 4, qs[b]);
                }
            } else if (scenario == "dyneq") {
                const int32_t dyn = nota_track_add_builtin_device(e, t, 13);
                const float freqs[4] = {120.0f, 650.0f, 2400.0f, 7200.0f};
                for (int b = 0; b < 4; ++b) {
                    const int o = b * 10;
                    nota_device_set_param(e, t, dyn, o + 0, 1.0f);
                    nota_device_set_param(e, t, dyn, o + 1, 2.0f); // Bell
                    nota_device_set_param(e, t, dyn, o + 2, freqs[b]);
                    nota_device_set_param(e, t, dyn, o + 3, 0.0f);
                    nota_device_set_param(e, t, dyn, o + 4, 1.2f);
                    nota_device_set_param(e, t, dyn, o + 5, 1.0f); // DynAbove
                    nota_device_set_param(e, t, dyn, o + 6, -28.0f);
                    nota_device_set_param(e, t, dyn, o + 7, -6.0f);
                    nota_device_set_param(e, t, dyn, o + 8, 10.0f);
                    nota_device_set_param(e, t, dyn, o + 9, 120.0f);
                }
            } else if (scenario == "prism") {
                const int32_t prism = nota_track_add_builtin_device(e, t, 21);
                nota_device_set_param(e, t, prism, 8, 1.0f); // Soft Clip
                for (int b = 0; b < 3; ++b) {
                    const int o = 13 + b * 13;
                    nota_device_set_param(e, t, prism, o + 0, 0.55f); // Above Thresh
                    nota_device_set_param(e, t, prism, o + 1, 0.88f); // Above Ratio
                    nota_device_set_param(e, t, prism, o + 5, 1.0f);  // Below On
                    nota_device_set_param(e, t, prism, o + 6, 0.52f); // Below Thresh
                    nota_device_set_param(e, t, prism, o + 7, 0.0f);  // Below Ratio (4:1 lift)
                }
            } else {
                const int32_t reverb = nota_track_add_builtin_device(e, t, 2); // Reverb
                if (scenario == "cv") {
                    const int32_t lfo = nota_track_add_modulator(e, t, 0);
                    nota_track_modulator_set(e, t, lfo, 2, 0.5f + 0.1f * static_cast<float>(i % 8)); // rate Hz
                    nota_track_add_cv_link(e, t, lfo, reverb, 0);
                }
            }
            if (scenario == "keyed") {
                if (i == 0) key = t;
                else
                    nota_device_set_sidechain_source(e, t, nota_track_add_builtin_device(e, t, 1), key); // Compressor
            }
        } else if (sleepWake) {
            const int32_t t =
                scenario == "consort" ? nota_engine_add_consort_track(e) : nota_engine_add_pentad_track(e);
            const int32_t c = nota_track_add_midi_clip(e, t, 0.0, 32.0);
            std::vector<NotaNoteData> notes;
            // At 120 BPM and 48 kHz, each even beat starts on a 64-frame boundary.
            constexpr double lateOffsetBeats = 58.0 / (rate / 2);
            for (int beat = 4; beat < 32; beat += 4) {
                NotaNoteData note{};
                note.pitch = 46 + (i % 12);
                note.start_beat = beat + lateOffsetBeats;
                note.length_beats = 0.25;
                note.velocity = 0.38f;
                notes.push_back(note);
            }
            nota_clip_set_notes(e, t, c, notes.data(), static_cast<int32_t>(notes.size()));
        } else {
            const int32_t t =
                scenario == "flux" ? nota_engine_add_flux_synth_track(e) : nota_engine_add_instrument_track(e);
            const int32_t c = nota_track_add_midi_clip(e, t, 0.0, 32.0);
            std::vector<NotaNoteData> notes;
            for (int beat = 0; beat < 32; ++beat)
                for (int k : {0, 4, 7}) { // a triad on every beat, root moving with the track
                    NotaNoteData n;
                    std::memset(&n, 0, sizeof n);
                    n.pitch = 48 + (i % 12) + k;
                    n.start_beat = beat;
                    n.length_beats = 0.9;
                    n.velocity = 0.8f;
                    n.expr_id = expression;
                    notes.push_back(n);
                }
            nota_clip_set_notes(e, t, c, notes.data(), (int32_t)notes.size());
        }
    }

    const bool chunked = mode == "export";
    const int block = argc > 5 ? std::atoi(argv[5]) : chunked ? 8192 : 512;
    if (block <= 0) return usage();
    std::vector<float> buf((size_t)block * 2);
    nota_engine_render_offline_at(e, buf.data(), block, rate); // prepares every node at the rate
    nota_transport_play(e);

    const bool paced = mode == "rt";
    using RenderFn = NotaResult (*)(NotaEngine*, float*, int32_t);
    RenderFn render = nota_engine_render_offline;
    if (paced)
        if (void* f = engineSymbol("nota_engine_render_device_block")) render = (RenderFn)f;
    const double periodS = (double)block / rate;
    int misses = 0;
    const double c0 = processCpuSeconds();
    const auto t0 = Clock::now();
    auto next = t0;
    double rendering = 0;
    for (int f = 0; f < seconds * rate; f += block) {
        const auto b0 = Clock::now();
        render(e, buf.data(), block);
        const double took = std::chrono::duration<double>(Clock::now() - b0).count();
        rendering += took;
        if (took > periodS) ++misses;
        if (chunked) std::this_thread::sleep_for(std::chrono::milliseconds(2));
        if (paced) {
            next += std::chrono::microseconds((int64_t)block * 1000000 / rate);
            std::this_thread::sleep_until(next);
        }
    }
    const double wall = chunked ? rendering : std::chrono::duration<double>(Clock::now() - t0).count();
    const double cpu = processCpuSeconds() - c0;
    std::printf("%s,%d,%s,%d,%.1f,%.1f,%.1f,%d\n", scenario.c_str(), tracks, mode.c_str(), block,
        1000.0 * cpu / seconds, 1000.0 * wall / seconds, 100.0 * cpu / wall, paced ? misses : 0);
    nota_engine_destroy(e);
    return 0;
}
