// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// C ABI — tracks, mixer strips, sends/returns, arrangement clips (geometry +
// move/trim/split/duplicate/delete), MIDI clips & notes, and audio persistence
// getters/setters (M7-6b: audio clips, samples, sampler).

#include "nota_engine_internal.h"
#include "devices/instruments/Mosaic.h"
#include "devices/instruments/WavetableSynth.h"

#include <algorithm>
#include <cstring>
#include <string>
#include <utility>
#include <vector>

extern "C" {

NotaResult nota_track_set_send_connections(NotaEngine* e, int32_t track, const int32_t* returns, const float* levels, int32_t count) {
    if (!e || count < 0 || count > nota::kMaxReturns || (count > 0 && (!returns || !levels))) return NOTA_ERR_INVALID_ARG;
    std::vector<std::pair<int32_t, float>> sends;
    for (int32_t i = 0; i < count; ++i) sends.emplace_back(returns[i], levels[i]);
    return ENG(e)->setTrackSendConnections(track, sends) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

NotaMainOutputResult nota_track_set_main_output(NotaEngine* e, int32_t track, int32_t destination) {
    return e ? static_cast<NotaMainOutputResult>(ENG(e)->setTrackMainOutput(track, destination)) : NOTA_MAIN_OUTPUT_INVALID_SOURCE;
}
int32_t nota_track_main_output(const NotaEngine* e, int32_t track) {
    return e ? CENG(e)->trackMainOutput(track) : -3;
}

NotaResult nota_track_set_midi_sources(NotaEngine* e, int32_t track, const int32_t* sources, int32_t count) {
    if (!e || count < 0 || count > 256 || (count > 0 && !sources)) return NOTA_ERR_INVALID_ARG;
    std::vector<int32_t> ids;
    if (count > 0) ids.assign(sources, sources + count);
    return ENG(e)->setTrackMidiSources(track, ids) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_midi_source_count(const NotaEngine* e, int32_t track) {
    return e ? CENG(e)->trackMidiSourceCount(track) : 0;
}
int32_t nota_track_midi_source_at(const NotaEngine* e, int32_t track, int32_t index) {
    return e ? CENG(e)->trackMidiSourceAt(track, index) : -1;
}

uint64_t nota_routing_object_id(const NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind, int32_t slot) {
    return e ? CENG(e)->routingObjectId(track, rack, chain, kind, slot) : 0;
}

uint64_t nota_routing_midi_output_serial(const NotaEngine* e, int32_t track, uint64_t identity) {
    return e ? CENG(e)->routingMidiOutputSerial(track, identity) : 0;
}

void nota_routing_request_key_activity(NotaEngine* e) {
    if (e) ENG(e)->requestKeyActivity();
}

void nota_routing_key_activity(const NotaEngine* e, int32_t track, int32_t rack, int32_t chain,
    int32_t kind, int32_t slot, uint64_t identity, float* peak, uint64_t* midi) {
    if (!peak || !midi) return;
    *peak = 0;
    *midi = 0;
    if (e) CENG(e)->addressedKeyActivity(track, rack, chain, kind, slot, identity, *peak, *midi);
}

void nota_routing_output_activity(const NotaEngine* e, int32_t track, int32_t rack, int32_t chain,
    int32_t kind, int32_t slot, uint64_t identity, float* peak, uint64_t* midi) {
    if (!peak || !midi) return;
    *peak = 0;
    *midi = 0;
    if (e) CENG(e)->addressedOutputActivity(track, rack, chain, kind, slot, identity, *peak, *midi);
}

int32_t nota_routing_sidechain_kind(const NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind, int32_t slot) {
    return e ? CENG(e)->addressedSidechainKind(track, rack, chain, kind, slot) : 0;
}
int32_t nota_routing_set_sidechain(NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind,
    int32_t slot, int32_t source, int32_t part, int32_t pre, float gain, float mix) {
    return e ? ENG(e)->setAddressedSidechain(track, rack, chain, kind, slot, source, part, pre, gain, mix) : -1;
}
int32_t nota_routing_sidechain(const NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind,
    int32_t slot, int32_t* source, int32_t* part, int32_t* pre, float* gain, float* mix) {
    nota::SidechainSettings settings;
    if (!e || !CENG(e)->addressedSidechain(track, rack, chain, kind, slot, settings)) return 0;
    if (source) *source = settings.source;
    if (part) *part = settings.source < 0 ? -1 : CENG(e)->partIndexOf(settings.source, settings.part);
    if (pre) *pre = settings.pre;
    if (gain) *gain = settings.gain;
    if (mix) *mix = settings.mix;
    return 1;
}

// ---- Tracks & clips -------------------------------------------------------

int32_t nota_engine_add_audio_track(NotaEngine* e) {
    return e ? ENG(e)->addAudioTrack() : 0;
}
int32_t nota_track_add_audio_clip(NotaEngine* e, int32_t track_id, const char* path, double start_beat) {
    if (!e || !path) return -1;
    return ENG(e)->addAudioClip(track_id, std::string(path), start_beat);
}
NotaResult nota_track_set_volume(NotaEngine* e, int32_t id, float v) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackVolume(id, v);
    return NOTA_OK;
}
NotaResult nota_track_set_pan(NotaEngine* e, int32_t id, float p) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackPan(id, p);
    return NOTA_OK;
}
NotaResult nota_track_set_mute(NotaEngine* e, int32_t id, int32_t m) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackMute(id, m != 0);
    return NOTA_OK;
}
NotaResult nota_track_set_solo(NotaEngine* e, int32_t id, int32_t s) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackSolo(id, s != 0);
    return NOTA_OK;
}
int32_t nota_engine_track_count(const NotaEngine* e) {
    return e ? CENG(e)->trackCount() : 0;
}
int32_t nota_engine_duplicate_track(NotaEngine* e, int32_t track_id) {
    return e ? ENG(e)->duplicateTrack(track_id) : -1;
}
int32_t nota_engine_add_track_like(NotaEngine* e, int32_t track_id) {
    return e ? ENG(e)->addTrackLike(track_id) : -1;
}
NotaResult nota_engine_remove_track(NotaEngine* e, int32_t track_id) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->removeTrack(track_id) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_engine_move_track(NotaEngine* e, int32_t track_id, int32_t to_index) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->moveTrack(track_id, to_index) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_engine_add_group_track(NotaEngine* e) {
    return e ? ENG(e)->addGroupTrack() : -1;
}
int32_t nota_engine_create_group(NotaEngine* e, const int32_t* track_ids, int32_t n) {
    return e ? ENG(e)->createGroup(track_ids, n) : -1;
}
NotaResult nota_engine_ungroup(NotaEngine* e, int32_t group_id) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->ungroup(group_id) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_engine_set_track_group(NotaEngine* e, int32_t track_id, int32_t group_id) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackGroup(track_id, group_id) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_engine_duplicate_tracks(
    NotaEngine* e, const int32_t* track_ids, int32_t n, int32_t* out_ids, int32_t cap) {
    return e ? ENG(e)->duplicateTracks(track_ids, n, out_ids, cap) : -1;
}
NotaResult nota_engine_remove_tracks(NotaEngine* e, const int32_t* track_ids, int32_t n) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->removeTracks(track_ids, n) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

