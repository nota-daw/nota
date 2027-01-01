// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// End-to-end C ABI verification tests for `libnota_engine` (`modules/c_abi/`).

#include "nota/nota_engine.h"
#include <algorithm>
#include <nota/math/Constants.h>

#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <limits>
#include <memory>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

double bufferRms(const std::vector<float>& buf) {
    if (buf.empty()) return 0.0;
    double sum = 0.0;
    for (float s : buf) sum += static_cast<double>(s) * static_cast<double>(s);
    return std::sqrt(sum / static_cast<double>(buf.size()));
}

TEST_CASE("C ABI: Lifecycle transport and self-tests") {
    SECTION("Self-tests") {
        CHECK((nota_engine_version() != nullptr && std::strlen(nota_engine_version()) > 0));
        CHECK(nota_asio_selftest() == 1);
    }

    SECTION("Lifecycle") {
        NotaEngine* eng = nota_engine_create();
        REQUIRE(eng != nullptr);
        CHECK(nota_engine_preset_tag_selftest(eng) == 1);
        CHECK(nota_midi_port_count(eng) >= 0);
        nota_engine_destroy(eng);
    }

    SECTION("Transport and sections") {
        NotaEngine* eng = nota_engine_create();
        REQUIRE(eng != nullptr);

        CHECK(nota_transport_set_bpm(eng, 128.0) == NOTA_OK);
        std::vector<float> tmp(512, 0.0f);
        CHECK(nota_engine_render_offline_at(eng, tmp.data(), 256, 48000.0) == NOTA_OK);
        CHECK_THAT(nota_transport_bpm(eng), Catch::Matchers::WithinAbs(128.0, 1e-6));
        CHECK_THAT(nota_tempo_bpm_at(eng, 0.0), Catch::Matchers::WithinAbs(128.0, 1e-6));

        CHECK(nota_engine_set_pan_law(eng, 1, 0) == NOTA_OK);
        CHECK(nota_engine_pan_law(eng) == 1);

        const NotaSection sections[2] = {
            {0.0, 8.0, "Intro"},
            {8.0, 16.0, "Drop"},
        };
        CHECK(nota_engine_set_sections(eng, sections, 2, 0) == NOTA_OK);
        CHECK(nota_engine_section_count(eng) == 2);
        CHECK(std::strcmp(nota_engine_section_name(eng, 0), "Intro") == 0);
        CHECK(std::strcmp(nota_engine_section_name(eng, 1), "Drop") == 0);
        CHECK_THAT(nota_engine_section_start(eng, 1), Catch::Matchers::WithinAbs(8.0, 1e-6));
        CHECK_THAT(nota_engine_section_length(eng, 1), Catch::Matchers::WithinAbs(16.0, 1e-6));

        nota_engine_destroy(eng);
    }
}

TEST_CASE("C ABI: Sounding notes of nothing are empty") {
    uint64_t bits[2] = {~uint64_t{0}, ~uint64_t{0}};
    CHECK(nota_track_sounding_notes(nullptr, 1, bits) == 0);
    CHECK((bits[0] | bits[1]) == 0);

    NotaEngine* eng = nota_engine_create();
    REQUIRE(eng != nullptr);
    CHECK(nota_track_sounding_notes(eng, 1, nullptr) == 0);
    bits[0] = bits[1] = ~uint64_t{0};
    CHECK(nota_track_sounding_notes(eng, 987654, bits) == 0);
    CHECK((bits[0] | bits[1]) == 0);
    nota_engine_destroy(eng);
}

