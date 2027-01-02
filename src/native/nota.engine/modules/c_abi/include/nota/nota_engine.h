/*
 * SPDX-License-Identifier: AGPL-3.0-only
 * Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
 *
 * nota.engine — public C ABI.
 *
 * This is the ONLY interface the managed (C#) side is allowed to call.
 * Rules for this boundary (see ARCHITECTURE.md):
 *   - Pure C ABI (extern "C"), no C++ types across the line.
 *   - Opaque handles as pointers.
 *   - UTF-8 for strings, plain structs for data.
 *   - No exceptions across the boundary — integer result codes only.
 */
#ifndef NOTA_ENGINE_H
#define NOTA_ENGINE_H

#include <stdint.h>

#if defined(_WIN32)
#define NOTA_API __declspec(dllexport)
#else
#define NOTA_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

/* Result codes returned across the boundary (never exceptions). */
typedef enum NotaResult {
    NOTA_OK = 0,
    NOTA_ERR_UNKNOWN = 1,
    NOTA_ERR_INVALID_ARG = 2,
    NOTA_ERR_AUDIO_DEVICE = 3,
    NOTA_ERR_ALREADY_RUNNING = 4,
    NOTA_ERR_NOT_RUNNING = 5
} NotaResult;

/* Opaque engine handle. */
typedef struct NotaEngine NotaEngine;

/* A MIDI note, as exchanged with the UI (Piano Roll). Times are in beats,
 * relative to the containing clip's start. */
typedef struct NotaNoteData {
    int32_t pitch;     /* 0..127 */
    double start_beat; /* relative to clip start */
    double length_beats;
    float velocity;          /* 0..1 */
    int32_t expr_id;         /* recorded MPE (nota_note_expr_*), 0 = none. Keep it when you move,
                            * copy or resize the note — the expression travels with it. */
    int32_t articulation_id; /* stable articulation id in the track's articulation map, 0 = none.
                              * Keep it when you move, copy or resize the note. */
    int32_t muted;           /* 0 = audible, 1 = muted */
} NotaNoteData;

/* One breakpoint of a note's recorded expression (MPE). dim: 0 bend (semitones), 1 pressure
 * 0..1, 2 slide 0..1; beat is the offset from the note's start. Stored-only fields:
 * 4 route (channel | range << 5 | (CC + 1) << 12, channel 0 MPE, CC -1 pitch wheel),
 * 5..8 vibrato/attack/release/drift (semitones), 9 editor settings (beat = field index). */
typedef struct NotaExprPoint {
    int32_t dim;
    float beat;
    float value;
} NotaExprPoint;

/* A parameter-automation breakpoint (M9). `value` is in the target's native
 * units (volume ~0..2, pan -1..1, device param in its min..max). Sorted by beat.
 * `curve` (M9-D) shapes the segment to the next point: 0 linear, [-1,1]. */
typedef struct NotaAutomationPoint {
    double beat;
    float value;
    float curve;
} NotaAutomationPoint;

typedef struct NotaTempoMappingPreview {
    double seconds;
    double minimum_seconds;
    double maximum_seconds;
    double bpm_before;
    double bpm_after;
} NotaTempoMappingPreview;

/* Track summary for the Arrangement View (M4). */
typedef struct NotaTrackInfo {
    int32_t id;
    int32_t type; /* 0 = audio, 1 = instrument, 2 = return bus (M6-1), 3 = group */
    int32_t clip_count;
    int32_t muted;
    int32_t soloed;
    int32_t armed;
    float volume;
    float pan;
    int32_t group_id; /* parent group track id, or -1 (top-level) */
} NotaTrackInfo;

/* Clip geometry on the timeline (M4). length_beats for audio is derived from the
 * source length at the current tempo (audio is not warped). */
typedef struct NotaClipInfo {
    double start_beat;
    double length_beats;
    int32_t kind;   /* 0 = audio, 1 = midi */
    int32_t active; /* 1 = plays, 0 = deactivated (key 0): stays on the timeline but silent */
} NotaClipInfo;

/* Full audio-clip geometry for project save (M7-6b). sample_id identifies the
 * decoded buffer (0 = none); length_frames == 0 means "to end of sample". */
typedef struct NotaAudioClipInfo {
    double start_beat;
    double source_offset_frames;
    int64_t length_frames;
    float gain;
    int64_t sample_id;
    float pitch_semitones;  /* varispeed transpose (M-audio-editor) */
    int32_t warp_enabled;   /* 0/1 */
    int32_t warp_mode;      /* WarpMode: 0 Beats,1 Tones,2 Texture,3 Complex,4 ComplexPro,5 RePitch */
    double warp_beats;      /* full warped material length in beats (0 when unwarped) */
    double warp_play_start; /* trimmed play window start (beats within the warp) */
    double warp_play_end;   /* trimmed play window end (0 = to warp_beats) */
    int32_t reversed;       /* 0/1: play the region back-to-front (non-destructive) */
} NotaAudioClipInfo;

typedef struct NotaRetainedAudioTiming {
    double original_start_beat;
    double flat_bpm;
    double start_seconds;
    double end_seconds;
} NotaRetainedAudioTiming;

/* -1 means absent. Pass null points to query the size of the original tempo lane. */
NOTA_API int32_t nota_clip_get_retained_audio_timing(const NotaEngine* engine, int32_t track_id, int32_t clip_index,
    NotaRetainedAudioTiming* out, NotaAutomationPoint* points, int32_t cap);
NOTA_API NotaResult nota_clip_restore_retained_audio_timing(NotaEngine* engine, int32_t track_id, int32_t clip_index,
    const NotaRetainedAudioTiming* timing, const NotaAutomationPoint* points, int32_t count);
NOTA_API int32_t nota_clip_retained_warp_peaks(const NotaEngine* engine, int32_t track_id, int32_t clip_index,
    double from, double to, float* peaks, int32_t count, float* rms);

/* One take of an audio loop recording (specs/067). Every take of a recording has a
 * loop-length buffer whose frame 0 sits at origin_beat; the pass recorded
 * [source_offset_frames, +length_frames) of it, which is [start_beat, +length_beats) on the
 * timeline at the current tempo. */
typedef struct NotaTakeInfo {
    int32_t id;     /* engine-unique; comp clips carry it (nota_clip_take_id) */
    int32_t number; /* "Take N" on its track, recording order */
    int32_t group;  /* the loop recording it came from */
    int32_t reserved;
    double origin_beat;
    double start_beat;
    double length_beats;
    double source_offset_frames;
    int64_t length_frames;
    int64_t sample_id; /* the take audio (nota_sample_read) */
} NotaTakeInfo;

/* Audio-clip ADSR amplitude shape, in played time (clip-local beats). Attack ramps
 * 0->1 from the clip start when a decay follows, and straight to the sustain level
 * when decay is 0 (a split clears that decay, and a rise to 1 would click). Decay
 * falls 1->sustain, sustain holds, release fades to 0 over the last release_beats
 * before the clip end (multiplying the ADS stage, so overlapping stages on a short
 * clip stay smooth). The default {0,0,0,1} is the identity: the sample plays its
 * full length at full level. Each stage bends like an automation segment: a curve of
 * -1..1, 0 = straight, positive reaching the stage's end level sooner. A stage of zero
 * length keeps no curve. */
typedef struct NotaClipAdsr {
    double attack_beats;
    double decay_beats;
    double release_beats;
    float sustain;      /* 0..1 linear gain */
    float attack_curve; /* -1..1, 0 = straight */
    float decay_curve;
    float release_curve;
} NotaClipAdsr;

/* Decoded-sample metadata (M7-6b). */
typedef struct NotaSampleInfo {
    int32_t channels;
    int64_t frames;
    double sample_rate;
} NotaSampleInfo;

/* Built-in Sampler settings for project save (M7-6b). */
typedef struct NotaSamplerInfo {
    int64_t sample_id;
    int32_t root_note;
    int32_t loop; /* 0/1 */
} NotaSamplerInfo;

/* Nota Mosaic loading state. state: 0 empty · 1 loading · 2 ready. disk_* count the files'
 * bytes on disk (progress), ram_bytes what the decoded samples take; missing = files that
 * didn't decode (not found / unsupported). serial changes whenever another program is set
 * (an edit, undo, a preset) — an editor re-reads the program text then. */
typedef struct NotaMosaicStatus {
    int32_t state;
    int32_t files_done;
    int32_t files_total;
    int32_t missing;
    int32_t zones;
    int32_t serial;
    int64_t disk_done;
    int64_t disk_total;
    int64_t ram_bytes;
} NotaMosaicStatus;

/* Captured audio session take for project save (M7-6b). */
typedef struct NotaSessionAudioSlot {
    int64_t sample_id;
    double length_beats;
    double source_offset_frames;
    int64_t length_frames;
    float gain;
} NotaSessionAudioSlot;

/* Session clip (slot) properties (Session P0). color is a track-palette index, -1 = the
 * track's colour. launch_mode: 0 Trigger, 1 Gate, 2 Toggle, 3 Repeat. quant_beats < 0 uses
 * the global launch quantum. follow_a/b: 0 None, 1 Stop, 2 Again, 3 Previous, 4 Next,
 * 5 First, 6 Last, 7 Any, 8 Other, 9 Jump (to jump_scene); chance_a/b are relative weights
 * 0..100; follow_beats 0 = after one pass. velocity_amount 0..1 scales the clip by the
 * launch velocity. follow_bypass 1 holds the clip's follow actions without changing them;
 * when it ends the action fires at the next multiple of the follow time since the clip's
 * follow count started, never as a catch-up (#499). */
typedef struct NotaSessionClipProps {
    int32_t color;
    int32_t launch_mode;
    double quant_beats;
    int32_t legato;
    int32_t loop;
    float velocity_amount;
    int32_t follow_a;
    int32_t follow_b;
    int32_t chance_a;
    int32_t chance_b;
    double follow_beats;
    int32_t jump_scene;
    int32_t follow_bypass;
} NotaSessionClipProps;

/* Scene row properties (Session P0). color: track-palette index, -1 = neutral. tempo > 0
 * and sig_num/sig_den > 0 are applied when the scene launches. follow = 1 launches the
 * next scene follow_beats after this one started. */
typedef struct NotaSceneProps {
    int32_t color;
    double tempo;
    int32_t sig_num;
    int32_t sig_den;
    int32_t follow;
    double follow_beats;
} NotaSceneProps;

/* Post-fader level meter reading over the last processed block (M6-2). Linear
 * amplitude 0..1 (peaks may hit 1.0 after the master clamp). */
typedef struct NotaMeter {
    float peak_l;
    float peak_r;
    float rms_l;
    float rms_r;
} NotaMeter;

/* Single track's post-fader level meter entry returned by nota_engine_read_track_meters. */
typedef struct NotaTrackMeterEntry {
    int32_t track_id;
    NotaMeter meter;
} NotaTrackMeterEntry;

/* Controls how built-in devices measure per-block CPU usage on the audio thread.
 * On-demand (default) skips OS clock reads whenever no device card or scope is observing. */
typedef enum NotaTelemetryMode {
    NOTA_TELEMETRY_ON_DEMAND = 0,
    NOTA_TELEMETRY_ALWAYS_OFF = 1,
    NOTA_TELEMETRY_ALWAYS_ON = 2
} NotaTelemetryMode;

/* Library version string, e.g. "0.2.5" (from nota.engine/VERSION). Never NULL. */
NOTA_API const char* nota_engine_version(void);

/* Create / destroy the engine. create() returns NULL on failure. */
NOTA_API NotaEngine* nota_engine_create(void);
NOTA_API void nota_engine_destroy(NotaEngine* engine);

/* --- Per-user data directory --------------------------------------------
 * Where audio.json / midi.json, the plugin catalog (plugins.xml) and scan
 * paths live. Set once at startup from the managed side (NotaPaths.DataDir)
 * before creating the engine or touching device config; NULL or "" clears the
 * override. The engine never infers platform paths itself — besides the
 * override only NOTA_DATA_DIR (tests) is honoured; unset means persistence is
 * off (loads return defaults, saves are skipped). The directory is created
 * best-effort. get returns the effective directory ("" when unset), UTF-8,
 * owned by the engine, valid until the next call. */
NOTA_API NotaResult nota_set_data_dir(const char* path_utf8);
NOTA_API const char* nota_get_data_dir(void);

/* Open the default CoreAudio output device and start the audio thread. */
NOTA_API NotaResult nota_engine_start(NotaEngine* engine);

/* Stop the audio thread and close the device. */
NOTA_API NotaResult nota_engine_stop(NotaEngine* engine);

/* M0 diagnostics: a test sine tone routed straight to the master output.
 * Both calls are lock-free and safe to call from the UI thread while the
 * audio thread is running (delivered via the command queue, AR-4/AR-8). */
NOTA_API NotaResult nota_engine_set_test_tone(NotaEngine* engine, int32_t enabled);
NOTA_API NotaResult nota_engine_set_frequency(NotaEngine* engine, float hz);

/* Current output sample rate (0 if not started). Informational. */
NOTA_API double nota_engine_sample_rate(const NotaEngine* engine);

/* 1 while the output device is open and the audio thread runs (between a successful
 * nota_engine_start and nota_engine_stop), else 0. Offline work that stops the backend
 * reads it first so it restarts only what was running. */
NOTA_API int32_t nota_engine_is_running(const NotaEngine* engine);

/* ---- Audio preview / audition (M7-4a) ------------------------------------
 * Decode a file and mix it into the live output without a track, for browser
 * auditioning. One preview at a time; needs the backend running to be heard. */
NOTA_API NotaResult nota_engine_preview_file(NotaEngine* engine, const char* path);
NOTA_API NotaResult nota_engine_stop_preview(NotaEngine* engine);
NOTA_API int32_t nota_engine_preview_active(const NotaEngine* engine);
/* Audition from start_seconds into the file. Re-auditioning the file already loaded
 * (a waveform seek, a replay) reuses its decoded buffer. */
NOTA_API NotaResult nota_engine_preview_file_at(NotaEngine* engine, const char* path, double start_seconds);
/* Loop the audition until stopped (1) or play it once (0). */
NOTA_API NotaResult nota_engine_set_preview_loop(NotaEngine* engine, int32_t on);
/* Audition level, linear gain (1 = unity), ramped over one block. */
NOTA_API NotaResult nota_engine_set_preview_gain(NotaEngine* engine, float gain);
/* Playhead of the audition in seconds into the file (last rendered block). */
NOTA_API double nota_engine_preview_position(const NotaEngine* engine);
/* The last n (≤ 4096) mono samples the preview voice played, oldest first — for a live
 * spectrum / scope under the browser player. Returns the count written. */
NOTA_API int32_t nota_engine_preview_scope(const NotaEngine* engine, float* out, int32_t n);

/* ---- Preset audition --------------------------------------------------------
 * A standalone chain (MIDI effects -> built-in instrument -> audio effects) that renders a
 * phrase offline into a buffer: not a track, never in the graph, so it is built, rendered
 * and destroyed on any worker thread. An effect-only rig plays a source (a demo loop or a
 * file) through its devices. The finished buffer is stored in the engine's audition cache
 * under a key (message thread) and played on the preview voice with preview_cached_at, so
 * loop / gain / position / scope work as for a sample.
 *   create -> set_instrument / add_device / add_midi_effect (+ params) -> render
 *   -> peaks -> nota_engine_audition_store (UI thread) -> destroy. */
typedef struct NotaAudition NotaAudition;
typedef struct NotaAuditionNote {
    double start_beat;
    double length_beats;
    int32_t pitch;  /* 0..127 */
    float velocity; /* 0..1 */
} NotaAuditionNote;
#define NOTA_AUDITION_ROLLING 1 /* the instrument sees a rolling transport (generative synths) */
NOTA_API NotaAudition* nota_audition_create(double sample_rate);
NOTA_API void nota_audition_destroy(NotaAudition* rig);
/* 1 = ok. Instrument kinds as nota_engine_set_track_builtin_instrument (no racks). */
NOTA_API int32_t nota_audition_set_instrument(NotaAudition* rig, int32_t kind);
/* Normalized value by plugin-param id; 1 = the id exists. */
NOTA_API int32_t nota_audition_instrument_param(NotaAudition* rig, const char* id, float value);
/* Appends a built-in audio effect / MIDI effect; returns its index or -1. */
NOTA_API int32_t nota_audition_add_device(NotaAudition* rig, int32_t kind);
NOTA_API int32_t nota_audition_device_param(NotaAudition* rig, int32_t index, const char* name, float value);
NOTA_API int32_t nota_audition_add_midi_effect(NotaAudition* rig, int32_t kind);
NOTA_API int32_t nota_audition_midi_param(NotaAudition* rig, int32_t index, const char* name, float value);
/* The Sampler's or Nota Grain's sample, played at its own pitch on root_note (NULL / "" =
 * the Sampler's procedural keys tone at C4; Grain keeps its built-in pad). */
NOTA_API int32_t nota_audition_set_sampler_sample(NotaAudition* rig, const char* path_utf8, int32_t root_note);
/* Nota Mosaic's program text; returns once its samples are loaded (1) or on failure (0). */
NOTA_API int32_t nota_audition_set_mosaic_program(NotaAudition* rig, const char* text_utf8);
/* The instrument's state blob, as nota_engine_set_plugin_state takes it for a built-in
 * instrument (e.g. a Nota Twin preset's patterns), after its params. 1 = applied. */
NOTA_API int32_t nota_audition_instrument_state(NotaAudition* rig, const uint8_t* data, int32_t size);
/* Effect source: a file (its first max_seconds), or a demo track mixed from part rigs that
 * were rendered first (add_source_from). cache_source normalizes the mix to target_peak and
 * keeps it process-wide under key; use_cached_source takes it back (0 = not cached). */
NOTA_API int32_t nota_audition_set_source_file(NotaAudition* rig, const char* path_utf8, double max_seconds);
NOTA_API int32_t nota_audition_add_source_from(NotaAudition* rig, const NotaAudition* part, float gain);
NOTA_API int32_t nota_audition_use_cached_source(NotaAudition* rig, const char* key);
NOTA_API int32_t nota_audition_cache_source(NotaAudition* rig, const char* key, float target_peak);
/* Kits (Drum Rack / Nota Rhythm): a pad instrument instead of a built-in one. A pad plays a
 * one-shot file on its note with gain, pan (-1..1) and a choke group (0 = none), through its
 * own effects. Returns the pad / device index or -1. */
NOTA_API int32_t nota_audition_use_kit(NotaAudition* rig);
NOTA_API int32_t nota_audition_kit_add_pad(
    NotaAudition* rig, int32_t note, const char* path_utf8, float gain, float pan, int32_t choke);
NOTA_API int32_t nota_audition_kit_pad_add_device(NotaAudition* rig, int32_t pad, int32_t kind);
NOTA_API int32_t nota_audition_kit_pad_device_param(
    NotaAudition* rig, int32_t pad, int32_t device, const char* name, float value);
/* Renders the notes (beats at bpm) for phrase_beats, then the tail until it falls silent or
 * max_tail_seconds pass. Returns frames rendered, or -1 (cancelled / nothing to play). */
NOTA_API int64_t nota_audition_render(NotaAudition* rig, const NotaAuditionNote* notes, int32_t count, double bpm,
    double phrase_beats, double max_tail_seconds, int32_t flags);
/* Any thread: makes a running render return -1 within one block. */
NOTA_API void nota_audition_cancel(NotaAudition* rig);
NOTA_API int32_t nota_audition_peaks(const NotaAudition* rig, float* out_min_max, int32_t max_points);
NOTA_API double nota_audition_seconds(const NotaAudition* rig);
/* Message thread: keep the rendered buffer under `key` (a small LRU). */
NOTA_API NotaResult nota_engine_audition_store(NotaEngine* engine, const NotaAudition* rig, const char* key);
NOTA_API int32_t nota_engine_audition_cached(const NotaEngine* engine, const char* key);
/* Plays the cached audition from start_seconds; 0 = not cached. */
NOTA_API int32_t nota_engine_preview_cached_at(NotaEngine* engine, const char* key, double start_seconds);

/* ---- xrun / dropout telemetry (M7-8) -------------------------------------
 * Running count of audio-device overloads/dropouts since launch. The UI polls
 * this each tick and surfaces a non-fatal message; playback never stops. */
NOTA_API int32_t nota_engine_xrun_count(const NotaEngine* engine);
NOTA_API int32_t nota_engine_xrun_selftest(NotaEngine* engine);
/* Device-free: a replaced engine graph is freed once two renders have finished after it
 * (engine stopped). */
NOTA_API int32_t nota_engine_graph_retire_selftest(NotaEngine* engine);

/* ---- parameter automation (M9) ------------------------------------------
 * Lanes are structural data on the track (snapshot + undo/redo, M6-6). A lane
 * targets track volume (target 0), pan (1), a built-in device param (2, with
 * device_index/param_index) or a send level (5, specs/072: device_index = the return bus
 * 0..3, values 0..1; deleting a return drops its bus's lanes and renumbers later buses).
 * Tempo (6, specs/099) is valid only on nota_engine_master_track_id(): values are BPM, clamped
 * to 20..300 on set; it is not a parameter but the project's tempo map, rebuilt from the lane
 * on every edit (set, live set, section/time edits) and restored with it by undo/redo;
 * A MIDI controller (7, specs/020) is valid on instrument tracks only: param_index = the
 * controller (0..127 CC, 128 pitch wheel −1..1, 129 channel pressure; data entry, NRPN/RPN and
 * channel-mode CCs refused), device_index -1, values in the controller's units (CCs 0..1). It
 * plays while the transport rolls, sent to the instrument when its value changes; where it has
 * points the clips' data for that controller is not played, and a take leaves it out of the
 * clip. With automation record on, moving that controller on an armed track writes the lane.
 * add/set/remove checkpoint undo. add returns the
 * lane index (an existing lane on the same target is reused, not duplicated).
 * get_points with out=NULL returns the point count. */
NOTA_API int32_t nota_engine_automation_selftest(NotaEngine* engine);
/* M9-D: device-free check of per-segment curvature shaping. */
NOTA_API int32_t nota_engine_automation_curve_selftest(NotaEngine* engine);
/* Instrument Rack: device-free check that parallel chains sum, mute silences, a
 * macro mapping drives a child param, and the blob round-trips. */
NOTA_API int32_t nota_engine_rack_selftest(NotaEngine* engine);
/* Audio Effect Rack: device-free check of pass-through, parallel summing, mute,
 * and blob round-trip. */
NOTA_API int32_t nota_engine_rack_device_selftest(NotaEngine* engine);
/* Drum Rack: device-free check that notes route only to the matching pad chain
 * and the pad note survives the blob round-trip. */
NOTA_API int32_t nota_engine_drum_rack_selftest(NotaEngine* engine);
/* Hosted plug-in instruments (#436): device-free check that an instrument taking timed
 * events renders once per block with every event at its sample offset, while a built-in
 * still renders in segments between events. */
NOTA_API int32_t nota_engine_timed_events_selftest(NotaEngine* engine);
/* Device-free self-test (specs/085): articulation scheduling block by block (map order, latching
 * dedupe, offsets and leads, momentary holds, chase on seek and loop wrap, seam releases, overflow)
 * and delivery ahead of the note on its channel. 0 = pass, else the number of the failed check. */
NOTA_API int32_t nota_engine_articulation_selftest(NotaEngine* engine);
/* Plugin-parameter automation (M9-B, target 3). Device-free structural self-test;
 * the plugin-param introspection + lane-add C ABI arrives in B2. */
NOTA_API int32_t nota_engine_plugin_automation_selftest(NotaEngine* engine);
/* Target 8 is a field of a CV node (specs/164): device_index is the modulator's id, param_index the field
 * number nota_track_modulator_set takes. -1 for a field that is not automatable. */
NOTA_API int32_t nota_track_add_automation_lane(
    NotaEngine* engine, int32_t track_id, int32_t target, int32_t device_index, int32_t param_index);
NOTA_API int32_t nota_track_automation_lane_count(const NotaEngine* engine, int32_t track_id);
NOTA_API NotaResult nota_track_automation_lane_info(const NotaEngine* engine, int32_t track_id, int32_t lane_index,
    int32_t* out_target, int32_t* out_device_index, int32_t* out_param_index, int32_t* out_point_count);
NOTA_API int32_t nota_track_automation_get_points(
    const NotaEngine* engine, int32_t track_id, int32_t lane_index, NotaAutomationPoint* out, int32_t cap);
NOTA_API NotaResult nota_track_automation_set_points(
    NotaEngine* engine, int32_t track_id, int32_t lane_index, const NotaAutomationPoint* pts, int32_t count);
// Live variant (no undo checkpoint) — for real-time updates while dragging a point.
NOTA_API NotaResult nota_track_automation_set_points_live(
    NotaEngine* engine, int32_t track_id, int32_t lane_index, const NotaAutomationPoint* pts, int32_t count);
/* A preview is private to its handle. Only a successful finish publishes it and
 * adds an undo checkpoint. Zero is never a valid handle. */
NOTA_API uint64_t nota_tempo_mapping_begin(NotaEngine* engine, double beat);
NOTA_API NotaResult nota_tempo_mapping_preview(
    NotaEngine* engine, uint64_t handle, double destination_seconds, NotaTempoMappingPreview* out);
NOTA_API NotaResult nota_tempo_mapping_finish(NotaEngine* engine, uint64_t handle, int32_t commit);
NOTA_API double nota_tempo_mapping_convert(const NotaEngine* engine, uint64_t handle, double value, int32_t to_beat);
NOTA_API int32_t nota_tempo_mapping_points(
    const NotaEngine* engine, uint64_t handle, NotaAutomationPoint* points, int32_t cap);
NOTA_API NotaResult nota_track_remove_automation_lane(NotaEngine* engine, int32_t track_id, int32_t lane_index);
/* Lane ids (specs/142): an id names one lane for the life of the project and is never reused, while
 * lane_index is its position now. lane_id returns 0 and lane_index_of -1 when there is no such lane. */
NOTA_API int32_t nota_track_automation_lane_id(const NotaEngine* engine, int32_t track_id, int32_t lane_index);
NOTA_API int32_t nota_track_automation_lane_index_of(const NotaEngine* engine, int32_t track_id, int32_t lane_id);
/* Project load, no undo step: give a lane its saved id (refused when another lane has it), and set
 * the id the next lane takes (never below one in use). */
NOTA_API NotaResult nota_track_set_automation_lane_id(
    NotaEngine* engine, int32_t track_id, int32_t lane_index, int32_t lane_id);
NOTA_API int32_t nota_engine_next_automation_lane_id(const NotaEngine* engine);
NOTA_API void nota_engine_set_next_automation_lane_id(NotaEngine* engine, int32_t next_id);
/* A Send lane (target 5) is bound to its return's track id; lane_info's device_index is that
 * return's position now. Adds (or reuses) one; -1 when the id isn't a return, or the send would feed
 * back into itself. lane_return is -1 for any other lane. */
NOTA_API int32_t nota_track_add_send_automation_lane(NotaEngine* engine, int32_t track_id, int32_t return_track_id);
NOTA_API int32_t nota_track_automation_lane_return(const NotaEngine* engine, int32_t track_id, int32_t lane_index);
/* A lane on a device grouped into a rack (specs/044): its device_index (lane_info) is the rack's
 * address on the track (>= 0 effect, -1 instrument, -1000 - i MIDI effect) and the path names
 * the chain child: chain index and slot (>= 0 a device, -1 the chain instrument, -1000 - i the
 * chain's i-th MIDI effect). out_chain -1 = a track-level lane. */
NOTA_API NotaResult nota_track_automation_lane_path(
    const NotaEngine* engine, int32_t track_id, int32_t lane_index, int32_t* out_chain, int32_t* out_slot);
/* Project load: add (or reuse) a lane on a chain child; param_id for plug-in params (target 3),
 * else param_index. Returns the lane index, or -1 when the address doesn't resolve. */
NOTA_API int32_t nota_track_add_nested_automation_lane(NotaEngine* engine, int32_t track_id, int32_t target,
    int32_t device_index, int32_t chain, int32_t slot, int32_t param_index, const char* param_id);

/* ---- CV modulation (Phase 3, Modular editor) ----------------------------
 * Modulator (LFO) sources + edges to built-in device params on the same track.
 * Modulator fields via a selector: 0 waveform, 1 tempoSync, 2 rateHz,
 * 3 rateSyncBeats, 4 depth, 5 phase. CV modes: 0 Add, 1 Multiply, 2 Override.
 * Kinds: 0 LFO, 1 envelope follower, 2 MIDI to CV, 3 ADSR, 4 Macro, 5 Math, 6 Scope, 7 Random,
 * 8 Steps. LFO, Random and Steps share one cycle (specs/170), fields 19 and up: 19 rate unit
 * (0 note, 1 Hz, 2 ms, 3 s, 4 pitch), 20 phase unit (0 degrees, 1 note, 2 ms, 3 s), 21 phase
 * beats, 22 phase ms, 23 retrigger (0 off, 1 note, 2 note with random phase, 3 song), 24 min,
 * 25 max, 26 / 27 slide after and its unit (0 share of the step, 1 beats, 2 ms, 3 s; a time is
 * kept in ms), 28 / 29 slide before and its unit, 30 steps in use, 31 step mode (0 hold, 1 gate,
 * 2 trigger), 32 gate length, 33 wavetable position, 34 seed, 40..55 the amount of each warp. */