// ---- Send / return buses (M6-1) -------------------------------------------
int32_t nota_engine_add_return_track(NotaEngine* e) {
    return e ? ENG(e)->addReturnTrack() : 0;
}
NotaResult nota_track_set_send(NotaEngine* e, int32_t id, int32_t bus, float level) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackSend(id, bus, level);
    return NOTA_OK;
}
float nota_track_get_send(const NotaEngine* e, int32_t id, int32_t bus) {
    return e ? CENG(e)->trackSend(id, bus) : 0.0f;
}
int32_t nota_engine_return_track_count(const NotaEngine* e) {
    return e ? CENG(e)->returnTrackCount() : 0;
}
int32_t nota_track_return_index(const NotaEngine* e, int32_t id) {
    return e ? CENG(e)->trackReturnIndex(id) : -1;
}
int32_t nota_clip_get_peaks(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, float* out_min_max, int32_t max_points) {
    if (!e) return 0;
    return CENG(e)->getClipPeaks(track_id, clip_index, out_min_max, max_points);
}
int32_t nota_clip_get_source_peaks(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, float* out_min_max, int32_t max_points) {
    if (!e) return 0;
    return CENG(e)->getClipSourcePeaks(track_id, clip_index, out_min_max, max_points);
}
int32_t nota_clip_get_warp_full_peaks(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, float* out_min_max, int32_t max_points) {
    if (!e) return 0;
    return CENG(e)->getClipWarpFullPeaks(track_id, clip_index, out_min_max, max_points);
}
int32_t nota_clip_get_warp_peaks_range(const NotaEngine* e, int32_t track_id, int32_t clip_index, double beat0,
    double beat1, float* out_min_max, int32_t max_points) {
    if (!e) return 0;
    return CENG(e)->getClipWarpPeaksRange(track_id, clip_index, beat0, beat1, out_min_max, max_points);
}
int32_t nota_clip_get_source_peaks_range(const NotaEngine* e, int32_t track_id, int32_t clip_index, double frame0,
    double frame1, float* out_min_max, int32_t max_points) {
    if (!e) return 0;
    return CENG(e)->getClipSourcePeaksRange(track_id, clip_index, frame0, frame1, out_min_max, max_points);
}
int32_t nota_clip_get_levels(const NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t view, double a,
    double b, float* out_min_max, float* out_rms, int32_t max_points) {
    if (!e || !out_min_max || max_points <= 0) return 0;
    auto* eng = CENG(e);
    switch (view) {
    case NOTA_CLIP_LEVELS_PLAYED: return eng->getClipPeaks(track_id, clip_index, out_min_max, max_points, out_rms);
    case NOTA_CLIP_LEVELS_SOURCE:
        return eng->getClipSourcePeaks(track_id, clip_index, out_min_max, max_points, out_rms);
    case NOTA_CLIP_LEVELS_WARP_FULL:
        return eng->getClipWarpFullPeaks(track_id, clip_index, out_min_max, max_points, out_rms);
    case NOTA_CLIP_LEVELS_WARP_RANGE:
        return eng->getClipWarpPeaksRange(track_id, clip_index, a, b, out_min_max, max_points, out_rms);
    case NOTA_CLIP_LEVELS_SOURCE_RANGE:
        return eng->getClipSourcePeaksRange(track_id, clip_index, a, b, out_min_max, max_points, out_rms);
    default: return 0;
    }
}

// ---- Instrument tracks, MIDI clips & notes (M2) ---------------------------