TEST_CASE("C ABI: CV topology writes both buffers together") {
    std::unique_ptr<NotaEngine, decltype(&nota_engine_destroy)> engine(nota_engine_create(), nota_engine_destroy);
    REQUIRE(engine != nullptr);
    const int32_t track = nota_engine_add_volt_synth_track(engine.get());
    REQUIRE(track > 0);
    const int32_t mod = nota_track_add_modulator(engine.get(), track, 4); // Macro
    const int32_t gain = nota_track_add_builtin_device(engine.get(), track, 4);
    REQUIRE(mod >= 0);
    REQUIRE(gain >= 0);
    REQUIRE(nota_track_add_cv_link(engine.get(), track, mod, gain, 0) >= 0);

    NotaCvTopologyLink link{};
    NotaCvTopologyModulator source{};
    NotaCvTopologySize size{};
    for (int32_t cap = 0; cap <= 1; ++cap) {
        nota_routing_cv_topology(engine.get(), &link, cap, &source, 1 - cap, &size);
        CHECK(size.links == 1);
        CHECK(size.modulators == 1);
        CHECK(link.identity == 0);
        CHECK(source.endpoint.identity == 0);
    }

    nota_routing_cv_topology(engine.get(), &link, 1, &source, 1, &size);
    CHECK(link.identity == nota_routing_cv_id(engine.get(), track, 0));
    CHECK(link.identity != 0);
    CHECK(source.endpoint.id == mod);
    CHECK(source.endpoint.track == track);
    CHECK(link.source.identity.object == source.endpoint.identity);
    CHECK(link.target.slot == gain);
    CHECK(link.target.parameter == 0);
    uint8_t ports = 0;
    CHECK(nota_routing_cv_parameter_ports(engine.get(), &link.target, 0, &ports, 1) > 0);
    CHECK(ports == 3); // CV input and output
}

