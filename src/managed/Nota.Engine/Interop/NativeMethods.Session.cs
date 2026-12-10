// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_session_scene_count")]
    internal static partial int SessionSceneCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_add_midi_clip")]
    internal static partial EngineResult SessionAddMidiClip(EngineHandle engine, int trackId, int scene, double lengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_session_slot_state")]
    internal static partial int SessionSlotState(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_slot_length")]
    internal static partial double SessionSlotLength(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_set_slot_length")]
    internal static partial EngineResult SessionSetSlotLength(EngineHandle engine, int trackId, int scene, double lengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_session_slot_gain")]
    internal static partial float SessionSlotGain(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_set_slot_gain")]
    internal static partial EngineResult SessionSetSlotGain(EngineHandle engine, int trackId, int scene, float gain);

    [LibraryImport(Library, EntryPoint = "nota_session_set_launch_quant")]
    internal static partial EngineResult SessionSetLaunchQuant(EngineHandle engine, double beats);

    [LibraryImport(Library, EntryPoint = "nota_session_launch_slot")]
    internal static partial EngineResult SessionLaunchSlot(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_stop_slot")]
    internal static partial EngineResult SessionStopSlot(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_session_launch_scene")]
    internal static partial EngineResult SessionLaunchScene(EngineHandle engine, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_stop_scene")]
    internal static partial EngineResult SessionStopScene(EngineHandle engine, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_cancel_slot_launch")]
    internal static partial EngineResult SessionCancelSlotLaunch(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_cancel_scene_launch")]
    internal static partial EngineResult SessionCancelSceneLaunch(EngineHandle engine, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_slot_launch_queued")]
    internal static partial int SessionSlotLaunchQueued(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_scene_queued")]
    internal static partial int SessionSceneQueued(EngineHandle engine, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_stop_all")]
    internal static partial EngineResult SessionStopAll(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_back_to_arrangement")]
    internal static partial EngineResult SessionBackToArrangement(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_arrangement_active")]
    internal static partial int ArrangementActive(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_clear_slot")]
    internal static partial EngineResult SessionClearSlot(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_add_scene")]
    internal static partial int SessionAddScene(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_remove_scene")]
    internal static partial EngineResult SessionRemoveScene(EngineHandle engine, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_record_slot")]
    internal static partial EngineResult SessionRecordSlot(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_stop_record")]
    internal static partial EngineResult SessionStopRecord(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_stop_record_slot")]
    internal static partial EngineResult SessionStopRecordSlot(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_session_slot_to_arrangement")]
    internal static partial int SessionSlotToArrangement(EngineHandle engine, int trackId, int scene, double startBeat);

    [LibraryImport(Library, EntryPoint = "nota_session_from_arrangement")]
    internal static partial EngineResult SessionFromArrangement(EngineHandle engine, int trackId, int clipIndex, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_audio_from_arrangement")]
    internal static partial EngineResult SessionAudioFromArrangement(EngineHandle engine, int trackId, int clipIndex, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_audio_record_selftest")]
    internal static partial int SessionAudioRecordSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_note_count")]
    internal static partial int SessionNoteCount(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_add_audio_clip", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SessionAddAudioClip(EngineHandle engine, int trackId, int scene, string path,
                                                    double lengthBeats, double sourceOffsetFrames,
                                                    long lengthFrames, float gain);

    [LibraryImport(Library, EntryPoint = "nota_session_add_audio_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SessionAddAudioFile(EngineHandle engine, int trackId, int scene, string path);

    [LibraryImport(Library, EntryPoint = "nota_session_get_clip_name")]
    internal static partial int SessionGetClipName(EngineHandle engine, int trackId, int scene, [Out] byte[] outBuf, int cap);

    [LibraryImport(Library, EntryPoint = "nota_session_set_clip_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult SessionSetClipName(EngineHandle engine, int trackId, int scene, string name);

    [LibraryImport(Library, EntryPoint = "nota_session_get_slot_stop_button")]
    internal static partial int SessionGetSlotStopButton(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_set_slot_stop_button")]
    internal static partial EngineResult SessionSetSlotStopButton(EngineHandle engine, int trackId, int scene, int on);

    [LibraryImport(Library, EntryPoint = "nota_session_slot_take_beats")]
    internal static partial double SessionSlotTakeBeats(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_copy_slot")]
    internal static partial EngineResult SessionCopySlot(EngineHandle engine, int srcTrack, int srcScene, int dstTrack, int dstScene);

    [LibraryImport(Library, EntryPoint = "nota_session_get_scene_name")]
    internal static partial int SessionGetSceneName(EngineHandle engine, int scene, [Out] byte[] outBuf, int cap);

    [LibraryImport(Library, EntryPoint = "nota_session_set_scene_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult SessionSetSceneName(EngineHandle engine, int scene, string name);

    [LibraryImport(Library, EntryPoint = "nota_session_insert_scene")]
    internal static partial int SessionInsertScene(EngineHandle engine, int at);

    [LibraryImport(Library, EntryPoint = "nota_session_duplicate_scene")]
    internal static partial int SessionDuplicateScene(EngineHandle engine, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_capture_scene")]
    internal static partial int SessionCaptureScene(EngineHandle engine, int at);

    [LibraryImport(Library, EntryPoint = "nota_session_launch_slot_vel")]
    internal static partial EngineResult SessionLaunchSlotVel(EngineHandle engine, int trackId, int scene, float velocity);

    [LibraryImport(Library, EntryPoint = "nota_session_release_slot")]
    internal static partial EngineResult SessionReleaseSlot(EngineHandle engine, int trackId, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_track_back_to_arrangement")]
    internal static partial EngineResult SessionTrackBackToArrangement(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_session_playing_slot")]
    internal static partial int SessionPlayingSlot(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_session_slot_position")]
    internal static partial double SessionSlotPosition(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_session_get_launch_quant")]
    internal static partial double SessionGetLaunchQuant(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_set_follow")]
    internal static partial EngineResult SessionSetFollow(EngineHandle engine, int on);

    [LibraryImport(Library, EntryPoint = "nota_session_get_follow")]
    internal static partial int SessionGetFollow(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_set_record_length")]
    internal static partial EngineResult SessionSetRecordLength(EngineHandle engine, double beats);

    [LibraryImport(Library, EntryPoint = "nota_session_get_record_length")]
    internal static partial double SessionGetRecordLength(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_record_scene")]
    internal static partial int SessionRecordScene(EngineHandle engine, int scene);

    [LibraryImport(Library, EntryPoint = "nota_session_record_target")]
    internal static partial int SessionRecordTarget(EngineHandle engine, out int trackId, out int scene, out double elapsed);

    [LibraryImport(Library, EntryPoint = "nota_session_slot_peaks")]
    internal static partial int SessionSlotPeaks(EngineHandle engine, int trackId, int scene, [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_session_move_scene")]
    internal static partial EngineResult SessionMoveScene(EngineHandle engine, int from, int to);

    [LibraryImport(Library, EntryPoint = "nota_session_take_scene_tempo")]
    internal static partial int SessionTakeSceneTempo(EngineHandle engine, out double bpm, out int num, out int den);

    [LibraryImport(Library, EntryPoint = "nota_session_set_notes")]
    internal static unsafe partial EngineResult SessionSetNotes(
        EngineHandle engine,
        int trackId,
        int scene,
        NativeMidiNote* notes,
        int count);

    [LibraryImport(Library, EntryPoint = "nota_session_get_notes")]
    internal static unsafe partial int SessionGetNotes(
        EngineHandle engine,
        int trackId,
        int scene,
        NativeMidiNote* outNotes,
        int maxNotes);

    [LibraryImport(Library, EntryPoint = "nota_session_get_audio_slot")]
    internal static partial int SessionGetAudioSlot(
        EngineHandle engine,
        int trackId,
        int scene,
        out NativeSessionAudioSlot info);

    // --- Session P0 -------------------------------------------------------------
    [LibraryImport(Library, EntryPoint = "nota_session_get_clip_props")]
    internal static partial int SessionGetClipProps(
        EngineHandle engine,
        int trackId,
        int scene,
        out NativeSessionClipProps props);

    [LibraryImport(Library, EntryPoint = "nota_session_set_clip_props")]
    internal static partial EngineResult SessionSetClipProps(
        EngineHandle engine,
        int trackId,
        int scene,
        in NativeSessionClipProps props);

    [LibraryImport(Library, EntryPoint = "nota_session_get_slot_take_length")]
    internal static partial int SessionGetSlotTakeLength(
        EngineHandle engine,
        int trackId,
        int scene,
        out NativeSlotTakeLength value);

    [LibraryImport(Library, EntryPoint = "nota_session_set_slot_take_length")]
    internal static partial EngineResult SessionSetSlotTakeLength(
        EngineHandle engine,
        int trackId,
        int scene,
        in NativeSlotTakeLength value);

    [LibraryImport(Library, EntryPoint = "nota_session_get_slot_landing_rule")]
    internal static partial int SessionGetSlotLandingRule(
        EngineHandle engine,
        int trackId,
        int scene,
        out NativeSlotLandingRule value);

    [LibraryImport(Library, EntryPoint = "nota_session_set_slot_landing_rule")]
    internal static partial EngineResult SessionSetSlotLandingRule(
        EngineHandle engine,
        int trackId,
        int scene,
        in NativeSlotLandingRule value);

    [LibraryImport(Library, EntryPoint = "nota_session_get_scene_props")]
    internal static partial int SessionGetSceneProps(EngineHandle engine, int scene, out NativeSceneProps props);

    [LibraryImport(Library, EntryPoint = "nota_session_set_scene_props")]
    internal static partial EngineResult SessionSetSceneProps(
        EngineHandle engine,
        int scene,
        in NativeSceneProps props);
}