int32_t nota_engine_add_instrument_track(NotaEngine* e) {
    return e ? ENG(e)->addInstrumentTrack() : 0;
}
int32_t nota_engine_add_physical_synth_track(NotaEngine* e) {
    return e ? ENG(e)->addPhysicalSynthTrack() : 0;
}
int32_t nota_engine_add_wavetable_synth_track(NotaEngine* e) {
    return e ? ENG(e)->addWavetableSynthTrack() : 0;
}
int32_t nota_engine_add_volt_synth_track(NotaEngine* e) {
    return e ? ENG(e)->addVoltSynthTrack() : 0;
}
int32_t nota_engine_add_external_midi_track(NotaEngine* e) {
    return e ? ENG(e)->addExternalMidiTrack() : 0;
}
NotaResult nota_external_midi_set(NotaEngine* e, int32_t trackId, const char* uid, const char* name, const char* role,
    int32_t channel) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setExternalMidi(trackId, uid ? uid : "", channel, name ? name : "", role ? role : "") ? NOTA_OK
                                                                                                         : NOTA_ERR_INVALID_ARG;
}
int32_t nota_external_midi_text(const NotaEngine* e, int32_t trackId, int32_t field, char* out, int32_t cap) {
    auto em = e ? CENG(e)->externalMidiAt(trackId) : nullptr;
    if (!em || field < 0 || field > 2) return -1;
    const std::string& s = field == 0 ? em->outputUid() : field == 1 ? em->outputName() : em->roleId();
    if (out && cap > 0) {
        const size_t n = std::min(s.size(), static_cast<size_t>(cap - 1));
        std::memcpy(out, s.data(), n);
        out[n] = '\0';
    }
    return static_cast<int32_t>(s.size());
}
int32_t nota_external_midi_channel(const NotaEngine* e, int32_t trackId) {
    auto em = e ? CENG(e)->externalMidiAt(trackId) : nullptr;
    return em ? em->channel() : -1;
}
int32_t nota_external_midi_status(const NotaEngine* e, int32_t trackId) {
    return e ? CENG(e)->externalMidiStatus(trackId) : -1;
}
uint32_t nota_external_midi_dropped(const NotaEngine* e, int32_t trackId) {
    return e ? CENG(e)->externalMidiDropped(trackId) : 0;
}
NotaResult nota_midi_roles_set(NotaEngine* e, const char* const* ids, const char* const* names, const char* const* uids,
    const char* const* outNames, int32_t count) {
    if (!e || count < 0 || (count > 0 && (!ids || !names))) return NOTA_ERR_INVALID_ARG;
    std::vector<nota::MidiOutputRole> roles;
    for (int32_t i = 0; i < count; ++i) {
        if (!ids[i] || !*ids[i]) return NOTA_ERR_INVALID_ARG;
        roles.push_back({ids[i], names[i] ? names[i] : "", uids && uids[i] ? uids[i] : "", outNames && outNames[i] ? outNames[i] : ""});
    }
    return ENG(e)->setMidiRoles(std::move(roles)) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_midi_role_count(const NotaEngine* e) {
    return e ? static_cast<int32_t>(CENG(e)->midiRoles().size()) : 0;
}
int32_t nota_midi_role_text(const NotaEngine* e, int32_t index, int32_t field, char* out, int32_t cap) {
    if (!e) return -1;
    const auto& roles = CENG(e)->midiRoles();
    if (index < 0 || index >= static_cast<int32_t>(roles.size()) || field < 0 || field > 3) return -1;
    const auto& r = roles[static_cast<size_t>(index)];
    const std::string& s = field == 0 ? r.id : field == 1 ? r.name : field == 2 ? r.outputUid : r.outputName;
    if (out && cap > 0) {
        const size_t n = std::min(s.size(), static_cast<size_t>(cap - 1));
        std::memcpy(out, s.data(), n);
        out[n] = '\0';
    }
    return static_cast<int32_t>(s.size());
}
NotaResult nota_midi_role_rebind(NotaEngine* e, const char* roleId, const char* uid, const char* name) {
    if (!e || !roleId) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->rebindMidiRole(roleId, uid ? uid : "", name ? name : "") ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_engine_add_bass_synth_track(NotaEngine* e) {
    return e ? ENG(e)->addBassSynthTrack() : 0;
}
int32_t nota_engine_add_pendulum_synth_track(NotaEngine* e) {
    return e ? ENG(e)->addPendulumSynthTrack() : 0;
}
int32_t nota_engine_add_operator_synth_track(NotaEngine* e) {
    return e ? ENG(e)->addOperatorSynthTrack() : 0;
}
int32_t nota_engine_add_grain_synth_track(NotaEngine* e) {
    return e ? ENG(e)->addGrainSynthTrack() : 0;
}
int32_t nota_engine_add_flux_synth_track(NotaEngine* e) {
    return e ? ENG(e)->addFluxSynthTrack() : 0;
}
int32_t nota_engine_add_rhythm_track(NotaEngine* e) {
    return e ? ENG(e)->addRhythmSynthTrack() : 0;
}
int32_t nota_engine_add_monolith_track(NotaEngine* e) {
    return e ? ENG(e)->addMonolithTrack() : 0;
}
int32_t nota_engine_add_pentad_track(NotaEngine* e) {
    return e ? ENG(e)->addPentadTrack() : 0;
}
int32_t nota_engine_add_consort_track(NotaEngine* e) {
    return e ? ENG(e)->addConsortTrack() : 0;
}
int32_t nota_engine_add_keys_track(NotaEngine* e) {
    return e ? ENG(e)->addKeysTrack() : 0;
}
int32_t nota_engine_add_mosaic_track(NotaEngine* e) {
    return e ? ENG(e)->addMosaicTrack() : 0;
}
int32_t nota_engine_add_twin_track(NotaEngine* e) {
    return e ? ENG(e)->addTwinTrack() : 0;
}
int32_t nota_track_mosaic_set_program(NotaEngine* e, int32_t track_id, const char* text, int32_t checkpoint) {
    return e && text && ENG(e)->mosaicSetProgram(track_id, std::string(text), checkpoint != 0) ? 1 : 0;
}
int32_t nota_track_mosaic_program(const NotaEngine* e, int32_t track_id, char* out, int32_t cap) {
    if (!e) return 0;
    const std::string s = CENG(e)->mosaicProgram(track_id);
    if (out && cap > 0) std::memcpy(out, s.data(), std::min<size_t>(s.size(), static_cast<size_t>(cap)));
    return static_cast<int32_t>(s.size());
}
int32_t nota_track_mosaic_status(const NotaEngine* e, int32_t track_id, NotaMosaicStatus* out) {
    return e && out && CENG(e)->mosaicStatus(track_id, out) ? 1 : 0;
}
int64_t nota_track_mosaic_zone_sample_id(const NotaEngine* e, int32_t track_id, int32_t zone) {
    return e ? CENG(e)->mosaicZoneSampleId(track_id, zone) : 0;
}
void nota_path_root_set(const char* name, const char* path) {
    if (name && path) nota::mosaic::setRoot(std::string(name), std::string(path));
}
void nota_track_instrument_action(NotaEngine* e, int32_t track_id, int32_t id, int32_t iarg, float farg) {
    if (e) ENG(e)->instrumentAction(track_id, id, iarg, farg);
}
int32_t nota_track_instrument_set_state_undoable(NotaEngine* e, int32_t track_id, const uint8_t* data, int32_t size) {
    return e && ENG(e)->instrumentSetStateUndoable(track_id, -1, -1, data, size) ? 1 : 0;
}
int32_t nota_track_rhythm_set_voice_sample(NotaEngine* e, int32_t track_id, int32_t voice, const char* path) {
    if (!e || !path) return 0;
    return ENG(e)->setRhythmVoiceSample(track_id, voice, std::string(path)) ? 1 : 0;
}
int32_t nota_track_rhythm_voice_info(const NotaEngine* e, int32_t track_id, int32_t voice, NotaSamplerInfo* out) {
    return (e && CENG(e)->rhythmVoiceInfo(track_id, voice, out)) ? 1 : 0;
}
int32_t nota_track_rhythm_voice_source(const NotaEngine* e, int32_t track_id, int32_t voice) {
    return e ? CENG(e)->rhythmVoiceSource(track_id, voice) : 0;
}
int32_t nota_rhythm_voice_device_count(const NotaEngine* e, int32_t t, int32_t v) {
    return e ? CENG(e)->rhythmVoiceDeviceCount(t, v) : 0;
}
int32_t nota_rhythm_add_voice_device(NotaEngine* e, int32_t t, int32_t v, int32_t kind) {
    return e ? ENG(e)->rhythmAddVoiceDevice(t, v, kind) : -1;
}
int32_t nota_rhythm_remove_voice_device(NotaEngine* e, int32_t t, int32_t v, int32_t d) {
    return (e && ENG(e)->rhythmRemoveVoiceDevice(t, v, d)) ? 1 : 0;
}
int32_t nota_rhythm_move_voice_device(NotaEngine* e, int32_t t, int32_t v, int32_t from, int32_t to) {
    return (e && ENG(e)->rhythmMoveVoiceDevice(t, v, from, to)) ? 1 : 0;
}
const char* nota_rhythm_voice_device_name(const NotaEngine* e, int32_t t, int32_t v, int32_t d) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->displayName() : "";
}
int32_t nota_rhythm_voice_device_builtin_kind(const NotaEngine* e, int32_t t, int32_t v, int32_t d) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->builtinKind() : -1;
}
int32_t nota_rhythm_voice_device_param_count(const NotaEngine* e, int32_t t, int32_t v, int32_t d) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->paramCount() : 0;
}
const char* nota_rhythm_voice_device_param_name(const NotaEngine* e, int32_t t, int32_t v, int32_t d, int32_t p) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->paramName(p) : "";
}
float nota_rhythm_voice_device_param_min(const NotaEngine* e, int32_t t, int32_t v, int32_t d, int32_t p) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->paramMin(p) : 0.0f;
}
float nota_rhythm_voice_device_param_max(const NotaEngine* e, int32_t t, int32_t v, int32_t d, int32_t p) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->paramMax(p) : 1.0f;
}
float nota_rhythm_voice_device_param_get(const NotaEngine* e, int32_t t, int32_t v, int32_t d, int32_t p) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->getParam(p) : 0.0f;
}
void nota_rhythm_voice_device_param_set(NotaEngine* e, int32_t t, int32_t v, int32_t d, int32_t p, float value) {
    if (e) ENG(e)->rhythmVoiceDeviceParamSet(t, v, d, p, value);
}
int32_t nota_rhythm_voice_device_bypassed(const NotaEngine* e, int32_t t, int32_t v, int32_t d) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return (dev && dev->bypassed()) ? 1 : 0;
}
void nota_rhythm_set_voice_device_bypassed(NotaEngine* e, int32_t t, int32_t v, int32_t d, int32_t bypassed) {
    if (nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr) dev->setBypassed(bypassed != 0);
}
float nota_rhythm_voice_device_gain_reduction(const NotaEngine* e, int32_t t, int32_t v, int32_t d) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->gainReductionDb() : 0.0f;
}
int32_t nota_rhythm_voice_device_scope(const NotaEngine* e, int32_t t, int32_t v, int32_t d, float* out, int32_t n) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->scopeRead(out, n) : 0;
}
int32_t nota_rhythm_voice_device_layer_wave(
    const NotaEngine* e, int32_t t, int32_t v, int32_t d, int32_t layer, float* out, int32_t n) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    return dev ? dev->layerWave(layer, out, n) : 0;
}
int32_t nota_rhythm_voice_device_text(
    const NotaEngine* e, int32_t t, int32_t v, int32_t d, int32_t id, char* out, int32_t cap) {
    nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr;
    const std::string s = dev ? dev->deviceText(id) : std::string{};
    const int32_t n = static_cast<int32_t>(s.size());
    if (out && cap > 0) {
        const int32_t m = std::min(n, cap - 1);
        std::memcpy(out, s.data(), static_cast<size_t>(m));
        out[m] = '\0';
    }
    return n; // full length (probe with a null buffer, then fetch)
}
void nota_rhythm_voice_device_action(
    NotaEngine* e, int32_t t, int32_t v, int32_t d, int32_t id, int32_t iarg, float farg) {
    if (nota::Device* dev = e ? CENG(e)->rhythmVoiceDevice(t, v, d) : nullptr) dev->deviceAction(id, iarg, farg);
}
const char* nota_rhythm_kit_name(const NotaEngine* e, int32_t t) {
    static std::string s;
    s = e ? CENG(e)->rhythmKitName(t) : std::string{};
    return s.c_str();
}
void nota_rhythm_set_kit_name(NotaEngine* e, int32_t t, const char* name) {
    if (e) ENG(e)->setRhythmKitName(t, name ? name : "");
}
const char* nota_rhythm_macro_name(const NotaEngine* e, int32_t t, int32_t m) {
    static std::string s;
    s = e ? CENG(e)->rhythmMacroName(t, m) : std::string{};
    return s.c_str();
}
void nota_rhythm_set_macro_name(NotaEngine* e, int32_t t, int32_t m, const char* name) {
    if (e) ENG(e)->setRhythmMacroName(t, m, name ? name : "");
}
int32_t nota_rhythm_add_macro_mapping(
    NotaEngine* e, int32_t t, int32_t m, int32_t v, int32_t d, int32_t p, float lo, float hi) {
    return e ? ENG(e)->rhythmAddMacroMapping(t, m, v, d, p, lo, hi) : -1;
}
int32_t nota_rhythm_macro_mapping_count(const NotaEngine* e, int32_t t) {
    return e ? CENG(e)->rhythmMacroMappingCount(t) : 0;
}
int32_t nota_rhythm_macro_mapping_info(const NotaEngine* e, int32_t t, int32_t i, int32_t* m, int32_t* v, int32_t* d,
    int32_t* p, float* lo, float* hi, int32_t* curve) {
    int32_t a = 0, b = 0, c = -1, pp = 0, cv = 0;
    float l = 0.0f, h = 1.0f;
    if (!e || !CENG(e)->rhythmMacroMappingInfo(t, i, a, b, c, pp, l, h, cv)) return 0;
    if (m) *m = a;
    if (v) *v = b;
    if (d) *d = c;
    if (p) *p = pp;
    if (lo) *lo = l;
    if (hi) *hi = h;
    if (curve) *curve = cv;
    return 1;
}
int32_t nota_rhythm_remove_macro_mapping(NotaEngine* e, int32_t t, int32_t i) {
    return (e && ENG(e)->rhythmRemoveMacroMapping(t, i)) ? 1 : 0;
}
int32_t nota_rhythm_set_macro_mapping_range(NotaEngine* e, int32_t t, int32_t i, float lo, float hi) {
    return (e && ENG(e)->rhythmSetMacroMappingRange(t, i, lo, hi)) ? 1 : 0;
}
int32_t nota_rhythm_set_macro_mapping_curve(NotaEngine* e, int32_t t, int32_t i, int32_t curve) {
    return (e && ENG(e)->rhythmSetMacroMappingCurve(t, i, curve)) ? 1 : 0;
}
void nota_rhythm_clear_macros(NotaEngine* e, int32_t t) {
    if (e) ENG(e)->rhythmClearMacros(t);
}
int32_t nota_track_set_grain_sample(NotaEngine* e, int32_t track_id, const char* path, int32_t root) {
    if (!e || !path) return 0;
    return ENG(e)->setTrackGrainSample(track_id, std::string(path), root) ? 1 : 0;
}
int32_t nota_track_set_grain_root(NotaEngine* e, int32_t track_id, int32_t root) {
    return (e && ENG(e)->setTrackGrainRoot(track_id, root)) ? 1 : 0;
}
int32_t nota_track_grain_info(const NotaEngine* e, int32_t track_id, NotaSamplerInfo* out) {
    return (e && CENG(e)->grainInfo(track_id, out)) ? 1 : 0;
}
int32_t nota_track_grain_play_positions(const NotaEngine* e, int32_t track_id, float* out, int32_t max_n) {
    return e ? CENG(e)->grainPlayPositions(track_id, out, max_n) : 0;
}
int32_t nota_track_active_voices(const NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->instrumentVoiceCount(track_id) : -1;
}
int32_t nota_track_held_notes(const NotaEngine* e, int32_t track_id, int32_t* out, int32_t max_n) {
    return e ? CENG(e)->instrumentHeldNotes(track_id, out, max_n) : 0;
}
int32_t nota_track_instrument_scope(const NotaEngine* e, int32_t track_id, float* out, int32_t max_n) {
    return e ? CENG(e)->instrumentScope(track_id, out, max_n) : 0;
}
int32_t nota_track_instrument_output(const NotaEngine* e, int32_t track_id, float* out, int32_t max_n) {
    return e ? CENG(e)->instrumentOutput(track_id, out, max_n) : 0;
}
int32_t nota_engine_add_sampler_track(NotaEngine* e, const char* path, int32_t root, int32_t loop) {
    if (!e || !path) return 0;
    return ENG(e)->addSamplerTrack(std::string(path), root, loop != 0);
}
int32_t nota_engine_add_sampler_instrument_track(NotaEngine* e) {
    return e ? ENG(e)->addSamplerInstrumentTrack() : 0;
}
int32_t nota_track_set_sampler_sample(NotaEngine* e, int32_t track_id, const char* path, int32_t root) {
    if (!e || !path) return 0;
    return ENG(e)->setTrackSamplerSample(track_id, std::string(path), root) ? 1 : 0;
}
int32_t nota_track_set_sampler_root(NotaEngine* e, int32_t track_id, int32_t root) {
    return (e && ENG(e)->setTrackSamplerRoot(track_id, root)) ? 1 : 0;
}
float nota_track_sampler_play_position(const NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->samplerPlayPosition(track_id) : -1.0f;
}

