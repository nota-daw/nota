// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

/// <summary>Tracks, mixer strips, send/return buses, arrangement clips & MIDI notes, audio-clip/sample persistence.</summary>
/// <remarks>Part of <see cref="NotaEngine"/>'s P/Invoke surface; see nota_engine.h.</remarks>
internal static partial class NativeMethods
{
    [LibraryImport(Lib, EntryPoint = "nota_track_set_send_connections")]
    internal static partial NotaResult SetTrackSendConnections(EngineHandle engine, int track, [In] int[] returnTracks, [In] float[] levels, int count);
    [LibraryImport(Lib, EntryPoint = "nota_track_set_main_output")]
    internal static partial MainOutputResult SetTrackMainOutput(EngineHandle engine, int track, int destination);
    [LibraryImport(Lib, EntryPoint = "nota_track_main_output")]
    internal static partial int TrackMainOutput(EngineHandle engine, int track);
    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_sources")]
    internal static partial NotaResult SetTrackMidiSources(EngineHandle engine, int track, [In] int[] sources, int count);
    [LibraryImport(Lib, EntryPoint = "nota_track_midi_source_count")]
    internal static partial int TrackMidiSourceCount(EngineHandle engine, int track);
    [LibraryImport(Lib, EntryPoint = "nota_track_midi_source_at")]
    internal static partial int TrackMidiSourceAt(EngineHandle engine, int track, int index);
    [LibraryImport(Lib, EntryPoint = "nota_routing_request_key_activity")]
    internal static partial void RequestRoutingKeyActivity(EngineHandle engine);
    [LibraryImport(Lib, EntryPoint = "nota_routing_output_activity")]
    internal static partial void RoutingOutputActivity(EngineHandle engine, int track, int rack, int chain, int kind,
        int slot, ulong identity, out float peak, out ulong midi);
    [LibraryImport(Lib, EntryPoint = "nota_routing_key_activity")]
    internal static partial void RoutingKeyActivity(EngineHandle engine, int track, int rack, int chain, int kind,
        int slot, ulong identity, out float peak, out ulong midi);
    [LibraryImport(Lib, EntryPoint = "nota_routing_sidechain_kind")]
    internal static partial int RoutingSidechainKind(EngineHandle engine, int track, int rack, int chain, int kind, int slot);
    [LibraryImport(Lib, EntryPoint = "nota_routing_set_sidechain")]
    internal static partial int SetRoutingSidechain(EngineHandle engine, int track, int rack, int chain, int kind, int slot,
        int source, int part, int pre, float gain, float mix);
    [LibraryImport(Lib, EntryPoint = "nota_routing_sidechain")]
    internal static partial int RoutingSidechain(EngineHandle engine, int track, int rack, int chain, int kind, int slot,
        out int source, out int part, out int pre, out float gain, out float mix);
    [LibraryImport(Lib, EntryPoint = "nota_routing_midi_output_serial")]
    internal static partial ulong RoutingMidiOutputSerial(EngineHandle engine, int track, ulong identity);

