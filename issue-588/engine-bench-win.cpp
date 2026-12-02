// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// engine-bench — measures one engine scenario through the public C ABI and prints
// one CSV row. Built and driven by scripts/bench-engine.sh, which links it against
// each engine build being compared (so it only uses functions every compared build
// exports — keep it to long-standing ABI).
//
//   engine-bench idle
//   engine-bench <audio|inst|keyed|rack|ceiling> <tracks> <offline|rt|export> <clip.wav> [block]
//
// idle     — engine created, nothing playing: process CPU over 5 s (% of one core).
// audio    — <tracks> audio tracks, each a WAV clip + Reverb.
// inst     — <tracks> instrument tracks (Nota Synth), each a MIDI clip of chords.
// keyed    — audio tracks as above; every track after the first also gets a Compressor keyed
//            off the first (sidechain pumping: the keyed tracks render after their key, #676).
// rack     — audio tracks with parallel chains and 2 ms compressor lookahead.
// ceiling  — audio tracks with Nota Ceiling in True Peak mode.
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

#define NOMINMAX
#include <windows.h>

namespace {

double processCpuSeconds() {
    FILETIME created{}, exited{}, kernel{}, user{};
    GetProcessTimes(GetCurrentProcess(), &created, &exited, &kernel, &user);
    auto seconds = [](FILETIME t) {
        return ((uint64_t{t.dwHighDateTime} << 32) | t.dwLowDateTime) * 1e-7;
    };
    return seconds(kernel) + seconds(user);
}

int usage() {
    std::fprintf(stderr, "usage: engine-bench idle | engine-bench <audio|inst|keyed|rack|ceiling> <tracks> "
                         "<offline|rt|export> <clip.wav> [block]\n");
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
    if ((scenario != "audio" && scenario != "inst" && scenario != "keyed" && scenario != "rack" &&
            scenario != "ceiling") ||
        (mode != "offline" && mode != "rt" && mode != "export") || tracks <= 0)
        return usage();

    int32_t key = -1; // keyed: the first track
    for (int i = 0; i < tracks; ++i) {
        if (scenario == "audio" || scenario == "keyed" || scenario == "rack" || scenario == "ceiling") {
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
            } else
                nota_track_add_builtin_device(e, t, 2); // Reverb
            if (scenario == "keyed") {
                if (i == 0) key = t;
                else
                    nota_device_set_sidechain_source(e, t, nota_track_add_builtin_device(e, t, 1), key); // Compressor
            }
        } else {
            const int32_t t = nota_engine_add_instrument_track(e);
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
                    notes.push_back(n);
                }
            nota_clip_set_notes(e, t, c, notes.data(), (int32_t)notes.size());
        }
    }

    const bool chunked = mode == "export";
    const int block = argc > 5 ? std::atoi(argv[5]) : chunked ? 8192 : 512, rate = 48000, seconds = 10;
    if (block <= 0) return usage();
    std::vector<float> buf((size_t)block * 2);
    nota_engine_render_offline_at(e, buf.data(), block, rate); // prepares every node at the rate
    if (argc > 6 && std::string(argv[6]) == "click") {
        nota_transport_set_metronome(e, 1);
        struct Marker { int32_t bar, numerator, denominator, clickCount; uint64_t clicks; int32_t gridCount; uint32_t grid; };
        using SetMeters = NotaResult (*)(NotaEngine*, const Marker*, int32_t);
        if (auto set = GetProcAddress(GetModuleHandleW(L"nota_engine.dll"), "nota_transport_set_meter_markers")) {
            const Marker meters[] = {{0, 4, 4, 0, 0, 0, 0}, {1, 7, 8, 7, 0x1556, 0, 0}};
            if (reinterpret_cast<SetMeters>(set)(e, meters, 2) != NOTA_OK) return 1;
        }
    }
    nota_transport_play(e);

    const bool paced = mode == "rt";
    using RenderFn = NotaResult (*)(NotaEngine*, float*, int32_t);
    RenderFn render = nota_engine_render_offline;
    if (paced)
        if (auto f = GetProcAddress(GetModuleHandleW(L"nota_engine.dll"), "nota_engine_render_device_block")) render = reinterpret_cast<RenderFn>(f);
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