// ---- Arrangement geometry (M4) --------------------------------------------

int32_t nota_engine_get_track_info(const NotaEngine* e, int32_t index, NotaTrackInfo* out) {
    return (e && CENG(e)->trackInfo(index, out)) ? 1 : 0;
}
int32_t nota_track_get_clip_info(const NotaEngine* e, int32_t track_id, int32_t clip_index, NotaClipInfo* out) {
    return (e && CENG(e)->clipInfo(track_id, clip_index, out)) ? 1 : 0;
}
NotaResult nota_clip_move(NotaEngine* e, int32_t track_id, int32_t clip_index, double new_start_beat) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->moveClip(track_id, clip_index, new_start_beat) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_move_to_track(
    NotaEngine* e, int32_t src_track_id, int32_t clip_index, int32_t source_track_id, double new_start_beat) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->moveClipToTrack(src_track_id, clip_index, source_track_id, new_start_beat) ? NOTA_OK
                                                                                              : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clips_block_move(NotaEngine* e, const int32_t* track_ids, const int32_t* clip_indices,
    const int32_t* dest_track_ids, const double* new_starts, int32_t n) {
    if (!e || !track_ids || !clip_indices || !dest_track_ids || !new_starts || n <= 0) return NOTA_ERR_INVALID_ARG;
    std::vector<Engine::ClipMoveReq> moves;
    moves.reserve(n);
    for (int32_t i = 0; i < n; ++i) moves.push_back({track_ids[i], clip_indices[i], dest_track_ids[i], new_starts[i]});
    return ENG(e)->moveClipBlock(moves) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_trim(
    NotaEngine* e, int32_t track_id, int32_t clip_index, double new_start_beat, double new_length_beats) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->trimClip(track_id, clip_index, new_start_beat, new_length_beats) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_resize_audio(
    NotaEngine* e, int32_t track_id, int32_t clip_index, double new_start_beat, double new_length_beats) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->resizeAudioClip(track_id, clip_index, new_start_beat, new_length_beats) ? NOTA_OK
                                                                                           : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_source_region(
    NotaEngine* e, int32_t track_id, int32_t clip_index, double offset_frames, int64_t length_frames) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipSourceRegion(track_id, clip_index, offset_frames, length_frames) ? NOTA_OK
                                                                                           : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_warp_trim(
    NotaEngine* e, int32_t track_id, int32_t clip_index, double play_start, double play_end) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipWarpTrim(track_id, clip_index, play_start, play_end) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_gain(NotaEngine* e, int32_t track_id, int32_t clip_index, float gain) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipGain(track_id, clip_index, gain) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_clip_get_adsr(const NotaEngine* e, int32_t track_id, int32_t clip_index, NotaClipAdsr* out) {
    return (e && CENG(e)->clipAdsr(track_id, clip_index, out)) ? 1 : 0;
}
NotaResult nota_clip_set_adsr(NotaEngine* e, int32_t track_id, int32_t clip_index, const NotaClipAdsr* adsr) {
    if (!e || !adsr) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipAdsr(track_id, clip_index, *adsr) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_active(NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t active) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipActive(track_id, clip_index, active != 0) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_pitch(NotaEngine* e, int32_t track_id, int32_t clip_index, float semitones) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipPitch(track_id, clip_index, semitones) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_reverse(NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t reversed) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipReverse(track_id, clip_index, reversed != 0) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_warp(NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t enabled, int32_t mode) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipWarp(track_id, clip_index, enabled != 0, mode) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_warp_length(NotaEngine* e, int32_t track_id, int32_t clip_index, double beats) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipWarpLength(track_id, clip_index, beats) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
double nota_clip_auto_warp(NotaEngine* e, int32_t track_id, int32_t clip_index) {
    return e ? ENG(e)->autoWarpClip(track_id, clip_index) : 0.0;
}
void nota_engine_set_defer_warp_build(NotaEngine* e, int32_t defer) {
    if (e) ENG(e)->setDeferWarpBuild(defer != 0);
}
int64_t nota_engine_warp_build_step(NotaEngine* e, int32_t max_frames) {
    return e ? ENG(e)->warpBuildStep(max_frames) : 0;
}
int64_t nota_engine_warp_build_poll(NotaEngine* e) {
    return e ? ENG(e)->warpBuildPoll() : 0;
}
int64_t nota_engine_warp_build_remaining(const NotaEngine* e) {
    return e ? CENG(e)->warpBuildRemainingFrames() : 0;
}
double nota_clip_beat_warp(NotaEngine* e, int32_t track_id, int32_t clip_index) {
    return e ? ENG(e)->beatWarpClip(track_id, clip_index) : 0.0;
}
int32_t nota_clip_volume_env_get(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, NotaAutomationPoint* out, int32_t cap) {
    return e ? CENG(e)->getAudioClipVolumeEnvelope(track_id, clip_index, out, cap) : 0;
}
NotaResult nota_clip_volume_env_set(
    NotaEngine* e, int32_t track_id, int32_t clip_index, const NotaAutomationPoint* pts, int32_t count) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setAudioClipVolumeEnvelope(track_id, clip_index, pts, count) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_clip_pan_env_get(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, NotaAutomationPoint* out, int32_t cap) {
    return e ? CENG(e)->getAudioClipPanEnvelope(track_id, clip_index, out, cap) : 0;
}
NotaResult nota_clip_pan_env_set(
    NotaEngine* e, int32_t track_id, int32_t clip_index, const NotaAutomationPoint* pts, int32_t count) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setAudioClipPanEnvelope(track_id, clip_index, pts, count) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_midi_clip_env_get(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t kind, NotaAutomationPoint* out, int32_t cap) {
    return e ? CENG(e)->getMidiClipEnvelope(track_id, clip_index, kind, out, cap) : 0;
}
NotaResult nota_midi_clip_env_set(
    NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t kind, const NotaAutomationPoint* pts, int32_t count) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setMidiClipEnvelope(track_id, clip_index, kind, pts, count) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_warp_markers(
    NotaEngine* e, int32_t track_id, int32_t clip_index, const double* src, const double* beats, int32_t count) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipWarpMarkers(track_id, clip_index, src, beats, count) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_clip_get_warp_markers(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, double* out_src, double* out_beat, int32_t max_count) {
    return e ? CENG(e)->clipWarpMarkers(track_id, clip_index, out_src, out_beat, max_count) : 0;
}
int32_t nota_clip_split(NotaEngine* e, int32_t track_id, int32_t clip_index, double at_beat) {
    return e ? ENG(e)->splitClip(track_id, clip_index, at_beat) : -1;
}
void nota_engine_set_split_fades(NotaEngine* e, int32_t on) {
    if (e) ENG(e)->setSplitFades(on != 0);
}
int32_t nota_engine_split_fades(const NotaEngine* e) {
    return (e && CENG(e)->splitFades()) ? 1 : 0;
}
int32_t nota_clip_duplicate(NotaEngine* e, int32_t track_id, int32_t clip_index) {
    return e ? ENG(e)->duplicateClip(track_id, clip_index) : -1;
}
NotaResult nota_clip_delete(NotaEngine* e, int32_t track_id, int32_t clip_index) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->deleteClip(track_id, clip_index) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_copy(NotaEngine* e, int32_t track_id, int32_t clip_index) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->copyClip(track_id, clip_index) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_cut(NotaEngine* e, int32_t track_id, int32_t clip_index) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->cutClip(track_id, clip_index) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_clip_paste(NotaEngine* e, int32_t source_track_id, double at_beat) {
    return e ? ENG(e)->pasteClip(source_track_id, at_beat) : -1;
}
int32_t nota_clip_clipboard_kind(NotaEngine* e) {
    return e ? CENG(e)->clipboardClipKind() : -1;
}

// --- block clip clipboard (multi-selection) ---------------------------------
namespace {
std::vector<std::pair<int32_t, int32_t>> makeSel(const int32_t* track_ids, const int32_t* clip_indices, int32_t n) {
    std::vector<std::pair<int32_t, int32_t>> sel;
    if (track_ids && clip_indices && n > 0) {
        sel.reserve(n);
        for (int32_t i = 0; i < n; ++i) sel.emplace_back(track_ids[i], clip_indices[i]);
    }
    return sel;
}
} // namespace

NotaResult nota_clips_fade_splits(NotaEngine* e, const int32_t* track_ids, const int32_t* clip_indices, int32_t n) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->fadeTouchingSplits(makeSel(track_ids, clip_indices, n)) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clips_block_copy(NotaEngine* e, const int32_t* track_ids, const int32_t* clip_indices, int32_t n) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->copyClipBlock(makeSel(track_ids, clip_indices, n)) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clips_block_cut(NotaEngine* e, const int32_t* track_ids, const int32_t* clip_indices, int32_t n) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->cutClipBlock(makeSel(track_ids, clip_indices, n)) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_clips_block_paste(NotaEngine* e, double at_beat, int32_t source_track_id) {
    return e ? ENG(e)->pasteClipBlock(at_beat, source_track_id) : 0;
}
double nota_clips_block_duplicate(NotaEngine* e, const int32_t* track_ids, const int32_t* clip_indices, int32_t n) {
    return e ? ENG(e)->duplicateClipBlock(makeSel(track_ids, clip_indices, n)) : -1.0;
}
int32_t nota_clips_block_count(NotaEngine* e) {
    return e ? CENG(e)->clipboardBlockCount() : 0;
}
NotaResult nota_clips_copy_range(NotaEngine* e, const int32_t* track_ids, int32_t n, double start, double end) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    std::vector<int32_t> ids;
    if (track_ids && n > 0) ids.assign(track_ids, track_ids + n);
    return ENG(e)->copyRange(ids, start, end) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clips_cut_range(NotaEngine* e, const int32_t* track_ids, int32_t n, double start, double end) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    std::vector<int32_t> ids;
    if (track_ids && n > 0) ids.assign(track_ids, track_ids + n);
    return ENG(e)->cutRange(ids, start, end) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_clips_to_session(
    NotaEngine* e, const int32_t* track_ids, const int32_t* clip_indices, int32_t n, int32_t start_scene) {
    return e ? ENG(e)->arrangementClipsToSession(makeSel(track_ids, clip_indices, n), start_scene) : -1;
}
int32_t nota_clips_block_paste_to_session(NotaEngine* e, int32_t dest_track_id, int32_t start_scene) {
    return e ? ENG(e)->pasteClipBlockToSession(dest_track_id, start_scene) : -1;
}
int32_t nota_session_slots_to_arrangement(
    NotaEngine* e, const int32_t* track_ids, const int32_t* scenes, int32_t n, double at_beat, int32_t dest_track_id) {
    return e ? ENG(e)->sessionSlotsToArrangement(makeSel(track_ids, scenes, n), at_beat, dest_track_id) : 0;
}
// Writes the last block paste/duplicate's placed clips into out_track_ids/out_clip_indices
// (up to cap pairs) and returns the total count produced.
int32_t nota_clips_last_placed(NotaEngine* e, int32_t* out_track_ids, int32_t* out_clip_indices, int32_t cap) {
    if (!e) return 0;
    const auto& placed = CENG(e)->lastPlaced();
    const int32_t n = static_cast<int32_t>(placed.size());
    if (out_track_ids && out_clip_indices) {
        const int32_t m = std::min(n, cap);
        for (int32_t i = 0; i < m; ++i) {
            out_track_ids[i] = placed[i].first;
            out_clip_indices[i] = placed[i].second;
        }
    }
    return n;
}
NotaResult nota_clips_delete_range(NotaEngine* e, const int32_t* track_ids, int32_t n, double start, double end) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    std::vector<int32_t> ids;
    if (track_ids && n > 0) ids.assign(track_ids, track_ids + n);
    return ENG(e)->deleteClipsInRange(ids, start, end) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
double nota_clips_duplicate_range(NotaEngine* e, const int32_t* track_ids, int32_t n, double start, double end) {
    if (!e) return -1.0;
    std::vector<int32_t> ids;
    if (track_ids && n > 0) ids.assign(track_ids, track_ids + n);
    return ENG(e)->duplicateRange(ids, start, end);
}
NotaResult nota_arrangement_insert_time(NotaEngine* e, double at, double len, int32_t duplicate) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->insertTime(at, len, duplicate != 0) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clips_split_range(NotaEngine* e, const int32_t* track_ids, int32_t n, double start, double end) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    std::vector<int32_t> ids;
    if (track_ids && n > 0) ids.assign(track_ids, track_ids + n);
    return ENG(e)->splitClipsAtRange(ids, start, end) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clips_consolidate_range(NotaEngine* e, const int32_t* track_ids, int32_t n, double start, double end) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    std::vector<int32_t> ids;
    if (track_ids && n > 0) ids.assign(track_ids, track_ids + n);
    return ENG(e)->consolidateRange(ids, start, end) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
void nota_engine_set_automation_lock(NotaEngine* e, int32_t locked) {
    if (e) ENG(e)->setAutomationLock(locked != 0);
}
int32_t nota_engine_automation_lock(const NotaEngine* e) {
    return (e && CENG(e)->automationLock()) ? 1 : 0;
}
int32_t nota_engine_last_move_kept_device_automation(const NotaEngine* e) {
    return (e && CENG(e)->lastMoveKeptDeviceAutomation()) ? 1 : 0;
}
NotaResult nota_clip_set_name(NotaEngine* e, int32_t track_id, int32_t clip_index, const char* name) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipName(track_id, clip_index, name ? std::string(name) : std::string{}) ? NOTA_OK
                                                                                               : NOTA_ERR_INVALID_ARG;
}
int32_t nota_clip_get_name(NotaEngine* e, int32_t track_id, int32_t clip_index, char* out, int32_t cap) {
    return e ? CENG(e)->clipName(track_id, clip_index, out, cap) : 0;
}
NotaResult nota_track_set_name(NotaEngine* e, int32_t track_id, const char* name) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackName(track_id, name ? std::string(name) : std::string{}) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_get_name(NotaEngine* e, int32_t track_id, char* out, int32_t cap) {
    return e ? CENG(e)->trackName(track_id, out, cap) : 0;
}
NotaResult nota_track_set_color(NotaEngine* e, int32_t track_id, int32_t color_index) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackColorIndex(track_id, color_index) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_get_color(NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->trackColorIndex(track_id) : -1;
}
NotaResult nota_track_set_piano_fold(NotaEngine* e, int32_t track_id, int32_t on) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackPianoFold(track_id, on != 0) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_get_piano_fold(NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->trackPianoFold(track_id) : -1;
}
NotaResult nota_track_set_edit_link(NotaEngine* e, int32_t track_id, int32_t on) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackEditLink(track_id, on != 0) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_get_edit_link(NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->trackEditLink(track_id) : -1;
}
NotaResult nota_track_copy(NotaEngine* e, int32_t track_id) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->copyTrack(track_id) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_paste(NotaEngine* e) {
    return e ? ENG(e)->pasteTrack() : -1;
}
NotaResult nota_track_copy_many(NotaEngine* e, const int32_t* track_ids, int32_t n) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->copyTracks(track_ids, n) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_paste_after(NotaEngine* e, int32_t after_track_id, int32_t* out_ids, int32_t cap) {
    return e ? ENG(e)->pasteTracks(after_track_id, out_ids, cap) : -1;
}
int32_t nota_track_has_clipboard(NotaEngine* e) {
    return (e && CENG(e)->hasTrackClipboard()) ? 1 : 0;
}
NotaResult nota_track_set_record_input(NotaEngine* e, int32_t track_id, int32_t source) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackRecordInput(track_id, source);
    return NOTA_OK;
}
int32_t nota_track_get_record_input(NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->trackRecordInput(track_id) : 0;
}
NotaResult nota_track_set_input_channels(NotaEngine* e, int32_t track_id, int32_t channels) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackInputChannels(track_id, channels);
    return NOTA_OK;
}
int32_t nota_track_get_input_channels(NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->trackInputChannels(track_id) : 0;
}
NotaResult nota_track_set_input(NotaEngine* e, int32_t track_id, int32_t first, int32_t width) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackInput(track_id, first, width) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_get_input(const NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->trackInput(track_id) : -1;
}
int32_t nota_track_input_available(const NotaEngine* e, int32_t track_id) {
    return (e && CENG(e)->trackInputAvailable(track_id)) ? 1 : 0;
}
NotaResult nota_track_set_midi_input(NotaEngine* e, int32_t track_id, int32_t source, int32_t channel) {
    if (!e || channel < 0 || channel > 16) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackMidiInput(track_id, source, channel) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_get_midi_input(const NotaEngine* e, int32_t track_id) {
    if (!e) return 0;
    return (CENG(e)->trackMidiInputSource(track_id) + 2) | (CENG(e)->trackMidiInputChannel(track_id) << 8);
}
NotaResult nota_track_set_midi_input_uid(NotaEngine* e, int32_t track_id, const char* uid, int32_t channel) {
    if (!e || channel < 0 || channel > 16) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackMidiInputUid(track_id, uid ? uid : "", channel) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_get_midi_input_uid(const NotaEngine* e, int32_t track_id, char* out, int32_t cap) {
    if (!e) return 0;
    const std::string uid = CENG(e)->trackMidiInputUid(track_id);
    if (out && cap > 0) {
        const size_t n = std::min(uid.size(), static_cast<size_t>(cap - 1));
        std::memcpy(out, uid.data(), n);
        out[n] = '\0';
    }
    return static_cast<int32_t>(uid.size());
}
NotaResult nota_track_set_midi_inputs(NotaEngine* e, int32_t trackId, int32_t all, uint16_t allChannels,
    const char* const* uids, const char* const* names, const uint16_t* masks, int32_t count) {
    if (!e || count < 0 || (count > 0 && (!uids || !masks))) return NOTA_ERR_INVALID_ARG;
    std::vector<nota::Track::InputRoute> routes;
    for (int32_t i = 0; i < count; ++i)
        if (uids[i]) routes.push_back({uids[i], names && names[i] ? names[i] : "", masks[i]});
    return ENG(e)->setTrackMidiInputs(trackId, all != 0, allChannels, std::move(routes)) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_midi_input_count(const NotaEngine* e, int32_t trackId) {
    auto t = e ? CENG(e)->trackForMidiInput(trackId) : nullptr;
    if (!t || t->type() != nota::TrackType::Instrument) return -2;
    return t->midiInputAll ? -1 : static_cast<int32_t>(t->midiInputRoutes.size());
}
uint16_t nota_track_midi_input_all_channels(const NotaEngine* e, int32_t trackId) {
    auto t = e ? CENG(e)->trackForMidiInput(trackId) : nullptr;
    return t ? t->midiInputAllChannels : 0;
}
int32_t nota_track_midi_input_at(const NotaEngine* e, int32_t trackId, int32_t index, int32_t field, char* out, int32_t cap,
    uint16_t* mask) {
    auto t = e ? CENG(e)->trackForMidiInput(trackId) : nullptr;
    if (!t || t->midiInputAll || index < 0 || index >= static_cast<int32_t>(t->midiInputRoutes.size())) return -1;
    const auto& r = t->midiInputRoutes[static_cast<size_t>(index)];
    if (mask) *mask = r.channels;
    const std::string& s = field == 1 ? r.name : r.uid;
    if (out && cap > 0) {
        const size_t n = std::min(s.size(), static_cast<size_t>(cap - 1));
        std::memcpy(out, s.data(), n);
        out[n] = '\0';
    }
    return static_cast<int32_t>(s.size());
}
int32_t nota_midi_source_of_uid(const NotaEngine* e, const char* uid) {
    return e && uid ? CENG(e)->midiSourceOfUid(uid) : -1;
}
void nota_engine_push_midi_for_test(NotaEngine* e, int32_t source, int32_t status, int32_t channel, int32_t d1, int32_t d2) {
    if (e) ENG(e)->pushMidiForTest(source, status & 0xF0, channel & 0x0F, d1 & 0x7F, d2 & 0x7F);
}
int32_t nota_audio_input_channel_count(const NotaEngine* e) {
    return e ? CENG(e)->inputChannelCount() : 0;
}
int32_t nota_audio_input_channel_name(const NotaEngine* e, int32_t index, char* out, int32_t cap) {
    if (!e) return 0;
    const std::string name = CENG(e)->inputChannelName(index);
    if (out && cap > 0) {
        const size_t n = std::min(name.size(), static_cast<size_t>(cap - 1));
        std::memcpy(out, name.data(), n);
        out[n] = '\0';
    }
    return static_cast<int32_t>(name.size());
}
int32_t nota_audio_input_probe(NotaEngine* e) {
    return e ? ENG(e)->probeAudioInput() : 0;
}
void nota_audio_input_set_disabled(NotaEngine* e, const int32_t* channels, int32_t count) {
    if (e) ENG(e)->setDisabledInputs(channels, count);
}
void nota_engine_feed_input_test(NotaEngine* e, const float* interleaved, int32_t frames, int32_t channels) {
    if (e && interleaved && frames > 0 && channels > 0) ENG(e)->feedInputForTest(interleaved, frames, channels);
}
void nota_engine_set_test_input_device(NotaEngine* e, int32_t channels) {
    if (e) ENG(e)->setTestInputDevice(channels);
}

// --- Cue and output routing (specs/089) ---------------------------------------------------
NotaResult nota_track_set_cue(NotaEngine* e, int32_t track_id, int32_t on) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackCue(track_id, on != 0) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_get_cue(const NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->trackCue(track_id) : -1;
}
int32_t nota_audio_output_channel_count(const NotaEngine* e) {
    return e ? CENG(e)->outputChannelCount() : 0;
}
int32_t nota_audio_output_channel_name(const NotaEngine* e, int32_t index, char* out, int32_t cap) {
    if (!e) return 0;
    const std::string name = CENG(e)->outputChannelName(index);
    if (out && cap > 0) {
        const size_t n = std::min(name.size(), static_cast<size_t>(cap - 1));
        std::memcpy(out, name.data(), n);
        out[n] = '\0';
    }
    return static_cast<int32_t>(name.size());
}
NotaResult nota_audio_set_output_routing(NotaEngine* e, int32_t main_first, int32_t main_width, int32_t cue_first,
    int32_t cue_width) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    const nota::OutputRouting r{main_first, main_width, cue_first < 0 ? -1 : cue_first, cue_width};
    return ENG(e)->setOutputRouting(r) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_audio_output_routing_state(const NotaEngine* e) {
    return e ? CENG(e)->outputRoutingState() : 0;
}
void nota_engine_set_test_output_device(NotaEngine* e, int32_t channels) {
    if (e) ENG(e)->setTestOutputDevice(channels);
}
int32_t nota_audio_scatter_test(const NotaEngine* e, const float* main_in, const float* cue_in, float* device_out,
    int32_t device_channels, int32_t frames) {
    if (!e || !main_in || !device_out || device_channels <= 0 || frames <= 0) return 0;
    const nota::ResolvedRouting r = nota::resolveRouting(CENG(e)->outputRouting(), device_channels);
    nota::scatterOutputs(main_in, r.cueWidth > 0 ? cue_in : nullptr, device_out, device_channels, frames, r);
    return r.flags;
}
NotaResult nota_track_set_monitor(NotaEngine* e, int32_t track_id, int32_t on) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackMonitor(track_id, on != 0);
    return NOTA_OK;
}
int32_t nota_track_get_monitor(NotaEngine* e, int32_t track_id) {
    return (e && CENG(e)->trackMonitor(track_id)) ? 1 : 0;
}
void nota_engine_push_monitor_frames(NotaEngine* e, const float* interleaved_stereo, int32_t frames) {
    if (e && interleaved_stereo && frames > 0) ENG(e)->pushMonitorFramesForTest(interleaved_stereo, frames);
}

void nota_engine_set_monitor_input_test(NotaEngine* e, double sample_rate, int32_t block_frames) {
    if (e) ENG(e)->setMonitorInputForTest(sample_rate, block_frames);
}
NotaResult nota_track_set_midi_source(NotaEngine* e, int32_t track_id, int32_t source_track_id) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackMidiSource(track_id, source_track_id);
    return NOTA_OK;
}
NotaResult nota_track_set_midi_offset_ms(NotaEngine* e, int32_t track_id, double ms) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackMidiOffsetMs(track_id, ms);
    return NOTA_OK;
}
double nota_track_get_midi_offset_ms(NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->trackMidiOffsetMs(track_id) : 0.0;
}
NotaResult nota_track_set_articulation_map(NotaEngine* e, int32_t track_id, int32_t default_id,
    const NotaArticulationEntry* entries, int32_t entry_count, const NotaArticulationAction* actions, int32_t action_count,
    const char* map_json, int32_t map_json_len) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setTrackArticulationMap(
               track_id, default_id, entries, entry_count, actions, action_count, map_json, map_json_len)
               ? NOTA_OK
               : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_track_clear_articulation_map(NotaEngine* e, int32_t track_id) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->clearTrackArticulationMap(track_id) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_get_articulation_map_json(const NotaEngine* e, int32_t track_id, char* out, int32_t max_len) {
    return e ? CENG(e)->trackArticulationMapJson(track_id, out, max_len) : 0;
}
int32_t nota_track_get_midi_source(NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->trackMidiSource(track_id) : -1;
}