TEST_CASE("C ABI: Render preset surfaces and Aurora") {
    SECTION("Preset surfaces") {
        NotaEngine* eng = nota_engine_create();
        REQUIRE(eng != nullptr);

        const int32_t voltTrack = nota_engine_add_volt_synth_track(eng);
        CHECK(voltTrack > 0);

        // Verify preset tag surfaces: 0 = Audio FX, 1 = Instrument, 2 = MIDI FX.
        const int32_t midiFxIdx = nota_track_add_midi_effect(eng, voltTrack, 1);
        const int32_t fxIdx = nota_track_add_builtin_device(eng, voltTrack, 1);
        CHECK(midiFxIdx >= 0);
        CHECK(fxIdx >= 0);

        CHECK(std::strlen(nota_device_name(eng, voltTrack, -1)) > 0);
        CHECK(std::strlen(nota_device_name(eng, voltTrack, fxIdx)) > 0);

        const int32_t instTag = nota_track_device_set_preset_tag(eng, voltTrack, 1, 0, "inst.p", "Inst", nullptr, 0);
        const int32_t fxTag = nota_track_device_set_preset_tag(eng, voltTrack, 0, fxIdx, "fx.p", "FX", nullptr, 0);
        const int32_t mfxTag =
            nota_track_device_set_preset_tag(eng, voltTrack, 2, midiFxIdx, "mfx.p", "MFX", nullptr, 0);
        CHECK((instTag > 0 && fxTag > 0 && mfxTag > 0));
        CHECK(nota_track_device_preset_tag(eng, voltTrack, 1, 0) == instTag);
        CHECK(nota_track_device_preset_tag(eng, voltTrack, 0, fxIdx) == fxTag);
        CHECK(nota_track_device_preset_tag(eng, voltTrack, 2, midiFxIdx) == mfxTag);
        CHECK(nota_track_device_preset_modified(eng, voltTrack, 1, 0) == 0);

        nota_engine_destroy(eng);
    }

    SECTION("Aurora table") {
        NotaEngine* eng = nota_engine_create();
        REQUIRE(eng != nullptr);

        const int32_t voltTrack = nota_engine_add_volt_synth_track(eng);
        CHECK(voltTrack > 0);

        // Non-Aurora track must return 0 for aurora_table_info.
        NotaAuroraTableInfo nonAuroraInfo{};
        CHECK(nota_track_aurora_table_info(eng, voltTrack, 0, &nonAuroraInfo) == 0);

        // Aurora track: build single-frame wavetable, install, inspect info & state sizing.
        const int32_t auroraTrack = nota_engine_add_wavetable_synth_track(eng);
        CHECK(auroraTrack > 0);

        std::vector<float> frame(2048, 0.0f);
        for (size_t i = 0; i < frame.size(); ++i)
            frame[i] = std::sin(static_cast<float>(i) * nota::math::tau<float> / 2048.0f) * 0.5f;
        NotaAuroraTable* table = nullptr;
        CHECK(nota_aurora_table_from_frames(frame.data(), 1, "Sine", 1, &table) == NOTA_AURORA_OK);
        REQUIRE(table != nullptr);
        CHECK(nota_track_aurora_set_table(eng, auroraTrack, 0, table, 0) == 1);
        nota_aurora_table_free(table);

        NotaAuroraTableInfo auroraInfo{};
        CHECK(nota_track_aurora_table_info(eng, auroraTrack, 0, &auroraInfo) == 1);
        CHECK(auroraInfo.frames == 1);
        const int32_t stateBytes = nota_track_aurora_state(eng, auroraTrack, 1, nullptr, 0);
        CHECK(stateBytes > 0);
        std::vector<uint8_t> smallBuf(static_cast<size_t>(stateBytes > 1 ? stateBytes - 1 : 0), 0xAAu);
        if (!smallBuf.empty()) {
            CHECK((nota_track_aurora_state(
                       eng, auroraTrack, 1, smallBuf.data(), static_cast<int32_t>(smallBuf.size())) == stateBytes &&
                   smallBuf[0] == 0xAAu));
        }
        std::vector<uint8_t> fullBuf(static_cast<size_t>(stateBytes), 0u);
        CHECK(nota_track_aurora_state(eng, auroraTrack, 1, fullBuf.data(), stateBytes) == stateBytes);

        nota_engine_destroy(eng);
    }

    SECTION("Offline render and meters") {
        NotaEngine* eng = nota_engine_create();
        REQUIRE(eng != nullptr);

        const int32_t voltTrack = nota_engine_add_volt_synth_track(eng);
        CHECK(voltTrack > 0);

        // The legacy engine also held the Aurora track created by its Aurora block;
        // read_track_meters needs it for meterCount >= 2.
        CHECK(nota_engine_add_wavetable_synth_track(eng) > 0);

        // Sequence a note and render offline; verify non-silent audio and track/master meters.
        const int32_t clip = nota_track_add_midi_clip(eng, voltTrack, 0.0, 4.0);
        CHECK(clip >= 0);
        const NotaNoteData note{60, 0.0, 2.0, 0.9f, 0, 0, 0};
        CHECK(nota_clip_set_notes(eng, voltTrack, clip, &note, 1) == NOTA_OK);

        CHECK(nota_engine_set_offline_render(nullptr, 1, 48000.0) == NOTA_ERR_INVALID_ARG);
        CHECK(nota_engine_set_offline_render(eng, 1, -1.0) == NOTA_ERR_INVALID_ARG);
        CHECK(nota_engine_set_offline_render(eng, 1, std::numeric_limits<double>::quiet_NaN()) == NOTA_ERR_INVALID_ARG);
        CHECK(nota_engine_set_offline_render(eng, 1, 48000.0) == NOTA_OK);
        CHECK(nota_engine_set_offline_render(eng, 1, 48000.0) == NOTA_OK);
        CHECK(nota_engine_set_offline_render(eng, 0, 0.0) == NOTA_OK);

        CHECK(nota_transport_seek(eng, 0.0) == NOTA_OK);
        CHECK(nota_transport_play(eng) == NOTA_OK);
        std::vector<float> audio(2 * 4096, 0.0f);
        CHECK(nota_engine_render_offline_at(eng, audio.data(), 4096, 48000.0) == NOTA_OK);
        CHECK(bufferRms(audio) > 1e-4);

        NotaMeter masterMeter{};
        CHECK((nota_engine_master_meter(eng, &masterMeter) == NOTA_OK && masterMeter.peak_l > 0.0f));
        NotaTrackMeterEntry entries[8]{};
        const int32_t meterCount = nota_engine_read_track_meters(eng, entries, 8);
        CHECK(meterCount >= 2);
        CHECK(nota_session_slot_state(eng, voltTrack, 0) == 0);
        CHECK(nota_engine_session_pass_spans(eng, nullptr, 0) >= 0);

        CHECK(nota_transport_stop(eng) == NOTA_OK);
        nota_engine_destroy(eng);
    }
}