NOTA_API int32_t nota_engine_modulation_selftest(NotaEngine* engine);
NOTA_API int32_t nota_track_add_modulator(NotaEngine* engine, int32_t track_id, int32_t kind);
NOTA_API NotaResult nota_track_remove_modulator(NotaEngine* engine, int32_t track_id, int32_t mod_id);
NOTA_API int32_t nota_track_modulator_count(const NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_track_modulator_id_at(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_track_modulator_kind(const NotaEngine* engine, int32_t track_id, int32_t mod_id);
/* Authoring-thread project state. The settings exclude runtime history and input
 * cables, which are restored after all local modulators have been created. */
typedef struct NotaModulatorSettings {
    int32_t waveform, tempo_sync;
    float rate_hz, rate_sync_beats, depth, phase, attack, release, decay, sustain, math_offset, scope_window_ms;
    int32_t scope_sync;
    float scope_window_beats;
    int32_t scope_zoom, scope_trigger;
    float scope_height;
    int32_t rate_unit, phase_unit;
    float phase_beats, phase_ms;
    int32_t retrigger;
    float min, max, slide_after;
    int32_t slide_after_unit;
    float slide_before;
    int32_t slide_before_unit, step_count, step_mode;
    float gate_length, wave_position;
    int32_t seed;
} NotaModulatorSettings;
typedef struct NotaModulatorState {
    int32_t id, kind;
    NotaModulatorSettings settings;
    int32_t input_a, input_b;
} NotaModulatorState;
NOTA_API int32_t nota_track_modulator_state(
    const NotaEngine* engine, int32_t track_id, int32_t index, NotaModulatorState* out);
NOTA_API int32_t nota_track_restore_modulator(
    NotaEngine* engine, int32_t track_id, int32_t kind, const NotaModulatorSettings* settings);
NOTA_API float nota_track_modulator_get(const NotaEngine* engine, int32_t track_id, int32_t mod_id, int32_t field);
NOTA_API NotaResult nota_track_modulator_set(
    NotaEngine* engine, int32_t track_id, int32_t mod_id, int32_t field, float value);
NOTA_API float nota_track_modulator_value(const NotaEngine* engine, int32_t track_id, int32_t mod_id);
NOTA_API int32_t nota_track_modulator_scope(
    const NotaEngine* engine, int32_t track_id, int32_t mod_id, float* out, int32_t cap);
/* Scope history with time steps (specs/047): the newest entries, oldest -> newest. dts[i] is
 * the seconds between entry i-1 and i (one audio block). Fields 13..18 hold the Scope view
 * settings: 13 window ms (50..8000), 14 sync, 15 window beats (0.25..32), 16 zoom (1/2/4/8),
 * 17 trigger (0 free, 1 rising), 18 trace height px (76..320). */
NOTA_API int32_t nota_track_modulator_scope_timed(
    const NotaEngine* engine, int32_t track_id, int32_t mod_id, float* values, float* dts, int32_t cap);
/* Authoring-thread Scope trace. X is normalized to the window and may extend
 * past an edge to connect the line. Y is the raw CV. held_count -1 reads the
 * live history; 0 or greater uses that many held values and time steps. */
typedef struct NotaScopeTraceInfo {
    double window_seconds;
    int32_t count, zoom, triggered;
} NotaScopeTraceInfo;
NOTA_API int32_t nota_scope_history_capacity(void);
NOTA_API void nota_track_modulator_scope_trace(const NotaEngine* engine, int32_t track_id, int32_t mod_id, double* x,
    float* y, int32_t cap, const float* held_values, const float* held_dts, int32_t held_count,
    NotaScopeTraceInfo* out);
/* An LFO's drawn shape and warps, and a Steps pattern (specs/170). Points run 0..1 both ways, x
 * ascending; step and point values run from Min (0) to Max (1). Warps: 0 Bend, 1 Skew, 2 Mirror,
 * 3 Fold, 4 Sync, 5 Quantize, 6 Smooth; amounts 0..1, or -1..1 for Bend and Skew. */
enum { NOTA_MOD_POINTS = 64, NOTA_MOD_WARPS = 16, NOTA_MOD_STEPS = 32, NOTA_CV_CURVE_POINTS = 32 };
typedef struct NotaModulatorShape {
    int32_t point_count;
    float x[NOTA_MOD_POINTS], y[NOTA_MOD_POINTS];
    int32_t warp_count;
    int32_t warps[NOTA_MOD_WARPS];
    float amounts[NOTA_MOD_WARPS];
    float steps[NOTA_MOD_STEPS];
} NotaModulatorShape;
NOTA_API int32_t nota_track_modulator_shape(
    const NotaEngine* engine, int32_t track_id, int32_t mod_id, NotaModulatorShape* out);
/* One undo step. warps_from[i] (may be null: all new) is the place warp i had before, -1 for a new
 * one: cables into its amount follow it, and those into a warp that is gone go. 1 when applied. */
NOTA_API int32_t nota_track_modulator_set_shape(
    NotaEngine* engine, int32_t track_id, int32_t mod_id, const NotaModulatorShape* shape, const int32_t* warps_from);
/* Changes the kind and keeps the id, the cables and the settings both kinds have. Returns how many
 * cables went with fields the new kind lacks, or -1 when refused (Math and Scope have inputs). */
NOTA_API int32_t nota_track_replace_modulator(NotaEngine* engine, int32_t track_id, int32_t mod_id, int32_t kind);
/* What its graph draws, -1..1 before Min, Max and Amount: an LFO's cycle with the first `warps` warps
 * (-1 = all), eight steps of Random around now, or the whole pattern. Returns the values written. */
NOTA_API int32_t nota_track_modulator_preview(
    const NotaEngine* engine, int32_t track_id, int32_t mod_id, int32_t warps, float* out, int32_t cap);
/* Cycles so far, Phase included: the fraction is the place in the cycle or step. */
NOTA_API double nota_track_modulator_cycle(const NotaEngine* engine, int32_t track_id, int32_t mod_id);
/* A field as its cables move it now; its own value when nothing does. 2 and 3: the rate in use. */
NOTA_API float nota_track_modulator_live(const NotaEngine* engine, int32_t track_id, int32_t mod_id, int32_t field);
// Complete checked CV edit. Chain -1 is track-level; a nested Drum Rack host
// uses the existing rack addressing. link_id 0 adds; otherwise it reconnects /
// changes settings of that stable link on owner_track. Returns index, -1 invalid,
// -2 duplicate reconnect. Rejected edits preserve graph and undo history.
typedef struct NotaCvRoute {
    int32_t source_kind, source_mod, source_device, source_chain, source_slot, source_param;
    int32_t target_kind, target_track, target_device, target_chain, target_slot, target_param;
    float depth;
    int32_t mode;
} NotaCvRoute;
NOTA_API int32_t nota_routing_set_cv(
    NotaEngine* engine, int32_t owner_track, uint64_t link_id, const NotaCvRoute* route);
typedef struct NotaCvEndpointIdentity {
    uint64_t track, object;
} NotaCvEndpointIdentity;
typedef struct NotaCvRouteInfo {
    uint64_t identity;
    NotaCvRoute route;
    float base;
    int32_t number; /* stays while the track lives; target_kind 4 names a cable by it */
} NotaCvRouteInfo;
typedef enum NotaCvRouteStatus {
    NOTA_CV_CHANGED = 0,
    NOTA_CV_UNCHANGED = 1,
    NOTA_CV_INVALID = 2,
    NOTA_CV_DUPLICATE = 3,
    NOTA_CV_STALE = 4
} NotaCvRouteStatus;
/* For an interactive edit on the authoring thread. Both addressed endpoint
 * identities must match. A nonzero link id also requires the observed route. */
NOTA_API NotaCvRouteStatus nota_routing_edit_cv(NotaEngine* engine, int32_t owner_track, uint64_t link_id,
    const NotaCvRoute* route, const NotaCvEndpointIdentity* source, const NotaCvEndpointIdentity* target,
    const NotaCvRoute* expected);
NOTA_API int32_t nota_routing_cv_info(
    const NotaEngine* engine, int32_t owner_track, int32_t index, NotaCvRouteInfo* out);
/* Project restoration takes the saved base and permits pending hosted targets. */
NOTA_API int32_t nota_routing_restore_cv(NotaEngine* engine, int32_t owner_track, const NotaCvRoute* route, float base);
/* As above, with the cable's saved number, so other cables can name it. */
NOTA_API int32_t nota_routing_restore_numbered_cv(
    NotaEngine* engine, int32_t owner_track, const NotaCvRoute* route, float base, int32_t number);
/* How a cable answers its source (specs/170): 0 linear, 1 exp, 2 log, 3 S, 4 drawn through points
 * that run 0..1 over the source's own range. Setting it is one undo step. */
typedef struct NotaCvCurve {
    int32_t kind, point_count;
    float x[NOTA_CV_CURVE_POINTS], y[NOTA_CV_CURVE_POINTS];
} NotaCvCurve;
NOTA_API int32_t nota_routing_cv_curve(
    const NotaEngine* engine, int32_t owner_track, uint64_t link_id, NotaCvCurve* out);
NOTA_API int32_t nota_routing_set_cv_curve(
    NotaEngine* engine, int32_t owner_track, uint64_t link_id, const NotaCvCurve* curve);
/* A cable's depth now, as other cables move it, what its source gives and what that can reach. */
typedef struct NotaCvLive {
    float depth, source, low, high;
} NotaCvLive;
NOTA_API int32_t nota_routing_cv_live(const NotaEngine* engine, int32_t owner_track, uint64_t link_id, NotaCvLive* out);
/* A modulated target, by the target half of `route`: its own value, how far its cables can take it
 * and its value now, as shares 0..1 of its range. 0 when nothing modulates it. */
typedef struct NotaCvTargetState {
    float base, low, high, live;
    int32_t sources;
} NotaCvTargetState;
NOTA_API int32_t nota_routing_cv_target(
    const NotaEngine* engine, int32_t owner_track, const NotaCvRoute* route, NotaCvTargetState* out);
/* Removes every cable into that target as one undo step; returns how many. */
NOTA_API int32_t nota_routing_clear_cv_target(NotaEngine* engine, int32_t owner_track, const NotaCvRoute* route);
/* Live inspector controls address a stable link without a structural history
 * step. A null depth or mode leaves that setting in place. */
NOTA_API int32_t nota_routing_set_cv_live_settings(
    NotaEngine* engine, int32_t owner_track, uint64_t link_id, const float* depth, const int32_t* mode);
NOTA_API uint64_t nota_routing_cv_id(const NotaEngine* engine, int32_t owner_track, int32_t index);
NOTA_API int32_t nota_routing_remove_cv(NotaEngine* engine, int32_t owner_track, uint64_t link_id);
NOTA_API int32_t nota_routing_set_mod_input(
    NotaEngine* engine, int32_t track, int32_t target_mod, int32_t field, int32_t source_mod);
/* Checked Math/Scope edit. Fields 10 and 11 select ports A and B. An empty
 * source has track and id -1 and zero identities. A missing observed source
 * keeps its track identity and numeric ids, with object identity 0. */
typedef struct NotaModulatorEndpoint {
    uint64_t identity, track_identity;
    int32_t track, id;
} NotaModulatorEndpoint;
typedef struct NotaModulatorInputEdit {
    NotaModulatorEndpoint target, expected, source;
    int32_t field;
} NotaModulatorInputEdit;
typedef enum NotaModulatorInputResult {
    NOTA_MOD_INPUT_CHANGED = 0,
    NOTA_MOD_INPUT_UNCHANGED = 1,
    NOTA_MOD_INPUT_INVALID = 2,
    NOTA_MOD_INPUT_STALE = 3
} NotaModulatorInputResult;
NOTA_API void nota_routing_mod_input(
    const NotaEngine* engine, int32_t track, int32_t target, int32_t field, NotaModulatorEndpoint* out);
NOTA_API NotaModulatorInputResult nota_routing_edit_mod_input(
    NotaEngine* engine, int32_t track, const NotaModulatorInputEdit* edit);
/* Authoring-thread snapshot of CV topology, including Master and nested racks.
 * If either capacity is too small, only the required counts are returned. */
typedef struct NotaCvPortAddress {
    NotaCvEndpointIdentity identity;
    int32_t track, rack, chain, slot, parameter, kind;
} NotaCvPortAddress;
typedef struct NotaCvTopologyLink {
    NotaCvPortAddress source, target;
    uint64_t identity;
    int32_t index;
} NotaCvTopologyLink;
typedef struct NotaCvTopologyModulator {
    NotaModulatorEndpoint endpoint, input_a, input_b;
    int32_t kind;
    uint32_t inputs; /* bit 0 = A, bit 1 = B */
} NotaCvTopologyModulator;
typedef struct NotaCvTopologySize {
    int32_t links, modulators;
} NotaCvTopologySize;
NOTA_API void nota_routing_cv_topology(const NotaEngine* engine, NotaCvTopologyLink* links, int32_t link_capacity,
    NotaCvTopologyModulator* modulators, int32_t modulator_capacity, NotaCvTopologySize* size);
/* Parameter capabilities at the observed stable device address. Returns the
 * number of parameters from first onwards. Bit 0 allows input, bit 1 output. */
NOTA_API int32_t nota_routing_cv_parameter_ports(
    const NotaEngine* engine, const NotaCvPortAddress* device, int32_t first, uint8_t* ports, int32_t capacity);
NOTA_API int32_t nota_track_add_cv_link(
    NotaEngine* engine, int32_t track_id, int32_t mod_id, int32_t device_index, int32_t param_index);
/* Cross-track: modulator on track_id modulates a param on target_track (-1 = self). */
NOTA_API int32_t nota_track_add_cv_link_to(NotaEngine* engine, int32_t track_id, int32_t mod_id, int32_t target_track,
    int32_t device_index, int32_t param_index);
/* Param → param: a source param (src_device/src_param on track_id) drives a target param. */
NOTA_API int32_t nota_track_add_cv_link_from_param(NotaEngine* engine, int32_t track_id, int32_t src_device,
    int32_t src_param, int32_t target_track, int32_t target_device, int32_t target_param);
/* Target-kind variants (target_kind: 0 device, 1 instrument (dev=-1), 2 MIDI-FX, 3 modulator
 * (device = its id, param = the field; 2 is Rate in either unit), 4 a cable's depth (device = its
 * number, param 0)). */
NOTA_API int32_t nota_track_add_cv_link_to_target(NotaEngine* engine, int32_t track_id, int32_t mod_id,
    int32_t target_kind, int32_t target_track, int32_t target_device, int32_t target_param);
NOTA_API int32_t nota_track_add_cv_link_from_param_target(NotaEngine* engine, int32_t track_id, int32_t src_device,
    int32_t src_param, int32_t target_kind, int32_t target_track, int32_t target_device, int32_t target_param);
NOTA_API int32_t nota_track_cv_link_target_kind(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_track_cv_link_source_kind(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_track_cv_link_source_device(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_track_cv_link_source_param(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API NotaResult nota_track_remove_cv_link(NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_track_cv_link_count(const NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_track_cv_link_source(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_track_cv_link_target_track(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_track_cv_link_device(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_track_cv_link_param(const NotaEngine* engine, int32_t track_id, int32_t index);
/* Links reaching into a rack (specs/044): source / target as (device, chain index, slot), chain
 * -1 = track level; device is then the rack's address. path: 0 = done, -1 bad link. */
NOTA_API int32_t nota_track_cv_link_path(const NotaEngine* engine, int32_t track_id, int32_t index,
    int32_t* out_src_chain, int32_t* out_src_slot, int32_t* out_tgt_chain, int32_t* out_tgt_slot);
NOTA_API int32_t nota_track_add_nested_cv_link(NotaEngine* engine, int32_t track_id, int32_t source_kind,
    int32_t mod_id, int32_t src_device, int32_t src_chain, int32_t src_slot, int32_t src_param, int32_t target_kind,
    int32_t target_track, int32_t target_device, int32_t tgt_chain, int32_t tgt_slot, int32_t target_param);
NOTA_API float nota_track_cv_link_depth(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_track_cv_link_mode(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API NotaResult nota_track_set_cv_link_depth(NotaEngine* engine, int32_t track_id, int32_t index, float depth);
NOTA_API NotaResult nota_track_set_cv_link_mode(NotaEngine* engine, int32_t track_id, int32_t index, int32_t mode);
NOTA_API float nota_track_cv_link_base(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API NotaResult nota_track_set_cv_link_base(NotaEngine* engine, int32_t track_id, int32_t index, float base);
NOTA_API int32_t nota_track_device_param_modulated(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API int32_t nota_track_param_modulated(
    const NotaEngine* engine, int32_t target_kind, int32_t track_id, int32_t device_index, int32_t param_index);

/* Master-volume automation (graph-level, M9 follow-up). get(out=NULL) returns the count. */
NOTA_API int32_t nota_engine_master_volume_automation_count(const NotaEngine* engine);
NOTA_API int32_t nota_engine_master_volume_automation_get(
    const NotaEngine* engine, NotaAutomationPoint* out, int32_t cap);
NOTA_API NotaResult nota_engine_master_volume_automation_set(
    NotaEngine* engine, const NotaAutomationPoint* pts, int32_t count);
/* As _set, without an undo checkpoint: the later moves of a drag whose first write used _set. */
NOTA_API NotaResult nota_engine_master_volume_automation_set_live(
    NotaEngine* engine, const NotaAutomationPoint* pts, int32_t count);

/* ---- hosted-plugin parameters (M9-B) ------------------------------------
 * device_index < 0 = the track's instrument; otherwise the effect at that chain
 * position. Values are normalized 0..1; identity is a stable string paramID. The
 * string getters return a pointer valid until the next call (engine-owned). */
NOTA_API int32_t nota_plugin_param_count(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API const char* nota_plugin_param_id(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
/* Where a param index saved by an older version (a MIDI mapping) sits today: Nota Twin's
 * layout grew after 0.59 (#531); any other device's index is returned unchanged. */
NOTA_API int32_t nota_plugin_param_index_from_v1(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API const char* nota_plugin_param_name(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
/* The plugin's display text for a param's current value ("-12.0 dB", unit appended), and its
 * normalized default. Engine-owned string, valid until the next call. */
NOTA_API const char* nota_plugin_param_text(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API float nota_plugin_param_default(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
/* A stepped param (specs/100): the number of values it takes — 0 for a continuous param, n >= 2
 * for the normalized values k / (n - 1) — and the name of value `step` ("A", "Pattern"; "" for
 * none; engine-owned string, valid until the next call). Built-in instruments only; 0 / "" for
 * anything else. */
NOTA_API int32_t nota_plugin_param_steps(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API const char* nota_plugin_param_step_text(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index, int32_t step);
NOTA_API float nota_plugin_param_get(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API NotaResult nota_plugin_param_set(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index, float normalized);
/* Add (or reuse) a PluginParam automation lane bound to a stable paramID; the
 * engine resolves it to the current index. Returns the lane index, or -1. */
NOTA_API int32_t nota_track_add_plugin_automation_lane(
    NotaEngine* engine, int32_t track_id, int32_t device_index, const char* param_id);
/* A lane's paramID (empty for non-PluginParam lanes). Engine-owned string. */
NOTA_API const char* nota_track_automation_lane_param_id(
    const NotaEngine* engine, int32_t track_id, int32_t lane_index);
/* "Learn" (M9-B3): index of the param last moved in the plugin's own GUI since
 * the previous call, or -1. Consume-once. */
NOTA_API int32_t nota_plugin_last_touched_param(NotaEngine* engine, int32_t track_id, int32_t device_index);

/* ---- automation write / record (M9-C) -----------------------------------
 * Device-free self-test of the write path (touch, latch, override/re-enable). */
NOTA_API int32_t nota_engine_automation_write_selftest(NotaEngine* engine);
/* Self-test: reordering / removing effects keeps each lane on its own device. */
NOTA_API int32_t nota_engine_automation_device_remap_selftest(NotaEngine* engine);
/* There are no record modes: lanes always play back, and gestures record while
 * automation record is on (the transport record button drives it — engaging it
 * via nota_engine_set_recording sets this too). begin/end bracket a control
 * gesture; latch != 0 means a hardware/MIDI control, which keeps writing past the
 * release until the transport stops. With record off, touching a parameter that
 * already carries automation overrides its lane until re-enable. For a
 * PluginParam target pass param_id; otherwise param_id may be NULL/empty.
 * An unlatched begin/end on a parameter target (device, MIDI-effect or plugin param) is
 * also that parameter's value-undo gesture (specs/016): one undo step for what changed. */
NOTA_API void nota_engine_set_automation_record(NotaEngine* engine, int32_t on);
NOTA_API int32_t nota_engine_automation_record(const NotaEngine* engine);
NOTA_API void nota_track_begin_automation_write(NotaEngine* engine, int32_t track_id, int32_t target,
    int32_t device_index, int32_t param_index, const char* param_id, int32_t latch);
NOTA_API void nota_track_end_automation_write(NotaEngine* engine, int32_t track_id, int32_t target,
    int32_t device_index, int32_t param_index, const char* param_id);
/* Hand every hand-overridden lane back to playback, and whether any is overridden. */
NOTA_API void nota_engine_reenable_automation(NotaEngine* engine);
NOTA_API int32_t nota_engine_automation_overridden(const NotaEngine* engine);
/* The overridden lanes one by one (specs/138): how many, and the index-th one's track id
 * and lane index (returns 0 when index is out of range). Control thread, like the above. */
NOTA_API int32_t nota_engine_automation_override_count(const NotaEngine* engine);
NOTA_API int32_t nota_engine_automation_override_at(
    const NotaEngine* engine, int32_t index, int32_t* out_track_id, int32_t* out_lane_index);
/* Hand one overridden lane back to playback; other overrides stay. Returns 1 if the lane
 * was overridden, 0 otherwise, also when a send lane would feed back into itself. Removing a lane (nota_track_remove_automation_lane) also
 * drops its override and moves the overrides of later lanes down one index. */
NOTA_API int32_t nota_track_reenable_automation_lane(NotaEngine* engine, int32_t track_id, int32_t lane_index);
/* nota_track_add_send_automation_lane for a project load: the lane starts overridden, so it connects
 * nothing and may be part of a loop (specs/166). Re-enabling it is refused while it would feed back. */
NOTA_API int32_t nota_track_add_silent_send_automation_lane(
    NotaEngine* engine, int32_t track_id, int32_t return_track_id);

/* ---- DSP load (Phase 11) -------------------------------------------------
 * Smoothed real-time render load, 0..1 (render time / audio block budget).
 * 0 when no live device is running. */
NOTA_API float nota_engine_cpu_load(const NotaEngine* engine);

/* Controls per-device CPU telemetry on the audio thread (NotaTelemetryMode).
 * Safe to call while running; updates are lock-free (AR-6). */
NOTA_API NotaResult nota_engine_set_device_telemetry(NotaEngine* engine, int32_t mode);
NOTA_API int32_t nota_engine_device_telemetry(const NotaEngine* engine);

/* ---- Render threads -------------------------------------------------------
 * Dedicated threads that render tracks in parallel (the audio thread helps too).
 * set: count < 0 = the default (hardware threads - 1, capped), 0 = render on the audio
 * thread alone. Only while the audio device is stopped: NOTA_ERR_ALREADY_RUNNING
 * otherwise. cpu_seconds: CPU time those threads have used, summed (per-thread OS
 * clocks) - near zero while nothing renders. Diagnostics and performance tests. */
NOTA_API NotaResult nota_engine_set_render_threads(NotaEngine* engine, int32_t count);
NOTA_API int32_t nota_engine_render_threads(const NotaEngine* engine);
NOTA_API double nota_engine_render_threads_cpu_seconds(const NotaEngine* engine);
/* Control thread only. Cumulative CPU seconds, first the live device callback then each
 * render worker. Unavailable counters are NaN. Returns the number written, or zero
 * without writing on error (including capacity below 1 + nota_engine_render_threads). */
NOTA_API int32_t nota_engine_audio_thread_cpu_seconds(const NotaEngine* engine, double* seconds, int32_t capacity);

/* ---- Audio streaming & hybrid buffering (Phase 6, #1050) ---------------- */
typedef enum NotaSampleLoadPolicy {
    NOTA_SAMPLE_LOAD_AUTO = 0,   /* Stream if decoded float32 PCM > threshold, else RAM */
    NOTA_SAMPLE_LOAD_MEMORY = 1, /* Decode full PCM into RAM regardless of size */
    NOTA_SAMPLE_LOAD_STREAM = 2  /* Stream all seekable WAV/FLAC/MP3 files from disk */
} NotaSampleLoadPolicy;

typedef struct NotaStreamingStats {
    int32_t active_streams;
    int64_t stream_threshold_bytes;
    int64_t stream_cache_bytes;
    int64_t resident_sample_bytes;
    int64_t pages_faulted;
    int64_t pages_served_async;
    int64_t pages_served_sync;
    int64_t rt_underruns;
} NotaStreamingStats;

typedef enum NotaHybridBufferMode {
    NOTA_HYBRID_OFF = 0, /* Every track renders inside the audio callback / pool */
    NOTA_HYBRID_AUTO = 1 /* Live tracks run low-latency; non-live arrangement tracks look ahead */
} NotaHybridBufferMode;

typedef struct NotaHybridBufferStats {
    int32_t active;
    int32_t live_tracks;
    int32_t anticipative_tracks;
    int32_t lookahead_frames;
    int32_t chunk_frames;
    int64_t cache_hits;
    int64_t cache_misses;
    int64_t invalidations;
    int64_t drop_ticks; /* blocks a track went silent while its look-ahead chunk was still rendering */
} NotaHybridBufferStats;

/* Byte threshold (decoded float32 PCM) above which Auto policy streams from disk (default 16 MiB). */
NOTA_API NotaResult nota_engine_set_stream_threshold_bytes(NotaEngine* engine, int64_t bytes);
NOTA_API int64_t nota_engine_stream_threshold_bytes(const NotaEngine* engine);
NOTA_API NotaResult nota_engine_set_sample_load_policy(NotaEngine* engine, int32_t policy);
NOTA_API int32_t nota_engine_sample_load_policy(const NotaEngine* engine);
NOTA_API int32_t nota_sample_is_streaming(const NotaEngine* engine, int64_t sample_id);
NOTA_API NotaResult nota_engine_streaming_stats(const NotaEngine* engine, NotaStreamingStats* out);

/* Hybrid low-latency + anticipative lookahead engine mode. */
NOTA_API NotaResult nota_engine_set_hybrid_buffering(NotaEngine* engine, int32_t mode);
NOTA_API int32_t nota_engine_hybrid_buffering(const NotaEngine* engine);
NOTA_API NotaResult nota_engine_hybrid_stats(const NotaEngine* engine, NotaHybridBufferStats* out);

/* ---- Transport (M1) ------------------------------------------------------ */
NOTA_API NotaResult nota_transport_play(NotaEngine* engine);
NOTA_API NotaResult nota_transport_stop(NotaEngine* engine);
/* Count-in: `bars` of clicks (0 = off) before a play_count_in / a record started from
 * stop rolls the transport. Plain nota_transport_play never counts in (exports etc.).
 * count_in_beats = beats still to click (0 when not counting in). */
NOTA_API NotaResult nota_transport_play_count_in(NotaEngine* engine);
NOTA_API NotaResult nota_transport_set_count_in(NotaEngine* engine, int32_t bars);
NOTA_API double nota_transport_count_in_beats(const NotaEngine* engine);
/* Loop record mode for MIDI recorded into the Arrangement with the loop on:
 * 0 = overdub (every pass adds to the take), 1 = replace (the first new note of a
 * pass removes what earlier passes of this take recorded). App preference; takes
 * effect from the next pass. Session slot recording is unaffected. */
NOTA_API NotaResult nota_transport_set_loop_record_mode(NotaEngine* engine, int32_t mode);
NOTA_API int32_t nota_transport_loop_record_mode(const NotaEngine* engine);
NOTA_API NotaResult nota_transport_set_bpm(NotaEngine* engine, double bpm);
/* Tempo (specs/099) comes from the master track's Tempo automation lane (target 6, BPM
 * 20..300). While that lane has points the conversions below follow it and
 * nota_transport_set_bpm is refused (NOTA_ERR_INVALID_ARG, tempo unchanged). A hand move
 * brackets it with nota_track_begin_automation_write / _end_ on that lane (specs/146): the lane is
 * then overridden or recorded, tempo_automated reads 0 and set_bpm works. */
NOTA_API int32_t nota_engine_tempo_automated(const NotaEngine* engine);
/* Device-free self-test of lane -> tempo map derivation (curve, jumps, first point after 0,
 * clamping, live edits, undo/redo, unwarped clip reprojection, lane removal).
 * 0 = pass, else the number of the failed check. */
NOTA_API int32_t nota_engine_tempo_lane_selftest(NotaEngine* engine);
/* Device-free check of the Session-performance recording rules (#971): launch reports → played
 * spans, and a slot's MIDI unrolled over a span. 0 = pass, else the failed check. */
NOTA_API int32_t nota_engine_session_pass_selftest(NotaEngine* engine);
NOTA_API double nota_tempo_beat_to_seconds(const NotaEngine* engine, double beat);
NOTA_API double nota_tempo_seconds_to_beat(const NotaEngine* engine, double seconds);
NOTA_API double nota_tempo_bpm_at(const NotaEngine* engine, double beat);
NOTA_API double nota_transport_bpm(const NotaEngine* engine);
NOTA_API NotaResult nota_transport_set_time_signature(NotaEngine* engine, int32_t num, int32_t denom);

typedef struct NotaMeterMarker {
    int32_t bar;
    int32_t numerator;
    int32_t denominator;
    int32_t click_count;
    uint64_t click_accents;
    int32_t grid_count;
    uint32_t grid_accents;
} NotaMeterMarker;

// Markers use increasing zero-based bar indices and start at bar zero.
// An empty list restores the legacy single-signature transport setting.
NOTA_API NotaResult nota_transport_set_meter_markers(NotaEngine* engine, const NotaMeterMarker* markers, int32_t count);
NOTA_API int32_t nota_transport_meter_marker_count(const NotaEngine* engine);
NOTA_API NotaResult nota_transport_meter_marker(const NotaEngine* engine, int32_t index, NotaMeterMarker* out);
NOTA_API NotaResult nota_transport_set_loop(NotaEngine* engine, int32_t enabled, double start_beat, double end_beat);
typedef struct NotaClickSound NotaClickSound;
NOTA_API NotaClickSound* nota_click_sound_prepare(const char* path);
NOTA_API void nota_click_sound_destroy(NotaClickSound* sound);
NOTA_API NotaResult nota_transport_set_click_sound(NotaEngine* engine, int32_t strong, const NotaClickSound* sound);
NOTA_API NotaResult nota_transport_set_metronome(NotaEngine* engine, int32_t enabled);
// Audition the meter region beginning at this zero-based bar while stopped. -1 cancels.
NOTA_API NotaResult nota_transport_set_click_preview(NotaEngine* engine, int32_t region_bar);
// Current zero-based step, or -1 when no audition is requested.
NOTA_API int32_t nota_transport_click_preview_step(const NotaEngine* engine);
NOTA_API NotaResult nota_transport_seek(NotaEngine* engine, double beat);
/* UI polls these (lock-free reads of the mirrored transport state). */
NOTA_API double nota_transport_position_beats(const NotaEngine* engine);
NOTA_API int32_t nota_transport_is_playing(const NotaEngine* engine);
/* Coherent display-only snapshot of the last rendered audio window (at most one
 * hardware period or client block, and never before the latest seek/start/tempo
 * change). This covers WASAPI's batching of small client buffers. elapsed_seconds is
 * measured on the native monotonic clock, relative to the start of its playing
 * portion (negative during a leading count-in). Interpolate start_beat at bpm for
 * clamp(elapsed_seconds, 0, duration_seconds), wrapping at the loop end. Never
 * extrapolate beyond that block or use the visual result for editing commands.
 * Returns 1 on success, 0 before the first block or if publication is in progress;
 * on failure out_snapshot is untouched. No allocation, locks or waiting. */
typedef struct NotaTransportSnapshot {
    double start_beat;
    double position_beats;
    double bpm;
    double loop_start;
    double loop_end;
    double duration_seconds;
    double elapsed_seconds;
    int32_t playing;
    int32_t looping;
} NotaTransportSnapshot;
NOTA_API int32_t nota_transport_snapshot(const NotaEngine* engine, NotaTransportSnapshot* out_snapshot);
/* Loop region (message-thread mirror) for UI display + toggling. */
NOTA_API int32_t nota_transport_loop_enabled(const NotaEngine* engine);
NOTA_API double nota_transport_loop_start(const NotaEngine* engine);
NOTA_API double nota_transport_loop_end(const NotaEngine* engine);

/* ---- Mixer / master ------------------------------------------------------ */
NOTA_API NotaResult nota_engine_set_master_volume(NotaEngine* engine, float volume);
/* Master pan (specs/099), -1..1 (clamped): a stage after the master devices and before the
 * master fader, in the project pan law with centre at unity. Like the master volume it is a
 * plain set — undo goes through a mix gesture (kind pan on nota_engine_master_track_id()).
 * A master Pan automation lane (target 1 on the master id) drives it during playback. */
NOTA_API NotaResult nota_engine_set_master_pan(NotaEngine* engine, float pan);
NOTA_API float nota_engine_master_pan(const NotaEngine* engine);
/* Device-free self-test of master Pan / device-parameter lanes (specs/099).
 * 0 = pass, else the number of the failed check. */
NOTA_API int32_t nota_engine_master_automation_selftest(NotaEngine* engine);

/* ---- Tracks & clips (message thread) ------------------------------------- */
/* Returns the new track id (>0), or 0 on failure. */
NOTA_API int32_t nota_engine_add_audio_track(NotaEngine* engine);
/* Loads a WAV/FLAC/MP3 file and places it at start_beat. Returns the clip index
 * within the track (>=0), or -1 on failure (bad track / decode error). */
NOTA_API int32_t nota_track_add_audio_clip(
    NotaEngine* engine, int32_t track_id, const char* path_utf8, double start_beat);
NOTA_API NotaResult nota_track_set_volume(NotaEngine* engine, int32_t track_id, float volume);
NOTA_API NotaResult nota_track_set_pan(NotaEngine* engine, int32_t track_id, float pan);
NOTA_API NotaResult nota_track_set_mute(NotaEngine* engine, int32_t track_id, int32_t mute);
NOTA_API NotaResult nota_track_set_solo(NotaEngine* engine, int32_t track_id, int32_t solo);
NOTA_API NotaResult nota_track_set_mute_before_solo(NotaEngine* engine, int32_t track_id, int32_t on);
NOTA_API int32_t nota_track_get_mute_before_solo(const NotaEngine* engine, int32_t track_id);
/* Solo safe (specs/156): the track is heard while others are soloed, and silences nothing by
 * itself. Audio, instrument and group tracks (a group keeps everything in it audible). Saved by
 * the app, not part of undo, as solo. set: NOTA_ERR_INVALID_ARG for any other track. */
NOTA_API NotaResult nota_track_set_solo_safe(NotaEngine* engine, int32_t track_id, int32_t on);
NOTA_API int32_t nota_track_get_solo_safe(const NotaEngine* engine, int32_t track_id);
/* What every track's M and S keys show, in track order. SOLO_SILENCED: a solo elsewhere keeps all
 * of it out of the mix. CLIPS_UNHEARD: its clips are silent through its own mute, a group's mute
 * or a solo; a track that only carries a soloed track's sound has this one alone. Neither is set
 * on a deactivated track. Returns the track count; fills at most cap entries. */
#define NOTA_TRACK_MIX_MUTED 1u
#define NOTA_TRACK_MIX_SOLOED 2u
#define NOTA_TRACK_MIX_SOLO_SAFE 4u
#define NOTA_TRACK_MIX_SOLO_SILENCED 8u
#define NOTA_TRACK_MIX_CLIPS_UNHEARD 16u
typedef struct NotaTrackMix {
    int32_t track_id;
    uint32_t flags;
} NotaTrackMix;
NOTA_API int32_t nota_engine_read_track_mix(const NotaEngine* engine, NotaTrackMix* out, int32_t cap);
NOTA_API int32_t nota_engine_track_count(const NotaEngine* engine);
/* Track lifecycle (context menu). duplicate deep-copies the track (instrument/
 * devices incl. hosted plugins, clips, session, automation, mixer) after the
 * source and returns the new id (-1 on failure); remove drops the track. */
NOTA_API int32_t nota_engine_duplicate_track(NotaEngine* engine, int32_t track_id);
NOTA_API NotaResult nota_engine_remove_track(NotaEngine* engine, int32_t track_id);
/* A new last regular track built like track_id: same instrument, MIDI effects, devices,
 * mixer and sends, but no clips, session clips or automation; top level, default name and
 * colour, not armed. Returns the new id, -1 for an unknown id, a return, a group, or an
 * instrument / device that didn't copy (a plugin that won't load again). One undo step. */
NOTA_API int32_t nota_engine_add_track_like(NotaEngine* engine, int32_t track_id);
/* Reorders a non-return track to to_index within the regular (non-return) track list;
 * returns/master keep their trailing slots. No-op for return tracks. Checkpoints undo. */
NOTA_API NotaResult nota_engine_move_track(NotaEngine* engine, int32_t track_id, int32_t to_index);

/* Track groups (submix buses). A Group track sums its child tracks and runs them through
 * its own device chain + fader/pan before the master; groups may nest. All checkpoint undo. */
NOTA_API int32_t nota_engine_add_group_track(NotaEngine* engine);
NOTA_API int32_t nota_engine_create_group(NotaEngine* engine, const int32_t* track_ids, int32_t n);
NOTA_API NotaResult nota_engine_ungroup(NotaEngine* engine, int32_t group_id);
NOTA_API NotaResult nota_engine_set_track_group(NotaEngine* engine, int32_t track_id, int32_t group_id);
/* Multi-track ops (header multi-selection). The set expands to every descendant of a group in
 * it; each call is one undo step. duplicate inserts the copies after the set's last member
 * (memberships kept) and writes up to cap new ids, returning the count (-1 none); remove
 * drops the whole set. */
NOTA_API int32_t nota_engine_duplicate_tracks(
    NotaEngine* engine, const int32_t* track_ids, int32_t n, int32_t* out_ids, int32_t cap);
NOTA_API NotaResult nota_engine_remove_tracks(NotaEngine* engine, const int32_t* track_ids, int32_t n);

/* ---- Send / return buses (M6-1) ----------------------------------------- */
/* Adds a return (aux) track: an effect bus that other tracks send to, running
 * its device chain then mixing to master. Returns id (>0), or 0 if the fixed
 * number of return slots is exhausted. */
NOTA_API int32_t nota_engine_add_return_track(NotaEngine* engine);
/* Post-fader send level (0 = off) from a track to return bus `bus`
 * (0..return_count-1). Atomic — a continuous control like the fader. */
NOTA_API NotaResult nota_track_set_send(NotaEngine* engine, int32_t track_id, int32_t bus, float level);
NOTA_API float nota_track_get_send(const NotaEngine* engine, int32_t track_id, int32_t bus);
/* Number of return buses currently in the graph. */
NOTA_API int32_t nota_engine_return_track_count(const NotaEngine* engine);
/* Bus slot for a return track (>=0), or -1 if the track is not a return. */
NOTA_API int32_t nota_track_return_index(const NotaEngine* engine, int32_t track_id);

/* Fills up to max_points (min,max) float pairs (out_min_max length >= 2*max_points)
 * with waveform peaks for a clip. Returns the number of buckets written. */
NOTA_API int32_t nota_clip_get_peaks(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, float* out_min_max, int32_t max_points);

/* Peaks over the WHOLE sample (ignores the clip's trimmed region) for the clip
 * editor's Start/End brackets. Same output layout as nota_clip_get_peaks. */
NOTA_API int32_t nota_clip_get_source_peaks(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, float* out_min_max, int32_t max_points);

/* Peaks over the FULL warped material [0..warpBeats] (ignores the trim window) for the
 * clip editor's warped-clip Start/End brackets. Same output layout. */
NOTA_API int32_t nota_clip_get_warp_full_peaks(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, float* out_min_max, int32_t max_points);
/* Zoom-aware clip-editor peaks over a sub-range, file order, up to 8192 points:
 * warp_peaks_range spans warped beats [beat0, beat1] of the full material (via the
 * markers); source_peaks_range spans source frames [frame0, frame1) of the whole sample.
 * Buckets narrower than one frame read that single frame (min == max). */
NOTA_API int32_t nota_clip_get_warp_peaks_range(const NotaEngine* engine, int32_t track_id, int32_t clip_index,
    double beat0, double beat1, float* out_min_max, int32_t max_points);
NOTA_API int32_t nota_clip_get_source_peaks_range(const NotaEngine* engine, int32_t track_id, int32_t clip_index,
    double frame0, double frame1, float* out_min_max, int32_t max_points);

/* Waveform levels: the same min/max buckets as the matching *_peaks call above, plus each
 * bucket's RMS of the stereo mid (0..1) in out_rms[max_points] — the waveform's body.
 * view picks the call; a and b are its range (beats for WARP_RANGE, frames for
 * SOURCE_RANGE) and are ignored by the others. Returns the number of buckets written. */
#define NOTA_CLIP_LEVELS_PLAYED 0       /* nota_clip_get_peaks */
#define NOTA_CLIP_LEVELS_SOURCE 1       /* nota_clip_get_source_peaks */
#define NOTA_CLIP_LEVELS_WARP_FULL 2    /* nota_clip_get_warp_full_peaks */
#define NOTA_CLIP_LEVELS_WARP_RANGE 3   /* nota_clip_get_warp_peaks_range */
#define NOTA_CLIP_LEVELS_SOURCE_RANGE 4 /* nota_clip_get_source_peaks_range */
/* OR with a view to use precomputed waveform blocks for streamed clips without disk I/O. */
#define NOTA_CLIP_LEVELS_OVERVIEW 0x100
/* OR with a view to read a single stereo channel instead of the stereo mid (mono falls back to mid). */
#define NOTA_CLIP_LEVELS_LEFT 0x200
#define NOTA_CLIP_LEVELS_RIGHT 0x400
NOTA_API int32_t nota_clip_get_levels(const NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t view,
    double a, double b, float* out_min_max, float* out_rms, int32_t max_points);

/* ---- Background audio import -------------------------------------------- */
/* Decodes a WAV/FLAC/MP3 block by block on ANY thread (it touches no engine state), so
 * the UI stays responsive and can draw the waveform as it fills in. One job is not
 * thread-safe: serialise all calls on it. Flow: open → step until 0 (peaks meanwhile) →
 * detect_tempo → nota_track_add_imported_clip (authoring thread) → close. */
typedef struct NotaAudioImport NotaAudioImport;
typedef struct NotaAudioImportInfo {
    int32_t channels;
    double sample_rate;
    int64_t total_frames;
    int64_t decoded_frames;
    int32_t done;
} NotaAudioImportInfo;
/* Opens the file and reads its header. NULL if it can't be opened / is unsupported. */
NOTA_API NotaAudioImport* nota_audio_import_open(const char* path_utf8);
NOTA_API void nota_audio_import_close(NotaAudioImport* job);
/* Decodes up to max_frames more. Returns 1 while frames remain, 0 when done, -1 on error. */
NOTA_API int32_t nota_audio_import_step(NotaAudioImport* job, int64_t max_frames);
NOTA_API NotaResult nota_audio_import_info(const NotaAudioImport* job, NotaAudioImportInfo* out);
/* Waveform over the whole file, same layout as nota_clip_get_peaks. Buckets not decoded
 * yet are (1,-1) (min > max = nothing to draw) unless a cached overview was seeded. */
NOTA_API int32_t nota_audio_import_peaks(const NotaAudioImport* job, float* out_min_max, int32_t max_points);
/* The per-512-frame min/max overview (for an on-disk cache). Returns its length in
 * floats; copies up to max_floats into out (out may be NULL to query the length). */
NOTA_API int64_t nota_audio_import_peak_table(const NotaAudioImport* job, float* out, int64_t max_floats);
/* Seeds the overview from a cache so the full waveform shows before decoding finishes.
 * Returns 1 if accepted (count must match this file's table length), else 0. */
NOTA_API int32_t nota_audio_import_seed_peak_table(NotaAudioImport* job, const float* table, int64_t count);
/* Tempo of the whole file once done (0 = not detectable). */
NOTA_API double nota_audio_import_detect_tempo(const NotaAudioImport* job);
/* Places the finished import on a track (authoring thread; no disk I/O). Returns the clip
 * index, or -1. The job may be closed afterwards — the engine keeps its own reference. */
NOTA_API int32_t nota_track_add_imported_clip(
    NotaEngine* engine, int32_t track_id, const NotaAudioImport* job, double start_beat);
/* Auto-warp with an already-detected tempo (skips detection). Returns the BPM used (0 = failed). */
NOTA_API double nota_clip_auto_warp_bpm(NotaEngine* engine, int32_t track_id, int32_t clip_index, double bpm);

/* ---- Sample analysis (browser sample index) ------------------------------ */
/* What the Files tab knows about a sample: tempo, key, the envelope facts that tell a loop
 * from a one-shot, and a timbre fingerprint for "similar sounds". Worker-thread safe (no
 * engine state). timbre layout: 0..11 log-band energy shares (dB/30, 40 Hz–16 kHz),
 * 12 centroid log2(Hz/1000), 13 flatness 0..1, 14 log10 attack s, 15 log2 analysed s. */
#define NOTA_TIMBRE_DIMS 16
typedef struct NotaSampleAnalysis {
    double duration_sec; /* the whole file, not just the analysed head */
    double sample_rate;
    double bpm; /* 0 = no steady pulse */
    int32_t channels;
    int32_t key_tonic;    /* -1 = atonal, else 0..11 (C..B) */
    int32_t key_mode;     /* 0 major, 1 minor, -1 tonic only (mode unclear) */
    float key_confidence; /* 0..1 */
    float tail_ratio;     /* RMS of the last tenth / whole: ~1 loops, ~0 decaying hits */
    float peak_db;
    float rms_db;
    float timbre[NOTA_TIMBRE_DIMS];
} NotaSampleAnalysis;
/* Analyses a finished import (the whole decoded buffer). */
NOTA_API NotaResult nota_audio_import_analyze(const NotaAudioImport* job, NotaSampleAnalysis* out);
/* Decodes a file's first max_seconds (<= 0 = all of it) and analyses that. */
NOTA_API NotaResult nota_sample_analyze_file(const char* path_utf8, double max_seconds, NotaSampleAnalysis* out);

/* ---- Instrument tracks, MIDI clips & notes (M2) -------------------------- */
/* Adds an instrument track with no instrument loaded yet (#451). Returns id (>0). */
NOTA_API int32_t nota_engine_add_empty_instrument_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Synth. Returns id (>0). */
NOTA_API int32_t nota_engine_add_instrument_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Physical (physical modeling). id (>0). */
NOTA_API int32_t nota_engine_add_physical_synth_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Aurora (wavetable). id (>0). */
NOTA_API int32_t nota_engine_add_wavetable_synth_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Volt (virtual analog). id (>0). */
NOTA_API int32_t nota_engine_add_volt_synth_track(NotaEngine* engine);
/* Adds an instrument track with External MIDI (kind 19, specs/115): it plays a synth over a MIDI
 * output instead of making sound. No destination yet (nota_external_midi_set). id (>0). */
NOTA_API int32_t nota_engine_add_external_midi_track(NotaEngine* engine);
/* External MIDI's destination (specs/115): an output uid (from nota_midi_output_uid; "" = none,
 * nothing is sent), the name it had when chosen (shown while it is missing), the project output
 * role it follows ("" = the port itself), and a channel 1-16 every message goes on, or 0 = Keep
 * channels (each note on its own MPE member channel 2-16, instrument-wide messages on 1). Only
 * that exact uid is ever sent to — never a port with a similar name, nor one of two listed under
 * the same uid. Makes a new instance — one undo step; the old one releases the notes it holds at
 * its output. NOTA_OK, or NOTA_ERR_INVALID_ARG (not External MIDI, channel out of range). */
NOTA_API NotaResult nota_external_midi_set(NotaEngine* engine, int32_t track_id, const char* output_uid,
    const char* output_name, const char* role_id, int32_t channel);
/* One text field of the destination — 0 output uid, 1 output name, 2 role id — into out (cap
 * bytes, NUL-terminated); returns its full length, or -1 if the track isn't External MIDI. */
NOTA_API int32_t nota_external_midi_text(
    const NotaEngine* engine, int32_t track_id, int32_t field, char* out, int32_t cap);
/* The channel: 1-16, 0 = Keep channels, -1 if the track isn't External MIDI. */
NOTA_API int32_t nota_external_midi_channel(const NotaEngine* engine, int32_t track_id);
/* 0 no destination, 1 sending, 2 unavailable (missing, ambiguous, unplugged), -1 not External MIDI. Any thread. */
NOTA_API int32_t nota_external_midi_status(const NotaEngine* engine, int32_t track_id);
/* Messages dropped because the track's output ring was full (diagnostic). Any thread. */
NOTA_API uint32_t nota_external_midi_dropped(const NotaEngine* engine, int32_t track_id);
/* Project MIDI output roles (specs/115 US4), saved in the undo snapshot. set: the whole table —
 * per role its id, name, bound output uid ("" = unbound) and that output's name; one undo step.
 * count / text: field 0 id, 1 name, 2 output uid, 3 output name (cap bytes, NUL-terminated; the
 * full length, or -1 out of range). rebind: the role's output and every External MIDI track that
 * follows it, channels kept, one undo step; NOTA_ERR_INVALID_ARG for an unknown role or while the
 * transport plays (FR-015). */
NOTA_API NotaResult nota_midi_roles_set(NotaEngine* engine, const char* const* ids, const char* const* names,
    const char* const* output_uids, const char* const* output_names, int32_t count);
NOTA_API int32_t nota_midi_role_count(const NotaEngine* engine);
NOTA_API int32_t nota_midi_role_text(const NotaEngine* engine, int32_t index, int32_t field, char* out, int32_t cap);
NOTA_API NotaResult nota_midi_role_rebind(
    NotaEngine* engine, const char* role_id, const char* output_uid, const char* output_name);
/* Adds an instrument track with the built-in Nota Bass (bass synthesizer). id (>0). */
NOTA_API int32_t nota_engine_add_bass_synth_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Pendulum (generative keys). id (>0). */
NOTA_API int32_t nota_engine_add_pendulum_synth_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Operator (4-op FM). id (>0). */
NOTA_API int32_t nota_engine_add_operator_synth_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Grain (granular). id (>0). */
NOTA_API int32_t nota_engine_add_grain_synth_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Flux (vector-morph, sidechain React). id (>0). */
NOTA_API int32_t nota_engine_add_flux_synth_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Rhythm (drum machine, kind 12). id (>0). */
NOTA_API int32_t nota_engine_add_rhythm_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Monolith (mono Model-D synth, kind 13). id (>0). */
NOTA_API int32_t nota_engine_add_monolith_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Pentad (5-voice Prophet-5-style poly, kind 14). id (>0). */
NOTA_API int32_t nota_engine_add_pentad_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Consort (paraphonic semi-modular synth, kind 15). id (>0). */
NOTA_API int32_t nota_engine_add_consort_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Keys (modelled electric piano, kind 16). id (>0). */
NOTA_API int32_t nota_engine_add_keys_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Mosaic (multisample instrument, kind 17),
 * empty until a program is set. id (>0). */
NOTA_API int32_t nota_engine_add_mosaic_track(NotaEngine* engine);
/* Adds an instrument track with the built-in Nota Twin (two-part morphing analog poly, kind 18).
 * id (>0). */
NOTA_API int32_t nota_engine_add_twin_track(NotaEngine* engine);
/* Adds an instrument track with a Custom instrument (a user's DSP script, kind 20, specs/127),
 * silent until a program is set (nota_engine_custom_set, device -1). id (>0). */
NOTA_API int32_t nota_engine_add_custom_instrument_track(NotaEngine* engine);
/* Nota Mosaic's program — UTF-8 text (grammar in Mosaic.h). Set parses it and starts loading
 * its samples in the background (1 on success, 0 when the track isn't a Mosaic); checkpoint 1
 * makes it one undo step (the instrument is republished — sounding notes stop), 0 edits the
 * live instrument in place (no undo). Get copies up to cap bytes (no terminator) and returns
 * the full length. */
NOTA_API int32_t nota_track_mosaic_set_program(
    NotaEngine* engine, int32_t track_id, const char* text_utf8, int32_t checkpoint);
NOTA_API int32_t nota_track_mosaic_program(const NotaEngine* engine, int32_t track_id, char* out, int32_t cap);
NOTA_API int32_t nota_track_mosaic_status(const NotaEngine* engine, int32_t track_id, NotaMosaicStatus* out);
/* The sample id (nota_sample_info / nota_sample_read) behind a zone of the program, 0 = not loaded. */
NOTA_API int64_t nota_track_mosaic_zone_sample_id(const NotaEngine* engine, int32_t track_id, int32_t zone);
/* A named root that program sample references resolve against ("samples:Downloaded/x.wav"
 * → <samples root>/Downloaded/x.wav). Process-wide. */
NOTA_API void nota_path_root_set(const char* name_utf8, const char* path_utf8);
/* Decodes up to max_seconds of a file's head as mono (channel average) into out (cap
 * frames; out may be null to ask). Returns the frames decoded (≤ cap when out is given),
 * 0 on failure; *sample_rate gets the file's rate. */
NOTA_API int64_t nota_file_decode_mono(
    const char* path_utf8, double max_seconds, float* out, int64_t cap, double* sample_rate);
/* Nota Aurora custom wavetables (specs/053). A table is built from a file, or from frames a
 * project or preset saved, on any thread (the builders touch no engine state), then handed to
 * an oscillator of an Aurora track on the message thread. The engine keeps its own reference;
 * the caller frees its handle. */
typedef struct NotaAuroraTable NotaAuroraTable; /* opaque, immutable once built */
typedef struct NotaAuroraTableInfo {
    int32_t frames;           /* 1..256; 0 = no table in that slot */
    int32_t origin;           /* 0 wavetable file, 1 single cycle, 2 recording */
    int32_t truncated_length; /* 1 = only the first 60 s were read */
    int32_t truncated_frames; /* 1 = frames beyond 256 were dropped */
    int32_t use_custom;       /* track queries only: the source flag */
    int32_t missing;          /* track queries only: 1 = a restore failed; name holds it */
    uint32_t serial;          /* changes whenever the slot's table changes; 0 = none */
    uint8_t hash[16];         /* content hash of the base frames */
    char name[256];           /* UTF-8, NUL-terminated */
} NotaAuroraTableInfo;
enum {
    NOTA_AURORA_OK = 0,
    NOTA_AURORA_ERR_DECODE = -1, /* unreadable or broken file */
    NOTA_AURORA_ERR_FORMAT = -2, /* not WAV / FLAC / MP3 */
    NOTA_AURORA_ERR_SILENT = -3, /* peak below -60 dBFS */
    NOTA_AURORA_ERR_EMPTY = -4,
    NOTA_AURORA_ERR_ARGS = -5
};
/* Decode a file and build a conditioned, band-limited table. *out gets a new handle. */
NOTA_API int32_t nota_aurora_table_build(const char* path_utf8, NotaAuroraTable** out);
/* From already-conditioned frames (2048 floats each): only the mips are rebuilt, so a reload
 * plays exactly what was saved. */
NOTA_API int32_t nota_aurora_table_from_frames(
    const float* frames, int32_t frame_count, const char* name_utf8, int32_t origin, NotaAuroraTable** out);
NOTA_API int32_t nota_aurora_table_info(const NotaAuroraTable* table, NotaAuroraTableInfo* out);
/* The base frames (2048 × frames floats) into out; returns floats written, or the count when out is null. */
NOTA_API int64_t nota_aurora_table_frames(const NotaAuroraTable* table, float* out, int64_t cap);
/* An LFO's wavetable (specs/170): a table, or with a null table one of Aurora's banks (0 Analog,
 * 1 Pulse, 2 Formant, 3 Chroma), or with bank -1 the name of a table that could not be found; a table given
 * with that name is its saved frame, which plays in its place. info
 * fills `out` as a track query does, and returns the bank, or -1. */
NOTA_API int32_t nota_track_modulator_set_table(NotaEngine* engine, int32_t track_id, int32_t mod_id,
    const NotaAuroraTable* table, int32_t bank, const char* missing_name);
NOTA_API int32_t nota_track_modulator_table_info(
    const NotaEngine* engine, int32_t track_id, int32_t mod_id, NotaAuroraTableInfo* out);
NOTA_API int64_t nota_track_modulator_table_read(
    const NotaEngine* engine, int32_t track_id, int32_t mod_id, float* out, int64_t cap);
NOTA_API void nota_aurora_table_free(NotaAuroraTable* table);
/* Put the table into oscillator osc (0/1) and make it the active source. checkpoint 1 = one
 * undo step (the instrument is republished; sounding notes stop), 0 = in place, no undo (a
 * project load). Returns 1, or 0 when the track is not an Aurora or osc is out of range. */
NOTA_API int32_t nota_track_aurora_set_table(
    NotaEngine* engine, int32_t track_id, int32_t osc, const NotaAuroraTable* table, int32_t checkpoint);
/* Remove the imported table from osc (one undo step); it plays its built-in bank again. */
NOTA_API int32_t nota_track_aurora_clear_table(NotaEngine* engine, int32_t track_id, int32_t osc);
/* 1 = play the imported table, 0 = the built-in bank. checkpoint 1 = one undo step (the
 * instrument is republished, as for set_table; no step when nothing changes), 0 = in place,
 * lock-free, no undo (a project or preset load). Inside an unlatched parameter gesture the
 * parameter's value step merges into it, so a bank pick that leaves the imported table
 * undoes as one step. */
NOTA_API int32_t nota_track_aurora_set_source(
    NotaEngine* engine, int32_t track_id, int32_t osc, int32_t use_custom, int32_t checkpoint);
/* Mark osc as missing a table a project named ("" clears). No undo. */
NOTA_API int32_t nota_track_aurora_set_missing(
    NotaEngine* engine, int32_t track_id, int32_t osc, const char* name_utf8);
/* 1 and *out filled (frames 0 when the slot is empty), 0 when the track is not an Aurora. */
NOTA_API int32_t nota_track_aurora_table_info(
    const NotaEngine* engine, int32_t track_id, int32_t osc, NotaAuroraTableInfo* out);
/* The slot's base frames (2048 × frames floats); returns floats written (the count when out is null), 0 if none. */
NOTA_API int64_t nota_track_aurora_table_read(
    const NotaEngine* engine, int32_t track_id, int32_t osc, float* out, int64_t cap);
/* Drawing preview: rep_frames (≤ 16) evenly chosen frames, then grid_frames (≤ 64) evenly chosen
 * frames, each `points` (≤ 256) values back to back: for each of points / 2 slices of the
 * frame, its lowest and highest sample in the order they occur (a min / max outline).
 * Returns floats written (the count needed when out is null). */
NOTA_API int32_t nota_track_aurora_table_preview(const NotaEngine* engine, int32_t track_id, int32_t osc,
    int32_t rep_frames, int32_t grid_frames, int32_t points, float* out, int32_t cap);
/* The state blob with (1) or without (0) the table frames; 0 is what a project save stores
 * beside the tables' own sample files. Size / copy semantics of nota_track_get_plugin_state. */
NOTA_API int32_t nota_track_aurora_state(
    const NotaEngine* engine, int32_t track_id, int32_t include_tables, uint8_t* out, int32_t cap);
/* UI editing channel for the track's instrument (e.g. Nota Rhythm step patterns):
 * id/iarg/farg are instrument-specific (see the instrument's action()). */
NOTA_API void nota_track_instrument_action(NotaEngine* engine, int32_t track_id, int32_t id, int32_t iarg, float farg);
/* Loads a state blob into the track's instrument (as nota_plugin_set_state with device -1) and
 * records what it changed in the instrument's edit state (a Nota Twin's patterns) as one undo
 * step — a preset's sequence undoes with its sound. Returns 1 when applied. */
NOTA_API int32_t nota_track_instrument_set_state_undoable(
    NotaEngine* engine, int32_t track_id, const uint8_t* data, int32_t size);
/* Nota Rhythm Phase 2 — per-voice one-shot samples. set returns 1 on success; info fills the
 * voice's sample id (0 = none); source returns 0 Synth / 1 Sample. */
NOTA_API int32_t nota_track_rhythm_set_voice_sample(
    NotaEngine* engine, int32_t track_id, int32_t voice, const char* path);
NOTA_API int32_t nota_track_rhythm_voice_info(
    const NotaEngine* engine, int32_t track_id, int32_t voice, NotaSamplerInfo* out);
NOTA_API int32_t nota_track_rhythm_voice_source(const NotaEngine* engine, int32_t track_id, int32_t voice);
/* Nota Rhythm per-voice insert chains: built-in effects (the rack chain kinds 0..21 except 5) run on
 * one voice's signal before the kit bus. voice 0..7; dev indexes the voice's chain. add returns the
 * new index or -1; remove/move return 1 on success. Params use each device's own units (min..max).
 * The kit label names the factory kit the voices were loaded from ("" = none); display only. */
NOTA_API int32_t nota_rhythm_voice_device_count(const NotaEngine* engine, int32_t track_id, int32_t voice);
/* A voice effect's lineage at this position, or zero when absent. */
NOTA_API uint64_t nota_rhythm_voice_device_id(const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev);
/* Returns the required byte count, including when out is null. Copies up to capacity bytes. */
NOTA_API int32_t nota_rhythm_voice_device_get_state(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, uint8_t* out, int32_t capacity);
/* Restore an effect's state blob on the control thread. An empty blob clears optional state. */
NOTA_API NotaResult nota_rhythm_voice_device_set_state(
    NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, const uint8_t* data, int32_t size);
NOTA_API int32_t nota_rhythm_add_voice_device(NotaEngine* engine, int32_t track_id, int32_t voice, int32_t device_kind);
NOTA_API int32_t nota_rhythm_remove_voice_device(NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev);
NOTA_API int32_t nota_rhythm_move_voice_device(
    NotaEngine* engine, int32_t track_id, int32_t voice, int32_t from_index, int32_t to_index);
NOTA_API const char* nota_rhythm_voice_device_name(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev);
NOTA_API int32_t nota_rhythm_voice_device_builtin_kind(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev);
NOTA_API int32_t nota_rhythm_voice_device_param_count(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev);
NOTA_API const char* nota_rhythm_voice_device_param_name(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, int32_t param);
NOTA_API float nota_rhythm_voice_device_param_min(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, int32_t param);
NOTA_API float nota_rhythm_voice_device_param_max(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, int32_t param);
NOTA_API float nota_rhythm_voice_device_param_get(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, int32_t param);
NOTA_API void nota_rhythm_voice_device_param_set(
    NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, int32_t param, float value);
NOTA_API int32_t nota_rhythm_voice_device_bypassed(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev);
NOTA_API void nota_rhythm_set_voice_device_bypassed(
    NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, int32_t bypassed);
/* Voice-device telemetry: same semantics as nota_device_gain_reduction / _scope / _layer_wave / _text / _action. */
NOTA_API float nota_rhythm_voice_device_gain_reduction(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev);
NOTA_API int32_t nota_rhythm_voice_device_scope(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, float* out, int32_t max_samples);
NOTA_API int32_t nota_rhythm_voice_device_layer_wave(const NotaEngine* engine, int32_t track_id, int32_t voice,
    int32_t dev, int32_t layer, float* out, int32_t max_samples);
NOTA_API int32_t nota_rhythm_voice_device_text(
    const NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, int32_t id, char* out, int32_t cap);
NOTA_API void nota_rhythm_voice_device_action(
    NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, int32_t id, int32_t iarg, float farg);
NOTA_API NotaResult nota_rhythm_voice_device_load_file(
    NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, const char* path);
NOTA_API const char* nota_rhythm_kit_name(const NotaEngine* engine, int32_t track_id);
NOTA_API void nota_rhythm_set_kit_name(NotaEngine* engine, int32_t track_id, const char* name);
/* Nota Rhythm macros. The eight values are the instrument's macro1..macro8 plugin params; these edit
 * their names and mappings. A mapping drives a target over [lo, hi] in the target's own units: device
 * -1 = one of the Rhythm's own params (param = its plugin-param index, 0..1), device >= 0 = param of
 * that device on voice's FX chain. add returns the mapping index or -1; clear drops every mapping and
 * name (the values stay). */
NOTA_API const char* nota_rhythm_macro_name(const NotaEngine* engine, int32_t track_id, int32_t macro);
NOTA_API void nota_rhythm_set_macro_name(NotaEngine* engine, int32_t track_id, int32_t macro, const char* name);
NOTA_API int32_t nota_rhythm_add_macro_mapping(NotaEngine* engine, int32_t track_id, int32_t macro, int32_t voice,
    int32_t device, int32_t param, float lo, float hi);
NOTA_API int32_t nota_rhythm_macro_mapping_count(const NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_rhythm_macro_mapping_info(const NotaEngine* engine, int32_t track_id, int32_t index,
    int32_t* macro, int32_t* voice, int32_t* device, int32_t* param, float* lo, float* hi, int32_t* curve);
NOTA_API int32_t nota_rhythm_remove_macro_mapping(NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_rhythm_set_macro_mapping_range(
    NotaEngine* engine, int32_t track_id, int32_t index, float lo, float hi);
NOTA_API int32_t nota_rhythm_set_macro_mapping_curve(
    NotaEngine* engine, int32_t track_id, int32_t index, int32_t curve);
NOTA_API void nota_rhythm_clear_macros(NotaEngine* engine, int32_t track_id);
/* Adds an instrument track with the built-in sampler loaded from a file.
 * Returns id (>0), or 0 on failure (decode error). */
NOTA_API int32_t nota_engine_add_sampler_track(
    NotaEngine* engine, const char* path_utf8, int32_t root_note, int32_t loop);
/* Adds an empty Sampler instrument track (a sample is loaded later). Returns id (>0). */
NOTA_API int32_t nota_engine_add_sampler_instrument_track(NotaEngine* engine);
/* Loads a sample file into an existing Sampler track (keeps its params). 1 = ok, 0 = fail. */
NOTA_API int32_t nota_track_set_sampler_sample(
    NotaEngine* engine, int32_t track_id, const char* path_utf8, int32_t root_note);
/* Loads a sample file into an existing Nota Grain track (kind 10, keeps params). 1 = ok. */
NOTA_API int32_t nota_track_set_grain_sample(
    NotaEngine* engine, int32_t track_id, const char* path_utf8, int32_t root_note);
/* Sets the Grain's root note — the key that plays the sample at its own pitch (lock-free). 1 = ok. */
NOTA_API int32_t nota_track_set_grain_root(NotaEngine* engine, int32_t track_id, int32_t root_note);
/* Sets the Sampler's root note (lock-free). 1 = ok. */
NOTA_API int32_t nota_track_set_sampler_root(NotaEngine* engine, int32_t track_id, int32_t root_note);
/* Live playback position of the Sampler (0..1 of the sample, -1 = silent) for the UI cursor. */
NOTA_API float nota_track_sampler_play_position(const NotaEngine* engine, int32_t track_id);
/* Adds an empty MIDI clip to an instrument track. Returns clip index (>=0) or -1. */
NOTA_API int32_t nota_track_add_midi_clip(NotaEngine* engine, int32_t track_id, double start_beat, double length_beats);
/* Replaces all notes of a MIDI clip (Piano Roll edits push the whole set). */
NOTA_API NotaResult nota_clip_set_notes(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, const NotaNoteData* notes, int32_t count);
/* Same, but a LIVE update with no undo checkpoint (piano-roll drag pushing every frame). */
NOTA_API NotaResult nota_clip_set_notes_live(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, const NotaNoteData* notes, int32_t count);
/* Currently-pressed live-input pitches (keyboard + MIDI). Returns count written to `out`. */
NOTA_API int32_t nota_engine_live_held_notes(const NotaEngine* engine, int32_t* out, int32_t max_n);
/* The pitches a track's instrument is held on, whatever holds them (clips, Session, live input,
   MIDI routed from other tracks), after MIDI effects: out_bits[0] = pitches 0..63,
   out_bits[1] = 64..127, bit = pitch % 64. Returns how many are held; 0 and cleared bits for an
   unknown track, a frozen one or one whose instrument is missing or bypassed. Lock-free; for drawing. */
NOTA_API int32_t nota_track_sounding_notes(const NotaEngine* engine, int32_t track_id, uint64_t out_bits[2]);
/* Reads notes of a clip into `out` (length >= max_notes). Returns note count written. */
NOTA_API int32_t nota_clip_get_notes(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, NotaNoteData* out, int32_t max_notes);
NOTA_API int32_t nota_clip_note_count(const NotaEngine* engine, int32_t track_id, int32_t clip_index);
/* Recorded MPE lives in an engine-wide store of immutable curves; a note refers to one by
 * NotaNoteData.expr_id. create stores `count` points (any order; per dim sorted by beat)
 * and returns the new id (0 when there are no points). points copies a curve out
 * (out = NULL → just the count). Ids stay valid for the life of the engine. */
NOTA_API int32_t nota_note_expr_create(NotaEngine* engine, const NotaExprPoint* points, int32_t count);
NOTA_API int32_t nota_note_expr_points(
    const NotaEngine* engine, int32_t expr_id, NotaExprPoint* out, int32_t max_points);

/* ---- Live MIDI input, arming & recording (M2) ---------------------------- */
NOTA_API NotaResult nota_track_set_armed(NotaEngine* engine, int32_t track_id, int32_t armed);
/* Live note events (on-screen keyboard / CoreMIDI). Routed to armed instrument
 * tracks; captured into the record clip while recording. Lock-free. */
NOTA_API NotaResult nota_engine_note_on(NotaEngine* engine, int32_t pitch, float velocity);
NOTA_API NotaResult nota_engine_note_off(NotaEngine* engine, int32_t pitch);
/* A live note-off with its release velocity (0..1), as a MIDI note-off message carries it. */
NOTA_API NotaResult nota_engine_note_off_velocity(NotaEngine* engine, int32_t pitch, float release_velocity);
/* Live notes addressed to one track, armed or not (Nota Remote: each phone plays its
 * own track). Recorded only when that track holds the take. Safe from any thread. */
NOTA_API NotaResult nota_track_note_on(NotaEngine* engine, int32_t track_id, int32_t pitch, float velocity);
NOTA_API NotaResult nota_track_note_off(NotaEngine* engine, int32_t track_id, int32_t pitch);
NOTA_API NotaResult nota_track_note_off_velocity(
    NotaEngine* engine, int32_t track_id, int32_t pitch, float release_velocity);
/* Per-note expression (MPE) for live notes: dim 0 = pitch bend in semitones, 1 = pressure
 * 0..1, 2 = slide (CC74 timbre) 0..1 with 0.5 neutral, 3 = sustain pedal (CC64) 0..1 (down at >= 0.5) —
 * instrument-wide only (pitch -1). pitch -1 addresses the whole instrument; its bend is
 * the wheel normalized -1..+1 (the synth applies its own range).
 * A note-on resets the note's expression; send it after the note-on. The engine_ form
 * reaches the tracks live notes reach; the track_ form one track (Nota Remote). */
NOTA_API NotaResult nota_engine_note_expression(NotaEngine* engine, int32_t pitch, int32_t dim, float value);
NOTA_API NotaResult nota_track_note_expression(
    NotaEngine* engine, int32_t track_id, int32_t pitch, int32_t dim, float value);

/* ---- MIDI controllers (specs/020) ----------------------------------------
 * Instrument-wide controllers, one id space: ctl 0..127 = that CC, NOTA_CTL_PITCH_WHEEL,
 * NOTA_CTL_CHANNEL_PRESSURE. Values are normalised: a CC 0..1 (data / 127; CC64-69 are
 * switches, on at >= 0.5), the wheel -1..+1 (centre 0), pressure 0..1. Data entry / RPN /
 * NRPN (6, 38, 96-101) and channel mode (120-127) are reserved: refused everywhere.
 * The instrument-wide expression above (pitch -1, dim 0..3) is the wheel / pressure / CC74 /
 * CC64 of this space. */
#define NOTA_CTL_PITCH_WHEEL 128
#define NOTA_CTL_CHANNEL_PRESSURE 129
#define NOTA_CTL_COUNT 130
/* Live controller input, like note_on: the engine_ form reaches the tracks live notes reach,
 * the track_ form one track. Plays now and is recorded into the take when it records. Safe
 * from any thread. */
NOTA_API NotaResult nota_engine_controller(NotaEngine* engine, int32_t ctl, float value);
NOTA_API NotaResult nota_track_controller(NotaEngine* engine, int32_t track_id, int32_t ctl, float value);
NOTA_API NotaResult nota_track_cc(NotaEngine* engine, int32_t track_id, int32_t cc, int32_t value, int32_t channel);
/* The last value the engine delivered to the track's instrument for `ctl` (live, clip or
 * automation), NaN when none since the instrument was created. A read for tests and meters. */
NOTA_API float nota_track_delivered_controller(const NotaEngine* engine, int32_t track_id, int32_t ctl);
/* A MIDI clip's controller curves (clip-local beats; may start before 0 like a pickup note).
 * list fills the ctls holding data (ascending) and returns their count (out may be NULL).
 * get(out=NULL) returns the point count. set replaces the curve (count 0 removes it; points
 * in any order, the last one given per beat kept); one undo step, plays from the next block. */
NOTA_API int32_t nota_midi_clip_ctl_list(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t* out_ctls, int32_t cap);
NOTA_API int32_t nota_midi_clip_ctl_get(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t ctl, NotaAutomationPoint* out, int32_t cap);
NOTA_API NotaResult nota_midi_clip_ctl_set(NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t ctl,
    const NotaAutomationPoint* pts, int32_t count);
/* The same for a Session slot's clip (beats in [0, slot length)). */
NOTA_API int32_t nota_session_ctl_list(
    const NotaEngine* engine, int32_t track_id, int32_t scene, int32_t* out_ctls, int32_t cap);
NOTA_API int32_t nota_session_ctl_get(
    const NotaEngine* engine, int32_t track_id, int32_t scene, int32_t ctl, NotaAutomationPoint* out, int32_t cap);
NOTA_API NotaResult nota_session_ctl_set(
    NotaEngine* engine, int32_t track_id, int32_t scene, int32_t ctl, const NotaAutomationPoint* pts, int32_t count);
/* Device-free self-test of controller curves: value at a beat (switch + linear), split / slice,
 * chase and end-of-clip release on the playback wire, the recording fold (overdub touched
 * range). 0 = pass, else the number of the first failed check. */
NOTA_API int32_t nota_engine_midi_ctl_selftest(NotaEngine* engine);
/* Audition target: live notes also reach this track even when unarmed (rack/drum
 * pad preview). Pass -1 to clear. */
NOTA_API void nota_engine_set_audition_track(NotaEngine* engine, int32_t track_id);
/* Arm/disarm recording. When enabled and the transport is playing, live notes on
 * the armed instrument track are recorded into a clip. */
NOTA_API NotaResult nota_engine_set_recording(NotaEngine* engine, int32_t enabled);
NOTA_API int32_t nota_engine_is_recording(const NotaEngine* engine);
/* Discard the take in progress and record it again (#185, specs/078). Drops everything the
 * take wrote — audio, loop passes, MIDI notes/controllers/expression, a clip it created,
 * automation written while recording — with no undo or redo step, then:
 *  - Arrangement: returns to where the transport was started for the take (its start when
 *    the take started the transport, else the Play position) and records again, counting in
 *    again when the take did;
 *  - Session slot: leaves other clips and the transport running and records into the same
 *    slot again from the next launch quantum (immediately when quantize is off).
 * Returns 0 nothing was recording (no change), 1 Arrangement take retried, 2 Session slot
 * take retried, -1 discarded but recording could not start again (see
 * nota_engine_record_start_status). Message thread. */
NOTA_API int32_t nota_engine_retry_take(NotaEngine* engine);
/* Why the last set_recording(1) did (not) start: 0 ok, 1 no armed track, 2 audio input failed,
 * 3 ok — a performance-only pass: nothing armed while a Session clip plays or waits, so the take
 * records the Session performance alone (#971). Every Arrangement take also writes the Session
 * clips that play during it onto the Arrangement when it stops.
 * Also why the last Session slot did (not) start: 4 an Arrangement audio take is running, which a
 * Session audio slot can't record alongside; that take goes on unchanged (#1026). */
NOTA_API int32_t nota_engine_record_start_status(const NotaEngine* engine);
/* What the running take has heard of the Session so far (#971): one span per Session clip that
 * played, in the order they started. A span still playing ends at the playhead (open = 1). The
 * Arrangement draws them while recording; the clips themselves are written when the take stops.
 * An armed audio track's spans are left out (its input take wins there). Fills up to `cap`
 * spans and returns how many there are (0 when no take runs). Message thread. */
typedef struct NotaPassSpan {
    int32_t trackId;
    int32_t slot; /* the Session slot (scene index) that played; <= -2 = a clip that has left its slot,
                   * kept by the take: while it runs, the slot getters (length, gain, notes, clip props,
                   * clip name, peaks) read it by this number */
    double startBeat;
    double endBeat;
    double slotPos; /* the slot's loop position at startBeat */
    int32_t open;   /* 1 = still playing */
    int32_t warped; /* 1 = an audio slot that is warped (its waveform follows the tempo map) */
} NotaPassSpan;
NOTA_API int32_t nota_engine_session_pass_spans(const NotaEngine* engine, NotaPassSpan* out, int32_t cap);
/* Live audio-capture geometry for drawing a growing take: the armed track id
 * (0 when not capturing) and the beat where the current take began. */
NOTA_API int32_t nota_engine_audio_record_track(const NotaEngine* engine);
NOTA_API double nota_engine_audio_record_start_beat(const NotaEngine* engine);
/* Length (beats) captured so far in the in-progress take (for the growing live box). */
NOTA_API double nota_engine_audio_record_length_beats(const NotaEngine* engine);
/* Reserved id for the master effect chain — pass it to the track device/name/colour ops
 * to drive the master through the same path as a track. */
NOTA_API int32_t nota_engine_master_track_id(const NotaEngine* engine);
/* Live min/max peaks (interleaved, out_min_max[2*max_points]) over the in-progress
 * capture buffer so the take draws a growing waveform. Returns buckets written. */
NOTA_API int32_t nota_engine_audio_record_peaks(const NotaEngine* engine, float* out_min_max, int32_t max_points);
/* A take records every armed audio track (specs/086): the tracks it is recording right now
 * (up to `cap` ids into `out`, returns how many), and the same live geometry per track. */
NOTA_API int32_t nota_engine_recording_tracks(const NotaEngine* engine, int32_t* out, int32_t cap);
NOTA_API double nota_engine_audio_record_length_beats_of(const NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_engine_audio_record_peaks_of(
    const NotaEngine* engine, int32_t track_id, float* out_min_max, int32_t max_points);
/* Live min/max peaks over [from_beat, to_beat) relative to the take's start (or loop start
 * during a loop take), divided evenly into `max_points` buckets. Buckets outside captured
 * frames are written as sentinel (min = 1, max = -1). Returns buckets written. */
NOTA_API int32_t nota_engine_audio_record_peaks_range(const NotaEngine* engine, int32_t track_id, float* out_min_max,
    int32_t max_points, double from_beat, double to_beat);
/* Channel count of the live capture lane on `track_id` (1 = mono, 2 = stereo, 0 = not recording). */
NOTA_API int32_t nota_engine_audio_record_channels(const NotaEngine* engine, int32_t track_id);
/* Same as nota_engine_audio_record_peaks_range with explicit channel selector:
 * 0 = mix, 1 = left, 2 = right (mono lanes fall back to mix). */
NOTA_API int32_t nota_engine_audio_record_peaks_range_ch(const NotaEngine* engine, int32_t track_id, int32_t channel,
    float* out_min_max, int32_t max_points, double from_beat, double to_beat);
/* Armed tracks the last take start could not record, with a reason each: 1 input not on the
 * device, 2 too many lanes, 3 input switched off, 4 records another track while the take records
 * the hardware input (or the other way round). Returns the count. */
NOTA_API int32_t nota_engine_record_skipped(
    const NotaEngine* engine, int32_t* track_ids, int32_t* reasons, int32_t cap);
/* One note held into the in-progress MIDI take (live-recording preview). */
typedef struct NotaRecordHeldNote {
    int32_t pitch;     /* 0..127 */
    int32_t source;    /* 0 live input (keyboard, MIDI, Remote), 1 routed MIDI ("MIDI In") */
    double start_beat; /* arrangement: absolute timeline beat, may precede the take's clip
                             and be < 0 (played on the count-in before 1.1);
                             Session: slot-local beat */
    float velocity;    /* 0..1 */
} NotaRecordHeldNote;
/* Notes currently held into the in-progress MIDI take — keys down that will be written
 * into the take on release — for drawing them growing. Copies up to max_n entries and
 * returns the count (0 when no MIDI take is recording or nothing is held; out may be NULL
 * to query it). Optional outputs: *track_id the take's track (0 = none), *session_scene
 * the Session scene being recorded (-1 = arrangement take), *now_beat the capture clock
 * (the held notes' right edge; runs during the count-in too, in start_beat's coordinates).
 * Lock-free; call from the UI thread. */
NOTA_API int32_t nota_engine_record_held_notes(const NotaEngine* engine, NotaRecordHeldNote* out, int32_t max_n,
    int32_t* track_id, int32_t* session_scene, double* now_beat);
/* Message-thread pump: materialises recorded notes into clips and drains engine
 * events. Call periodically from the UI (e.g. the position timer). */
NOTA_API NotaResult nota_engine_poll(NotaEngine* engine);

/* ---- Undo / redo (M6-6) -------------------------------------------------- */
/* Undo/redo of structural edits (tracks, clips, notes, device chains, session
 * slots, arrangement sections) — restores a retained Graph snapshot — and of volume /
 * pan / master volume (009) and device-parameter (016) steps made through value
 * gestures. Returns NOTA_OK if a step was applied, NOTA_ERR_UNKNOWN if there was nothing
 * to undo/redo. Mute, solo, sends, bypass and the transport are not covered. */
NOTA_API NotaResult nota_engine_undo(NotaEngine* engine);
NOTA_API NotaResult nota_engine_redo(NotaEngine* engine);
NOTA_API int32_t nota_engine_can_undo(const NotaEngine* engine);
NOTA_API int32_t nota_engine_can_redo(const NotaEngine* engine);
/* Undo group: the edits made between begin and end undo as ONE step (e.g. replacing a
 * device in place = add + move + remove). Nests; pair every begin with an end. */
NOTA_API void nota_engine_undo_group_begin(NotaEngine* engine);
NOTA_API void nota_engine_undo_group_end(NotaEngine* engine);
/* Close the innermost open group instead of ending it (specs/127). When it is the
 * outermost one, everything since its begin is reverted and no undo step is left; the
 * redo branch is what it was at that begin. Returns 1 when it reverted, 0 when the group
 * was nested (it just closes; the enclosing group decides) or none was open. Message
 * thread. Mute, solo, sends, bypass and the transport are not reverted (see undo). */
NOTA_API int32_t nota_engine_undo_group_cancel(NotaEngine* engine);
/* How many undoable edits were made so far, those inside a group included. It only grows, and
 * mix value gestures, undo, redo and edits made while suspended do not count: a gesture that
 * reads it after each edit of its own sees whether another edit came between. Message thread. */
NOTA_API uint64_t nota_engine_edit_count(const NotaEngine* engine);
/* While suspended, edits push no undo step and leave the redo branch as it is: a script
 * listener's edits during playback are performance, not history (specs/127 research R5).
 * Nests; pair every suspend with a resume. Message thread. */
NOTA_API void nota_engine_history_suspend(NotaEngine* engine);
NOTA_API void nota_engine_history_resume(NotaEngine* engine);
/* Drop the undo and redo history without touching the session: the current state
 * becomes the baseline (e.g. a freshly built default project). Open undo groups are
 * closed. Message thread only. No-op for a null engine. */
NOTA_API void nota_engine_clear_undo_history(NotaEngine* engine);

/* ---- Value undo (009, 016) ----------------------------------------------- */
/* Volume / pan / master volume and device-parameter changes become undo steps through
 * gestures. A gesture
 * records its targets' values at begin and, at end, pushes ONE undo step with the values
 * that changed (none changed → no step). If a structural checkpoint was pushed during the
 * gesture (automation recording) the step merges into it. The plain setters never record:
 * automation playback, loads and internal edits make no steps. Message thread only. */
#define NOTA_MIX_TRACK_VOLUME 0
#define NOTA_MIX_TRACK_PAN 1
#define NOTA_MIX_MASTER_VOLUME 2
#define NOTA_MIX_DEVICE_PARAM 3      /* audio effect: device_index = chain position */
#define NOTA_MIX_MIDI_DEVICE_PARAM 4 /* MIDI effect: device_index = MIDI-FX chain position */
#define NOTA_MIX_PLUGIN_PARAM 5      /* normalized 0..1; device_index -1 = the instrument */
#define NOTA_MIX_PRESET_TAG                                                                                            \
    6                               /* a device's preset tag (specs/048): device_index as the
                                         * surface needs, param_index = the surface (below) */
#define NOTA_MIX_TRACK_SEND 8       /* device_index = the bus now; the step keeps its return (specs/166) */
#define NOTA_MIX_MODULATOR_PARAM 11 /* a modulator's field: device_index = its id, param_index = the field */
#define NOTA_MIX_CABLE_DEPTH 13     /* device_index = the cable's number on its track (specs/170) */
/* A Drum Rack's pad (specs/167): device_index = its chain now; the step keeps the chain wherever it
 * moves. param_index = one of the controls below, or a parameter of the pad's instrument from 0. */
#define NOTA_MIX_PAD_PARAM 12
#define NOTA_MIX_PAD_GAIN (-2)
#define NOTA_MIX_PAD_PAN (-3)
#define NOTA_MIX_PAD_TUNE (-4)
#define NOTA_MIX_PAD_DECAY (-5)

typedef struct NotaMixTarget {
    int32_t kind;         /* NOTA_MIX_* */
    int32_t track_id;     /* ignored for NOTA_MIX_MASTER_VOLUME; the master chain = master id */
    int32_t device_index; /* parameter kinds, the bus of a send, a pad's chain (-1 otherwise) */
    int32_t param_index;  /* parameter kinds only (-1 otherwise) */
} NotaMixTarget;

/* Returns a handle > 0, or 0 if no target is valid (a missing track, device or param). */
NOTA_API int32_t nota_mix_gesture_begin(NotaEngine* engine, const NotaMixTarget* targets, int32_t count);
/* Ends the gesture; unknown / already-ended handles are ignored. */
NOTA_API void nota_mix_gesture_end(NotaEngine* engine, int32_t handle);

/* ---- Preset tags (specs/048) --------------------------------------------- */
/* Which preset a device was loaded from: its id, display name and the parameter values right
 * after it applied. surface: 0 audio effect (index = chain position), 1 the track's instrument
 * (index ignored), 2 MIDI effect (index = MIDI-FX chain position). A tag is an index into an
 * engine table, 0 = none; copies, duplicates and moves keep it, and a mix gesture with a
 * NOTA_MIX_PRESET_TAG target makes setting it part of that undo step. Message thread only. */
NOTA_API int32_t nota_track_device_preset_tag(
    const NotaEngine* engine, int32_t track_id, int32_t surface, int32_t index); /* -1 no device */
/* Sets a new tag (an empty or null preset_id clears it: Init). base = the loaded values
 * (base_count of them); null = the values the device holds now. Returns the tag, -1 no device. */
NOTA_API int32_t nota_track_device_set_preset_tag(NotaEngine* engine, int32_t track_id, int32_t surface, int32_t index,
    const char* preset_id, const char* name, const float* base, int32_t base_count);
/* A tag's id and name (NUL-terminated, truncated to the caps) and up to base_cap loaded values;
 * returns the number of values, -1 for no tag. */
NOTA_API int32_t nota_preset_tag_info(const NotaEngine* engine, int32_t tag, char* preset_id, int32_t id_cap,
    char* name, int32_t name_cap, float* base, int32_t base_cap);
/* 1 when a sound parameter differs from the tag's values by more than 1/10000 of its range
 * (view settings — the card size, EQ-8's analyzer — are left out; a CV-modulated parameter
 * counts by its link base), 0 when it holds them, -1 with no tag or no device. */
NOTA_API int32_t nota_track_device_preset_modified(
    const NotaEngine* engine, int32_t track_id, int32_t surface, int32_t index);
NOTA_API int32_t nota_engine_preset_tag_selftest(NotaEngine* engine);

/* ---- Stereo measurements (008) ------------------------------------------- */
/* What each track, return and the master sends to the master, post-fader and post-pan,
 * averaged over ~300 ms: level, where it sits (balance on the pan scale: a mono source
 * panned to p measures p), how wide it is (1 - correlation, clamped 0..1) and the
 * correlation. Groups are not measured. Message thread; lock-free reads. */
typedef struct NotaStereoMeasure {
    int32_t track_id;  /* a track / return id, or nota_engine_master_track_id() */
    float level_db;    /* RMS of the pair, dBFS; -200 for silence */
    float balance;     /* -1 (left) .. +1 (right) */
    float width;       /* 0 (mono) .. 1 (unrelated or anti-phase) */
    float correlation; /* -1 .. +1; 0 when either side is silent */
} NotaStereoMeasure;

/* Fills up to cap rows (tracks and returns in track order, the master last) and returns
 * the number available (call again with a bigger buffer if it exceeds cap). */
NOTA_API int32_t nota_engine_stereo_measures(const NotaEngine* engine, NotaStereoMeasure* out, int32_t cap);

/* Device-free: a mix step whose track no longer exists is passed over by undo/redo.
 * Clears the history. Returns 1 on success. */
NOTA_API int32_t nota_engine_mix_undo_selftest(NotaEngine* engine);

/* The master volume (linear), as set by nota_engine_set_master_volume or undo/redo. */
NOTA_API float nota_engine_master_volume(const NotaEngine* engine);

/* ---- Pan law (006) ------------------------------------------------------- */
/* How a track's or return's pan is applied to a stereo signal. Project-wide, part of
 * the graph snapshot (undo/redo restore it). BALANCE (the default, and every project
 * before format v21): the opposite channel is attenuated. STEREO: the whole image
 * moves — the far channel is folded into the near side, a mono fold at full pan.
 * Identical for mono material and at centre. Groups, clip pan envelopes and rack-chain
 * pans are not affected. */
#define NOTA_PAN_LAW_BALANCE 0
#define NOTA_PAN_LAW_STEREO 1

/* Set the law. checkpoint = 1: one undo step (user edit); 0: no undo entry (project
 * load / new-project baseline). A change while playing crossfades over 10 ms.
 * NOTA_ERR_INVALID_ARG for an unknown law; NOTA_OK (no-op, no undo step) if unchanged.
 * Message thread only. */
NOTA_API NotaResult nota_engine_set_pan_law(NotaEngine* engine, int32_t law, int32_t checkpoint);

/* Current law (authoring graph). NOTA_PAN_LAW_BALANCE for a null engine. */
NOTA_API int32_t nota_engine_pan_law(const NotaEngine* engine);

/* ---- Arrangement sections (016) ----------------------------------------- */
/* Named spans of arrangement time (Intro / Verse / Drop), project-level data in the graph
 * snapshot: undo/redo restore them, a reset (load / new) clears them. Sorted by start. */
typedef struct NotaSection {
    double start_beat;
    double length_beats;
    const char* name_utf8; /* NULL = "" */
} NotaSection;

NOTA_API int32_t nota_engine_section_count(const NotaEngine* engine);
/* Out-of-range index: 0.0 / 0.0 / "". The name stays valid until the next edit. */
NOTA_API double nota_engine_section_start(const NotaEngine* engine, int32_t index);
NOTA_API double nota_engine_section_length(const NotaEngine* engine, int32_t index);
NOTA_API const char* nota_engine_section_name(const NotaEngine* engine, int32_t index);
/* Replace the list: sorted by start, entries with length <= 0 dropped, start clamped to
 * >= 0. checkpoint = 1: one undo step (user edit; an identical list makes none); 0: no
 * undo entry (project load). count 0 clears. Message thread only. */
NOTA_API NotaResult nota_engine_set_sections(
    NotaEngine* engine, const NotaSection* sections, int32_t count, int32_t checkpoint);
/* Section edits that carry the arrangement with them (specs/073). Indices are into the
 * start-sorted section list. Each is one undo step covering clips (audio + MIDI, cut at the
 * edges), automation (every track, the master track, master volume), take lanes and the
 * sections; the playhead does not move. NOTA_ERR_INVALID_ARG (nothing changed) for an index
 * out of range, a section that overlaps another, a target inside an overlap, or a no-op.
 * Message thread only.
 * move: insert section `index` at boundary `to_boundary` (0..count: before section k, or
 * after the last when == count); the sections in between shift by its length, the song's
 * length is unchanged.
 * duplicate_with_content: a copy of the section and everything in its span goes right after
 * it (same name; automatic stays automatic); the rest of the song moves later by its length.
 * delete_with_content: the section and everything in its span go; the rest moves earlier. */
NOTA_API NotaResult nota_section_move(NotaEngine* engine, int32_t index, int32_t to_boundary);
NOTA_API NotaResult nota_section_duplicate_with_content(NotaEngine* engine, int32_t index);
NOTA_API NotaResult nota_section_delete_with_content(NotaEngine* engine, int32_t index);
/* 1 when section `index` overlaps another (the with-content edits are unavailable), else 0. */
NOTA_API int32_t nota_section_overlaps(const NotaEngine* engine, int32_t index);

/* ---- Project load (M7-6) ------------------------------------------------- */
/* Clear the session to an empty project: stop transport, drop all tracks,
 * reset the track-id counter and undo/redo history. Message thread only. */
NOTA_API void nota_engine_reset(NotaEngine* engine);
/* Instrument identity for save: 0=Synth, 1=Sampler, -1=plugin/unknown,
 * -2=no instrument (audio/return track). */
NOTA_API int32_t nota_track_instrument_kind(const NotaEngine* engine, int32_t track_id);
/* Which instrument the track holds (specs/043), for UI state kept per instrument: the same value
 * while it is edited (a rack edit included) and when it moves to another track or comes back by
 * undo; a new, replaced, pasted or copied instrument has another. 0 = no instrument. Compare it,
 * don't decode it. */
NOTA_API int64_t nota_track_instrument_id(const NotaEngine* engine, int32_t track_id);
// Stable live identity for Global routing nodes. chain=-1 addresses the track; otherwise
// rack_address uses RackDev addressing. kind: 0 instrument, 1 audio FX, 2 MIDI FX, 3 chain,
// 4 track boundary (chain=-1, slot ignored), 5 modulator (chain=-1, slot=mod id). Track identity survives structural clones,
// but changes on duplication or project reset even when a numeric track id is reused.
// Missing/invalid objects return 0. UI persistence remaps these process-local ids on load.
NOTA_API uint64_t nota_routing_object_id(
    const NotaEngine* engine, int32_t track_id, int32_t rack_address, int32_t chain, int32_t kind, int32_t slot);
// Monotonic post-MIDI-FX event block count for the given track boundary identity.
NOTA_API uint64_t nota_routing_midi_output_serial(const NotaEngine* engine, int32_t track_id, uint64_t identity);
// Request a short detector telemetry window and read a cable's actual input.
NOTA_API void nota_routing_request_key_activity(NotaEngine* engine);
NOTA_API void nota_routing_key_activity(const NotaEngine* engine, int32_t track, int32_t rack, int32_t chain,
    int32_t kind, int32_t slot, uint64_t identity, float* peak, uint64_t* midi_serial);
NOTA_API void nota_routing_output_activity(const NotaEngine* engine, int32_t track, int32_t rack, int32_t chain,
    int32_t kind, int32_t slot, uint64_t identity, float* peak, uint64_t* midi_serial);
// Addressed sidechain transaction: kind 0 instrument / 1 audio effect; chain -1
// top level, otherwise rack_address uses RackDev addressing (including nested Drum Rack).
// Returns 0 success, -1 invalid endpoint/settings, -2 full route pool; failure is a
// no-op. One graph snapshot/undo step includes key, tap, gain and mix. No DSP clone.
// Detector signal capability: 0 unavailable, 1 audio, 2 post-FX MIDI key.
NOTA_API int32_t nota_routing_sidechain_kind(
    const NotaEngine* engine, int32_t track_id, int32_t rack_address, int32_t chain, int32_t kind, int32_t slot);
NOTA_API int32_t nota_routing_set_sidechain(NotaEngine* engine, int32_t track_id, int32_t rack_address, int32_t chain,
    int32_t kind, int32_t slot, int32_t source, int32_t part, int32_t pre, float gain_db, float mix);
NOTA_API int32_t nota_routing_sidechain(const NotaEngine* engine, int32_t track_id, int32_t rack_address, int32_t chain,
    int32_t kind, int32_t slot, int32_t* source, int32_t* part, int32_t* pre, float* gain_db, float* mix);
// Checked parallel send connection commands. Targets are Return track ids, never bus
// indices. A batch (at most 4 unique targets) is one undo step; 0 disconnects. Non-finite,
// stale or cyclic edits change neither routing nor history. Signed levels retain the
// existing send-gain behavior. Ordinary mixer
// send-level faders remain undo-free; this command records explicit cable edits.
NOTA_API NotaResult nota_track_set_send_connections(
    NotaEngine* engine, int32_t track_id, const int32_t* return_track_ids, const float* levels, int32_t count);
/* 1 if the track's instrument responds to per-note expression (MPE), else 0. */
NOTA_API int32_t nota_track_instrument_supports_mpe(const NotaEngine* engine, int32_t track_id);
/* Built-in device kind (0=EQ,1=Comp,2=Reverb,3=Delay,4=Utility) or -1 for a
 * hosted plugin. */
NOTA_API int32_t nota_track_device_builtin_kind(const NotaEngine* engine, int32_t track_id, int32_t device_index);
/* Which audio effect sits in the track's slot `device_index`: the same value while it is edited,
 * moved along the chain or brought back by undo; a new, pasted or duplicated effect has another
 * (#540). 0 = no device there. Compare it, don't decode it. */
NOTA_API int64_t nota_track_device_id(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* ---- Audio persistence (M7-6b) ------------------------------------------- */
/* Full geometry of an audio clip; returns 1 if the clip is audio, else 0. */
NOTA_API int32_t nota_track_get_audio_clip_info(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, NotaAudioClipInfo* out);
/* Add an audio clip with restored offset/length/gain. Returns clip index or -1. */
NOTA_API int32_t nota_track_add_audio_clip_ex(NotaEngine* engine, int32_t track_id, const char* path_utf8,
    double start_beat, double source_offset_frames, int64_t length_frames, float gain);
/* ---- Take lanes (specs/067) ---------------------------------------------- */
/* An Arrangement audio loop recording that completes a pass keeps every pass as a take; the
 * track plays its ordinary clips (the comp), and a clip made from a take carries its id.
 * Message thread only. */
NOTA_API int32_t nota_track_take_count(const NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_track_take_info(const NotaEngine* engine, int32_t track_id, int32_t index, NotaTakeInfo* out);
/* Min/max peaks over the take's recorded range; returns the buckets written. */
NOTA_API int32_t nota_track_take_peaks(
    const NotaEngine* engine, int32_t track_id, int32_t index, float* out_min_max, int32_t max_points);
/* The take plays over [start_beat, end_beat), clamped to its range and cut on whole frames:
 * what the comp had there is carved away. One undo step; NOTA_ERR_INVALID_ARG if nothing
 * of the range lies in the take. */
NOTA_API NotaResult nota_track_take_comp(
    NotaEngine* engine, int32_t track_id, int32_t take_id, double start_beat, double end_beat);
/* Remove a take; the comp keeps playing what came from it. One undo step. */
NOTA_API NotaResult nota_track_take_delete(NotaEngine* engine, int32_t track_id, int32_t take_id);
/* Per recording: the comp sections still where their take put them (plain: unwarped,
 * unreversed, unpitched, no envelope / ADSR, active) become one clip with the same audio, and
 * the recording's takes are removed. One undo step; NOTA_ERR_INVALID_ARG without takes. */
NOTA_API NotaResult nota_track_takes_flatten(NotaEngine* engine, int32_t track_id);
/* The take an arrangement audio clip plays a section of; 0 = none. */
NOTA_API int32_t nota_clip_take_id(const NotaEngine* engine, int32_t track_id, int32_t clip_index);
/* Project load (no undo entry): restore a take from a file, returning its new id (-1 on a bad
 * track / file); tag a restored clip with a restored take's id — the clip then shares the
 * take's decoded audio when it is the same length and rate. */
NOTA_API int32_t nota_track_restore_take(NotaEngine* engine, int32_t track_id, const char* path_utf8, int32_t number,
    int32_t group, double origin_beat, double source_offset_frames, int64_t length_frames);
NOTA_API NotaResult nota_clip_set_take_id(NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t take_id);
/* The ends of an arrangement audio clip that play at full level, with no edge fade: bit 1 the
 * head, bit 2 the tail. Two sections of one recording that meet join that way, and a flatten
 * keeps the join after the takes are gone, so a project saves it. 0 = both ends fade. */
NOTA_API int32_t nota_clip_joined_edges(const NotaEngine* engine, int32_t track_id, int32_t clip_index);
/* Project load (no undo entry): the saved nota_clip_joined_edges of the track's first `count`
 * arrangement audio clips. A join is kept only where both clips still meet. */
NOTA_API NotaResult nota_track_restore_joined_edges(
    NotaEngine* engine, int32_t track_id, const int32_t* edges, int32_t count);
/* Smoke-test hook: record `frames` of interleaved stereo into the audio track as a take
 * started at start_beat — through the capture ring, the drain and stop, under the current
 * loop — without a device. 1 = a take was recorded. */
NOTA_API int32_t nota_take_record_test(
    NotaEngine* engine, int32_t track_id, const float* interleaved_stereo, int32_t frames, double start_beat);
/* Smoke-test hook (specs/086): the same take through the multi-channel capture ring — `frames`
 * of `channels`-wide device frames, the track recording its own input pick. 1 = recorded. */
NOTA_API int32_t nota_take_record_test_n(NotaEngine* engine, int32_t track_id, const float* interleaved,
    int32_t channels, int32_t frames, double start_beat);
/* Smoke-test hook (specs/086): one take on every armed audio track (each its own pick) from
 * `frames` of `channels`-wide device frames, through the lane set-up, the ring, the drain and
 * stop. Returns the lanes recorded (see nota_engine_record_skipped for the rest). */
NOTA_API int32_t nota_take_record_test_armed(
    NotaEngine* engine, const float* interleaved, int32_t channels, int32_t frames, double start_beat);
/* The same, with `disarm_track_id` disarmed once `disarm_at_frame` frames are in (a lane that
 * leaves mid-take); the rest record on to the end. */
NOTA_API int32_t nota_take_record_test_armed_disarm(NotaEngine* engine, const float* interleaved, int32_t channels,
    int32_t frames, double start_beat, int32_t disarm_track_id, int32_t disarm_at_frame);

/* Smoke-test hook (#521): one block of `channels`-wide device frames handed over as the input
 * thread does — through the capture gate (shut while a count-in clicks), into the take ring.
 * Pair with nota_engine_set_test_input_device; the next poll drains it into the take. */
NOTA_API void nota_engine_input_block_test(
    NotaEngine* engine, const float* interleaved, int32_t frames, int32_t channels);

/* Decoded-sample metadata by id; returns 1 if found, else 0. */
NOTA_API int32_t nota_sample_get_info(const NotaEngine* engine, int64_t sample_id, NotaSampleInfo* out);
/* Copies up to `cap` interleaved floats into `out`; returns the total count
 * (frames*channels). Pass out=NULL to query the size. */
NOTA_API int64_t nota_sample_read(const NotaEngine* engine, int64_t sample_id, float* out, int64_t cap);
/* The whole sample as `max_points` min/max pairs (all channels mixed) into `out_min_max`, from the
 * sample's peak table: cheap however long it is. Returns the pairs written, 0 when the id is unknown. */
NOTA_API int32_t nota_sample_peaks(const NotaEngine* engine, int64_t sample_id, float* out_min_max, int32_t max_points);
/* Built-in Sampler settings; returns 1 if the instrument is a Sampler, else 0. */
NOTA_API int32_t nota_track_sampler_info(const NotaEngine* engine, int32_t track_id, NotaSamplerInfo* out);
/* Nota Grain (kind 10) sample info: sample_id / root_note into `out`. 1 = ok. */
NOTA_API int32_t nota_track_grain_info(const NotaEngine* engine, int32_t track_id, NotaSamplerInfo* out);
/* Live Nota Grain read positions (0..1) of active voices into `out`; returns the count. */
NOTA_API int32_t nota_track_grain_play_positions(const NotaEngine* engine, int32_t track_id, float* out, int32_t max_n);
/* Active synth-voice count for a built-in instrument, or -1 if unsupported. */
NOTA_API int32_t nota_track_active_voices(const NotaEngine* engine, int32_t track_id);
/* Held chord pitches (MIDI note numbers) for a generative instrument (Nota Pendulum)
   into `out`; returns the count written (0 if unsupported). */
NOTA_API int32_t nota_track_held_notes(const NotaEngine* engine, int32_t track_id, int32_t* out, int32_t max_n);
/* Live viz telemetry (e.g. the Nota Operator harmonic spectrum) into `out`; returns the
   count of floats written (0 if the instrument exposes no scope). */
NOTA_API int32_t nota_track_instrument_scope(const NotaEngine* engine, int32_t track_id, float* out, int32_t max_n);
/* Instrument display samples without advancing DSP state. Part, side and LFO
 * are zero-based. Chain -1 addresses the track instrument. An unavailable live
 * playhead has phase -1. Returns the number of samples written. */
typedef struct NotaLfoPreviewPosition {
    float phase, value;
} NotaLfoPreviewPosition;
NOTA_API int32_t nota_instrument_lfo_preview(const NotaEngine* engine, int32_t track_id, int32_t rack, int32_t chain,
    int32_t part, int32_t side, int32_t lfo, float* out, int32_t cap, NotaLfoPreviewPosition* position);
/* Normalized instrument effect modulation, with three voice slots per frame.
 * Returns the active voice count. Chain -1 addresses the track instrument. */
NOTA_API int32_t nota_instrument_mod_fx_preview(const NotaEngine* engine, int32_t track_id, int32_t rack, int32_t chain,
    int32_t part, int32_t side, float* output, int32_t frames);
/* Auto Filter display window. Chain -1 addresses a track effect; rhythm 1
 * interprets chain as a Rhythm voice. The three buffers have the same length. */
typedef struct NotaAutoFilterLfoPreview {
    double cycles, seconds;
    float amount;
    NotaLfoPreviewPosition position;
    int32_t synced, stereo;
} NotaAutoFilterLfoPreview;
NOTA_API int32_t nota_auto_filter_lfo_preview(const NotaEngine* engine, int32_t track_id, int32_t rack, int32_t chain,
    int32_t slot, int32_t rhythm, float* raw, float* left, float* right, int32_t cap, NotaAutoFilterLfoPreview* info);
/* Two cycles of Chorus delay (milliseconds) or detune (cents), as requested.
 * The output has three voice slots per frame. Returns the active voice count.
 * Chain -1 addresses a track effect; rhythm 1 interprets chain as a Rhythm voice. */
NOTA_API int32_t nota_chorus_lfo_preview(const NotaEngine* engine, int32_t track_id, int32_t rack, int32_t chain,
    int32_t slot, int32_t rhythm, int32_t cents, float* output, int32_t frames);
/* Two cycles of stereo modulation in device units. Chain -1 addresses a
 * track effect; rhythm 1 interprets chain as a Rhythm voice. Returns the
 * number of samples in each buffer and the live position in cycles. */
NOTA_API int32_t nota_stereo_lfo_preview(const NotaEngine* engine, int32_t track_id, int32_t rack, int32_t chain,
    int32_t slot, int32_t rhythm, float* left, float* right, int32_t cap, float* phase);
/* The newest output samples of a track's instrument (mono, oldest first, up to 4096) into
   `out`; returns the count written. Reading keeps the tap on for about a second — the
   instrument writes nothing while no one reads (#531, the filter graph's spectrum). */
NOTA_API int32_t nota_track_instrument_output(const NotaEngine* engine, int32_t track_id, float* out, int32_t max_n);
/* Captured session audio take; returns 1 if the slot holds audio, else 0. */
NOTA_API int32_t nota_session_get_audio_slot(
    const NotaEngine* engine, int32_t track_id, int32_t scene, NotaSessionAudioSlot* out);
/* Load a file into a session audio slot (looped over length_beats). Returns 1 on success. */
NOTA_API int32_t nota_session_add_audio_clip(NotaEngine* engine, int32_t track_id, int32_t scene, const char* path_utf8,
    double length_beats, double source_offset_frames, int64_t length_frames, float gain);
/* Drop a whole audio file into a session slot (M7-5): decodes + auto-computes the
 * loop length in beats at the current tempo. 1 = ok, 0 = bad track/file. */
NOTA_API int32_t nota_session_add_audio_file(
    NotaEngine* engine, int32_t track_id, int32_t scene, const char* path_utf8);

/* ---- Session view (M5) --------------------------------------------------- */
/* Number of scenes (grid rows). */
NOTA_API int32_t nota_session_scene_count(const NotaEngine* engine);
/* Create an empty MIDI clip in the (track, scene) slot. */
NOTA_API NotaResult nota_session_add_midi_clip(
    NotaEngine* engine, int32_t track_id, int32_t scene, double length_beats);
/* Loop length of a slot in beats (0 if empty), and set it (M5-5). */
NOTA_API double nota_session_slot_length(const NotaEngine* engine, int32_t track_id, int32_t scene);
NOTA_API NotaResult nota_session_set_slot_length(
    NotaEngine* engine, int32_t track_id, int32_t scene, double length_beats);
/* Audio-slot playback gain (linear). Get returns 1.0 when the slot isn't an audio take. */
NOTA_API float nota_session_slot_gain(const NotaEngine* engine, int32_t track_id, int32_t scene);
NOTA_API NotaResult nota_session_set_slot_gain(NotaEngine* engine, int32_t track_id, int32_t scene, float gain);
/* Slot state: 0 empty, 1 filled, 2 queued, 3 playing, 4 recording,
 * 5 record pending (the slot's take starts capturing on the next launch quantum). */
NOTA_API int32_t nota_session_slot_state(const NotaEngine* engine, int32_t track_id, int32_t scene);
/* Quantized launch/stop (M5-2). Launch of an empty slot stops the track. */
NOTA_API NotaResult nota_session_set_launch_quant(NotaEngine* engine, double beats);
NOTA_API NotaResult nota_session_launch_slot(NotaEngine* engine, int32_t track_id, int32_t scene);
NOTA_API NotaResult nota_session_stop_slot(NotaEngine* engine, int32_t track_id);
/* Launch/stop a whole scene (row) at once (M5-3). Launching a scene fires every
 * track's slot in that row (empty slots stop that track); stopping a scene stops
 * tracks whose playing or queued slot is that row. */
NOTA_API NotaResult nota_session_launch_scene(NotaEngine* engine, int32_t scene);
NOTA_API NotaResult nota_session_stop_scene(NotaEngine* engine, int32_t scene);
NOTA_API NotaResult nota_session_stop_all(NotaEngine* engine);
/* Cancel a queued launch before its quantized start (#480). The track keeps doing what it does
 * now (a playing clip plays on, uninterrupted); nothing is undoable or marks the project dirty.
 * Slot: withdraws the track's queued launch of `scene`. Scene: withdraws every queued launch of a
 * slot in that row and every stop the row's waiting scene launch queued, and drops that launch's
 * follow action and tempo / signature change. Applied by the audio thread at the start of its next
 * block, before any track's boundary — so a scene is withdrawn on all its tracks or none.
 * Returns NOTA_OK if something was queued to cancel, NOTA_ERR_UNKNOWN if nothing was (the launch
 * already started or was never queued: use the normal stop). */
NOTA_API NotaResult nota_session_cancel_slot_launch(NotaEngine* engine, int32_t track_id, int32_t scene);
NOTA_API NotaResult nota_session_cancel_scene_launch(NotaEngine* engine, int32_t scene);
/* Whether a launch waits for its launch point (#480), i.e. there is something to cancel. Slot:
 * the track's launch of `scene` — also a queued restart of the slot already playing, which
 * nota_session_slot_state reports as playing (3). A group id: any track below it. Scene: a queued
 * launch of one of the row's slots, or the row's scene launch while nothing of it has started (a
 * row that queued only stops counts too). 1 = queued, 0 = not. */
NOTA_API int32_t nota_session_slot_launch_queued(const NotaEngine* engine, int32_t track_id, int32_t scene);
NOTA_API int32_t nota_session_scene_queued(const NotaEngine* engine, int32_t scene);
/* Session vs Arrangement (M5): launching a session clip starts the clock but leaves the
 * Arrangement inactive (non-session tracks stay silent — a session-only jam). back_to_arrangement
 * stops every session clip and re-activates the timeline; arrangement_active returns 1 when the
 * Arrangement is playing (main Play / record), 0 in a session-only jam. */
NOTA_API NotaResult nota_session_back_to_arrangement(NotaEngine* engine);
NOTA_API int32_t nota_arrangement_active(const NotaEngine* engine);
/* Slot + scene editing (M5): clear empties a slot (stopping it if playing); add_scene appends
 * a scene row and returns its index; remove_scene drops a row (always keeps at least one). */
NOTA_API NotaResult nota_session_clear_slot(NotaEngine* engine, int32_t track_id, int32_t scene);
NOTA_API int32_t nota_session_add_scene(NotaEngine* engine);
NOTA_API NotaResult nota_session_remove_scene(NotaEngine* engine, int32_t scene);
/* Overdub-record live MIDI into a slot (M5-4): launches the slot looping and
 * captures armed input against the slot's loop clock. stop_record ends recording
 * (the slot keeps playing). An empty slot records a fresh take: it runs until stopped and
 * is cut to whole launch quanta (bars when unquantized), or to the fixed record length. */
NOTA_API NotaResult nota_session_record_slot(NotaEngine* engine, int32_t track_id, int32_t scene);
NOTA_API NotaResult nota_session_stop_record(NotaEngine* engine);
/* Stop recording one slot (specs/086): while other slots of the Session audio take still record,
 * only this track's lands in its slot and loops back; the last one ends the take as
 * nota_session_stop_record does. A track with no slot recording changes nothing (#1052). */
NOTA_API NotaResult nota_session_stop_record_slot(NotaEngine* engine, int32_t track_id);
/* Move MIDI between Session and Arrangement (M5-6). slot->arrangement returns the
 * new arrangement clip index (or -1); arrangement->slot returns 1/0. */
NOTA_API int32_t nota_session_slot_to_arrangement(
    NotaEngine* engine, int32_t track_id, int32_t scene, double start_beat);
NOTA_API NotaResult nota_session_from_arrangement(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t scene);
/* Copy an arrangement AUDIO clip into a session slot (loops the whole sample). Returns 1/0. */
NOTA_API NotaResult nota_session_audio_from_arrangement(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t scene);

/* Audio input recording (M4-3). Recording is normally driven via nota_engine_set_recording
 * when an audio track is armed (input capture routes automatically). This self-test feeds a
 * synthetic signal through the capture ring and materialises a clip without a device; 1 = ok. */
NOTA_API int32_t nota_audio_record_selftest(NotaEngine* engine);
/* Session audio-slot capture self-test (M5-4): feeds synthetic input into a slot
 * and plays it back through the looped renderer, all without a device; 1 = ok. */
NOTA_API int32_t nota_session_audio_record_selftest(NotaEngine* engine);
/* Preview/audition self-test (M7-4a): auditions a synthetic buffer and renders
 * it offline, asserting rms>0, all without a device; 1 = ok. */
NOTA_API int32_t nota_engine_preview_selftest(NotaEngine* engine);
/* Slot MIDI notes (like the clip notes API, addressed by scene). */
NOTA_API NotaResult nota_session_set_notes(
    NotaEngine* engine, int32_t track_id, int32_t scene, const NotaNoteData* notes, int32_t count);
NOTA_API int32_t nota_session_get_notes(
    const NotaEngine* engine, int32_t track_id, int32_t scene, NotaNoteData* out, int32_t max_notes);
NOTA_API int32_t nota_session_note_count(const NotaEngine* engine, int32_t track_id, int32_t scene);

/* ---- Session P0: clip + scene properties, scene/slot editing, follow -------- */
/* Clip properties of a filled slot (get returns 1 if the slot holds a clip). */
NOTA_API int32_t nota_session_get_clip_props(
    const NotaEngine* engine, int32_t track_id, int32_t scene, NotaSessionClipProps* out);
NOTA_API NotaResult nota_session_set_clip_props(
    NotaEngine* engine, int32_t track_id, int32_t scene, const NotaSessionClipProps* props);
/* Clip name (UTF-8). get returns the byte length (0 = unnamed) and copies at most cap-1 bytes. */
NOTA_API int32_t nota_session_get_clip_name(
    const NotaEngine* engine, int32_t track_id, int32_t scene, char* out, int32_t cap);
NOTA_API NotaResult nota_session_set_clip_name(
    NotaEngine* engine, int32_t track_id, int32_t scene, const char* name_utf8);
/* An EMPTY slot's stop button: 1 (default) = launching its scene stops the track, 0 = leaves it playing. */
NOTA_API int32_t nota_session_get_slot_stop_button(const NotaEngine* engine, int32_t track_id, int32_t scene);
NOTA_API NotaResult nota_session_set_slot_stop_button(NotaEngine* engine, int32_t track_id, int32_t scene, int32_t on);
/* A slot's next-take length (#503): how long a fresh take recorded into it runs.
   mode: NOTA_SLOT_TAKE_GLOBAL follows nota_session_set_record_length, NOTA_SLOT_TAKE_OPEN records
   until stopped, NOTA_SLOT_TAKE_FIXED records bars + beats of the meter in effect when the take
   starts (1 beat .. 64 bars). The value belongs to the slot: kept, hidden, while it holds a clip. */
#define NOTA_SLOT_TAKE_GLOBAL 0
#define NOTA_SLOT_TAKE_OPEN 1
#define NOTA_SLOT_TAKE_FIXED 2
typedef struct NotaSlotTakeLength {
    int32_t mode;
    int32_t bars;  /* 0..64, Fixed only */
    int32_t beats; /* 0..31 (a bar of the meter at most), Fixed only; 64 bars = 64 + 0 */
} NotaSlotTakeLength;
/* get: 1 and *out filled for an existing track/scene, 0 otherwise. set: one undo step;
   NOTA_ERR_INVALID_ARG for an unknown track/scene/mode or a Fixed length out of range. */
NOTA_API int32_t nota_session_get_slot_take_length(
    const NotaEngine* engine, int32_t track_id, int32_t scene, NotaSlotTakeLength* out);
NOTA_API NotaResult nota_session_set_slot_take_length(
    NotaEngine* engine, int32_t track_id, int32_t scene, const NotaSlotTakeLength* in);
/* The length a fresh take into the slot would get now, in beats; 0 = open-ended. */
NOTA_API double nota_session_slot_take_beats(const NotaEngine* engine, int32_t track_id, int32_t scene);
/* A slot's landing rule (#481): what happens once a fresh take recorded into the slot has landed —
   been kept as a playable clip (not when Stop is pressed, not when capture ends, not on save).
   action: NOTA_SLOT_LANDING_OFF, _NEXT_SCENE (wraps to the first) or _SCENE (launch `scene`).
   quant_beats: < 0 = the global launch quantum, as a manual scene launch; >= 0 = every slot of the
   launch waits for that quantum (0 = at once). Fires once per landed take, served by
   nota_engine_poll; never for a cancelled, discarded, empty or overdub take, a global stop, with
   Follow off globally, or on load / Undo / Redo. Belongs to the slot: kept, hidden, under a clip. */
#define NOTA_SLOT_LANDING_OFF 0
#define NOTA_SLOT_LANDING_NEXT_SCENE 1
#define NOTA_SLOT_LANDING_SCENE 2
typedef struct NotaSlotLandingRule {
    int32_t action;
    int32_t scene;      /* target, NOTA_SLOT_LANDING_SCENE only */
    double quant_beats; /* -1 or 0..32 */
} NotaSlotLandingRule;
/* get: 1 and *out filled for an existing track/scene, 0 otherwise. set: one undo step;
   NOTA_ERR_INVALID_ARG for an unknown track/scene/action, a target scene out of range or a
   quant_beats that is not < 0 or 0..32. */
NOTA_API int32_t nota_session_get_slot_landing_rule(
    const NotaEngine* engine, int32_t track_id, int32_t scene, NotaSlotLandingRule* out);
NOTA_API NotaResult nota_session_set_slot_landing_rule(
    NotaEngine* engine, int32_t track_id, int32_t scene, const NotaSlotLandingRule* in);
/* Copy a slot (clip + properties) onto another slot of a track of the same kind; overwrites. */
NOTA_API NotaResult nota_session_copy_slot(
    NotaEngine* engine, int32_t src_track, int32_t src_scene, int32_t dst_track, int32_t dst_scene);
/* Scene properties and name. */
NOTA_API int32_t nota_session_get_scene_props(const NotaEngine* engine, int32_t scene, NotaSceneProps* out);
NOTA_API NotaResult nota_session_set_scene_props(NotaEngine* engine, int32_t scene, const NotaSceneProps* props);
NOTA_API int32_t nota_session_get_scene_name(const NotaEngine* engine, int32_t scene, char* out, int32_t cap);
NOTA_API NotaResult nota_session_set_scene_name(NotaEngine* engine, int32_t scene, const char* name_utf8);
/* Insert an empty scene row at `at` (later rows shift down); duplicate a row below itself;
 * capture the currently playing clips into a new row at `at`. Each returns the new row or -1. */
NOTA_API int32_t nota_session_insert_scene(NotaEngine* engine, int32_t at);
NOTA_API int32_t nota_session_duplicate_scene(NotaEngine* engine, int32_t scene);
NOTA_API int32_t nota_session_capture_scene(NotaEngine* engine, int32_t at);
/* Move a scene row (its slots on every track and its properties) to another index. */
NOTA_API NotaResult nota_session_move_scene(NotaEngine* engine, int32_t from, int32_t to);
/* Launch with a velocity 0..1 (scaled by the clip's velocity_amount); launch_slot uses 1. */
NOTA_API NotaResult nota_session_launch_slot_vel(NotaEngine* engine, int32_t track_id, int32_t scene, float velocity);
/* The launch button was released: stops a Gate / Repeat slot. No-op for other modes. */
NOTA_API NotaResult nota_session_release_slot(NotaEngine* engine, int32_t track_id, int32_t scene);
/* Hand one track back to the Arrangement: stops its session clip right away. */
NOTA_API NotaResult nota_session_track_back_to_arrangement(NotaEngine* engine, int32_t track_id);
/* Playing slot of a track (-1 none) and its loop-local position in beats (progress). */
NOTA_API int32_t nota_session_playing_slot(const NotaEngine* engine, int32_t track_id);
NOTA_API double nota_session_slot_position(const NotaEngine* engine, int32_t track_id);
NOTA_API double nota_session_get_launch_quant(const NotaEngine* engine);
/* Global follow-action switch (default on): off = clips and scenes never follow. */
NOTA_API NotaResult nota_session_set_follow(NotaEngine* engine, int32_t on);
NOTA_API int32_t nota_session_get_follow(const NotaEngine* engine);
/* Fixed recording length in beats (0 = off): a session take stops by itself after it. */
NOTA_API NotaResult nota_session_set_record_length(NotaEngine* engine, double beats);
NOTA_API double nota_session_get_record_length(const NotaEngine* engine);
/* Session Rec: record into the first armed track with an empty slot in `scene`.
 * Returns that track id, or 0 if no armed track has room or an Arrangement audio take is in the
 * way (nota_engine_record_start_status 4). */
NOTA_API int32_t nota_session_record_scene(NotaEngine* engine, int32_t scene);
/* The in-progress session take: 1 if recording (track, scene, beats recorded so far). */
/* A launched scene applied its tempo / signature (on its start boundary): returns 1 once and
 * the values (bpm 0 or num/den 0 = unchanged), so the UI's transport can follow. */
NOTA_API int32_t nota_session_take_scene_tempo(NotaEngine* engine, double* bpm, int32_t* num, int32_t* den);
/* Min/max peak pairs over an audio slot's take (whole sample); returns the bucket count. */
NOTA_API int32_t nota_session_slot_peaks(
    const NotaEngine* engine, int32_t track_id, int32_t scene, float* out_min_max, int32_t max_points);
NOTA_API int32_t nota_session_record_target(
    const NotaEngine* engine, int32_t* track_id, int32_t* scene, double* elapsed_beats);

/* ---- Arrangement geometry (M4) ------------------------------------------- */
/* Fills `out` for the track at `index` (0..track_count-1). Returns 1, or 0 if
 * the index is out of range. */
NOTA_API int32_t nota_engine_get_track_info(const NotaEngine* engine, int32_t index, NotaTrackInfo* out);
/* Fills `out` for clip `clip_index` on track `track_id`. Returns 1, or 0. */
NOTA_API int32_t nota_track_get_clip_info(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, NotaClipInfo* out);

/* ---- Clip editing (M4-2) ------------------------------------------------- */
/* All beat arguments are already snapped by the UI. Indices are per-track and
 * shift after split/duplicate/delete — re-query geometry afterwards. */
NOTA_API NotaResult nota_clip_move(NotaEngine* engine, int32_t track_id, int32_t clip_index, double new_start_beat);
/* Move a clip to another same-type track (instrument→instrument or audio→audio,
 * atomic). Same-track == nota_clip_move. */
NOTA_API NotaResult nota_clip_move_to_track(
    NotaEngine* engine, int32_t src_track_id, int32_t clip_index, int32_t source_track_id, double new_start_beat);
/* Group move (multi-selection drag): moves n clips at once — clip i of track_ids[i] at
 * clip_indices[i] lands on dest_track_ids[i] at new_starts[i]. Moved clips carve only the
 * clips that stay put (never each other); same-track clips keep their index. One undo step;
 * nota_clips_last_placed then reports each clip's new (track, index) in request order. */
NOTA_API NotaResult nota_clips_block_move(NotaEngine* engine, const int32_t* track_ids, const int32_t* clip_indices,
    const int32_t* dest_track_ids, const double* new_starts, int32_t n);
/* Independently copy a block to explicit destinations. Drops that overlap a source are rejected. */
NOTA_API NotaResult nota_clips_block_copy_at(NotaEngine* engine, const int32_t* track_ids, const int32_t* clip_indices,
    const int32_t* dest_track_ids, const double* new_starts, int32_t n);
/* Copy to explicit destinations while keeping or creating a shared source ID for each source clip. */
NOTA_API NotaResult nota_clips_block_link_at(NotaEngine* engine, const int32_t* track_ids, const int32_t* clip_indices,
    const int32_t* dest_track_ids, const double* new_starts, int32_t n);
NOTA_API NotaResult nota_clip_trim(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double new_start_beat, double new_length_beats);
/* Retimes an independent, non-looped Arrangement MIDI clip and all of its local events. */
NOTA_API NotaResult nota_clip_stretch_midi(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double new_start_beat, double new_length_beats);
/* Time-stretches an independent, non-looped Arrangement audio clip faster or slower,
 * enabling warp if needed and scaling warp markers so pitch is preserved. */
NOTA_API NotaResult nota_clip_stretch_audio(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double new_start_beat, double new_length_beats);
/* Grid resize for an audio clip (grid-relative): trims or reveals within the clip's
 * available source (or warped) bounds without auto-enabling warp. */
NOTA_API NotaResult nota_clip_resize_audio(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double new_start_beat, double new_length_beats);
/* Set an unwarped audio clip's source region directly (clip Start/End): which
 * part of the sample plays. Timeline position (start_beat) is unchanged. No-op on
 * warped clips (their region is governed by warp markers). */
NOTA_API NotaResult nota_clip_set_source_region(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double offset_frames, int64_t length_frames);
/* Trim a WARPED clip's played window (clip Start/End over the warp beats).
 * Markers/warpBeats are unchanged. No-op on unwarped clips. */
NOTA_API NotaResult nota_clip_set_warp_trim(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double play_start, double play_end);
/* Audio-clip runtime edits: gain (linear) and varispeed transpose (semitones). */
NOTA_API NotaResult nota_clip_set_gain(NotaEngine* engine, int32_t track_id, int32_t clip_index, float gain);
NOTA_API NotaResult nota_clip_set_pitch(NotaEngine* engine, int32_t track_id, int32_t clip_index, float semitones);
/* Audio-clip ADSR (see NotaClipAdsr). get returns 1 if the clip is audio, else 0.
 * set clamps times to >= 0 and sustain to 0..1; one undo step. */
NOTA_API int32_t nota_clip_get_adsr(const NotaEngine* engine, int32_t track_id, int32_t clip_index, NotaClipAdsr* out);
NOTA_API NotaResult nota_clip_set_adsr(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, const NotaClipAdsr* adsr);
/* Reverse an audio clip (non-destructive): the played region is read back-to-front.
 * The sample and any warp cache stay in file order — only the read direction flips — so
 * this is as cheap as a gain change and composes with gain/pitch/warp/clip envelopes.
 * Trims, splits and range carves mirror, so the audible head/tail follow the edit. */
NOTA_API NotaResult nota_clip_set_reverse(NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t reversed);
/* Clip deactivate (key 0): active=0 keeps the clip on the timeline but plays nothing
 * (audio or MIDI). Works on audio and instrument tracks. */
NOTA_API NotaResult nota_clip_set_active(NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t active);
/* Warp (time-stretch to tempo). set_warp toggles + picks the mode (rebuilds the
 * stretch cache); set_warp_length sets a warped clip's target length in beats. */
NOTA_API NotaResult nota_clip_set_warp(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t enabled, int32_t mode);
NOTA_API NotaResult nota_clip_set_warp_length(NotaEngine* engine, int32_t track_id, int32_t clip_index, double beats);
/* Auto-warp: estimate the clip's source tempo, enable warp, and snap its length
 * to the beat grid so it conforms to the project BPM. Returns the detected BPM,
 * or 0 when detection fails (clip left unchanged). */
NOTA_API double nota_clip_auto_warp(NotaEngine* engine, int32_t track_id, int32_t clip_index);
/* Incremental warp-cache build (project load): set defer=1 before applying a project so
 * warp edits skip the heavy stretch, then drive nota_engine_warp_build_step until it
 * returns 0 to fill the caches with a progress bar. build_step does ~max_frames of
 * stretching and returns frames still remaining; warp_build_remaining reads that count. */
NOTA_API void nota_engine_set_defer_warp_build(NotaEngine* engine, int32_t defer);
NOTA_API int64_t nota_engine_warp_build_step(NotaEngine* engine, int32_t max_frames);
NOTA_API int64_t nota_engine_warp_build_remaining(const NotaEngine* engine);
/* Background warp-cache build: never blocks. Installs a cache a worker thread finished
 * (if its clip is unchanged since), then starts the next clip needing one on a worker.
 * Drive it from a timer until it returns 0. Pair with set_defer_warp_build around edits so
 * they skip the synchronous stretch; a clip keeps playing its previous (stale) cache —
 * clipped to its new length — until the new one lands. Returns frames still remaining. */
NOTA_API int64_t nota_engine_warp_build_poll(NotaEngine* engine);
/* Beats-mode warp: detect transients and pin a grid-snapped warp marker at each hit
 * so percussion locks tightly to the grid. Sets Beats mode. Returns the detected BPM,
 * or 0 when detection fails (clip left unchanged). */
NOTA_API double nota_clip_beat_warp(NotaEngine* engine, int32_t track_id, int32_t clip_index);
/* Per-clip volume envelope (M9 follow-up): 0..1 curve in clip-local beats.
 * get(out=NULL) returns the point count. */
NOTA_API int32_t nota_clip_volume_env_get(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, NotaAutomationPoint* out, int32_t cap);
NOTA_API NotaResult nota_clip_volume_env_set(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, const NotaAutomationPoint* pts, int32_t count);
/* Per-clip pan envelope (M9 follow-up): -1..1 balance curve in clip-local beats. */
NOTA_API int32_t nota_clip_pan_env_get(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, NotaAutomationPoint* out, int32_t cap);
NOTA_API NotaResult nota_clip_pan_env_set(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, const NotaAutomationPoint* pts, int32_t count);
/* MIDI clip envelopes (M9 follow-up). kind: 0 = velocity, 1 = volume (0..1, clip-local beats). */
NOTA_API int32_t nota_midi_clip_env_get(const NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t kind,
    NotaAutomationPoint* out, int32_t cap);
NOTA_API NotaResult nota_midi_clip_env_set(NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t kind,
    const NotaAutomationPoint* pts, int32_t count);
/* Warp markers (source-frame ↔ beat anchors). set replaces the list (>=2, any
 * order); get fills out_src/out_beat (may be NULL) and returns the total count. */
NOTA_API NotaResult nota_clip_set_warp_markers(NotaEngine* engine, int32_t track_id, int32_t clip_index,
    const double* src_frames, const double* beats, int32_t count);
NOTA_API int32_t nota_clip_get_warp_markers(const NotaEngine* engine, int32_t track_id, int32_t clip_index,
    double* out_src, double* out_beat, int32_t max_count);
NOTA_API int32_t nota_clip_split(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double at_beat); /* -> new clip index, or -1 */
/* Automatic 4 ms fade at an audio split (issue #286). On by default. MIDI splits ignore it.
 * The fade is the clip's attack/release, so the user can drag the corner handles to change it. */
NOTA_API void nota_engine_set_split_fades(NotaEngine* engine, int32_t on);
NOTA_API int32_t nota_engine_split_fades(const NotaEngine* engine);
/* Raises a short fade on both sides of every join where two audio clips abut and at least
 * one listed clip is in the pair. Does not shorten a longer fade. One undo step.
 * NOTA_ERR_INVALID_ARG when nothing changed. */
NOTA_API NotaResult nota_clips_fade_splits(
    NotaEngine* engine, const int32_t* track_ids, const int32_t* clip_indices, int32_t n);
NOTA_API int32_t nota_clip_duplicate(NotaEngine* engine, int32_t track_id,
    int32_t clip_index); /* right after itself, overwriting what it covers -> new clip index, or -1 */
NOTA_API NotaResult nota_clip_delete(NotaEngine* engine, int32_t track_id, int32_t clip_index);
/* Time-range clip ops for the arrangement time-selection: split at the range boundaries
 * so only covered content is affected, in one undo step, no ripple. delete_range carves
 * [start,end) out of each listed track. duplicate_range copies that slice to
 * [end, end+(end-start)) and returns the range length (>0), or -1 on no-op. */
NOTA_API NotaResult nota_clips_delete_range(
    NotaEngine* engine, const int32_t* track_ids, int32_t n, double start, double end);
NOTA_API double nota_clips_duplicate_range(
    NotaEngine* engine, const int32_t* track_ids, int32_t n, double start, double end);
/* insert_time opens a `len`-beat gap at `at` across the whole arrangement (all tracks and the
 * master): clips crossing `at` are cut, clips and automation at or after it move right.
 * duplicate=0 is Insert Silence; duplicate=1 is Duplicate Time — the gap gets a copy of
 * [at-len, at). One undo step; an error when nothing moved. */
NOTA_API NotaResult nota_arrangement_insert_time(NotaEngine* engine, double at, double len, int32_t duplicate);
/* split_range cuts each listed track's clips at both boundaries, keeping all content, so the
 * covered slice becomes its own clip(s). One undo step, no ripple. */
NOTA_API NotaResult nota_clips_split_range(
    NotaEngine* engine, const int32_t* track_ids, int32_t n, double start, double end);
/* consolidate_range (Consolidate) replaces each listed track's content in [start,end) with one
 * clip spanning the range: MIDI merges the covered notes, audio renders the covered clips
 * (gain, pitch, warp, fades, clip envelopes baked) into a new sample. Parts of clips outside
 * the range survive. One undo step; nota_clips_last_placed then reports the new clips. */
NOTA_API NotaResult nota_clips_consolidate_range(
    NotaEngine* engine, const int32_t* track_ids, int32_t n, double start, double end);
/* Automation-follows-clips (req 8.3). Lock freezes envelopes so clip moves don't carry them.
 * last_move_kept_device_automation is 1 when the most recent cross-track move left device/plugin
 * automation on the source (UI hint); it resets at the start of each move. */
NOTA_API void nota_engine_set_automation_lock(NotaEngine* engine, int32_t locked);
NOTA_API int32_t nota_engine_automation_lock(const NotaEngine* engine);
NOTA_API int32_t nota_engine_last_move_kept_device_automation(const NotaEngine* engine);
/* Clip clipboard (copy/cut/paste, incl. cross-track). Copy stores a clone; paste inserts
 * it into a type-matching track at/after at_beat, shifted right so it never overlaps.
 * The clip's track automation (points inside its span) travels with it: copy captures it,
 * paste/duplicate re-land it (clearing the destination span first). Cut also removes the
 * automation from the source; delete leaves it. clipboard_kind: -1 empty, 0 audio, 1 midi. */
NOTA_API NotaResult nota_clip_copy(NotaEngine* engine, int32_t track_id, int32_t clip_index);
NOTA_API NotaResult nota_clip_cut(NotaEngine* engine, int32_t track_id, int32_t clip_index);
NOTA_API int32_t nota_clip_paste(
    NotaEngine* engine, int32_t source_track_id, double at_beat); /* -> new clip index, or -1 */
NOTA_API int32_t nota_clip_clipboard_kind(NotaEngine* engine);
/* Block clip clipboard (multi-selection). A block = a set of clips (track_ids[i],
 * clip_indices[i]) captured with their track ids, beats relative to the block start, and
 * each clip's automation. block_paste re-lands the block onto the same tracks at at_beat;
 * block_duplicate places the copy right after the block, overwriting (carving) whatever it
 * lands on, like a drag. block_paste avoids overlap by shifting the WHOLE block by one shared
 * delta, so relative geometry is preserved. Each op is a single
 * undo step. block_duplicate returns the block length (>0), or -1. last_placed writes the
 * (track_id, clip_index) of every clip the last paste/duplicate produced (up to cap pairs)
 * and returns the total count, so the UI can re-select them. */
NOTA_API NotaResult nota_clips_block_copy(
    NotaEngine* engine, const int32_t* track_ids, const int32_t* clip_indices, int32_t count);
NOTA_API NotaResult nota_clips_block_cut(
    NotaEngine* engine, const int32_t* track_ids, const int32_t* clip_indices, int32_t count);
NOTA_API int32_t nota_clips_block_paste(
    NotaEngine* engine, double at_beat, int32_t source_track_id); /* dest -1 = source tracks; -> clips pasted */
NOTA_API double nota_clips_block_duplicate(
    NotaEngine* engine, const int32_t* track_ids, const int32_t* clip_indices, int32_t count);
NOTA_API int32_t nota_clips_block_count(NotaEngine* engine);
/* Range copy/cut (arrangement time-selection): the slice of each listed track's clips inside
 * [start,end) becomes the block clipboard, positioned relative to `start`, with automation.
 * copy_range leaves the project untouched; cut_range also carves the range out (one undo
 * step, like delete_range). A range block pastes overwriting what it lands on. Error when
 * the range covers no clip. */
NOTA_API NotaResult nota_clips_copy_range(
    NotaEngine* engine, const int32_t* track_ids, int32_t n, double start, double end);
NOTA_API NotaResult nota_clips_cut_range(
    NotaEngine* engine, const int32_t* track_ids, int32_t n, double start, double end);
NOTA_API int32_t nota_clips_last_placed(
    NotaEngine* engine, int32_t* out_track_ids, int32_t* out_clip_indices, int32_t cap);
/* Arrangement clips -> session slots. Each track's clips, in time order, fill consecutive
 * slots from start_scene; start_scene -1 = the first scene row where every slot needed is
 * empty. Missing scene rows are appended; clips on tracks without slots are skipped. One undo
 * step. to_session takes a selection; block_paste_to_session takes the block clipboard,
 * remapped so its top track lands on dest_track_id (-1 = the source tracks). Both return the
 * first scene row filled, or -1 when nothing landed. */
NOTA_API int32_t nota_clips_to_session(
    NotaEngine* engine, const int32_t* track_ids, const int32_t* clip_indices, int32_t count, int32_t start_scene);
NOTA_API int32_t nota_clips_block_paste_to_session(NotaEngine* engine, int32_t dest_track_id, int32_t start_scene);
/* Session slots (track_ids[i], scenes[i]) -> arrangement clips: each track's slots, in scene
 * order, land back to back from at_beat, all tracks together, placed like a paste (the whole
 * block shifts right until it overlaps nothing) and remapped onto dest_track_id (-1 = their
 * own tracks). One undo step; nota_clips_last_placed reports the new clips. -> clips placed. */
NOTA_API int32_t nota_session_slots_to_arrangement(NotaEngine* engine, const int32_t* track_ids, const int32_t* scenes,
    int32_t count, double at_beat, int32_t dest_track_id);
/* Clip / track UI metadata: names (UTF-8) + track colour (palette slot, -1 = auto).
 * get_* write up to cap-1 chars + NUL into out and return the full length. */
NOTA_API NotaResult nota_clip_set_name(NotaEngine* engine, int32_t track_id, int32_t clip_index, const char* name_utf8);
NOTA_API int32_t nota_clip_get_name(NotaEngine* engine, int32_t track_id, int32_t clip_index, char* out, int32_t cap);
/* Arrangement source identity. Zero denotes an independent clip. Restore does not add undo history. */
NOTA_API uint64_t nota_clip_source_id(NotaEngine* engine, int32_t track_id, int32_t clip_index);
NOTA_API NotaResult nota_clip_restore_source_id(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, uint64_t source_id);
/* Arrangement audio or MIDI loop region in source beats, with a signed playback offset. */
NOTA_API int32_t nota_clip_get_arrangement_loop(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double* begin, double* end, double* offset);
NOTA_API NotaResult nota_clip_set_arrangement_loop(NotaEngine* engine, int32_t track_id, int32_t clip_index,
    double begin, double end, double offset, double duration, int32_t checkpoint);
/* Turns an arrangement MIDI clip's loop off: it keeps its length and plays its notes once.
 * A clip without a loop is OK unchanged; an audio clip is NOTA_ERR_INVALID_ARG. */
NOTA_API NotaResult nota_clip_clear_arrangement_loop(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t checkpoint);
/* Persists the playback timing retained by a split audio loop. */
NOTA_API int32_t nota_clip_audio_loop_timing(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double* offset, double* duration, int32_t* fades);
NOTA_API NotaResult nota_clip_restore_audio_loop_timing(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double offset, double duration, int32_t fades);
/* Makes the occurrence under a timeline beat independent. Returns its clip index or -1. */
NOTA_API int32_t nota_clip_make_loop_occurrence_unique(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, double beat);
NOTA_API NotaResult nota_clip_make_unique(NotaEngine* engine, int32_t track_id, int32_t clip_index);
NOTA_API NotaResult nota_track_set_name(NotaEngine* engine, int32_t track_id, const char* name_utf8);
NOTA_API int32_t nota_track_get_name(NotaEngine* engine, int32_t track_id, char* out, int32_t cap);
NOTA_API NotaResult nota_track_set_color(NotaEngine* engine, int32_t track_id, int32_t color_index);
NOTA_API int32_t nota_track_get_color(NotaEngine* engine, int32_t track_id);
/* Piano roll Fold (specs/045): a per-track view flag saved with the project; the audio thread
   never reads it. get returns 1 folded, 0 not, -1 for an unknown track. */
NOTA_API NotaResult nota_track_set_piano_fold(NotaEngine* engine, int32_t track_id, int32_t on);
NOTA_API int32_t nota_track_get_piano_fold(NotaEngine* engine, int32_t track_id);
/* Group Link (specs/076, #184): a group track's "link its tracks for editing and recording"
 * flag. Saved with the project, copied with the group, and an undo step when changed; the
 * audio thread never reads it — the app applies the link to arming and clip edits.
 * set: NOTA_ERR_INVALID_ARG for an unknown track or one that is not a group.
 * get: 1 linked, 0 not, -1 unknown track (0 for a track that is not a group). */
NOTA_API NotaResult nota_track_set_edit_link(NotaEngine* engine, int32_t track_id, int32_t on);
NOTA_API int32_t nota_track_get_edit_link(NotaEngine* engine, int32_t track_id);
/* Deactivated tracks (specs/153, #545). A track that is off isn't processed: no sound, notes or
 * sends, no latency, and its hosted plug-ins leave memory (load state 5) until it is on again.
 * Clips, devices, settings, mute, solo and arm are kept. Audio, instrument and group tracks; a
 * group takes everything in it along. set changes the whole list in one undo step (none when
 * nothing changes) and fails, changing nothing, for a return, the Master or an unknown track,
 * and when turning tracks off while recording or freezing.
 * get_active: the track's own state, 1 / 0, -1 for an unknown track.
 * is_off: 1 when it, or a group above it, is deactivated. */
NOTA_API NotaResult nota_engine_set_tracks_active(NotaEngine* engine, const int32_t* track_ids, int32_t n, int32_t on);
NOTA_API int32_t nota_track_get_active(NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_track_is_off(NotaEngine* engine, int32_t track_id);
/* How many of a track's hosted plug-ins, rack children included, are waiting or loading. */
NOTA_API int32_t nota_track_loading_plugins(NotaEngine* engine, int32_t track_id);
/* Track clipboard: copy stores independent clones (a group brings its children), paste
 * appends fresh copies (new ids) top-level. copy_many / paste_after are the multi-track forms:
 * paste_after lands the copies after after_track_id inside its group (-1 = top-level at the
 * end), writes up to cap new ids and returns the count (-1 none). Cut = copy + remove.
 * has_clipboard: 1 when tracks are copied. */
NOTA_API NotaResult nota_track_copy(NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_track_paste(NotaEngine* engine); /* -> first new track id, or -1 */
NOTA_API NotaResult nota_track_copy_many(NotaEngine* engine, const int32_t* track_ids, int32_t n);
NOTA_API int32_t nota_track_paste_after(NotaEngine* engine, int32_t after_track_id, int32_t* out_ids, int32_t cap);
NOTA_API int32_t nota_track_has_clipboard(NotaEngine* engine);
/* Record input source for an audio track (internal resampling): 0 = hardware input,
 * -1 = master bus, >0 = another track's post-fader output (by id). */
NOTA_API NotaResult nota_track_set_record_input(NotaEngine* engine, int32_t track_id, int32_t source);
NOTA_API int32_t nota_track_get_record_input(NotaEngine* engine, int32_t track_id);
/* Hardware input channels an audio track takes: 0 = both as a stereo pair (1/2), 1 = input 1
 * alone, 2 = input 2 alone. A mono pick is heard and recorded in the middle of both sides. */
NOTA_API NotaResult nota_track_set_input_channels(NotaEngine* engine, int32_t track_id, int32_t channels);
/* -1 when the track's pick is one the three values can't name (see nota_track_get_input). */
NOTA_API int32_t nota_track_get_input_channels(NotaEngine* engine, int32_t track_id);
/* An audio track's hardware input (specs/086): `first` 0-based device channel, `width` 1 (a
 * mono source, heard and recorded in the middle) or 2 (the stereo pair first/first+1, `first`
 * even). Kept even when the device lacks it — the track then records and monitors nothing.
 * NOTA_ERR_INVALID_ARG for a bad width, an odd stereo first, a channel past 64 or a
 * non-audio track. */
NOTA_API NotaResult nota_track_set_input(NotaEngine* engine, int32_t track_id, int32_t first, int32_t width);
/* first | (width << 8); -1 for a non-audio track. */
NOTA_API int32_t nota_track_get_input(const NotaEngine* engine, int32_t track_id);
/* 1 when the track's pick exists on the open (or probed) capture device. */
NOTA_API int32_t nota_track_input_available(const NotaEngine* engine, int32_t track_id);
/* An instrument track's MIDI input (specs/086): which live MIDI reaches it when armed, and so
 * what it records. source -2 = All inputs (the computer keyboard, gamepad and Remote too),
 * else a hardware source index (nota_midi_source_of_uid; -1 = a device not connected: nothing
 * from hardware); channel 0 = all, 1-16 one channel. NOTA_ERR_INVALID_ARG for a track that
 * isn't an instrument track. */
NOTA_API NotaResult nota_track_set_midi_input(NotaEngine* engine, int32_t track_id, int32_t source, int32_t channel);
/* Packs (source + 2) | (channel << 8). */
NOTA_API int32_t nota_track_get_midi_input(const NotaEngine* engine, int32_t track_id);
/* The same by device uid ("" or NULL = All inputs): the track keeps the uid and finds its
 * device again whenever the MIDI inputs re-open (nota_midi_apply); while that device is not
 * connected the track receives nothing from hardware. get copies the uid ("" = All) into
 * `out` and returns its length. */
NOTA_API NotaResult nota_track_set_midi_input_uid(
    NotaEngine* engine, int32_t track_id, const char* uid, int32_t channel);
NOTA_API int32_t nota_track_get_midi_input_uid(const NotaEngine* engine, int32_t track_id, char* out, int32_t cap);
/* specs/115: an instrument track's live MIDI input as a list. all = 1: every input (the computer
 * keyboard, gamepad, Nota Remote and every device) on all_channels (bit n = channel n+1; 0 =
 * all). all = 0: the `count` ports uids[i], each on masks[i] (an entry with mask 0 is dropped; a
 * port listed twice takes both). A port that isn't connected keeps its place, unheard, until it
 * is. Held notes from an input no longer listed end at once, with that input's pedal (FR-005).
 * NOTA_OK, or NOTA_ERR_INVALID_ARG (not an instrument track). */
NOTA_API NotaResult nota_track_set_midi_inputs(NotaEngine* engine, int32_t track_id, int32_t all, uint16_t all_channels,
    const char* const* uids, const char* const* names, const uint16_t* masks, int32_t count);
/* The saved list: -1 = every input (channels in nota_track_midi_input_all_channels), else the
 * number of ports; -2 if the track isn't an instrument track. */
NOTA_API int32_t nota_track_midi_input_count(const NotaEngine* engine, int32_t track_id);
NOTA_API uint16_t nota_track_midi_input_all_channels(const NotaEngine* engine, int32_t track_id);
/* Port `index`: its uid (field 0) or the name it had when picked (field 1) into out (cap bytes,
 * NUL-terminated) and its channels into *mask_out; returns the text's full length, or -1 out of range. */
NOTA_API int32_t nota_track_midi_input_at(const NotaEngine* engine, int32_t track_id, int32_t index, int32_t field,
    char* out, int32_t cap, uint16_t* mask_out);
/* The source index of a connected MIDI input by its uid (nota_midi_input_device_uid);
 * -1 when it is not connected, switched off, or the uid of more than one open input (which one
 * is meant is unknown). Indices change when the inputs re-open. */
NOTA_API int32_t nota_midi_source_of_uid(const NotaEngine* engine, const char* uid);
/* Tests: feed a channel-voice message as if hardware source `source` sent it (status high
 * nibble 0x80/0x90/0xA0/0xB0/0xD0/0xE0, channel 0-15). */
NOTA_API void nota_engine_push_midi_for_test(
    NotaEngine* engine, int32_t source, int32_t status, int32_t channel, int32_t d1, int32_t d2);
/* The capture device's input channels: how many (0 = none open), at most 64, and the UTF-8
 * name the device gives one ("" when it gives none; copied into `out`, returns its length).
 * probe opens the selected device just to read them (closing it again unless a track needs
 * it) and returns the count. Message thread. */
NOTA_API int32_t nota_audio_input_channel_count(const NotaEngine* engine);
NOTA_API int32_t nota_audio_input_channel_name(const NotaEngine* engine, int32_t index, char* out, int32_t cap);
NOTA_API int32_t nota_audio_input_probe(NotaEngine* engine);
/* Inputs switched off on the Audio I/O page (0-based channels; replaces the previous set). A
 * take skips a track whose input is one of them (nota_engine_record_skipped reason 3). */
NOTA_API void nota_audio_input_set_disabled(NotaEngine* engine, const int32_t* channels, int32_t count);
/* Tests: pretend a capture device with `channels` inputs ("Test N") is open; 0 clears it. */
NOTA_API void nota_engine_set_test_input_device(NotaEngine* engine, int32_t channels);
/* Tests: `frames` of `channels`-wide device frames into the capture ring, then drained into
 * the running take as poll() would. */
NOTA_API void nota_engine_feed_input_test(
    NotaEngine* engine, const float* interleaved, int32_t frames, int32_t channels);
/* Output channels of the open playback device (specs/089): how many (0 = none), at most 64,
 * and the UTF-8 name the device gives one ("" when it gives none; copied into `out`, returns
 * its length). Message thread. */
NOTA_API int32_t nota_audio_output_channel_count(const NotaEngine* engine);
NOTA_API int32_t nota_audio_output_channel_name(const NotaEngine* engine, int32_t index, char* out, int32_t cap);
/* Where Main (the audience mix) and Cue (the private cue mix) go: 0-based first channel and
 * width (1 or 2; width 2 needs an even first). cue_first < 0 = no Cue output. Takes effect on
 * the next audio block, no device restart; kept across nota_audio_apply. NOTA_ERR_INVALID_ARG
 * for a bad width, an odd stereo first or overlapping pairs. Until it is called, ASIO keeps
 * its saved output pair. */
NOTA_API NotaResult nota_audio_set_output_routing(
    NotaEngine* engine, int32_t main_first, int32_t main_width, int32_t cue_first, int32_t cue_width);
/* The routing against the open device: bit 1 = Main's pair is missing, Main plays on outputs
 * 1/2; bit 2 = a Cue pair is set but missing (or would overlap Main): Cue is silent and
 * nothing moves to Main. */
NOTA_API int32_t nota_audio_output_routing_state(const NotaEngine* engine);
/* Tests: pretend the output device has `channels` outputs ("Test N"); 0 clears it. */
NOTA_API void nota_engine_set_test_output_device(NotaEngine* engine, int32_t channels);
/* Tests: place `frames` of Main and Cue (interleaved stereo; cue may be null) on a device of
 * `device_channels` by the current routing, as every backend does. Returns the state bits. */
NOTA_API int32_t nota_audio_scatter_test(const NotaEngine* engine, const float* main_in, const float* cue_in,
    float* device_out, int32_t device_channels, int32_t frames);
/* Input monitoring (audio tracks, Monitor "In"): while on, the track plays its record-input
 * source live through its devices + fader instead of its clips. A master source stays
 * silent (it would feed back). push_monitor_frames feeds the hardware-monitor ring without
 * opening a capture device (tests only). */
NOTA_API NotaResult nota_track_set_monitor(NotaEngine* engine, int32_t track_id, int32_t on);
NOTA_API int32_t nota_track_get_monitor(NotaEngine* engine, int32_t track_id);
NOTA_API void nota_engine_push_monitor_frames(NotaEngine* engine, const float* interleaved_stereo, int32_t frames);
/* Tests only: the rate the pushed monitor frames were "captured" at (0 = the engine's), as a
 * capture device that can't run at the engine's rate reports it, and its callback size in
 * frames (0 = leave it) — what sizes the monitoring cushion (#563). */
NOTA_API void nota_engine_set_monitor_input_test(NotaEngine* engine, double sample_rate, int32_t block_frames);

/* MIDI routing: forward an instrument track's MIDI to another instrument track
 * (source_track_id = -1 turns it off). */
NOTA_API NotaResult nota_track_set_midi_source(NotaEngine* engine, int32_t track_id, int32_t source_track_id);
NOTA_API int32_t nota_track_get_midi_source(NotaEngine* engine, int32_t track_id);
// Internal post-MIDI-FX source list (up to 256), separate from hardware MIDI input ports.
// Checked changes are one undo step. Duplicate, missing and incompatible/self sources
// are rejected without changing routing or history. Mutual links retain one-hop semantics.
// The legacy setter replaces this list.
// Main destination: -2 follows the owning Group/Master (legacy), -1 disconnects the
// main cable, otherwise a track id (including Master). Instrument inputs accept MIDI,
// not another track's main audio. Rejected edits leave both route and history intact.
typedef enum NotaMainOutputResult {
    NOTA_MAIN_OUTPUT_OK = 0,
    NOTA_MAIN_OUTPUT_INVALID_SOURCE = 1,
    NOTA_MAIN_OUTPUT_INVALID_DESTINATION = 2,
    NOTA_MAIN_OUTPUT_INCOMPATIBLE_DESTINATION = 3,
    NOTA_MAIN_OUTPUT_CYCLE = 4
} NotaMainOutputResult;
NOTA_API NotaMainOutputResult nota_track_set_main_output(NotaEngine* engine, int32_t track_id, int32_t destination);
// Returns the configured destination (-2/-1/id), or -3 for a missing source/Master.
NOTA_API int32_t nota_track_main_output(const NotaEngine* engine, int32_t track_id);

NOTA_API NotaResult nota_track_set_midi_sources(
    NotaEngine* engine, int32_t track_id, const int32_t* sources, int32_t count);
NOTA_API int32_t nota_track_midi_source_count(const NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_track_midi_source_at(const NotaEngine* engine, int32_t track_id, int32_t index);
/* Track-level MIDI playback offset in ms (negative = earlier). Non-destructive; clamped to +-2000. */
NOTA_API NotaResult nota_track_set_midi_offset_ms(NotaEngine* engine, int32_t track_id, double ms);
NOTA_API double nota_track_get_midi_offset_ms(NotaEngine* engine, int32_t track_id);

/* Articulation maps (specs/085). The UI compiles a map into a flat table: articulations sorted
 * by id, each pointing at a range of an ordered action array. Disabled articulations are left
 * out (a note asking for one plays the default). */
typedef struct NotaArticulationEntry {
    int32_t id;           /* > 0, unique, strictly ascending in the array */
    int32_t trigger_mode; /* 0 latching (sent on change, stays in force), 1 momentary (held with each note) */
    double offset_ms;     /* added to the track's MIDI offset; within +-2000 */
    double lead_ms;       /* the actions go out this long before the (offset) note; 0..2000 */
    int32_t action_start; /* first action in the action array */
    int32_t action_count;
} NotaArticulationEntry;

typedef struct NotaArticulationAction {
    int32_t kind;    /* 0 keyswitch, 1 control change, 2 program change, 3 bank select MSB, 4 bank select LSB */
    int32_t channel; /* 0 = the note's own, 1..16 explicit */
    int32_t data1;   /* keyswitch pitch / CC number / program, 0..127 */
    int32_t data2;   /* keyswitch velocity / CC or bank value, 0..127 */
} NotaArticulationAction;

/* Gives an instrument track its articulation map: the compiled table plus the map file as opaque
 * JSON (UTF-8, saved with the project and restored by undo). One undo step. default_id 0 = none.
 * NOTA_ERR_INVALID_ARG, with nothing changed, for: no such instrument track, ids not > 0 and
 * strictly ascending, an action range outside the array, a kind/channel/data value out of range,
 * an offset or lead out of range or not finite, a default_id that is not 0 or an entry's id. */
NOTA_API NotaResult nota_track_set_articulation_map(NotaEngine* engine, int32_t track_id, int32_t default_id,
    const NotaArticulationEntry* entries, int32_t entry_count, const NotaArticulationAction* actions,
    int32_t action_count, const char* map_json, int32_t map_json_len);
/* Removes the track's map; notes keep their articulation ids. One undo step (none when there was no map). */
NOTA_API NotaResult nota_track_clear_articulation_map(NotaEngine* engine, int32_t track_id);
/* Copies the stored map JSON into out (no terminator) and returns its length in bytes; out = NULL or
 * max_len too small returns the length without copying. 0 = no map. */
NOTA_API int32_t nota_track_get_articulation_map_json(
    const NotaEngine* engine, int32_t track_id, char* out, int32_t max_len);

/* ---- Freeze (M7) ---------------------------------------------------------- */
/* Bounce a track's post-device, pre-fader audio to a buffer and play it back in
 * place of the live instrument + device chain (CPU relief); the mixer strip stays
 * live. Drive from the UI thread with the backend stopped:
 *   frames = nota_track_freeze_begin(e, id, length_beats);   // 0 = failed/unsupported
 *   seek(0); pump nota_engine_render_offline() until `frames` are rendered;
 *   nota_track_freeze_end(e, id);                            // publishes the frozen track
 * nota_track_freeze_cancel aborts an armed capture. length_beats is the arrangement
 * length; a couple seconds of tail are added for effect ring-out. */
NOTA_API int64_t nota_track_freeze_begin(NotaEngine* engine, int32_t track_id, double length_beats);
NOTA_API void nota_track_freeze_end(NotaEngine* engine, int32_t track_id);
NOTA_API void nota_track_freeze_cancel(NotaEngine* engine);
NOTA_API void nota_track_unfreeze(NotaEngine* engine, int32_t track_id);
/* Paste Bounced Audio (⌘⇧V). bounce_begin arms a capture exactly length_beats long (no
 * ring-out tail) and returns its frame count; seek to the range start and pump
 * render_offline for that many frames, then freeze_take copies the captured post-device, pre-fader PCM
 * (interleaved stereo, device rate, up to cap_frames) into out and disarms the capture
 * WITHOUT freezing the track; returns frames copied. paste_audio_frames places such PCM on
 * an audio track at at_beat as a new clip, overwriting what it covers (one undo step);
 * returns the clip index or -1. name_utf8 may be NULL. */
NOTA_API int64_t nota_track_bounce_begin(NotaEngine* engine, int32_t track_id, double length_beats);
/* Range-aware bounce: capture precisely [start_beat, end_beat), including tempo changes. */
NOTA_API int64_t nota_track_bounce_range_begin(
    NotaEngine* engine, int32_t track_id, double start_beat, double end_beat);
NOTA_API int64_t nota_track_freeze_take(NotaEngine* engine, float* out, int64_t cap_frames);
NOTA_API int32_t nota_track_paste_audio_frames(NotaEngine* engine, int32_t track_id, const float* interleaved,
    int64_t frames, double at_beat, const char* name_utf8);
NOTA_API int32_t nota_track_is_frozen(const NotaEngine* engine, int32_t track_id);
/* Opaque frozen-audio blob for project save/restore (header + interleaved PCM). get
 * copies up to `cap` bytes into out and returns the full size (out=NULL probes the
 * size); set restores it and marks the track frozen. 0 when the track isn't frozen. */
NOTA_API int32_t nota_track_freeze_get_state(const NotaEngine* engine, int32_t track_id, uint8_t* out, int32_t cap);
NOTA_API void nota_track_freeze_set_state(NotaEngine* engine, int32_t track_id, const uint8_t* data, int32_t size);

/* ---- Hosted plugins (M3-3) ----------------------------------------------- */
/* Create a new instrument track whose instrument is catalog plugin
 * `catalog_index`. Returns the track id (>0), or 0 on failure (bad index, not an
 * instrument, or instantiation failed). Call from the UI/main thread. */
NOTA_API int32_t nota_engine_add_plugin_instrument_track(NotaEngine* engine, int32_t catalog_index);
/* The same for an instrument of a project that the catalog doesn't have (#1572): a silent device
 * that couldn't load and keeps the state it is given. Try again looks it up. */
NOTA_API int32_t nota_engine_add_missing_plugin_instrument_track(
    NotaEngine* engine, const char* identifier, const char* name);

/* Replace the instrument on an existing instrument track with a hosted plugin. */
NOTA_API NotaResult nota_track_set_instrument_plugin(NotaEngine* engine, int32_t track_id, int32_t catalog_index);

/* Replace the instrument on an existing instrument track with a fresh built-in synth `kind`;
 * kind 3 = an empty Instrument Rack, 4 = an empty Drum Rack (specs/043). One undo step.
 * Returns NOTA_ERR_UNKNOWN for unknown kinds or non-instrument tracks. */
NOTA_API NotaResult nota_track_set_builtin_instrument(NotaEngine* engine, int32_t track_id, int32_t kind);

/* Remove the instrument from an instrument track, leaving an empty instrument track (#451).
 * One undo step. Returns NOTA_ERR_UNKNOWN if not an instrument track or already empty. */
NOTA_API NotaResult nota_track_clear_instrument(NotaEngine* engine, int32_t track_id);

/* Append catalog plugin `catalog_index` as an insert effect on the track's
 * device chain. Returns the new device index (>=0), or <0 on failure. The device is
 * there at once but its plug-in is still loading (see nota_device_plugin_load_state). */
NOTA_API int32_t nota_track_add_effect_plugin(NotaEngine* engine, int32_t track_id, int32_t catalog_index);
/* The same for a plug-in of a project that the catalog doesn't have (specs/155): a device that
 * couldn't load, passes audio through and keeps the state it is given. Try again looks it up. */
NOTA_API int32_t nota_track_add_missing_effect_plugin(
    NotaEngine* engine, int32_t track_id, const char* identifier, const char* name);

/* ---- hosted plug-ins load after they are inserted (#979, specs/113) ------------------
 * Every way a hosted plug-in gets into a project (insert, instrument, rack chain, project
 * open, preset, duplicate) puts its device in place at once: an effect passes audio
 * through, an instrument is silent, and state handed to it is kept until it loads. Its
 * binary loads on a background thread, so a plug-in that blocks while loading (a copy-
 * protection wrapper waiting for the main run loop) can't freeze the app; the app's UI
 * timer then calls nota_engine_plugin_loads_service to attach the instances. All of these
 * are message-thread calls. */

/* Attaches plug-ins whose binary has loaded, marks loads past their deadline (30 s;
 * NOTA_PLUGIN_LOAD_TIMEOUT_MS overrides it) "not responding". Returns how many devices'
 * load state changed (the UI refreshes their cards). */
NOTA_API int32_t nota_engine_plugin_loads_service(NotaEngine* engine);

/* Services until no plug-in is loading or `timeout_ms` passed; returns how many still
 * load. For tests and tools that need the plug-in right away — it blocks the caller. */
NOTA_API int32_t nota_engine_plugin_loads_wait(NotaEngine* engine, int32_t timeout_ms);

/* A device's load state (device_index -1 = the track's instrument): 0 loaded (or not a
 * hosted plug-in), 1 waiting for another plug-in to load, 2 loading, 3 not responding,
 * 4 couldn't load, 5 unloaded while its track is off (specs/153). */
NOTA_API int32_t nota_device_plugin_load_state(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* Why, for the app to word: 0 nothing to say, 1 waiting for another plug-in (arg: its
 * name), 2 not responding (arg: this plug-in's name), 3 given up, 4 a load that never
 * returned blocks loading until a restart, 5 it was loading when the app last ended (held
 * back on project open), 6 failed to load (arg: the format's message, may be empty), 7 it
 * left the project while it loaded, 8 it isn't installed on this computer. */
NOTA_API int32_t nota_device_plugin_load_reason_code(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* The reason's argument (see above); empty when it has none. Valid until the next call. */
NOTA_API const char* nota_device_plugin_load_reason_arg(
    const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* 1 keep waiting (a not-responding load gets another deadline), 2 give up (it becomes
 * "couldn't load"; plug-ins queued behind a load that never returns can't load until a
 * restart), 3 try again (a load that couldn't). */
NOTA_API NotaResult nota_device_plugin_load_action(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t action);

/* Project open: between on=1 and on=0, a plug-in that froze the app while loading last time
 * (it was loading when the app ended) is put in place as "couldn't load" instead of loaded. */
NOTA_API void nota_pluginhost_autoload_scope(int32_t on);

/* The name of the plug-in that was loading when the app last ended — once, then empty. */
NOTA_API const char* nota_pluginhost_frozen_notice(void);

/* Number of insert effects on the track's device chain. */
NOTA_API int32_t nota_track_device_count(const NotaEngine* engine, int32_t track_id);

/* Offline analysis (audio→MIDI): copy an audio clip's played region down-mixed to mono.
 * out == NULL returns the frame count; otherwise writes up to max_frames and returns the count
 * written, or 0 when the source file can no longer be read whole. out_sr (optional) receives the
 * sample's source sample rate. */
NOTA_API int32_t nota_clip_audio_mono(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, float* out, int32_t max_frames, double* out_sr);

/* ---- MIDI effects (before the instrument) -------------------------------- */
/* Append a built-in MIDI effect. kind: 0 = Arpeggiator. Returns index (>=0) or <0. */
NOTA_API int32_t nota_track_add_midi_effect(NotaEngine* engine, int32_t track_id, int32_t kind);
NOTA_API int32_t nota_track_midi_effect_count(const NotaEngine* engine, int32_t track_id);
NOTA_API NotaResult nota_track_move_midi_effect(
    NotaEngine* engine, int32_t track_id, int32_t from_index, int32_t to_index);
NOTA_API NotaResult nota_track_remove_midi_effect(NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_midi_effect_kind(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API const char* nota_midi_effect_name(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_midi_effect_param_count(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API const char* nota_midi_effect_param_name(
    const NotaEngine* engine, int32_t track_id, int32_t index, int32_t param_index);
NOTA_API float nota_midi_effect_param_min(
    const NotaEngine* engine, int32_t track_id, int32_t index, int32_t param_index);
NOTA_API float nota_midi_effect_param_max(
    const NotaEngine* engine, int32_t track_id, int32_t index, int32_t param_index);
NOTA_API float nota_midi_effect_get_param(
    const NotaEngine* engine, int32_t track_id, int32_t index, int32_t param_index);
NOTA_API NotaResult nota_midi_effect_set_param(
    NotaEngine* engine, int32_t track_id, int32_t index, int32_t param_index, float value);
NOTA_API void nota_midi_effect_set_bypassed(NotaEngine* engine, int32_t track_id, int32_t index, int32_t bypassed);
NOTA_API int32_t nota_midi_effect_bypassed(const NotaEngine* engine, int32_t track_id, int32_t index);
/* Fold (specs/022): as nota_track_set_device_folded, for a MIDI effect. */
NOTA_API void nota_midi_effect_set_folded(NotaEngine* engine, int32_t track_id, int32_t index, int32_t folded);
NOTA_API int32_t nota_midi_effect_folded(const NotaEngine* engine, int32_t track_id, int32_t index);
/* Live IN/OUT of the last note-on a MIDI effect remapped (Nota Scale readout); -1 = none. */
NOTA_API int32_t nota_midi_effect_last_in(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_midi_effect_last_out(const NotaEngine* engine, int32_t track_id, int32_t index);
/* Float scope buffer for a MIDI effect editor (Nota Velocity in/out pairs); returns count written. */
NOTA_API int32_t nota_midi_effect_scope(
    const NotaEngine* engine, int32_t track_id, int32_t index, float* out, int32_t max_n);
/* Opaque state blob of a MIDI effect (the MIDI Effect Rack, kind 6: its chains, devices,
 * zones, macros and output). out == NULL returns the size; otherwise writes up to cap bytes and
 * returns the count written. 0 = no state (params-only effects). */
NOTA_API int32_t nota_midi_effect_get_state(
    const NotaEngine* engine, int32_t track_id, int32_t index, uint8_t* out, int32_t cap);
/* Restores a state blob by swapping in a restored copy; checkpoint != 0 makes it one undo step. */
NOTA_API NotaResult nota_midi_effect_set_state(
    NotaEngine* engine, int32_t track_id, int32_t index, const uint8_t* data, int32_t size, int32_t checkpoint);
/* ---- MIDI Effect Rack (specs/040) and chain MIDI effects (#329) ---------------
 * A MIDI Effect Rack is MIDI effect kind 6 (nota_track_add_midi_effect); its calls take
 * the track and its MIDI effect index `mi`. Its state blob (nota_midi_effect_get_state)
 * holds the whole rack. */
/* Instrument Rack chain MIDI effects (issue #329): a chain's MIDI effects (built-in kinds 0–5), run in order before the chain's sound. */
NOTA_API int32_t nota_rack_chain_midi_count(const NotaEngine* e, int32_t t, int32_t chain);
NOTA_API int32_t nota_rack_chain_midi_add(NotaEngine* e, int32_t t, int32_t chain, int32_t midi_kind);
NOTA_API int32_t nota_rack_chain_midi_remove(NotaEngine* e, int32_t t, int32_t chain, int32_t index);
NOTA_API int32_t nota_rack_chain_midi_move(
    NotaEngine* e, int32_t t, int32_t chain, int32_t from_index, int32_t to_index);
NOTA_API int32_t nota_rack_chain_midi_kind(const NotaEngine* e, int32_t t, int32_t chain, int32_t index);
NOTA_API const char* nota_rack_chain_midi_name(const NotaEngine* e, int32_t t, int32_t chain, int32_t index);
NOTA_API int32_t nota_rack_chain_midi_param_count(const NotaEngine* e, int32_t t, int32_t chain, int32_t index);
NOTA_API const char* nota_rack_chain_midi_param_name(
    const NotaEngine* e, int32_t t, int32_t chain, int32_t index, int32_t param);
NOTA_API float nota_rack_chain_midi_param_min(
    const NotaEngine* e, int32_t t, int32_t chain, int32_t index, int32_t param);
NOTA_API float nota_rack_chain_midi_param_max(
    const NotaEngine* e, int32_t t, int32_t chain, int32_t index, int32_t param);
NOTA_API float nota_rack_chain_midi_param_get(
    const NotaEngine* e, int32_t t, int32_t chain, int32_t index, int32_t param);
NOTA_API void nota_rack_chain_midi_param_set(
    NotaEngine* e, int32_t t, int32_t chain, int32_t index, int32_t param, float value);
NOTA_API void nota_rack_chain_midi_set_bypassed(
    NotaEngine* e, int32_t t, int32_t chain, int32_t index, int32_t bypassed);
NOTA_API int32_t nota_rack_chain_midi_bypassed(const NotaEngine* e, int32_t t, int32_t chain, int32_t index);
NOTA_API int32_t nota_rack_chain_midi_last_in(const NotaEngine* e, int32_t t, int32_t chain, int32_t index);
NOTA_API int32_t nota_rack_chain_midi_last_out(const NotaEngine* e, int32_t t, int32_t chain, int32_t index);
NOTA_API int32_t nota_rack_chain_midi_scope(
    const NotaEngine* e, int32_t t, int32_t chain, int32_t index, float* out, int32_t max_n);
NOTA_API void nota_rack_chain_midi_command(NotaEngine* e, int32_t t, int32_t chain, int32_t index, int32_t cmd);
/* MIDI Effect Rack (specs/040, MIDI kind 6; mi = its MIDI effect index): a chain's MIDI effects (built-in kinds 0–5), run in order before the chain's sound. */
NOTA_API int32_t nota_midirack_chain_device_count(const NotaEngine* e, int32_t t, int32_t mi, int32_t chain);
NOTA_API int32_t nota_midirack_chain_device_add(NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t midi_kind);
NOTA_API int32_t nota_midirack_chain_device_remove(NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index);
NOTA_API int32_t nota_midirack_chain_device_move(
    NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t from_index, int32_t to_index);
NOTA_API int32_t nota_midirack_chain_device_kind(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index);
NOTA_API const char* nota_midirack_chain_device_name(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index);
NOTA_API int32_t nota_midirack_chain_device_param_count(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index);
NOTA_API const char* nota_midirack_chain_device_param_name(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index, int32_t param);
NOTA_API float nota_midirack_chain_device_param_min(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index, int32_t param);
NOTA_API float nota_midirack_chain_device_param_max(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index, int32_t param);
NOTA_API float nota_midirack_chain_device_param_get(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index, int32_t param);
NOTA_API void nota_midirack_chain_device_param_set(
    NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index, int32_t param, float value);
NOTA_API void nota_midirack_chain_device_set_bypassed(
    NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index, int32_t bypassed);
NOTA_API int32_t nota_midirack_chain_device_bypassed(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index);
NOTA_API int32_t nota_midirack_chain_device_last_in(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index);
NOTA_API int32_t nota_midirack_chain_device_last_out(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index);
NOTA_API int32_t nota_midirack_chain_device_scope(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index, float* out, int32_t max_n);
NOTA_API void nota_midirack_chain_device_command(
    NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t index, int32_t cmd);
/* MIDI Effect Rack structure. Up to 16 chains; add/duplicate return <0 at the limit. Edits are undoable. */
NOTA_API int32_t nota_midirack_chain_count(const NotaEngine* e, int32_t t, int32_t mi);
NOTA_API int32_t nota_midirack_add_chain(NotaEngine* e, int32_t t, int32_t mi);
NOTA_API int32_t nota_midirack_remove_chain(NotaEngine* e, int32_t t, int32_t mi, int32_t chain);
NOTA_API int32_t nota_midirack_duplicate_chain(NotaEngine* e, int32_t t, int32_t mi, int32_t chain);
/* One undo step for the in-place edits that follow (chain mix, mode, selector, output, macro
   values): the rack is forked now, keeping its MIDI effects and held notes. 1 = done. */
NOTA_API int32_t nota_midirack_checkpoint(NotaEngine* e, int32_t t, int32_t mi);
NOTA_API const char* nota_midirack_chain_name(const NotaEngine* e, int32_t t, int32_t mi, int32_t chain);
NOTA_API void nota_midirack_set_chain_name(NotaEngine* e, int32_t t, int32_t mi, int32_t chain, const char* name);
/* Chain controls: mute, solo, key/velocity zone, select range (0..127), transpose (−48..+48), velocity scale (0..2, 0 = silent), note activity (0..1). */
NOTA_API void nota_midirack_set_chain_mute(NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t on);
NOTA_API int32_t nota_midirack_chain_mute(const NotaEngine* e, int32_t t, int32_t mi, int32_t chain);
NOTA_API void nota_midirack_set_chain_solo(NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t on);
NOTA_API int32_t nota_midirack_chain_solo(const NotaEngine* e, int32_t t, int32_t mi, int32_t chain);
NOTA_API void nota_midirack_set_chain_zone(NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t key_lo,
    int32_t key_hi, int32_t vel_lo, int32_t vel_hi);
NOTA_API void nota_midirack_chain_zone(const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t* key_lo,
    int32_t* key_hi, int32_t* vel_lo, int32_t* vel_hi);
NOTA_API void nota_midirack_set_chain_select(
    NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t lo, int32_t hi);
NOTA_API void nota_midirack_chain_select_range(
    const NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t* lo, int32_t* hi);
NOTA_API void nota_midirack_set_chain_transpose(NotaEngine* e, int32_t t, int32_t mi, int32_t chain, int32_t semitones);
NOTA_API int32_t nota_midirack_chain_transpose(const NotaEngine* e, int32_t t, int32_t mi, int32_t chain);
NOTA_API void nota_midirack_set_chain_vel_scale(NotaEngine* e, int32_t t, int32_t mi, int32_t chain, float scale);
NOTA_API float nota_midirack_chain_vel_scale(const NotaEngine* e, int32_t t, int32_t mi, int32_t chain);
NOTA_API float nota_midirack_chain_activity(const NotaEngine* e, int32_t t, int32_t mi, int32_t chain);
/* Rack: chains run 0 Parallel / 2 Select; the selector (0..1); merge duplicate notes; pass notes outside every zone through. */
NOTA_API void nota_midirack_set_mode(NotaEngine* e, int32_t t, int32_t mi, int32_t mode);
NOTA_API int32_t nota_midirack_mode(const NotaEngine* e, int32_t t, int32_t mi);
NOTA_API void nota_midirack_set_selector(NotaEngine* e, int32_t t, int32_t mi, float v);
NOTA_API float nota_midirack_selector(const NotaEngine* e, int32_t t, int32_t mi);
NOTA_API void nota_midirack_set_merge(NotaEngine* e, int32_t t, int32_t mi, int32_t on);
NOTA_API int32_t nota_midirack_merge(const NotaEngine* e, int32_t t, int32_t mi);
NOTA_API void nota_midirack_set_thru(NotaEngine* e, int32_t t, int32_t mi, int32_t on);
NOTA_API int32_t nota_midirack_thru(const NotaEngine* e, int32_t t, int32_t mi);
/* Macros and mappings, as nota_rackdev_*; device = the chain's MIDI effect index, or NOTA_RACK_CONTROL (the selector). */
NOTA_API float nota_midirack_macro_get(const NotaEngine* e, int32_t t, int32_t mi, int32_t macro);
NOTA_API void nota_midirack_macro_set(NotaEngine* e, int32_t t, int32_t mi, int32_t macro, float v);
NOTA_API const char* nota_midirack_macro_name(const NotaEngine* e, int32_t t, int32_t mi, int32_t macro);
NOTA_API void nota_midirack_set_macro_name(NotaEngine* e, int32_t t, int32_t mi, int32_t macro, const char* name);
NOTA_API int32_t nota_midirack_add_macro_mapping(NotaEngine* e, int32_t t, int32_t mi, int32_t macro, int32_t chain,
    int32_t device, int32_t param, float lo, float hi);
NOTA_API int32_t nota_midirack_mapping_count(const NotaEngine* e, int32_t t, int32_t mi);
NOTA_API int32_t nota_midirack_mapping_info(const NotaEngine* e, int32_t t, int32_t mi, int32_t index, int32_t* macro,
    int32_t* chain, int32_t* device, int32_t* param, float* lo, float* hi, int32_t* curve);
NOTA_API int32_t nota_midirack_remove_mapping(NotaEngine* e, int32_t t, int32_t mi, int32_t index);
NOTA_API int32_t nota_midirack_set_mapping_range(
    NotaEngine* e, int32_t t, int32_t mi, int32_t index, float lo, float hi);
NOTA_API int32_t nota_midirack_set_mapping_curve(NotaEngine* e, int32_t t, int32_t mi, int32_t index, int32_t curve);

/* An editor command to a MIDI effect (Nota Arp: 1 = restart the pattern). */
NOTA_API void nota_midi_effect_command(NotaEngine* engine, int32_t track_id, int32_t index, int32_t cmd);
/* Map/CC routing: the effect's CC lane modulates an audio-device param on the track. */
NOTA_API void nota_midi_effect_set_cc_dest(
    NotaEngine* engine, int32_t track_id, int32_t index, int32_t dest_device, int32_t dest_param);
NOTA_API void nota_midi_effect_set_cc_depth(NotaEngine* engine, int32_t track_id, int32_t index, float depth);
NOTA_API int32_t nota_midi_effect_cc_dest_device(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_midi_effect_cc_dest_param(const NotaEngine* engine, int32_t track_id, int32_t index);
/* The CC target inside a rack (specs/044): chain index + slot in the rack at cc_dest_device
 * (slot >= 0 a device); chain -1 = track level. Set it after set_cc_dest. 0 = done, -1 not. */
NOTA_API int32_t nota_midi_effect_cc_dest_path(
    const NotaEngine* engine, int32_t track_id, int32_t index, int32_t* out_chain, int32_t* out_slot);
NOTA_API int32_t nota_midi_effect_set_cc_dest_path(
    NotaEngine* engine, int32_t track_id, int32_t index, int32_t chain, int32_t slot);
/* The same for a MIDI effect inside a rack chain (rack at device_index on the track, as the
 * rack calls address it), and a chain child's sidechain key (slot >= 0 a device, -1 the chain
 * instrument; tap_pre / gain / mix for devices). For save / load: track ids and chain uids
 * don't survive in the rack blob. 0 = done, -1 bad address. */
NOTA_API int32_t nota_rack_chain_midi_cc_dest(const NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t index, int32_t* out_dest_device, int32_t* out_dest_chain, int32_t* out_dest_slot,
    int32_t* out_param, float* out_depth);
NOTA_API int32_t nota_rack_chain_midi_set_cc_dest(NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t index, int32_t dest_device, int32_t dest_chain, int32_t dest_slot, int32_t param,
    float depth);
NOTA_API int32_t nota_rack_chain_sidechain(const NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t slot, int32_t* out_source_track, int32_t* out_tap_pre, float* out_gain_db, float* out_mix);
NOTA_API int32_t nota_rack_chain_set_sidechain(NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t slot, int32_t source_track, int32_t tap_pre, float gain_db, float mix);
/* Whether a rack chain's device (slot >= 0) can be keyed from a sidechain source, as
 * nota_device_accepts_sidechain for a track's device (#643). 1 = yes, 0 = no or bad address. */
NOTA_API int32_t nota_rack_chain_accepts_sidechain(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t slot);
NOTA_API float nota_midi_effect_cc_depth(const NotaEngine* engine, int32_t track_id, int32_t index);

/* ---- Built-in devices + generic params (M4-4/5) -------------------------- */
/* Append a built-in device to the track's chain. kind: 0 = EQ, 1 = Compressor,
 * 2 = Reverb, 3 = Delay, 4 = Utility, 6 = Amp. Returns the device index (>=0), or <0. */
NOTA_API int32_t nota_track_add_builtin_device(NotaEngine* engine, int32_t track_id, int32_t kind);
/* Reorder / remove a device in the track chain (M4.1-D). */
NOTA_API NotaResult nota_track_move_device(NotaEngine* engine, int32_t track_id, int32_t from_index, int32_t to_index);
NOTA_API NotaResult nota_track_remove_device(NotaEngine* engine, int32_t track_id, int32_t device_index);
/* Device clipboard (#238). Copy keeps a full clone of an audio effect (every param, its
 * state blob, bypass, sidechain key; a rack or plug-in copies itself) or a MIDI effect;
 * paste inserts a clone of it at at_index (-1 = the end) as one undo step and returns the
 * new index, or <0. clipboard_kind: 0 empty, 1 audio effect, 2 MIDI effect, 3 instrument, 4 several devices (specs/044). */
NOTA_API NotaResult nota_track_copy_device(NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API NotaResult nota_track_copy_midi_effect(NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_device_clipboard_kind(const NotaEngine* engine);
/* Several devices on the device clipboard (specs/044): full clones of the listed MIDI effects,
 * the instrument (with_instrument 1) and audio effects, in chain order; replaces the clipboard
 * (clipboard_kind then 4; one device fills it as the single copies do). Returns the count, or -1. */
NOTA_API int32_t nota_track_copy_devices(NotaEngine* engine, int32_t track_id, const int32_t* midi_idx, int32_t midi_n,
    int32_t with_instrument, const int32_t* fx_idx, int32_t fx_n);
NOTA_API int32_t nota_device_clipboard_count(const NotaEngine* engine);
/* Paste every clipboard entry the track can take, one undo step: MIDI effects at midi_at, audio
 * effects at fx_at (-1 = the end of the section), an instrument replacing the track's. Pasted
 * MIDI effects carry no CC target. Returns the number pasted (>= 0), *out_skipped (may be NULL)
 * the ones the track can't take; -1 empty clipboard or bad track, -3 a clone failed (nothing
 * changed). */
NOTA_API int32_t nota_track_paste_devices(
    NotaEngine* engine, int32_t track_id, int32_t midi_at, int32_t fx_at, int32_t* out_skipped);
NOTA_API int32_t nota_track_paste_device(NotaEngine* engine, int32_t track_id, int32_t at_index);
NOTA_API int32_t nota_track_paste_midi_effect(NotaEngine* engine, int32_t track_id, int32_t at_index);
/* A full clone of the device / MIDI effect right after it, one undo step; the clipboard is left
 * alone. Returns the clone's index or -1. */
NOTA_API int32_t nota_track_duplicate_device(NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API int32_t nota_track_duplicate_midi_effect(NotaEngine* engine, int32_t track_id, int32_t index);
/* The track's instrument on the shared device clipboard (specs/043): a full clone — every
 * param, its state, a rack's chains / pads and macros, a plug-in's state, bypass. Replaces
 * whatever the clipboard held. 1 = copied, 0 = no instrument (not an instrument track). */
NOTA_API int32_t nota_track_copy_instrument(NotaEngine* engine, int32_t track_id);
/* Replace track_id's instrument with a fresh clone of the clipboard's instrument; one undo
 * step, the clipboard kept. 0 = done, -1 nothing to paste (the clipboard holds no
 * instrument), -2 not an instrument track, -3 the clone failed (a plug-in that won't load). */
NOTA_API int32_t nota_track_paste_instrument(NotaEngine* engine, int32_t track_id);
/* Move (keep_source 0) or copy (keep_source 1) a device to another track, both tracks in one
 * undo step (specs/043). family: 0 audio effect at `index`, 1 MIDI effect at `index`, 2 the
 * instrument (index ignored). at_index: position on the target, -1 = the end of its section
 * (ignored for the instrument, which replaces the target's).
 * A move takes the device's automation lanes along (index rewritten); a copy takes none. A move
 * of the instrument removes the source track. CV links to the device stay with the source, and
 * a moved MIDI effect's CC target is cleared. A sidechain key whose source is the target track
 * is cleared.
 * Returns the new index (>= 0; 0 for the instrument), -1 bad address or dst == src, -2 the
 * target can't take the family (an instrument / MIDI effect onto an audio, return, group or
 * master track), -3 the clone failed. *out_flags (may be NULL): bit 0 sidechain cleared,
 * bit 1 links dropped, bit 2 source track removed. */
NOTA_API int32_t nota_track_transfer_device(NotaEngine* engine, int32_t src_track_id, int32_t family, int32_t index,
    int32_t dst_track_id, int32_t at_index, int32_t keep_source, int32_t* out_flags);
/* ⌘G on a device (#257): wrap the audio effect at device_index in a new Audio Effect Rack
 * in its place (one undo step); its links follow it in (specs/044). Returns the rack's index,
 * or <0. Unwrap replaces a one-chain Audio Effect Rack with its chain's devices; returns their
 * count, or <0. Both are the one-device cases of group_devices / ungroup_rack below. */
NOTA_API int32_t nota_track_wrap_device_in_rack(NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API int32_t nota_track_unwrap_rack(NotaEngine* engine, int32_t track_id, int32_t device_index);
/* Group a contiguous run of a track's devices into a new rack in their place (#328), one undo
 * step; wrap / unwrap above are its one-device cases and no longer refuse a linked device.
 * midi_first/midi_count: the MIDI effects (count 0 = none); with_instrument 1 to include the
 * instrument; fx_first/fx_count: the audio effects. Audio effects only -> an Audio Effect Rack at
 * fx_first; MIDI effects only -> a MIDI Effect Rack at midi_first; with the instrument -> an
 * Instrument Rack as the track's instrument, chain 0 = MIDI effects -> instrument -> audio
 * effects (the MIDI run must end at the last MIDI effect, the audio run start at 0).
 * The instances move in without being prepared again; automation lanes, CV links, Arp CC
 * targets and sidechain keys on them follow into the rack chain.
 * Returns the rack's address (>= 0 audio effect, -1 the instrument, -1000 - i the i-th MIDI
 * effect) or: -2 bad run (with_instrument on a track that has no instrument loaded counts as
 * one), -3 not contiguous / MIDI + audio effects without the instrument,
 * -4 a rack in the run, -5 a device the rack can't host, -6 an instrument a chain can't hold
 * (an Instrument Rack or a Custom instrument), -7 not an instrument track. MIDI effects alone
 * group on an empty instrument track (no instrument needed). Distinguish -1 (instrument) by the call. */
NOTA_API int32_t nota_track_group_devices(NotaEngine* engine, int32_t track_id, int32_t midi_first, int32_t midi_count,
    int32_t with_instrument, int32_t fx_first, int32_t fx_count);
/* Ungroup a one-chain rack (family 0 audio effect at index, 1 MIDI effect at index, 2 the
 * instrument) back into its chain's devices, in place, one undo step; references follow them,
 * the rack's own macros, mappings, chain mix and settings are dropped (and lanes or links on
 * its macros removed). Returns the number of devices restored, or -2 not a rack, -3 two or
 * more chains, -4 a Drum Rack, -5 an Instrument Rack chain without an instrument.
 * *out_dropped (may be NULL): bit 0 macro mappings dropped, bit 1 a non-default chain mix. */
NOTA_API int32_t nota_track_ungroup_rack(
    NotaEngine* engine, int32_t track_id, int32_t family, int32_t index, int32_t* out_dropped);
/* Device display name (built-ins: "EQ"/"Compressor"; plugins: plugin name). */
NOTA_API const char* nota_device_name(const NotaEngine* engine, int32_t track_id, int32_t device_index);
/* Generic float params (built-ins expose these; hosted plugins report 0). */
NOTA_API int32_t nota_device_param_count(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API const char* nota_device_param_name(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API float nota_device_param_min(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API float nota_device_param_max(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API float nota_device_get_param(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API NotaResult nota_device_set_param(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index, float value);
/* Live gain reduction (dB, >=0) of a dynamics device (built-in Compressor); 0 otherwise. */
NOTA_API float nota_device_gain_reduction(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* Orthogonal parameter role bitmask returned by nota_device_param_flags /
 * nota_builtin_device_param_flags. */
#define NOTA_PARAM_SOUND 0u
#define NOTA_PARAM_EDITOR_VIEW (1u << 0)
#define NOTA_PARAM_DISPLAY_STATE (1u << 1)
#define NOTA_PARAM_CONFIG (1u << 2)
#define NOTA_PARAM_NO_PRESET (1u << 3)

/* Factory-default parameter values (double-click reset). */
NOTA_API float nota_device_param_default(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API float nota_instrument_param_default(const NotaEngine* engine, int32_t track_id, int32_t param_index);
NOTA_API float nota_midi_effect_param_default(
    const NotaEngine* engine, int32_t track_id, int32_t index, int32_t param_index);
/* Default of a built-in effect kind's parameter, independent of any instance (rack chain devices). */
NOTA_API float nota_builtin_device_param_default(const NotaEngine* engine, int32_t kind, int32_t param_index);
/* Parameter role flags (NOTA_PARAM_*) for a track device or built-in effect kind. */
NOTA_API uint32_t nota_device_param_flags(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t param_index);
NOTA_API uint32_t nota_builtin_device_param_flags(const NotaEngine* engine, int32_t kind, int32_t param_index);

/* Real-time analyzer feed: copies up to max_samples of the device's live readings
 * into out, returning the count written. Each device defines its own layout (e.g.
 * Nota EQ-8: a telemetry block, then its pre and post spectra); 0 for devices
 * without one. Lock-free; torn reads are fine. */
NOTA_API int32_t nota_device_scope(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, float* out, int32_t max_samples);
/* Device-free self-test: Nota Reverb's comb read never indexes past its delay line when the
 * read position lands a hair past the write head (the "metallic burst" bug). 1 = pass. */
NOTA_API int32_t nota_engine_reverb_wrap_selftest(NotaEngine* engine);
/* Interactive-device command channel (the looper's Record/Overdub/Play/Stop/Undo/
 * Clear and per-layer mute/gain). The engine applies it at the next quantize boundary. */
NOTA_API void nota_device_action(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t id, int32_t iarg, float farg);
/* Per-layer waveform envelope for multi-layer devices (the looper): fills up to
 * max_samples peak bins of a layer's buffer (oldest->newest), returning the count. */
NOTA_API int32_t nota_device_layer_wave(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t layer, float* out, int32_t max_samples);
/* Opaque device-state blob for project save/restore (the looper's recorded PCM).
 * get returns the required byte count and copies the blob if it fits. Pass out=NULL
 * to probe the size. Returns 0 for an empty state and -1 if a plug-in fails to save.
 * set restores from data. */
NOTA_API int32_t nota_device_get_state(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, uint8_t* out, int32_t cap);
NOTA_API void nota_device_set_state(
    NotaEngine* engine, int32_t track_id, int32_t device_index, const uint8_t* data, int32_t size);
/* Load an auxiliary audio file into a device (Nota Chamber: a user impulse response). */
NOTA_API NotaResult nota_device_load_file(NotaEngine* engine, int32_t track_id, int32_t device_index, const char* path);
/* A device's resource text (Chamber: 0 IR name, 1 category, 2 user IR name, 10 built-in IR list).
   Returns the full UTF-8 length; copies up to cap-1 bytes + NUL when out is non-null. */
NOTA_API int32_t nota_device_text(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t id, char* out, int32_t cap);
/* Nota EQ-8 band labels and notes (specs/049): UTF-8 text attached to band 0..7, kept with
 * the device's state (project, user preset, copies). set replaces one band's label (max 24
 * characters, one line) and note (max 2000, line breaks kept) as one undo step; NULL = "".
 * Returns 1 when something changed, 0 otherwise (not an EQ-8, bad band, same text).
 * get: which 0 = label, 1 = note; returns the full length and copies up to cap-1 bytes + NUL. */
NOTA_API int32_t nota_eq_set_band_text(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t band, const char* label, const char* note);
NOTA_API int32_t nota_eq_band_text(const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t band,
    int32_t which, char* out, int32_t cap);
/* Sidechain routing (Phase B): point a device's detector at another track's signal.
 * source_track_id -1 clears it; get returns the current source (-1 = none). */
NOTA_API void nota_device_set_sidechain_source(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t source_track_id);
NOTA_API int32_t nota_device_sidechain_source(const NotaEngine* engine, int32_t track_id, int32_t device_index);
/* Whether a device can key off a sidechain source: 1 for the built-in Compressor (and the
 * other keyed built-ins, e.g. Nota Vocoder's modulator) and for hosted plugins that expose
 * a sidechain input bus (Phase C); 0 otherwise. */
NOTA_API int32_t nota_device_accepts_sidechain(const NotaEngine* engine, int32_t track_id, int32_t device_index);
/* Instrument sidechain ("React", Nota Flux): route a listening instrument to a source
 * track. source_track_id -1 clears it; get returns the current source (-1 = none);
 * accepts is 1 when the track's instrument listens (Nota Flux), 0 otherwise. */
NOTA_API void nota_track_set_instrument_sidechain_source(NotaEngine* engine, int32_t track_id, int32_t source_track_id);
NOTA_API int32_t nota_track_instrument_sidechain_source(const NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_track_instrument_accepts_sidechain(const NotaEngine* engine, int32_t track_id);
/* Sidechain shaping (Phase D): detector gain (dB), dry/wet mix (0..1), tap point
 * (0 = post-FX post-fader, 1 = pre-FX pre-fader). Getters return sane defaults. */
NOTA_API void nota_device_set_sidechain_gain(NotaEngine* engine, int32_t track_id, int32_t device_index, float gain_db);
NOTA_API float nota_device_sidechain_gain(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_device_set_sidechain_mix(NotaEngine* engine, int32_t track_id, int32_t device_index, float mix);
NOTA_API float nota_device_sidechain_mix(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_device_set_sidechain_tap_pre(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t pre);
NOTA_API int32_t nota_device_sidechain_tap_pre(const NotaEngine* engine, int32_t track_id, int32_t device_index);
/* Sidechain sub-sources (specs/050): a key may name one part of the source track's
 * instrument — a Drum Rack pad, an Instrument Rack chain (first level) or a Nota Rhythm voice.
 * Parts are addressed by their CURRENT index; the engine keeps a key on the same part through
 * reorder / insert / delete of the others. part -1 = the whole track. Pre on a part = before
 * its own inserts; Post = after its inserts and its gain / pan, before the instrument sums it.
 * A keyed part plays its key even while muted or solo-gated (it stays out of the mix). The
 * whole-track setters above clear the part. Getters report part -2 when the keyed part is gone
 * (the key is silent until an undo brings it back). */
/* Parts of the track's instrument (0 = none), and part `index`'s display name (the chain name,
 * else its instrument's): full UTF-8 length; copies up to cap-1 bytes + NUL when out is set. */
NOTA_API int32_t nota_track_part_count(const NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_track_part_name(
    const NotaEngine* engine, int32_t track_id, int32_t index, char* out, int32_t cap);
/* Set: 0 done, -1 bad address / part, -2 no free route (the key is left as it was).
 * Get: 0 done, -1 bad address; *out_source -1 = none. */
NOTA_API int32_t nota_device_set_sidechain_key(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t source_track_id, int32_t part);
NOTA_API int32_t nota_device_sidechain_key(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t* out_source, int32_t* out_part);
/* The same for an instrument's React key (Nota Flux) — always the Post tap. */
NOTA_API int32_t nota_track_set_instrument_sidechain_key(
    NotaEngine* engine, int32_t track_id, int32_t source_track_id, int32_t part);
NOTA_API int32_t nota_track_instrument_sidechain_key(
    const NotaEngine* engine, int32_t track_id, int32_t* out_source, int32_t* out_part);
/* The part of a rack chain child's key (save / load; addresses as nota_rack_chain_sidechain;
 * set it after nota_rack_chain_set_sidechain, which clears it). 0 = done, -1 not, -2 no free
 * route (the key is left as it was). nota_rack_chain_set_sidechain likewise returns -2 when its
 * source needs a route the pool can't give without pushing out another key's. */
NOTA_API int32_t nota_rack_chain_sidechain_part(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t slot, int32_t* out_part);
NOTA_API int32_t nota_rack_chain_set_sidechain_part(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t slot, int32_t part);
/* A chain child's whole key in one step — source, part (-1 whole track), tap, gain, mix — so
 * only the final key is checked against the route pool. 0 = done, -1 bad address / part, -2 no
 * free route (key and shaping left as they were). Project load restores rack keys with this. */
NOTA_API int32_t nota_rack_chain_set_sidechain_key(NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t slot, int32_t source_track, int32_t part, int32_t tap_pre, float gain_db, float mix);
/* The route pool whole tracks and parts share: its size (16), the routes free now, and whether
 * (source, part) already has one — a further key on it needs none. */
NOTA_API int32_t nota_sidechain_route_capacity(const NotaEngine* engine);
NOTA_API int32_t nota_sidechain_routes_free(const NotaEngine* engine);
NOTA_API int32_t nota_sidechain_route_in_use(const NotaEngine* engine, int32_t source_track_id, int32_t part);
/* Deterministic DSP self-test of the built-in EQ + Compressor: 1 = sane. */
NOTA_API int32_t nota_fx_selftest(void);
/* Runs the EQ cards' spectrum analyzer (specs/046) over `n` mono samples on a fixed clock,
   for tests: a frame every `hop` samples, `dt` seconds apart, from the first full window on.
   Writes each frame's 256-point curve (dB) into `curves` (max_frames × 256); returns the
   frames written. */
NOTA_API int32_t nota_spectrum_analyze_offline(
    const float* mono, int32_t n, double sample_rate, int32_t hop, double dt, float* curves, int32_t max_frames);

/* ---- Instrument Rack (nested container instrument) ----------------- */
/* A RackInstrument hosts N parallel chains (each an instrument + insert devices)
 * plus 8 macros. It lives on an instrument track; the calls below address into
 * it by (track_id, chain, dev, param). Rack-internal edits publish the rack's own
 * snapshot (thread-safe) and are outside engine undo in v1. Chain instruments are
 * built-in (kind 6=Volt by default, 2=Physical, …); chain devices are built-in (0..4). Chain
 * instrument params ride the normalized 0..1 plugin-param surface; chain device
 * params are native floats in [min,max]. Boolean queries return 1/0. */
NOTA_API int32_t nota_engine_add_instrument_rack_track(NotaEngine* engine);
/* Drum Rack: an Instrument Rack whose chains are pads (each triggered by one MIDI
 * note via nota_rack_set_chain_trigger_note). Starts empty; the UI adds pads. */
NOTA_API int32_t nota_engine_add_drum_rack_track(NotaEngine* engine);
/* Adds a Sampler chain loaded from `path` to the track's instrument rack (drum
 * pad / sampler chain). Returns the chain index or -1. Set its pad note with
 * nota_rack_set_chain_trigger_note. */
NOTA_API int32_t nota_rack_add_sampler_chain(
    NotaEngine* engine, int32_t track_id, const char* path, int32_t root_note, int32_t loop);
NOTA_API int32_t nota_rack_set_chain_sampler_sample(
    NotaEngine* engine, int32_t track_id, int32_t chain, const char* path, int32_t root_note);
/* Hosted plugins (VST3/AU) inside a rack: instrument as a new chain (instrument /
 * drum rack), or effect into a chain. catalog_index is the browser catalog entry. */
NOTA_API int32_t nota_rack_add_plugin_instrument_chain(NotaEngine* engine, int32_t track_id, int32_t catalog_index);
NOTA_API int32_t nota_rack_add_plugin_chain_device(
    NotaEngine* engine, int32_t track_id, int32_t chain, int32_t catalog_index);
NOTA_API int32_t nota_rackdev_add_plugin_chain_device(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t catalog_index);
NOTA_API int32_t nota_rack_chain_trigger_note(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API void nota_rack_set_chain_trigger_note(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t note);
/* Chain/pad display name. Empty means "use the chain instrument's own name"; a Drum
 * Rack pad holding a Sampler sets it to the sample (or kit voice) it plays. */
NOTA_API const char* nota_rack_chain_name(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API void nota_rack_set_chain_name(NotaEngine* engine, int32_t track_id, int32_t chain, const char* name);
NOTA_API int32_t nota_rackdev_chain_trigger_note(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API void nota_rackdev_set_chain_trigger_note(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t note);
NOTA_API int32_t nota_rack_chain_count(const NotaEngine* engine, int32_t track_id);
NOTA_API int32_t nota_rack_add_chain(NotaEngine* engine, int32_t track_id, int32_t inst_kind);
NOTA_API int32_t nota_rack_remove_chain(NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API int32_t nota_rack_set_chain_instrument(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t inst_kind);
NOTA_API int32_t nota_rack_chain_instrument_kind(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API const char* nota_rack_chain_instrument_name(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API int32_t nota_rack_chain_instrument_param_count(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API const char* nota_rack_chain_instrument_param_name(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t param);
NOTA_API const char* nota_rack_chain_instrument_param_id(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t param);
NOTA_API float nota_rack_chain_instrument_param_get(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t param);
NOTA_API void nota_rack_chain_instrument_param_set(
    NotaEngine* engine, int32_t track_id, int32_t chain, int32_t param, float normalized);
NOTA_API float nota_rack_chain_instrument_param_default(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t param);
// Chain-instrument telemetry: same semantics as nota_track_instrument_scope /
// _voice_count / nota_track_held_notes / nota_track_instrument_action.
NOTA_API int32_t nota_rack_chain_instrument_scope(
    const NotaEngine* engine, int32_t track_id, int32_t chain, float* out, int32_t max_n);
NOTA_API int32_t nota_rack_chain_instrument_voice_count(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API int32_t nota_rack_chain_instrument_held_notes(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t* out, int32_t max_n);
NOTA_API void nota_rack_chain_instrument_action(
    NotaEngine* engine, int32_t track_id, int32_t chain, int32_t id, int32_t iarg, float farg);
/* As nota_track_instrument_set_state_undoable, for a chain's instrument. */
NOTA_API int32_t nota_rack_chain_instrument_set_state_undoable(
    NotaEngine* engine, int32_t track_id, int32_t chain, const uint8_t* data, int32_t size);
/* A chain instrument's params have no undo target: after editing them, pass the state read
 * before (nota_rack_chain_instrument_get_state) and the edit becomes one undo step that swaps
 * the whole state. Joins an open undo group. Returns 1 when recorded. */
NOTA_API int32_t nota_rack_chain_instrument_record_state_undo(
    NotaEngine* engine, int32_t track_id, int32_t chain, const uint8_t* before, int32_t size);
/* Chain instrument GUI + preset (hosted plugins). */
NOTA_API void nota_rack_open_chain_instrument_editor(NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API void nota_rack_open_chain_device_editor(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev);
NOTA_API const char* nota_rack_chain_instrument_plugin_id(const NotaEngine* engine, int32_t track_id, int32_t chain);
/* Returns the state size in bytes or -1 if a plug-in fails to save. */
NOTA_API int32_t nota_rack_chain_instrument_get_state(
    const NotaEngine* engine, int32_t track_id, int32_t chain, uint8_t* out, int32_t capacity);
/* Built-in Sampler in a chain (0 / -1 if the chain instrument isn't a Sampler). */
NOTA_API int32_t nota_rack_chain_sampler_info(
    const NotaEngine* engine, int32_t track_id, int32_t chain, NotaSamplerInfo* out);
NOTA_API int32_t nota_rack_set_chain_sampler_root(
    NotaEngine* engine, int32_t track_id, int32_t chain, int32_t root_note);
NOTA_API float nota_rack_chain_sampler_play_position(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API int32_t nota_rack_chain_device_count(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API int32_t nota_rack_add_chain_device(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t device_kind);
NOTA_API int32_t nota_rack_remove_chain_device(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev);
NOTA_API int32_t nota_rack_move_chain_device(
    NotaEngine* engine, int32_t track_id, int32_t chain, int32_t from_index, int32_t to_index);
NOTA_API const char* nota_rack_chain_device_name(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev);
NOTA_API int32_t nota_rack_chain_device_builtin_kind(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev);
NOTA_API int32_t nota_rack_chain_device_param_count(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev);
NOTA_API const char* nota_rack_chain_device_param_name(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev, int32_t param);
NOTA_API float nota_rack_chain_device_param_min(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev, int32_t param);
NOTA_API float nota_rack_chain_device_param_max(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev, int32_t param);
NOTA_API float nota_rack_chain_device_param_get(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev, int32_t param);
NOTA_API void nota_rack_chain_device_param_set(
    NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev, int32_t param, float value);
NOTA_API void nota_rack_set_chain_device_bypassed(
    NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev, int32_t bypassed);
NOTA_API int32_t nota_rack_chain_device_bypassed(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t dev);
NOTA_API void nota_rack_set_chain_gain(NotaEngine* engine, int32_t track_id, int32_t chain, float v);
NOTA_API void nota_rack_set_chain_pan(NotaEngine* engine, int32_t track_id, int32_t chain, float v);
NOTA_API void nota_rack_set_chain_mute(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t b);
NOTA_API void nota_rack_set_chain_solo(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t b);
NOTA_API float nota_rack_chain_gain(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API float nota_rack_chain_pan(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API int32_t nota_rack_chain_mute(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API int32_t nota_rack_chain_solo(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API float nota_rack_macro_get(const NotaEngine* engine, int32_t track_id, int32_t macro);
NOTA_API void nota_rack_macro_set(NotaEngine* engine, int32_t track_id, int32_t macro, float v);
/* Macro-mapping targets beside a chain's instrument (-1) and audio devices (>= 0), for every
 * rack's add_macro_mapping (specs/040): NOTA_RACK_CONTROL drives a rack-level control
 * (param 0 = the Select-mode selector, 0..1; the chain argument is ignored), and
 * NOTA_RACK_MIDI_DEVICE_BASE - j drives the chain's MIDI effect j (param = its generic index). */
#define NOTA_RACK_CONTROL (-3)
#define NOTA_RACK_MIDI_DEVICE_BASE (-1000)
/* Add a macro mapping. device_index -1 targets the chain's instrument (param is
 * a plugin-param index); >= 0 targets that device (param is a generic index); see
 * NOTA_RACK_CONTROL / NOTA_RACK_MIDI_DEVICE_BASE for the others.
 * range_min/max are in the target's own units. A target belongs to one macro: mapping a
 * target that is already mapped moves that mapping to `macro` (range and curve kept) and
 * returns its index. Returns the mapping index or <0. */
NOTA_API int32_t nota_rack_add_macro_mapping(NotaEngine* engine, int32_t track_id, int32_t macro, int32_t chain,
    int32_t device_index, int32_t param_index, float range_min, float range_max);
NOTA_API int32_t nota_rack_mapping_count(const NotaEngine* engine, int32_t track_id);
/* Copies a chain right after itself (children with all their state, controls, and copies of
 * its macro mappings), one undo step. Returns the new chain index or <0. */
NOTA_API int32_t nota_rack_duplicate_chain(NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API int32_t nota_rackdev_duplicate_chain(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
/* Rack chain devices on the shared device clipboard (specs/042) — the one nota_track_copy_device /
 * nota_track_paste_device use, so a copy pastes across the track chain and every rack chain.
 * device_index addresses the rack as the other nota_rackdev_* calls do (−1 the track's Instrument
 * or Drum Rack, >= 0 an Audio Effect Rack, −1000 − mi the MIDI Effect Rack at MIDI effect index mi,
 * NOTA_RACK_NESTED_BASE − chain a nested Drum Rack). Each edit is one undo step.
 * copy: 1 = copied, 0 = no such device.
 * paste: a fresh clone at at_index (−1 = the end); the new index, or −1 nothing to paste / bad
 *   address, −2 the clipboard holds the other family or the rack has no such section, −3 a rack
 *   inside a rack, −5 a MIDI effect past the Instrument Rack's first 16 chains. A pasted audio
 *   effect loses its sidechain key (see nota_device_clipboard_sidechain).
 * duplicate: a clone right after the device, the clipboard untouched; new index or < 0.
 * move_to: to the end of to_chain's matching section of the same rack, macro mappings and all;
 *   new index, −1 bad address / the same chain, −5 as above. */
NOTA_API int32_t nota_rackdev_chain_device_copy(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t index);
NOTA_API int32_t nota_rackdev_chain_midi_copy(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t index);
NOTA_API int32_t nota_rackdev_chain_device_paste(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t at_index);
NOTA_API int32_t nota_rackdev_chain_midi_paste(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t at_index);
/* Several devices on the clipboard into chain `chain` (specs/044): the MIDI effects at midi_at,
 * the audio effects at fx_at (-1 = the end of the section), what the chain can't take skipped
 * (an instrument, a rack, a non-built-in MIDI effect), keys dropped; one undo step. Returns the
 * number pasted (>= 0) with the skipped count and the first new index per section (-1 none),
 * or -1 bad address / empty clipboard, -3 a clone failed. */
NOTA_API int32_t nota_rackdev_chain_paste_devices(NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t midi_at, int32_t fx_at, int32_t* out_skipped, int32_t* out_first_midi,
    int32_t* out_first_fx);
NOTA_API int32_t nota_rackdev_chain_device_duplicate(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t index);
NOTA_API int32_t nota_rackdev_chain_midi_duplicate(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t index);
NOTA_API int32_t nota_rackdev_chain_device_move_to(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t index, int32_t to_chain);
NOTA_API int32_t nota_rackdev_chain_midi_move_to(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t index, int32_t to_chain);
/* One undo step for the in-place edits that follow on any rack (a fader drag, a mode or switch
 * change): the rack is forked now, keeping its children and held notes. device_index as above.
 * 1 = done. */
NOTA_API int32_t nota_rackdev_checkpoint(NotaEngine* engine, int32_t track_id, int32_t device_index);
/* A chain's identity while chains are added, removed or reordered and its instrument is edited:
 * the same value until the chain's instrument is swapped for another; 0 for no chain. Compare it,
 * don't decode it. */
NOTA_API int64_t nota_rackdev_chain_id(const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
/* Load an audio file into chain `chain`'s Nota Grain (kind 10) with its root note; one undo step.
 * NOTA_OK, or NOTA_ERR_INVALID_ARG when the chain holds no Grain or the file can't be decoded. */
NOTA_API NotaResult nota_rackdev_chain_grain_set_sample(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, const char* path, int32_t root_note);
/* 1 and the Grain's sample id/root note in `out`, or 0 when the chain holds no Nota Grain. */
NOTA_API int32_t nota_rackdev_chain_grain_info(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, NotaSamplerInfo* out);
/* 1 when the clipboard holds an audio effect keyed from another track. */
NOTA_API int32_t nota_device_clipboard_sidechain(const NotaEngine* engine);
/* Instrument Rack mono (specs/040): one note at a time, last-note priority; the rack's glide
 * (nota_rack_set_glide, 0..1 = 0..500 ms) bends each new note from the previous pitch on chain
 * instruments that take per-note bend. Off by default. */
NOTA_API void nota_rack_set_mono(NotaEngine* engine, int32_t track_id, int32_t on);
NOTA_API int32_t nota_rack_mono(const NotaEngine* engine, int32_t track_id);
/* Fills the out params for mapping `index`; returns 1 on success, 0 otherwise. */
NOTA_API int32_t nota_rack_mapping_info(const NotaEngine* engine, int32_t track_id, int32_t index, int32_t* macro,
    int32_t* chain, int32_t* device_index, int32_t* param_index, float* range_min, float* range_max);
NOTA_API int32_t nota_rack_remove_mapping(NotaEngine* engine, int32_t track_id, int32_t index);
/* Instrument-Rack extras (mockup 2p): key/velocity zones, per-chain meter, named
   macros, rack output (volume/glide), macro-map range/curve editing. */
NOTA_API void nota_rack_chain_zone(const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t* key_lo,
    int32_t* key_hi, int32_t* vel_lo, int32_t* vel_hi);
NOTA_API void nota_rack_set_chain_zone(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t key_lo,
    int32_t key_hi, int32_t vel_lo, int32_t vel_hi);
NOTA_API float nota_rack_chain_meter(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API const char* nota_rack_macro_name(const NotaEngine* engine, int32_t track_id, int32_t macro);
NOTA_API void nota_rack_set_macro_name(NotaEngine* engine, int32_t track_id, int32_t macro, const char* name);
NOTA_API float nota_rack_volume(const NotaEngine* engine, int32_t track_id);
NOTA_API void nota_rack_set_volume(NotaEngine* engine, int32_t track_id, float v);
NOTA_API float nota_rack_glide(const NotaEngine* engine, int32_t track_id);
NOTA_API void nota_rack_set_glide(NotaEngine* engine, int32_t track_id, float v);
NOTA_API int32_t nota_rack_set_mapping_range(
    NotaEngine* engine, int32_t track_id, int32_t index, float range_min, float range_max);
NOTA_API int32_t nota_rack_mapping_curve(const NotaEngine* engine, int32_t track_id, int32_t index);
NOTA_API int32_t nota_rack_set_mapping_curve(NotaEngine* engine, int32_t track_id, int32_t index, int32_t curve);

/* ---- Drum Rack per-pad shaping + kit-level timing ------------------------
 * choke: 0 = none, 1..8 monophonic choke group; tune: pad transpose in
 * semitones (-48..+48); decay: 0..1 pad amp VCA (1 = sustain). swing/humanize
 * are kit-level 0..1. All addressed by the drum rack's own track (di = -1). */
NOTA_API void nota_rack_set_chain_choke(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t group);
NOTA_API int32_t nota_rack_chain_choke(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API void nota_rack_set_chain_tune(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t semitones);
NOTA_API int32_t nota_rack_chain_tune(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API void nota_rack_set_chain_decay(NotaEngine* engine, int32_t track_id, int32_t chain, float v);
NOTA_API float nota_rack_chain_decay(const NotaEngine* engine, int32_t track_id, int32_t chain);
NOTA_API void nota_rack_set_swing(NotaEngine* engine, int32_t track_id, float v);
NOTA_API float nota_rack_swing(const NotaEngine* engine, int32_t track_id);
NOTA_API void nota_rack_set_humanize(NotaEngine* engine, int32_t track_id, float v);
NOTA_API float nota_rack_humanize(const NotaEngine* engine, int32_t track_id);

/* ---- Racks inside racks (specs/041) -----------------------------------------------
 * One level only: a chain of a track's Instrument Rack may hold a Drum Rack (inst_kind 4),
 * addressed by every nota_rackdev_* call as device_index NOTA_RACK_NESTED_BASE − chain.
 * Nota Mosaic (inst_kind 17) may be any instrument chain's instrument. The calls below are
 * the nota_rack_* surface a Drum Rack card needs, for any rack address. */
#define NOTA_RACK_NESTED_BASE (-100000)
NOTA_API int32_t nota_rackdev_add_sampler_chain(
    NotaEngine* engine, int32_t track_id, int32_t device_index, const char* path, int32_t root_note, int32_t loop);
NOTA_API int32_t nota_rackdev_set_chain_sampler_sample(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, const char* path, int32_t root_note);
NOTA_API int32_t nota_rackdev_add_plugin_instrument_chain(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t catalog_index);
NOTA_API const char* nota_rackdev_chain_name(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API void nota_rackdev_set_chain_name(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, const char* name);
NOTA_API int32_t nota_rackdev_chain_choke(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API void nota_rackdev_set_chain_choke(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t group);
NOTA_API int32_t nota_rackdev_chain_tune(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API void nota_rackdev_set_chain_tune(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t semitones);
NOTA_API float nota_rackdev_chain_decay(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API void nota_rackdev_set_chain_decay(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, float v);
NOTA_API float nota_rackdev_swing(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_rackdev_set_swing(NotaEngine* engine, int32_t track_id, int32_t device_index, float v);
NOTA_API float nota_rackdev_humanize(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_rackdev_set_humanize(NotaEngine* engine, int32_t track_id, int32_t device_index, float v);
NOTA_API int32_t nota_rackdev_chain_sampler_info(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, NotaSamplerInfo* out);
NOTA_API int32_t nota_rackdev_set_chain_sampler_root(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t root_note);
NOTA_API float nota_rackdev_chain_sampler_play_position(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API const char* nota_rackdev_chain_instrument_param_id(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t param);
NOTA_API float nota_rackdev_chain_instrument_param_default(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t param);
NOTA_API int32_t nota_rackdev_chain_instrument_scope(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, float* out, int32_t max_n);
NOTA_API int32_t nota_rackdev_chain_instrument_voice_count(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API int32_t nota_rackdev_chain_instrument_held_notes(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t* out, int32_t max_n);
NOTA_API void nota_rackdev_chain_instrument_action(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t id, int32_t iarg, float farg);
NOTA_API int32_t nota_rackdev_chain_instrument_record_state_undo(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, const uint8_t* before, int32_t size);
NOTA_API int32_t nota_rackdev_chain_instrument_set_state_undoable(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, const uint8_t* data, int32_t size);
NOTA_API void nota_rackdev_open_chain_instrument_editor(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API const char* nota_rackdev_chain_instrument_plugin_id(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
/* Returns the state size in bytes or -1 if a plug-in fails to save. */
NOTA_API int32_t nota_rackdev_chain_instrument_get_state(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, uint8_t* out, int32_t capacity);
/* Nota Mosaic in a chain, as nota_track_mosaic_*: set_program with undoable = 1 is one undo
 * step (a fresh Mosaic swaps in), 0 a live edit in place; 1 / 0 = not a Mosaic chain. */
NOTA_API int32_t nota_rackdev_chain_mosaic_set_program(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, const char* text_utf8, int32_t undoable);
NOTA_API int32_t nota_rackdev_chain_mosaic_program(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, char* out, int32_t cap);
NOTA_API int32_t nota_rackdev_chain_mosaic_status(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, NotaMosaicStatus* out);
NOTA_API int64_t nota_rackdev_chain_mosaic_zone_sample_id(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t zone);

/* ---- Audio Effect Rack (a RackDevice in a track's device chain) ----------
 * Same rack surface as nota_rack_* but addressed by a device_index (the rack
 * device's position in the track chain). Its chains are effects-only, so the
 * chain-instrument calls report "no instrument". Add one via
 * nota_track_add_builtin_device(kind 5). */
NOTA_API int32_t nota_rackdev_chain_count(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API int32_t nota_rackdev_add_chain(NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t inst_kind);
NOTA_API int32_t nota_rackdev_remove_chain(NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API int32_t nota_rackdev_set_chain_instrument(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t inst_kind);
NOTA_API int32_t nota_rackdev_chain_instrument_kind(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API const char* nota_rackdev_chain_instrument_name(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API int32_t nota_rackdev_chain_instrument_param_count(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API const char* nota_rackdev_chain_instrument_param_name(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t param);
NOTA_API float nota_rackdev_chain_instrument_param_get(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t param);
NOTA_API void nota_rackdev_chain_instrument_param_set(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t param, float normalized);
NOTA_API int32_t nota_rackdev_chain_device_count(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API int32_t nota_rackdev_add_chain_device(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t device_kind);
NOTA_API int32_t nota_rackdev_remove_chain_device(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev);
NOTA_API int32_t nota_rackdev_move_chain_device(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t from_index, int32_t to_index);
NOTA_API const char* nota_rackdev_chain_device_name(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev);
NOTA_API int32_t nota_rackdev_chain_device_builtin_kind(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev);
NOTA_API void nota_rackdev_open_chain_device_editor(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev);
NOTA_API int32_t nota_rackdev_chain_device_param_count(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev);
NOTA_API const char* nota_rackdev_chain_device_param_name(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, int32_t param);
NOTA_API float nota_rackdev_chain_device_param_min(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, int32_t param);
NOTA_API float nota_rackdev_chain_device_param_max(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, int32_t param);
NOTA_API float nota_rackdev_chain_device_param_get(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, int32_t param);
NOTA_API void nota_rackdev_chain_device_param_set(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, int32_t param, float value);
/* Hosted effect parameters use normalized values. Call on the control thread. A missing or
   unloaded effect has zero parameters. Invalid reads return an empty name or zero. */
NOTA_API int32_t nota_rackdev_chain_device_plugin_param_count(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev);
NOTA_API const char* nota_rackdev_chain_device_plugin_param_name(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, int32_t param);
NOTA_API float nota_rackdev_chain_device_plugin_param_get(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, int32_t param);
/* Clamps finite values to [0, 1]. Returns NOTA_ERR_INVALID_ARG when an edit cannot be applied. */
NOTA_API NotaResult nota_rackdev_chain_device_plugin_param_set(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, int32_t param, float value);
NOTA_API void nota_rackdev_set_chain_device_bypassed(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, int32_t bypassed);
NOTA_API int32_t nota_rackdev_chain_device_bypassed(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev);
// Chain-device telemetry (device_index -1 = the track's Instrument Rack): same semantics
// as nota_device_gain_reduction / _scope / _layer_wave / _text / _action.
NOTA_API float nota_rackdev_chain_device_gain_reduction(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev);
NOTA_API int32_t nota_rackdev_chain_device_scope(const NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t dev, float* out, int32_t max_samples);
NOTA_API int32_t nota_rackdev_chain_device_layer_wave(const NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t dev, int32_t layer, float* out, int32_t max_samples);
NOTA_API int32_t nota_rackdev_chain_device_text(const NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t dev, int32_t id, char* out, int32_t cap);
/* Copies up to capacity bytes. Returns the required byte count, even when out is null,
 * or -1 if a plug-in fails to save. */
NOTA_API int32_t nota_rackdev_chain_device_get_state(const NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t dev, uint8_t* out, int32_t capacity);
/* Restore an effect's state blob on the control thread. An empty blob clears optional state. */
NOTA_API NotaResult nota_rackdev_chain_device_set_state(NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t dev, const uint8_t* data, int32_t size);
NOTA_API void nota_rackdev_chain_device_action(NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t dev, int32_t id, int32_t iarg, float farg);
NOTA_API NotaResult nota_rackdev_chain_device_load_file(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, const char* path);
NOTA_API void nota_rackdev_set_chain_gain(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, float v);
NOTA_API void nota_rackdev_set_chain_pan(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, float v);
NOTA_API void nota_rackdev_set_chain_mute(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t b);
NOTA_API void nota_rackdev_set_chain_solo(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t b);
NOTA_API float nota_rackdev_chain_gain(const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API float nota_rackdev_chain_pan(const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API int32_t nota_rackdev_chain_mute(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API int32_t nota_rackdev_chain_solo(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API float nota_rackdev_macro_get(const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t macro);
NOTA_API void nota_rackdev_macro_set(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t macro, float v);
NOTA_API int32_t nota_rackdev_add_macro_mapping(NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t macro, int32_t chain, int32_t target_device, int32_t param_index, float range_min, float range_max);
NOTA_API int32_t nota_rackdev_mapping_count(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API int32_t nota_rackdev_mapping_info(const NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t index, int32_t* macro, int32_t* chain, int32_t* target_device, int32_t* param_index, float* range_min,
    float* range_max);
NOTA_API int32_t nota_rackdev_remove_mapping(NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t index);

/* Audio Effect Rack: rack-out (gain / dry-wet), routing (mode 0 Parallel / 1 Series
 * / 2 Select), PDC toggle, chain selector (manual + follow-input + live position),
 * per-chain meter, chain-select zone (velLo..velHi 0..127), macro names and mapping
 * range/curve — all addressed by the rack device's deviceIndex. */
NOTA_API float nota_rackdev_chain_meter(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain);
NOTA_API void nota_rackdev_chain_zone(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t* velLo, int32_t* velHi);
NOTA_API void nota_rackdev_set_chain_zone(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t velLo, int32_t velHi);
NOTA_API const char* nota_rackdev_macro_name(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t macro);
NOTA_API void nota_rackdev_set_macro_name(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t macro, const char* name);
NOTA_API int32_t nota_rackdev_set_mapping_range(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t index, float range_min, float range_max);
NOTA_API int32_t nota_rackdev_mapping_curve(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t index);
NOTA_API int32_t nota_rackdev_set_mapping_curve(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t index, int32_t curve);
NOTA_API float nota_rackdev_volume(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_rackdev_set_volume(NotaEngine* engine, int32_t track_id, int32_t device_index, float v);
NOTA_API int32_t nota_rackdev_mode(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_rackdev_set_mode(NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t mode);
NOTA_API float nota_rackdev_drywet(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_rackdev_set_drywet(NotaEngine* engine, int32_t track_id, int32_t device_index, float v);
NOTA_API int32_t nota_rackdev_pdc(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_rackdev_set_pdc(NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t on);
NOTA_API float nota_rackdev_chain_select(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_rackdev_set_chain_select(NotaEngine* engine, int32_t track_id, int32_t device_index, float v);
NOTA_API int32_t nota_rackdev_sel_follow(const NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API void nota_rackdev_set_sel_follow(NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t on);
NOTA_API float nota_rackdev_live_selector(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* Open/close a hosted plugin's native GUI in a separate window (M3-4, FR-35).
 * device_index < 0 targets the track's instrument; >= 0 targets that effect in
 * the chain. No-op for built-in instruments. Call from the UI/main thread. */
NOTA_API NotaResult nota_plugin_open_editor(NotaEngine* engine, int32_t track_id, int32_t device_index);
NOTA_API NotaResult nota_plugin_close_editor(NotaEngine* engine, int32_t track_id, int32_t device_index);
/* 1 while the plugin's editor window is on screen, else 0 (never opened, hidden by its close
 * button, failed to open, or not a hosted plugin). Call from the UI/main thread. */
NOTA_API int32_t nota_plugin_editor_is_open(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* Plug-ins that work on a track's clips through ARA (specs/155). Such a plug-in on an audio
 * track gets the track's clips and usually plays them itself, with the edits made in its editor.
 * Message thread. */
typedef struct NotaAraInfo {
    int32_t capable;      /* 1 = the plug-in supports ARA in a format Nota offers it for */
    int32_t has_document; /* 1 = it has this track's clips; one device per audio track can */
    int32_t plays_clips;  /* 1 = and plays them, 0 = it still processes the track's sound */
    int32_t can_stretch;
    int32_t shares_notes;
    int32_t clips;
    int32_t analysing;     /* clips it still analyses */
    int32_t edits_unsaved; /* 1 = it failed to store its edits in the last state read: that has older ones, or none */
} NotaAraInfo;
typedef struct NotaAraClipInfo {
    int32_t version;   /* the edited version the clip has, 0 = none; parts of one clip share it */
    int32_t state;     /* 0 as recorded, 1 analysing, 2 played by the plug-in, 3 couldn't be read */
    float progress;    /* 0..1 while analysing */
    int32_t stretches; /* 1 = the plug-in follows the clip's warp */
    int32_t plays;     /* 1 = the track has a plug-in that is on and plays clips */
} NotaAraClipInfo;
typedef struct NotaAraNote {
    double start_beat; /* from the clip's start */
    double length_beats;
    int32_t pitch;
    float velocity;
} NotaAraNote;
/* The track's device that has its clips, -1 for none. */
NOTA_API int32_t nota_ara_device(const NotaEngine* engine, int32_t track_id);
NOTA_API NotaResult nota_ara_info(const NotaEngine* engine, int32_t track_id, int32_t device_index, NotaAraInfo* out);
NOTA_API NotaResult nota_ara_clip_info(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, NotaAraClipInfo* out);
/* The notes the plug-in found in the clip, with its edits. Writes up to `capacity`, returns how
 * many there are. */
NOTA_API int32_t nota_ara_clip_notes(
    const NotaEngine* engine, int32_t track_id, int32_t clip_index, NotaAraNote* out, int32_t capacity);
/* Clips in the whole project still being analysed: an export or a freeze waits for them. */
NOTA_API int32_t nota_ara_pending(const NotaEngine* engine);
/* Counts up when something the clips show changes. */
NOTA_API int32_t nota_ara_revision(const NotaEngine* engine);
/* Selects the clip in the plug-in's editor. */
NOTA_API NotaResult nota_ara_show_clip(NotaEngine* engine, int32_t track_id, int32_t clip_index);
/* The edited version a clip or a take has, for project files. The edits themselves are in the
 * plug-in's state. Restoring makes no undo step. */
NOTA_API int32_t nota_ara_clip_version(const NotaEngine* engine, int32_t track_id, int32_t clip_index);
NOTA_API NotaResult nota_ara_restore_clip_version(
    NotaEngine* engine, int32_t track_id, int32_t clip_index, int32_t version);
NOTA_API int32_t nota_ara_take_version(const NotaEngine* engine, int32_t track_id, int32_t take_id);
NOTA_API NotaResult nota_ara_restore_take_version(
    NotaEngine* engine, int32_t track_id, int32_t take_id, int32_t version);
/* The plug-in's editor inside a native window of the app (HWND, NSView), in that window's pixels.
 * Closes the plug-in's own window, and opening that one closes this. Fails where a plug-in can't
 * be shown in another window. width/height: what is asked for in, what the editor took out; 0 in
 * resize only reads the size. clip shows only that part of the parent window. */
NOTA_API NotaResult nota_ara_editor_attach(
    NotaEngine* engine, int32_t track_id, int32_t device_index, void* parent_window, int32_t* width, int32_t* height);
NOTA_API NotaResult nota_ara_editor_resize(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t* width, int32_t* height);
NOTA_API NotaResult nota_ara_editor_clip(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t x, int32_t y, int32_t width, int32_t height);
NOTA_API void nota_ara_editor_detach(NotaEngine* engine, int32_t track_id, int32_t device_index);

/* The computer keyboard over plug-in editor windows (#221). The app names the keys it plays
 * with (note map, octave, velocity) by key code: a character key's character ('A'-'Z',
 * '0'-'9', punctuation), a named key's AppKit code (F1 = 0xF704 ... F24, arrows 0xF700-0xF703,
 * Home 0xF729, End 0xF72B, Page Up / Down 0xF72C / 0xF72D, forward delete 0xF728, backspace
 * 0x7F, Return '\r', Tab '\t', Esc 0x1B, Space ' '). An editor window hands those keys to the
 * app instead of the plug-in. drain moves up to `max` queued presses (down = 1) and releases
 * (down = 0), oldest first, into the arrays and returns how many; push queues one as an
 * editor window would (tests). UI/main thread. */
NOTA_API void nota_editor_keys_set_claimed(const int32_t* codes, int32_t count);
NOTA_API int32_t nota_editor_keys_drain(int32_t* out_codes, uint8_t* out_down, int32_t max);
NOTA_API void nota_editor_keys_push(int32_t code, int32_t down);

/* Opaque plug-in state for project save/restore on the message thread. Both getters
 * return the required byte count and copy the full blob if it fits. Pass out=NULL
 * to query the size. An empty state returns 0. If any plug-in fails to save,
 * including inside a rack, the getter returns -1 and leaves out untouched. */
NOTA_API int32_t nota_plugin_get_state(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, uint8_t* out, int32_t capacity);
/* State capture for project comparison. Rack blobs omit embedded editor pictures. */
NOTA_API int32_t nota_plugin_get_state_without_previews(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, uint8_t* out, int32_t capacity);
NOTA_API NotaResult nota_plugin_set_state(
    NotaEngine* engine, int32_t track_id, int32_t device_index, const uint8_t* data, int32_t size);

/* Editor preview (specs/046): a small JPEG of a hosted plug-in's own window, captured when
 * the window is hidden; the Devices panel draws it behind the plug-in card. Kept on the
 * device, so it follows moves, copies and undo. get writes up to `capacity` bytes into
 * `out` (out=NULL queries the size) and returns the full size, 0 when there is none. set
 * replaces it with a copy of `data` (size 0 clears) — project load; NOTA_ERR_INVALID_ARG for
 * an unknown device, a negative size or one over 4 MB. serial changes whenever the preview
 * does (0 = none), so the UI can poll it cheaply. UI thread. */
NOTA_API int32_t nota_plugin_preview_get(
    const NotaEngine* engine, int32_t track_id, int32_t device_index, uint8_t* out, int32_t capacity);
NOTA_API NotaResult nota_plugin_preview_set(
    NotaEngine* engine, int32_t track_id, int32_t device_index, const uint8_t* data, int32_t size);
NOTA_API int32_t nota_plugin_preview_serial(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* Device bypass (M3-6, FR-37). When bypassed, the effect is skipped in the
 * render chain (buffer passes through untouched). device_index -1 is the track's
 * instrument (#148): switched off, it fades out over one block, releases its voices
 * and is no longer rendered; its MIDI effects and audio effects keep running. */
NOTA_API NotaResult nota_track_set_device_bypassed(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t bypassed);
NOTA_API int32_t nota_track_device_bypassed(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* Auto-sleep policy for hosted plugins and instruments (Phase 2).
 * AUTO wakes automatically on MIDI, audio, sidechain, or parameter changes and
 * sleeps once silent past the declared tail length + hangover. NEVER keeps the
 * device rendering every block (e.g. free-running generators or noise units). */
typedef enum NotaPluginSleepMode { NOTA_PLUGIN_SLEEP_AUTO = 0, NOTA_PLUGIN_SLEEP_NEVER = 1 } NotaPluginSleepMode;

/* Controls auto-sleep policy for a device or instrument (device_index == -1 targets the
 * track's instrument; >= 0 targets an insert device). Lock-free across the audio thread. */
NOTA_API NotaResult nota_plugin_set_sleep_mode(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t mode);
NOTA_API int32_t nota_plugin_sleep_mode(const NotaEngine* engine, int32_t track_id, int32_t device_index);
/* Device-free selftest verifying open editors hold SilenceGate and audio/rack paths active. 0 = pass. */
NOTA_API int32_t nota_engine_plugin_editor_sleep_selftest(int32_t catalog_index);

/* Device fold (specs/022): a view flag the Devices panel draws as a narrow strip. Saved with
 * the project, never read by the audio thread. Kept on the device, so it follows moves and
 * undo/redo. device_index -1 = the track's instrument. Out of range: set is a no-op, get
 * returns 0. Message thread. */
NOTA_API void nota_track_set_device_folded(NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t folded);
NOTA_API int32_t nota_track_device_folded(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* Plugin delay compensation (M3-7, FR-38). Total reported latency of a track's
 * chain (instrument + effects), in samples; the engine delays other tracks to
 * match the highest so they stay aligned. */
NOTA_API int32_t nota_track_latency_samples(const NotaEngine* engine, int32_t track_id);
/* Deterministic self-test of the compensation delay line: returns 1 if an
 * impulse emerges at exactly the requested delay, else 0. */
NOTA_API int32_t nota_pdc_selftest(void);

/* Level meters (M6-2, FR-12). Fill `out` with the track's / master's post-fader
 * peak + RMS over the last processed block. track_meter returns 0 for an unknown
 * track id, else 1; master_meter always succeeds. Poll from the UI (~30 Hz). */
NOTA_API int32_t nota_engine_track_meter(const NotaEngine* engine, int32_t track_id, NotaMeter* out);
NOTA_API int32_t nota_engine_read_track_meters(
    const NotaEngine* engine, NotaTrackMeterEntry* out_entries, int32_t capacity);
NOTA_API NotaResult nota_engine_master_meter(const NotaEngine* engine, NotaMeter* out);

/* Cue (specs/089): a private mix for the performer on its own output pair (see
 * nota_audio_set_output_routing). Any number of tracks — audio, instrument, group or return —
 * can be in Cue; each adds its signal after its devices and before its fader, pan, mute and
 * solo. A muted cued track is heard in Cue only. Cue never changes Main, a recording or a
 * bounce. get_cue: 1 / 0, -1 for no such track. */
NOTA_API NotaResult nota_track_set_cue(NotaEngine* engine, int32_t track_id, int32_t on);
NOTA_API int32_t nota_track_get_cue(const NotaEngine* engine, int32_t track_id);
/* Cue level: linear gain 0 … 2 (+6 dB), default 1. */
NOTA_API NotaResult nota_engine_set_cue_volume(NotaEngine* engine, float gain);
NOTA_API float nota_engine_cue_volume(const NotaEngine* engine);
/* Cue meter, after the Cue level. */
NOTA_API NotaResult nota_engine_cue_meter(const NotaEngine* engine, NotaMeter* out);
/* Where the metronome and count-in clicks go: 0 Main (default, through the master chain as
 * before), 1 Cue (past the master chain and fader, at the Cue level), 2 both. */
NOTA_API NotaResult nota_transport_set_click_destination(NotaEngine* engine, int32_t dest);
NOTA_API int32_t nota_transport_click_destination(const NotaEngine* engine);
/* Click level: linear gain 0 … 2, default 1 (the click as it always sounded). */
NOTA_API NotaResult nota_transport_set_click_volume(NotaEngine* engine, float gain);

/* ---- Offline render (tests / export) ------------------------------------- */
/* Switches hosted plug-ins between realtime and offline processing modes
 * (VST3 kOffline, AU kAudioUnitProperty_OfflineRender, VST2 kVstProcessLevelOffline).
 * Pass sampleRate > 0 to combine the mode change with a sample-rate prepare in one
 * pass, or 0 to keep the current rate. The audio backend must be stopped first
 * (returns NOTA_ERR_ALREADY_RUNNING otherwise). */
NOTA_API NotaResult nota_engine_set_offline_render(NotaEngine* engine, int32_t offline, double sampleRate);

/* Renders `frames` of interleaved stereo into out (length >= 2*frames) without
 * an audio device. Uses the engine's current sample rate. */
NOTA_API NotaResult nota_engine_render_offline(NotaEngine* engine, float* out, int32_t frames);

/* As above, but renders at `sampleRate` (used by WAV export / M6-4). Sets the
 * transport sample rate first, so the audio backend MUST be stopped before
 * calling — otherwise the audio thread and this call race on transport state. */
NOTA_API NotaResult nota_engine_render_offline_at(NotaEngine* engine, float* out, int32_t frames, double sampleRate);

/* Renders one block exactly as the audio device callback does (a real-time deadline, not
 * a bounce: the render threads join only when one thread can't keep up), without a
 * device. For tests and benchmarks that pace blocks like a callback; call
 * nota_engine_render_offline_at once first to prepare the nodes at a rate. The device
 * must be stopped (NOTA_ERR_ALREADY_RUNNING otherwise). */
NOTA_API NotaResult nota_engine_render_device_block(NotaEngine* engine, float* out, int32_t frames);
/* The same, rendering the Cue bus (specs/089) into `cue_out` too (stereo; may be null). */
NOTA_API NotaResult nota_engine_render_device_block_cue(
    NotaEngine* engine, float* main_out, float* cue_out, int32_t frames);

/* ---- Audio file encoders (export) -----------------------------------------
 * Streaming FLAC / MP3 writers behind the same ABI as the offline render above:
 * the managed exporter pulls render chunks and streams them through one of
 * these handles instead of the WAV writer. Encoding is offline-only — it never
 * touches the audio thread (AR-6); call from the export background thread with
 * the audio backend stopped, like render_offline_at.
 *
 * Lifecycle: open (null on failure) → any number of writes → close (flush,
 * finish, free) on success, or discard (free without finishing) on failure —
 * the caller then deletes the partial file. One handle per output file,
 * single-threaded use; close/discard exactly once. */

/* Opaque encoder handle. */
typedef struct NotaEncoder NotaEncoder;

/* Opens a FLAC file for streaming stereo encode (bits = 16 or 24). dither != 0
 * adds ±1-LSB TPDF dither on the float→int conversion, 16-bit only — the same
 * rule as the WAV writer. Compression level is the library default (5).
 * Returns NULL on failure (bad path, unsupported bits). */
NOTA_API NotaEncoder* nota_encoder_open_flac(
    const char* path, int32_t sampleRate, int32_t bitsPerSample, int32_t dither);

/* Opens an MP3 file for streaming stereo encode at a constant bitrate
 * (bitrateKbps = 128 / 192 / 256 / 320). The format carries 44100 or 48000
 * only — other rates are rejected with NULL. Encoder delay/padding (~50 ms)
 * is inherent to MP3; the LAME gapless tag is written so capable players
 * compensate. Returns NULL on failure. */
NOTA_API NotaEncoder* nota_encoder_open_mp3(const char* path, int32_t sampleRate, int32_t bitrateKbps);

/* Encodes `frames` of interleaved stereo floats (samples length >= 2*frames,
 * nominally in [-1, 1]). Chunk size is the caller's choice; the encoder
 * buffers internally. On failure the encoder latches the error: further
 * writes are no-ops and close reports it. */
NOTA_API NotaResult nota_encoder_write(NotaEncoder* enc, const float* samples, int32_t frames);

/* Flushes and finishes the stream (FLAC seektable/MD5 finalization, LAME
 * flush + gapless tag), closes the file and frees the handle. Returns the
 * final status; the handle is gone either way. */
NOTA_API NotaResult nota_encoder_close(NotaEncoder* enc);

/* Frees an errored or abandoned encoder WITHOUT finishing the stream. The
 * partial output file is left on disk — the caller owns the path and removes
 * it. NULL is a no-op. */
NOTA_API void nota_encoder_discard(NotaEncoder* enc);

/* ---- Plugin hosting spike (M3-0) ----------------------------------------- */
/* Initialises JUCE's GUI subsystem on the calling thread and opens a small test
 * window. Purpose: verify a JUCE message loop coexists with the host app's run
 * loop (Avalonia's NSApp) — the main integration risk for M3 (see
 * ARCHITECTURE.md § Plugin hosting). MUST be called from the main/UI thread. JUCE init
 * is idempotent; repeated calls just re-show the window. Temporary entry point. */
NOTA_API NotaResult nota_pluginhost_open_test_window(void);

/* Services JUCE's message loop: plugin editor windows (X11 events, repaints) and
 * hosted plugins' timers / async work registered through the host IRunLoop. Only
 * needed on Linux, where JUCE's loop is not shared with the app's run loop; a
 * no-op (returns 0) on macOS / Windows, before any plugin is instantiated, and off
 * the message (UI) thread. Non-blocking; call often (~10 ms) from the UI thread.
 * Returns the number of message batches dispatched. */
NOTA_API int32_t nota_pluginhost_pump(void);

/* ---- Plugin scanning & catalog (M3-1, FR-33/NFR-5) ----------------------- */
/* Scans installed plugins out-of-process, AudioUnit first then VST3. Each
 * candidate is probed in a separate `worker_path` child process with a timeout
 * (30 s; a candidate that times out or dies is retried alone with 2 min), a few
 * in parallel, so a crashing/hanging plugin cannot take down the
 * host or stall the scan. Results are merged into the in-memory catalog and
 * persisted to app-support as the scan goes. A candidate that yields nothing
 * (crash, timeout, no plugins) is remembered and skipped by later scans until
 * its file changes. One scan runs at a time; a second call waits. Blocking;
 * call off the UI thread. Returns the number of known plugins, or <0 on error.
 * `worker_path` is the absolute path to the nota-scanworker executable.
 * Each scan rewrites <data dir>/logs/plugin-scan.log (one line per probe). */
NOTA_API int32_t nota_pluginhost_scan(const char* worker_path);

/* nota_pluginhost_scan with options. `only_dir` (UTF-8, may be NULL): search just
 * this folder, for every file-based format, instead of every location.
 * `flags`: NOTA_SCAN_RETRY_FAILED probes the remembered failures again. */
#define NOTA_SCAN_RETRY_FAILED 1
NOTA_API int32_t nota_pluginhost_scan_ex(const char* worker_path, const char* only_dir, int32_t flags);
/* nota_pluginhost_scan_ex for one format (UTF-8 id: "VST3", "CLAP", "LV2", "VST2"),
 * whatever the user's scan paths are — e.g. Nota's own folder for that format after
 * a store install. NULL or "" scans for every format. */
NOTA_API int32_t nota_pluginhost_scan_format(
    const char* worker_path, const char* format, const char* only_dir, int32_t flags);

/* Progress of the running scan, callable from any thread while it runs: probes
 * finished and probes planned (0 until discovery is done). Returns 1 while a scan
 * runs, 0 otherwise. */
NOTA_API int32_t nota_pluginhost_scan_progress(int32_t* done, int32_t* total);
/* Name of a plugin being probed now (VST3 file name; "" for an AU or when none), UTF-8.
 * Owned by the engine, valid until the next call on the same thread. */
NOTA_API const char* nota_pluginhost_scan_current(void);
/* Number of remembered failed candidates (skipped until their file changes). */
NOTA_API int32_t nota_pluginhost_scan_failed_count(void);

/* Number of plugins in the catalog (after a scan or a load of the saved list). */
NOTA_API int32_t nota_pluginhost_plugin_count(void);

/* Human-readable description line for catalog entry `index`, UTF-8:
 * "Name | Format | inst|fx | Manufacturer". Returns NULL if out of range.
 * The pointer is owned by the engine and valid until the next call. */
NOTA_API const char* nota_pluginhost_plugin_desc(int32_t index);

typedef struct NotaPluginCatalogEntry {
    const char* identifier;
    const char* name;
    const char* format;
    const char* vendor;
    const char* category;
    int32_t is_instrument;
} NotaPluginCatalogEntry;

/* Copy metadata from one catalog entry. Returns NOTA_OK on success. The
 * borrowed UTF-8 strings are valid until the next metadata call on this thread. */
NOTA_API NotaResult nota_pluginhost_plugin_entry(int32_t index, NotaPluginCatalogEntry* entry);

/* 1 when catalog entry `index` works on audio clips through ARA, else 0. */
NOTA_API int32_t nota_pluginhost_plugin_has_ara(int32_t index);

/* Stable identifier for catalog entry `index` (JUCE createIdentifierString),
 * used by project save to reference a plugin across machines/scans. UTF-8,
 * owned by the engine, valid until the next call. NULL if out of range. */
NOTA_API const char* nota_pluginhost_plugin_id(int32_t index);
/* Catalog index whose identifier matches `identifier`, or -1 if not found. */
NOTA_API int32_t nota_pluginhost_index_of_id(const char* identifier);
/* Stable identifier of a track's instrument / effect plugin (M7-6c). UTF-8,
 * owned by the engine, valid until the next call; empty string if not a plugin. */
NOTA_API const char* nota_track_instrument_plugin_id(const NotaEngine* engine, int32_t track_id);
NOTA_API const char* nota_track_device_plugin_id(const NotaEngine* engine, int32_t track_id, int32_t device_index);

/* Extra plugin search directories added on top of the OS defaults during a scan
 * (affects file-based formats like VST3; AudioUnit uses the system component
 * registry and ignores paths). Persisted to app-support, reloaded on init. */
NOTA_API NotaResult nota_pluginhost_add_scan_path(const char* dir);
NOTA_API NotaResult nota_pluginhost_remove_scan_path(int32_t index);
NOTA_API int32_t nota_pluginhost_scan_path_count(void);
/* Directory at `index`, UTF-8, owned by the engine, valid until the next call. */
NOTA_API const char* nota_pluginhost_scan_path(int32_t index);

/* OS-standard default scan folders for a plugin format ("VST3" today;
 * unknown formats, e.g. "CLAP" for now, report none). Read live from the
 * format's own standard locations — the same set the scan searches — so
 * the listing can never drift from it. A new format only needs its own
 * defaults entry (issue #622); the shape below stays format-agnostic. */
/* Number of OS defaults for `format` (0 for unknown/NULL format, never negative). */
NOTA_API int32_t nota_pluginhost_default_scan_path_count(const char* format);
/* Absolute default folder `index` for `format`, UTF-8, owned by the engine,
 * valid until the next call; NULL when out of range or format unknown. */
NOTA_API const char* nota_pluginhost_default_scan_path(const char* format, int32_t index);
/* Re-adds the missing OS defaults for `format`, keeps everything else
 * (defaults and user-added) untouched and ordered, and clears the restored
 * paths from the removed-set so they stay. Returns how many were added,
 * 0 when complete or format unknown. */
NOTA_API int32_t nota_pluginhost_restore_default_scan_paths(const char* format);
/* 1 when `dir` is in the user-removed set (backfill skips it), else 0.
 * Lets the app tell an explicit removal apart from "never had it": the
 * startup ensure skips removed folders, while "Restore defaults" (an
 * explicit add) still brings them back. */
NOTA_API int32_t nota_pluginhost_is_scan_path_removed(const char* dir);

/* Enumerates active plug-in host backends ("VST3", "AudioUnit", "VST2", "CLAP", future "LV2").
 * Returned strings are UTF-8, engine-owned, and valid until the next format query. */
NOTA_API int32_t nota_pluginhost_format_count(void);
NOTA_API const char* nota_pluginhost_format_id(int32_t index);
NOTA_API const char* nota_pluginhost_format_display_name(const char* format);
NOTA_API int32_t nota_pluginhost_format_is_file_based(const char* format);

/* Per-format scan path management ("VST3", "VST2", etc.). */
NOTA_API NotaResult nota_pluginhost_add_scan_path_for(const char* format, const char* dir);
NOTA_API NotaResult nota_pluginhost_remove_scan_path_for(const char* format, int32_t index);
NOTA_API int32_t nota_pluginhost_scan_path_count_for(const char* format);
NOTA_API const char* nota_pluginhost_scan_path_for(const char* format, int32_t index);
NOTA_API int32_t nota_pluginhost_is_scan_path_removed_for(const char* format, const char* dir);

/* --- audio device settings (M7-1) -----------------------------------------
 * The chosen output/input device (by stable UID), sample rate and buffer size
 * are persisted to audio.json in the data dir (nota_set_data_dir) and applied on
 * the next nota_audio_apply() (which restarts the audio backend). Setters only
 * stage the value; nothing changes until apply. Devices come from CoreAudio on
 * macOS, WASAPI on Windows (plus ASIO drivers, below) and PulseAudio/ALSA on Linux. */

/* Rescan the connected devices (and installed ASIO drivers; call before reading the lists). */
NOTA_API void nota_audio_refresh_devices(void);
/* Number of playback- / capture-capable devices from the last refresh. */
NOTA_API int32_t nota_audio_output_device_count(void);
NOTA_API int32_t nota_audio_input_device_count(void);
/* UID / display name of device `index`, UTF-8, owned by the engine, valid until
 * the next audio-device call. NULL if out of range. UID is the stable key to
 * pass to nota_audio_set_output_device / _input_device. */
NOTA_API const char* nota_audio_output_device_uid(int32_t index);
NOTA_API const char* nota_audio_output_device_name(int32_t index);
NOTA_API const char* nota_audio_input_device_uid(int32_t index);
NOTA_API const char* nota_audio_input_device_name(int32_t index);
/* The uid of the input device the staged config opens (specs/086): the chosen device when it
 * is connected, else the system default ("" when there is none). Copied into `out`; returns
 * its length. Settings kept per input device key on it. */
NOTA_API int32_t nota_audio_effective_input_uid(const NotaEngine* engine, char* out, int32_t cap);
/* The same for the output device (specs/089): per-device output setups key on it. */
NOTA_API int32_t nota_audio_effective_output_uid(const NotaEngine* engine, char* out, int32_t cap);

/* Stage the desired config. Pass "" for a device to mean "system default",
 * 0 for sample_rate / buffer_frames to mean "device default". */
NOTA_API NotaResult nota_audio_set_output_device(NotaEngine* engine, const char* uid);
NOTA_API NotaResult nota_audio_set_input_device(NotaEngine* engine, const char* uid);
NOTA_API NotaResult nota_audio_set_sample_rate(NotaEngine* engine, double sample_rate);
NOTA_API NotaResult nota_audio_set_buffer_frames(NotaEngine* engine, int32_t frames);

/* WASAPI exclusive mode (Windows only; ignored on other platforms). When enabled,
 * Nota opens the output device exclusively for the lowest latency — other apps
 * can't play through it, and the device's native sample rate / buffer size override
 * the staged values. If the device refuses exclusive access, the backend falls
 * back to shared mode and nota_audio_exclusive_fallback() reports it. */
NOTA_API NotaResult nota_audio_set_wasapi_exclusive(NotaEngine* engine, int32_t enabled);
NOTA_API int32_t nota_audio_wasapi_exclusive(const NotaEngine* engine);

/* Current staged config (UTF-8 strings owned by the engine, valid until the
 * next audio-config call). */
NOTA_API const char* nota_audio_output_device(const NotaEngine* engine);
NOTA_API const char* nota_audio_input_device(const NotaEngine* engine);
NOTA_API double nota_audio_sample_rate(const NotaEngine* engine);
NOTA_API int32_t nota_audio_buffer_frames(const NotaEngine* engine);

/* Persist the staged config and restart the backend. NOTA_OK on success,
 * NOTA_ERR_AUDIO_DEVICE if the device could not be opened. */
NOTA_API NotaResult nota_audio_apply(NotaEngine* engine);
/* Negotiated values after the backend started (0 if not running). */
NOTA_API double nota_audio_negotiated_sample_rate(const NotaEngine* engine);
NOTA_API int32_t nota_audio_negotiated_buffer_frames(const NotaEngine* engine);
/* True if the last nota_audio_apply() requested WASAPI exclusive mode but the
 * device refused it and the backend fell back to shared. Always 0 on platforms
 * without exclusive mode. */
NOTA_API int32_t nota_audio_exclusive_fallback(const NotaEngine* engine);
/* True if no output device could be opened (the chosen one, then the system default)
 * and the engine runs on a silent stand-in device instead: everything works, nothing
 * is heard. nota_engine_start / nota_audio_apply still return NOTA_OK. Desktop
 * (miniaudio) backend only; always 0 elsewhere. */
NOTA_API int32_t nota_audio_silent_fallback(const NotaEngine* engine);

/* --- ASIO (Windows; specs/049) ---------------------------------------------
 * A second audio system beside WASAPI. Like the calls above, setters only stage;
 * nota_audio_apply() persists and restarts. On macOS/Linux every call is a no-op:
 * counts return 0, nota_audio_asio_available() returns 0, setters return NOTA_OK
 * and change nothing. If the chosen ASIO driver can't start, apply still returns
 * NOTA_OK and runs WASAPI on the system default device: nota_audio_active_system()
 * tells, nota_audio_fallback_reason() says why. */

/* Audio system: 0 = WASAPI (default), 1 = ASIO. */
NOTA_API NotaResult nota_audio_set_system(NotaEngine* engine, int32_t system);
NOTA_API int32_t nota_audio_system(const NotaEngine* engine);        /* staged */
NOTA_API int32_t nota_audio_active_system(const NotaEngine* engine); /* running (after fallback) */

/* Installed ASIO drivers, refreshed by nota_audio_refresh_devices(). Strings are
 * UTF-8, owned by the engine, valid until the next refresh; NULL if out of range. */
NOTA_API int32_t nota_audio_asio_available(void); /* 1 if this build has ASIO */
NOTA_API int32_t nota_audio_asio_driver_count(void);
NOTA_API const char* nota_audio_asio_driver_id(int32_t index);   /* CLSID string */
NOTA_API const char* nota_audio_asio_driver_name(int32_t index); /* display name, de-duplicated */
/* Stage the driver by id (from nota_audio_asio_driver_id). "" = the first installed. */
NOTA_API NotaResult nota_audio_set_asio_driver(NotaEngine* engine, const char* id);
NOTA_API const char* nota_audio_asio_driver(const NotaEngine* engine); /* staged id */

/* Channels of the OPEN driver (0 when ASIO is not running). Names are the driver's
 * own, UTF-8, valid until the next call. */
NOTA_API int32_t nota_audio_asio_channel_count(const NotaEngine* engine, int32_t is_input);
NOTA_API const char* nota_audio_asio_channel_name(const NotaEngine* engine, int32_t is_input, int32_t index);
/* Stage the pair by its first channel (0, 2, 4 …; a last odd channel is a mono pair). */
NOTA_API NotaResult nota_audio_set_asio_pair(NotaEngine* engine, int32_t is_input, int32_t first_channel);
NOTA_API int32_t nota_audio_asio_pair(const NotaEngine* engine, int32_t is_input); /* staged */

/* Open the running driver's own settings panel. Returns at once (NOTA_ERR_AUDIO_DEVICE
 * if no ASIO driver runs); a change there arrives as a reset-requested device event. */
NOTA_API NotaResult nota_audio_asio_open_control_panel(NotaEngine* engine);
/* 1 while that panel is open. The driver's thread is busy with it, so hold
 * nota_audio_apply() back until it closes (an apply would wait on the panel). */
NOTA_API int32_t nota_audio_asio_panel_open(const NotaEngine* engine);

/* Device events since the last call, cleared on read: 0 none, 1 reset requested
 * (the driver changed its buffer size / rate / latencies: re-apply), 2 driver failed
 * (stopped calling back: re-apply, which falls back to WASAPI). Poll from the UI tick. */
NOTA_API int32_t nota_audio_poll_device_event(NotaEngine* engine);
/* Why the last ASIO start failed (human reason, UTF-8, engine-owned), "" if it didn't. */
NOTA_API const char* nota_audio_fallback_reason(const NotaEngine* engine);

/* Device latencies of the running backend in frames, as the driver reports them
 * (0 if unknown — every non-ASIO backend). Recorded takes are moved earlier by
 * input + output. */
NOTA_API int32_t nota_audio_input_latency_frames(const NotaEngine* engine);
NOTA_API int32_t nota_audio_output_latency_frames(const NotaEngine* engine);

/* Device-free ASIO self-test on a fake driver: sample formats, pair routing and
 * silence, duplex order, resets, failures, latency compensation, audio.json keys.
 * Returns 1 if every case passes, else 0 (the failing case is printed to stderr).
 * Runs on every platform. */
NOTA_API int32_t nota_asio_selftest(void);

/* --- MIDI device settings (M7-2) ------------------------------------------
 * Which CoreMIDI inputs the engine listens to. The chosen set is persisted as a
 * blocklist of disabled uids in ~/Library/Application Support/Nota/midi.json
 * (empty = all inputs on). set_input_enabled only stages the choice;
 * nota_midi_apply reopens the MIDI port (the audio backend keeps running). */

/* Rescan connected MIDI input sources (call before reading the list). */
NOTA_API void nota_midi_refresh_devices(void);
/* Number of MIDI input sources from the last refresh. */
NOTA_API int32_t nota_midi_input_device_count(void);
/* uid / display name of input `index`, UTF-8, owned by the engine, valid until
 * the next MIDI-device call. NULL if out of range. */
NOTA_API const char* nota_midi_input_device_uid(int32_t index);
NOTA_API const char* nota_midi_input_device_name(int32_t index);

/* Stage whether the input with `uid` is active (1) or muted (0). */
NOTA_API NotaResult nota_midi_set_input_enabled(NotaEngine* engine, const char* uid, int32_t enabled);
/* 1 if the input with `uid` is currently enabled in the staged config. */
NOTA_API int32_t nota_midi_input_enabled(const NotaEngine* engine, const char* uid);
/* MPE input: channels per MPE zones (each note its own channel with its own bend /
 * pressure / CC74), and the member channels' bend range in semitones (1..96, 48 = the MPE
 * default; a controller's RPN 0 overrides it). Staged; applied by nota_midi_apply. */
NOTA_API NotaResult nota_midi_set_mpe(NotaEngine* engine, int32_t enabled, int32_t bend_range);
NOTA_API int32_t nota_midi_mpe_enabled(const NotaEngine* engine);
NOTA_API int32_t nota_midi_mpe_bend_range(const NotaEngine* engine);
/* Deterministic self-test of the MPE decoder (zones, member/master channels, RPN bend range,
 * MCM, initial state after note-on): 0 = pass, else the number of the first failed check. */
NOTA_API int32_t nota_mpe_selftest(void);
/* Persist the staged selection and reconnect the MIDI port. NOTA_OK on success. */
NOTA_API NotaResult nota_midi_apply(NotaEngine* engine);

/* MIDI-learn: drain incoming CC/note-on events into a caller buffer of int32 quads
 * {kind, channel, number, value}; returns the event count written (<= max). */
NOTA_API int32_t nota_midi_poll_control_events(NotaEngine* engine, int32_t* out, int32_t max);

/* ---- MIDI control surfaces (specs/051) -----------------------------------
 * Controllers recognised by a profile claim some of their messages: a claimed message is
 * delivered to the app through the surface queue below and never reaches an instrument (nor
 * the MIDI-learn copy above, except while learn listens). Unclaimed messages are routed
 * exactly as before. Claims are published as one immutable table for all sources and swapped
 * atomically; the MIDI thread only reads it. `source` is the 0..15 index an input tags its
 * events with (nota_midi_port_source). All calls: message thread unless noted. */

/* Bumped whenever MIDI sources / destinations appear or disappear (hot-plug). Poll it on the
 * UI tick; on a change call nota_midi_apply to connect the new set, then re-read the ports.
 * On RtMidi the lists are compared at most once a second. Any thread. */
NOTA_API uint32_t nota_midi_ports_generation(void);

/* Connected (enabled) inputs as the MIDI thread numbers them, then test ports. count re-reads
 * the list; the strings are engine-owned and valid until the next count call. NULL / -1 if
 * out of range. */
NOTA_API int32_t nota_midi_port_count(NotaEngine* engine);
NOTA_API int32_t nota_midi_port_source(const NotaEngine* engine, int32_t index);
NOTA_API const char* nota_midi_port_uid(const NotaEngine* engine, int32_t index);
NOTA_API const char* nota_midi_port_name(const NotaEngine* engine, int32_t index);
/* The output of the same device (CoreMIDI: same entity; RtMidi: same name). "" when none. */
NOTA_API const char* nota_midi_port_output_uid(const NotaEngine* engine, int32_t index);
/* 1 when the input at this index is enabled and connected to the system but past the 16-input
 * limit: it is listed so the app can say so, but not opened — it sends nothing and has no
 * source (nota_midi_port_source = -1). 0 otherwise or out of range (#1011, specs/115). */
NOTA_API int32_t nota_midi_port_over_limit(const NotaEngine* engine, int32_t index);
/* Deterministic self-test of the source-index assignment both MIDI backends use, with
 * `simulated_ports` enabled ports: the first 16 get distinct indices 0..15, every later one is
 * over the limit. 0 = pass, else the first failed check (#1011). */
NOTA_API int32_t nota_engine_midi_index_selftest(int32_t simulated_ports);
/* Every MIDI output the system lists, paired with an input or not, then the test ports'
 * outputs (specs/115). count re-reads the list; the strings are engine-owned and valid until
 * the next count call. NULL if out of range. Message thread. */
NOTA_API int32_t nota_midi_output_count(NotaEngine* engine);
NOTA_API const char* nota_midi_output_uid(const NotaEngine* engine, int32_t index);
NOTA_API const char* nota_midi_output_name(const NotaEngine* engine, int32_t index);

/* Claim table. whole_port = 1 claims every channel message of that source (MCU / HUI / the
 * setup wizard's capture) and ignores status/channel/data1. status: 0x80 note (on and off),
 * 0xB0 CC, 0xD0 channel pressure, 0xE0 pitch bend; data1 = note / CC number (ignored for
 * pressure / bend). Replaces the previous table; count 0 clears all claims.
 * NOTA_OK, or NOTA_ERR_INVALID_ARG on a malformed entry (table unchanged). */
typedef struct NotaMidiClaim {
    int32_t source;
    int32_t whole_port;
    int32_t status;
    int32_t channel; /* 0..15 */
    int32_t data1;   /* 0..127 */
} NotaMidiClaim;
NOTA_API NotaResult nota_midi_set_claims(NotaEngine* engine, const NotaMidiClaim* claims, int32_t count);

/* While MIDI Learn waits for a message, claimed CC / note-on are ALSO copied to the MIDI-learn
 * queue (nota_midi_poll_control_events), so a control a profile owns can still be learned.
 * They keep going to the surface queue, never to instruments. */
NOTA_API void nota_midi_set_learn_listening(NotaEngine* engine, int32_t listening);

/* Drain claimed channel messages: int32 quints {source, status, channel, data1, data2}
 * (status high nibble; note-on with velocity 0 reported as 0x80). Returns the count written
 * (<= max). Lossy when the 1024-entry queue overflows (counted by nota_midi_surface_dropped). */
NOTA_API int32_t nota_midi_poll_surface_events(NotaEngine* engine, int32_t* out, int32_t max);
NOTA_API uint32_t nota_midi_surface_dropped(const NotaEngine* engine);

/* Drain one complete SysEx message (F0 … F7 inclusive, <= 512 bytes) received from a source
 * that has a claim, or from a source within 2 s of an Identity Request (F0 7E 7F 06 01 F7)
 * sent with nota_midi_send to its paired output. Returns the byte length copied (0 = none
 * pending, -n = a message of n bytes did not fit in cap and is dropped); *out_source gets
 * the source. */
NOTA_API int32_t nota_midi_poll_sysex(NotaEngine* engine, int32_t* out_source, uint8_t* out, int32_t cap);

/* Send complete MIDI messages (SysEx allowed) to the output `output_uid`, opened on first
 * use. Never from the audio thread. NOTA_OK, NOTA_ERR_INVALID_ARG (bad args / malformed
 * bytes), NOTA_ERR_UNKNOWN (no such output, or the send failed). */
NOTA_API NotaResult nota_midi_send(NotaEngine* engine, const char* output_uid, const uint8_t* bytes, int32_t len);

/* Deterministic self-test, no hardware: claimed → surface queue and not instruments,
 * unclaimed → as before, whole-port claims and the learn copy, SysEx reassembly across
 * packets and its gating, the 512-byte cap, output loopback. 0 = pass, else the first failed
 * check. */
NOTA_API int32_t nota_midi_surface_selftest(void);

/* Test ports (MCP controller_inject; the app gates them behind NOTA_CONTROLLER_TEST=1).
 * add: a virtual input + loopback output named `name` (uid and output uid "test:<name>");
 * returns its source or -1. inject: raw bytes through the same parser and claim path as a
 * real input. take_sent: bytes sent to its output (64 KiB ring), oldest first; returns the
 * count. */
NOTA_API int32_t nota_midi_test_port_add(NotaEngine* engine, const char* name);
NOTA_API NotaResult nota_midi_test_inject(NotaEngine* engine, int32_t source, const uint8_t* bytes, int32_t len);
NOTA_API int32_t nota_midi_test_take_sent(NotaEngine* engine, int32_t source, uint8_t* out, int32_t cap);
/* specs/115 test hooks. remove: the test port's input and its "test:<name>" output disappear as
 * if unplugged (nota_midi_ports_generation bumps); nota_midi_test_port_add with the same name
 * plugs it back in on the same source. output_read: drain the messages delivered to
 * "test:<name>", oldest first — bytes packed into bytes_out, each message's length in
 * lens_out and its due time in due_ns_out (ns on the engine's render clock: the offline
 * render counts frames from the first block). Returns the messages copied (<= max_msgs). */
NOTA_API NotaResult nota_midi_test_port_remove(NotaEngine* engine, const char* name);
NOTA_API int32_t nota_midi_test_output_read(NotaEngine* engine, const char* name, uint8_t* bytes_out, int32_t bytes_cap,
    uint64_t* due_ns_out, int32_t* lens_out, int32_t max_msgs);

/* --- Gamepad input (live note source) ---------------------------------------
 * A gamepad is polled on its own thread; button edges queue internally and are
 * drained into `out` with nota_gamepad_poll_events(). The UI then maps each
 * edge to nota_engine_note_on / nota_engine_note_off — the same entry points
 * the computer keyboard uses, so live play, armed-track recording and the
 * piano-roll key highlight all reuse the existing pipeline. Buttons are edges
 * (d-pad hats resolve to U/D/L/R buttons); sticks and trigger travel are
 * continuous and are read as latest values instead, with
 * nota_gamepad_axis_values(). Currently macOS only; other platforms report
 * zero pads. */

/* One button edge: pressed = 1 down / 0 up. buttonId identifies the control
 * (1..N = HID button usage; DpadUp/Down/Left/Right = -1000..-1003).
 * `pad` is the pad slot (0..gamepad_count-1) that pressed it. */
typedef struct NotaGamepadButtonEvent {
    int32_t pressed;
    int32_t buttonId;
    int32_t pad;
} NotaGamepadButtonEvent;

typedef enum NotaGamepadButton {
    NOTA_GAMEPAD_DPAD_UP = -1000,
    NOTA_GAMEPAD_DPAD_DOWN = -1001,
    NOTA_GAMEPAD_DPAD_LEFT = -1002,
    NOTA_GAMEPAD_DPAD_RIGHT = -1003
} NotaGamepadButton;

/* Start/stop the gamepad poll thread. start is a no-op if already running. */
NOTA_API void nota_gamepad_start(NotaEngine* engine);
NOTA_API void nota_gamepad_stop(NotaEngine* engine);

/* Number of currently connected pads (slots for NotaGamepadButtonEvent.pad). */
NOTA_API int32_t nota_gamepad_count(NotaEngine* engine);
/* uid / display name of pad `index`, UTF-8, owned by the engine, valid until
 * the next gamepad call. NULL on out-of-range or non-macOS platforms. */
NOTA_API const char* nota_gamepad_uid(NotaEngine* engine, int32_t index);
NOTA_API const char* nota_gamepad_name(NotaEngine* engine, int32_t index);

/* Drain queued button edges into `out` (array of NotaGamepadButtonEvent).
 * Returns the count written (<= max). Call from a UI-thread tick. */
NOTA_API int32_t nota_gamepad_poll_events(NotaEngine* engine, NotaGamepadButtonEvent* out, int32_t max);

/* The pad's continuous controls, in this order. A stick axis is bipolar and
 * rests centred; trigger travel is unipolar and rests at zero. The triggers
 * also fire button edges (L2/R2) — the edge is for note play, the travel for a
 * mapped parameter. */
typedef enum NotaGamepadAxis {
    NOTA_GAMEPAD_AXIS_LEFT_X = 0,
    NOTA_GAMEPAD_AXIS_LEFT_Y,
    NOTA_GAMEPAD_AXIS_RIGHT_X,
    NOTA_GAMEPAD_AXIS_RIGHT_Y,
    NOTA_GAMEPAD_AXIS_LEFT_TRIGGER,
    NOTA_GAMEPAD_AXIS_RIGHT_TRIGGER,
    NOTA_GAMEPAD_AXIS_COUNT
} NotaGamepadAxis;

/* Latest position of every axis on pad `pad`, written to `out` in
 * NotaGamepadAxis order as 0..127 (sticks centre at 64, triggers rest at 0).
 * Returns the count written, 0 for an out-of-range pad. Unlike button edges
 * these are not queued: a stick would flood a ring and only the latest position
 * matters, so the UI samples this on its own tick. */
NOTA_API int32_t nota_gamepad_axis_values(NotaEngine* engine, int32_t pad, int32_t* out, int32_t max);

/* ---- Custom devices (specs/127 step 4) ------------------------------------ */
/* A Custom device runs a device program compiled from a user's DSP script
 * (specs/127 contracts/device-program.md). chain 0 is the track's audio effects, and with
 * device_index -1 its instrument; chain 1 its MIDI effects; 2 and up rack chains. Message
 * thread unless noted. */
typedef struct NotaCustomProgram NotaCustomProgram; /* opaque, owned by the caller until set */

typedef struct NotaCustomError {
    int32_t code;        /* 0 none; see customdevice::ErrorCode */
    int32_t code_offset; /* the instruction it is about, -1 when none */
    char message[256];   /* UTF-8, NUL-terminated */
} NotaCustomError;

/* The intrinsic catalogue for a kind (0 audio, 1 MIDI, 2 instrument) as UTF-8 JSON: id,
 * name, family, args (name, default), outputs, state, cost, rate, description. Copied into
 * out (NUL-terminated when it fits); returns the length needed without the NUL. */
NOTA_API int32_t nota_engine_custom_intrinsics_json(NotaEngine* engine, int32_t kind, char* out, int32_t capacity);

/* Verify a device program and allocate one instance's memory. NULL + error on refusal. */
NOTA_API NotaCustomProgram* nota_engine_custom_program_load(
    NotaEngine* engine, const uint8_t* bytes, int32_t length, NotaCustomError* error);
NOTA_API void nota_engine_custom_program_free(NotaCustomProgram* program); /* only if never set */

/* Hand a program to a Custom device; the engine takes ownership in every case. The audio
 * thread swaps it in at its next block with a 10 ms cross-fade and parameter values carry
 * over by parameter id. checkpoint 1 makes it one undo step ("Edit custom device"): undo
 * restores the earlier state, whose fingerprint (nota_engine_custom_fingerprint which 0)
 * names the program to set again. NOTA_ERR_INVALID_ARG, and nothing changes, when the device
 * is not a Custom device or the program is for another kind of device (an instrument's on an
 * audio effect: it would read voice state the effect does not have). */
NOTA_API NotaResult nota_engine_custom_set(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t device_index,
    NotaCustomProgram* program, int32_t checkpoint);

/* Load audio into a Custom instrument's sample slot buffer_id (0–7): copied here, taken by the
 * audio thread at its next block. frames 0 empties the slot. channels 1 or 2, interleaved.
 * fingerprint32 (may be NULL) names the audio in the device's saved state, so a project or an
 * undo can say which audio to load again; with frames 0 the slot is silent while its state
 * still names that audio (missing here, loaded once found). At most 660 s at its rate (up to
 * 384 kHz). Not an undo step. NOTA_ERR_INVALID_ARG when the device is not a Custom instrument
 * or an argument is out of range. */
NOTA_API NotaResult nota_engine_custom_buffer_set(NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, int32_t buffer_id, const float* interleaved, int32_t frames, int32_t channels,
    double sample_rate, const uint8_t* fingerprint32);
/* A sample slot's fingerprint, 32 bytes into out32: which 0 the audio the device's state names,
 * 1 the audio loaded now (all zero: none). When they differ, load the audio named by 0.
 * Returns 1, or 0 when the device is not a Custom instrument. */
NOTA_API int32_t nota_engine_custom_buffer_fingerprint(const NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, int32_t buffer_id, int32_t which, uint8_t* out32);

/* Fault state: 0 running, 1 non-finite, 2 dropout, 3 untrusted, 4 no program, 5 over-run;
 * -1 when the device is not a Custom device. *at_beat: where it happened; *overrun_ms for
 * 2; *code_offset for 5. Any pointer may be NULL. Lock-free. */
NOTA_API int32_t nota_engine_custom_fault(const NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, double* at_beat, float* overrun_ms, int32_t* code_offset);
/* Clear a fault: the program restarts from its initial state at the next block. */
NOTA_API void nota_engine_custom_clear_fault(NotaEngine* engine, int32_t track_id, int32_t chain, int32_t device_index);
/* An untrusted device does not run its program (it passes audio through). */
NOTA_API void nota_engine_custom_set_trusted(
    NotaEngine* engine, int32_t track_id, int32_t chain, int32_t device_index, int32_t trusted);
/* The latest values sent to a scope or meter tap (0–3). Returns the count copied. Lock-free. */
NOTA_API int32_t nota_engine_custom_tap_read(const NotaEngine* engine, int32_t track_id, int32_t chain,
    int32_t device_index, int32_t tap_id, float* out, int32_t max_n);
/* The share of a block's duration the device's program takes, smoothed over the last live
 * blocks (measured in real time only; 0 when it does not run; above 1 the audio drops out);
 * -1 when the device is not a Custom device. Lock-free. */
NOTA_API float nota_engine_custom_load(const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t device_index);
/* A program's SHA-256, 32 bytes into out. which 0: the program the device should run (the
 * last one set, or the one restored state names after undo or a project opening); which 1:
 * the one it runs now. When they differ, set the program named by 0. Returns 1, or 0 when
 * the device is not a Custom device. */
NOTA_API int32_t nota_engine_custom_fingerprint(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t device_index, int32_t which, uint8_t* out32);
/* A parameter slot's value in its display unit (Hz, dB, ms…). Returns 1, or 0. */
NOTA_API int32_t nota_engine_custom_param_display(
    const NotaEngine* engine, int32_t track_id, int32_t chain, int32_t device_index, int32_t slot, double* value);
/* The custom device module's self-tests: returns the failure count, a line per check in out
 * (NUL-terminated, truncated to capacity). */
NOTA_API int32_t nota_engine_custom_self_test(char* out, int32_t capacity);

/* SoundFont 2 inspection & preset flattening (single native parser in Sf2Reader.cpp).
 * Writes NUL-terminated UTF-8 TSV lines into out (at most cap bytes) and returns the full
 * byte length excluding the NUL terminator so callers can retry with a larger buffer. */
NOTA_API int32_t nota_sf2_inspect(const char* path_utf8, char* out, int32_t cap);
NOTA_API int32_t nota_sf2_inspect_bytes(const uint8_t* data, int32_t len, char* out, int32_t cap);
NOTA_API int32_t nota_sf2_import_preset(
    const char* path_utf8, int32_t bank, int32_t program, int32_t preset_index, char* out, int32_t cap);

#ifdef __cplusplus
} /* extern "C" */
#endif

#endif /* NOTA_ENGINE_H */