// --- freeze (M7) ---
int64_t nota_track_freeze_begin(NotaEngine* e, int32_t track_id, double length_beats) {
    return e ? ENG(e)->beginFreeze(track_id, length_beats) : 0;
}
void nota_track_freeze_end(NotaEngine* e, int32_t track_id) {
    if (e) ENG(e)->endFreeze(track_id);
}
void nota_track_freeze_cancel(NotaEngine* e) {
    if (e) ENG(e)->cancelFreeze();
}
int64_t nota_track_bounce_begin(NotaEngine* e, int32_t track_id, double length_beats) {
    return e ? ENG(e)->beginFreeze(track_id, length_beats, 0.0) : 0;
}
int64_t nota_track_bounce_range_begin(NotaEngine* e, int32_t track_id, double start_beat, double end_beat) {
    return e ? ENG(e)->beginFreeze(track_id, end_beat - start_beat, 0.0, start_beat) : 0;
}
int64_t nota_track_freeze_take(NotaEngine* e, float* out, int64_t cap_frames) {
    return e ? ENG(e)->takeFreezeCapture(out, cap_frames) : 0;
}
int32_t nota_track_paste_audio_frames(
    NotaEngine* e, int32_t track_id, const float* interleaved, int64_t frames, double at_beat, const char* name_utf8) {
    return e ? ENG(e)->pasteAudioFrames(track_id, interleaved, frames, at_beat, name_utf8 ? name_utf8 : "") : -1;
}
void nota_track_unfreeze(NotaEngine* e, int32_t track_id) {
    if (e) ENG(e)->unfreeze(track_id);
}
int32_t nota_track_is_frozen(const NotaEngine* e, int32_t track_id) {
    return (e && CENG(e)->trackFrozen(track_id)) ? 1 : 0;
}
int32_t nota_track_freeze_get_state(const NotaEngine* e, int32_t track_id, uint8_t* out, int32_t cap) {
    return e ? CENG(e)->freezeGetState(track_id, out, cap) : 0;
}
void nota_track_freeze_set_state(NotaEngine* e, int32_t track_id, const uint8_t* data, int32_t size) {
    if (e) ENG(e)->freezeSetState(track_id, data, size);
}