TEST_CASE("C ABI: Audition rig") {
    NotaAudition* rig = nota_audition_create(48000.0);
    REQUIRE(rig != nullptr);
    CHECK(nota_audition_set_instrument(rig, 6) == 1);
    const NotaAuditionNote note{0.0, 0.25, 60, 0.8f};
    const int64_t rendered = nota_audition_render(rig, &note, 1, 120.0, 0.5, 0.25, 0);
    CHECK(rendered > 0);
    float peaks[32]{};
    CHECK(nota_audition_peaks(rig, peaks, 16) > 0);
    nota_audition_destroy(rig);
}

TEST_CASE("C ABI: Plugin formats and per-format scan paths") {
    const auto tmp = std::filesystem::temp_directory_path() / "nota_c_abi_plugin_formats_test";
    std::filesystem::remove_all(tmp);
    std::filesystem::create_directories(tmp);
    nota_set_data_dir(tmp.string().c_str());

    SECTION("Plugin formats") {
        const int32_t fmtCount = nota_pluginhost_format_count();
        CHECK(fmtCount >= 2);
        bool sawVst3 = false;
        bool sawVst2 = false, sawClap = false;
        for (int32_t i = 0; i < fmtCount; ++i) {
            const char* id = nota_pluginhost_format_id(i);
            CHECK(id != nullptr);
            if (id != nullptr) {
                const std::string s(id);
                if (s == "VST3") {
                    sawVst3 = true;
                    CHECK(nota_pluginhost_format_is_file_based(id) == 1);
                }
                if (s == "CLAP") sawClap = nota_pluginhost_format_is_file_based(id) == 1;
                if (s == "VST2") {
                    sawVst2 = true;
                    CHECK(nota_pluginhost_format_is_file_based(id) == 1);
                }
                CHECK(nota_pluginhost_format_display_name(id) != nullptr);
            }
        }
        CHECK((sawVst3 && sawVst2 && sawClap));
        CHECK(nota_pluginhost_format_id(fmtCount) == nullptr);
    }

    SECTION("Scan paths") {
        const std::string extraVst2 = (tmp / "custom-vst2").string();
        std::filesystem::create_directories(extraVst2);
        const int32_t vst3Before = nota_pluginhost_scan_path_count_for("VST3");
        const int32_t vst2Before = nota_pluginhost_scan_path_count_for("VST2");
        CHECK(nota_pluginhost_add_scan_path_for("VST2", extraVst2.c_str()) == NOTA_OK);
        CHECK(nota_pluginhost_scan_path_count_for("VST2") == vst2Before + 1);
        CHECK(nota_pluginhost_scan_path_count_for("VST3") == vst3Before);
        CHECK(nota_pluginhost_add_scan_path_for("CLAP", extraVst2.c_str()) == NOTA_OK);
        CHECK(nota_pluginhost_add_scan_path_for("unknown", extraVst2.c_str()) == NOTA_ERR_INVALID_ARG);
    }

    std::filesystem::remove_all(tmp);
}