    [LibraryImport(Lib, EntryPoint = "nota_routing_object_id")]
    internal static partial ulong RoutingObjectId(EngineHandle engine, int track, int rack, int chain, int kind, int slot);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_retained_audio_timing")]
    internal static partial int GetRetainedAudioTiming(EngineHandle engine, int trackId, int clipIndex,
        out RetainedAudioTiming timing, [Out] AutomationPoint[]? points, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_restore_retained_audio_timing")]
    internal static partial NotaResult RestoreRetainedAudioTiming(EngineHandle engine, int trackId, int clipIndex,
        in RetainedAudioTiming timing, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_retained_warp_peaks")]
    internal static partial int RetainedWarpPeaks(EngineHandle engine, int trackId, int clipIndex,
        double from, double to, [Out] float[] peaks, int count, [Out] float[] rms);
    [LibraryImport(Lib, EntryPoint = "nota_track_set_volume")]
    internal static partial NotaResult SetTrackVolume(EngineHandle engine, int trackId, float volume);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_mute")]
    internal static partial NotaResult SetTrackMute(EngineHandle engine, int trackId, int mute);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_cue")]
    internal static partial NotaResult SetTrackCue(EngineHandle engine, int trackId, int on);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_cue")]
    internal static partial int GetTrackCue(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_solo")]
    internal static partial NotaResult SetTrackSolo(EngineHandle engine, int trackId, int solo);

    [LibraryImport(Lib, EntryPoint = "nota_engine_duplicate_track")]
    internal static partial int DuplicateTrack(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_track_like")]
    internal static partial int AddTrackLike(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_remove_track")]
    internal static partial NotaResult RemoveTrack(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_move_track")]
    internal static partial NotaResult MoveTrack(EngineHandle engine, int trackId, int toIndex);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_group_track")]
    internal static partial int AddGroupTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_create_group")]
    internal static partial int CreateGroup(EngineHandle engine, [In] int[] trackIds, int n);

    [LibraryImport(Lib, EntryPoint = "nota_engine_ungroup")]
    internal static partial NotaResult Ungroup(EngineHandle engine, int groupId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_track_group")]
    internal static partial NotaResult SetTrackGroup(EngineHandle engine, int trackId, int groupId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_duplicate_tracks")]
    internal static partial int DuplicateTracks(EngineHandle engine, [In] int[] trackIds, int n, [Out] int[] outIds, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_engine_remove_tracks")]
    internal static partial NotaResult RemoveTracks(EngineHandle engine, [In] int[] trackIds, int n);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_return_track")]
    internal static partial int AddReturnTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_send")]
    internal static partial NotaResult SetTrackSend(EngineHandle engine, int trackId, int bus, float level);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_send")]
    internal static partial float GetTrackSend(EngineHandle engine, int trackId, int bus);

    [LibraryImport(Lib, EntryPoint = "nota_engine_return_track_count")]
    internal static partial int ReturnTrackCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_return_index")]
    internal static partial int TrackReturnIndex(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_clip_info")]
    internal static partial int GetClipInfo(EngineHandle engine, int trackId, int clipIndex, out NotaClipInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_clip_move")]
    internal static partial NotaResult ClipMove(EngineHandle engine, int trackId, int clipIndex, double newStartBeat);

    [LibraryImport(Lib, EntryPoint = "nota_clip_move_to_track")]
    internal static partial NotaResult ClipMoveToTrack(EngineHandle engine, int srcTrackId, int clipIndex, int destTrackId, double newStartBeat);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_move")]
    internal static partial NotaResult ClipsBlockMove(EngineHandle engine, int[] trackIds, int[] clipIndices, int[] destTrackIds, double[] newStarts, int n);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_copy_at")]
    internal static partial NotaResult ClipsBlockCopyAt(EngineHandle engine, int[] trackIds, int[] clipIndices, int[] destTrackIds, double[] newStarts, int n);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_link_at")]
    internal static partial NotaResult ClipsBlockLinkAt(EngineHandle engine, int[] trackIds, int[] clipIndices, int[] destTrackIds, double[] newStarts, int n);

    [LibraryImport(Lib, EntryPoint = "nota_clip_trim")]
    internal static partial NotaResult ClipTrim(EngineHandle engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Lib, EntryPoint = "nota_clip_stretch_midi")]
    internal static partial NotaResult ClipStretchMidi(EngineHandle engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Lib, EntryPoint = "nota_clip_resize_audio")]
    internal static partial NotaResult ClipResizeAudio(EngineHandle engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_source_region")]
    internal static partial NotaResult ClipSetSourceRegion(EngineHandle engine, int trackId, int clipIndex, double offsetFrames, long lengthFrames);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_warp_trim")]
    internal static partial NotaResult ClipSetWarpTrim(EngineHandle engine, int trackId, int clipIndex, double playStart, double playEnd);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_gain")]
    internal static partial NotaResult ClipSetGain(EngineHandle engine, int trackId, int clipIndex, float gain);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_adsr")]
    internal static partial int ClipGetAdsr(EngineHandle engine, int trackId, int clipIndex, out ClipAdsr adsr);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_adsr")]
    internal static partial NotaResult ClipSetAdsr(EngineHandle engine, int trackId, int clipIndex, in ClipAdsr adsr);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_active")]
    internal static partial NotaResult ClipSetActive(EngineHandle engine, int trackId, int clipIndex, int active);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_pitch")]
    internal static partial NotaResult ClipSetPitch(EngineHandle engine, int trackId, int clipIndex, float semitones);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_reverse")]
    internal static partial NotaResult ClipSetReverse(EngineHandle engine, int trackId, int clipIndex, int reversed);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_warp")]
    internal static partial NotaResult ClipSetWarp(EngineHandle engine, int trackId, int clipIndex, int enabled, int mode);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_warp_length")]
    internal static partial NotaResult ClipSetWarpLength(EngineHandle engine, int trackId, int clipIndex, double beats);

    [LibraryImport(Lib, EntryPoint = "nota_clip_auto_warp")]
    internal static partial double ClipAutoWarp(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_beat_warp")]
    internal static partial double ClipBeatWarp(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_defer_warp_build")]
    internal static partial void SetDeferWarpBuild(EngineHandle engine, int defer);

    [LibraryImport(Lib, EntryPoint = "nota_engine_warp_build_step")]
    internal static partial long WarpBuildStep(EngineHandle engine, int maxFrames);

    [LibraryImport(Lib, EntryPoint = "nota_engine_warp_build_remaining")]
    internal static partial long WarpBuildRemaining(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_warp_build_poll")]
    internal static partial long WarpBuildPoll(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_clip_volume_env_get")]
    internal static partial int ClipVolumeEnvGet(EngineHandle engine, int trackId, int clipIndex, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_volume_env_set")]
    internal static partial NotaResult ClipVolumeEnvSet(EngineHandle engine, int trackId, int clipIndex, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_pan_env_get")]
    internal static partial int ClipPanEnvGet(EngineHandle engine, int trackId, int clipIndex, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_pan_env_set")]
    internal static partial NotaResult ClipPanEnvSet(EngineHandle engine, int trackId, int clipIndex, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_env_get")]
    internal static partial int MidiClipEnvGet(EngineHandle engine, int trackId, int clipIndex, int kind, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_env_set")]
    internal static partial NotaResult MidiClipEnvSet(EngineHandle engine, int trackId, int clipIndex, int kind, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_ctl_list")]
    internal static partial int MidiClipCtlList(EngineHandle engine, int trackId, int clipIndex, [Out] int[]? outCtls, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_ctl_get")]
    internal static partial int MidiClipCtlGet(EngineHandle engine, int trackId, int clipIndex, int ctl, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_ctl_set")]
    internal static partial NotaResult MidiClipCtlSet(EngineHandle engine, int trackId, int clipIndex, int ctl, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_session_ctl_list")]
    internal static partial int SessionCtlList(EngineHandle engine, int trackId, int scene, [Out] int[]? outCtls, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_session_ctl_get")]
    internal static partial int SessionCtlGet(EngineHandle engine, int trackId, int scene, int ctl, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_session_ctl_set")]
    internal static partial NotaResult SessionCtlSet(EngineHandle engine, int trackId, int scene, int ctl, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_warp_markers")]
    internal static partial NotaResult ClipSetWarpMarkers(EngineHandle engine, int trackId, int clipIndex, [In] double[] srcFrames, [In] double[] beats, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_warp_markers")]
    internal static partial int ClipGetWarpMarkers(EngineHandle engine, int trackId, int clipIndex, [Out] double[] outSrc, [Out] double[] outBeat, int maxCount);

    [LibraryImport(Lib, EntryPoint = "nota_clip_split")]
    internal static partial int ClipSplit(EngineHandle engine, int trackId, int clipIndex, double atBeat);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_split_fades")]
    internal static partial void EngineSetSplitFades(EngineHandle engine, int on);

    [LibraryImport(Lib, EntryPoint = "nota_engine_split_fades")]
    internal static partial int EngineSplitFades(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_clips_fade_splits")]
    internal static partial NotaResult ClipsFadeSplits(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_duplicate")]
    internal static partial int ClipDuplicate(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_delete")]
    internal static partial NotaResult ClipDelete(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_copy")]
    internal static partial NotaResult ClipCopy(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_cut")]
    internal static partial NotaResult ClipCut(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_paste")]
    internal static partial int ClipPaste(EngineHandle engine, int destTrackId, double atBeat);

    [LibraryImport(Lib, EntryPoint = "nota_clip_clipboard_kind")]
    internal static partial int ClipClipboardKind(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_copy")]
    internal static partial NotaResult ClipsBlockCopy(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_cut")]
    internal static partial NotaResult ClipsBlockCut(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_paste")]
    internal static partial int ClipsBlockPaste(EngineHandle engine, double atBeat, int destTrackId);

    [LibraryImport(Lib, EntryPoint = "nota_clips_to_session")]
    internal static partial int ClipsToSession(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count, int startScene);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_paste_to_session")]
    internal static partial int ClipsBlockPasteToSession(EngineHandle engine, int destTrackId, int startScene);

    [LibraryImport(Lib, EntryPoint = "nota_session_slots_to_arrangement")]
    internal static partial int SessionSlotsToArrangement(EngineHandle engine, [In] int[] trackIds, [In] int[] scenes, int count, double atBeat, int destTrackId);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_duplicate")]
    internal static partial double ClipsBlockDuplicate(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_count")]
    internal static partial int ClipsBlockCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_clips_copy_range")]
    internal static partial NotaResult ClipsCopyRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_clips_cut_range")]
    internal static partial NotaResult ClipsCutRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_clips_delete_range")]
    internal static partial NotaResult ClipsDeleteRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_clips_duplicate_range")]
    internal static partial double ClipsDuplicateRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_arrangement_insert_time")]
    internal static partial NotaResult ArrangementInsertTime(EngineHandle engine, double at, double len, int duplicate);

    [LibraryImport(Lib, EntryPoint = "nota_clips_split_range")]
    internal static partial NotaResult ClipsSplitRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_clips_consolidate_range")]
    internal static partial NotaResult ClipsConsolidateRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_automation_lock")]
    internal static partial void SetAutomationLock(EngineHandle engine, int locked);

    [LibraryImport(Lib, EntryPoint = "nota_engine_automation_lock")]
    internal static partial int AutomationLock(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_last_move_kept_device_automation")]
    internal static partial int LastMoveKeptDeviceAutomation(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_clips_last_placed")]
    internal static partial int ClipsLastPlaced(EngineHandle engine, [Out] int[]? outTrackIds, [Out] int[]? outClipIndices, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult ClipSetName(EngineHandle engine, int trackId, int clipIndex, string name);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_name")]
    internal static partial int ClipGetName(EngineHandle engine, int trackId, int clipIndex, [Out] byte[] outBuf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_source_id")]
    internal static partial ulong ClipSourceId(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_arrangement_loop")]
    internal static partial int ClipGetArrangementLoop(EngineHandle engine, int trackId, int clipIndex, out double begin, out double end, out double offset);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_arrangement_loop")]
    internal static partial NotaResult ClipSetArrangementLoop(EngineHandle engine, int trackId, int clipIndex, double begin, double end,
        double offset, double duration, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_clip_clear_arrangement_loop")]
    internal static partial NotaResult ClipClearArrangementLoop(EngineHandle engine, int trackId, int clipIndex, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_clip_restore_source_id")]
    internal static partial NotaResult ClipRestoreSourceId(EngineHandle engine, int trackId, int clipIndex, ulong sourceId);

    [LibraryImport(Lib, EntryPoint = "nota_clip_audio_loop_timing")]
    internal static partial int ClipAudioLoopTiming(EngineHandle engine, int trackId, int clipIndex,
        out double offset, out double duration, out int fades);

    [LibraryImport(Lib, EntryPoint = "nota_clip_restore_audio_loop_timing")]
    internal static partial NotaResult ClipRestoreAudioLoopTiming(EngineHandle engine, int trackId, int clipIndex,
        double offset, double duration, int fades);

    [LibraryImport(Lib, EntryPoint = "nota_clip_make_loop_occurrence_unique")]
    internal static partial int ClipMakeLoopOccurrenceUnique(EngineHandle engine, int trackId, int clipIndex, double beat);

    [LibraryImport(Lib, EntryPoint = "nota_clip_make_unique")]
    internal static partial NotaResult ClipMakeUnique(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult TrackSetName(EngineHandle engine, int trackId, string name);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_name")]
    internal static partial int TrackGetName(EngineHandle engine, int trackId, [Out] byte[] outBuf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_color")]
    internal static partial NotaResult TrackSetColor(EngineHandle engine, int trackId, int colorIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_color")]
    internal static partial int TrackGetColor(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_piano_fold")]
    internal static partial NotaResult TrackSetPianoFold(EngineHandle engine, int trackId, int on);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_piano_fold")]
    internal static partial int TrackGetPianoFold(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_edit_link")]
    internal static partial NotaResult TrackSetEditLink(EngineHandle engine, int trackId, int on);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_edit_link")]
    internal static partial int TrackGetEditLink(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_copy")]
    internal static partial NotaResult TrackCopy(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_paste")]
    internal static partial int TrackPaste(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_copy_many")]
    internal static partial NotaResult TrackCopyMany(EngineHandle engine, [In] int[] trackIds, int n);

    [LibraryImport(Lib, EntryPoint = "nota_track_paste_after")]
    internal static partial int TrackPasteAfter(EngineHandle engine, int afterTrackId, [Out] int[] outIds, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_has_clipboard")]
    internal static partial int TrackHasClipboard(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_record_input")]
    internal static partial NotaResult TrackSetRecordInput(EngineHandle engine, int trackId, int source);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_record_input")]
    internal static partial int TrackGetRecordInput(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_input_channels")]
    internal static partial NotaResult TrackSetInputChannels(EngineHandle engine, int trackId, int channels);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_input_channels")]
    internal static partial int TrackGetInputChannels(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_input")]
    internal static partial NotaResult TrackSetInput(EngineHandle engine, int trackId, int first, int width);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_input")]
    internal static partial int TrackGetInput(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_input_available")]
    internal static partial int TrackInputAvailable(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_audio_input_channel_count")]
    internal static partial int AudioInputChannelCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_audio_input_channel_name")]
    internal static partial int AudioInputChannelName(EngineHandle engine, int index, [Out] byte[] outBuf, int cap);

    // --- output routing (specs/089) ---
    [LibraryImport(Lib, EntryPoint = "nota_audio_output_channel_count")]
    internal static partial int AudioOutputChannelCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_audio_output_channel_name")]
    internal static partial int AudioOutputChannelName(EngineHandle engine, int index, [Out] byte[] outBuf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_audio_set_output_routing")]
    internal static partial NotaResult AudioSetOutputRouting(EngineHandle engine, int mainFirst, int mainWidth, int cueFirst, int cueWidth);

    [LibraryImport(Lib, EntryPoint = "nota_audio_output_routing_state")]
    internal static partial int AudioOutputRoutingState(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_test_output_device")]
    internal static partial void EngineSetTestOutputDevice(EngineHandle engine, int channels);

    [LibraryImport(Lib, EntryPoint = "nota_audio_scatter_test")]
    internal static partial int AudioScatterTest(EngineHandle engine, float[] mainIn, float[]? cueIn, [Out] float[] deviceOut, int deviceChannels, int frames);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_input_uid", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult TrackSetMidiInputUid(EngineHandle engine, int trackId, string? uid, int channel);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_midi_input_uid")]
    internal static partial int TrackGetMidiInputUid(EngineHandle engine, int trackId, [Out] byte[] outBuf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_input")]
    internal static partial NotaResult TrackSetMidiInput(EngineHandle engine, int trackId, int source, int channel);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_midi_input")]
    internal static partial int TrackGetMidiInput(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_midi_source_of_uid", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MidiSourceOfUid(EngineHandle engine, string uid);

    [LibraryImport(Lib, EntryPoint = "nota_engine_push_midi_for_test")]
    internal static partial void EnginePushMidiForTest(EngineHandle engine, int source, int status, int channel, int d1, int d2);

    [LibraryImport(Lib, EntryPoint = "nota_audio_input_set_disabled")]
    internal static partial void AudioInputSetDisabled(EngineHandle engine, int[] channels, int count);

    [LibraryImport(Lib, EntryPoint = "nota_audio_input_probe")]
    internal static partial int AudioInputProbe(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_feed_input_test")]
    internal static partial void EngineFeedInputTest(EngineHandle engine, float[] interleaved, int frames, int channels);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_test_input_device")]
    internal static partial void EngineSetTestInputDevice(EngineHandle engine, int channels);

    [LibraryImport(Lib, EntryPoint = "nota_take_record_test_n")]
    internal static partial int TakeRecordTestN(EngineHandle engine, int trackId, float[] interleaved, int channels, int frames, double startBeat);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_monitor")]
    internal static partial NotaResult TrackSetMonitor(EngineHandle engine, int trackId, int on);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_monitor")]
    internal static partial int TrackGetMonitor(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_push_monitor_frames")]
    internal static partial void EnginePushMonitorFrames(EngineHandle engine, float[] interleavedStereo, int frames);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_monitor_input_test")]
    internal static partial void EngineSetMonitorInputTest(EngineHandle engine, double sampleRate, int blockFrames);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_source")]
    internal static partial NotaResult TrackSetMidiSource(EngineHandle engine, int trackId, int sourceTrackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_midi_source")]
    internal static partial int TrackGetMidiSource(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_offset_ms")]
    internal static partial NotaResult TrackSetMidiOffsetMs(EngineHandle engine, int trackId, double ms);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_midi_offset_ms")]
    internal static partial double TrackGetMidiOffsetMs(EngineHandle engine, int trackId);

    // --- articulation maps (specs/085) ---
    [LibraryImport(Lib, EntryPoint = "nota_track_set_articulation_map")]
    internal static partial NotaResult TrackSetArticulationMap(EngineHandle engine, int trackId, int defaultId,
        NotaArticulationEntry[] entries, int entryCount, NotaArticulationAction[] actions, int actionCount,
        byte[] mapJson, int mapJsonLen);

    [LibraryImport(Lib, EntryPoint = "nota_track_clear_articulation_map")]
    internal static partial NotaResult TrackClearArticulationMap(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_articulation_map_json")]
    internal static partial int TrackGetArticulationMapJson(EngineHandle engine, int trackId, byte[]? output, int maxLen);

    // --- freeze (M7) ---
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_begin")]
    internal static partial long TrackFreezeBegin(EngineHandle engine, int trackId, double lengthBeats);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_end")]
    internal static partial void TrackFreezeEnd(EngineHandle engine, int trackId);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_cancel")]
    internal static partial void TrackFreezeCancel(EngineHandle engine);
    [LibraryImport(Lib, EntryPoint = "nota_track_bounce_begin")]
    internal static partial long TrackBounceBegin(EngineHandle engine, int trackId, double lengthBeats);
    [LibraryImport(Lib, EntryPoint = "nota_track_bounce_range_begin")]
    internal static partial long TrackBounceRangeBegin(EngineHandle engine, int trackId, double startBeat, double endBeat);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_take")]
    internal static partial long TrackFreezeTake(EngineHandle engine, [Out] float[] outFrames, long capFrames);
    [LibraryImport(Lib, EntryPoint = "nota_track_paste_audio_frames", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TrackPasteAudioFrames(EngineHandle engine, int trackId, [In] float[] interleaved,
                                                      long frames, double atBeat, string? name);
    [LibraryImport(Lib, EntryPoint = "nota_track_unfreeze")]
    internal static partial void TrackUnfreeze(EngineHandle engine, int trackId);
    [LibraryImport(Lib, EntryPoint = "nota_track_is_frozen")]
    internal static partial int TrackIsFrozen(EngineHandle engine, int trackId);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_get_state")]
    internal static partial int TrackFreezeGetState(EngineHandle engine, int trackId, [Out] byte[]? outBytes, int cap);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_set_state")]
    internal static partial void TrackFreezeSetState(EngineHandle engine, int trackId, [In] byte[] data, int size);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_peaks")]
    internal static partial int ClipGetPeaks(EngineHandle engine, int trackId, int clipIndex,
                                             [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_source_peaks")]
    internal static partial int ClipGetSourcePeaks(EngineHandle engine, int trackId, int clipIndex,
                                                   [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_warp_full_peaks")]
    internal static partial int ClipGetWarpFullPeaks(EngineHandle engine, int trackId, int clipIndex,
                                                     [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_warp_peaks_range")]
    internal static partial int ClipGetWarpPeaksRange(EngineHandle engine, int trackId, int clipIndex, double beat0, double beat1,
                                                      [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_source_peaks_range")]
    internal static partial int ClipGetSourcePeaksRange(EngineHandle engine, int trackId, int clipIndex, double frame0, double frame1,
                                                        [Out] float[] outMinMax, int maxPoints);

    internal const int ClipLevelsPlayed = 0, ClipLevelsSource = 1, ClipLevelsWarpFull = 2,
                       ClipLevelsWarpRange = 3, ClipLevelsSourceRange = 4, ClipLevelsOverview = 0x100;   // NOTA_CLIP_LEVELS_*

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_levels")]
    internal static partial int ClipGetLevels(EngineHandle engine, int trackId, int clipIndex, int view, double a, double b,
                                              [Out] float[] outMinMax, [Out] float[]? outRms, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_physical_synth_track")]
    internal static partial int AddPhysicalSynthTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_wavetable_synth_track")]
    internal static partial int AddWavetableSynthTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_volt_synth_track")]
    internal static partial int AddVoltSynthTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_bass_synth_track")]
    internal static partial int AddBassSynthTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_pendulum_synth_track")]
    internal static partial int AddPendulumSynthTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_operator_synth_track")]
    internal static partial int AddOperatorSynthTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_grain_synth_track")]
    internal static partial int AddGrainSynthTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_flux_synth_track")]
    internal static partial int AddFluxSynthTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_rhythm_track")]
    internal static partial int AddRhythmTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_monolith_track")]
    internal static partial int AddMonolithTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_pentad_track")]
    internal static partial int AddPentadTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_consort_track")]
    internal static partial int AddConsortTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_keys_track")]
    internal static partial int AddKeysTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_mosaic_track")]
    internal static partial int AddMosaicTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_twin_track")]
    internal static partial int AddTwinTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_mosaic_set_program", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MosaicSetProgram(EngineHandle engine, int trackId, string text, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_track_mosaic_program")]
    internal static unsafe partial int MosaicProgram(EngineHandle engine, int trackId, byte* output, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_mosaic_status")]
    internal static partial int MosaicStatus(EngineHandle engine, int trackId, out NotaMosaicStatus status);

    [LibraryImport(Lib, EntryPoint = "nota_track_mosaic_zone_sample_id")]
    internal static partial long MosaicZoneSampleId(EngineHandle engine, int trackId, int zone);

    [LibraryImport(Lib, EntryPoint = "nota_path_root_set", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void PathRootSet(string name, string path);

    [LibraryImport(Lib, EntryPoint = "nota_file_decode_mono", StringMarshalling = StringMarshalling.Utf8)]
    internal static unsafe partial long FileDecodeMono(string path, double maxSeconds, float* output, long cap, out double sampleRate);

    // ---- Nota Aurora custom wavetables (specs/053) ----
    [LibraryImport(Lib, EntryPoint = "nota_aurora_table_build", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuroraTableBuild(string path, out IntPtr table);

    [LibraryImport(Lib, EntryPoint = "nota_aurora_table_from_frames", StringMarshalling = StringMarshalling.Utf8)]
    internal static unsafe partial int AuroraTableFromFrames(float* frames, int count, string name, int origin, out IntPtr table);

    [LibraryImport(Lib, EntryPoint = "nota_aurora_table_info")]
    internal static partial int AuroraTableInfo(IntPtr table, out NotaAuroraTableInfoRaw info);

    [LibraryImport(Lib, EntryPoint = "nota_aurora_table_frames")]
    internal static unsafe partial long AuroraTableFrames(IntPtr table, float* output, long cap);

    [LibraryImport(Lib, EntryPoint = "nota_aurora_table_free")]
    internal static partial void AuroraTableFree(IntPtr table);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_set_table")]
    internal static partial int AuroraSetTable(EngineHandle engine, int trackId, int osc, IntPtr table, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_clear_table")]
    internal static partial int AuroraClearTable(EngineHandle engine, int trackId, int osc);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_set_source")]
    internal static partial int AuroraSetSource(EngineHandle engine, int trackId, int osc, int useCustom, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_set_missing", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuroraSetMissing(EngineHandle engine, int trackId, int osc, string name);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_table_info")]
    internal static partial int AuroraTrackTableInfo(EngineHandle engine, int trackId, int osc, out NotaAuroraTableInfoRaw info);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_table_read")]
    internal static unsafe partial long AuroraTableRead(EngineHandle engine, int trackId, int osc, float* output, long cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_table_preview")]
    internal static unsafe partial int AuroraTablePreview(EngineHandle engine, int trackId, int osc, int repFrames, int gridFrames, int points, float* output, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_state")]
    internal static unsafe partial int AuroraState(EngineHandle engine, int trackId, int includeTables, byte* output, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_action")]
    internal static partial void InstrumentAction(EngineHandle engine, int trackId, int id, int iarg, float farg);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_set_state_undoable")]
    internal static partial int InstrumentSetStateUndoable(EngineHandle engine, int trackId, byte[] data, int size);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_grain_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetTrackGrainSample(EngineHandle engine, int trackId, string path, int rootNote);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_grain_root")]
    internal static partial int SetTrackGrainRoot(EngineHandle engine, int trackId, int rootNote);

    [LibraryImport(Lib, EntryPoint = "nota_track_grain_info")]
    internal static partial int TrackGrainInfo(EngineHandle engine, int trackId, out NotaSamplerInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_track_rhythm_set_voice_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RhythmSetVoiceSample(EngineHandle engine, int trackId, int voice, string path);

    [LibraryImport(Lib, EntryPoint = "nota_track_rhythm_voice_info")]
    internal static partial int RhythmVoiceInfo(EngineHandle engine, int trackId, int voice, out NotaSamplerInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_track_rhythm_voice_source")]
    internal static partial int RhythmVoiceSource(EngineHandle engine, int trackId, int voice);

    // Nota Rhythm per-voice insert chains + kit label.
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_count")]
    internal static partial int RhythmVoiceDeviceCount(EngineHandle engine, int trackId, int voice);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_add_voice_device")]
    internal static partial int RhythmAddVoiceDevice(EngineHandle engine, int trackId, int voice, int kind);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_remove_voice_device")]
    internal static partial int RhythmRemoveVoiceDevice(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_move_voice_device")]
    internal static partial int RhythmMoveVoiceDevice(EngineHandle engine, int trackId, int voice, int from, int to);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_name")]
    internal static partial IntPtr RhythmVoiceDeviceName(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_builtin_kind")]
    internal static partial int RhythmVoiceDeviceBuiltinKind(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_count")]
    internal static partial int RhythmVoiceDeviceParamCount(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_name")]
    internal static partial IntPtr RhythmVoiceDeviceParamName(EngineHandle engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_min")]
    internal static partial float RhythmVoiceDeviceParamMin(EngineHandle engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_max")]
    internal static partial float RhythmVoiceDeviceParamMax(EngineHandle engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_get")]
    internal static partial float RhythmVoiceDeviceParamGet(EngineHandle engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_set")]
    internal static partial void RhythmVoiceDeviceParamSet(EngineHandle engine, int trackId, int voice, int dev, int param, float value);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_bypassed")]
    internal static partial int RhythmVoiceDeviceBypassed(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_gain_reduction")]
    internal static partial float RhythmVoiceDeviceGainReduction(EngineHandle engine, int trackId, int voice, int dev);
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_scope")]
    internal static partial int RhythmVoiceDeviceScope(EngineHandle engine, int trackId, int voice, int dev, [Out] float[] outSamples, int maxSamples);
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_layer_wave")]
    internal static partial int RhythmVoiceDeviceLayerWave(EngineHandle engine, int trackId, int voice, int dev, int layer, [Out] float[] outSamples, int maxSamples);
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_text")]
    internal static partial int RhythmVoiceDeviceText(EngineHandle engine, int trackId, int voice, int dev, int id, [Out] byte[]? outBytes, int cap);
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_action")]
    internal static partial void RhythmVoiceDeviceAction(EngineHandle engine, int trackId, int voice, int dev, int id, int iarg, float farg);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_voice_device_bypassed")]
    internal static partial void RhythmSetVoiceDeviceBypassed(EngineHandle engine, int trackId, int voice, int dev, int bypassed);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_kit_name")]
    internal static partial IntPtr RhythmKitName(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_kit_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RhythmSetKitName(EngineHandle engine, int trackId, string name);

    // Nota Rhythm macros: names + mappings (the values are the macro1..8 plugin params).
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_macro_name")]
    internal static partial IntPtr RhythmMacroName(EngineHandle engine, int trackId, int macro);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_macro_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RhythmSetMacroName(EngineHandle engine, int trackId, int macro, string name);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_add_macro_mapping")]
    internal static partial int RhythmAddMacroMapping(EngineHandle engine, int trackId, int macro, int voice, int device, int param, float lo, float hi);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_macro_mapping_count")]
    internal static partial int RhythmMacroMappingCount(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_macro_mapping_info")]
    internal static partial int RhythmMacroMappingInfo(EngineHandle engine, int trackId, int index, out int macro, out int voice,
        out int device, out int param, out float lo, out float hi, out int curve);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_remove_macro_mapping")]
    internal static partial int RhythmRemoveMacroMapping(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_macro_mapping_range")]
    internal static partial int RhythmSetMacroMappingRange(EngineHandle engine, int trackId, int index, float lo, float hi);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_macro_mapping_curve")]
    internal static partial int RhythmSetMacroMappingCurve(EngineHandle engine, int trackId, int index, int curve);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_clear_macros")]
    internal static partial void RhythmClearMacros(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_grain_play_positions")]
    internal static partial int TrackGrainPlayPositions(EngineHandle engine, int trackId, [Out] float[] outPos, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_track_active_voices")]
    internal static partial int TrackActiveVoices(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_held_notes")]
    internal static partial int TrackHeldNotes(EngineHandle engine, int trackId, [Out] int[] outNotes, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_engine_live_held_notes")]
    internal static partial int LiveHeldNotes(EngineHandle engine, [Out] int[] outNotes, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_scope")]
    internal static partial int TrackInstrumentScope(EngineHandle engine, int trackId, [Out] float[] outv, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_output")]
    internal static partial int TrackInstrumentOutput(EngineHandle engine, int trackId, [Out] float[] outv, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_sampler_track", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddSamplerTrack(EngineHandle engine, string path, int rootNote, int loop);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_sampler_instrument_track")]
    internal static partial int AddSamplerInstrumentTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_sampler_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetTrackSamplerSample(EngineHandle engine, int trackId, string path, int rootNote);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_sampler_root")]
    internal static partial int SetTrackSamplerRoot(EngineHandle engine, int trackId, int rootNote);

    [LibraryImport(Lib, EntryPoint = "nota_track_sampler_play_position")]
    internal static partial float SamplerPlayPosition(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_note_expr_create")]
    internal static partial int NoteExprCreate(EngineHandle engine, [In] NotaExprPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_note_expr_points")]
    internal static partial int NoteExprPoints(EngineHandle engine, int exprId, [Out] NotaExprPoint[]? outPoints, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_armed")]
    internal static partial NotaResult SetTrackArmed(EngineHandle engine, int trackId, int armed);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_audio_clip_info")]
    internal static partial int GetAudioClipInfo(EngineHandle engine, int trackId, int clipIndex, out NotaAudioClipInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_audio_clip_ex", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddAudioClipEx(EngineHandle engine, int trackId, string path, double startBeat,
                                               double sourceOffsetFrames, long lengthFrames, float gain);

    [LibraryImport(Lib, EntryPoint = "nota_sample_get_info")]
    internal static partial int SampleGetInfo(EngineHandle engine, long sampleId, out NotaSampleInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_sample_read")]
    internal static partial long SampleRead(EngineHandle engine, long sampleId, [Out] float[]? outBuffer, long cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_sampler_info")]
    internal static partial int TrackSamplerInfo(EngineHandle engine, int trackId, out NotaSamplerInfo info);


    // --- MIDI input list (specs/115) ---
    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_inputs", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult TrackSetMidiInputs(EngineHandle engine, int trackId, int all, ushort allChannels,
        string[] uids, string[] names, ushort[] masks, int count);

    [LibraryImport(Lib, EntryPoint = "nota_track_midi_input_count")]
    internal static partial int TrackMidiInputCount(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_midi_input_all_channels")]
    internal static partial ushort TrackMidiInputAllChannels(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_midi_input_at")]
    internal static partial int TrackMidiInputAt(EngineHandle engine, int trackId, int index, int field, [Out] byte[]? buf, int cap, out ushort mask);

    // --- External MIDI (specs/115) ---
    [LibraryImport(Lib, EntryPoint = "nota_engine_add_external_midi_track")]
    internal static partial int AddExternalMidiTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_external_midi_set", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult ExternalMidiSet(EngineHandle engine, int trackId, string outputUid, string outputName,
        string roleId, int channel);

    [LibraryImport(Lib, EntryPoint = "nota_external_midi_text")]
    internal static partial int ExternalMidiText(EngineHandle engine, int trackId, int field, [Out] byte[]? buf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_external_midi_channel")]
    internal static partial int ExternalMidiChannel(EngineHandle engine, int trackId);


    [LibraryImport(Lib, EntryPoint = "nota_external_midi_status")]
    internal static partial int ExternalMidiStatus(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_external_midi_dropped")]
    internal static partial uint ExternalMidiDropped(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_midi_roles_set", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult MidiRolesSet(EngineHandle engine, string[] ids, string[] names, string[] uids, string[] outNames, int count);

    [LibraryImport(Lib, EntryPoint = "nota_midi_role_count")]
    internal static partial int MidiRoleCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_midi_role_text")]
    internal static partial int MidiRoleText(EngineHandle engine, int index, int field, [Out] byte[]? buf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_midi_role_rebind", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult MidiRoleRebind(EngineHandle engine, string roleId, string uid, string name);
}

/// <summary>Native NotaAuroraTableInfo (specs/053), turned into
/// <see cref="Nota.Application.AuroraTableInfo"/> by <see cref="NotaEngine"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NotaAuroraTableInfoRaw
{
    public int Frames;
    public int Origin;
    public int TruncatedLength;
    public int TruncatedFrames;
    public int UseCustom;
    public int Missing;
    public uint Serial;
    public fixed byte Hash[16];
    public fixed byte Name[256];
}