int32_t nota_track_add_midi_clip(NotaEngine* e, int32_t track_id, double start_beat, double length_beats) {
    if (!e) return -1;
    return ENG(e)->addMidiClip(track_id, start_beat, length_beats);
}
NotaResult nota_clip_set_notes(
    NotaEngine* e, int32_t track_id, int32_t clip_index, const NotaNoteData* notes, int32_t count) {
    if (!e || (count > 0 && !notes) || count < 0) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipNotes(track_id, clip_index, notes, count) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_clip_set_notes_live(
    NotaEngine* e, int32_t track_id, int32_t clip_index, const NotaNoteData* notes, int32_t count) {
    if (!e || (count > 0 && !notes) || count < 0) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipNotesLive(track_id, clip_index, notes, count) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_engine_live_held_notes(const NotaEngine* e, int32_t* out, int32_t max_n) {
    return e ? CENG(e)->liveHeldNotes(out, max_n) : 0;
}
int32_t nota_engine_record_held_notes(const NotaEngine* e, NotaRecordHeldNote* out, int32_t max_n, int32_t* track_id,
    int32_t* session_scene, double* now_beat) {
    if (!e) {
        if (track_id) *track_id = 0;
        if (session_scene) *session_scene = -1;
        if (now_beat) *now_beat = 0.0;
        return 0;
    }
    return CENG(e)->recordHeldNotes(out, max_n, track_id, session_scene, now_beat);
}
int32_t nota_clip_get_notes(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, NotaNoteData* out, int32_t max_notes) {
    if (!e || !out || max_notes <= 0) return 0;
    return CENG(e)->getClipNotes(track_id, clip_index, out, max_notes);
}
int32_t nota_clip_note_count(const NotaEngine* e, int32_t track_id, int32_t clip_index) {
    return e ? CENG(e)->clipNoteCount(track_id, clip_index) : 0;
}
int32_t nota_note_expr_create(NotaEngine* e, const NotaExprPoint* points, int32_t count) {
    return (e && points && count > 0) ? ENG(e)->createNoteExpr(points, count) : 0;
}
int32_t nota_note_expr_points(const NotaEngine* e, int32_t expr_id, NotaExprPoint* out, int32_t max_points) {
    return e ? CENG(e)->noteExprPoints(expr_id, out, max_points) : 0;
}

NotaResult nota_track_set_armed(NotaEngine* e, int32_t track_id, int32_t armed) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    ENG(e)->setTrackArmed(track_id, armed != 0);
    return NOTA_OK;
}

// ---- Audio persistence (M7-6b) --------------------------------------------

int32_t nota_track_get_audio_clip_info(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, NotaAudioClipInfo* out) {
    return (e && CENG(e)->audioClipInfo(track_id, clip_index, out)) ? 1 : 0;
}
int32_t nota_track_add_audio_clip_ex(NotaEngine* e, int32_t track_id, const char* path, double start_beat,
    double source_offset_frames, int64_t length_frames, float gain) {
    if (!e || !path) return -1;
    return ENG(e)->addAudioClipEx(track_id, std::string(path), start_beat, source_offset_frames, length_frames, gain);
}
int32_t nota_track_take_count(const NotaEngine* e, int32_t track_id) {
    return e ? CENG(e)->takeCount(track_id) : 0;
}
int32_t nota_track_take_info(const NotaEngine* e, int32_t track_id, int32_t index, NotaTakeInfo* out) {
    return (e && CENG(e)->takeInfo(track_id, index, out)) ? 1 : 0;
}
int32_t nota_track_take_peaks(const NotaEngine* e, int32_t track_id, int32_t index, float* out_min_max, int32_t max_points) {
    return e ? CENG(e)->takePeaks(track_id, index, out_min_max, max_points) : 0;
}
NotaResult nota_track_take_comp(NotaEngine* e, int32_t track_id, int32_t take_id, double start_beat, double end_beat) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->compTake(track_id, take_id, start_beat, end_beat) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_track_take_delete(NotaEngine* e, int32_t track_id, int32_t take_id) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->deleteTake(track_id, take_id) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
NotaResult nota_track_takes_flatten(NotaEngine* e, int32_t track_id) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->flattenTakes(track_id) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_clip_take_id(const NotaEngine* e, int32_t track_id, int32_t clip_index) {
    return e ? CENG(e)->clipTakeId(track_id, clip_index) : 0;
}
int32_t nota_track_restore_take(NotaEngine* e, int32_t track_id, const char* path, int32_t number, int32_t group,
    double origin_beat, double source_offset_frames, int64_t length_frames) {
    if (!e || !path) return -1;
    return ENG(e)->restoreTake(track_id, std::string(path), number, group, origin_beat, source_offset_frames, length_frames);
}
NotaResult nota_clip_set_take_id(NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t take_id) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->setClipTakeId(track_id, clip_index, take_id) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_clip_joined_edges(const NotaEngine* e, int32_t track_id, int32_t clip_index) {
    return e ? CENG(e)->clipJoinedEdges(track_id, clip_index) : 0;
}
NotaResult nota_track_restore_joined_edges(NotaEngine* e, int32_t track_id, const int32_t* edges, int32_t count) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->restoreJoinedEdges(track_id, edges, count) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_take_record_test(NotaEngine* e, int32_t track_id, const float* interleaved_stereo, int32_t frames,
    double start_beat) {
    return (e && ENG(e)->takeRecordTest(track_id, interleaved_stereo, frames, start_beat)) ? 1 : 0;
}
int32_t nota_take_record_test_armed(NotaEngine* e, const float* interleaved, int32_t channels, int32_t frames,
    double start_beat) {
    return e ? ENG(e)->takeRecordTestArmed(interleaved, channels, frames, start_beat) : 0;
}
int32_t nota_take_record_test_armed_disarm(NotaEngine* e, const float* interleaved, int32_t channels, int32_t frames,
    double start_beat, int32_t disarm_track_id, int32_t disarm_at_frame) {
    return e ? ENG(e)->takeRecordTestArmed(interleaved, channels, frames, start_beat, disarm_track_id, disarm_at_frame)
             : 0;
}
int32_t nota_take_record_test_n(NotaEngine* e, int32_t track_id, const float* interleaved, int32_t channels,
    int32_t frames, double start_beat) {
    return (e && ENG(e)->takeRecordTestN(track_id, interleaved, channels, frames, start_beat)) ? 1 : 0;
}
void nota_engine_input_block_test(NotaEngine* e, const float* interleaved, int32_t frames, int32_t channels) {
    if (e) ENG(e)->inputBlockForTest(interleaved, frames, channels);
}
int32_t nota_sample_get_info(const NotaEngine* e, int64_t sample_id, NotaSampleInfo* out) {
    return (e && CENG(e)->sampleInfo(sample_id, out)) ? 1 : 0;
}
int64_t nota_sample_read(const NotaEngine* e, int64_t sample_id, float* out, int64_t cap) {
    return e ? CENG(e)->sampleRead(sample_id, out, cap) : 0;
}
int32_t nota_track_sampler_info(const NotaEngine* e, int32_t track_id, NotaSamplerInfo* out) {
    return (e && CENG(e)->samplerInfo(track_id, out)) ? 1 : 0;
}

int32_t nota_midi_clip_ctl_list(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t* out_ctls, int32_t cap) {
    return e ? CENG(e)->ctlList(track_id, false, clip_index, out_ctls, cap) : 0;
}
int32_t nota_midi_clip_ctl_get(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t ctl, NotaAutomationPoint* out, int32_t cap) {
    return e ? CENG(e)->ctlGet(track_id, false, clip_index, ctl, out, cap) : 0;
}
NotaResult nota_midi_clip_ctl_set(
    NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t ctl, const NotaAutomationPoint* pts, int32_t count) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return ENG(e)->ctlSet(track_id, false, clip_index, ctl, pts, count) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}