TEST_CASE("C ABI: Device param flags") {
    NotaEngine* eng = nota_engine_create();
    REQUIRE(eng != nullptr);

    const int32_t t = nota_engine_add_audio_track(eng);
    const int32_t eq = nota_track_add_builtin_device(eng, t, 0);     // EQ-8
    const int32_t color = nota_track_add_builtin_device(eng, t, 27); // Color
    CHECK((t > 0 && eq >= 0 && color >= 0));

    auto findParam = [&](int32_t dev, const char* target) -> int32_t {
        const int32_t n = nota_device_param_count(eng, t, dev);
        for (int32_t i = 0; i < n; ++i)
            if (std::strcmp(nota_device_param_name(eng, t, dev, i), target) == 0) return i;
        return -1;
    };

    const int32_t eqView = findParam(eq, "View");
    const int32_t eqLabels = findParam(eq, "Labels");
    const int32_t eqSolo = findParam(eq, "Solo Band");
    const int32_t eqCollision = findParam(eq, "Collision");
    const int32_t eqOut = findParam(eq, "Output");
    CHECK(nota_device_param_flags(eng, t, eq, eqView) == NOTA_PARAM_EDITOR_VIEW);
    CHECK(nota_device_param_flags(eng, t, eq, eqLabels) == NOTA_PARAM_DISPLAY_STATE);
    CHECK(nota_device_param_flags(eng, t, eq, eqSolo) == (NOTA_PARAM_DISPLAY_STATE | NOTA_PARAM_NO_PRESET));
    CHECK(nota_device_param_flags(eng, t, eq, eqCollision) == NOTA_PARAM_DISPLAY_STATE);
    CHECK(nota_device_param_flags(eng, t, eq, findParam(eq, "Phase Mode")) == NOTA_PARAM_CONFIG);
    CHECK(nota_device_param_flags(eng, t, eq, findParam(eq, "Linear Quality")) == NOTA_PARAM_CONFIG);
    CHECK(nota_device_param_flags(eng, t, eq, eqOut) == NOTA_PARAM_SOUND);
    CHECK(nota_builtin_device_param_flags(eng, 0, eqLabels) == NOTA_PARAM_DISPLAY_STATE);

    nota_track_device_set_preset_tag(eng, t, 0, eq, "eq.test", "EQ Test", nullptr, 0);
    nota_device_set_param(eng, t, eq, eqLabels, 0.0f);
    nota_device_set_param(eng, t, eq, eqCollision, 1.0f);
    nota_device_set_param(eng, t, eq, eqSolo, 1.0f);
    CHECK(nota_track_device_preset_modified(eng, t, 0, eq) == 0);

    const int32_t colFft = findParam(color, "FFT size");
    const int32_t colGate = findParam(color, "Gate");
    const int32_t colPre = findParam(color, "Pre enabled");
    CHECK(nota_device_param_flags(eng, t, color, colFft) == (NOTA_PARAM_CONFIG | NOTA_PARAM_NO_PRESET));
    CHECK(nota_device_param_flags(eng, t, color, colGate) == NOTA_PARAM_CONFIG);
    CHECK(nota_builtin_device_param_flags(eng, 27, colPre) == NOTA_PARAM_CONFIG);

    nota_engine_destroy(eng);
}

// One second of full-scale mono 16-bit samples.
std::string writeSteadyWav() {
    const auto path = std::filesystem::temp_directory_path() / "nota_c_abi_steady.wav";
    constexpr uint32_t rate = 48000, bytes = rate * 2;
    std::ofstream out(path, std::ios::binary);
    auto put = [&out](uint32_t v, int size) {
        for (int i = 0; i < size; ++i) out.put(static_cast<char>((v >> (8 * i)) & 0xff));
    };
    out << "RIFF";
    put(36 + bytes, 4);
    out << "WAVEfmt ";
    put(16, 4);
    put(1, 2);
    put(1, 2);
    put(rate, 4);
    put(rate * 2, 4);
    put(2, 2);
    put(16, 2);
    out << "data";
    put(bytes, 4);
    for (uint32_t i = 0; i < rate; ++i) put(16384, 2);
    return path.string();
}

TEST_CASE("C ABI: a sample's peaks by id") {
    NotaEngine* eng = nota_engine_create();
    REQUIRE(eng != nullptr);
    const std::string wav = writeSteadyWav();
    const int32_t track = nota_engine_add_audio_track(eng);
    REQUIRE(nota_track_add_audio_clip(eng, track, wav.c_str(), 0.0) == 0);
    NotaAudioClipInfo clip{};
    REQUIRE(nota_track_get_audio_clip_info(eng, track, 0, &clip) == 1);

    // Few points come from the peak table, more points than frames from the samples themselves.
    for (const int32_t points : {8, 1024, 100000}) {
        std::vector<float> peaks(static_cast<size_t>(points) * 2, 9.0f);
        REQUIRE(nota_sample_peaks(eng, clip.sample_id, peaks.data(), points) == points);
        CHECK(std::all_of(peaks.begin(), peaks.end(), [](float v) { return std::abs(v - 0.5f) < 0.001f; }));
    }
    std::vector<float> none(16, 9.0f);
    CHECK(nota_sample_peaks(eng, 0, none.data(), 8) == 0);
    CHECK(nota_sample_peaks(eng, clip.sample_id, nullptr, 8) == 0);
    CHECK(nota_sample_peaks(nullptr, clip.sample_id, none.data(), 8) == 0);
    CHECK(none.front() == 9.0f);
    nota_engine_destroy(eng);
}