// ---- Nota Aurora custom wavetables (specs/053), message thread ----
int32_t nota_track_aurora_set_table(NotaEngine* e, int32_t track_id, int32_t osc, const NotaAuroraTable* t, int32_t checkpoint) {
    if (!e || !t || !t->table) return 0;
    return ENG(e)->auroraSetTable(track_id, osc, t->table, checkpoint != 0) ? 1 : 0;
}
int32_t nota_track_aurora_clear_table(NotaEngine* e, int32_t track_id, int32_t osc) {
    return e && ENG(e)->auroraClearTable(track_id, osc) ? 1 : 0;
}
int32_t nota_track_aurora_set_source(NotaEngine* e, int32_t track_id, int32_t osc, int32_t use_custom,
                                     int32_t checkpoint) {
    return e && ENG(e)->auroraSetSource(track_id, osc, use_custom != 0, checkpoint != 0) ? 1 : 0;
}
int32_t nota_track_aurora_set_missing(NotaEngine* e, int32_t track_id, int32_t osc, const char* name) {
    return e && ENG(e)->auroraSetMissing(track_id, osc, name ? std::string(name) : std::string()) ? 1 : 0;
}
int32_t nota_track_aurora_table_info(const NotaEngine* e, int32_t track_id, int32_t osc, NotaAuroraTableInfo* out) {
    if (!e || !out || osc < 0 || osc > 1) return 0;
    auto w = CENG(e)->auroraOf(track_id);
    if (!w) return 0;
    const auto t = w->table(osc);
    notaFillAuroraInfo(t.get(), out);
    out->use_custom = w->useCustom(osc) ? 1 : 0;
    const std::string miss = w->missingName(osc);
    if (!miss.empty()) {
        out->missing = 1;
        if (!t) {
            const size_t n = std::min(miss.size(), sizeof(out->name) - 1);
            std::memcpy(out->name, miss.data(), n);
            out->name[n] = 0;
        }
    }
    return 1;
}
int64_t nota_track_aurora_table_read(const NotaEngine* e, int32_t track_id, int32_t osc, float* out, int64_t cap) {
    if (!e || osc < 0 || osc > 1) return 0;
    auto w = CENG(e)->auroraOf(track_id);
    const auto t = w ? w->table(osc) : nullptr;
    if (!t) return 0;
    const int64_t n = (int64_t)t->level[0].size();
    if (!out) return n;
    const int64_t k = std::min(n, cap);
    if (k <= 0) return 0;
    std::memcpy(out, t->base(), (size_t)k * sizeof(float));
    return k;
}
int32_t nota_track_aurora_table_preview(const NotaEngine* e, int32_t track_id, int32_t osc, int32_t rep_frames,
    int32_t grid_frames, int32_t points, float* out, int32_t cap) {
    if (!e || osc < 0 || osc > 1) return 0;
    auto w = CENG(e)->auroraOf(track_id);
    const auto t = w ? w->table(osc) : nullptr;
    if (!t) return 0;
    rep_frames = std::clamp(rep_frames, 0, 16);
    grid_frames = std::clamp(grid_frames, 0, 64);
    points = std::clamp(points, 2, 256);
    const int64_t need = (int64_t)(rep_frames + grid_frames) * points;
    if (!out) return (int32_t)need;
    if (cap < need) return 0;
    // Each pair of points is the low and the high of one slice of the frame, in the order
    // they occur: a slow wave draws as its own shape, a frame full of fast cycles as the
    // band they fill, which a plain resample of a few hundred points would alias.
    const int len = nota::AuroraTable::kSize, nf = t->frames, slices = points / 2;
    float* p = out;
    for (int pass = 0; pass < 2; ++pass) {
        const int count = pass == 0 ? rep_frames : grid_frames;
        for (int i = 0; i < count; ++i) {
            const int f = count > 1 ? (int)std::lround((double)i * (nf - 1) / (count - 1)) : 0;
            const float* src = t->frame(0, std::clamp(f, 0, nf - 1));
            for (int s = 0; s < slices; ++s) {
                const int a = s * len / slices, b = (s + 1) * len / slices;
                int lo = a, hi = a;
                for (int k = a + 1; k < b; ++k) {
                    if (src[k] < src[lo]) lo = k;
                    if (src[k] > src[hi]) hi = k;
                }
                *p++ = src[std::min(lo, hi)];
                *p++ = src[std::max(lo, hi)];
            }
            if (points & 1) *p++ = src[len - 1];
        }
    }
    return (int32_t)need;
}
int32_t nota_track_aurora_state(const NotaEngine* e, int32_t track_id, int32_t include_tables, uint8_t* out, int32_t cap) {
    if (!e) return 0;
    auto w = CENG(e)->auroraOf(track_id);
    if (!w) return 0;
    const auto v = w->stateWith(include_tables != 0);
    if (out && cap >= (int32_t)v.size()) std::copy(v.begin(), v.end(), out);
    return (int32_t)v.size();
}

} // extern "C"