TEST_CASE("C ABI: Clip ADSR curves") {
    NotaEngine* eng = nota_engine_create();
    REQUIRE(eng != nullptr);
    const std::string wav = writeSteadyWav();
    const int32_t track = nota_engine_add_audio_track(eng);
    REQUIRE(nota_track_add_audio_clip(eng, track, wav.c_str(), 0.0) == 0);

    SECTION("a curve round-trips, is clamped, and needs a stage with length") {
        NotaClipAdsr in{0.5, 0.25, 0.0, 0.5f, 0.4f, -3.0f, 0.7f};
        REQUIRE(nota_clip_set_adsr(eng, track, 0, &in) == NOTA_OK);
        NotaClipAdsr out{};
        REQUIRE(nota_clip_get_adsr(eng, track, 0, &out) == 1);
        CHECK(out.attack_curve == 0.4f);
        CHECK(out.decay_curve == -1.0f);
        CHECK(out.release_curve == 0.0f);

        in.attack_curve = std::numeric_limits<float>::quiet_NaN();
        REQUIRE(nota_clip_set_adsr(eng, track, 0, &in) == NOTA_OK);
        REQUIRE(nota_clip_get_adsr(eng, track, 0, &out) == 1);
        CHECK(out.attack_curve == 0.0f);
    }

    SECTION("a positive release curve falls sooner than a straight one") {
        // 1 s at 120 BPM is two beats; the release takes the second one.
        auto levelAt = [&](float curve, double seconds) {
            const NotaClipAdsr a{0.0, 0.0, 1.0, 1.0f, 0.0f, 0.0f, curve};
            REQUIRE(nota_clip_set_adsr(eng, track, 0, &a) == NOTA_OK);
            std::vector<float> audio(static_cast<size_t>(48000) * 2);
            nota_transport_seek(eng, 0.0);
            nota_transport_play(eng);
            REQUIRE(nota_engine_render_offline_at(eng, audio.data(), 48000, 48000.0) == NOTA_OK);
            nota_transport_stop(eng);
            return std::abs(audio[static_cast<size_t>(seconds * 48000.0) * 2]);
        };
        const float straight = levelAt(0.0f, 0.75), sooner = levelAt(0.5f, 0.75), later = levelAt(-0.5f, 0.75);
        CHECK(straight > 0.05f);
        CHECK(sooner < straight * 0.5f);
        CHECK(later > straight * 1.5f);
        CHECK_THAT(levelAt(0.5f, 0.25), Catch::Matchers::WithinRel(levelAt(0.0f, 0.25), 1e-6f));
    }

    nota_engine_destroy(eng);
    std::filesystem::remove(wav);
}

} // namespace

#ifdef NOTA_TEST_CLAP_DIR
namespace {
void scanAcrossEngineLifetimes(bool scanFirst) {
    const auto dir =
        std::filesystem::temp_directory_path() / (scanFirst ? "nota-1596-scan-first" : "nota-1596-engine-first");
    std::filesystem::remove_all(dir);
    std::filesystem::create_directories(dir);
    nota_set_data_dir(dir.string().c_str());
    const auto scan = [] {
        REQUIRE(nota_pluginhost_scan_format(NOTA_TEST_SCANWORKER, "CLAP", NOTA_TEST_CLAP_DIR, 0) == 2);
    };
    using Handle = std::unique_ptr<NotaEngine, decltype(&nota_engine_destroy)>;
    if (scanFirst) scan();
    Handle first(nota_engine_create(), nota_engine_destroy);
    REQUIRE(first);
    if (!scanFirst) scan();
    Handle second(nota_engine_create(), nota_engine_destroy);
    REQUIRE(second);
    first.reset();
    const auto index = nota_pluginhost_index_of_id("CLAP:org.nota.probe.synth");
    REQUIRE(index >= 0);
    CHECK(nota_engine_add_plugin_instrument_track(second.get(), index) > 0);
    second.reset();
    CHECK(nota_pluginhost_plugin_count() == 2);
    nota_set_data_dir(nullptr);
    std::filesystem::remove_all(dir);
}
TEST_CASE("Scan before engine creation") {
    scanAcrossEngineLifetimes(true);
}
TEST_CASE("Scan after engine creation") {
    scanAcrossEngineLifetimes(false);
}
} // namespace
#endif
