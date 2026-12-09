// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

/// <summary>Tracks, mixer strips, send/return buses, arrangement clips & MIDI notes, audio-clip/sample persistence.</summary>
/// <remarks>Part of <see cref="NotaEngine"/>'s P/Invoke surface; see nota_engine.h.</remarks>
internal static partial class NativeMethods
{
    [LibraryImport(Lib, EntryPoint = "nota_track_set_send_connections")]
    internal static partial NotaResult SetTrackSendConnections(IntPtr engine, int track, [In] int[] returnTracks, [In] float[] levels, int count);
    [LibraryImport(Lib, EntryPoint = "nota_track_set_main_output")]
    internal static partial MainOutputResult SetTrackMainOutput(IntPtr engine, int track, int destination);
    [LibraryImport(Lib, EntryPoint = "nota_track_main_output")]
    internal static partial int TrackMainOutput(IntPtr engine, int track);
    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_sources")]
    internal static partial NotaResult SetTrackMidiSources(IntPtr engine, int track, [In] int[] sources, int count);
    [LibraryImport(Lib, EntryPoint = "nota_track_midi_source_count")]
    internal static partial int TrackMidiSourceCount(IntPtr engine, int track);
    [LibraryImport(Lib, EntryPoint = "nota_track_midi_source_at")]
    internal static partial int TrackMidiSourceAt(IntPtr engine, int track, int index);
    [LibraryImport(Lib, EntryPoint = "nota_routing_request_key_activity")]
    internal static partial void RequestRoutingKeyActivity(IntPtr engine);
    [LibraryImport(Lib, EntryPoint = "nota_routing_output_activity")]
    internal static partial void RoutingOutputActivity(IntPtr engine, int track, int rack, int chain, int kind,
        int slot, ulong identity, out float peak, out ulong midi);
    [LibraryImport(Lib, EntryPoint = "nota_routing_key_activity")]
    internal static partial void RoutingKeyActivity(IntPtr engine, int track, int rack, int chain, int kind,
        int slot, ulong identity, out float peak, out ulong midi);
    [LibraryImport(Lib, EntryPoint = "nota_routing_sidechain_kind")]
    internal static partial int RoutingSidechainKind(IntPtr engine, int track, int rack, int chain, int kind, int slot);
    [LibraryImport(Lib, EntryPoint = "nota_routing_set_sidechain")]
    internal static partial int SetRoutingSidechain(IntPtr engine, int track, int rack, int chain, int kind, int slot,
        int source, int part, int pre, float gain, float mix);
    [LibraryImport(Lib, EntryPoint = "nota_routing_sidechain")]
    internal static partial int RoutingSidechain(IntPtr engine, int track, int rack, int chain, int kind, int slot,
        out int source, out int part, out int pre, out float gain, out float mix);
    [LibraryImport(Lib, EntryPoint = "nota_routing_midi_output_serial")]
    internal static partial ulong RoutingMidiOutputSerial(IntPtr engine, int track, ulong identity);

    [LibraryImport(Lib, EntryPoint = "nota_routing_object_id")]
    internal static partial ulong RoutingObjectId(IntPtr engine, int track, int rack, int chain, int kind, int slot);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_retained_audio_timing")]
    internal static partial int GetRetainedAudioTiming(IntPtr engine, int trackId, int clipIndex,
        out RetainedAudioTiming timing, [Out] AutomationPoint[]? points, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_restore_retained_audio_timing")]
    internal static partial NotaResult RestoreRetainedAudioTiming(IntPtr engine, int trackId, int clipIndex,
        in RetainedAudioTiming timing, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_retained_warp_peaks")]
    internal static partial int RetainedWarpPeaks(IntPtr engine, int trackId, int clipIndex,
        double from, double to, [Out] float[] peaks, int count, [Out] float[] rms);
    [LibraryImport(Lib, EntryPoint = "nota_engine_add_audio_track")]
    internal static partial int AddAudioTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_audio_clip", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddAudioClip(IntPtr engine, int trackId, string path, double startBeat);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_volume")]
    internal static partial NotaResult SetTrackVolume(IntPtr engine, int trackId, float volume);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_pan")]
    internal static partial NotaResult SetTrackPan(IntPtr engine, int trackId, float pan);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_mute")]
    internal static partial NotaResult SetTrackMute(IntPtr engine, int trackId, int mute);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_cue")]
    internal static partial NotaResult SetTrackCue(IntPtr engine, int trackId, int on);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_cue")]
    internal static partial int GetTrackCue(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_solo")]
    internal static partial NotaResult SetTrackSolo(IntPtr engine, int trackId, int solo);

    [LibraryImport(Lib, EntryPoint = "nota_engine_track_count")]
    internal static partial int TrackCount(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_duplicate_track")]
    internal static partial int DuplicateTrack(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_track_like")]
    internal static partial int AddTrackLike(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_remove_track")]
    internal static partial NotaResult RemoveTrack(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_move_track")]
    internal static partial NotaResult MoveTrack(IntPtr engine, int trackId, int toIndex);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_group_track")]
    internal static partial int AddGroupTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_create_group")]
    internal static partial int CreateGroup(IntPtr engine, [In] int[] trackIds, int n);

    [LibraryImport(Lib, EntryPoint = "nota_engine_ungroup")]
    internal static partial NotaResult Ungroup(IntPtr engine, int groupId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_track_group")]
    internal static partial NotaResult SetTrackGroup(IntPtr engine, int trackId, int groupId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_duplicate_tracks")]
    internal static partial int DuplicateTracks(IntPtr engine, [In] int[] trackIds, int n, [Out] int[] outIds, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_engine_remove_tracks")]
    internal static partial NotaResult RemoveTracks(IntPtr engine, [In] int[] trackIds, int n);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_return_track")]
    internal static partial int AddReturnTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_send")]
    internal static partial NotaResult SetTrackSend(IntPtr engine, int trackId, int bus, float level);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_send")]
    internal static partial float GetTrackSend(IntPtr engine, int trackId, int bus);

    [LibraryImport(Lib, EntryPoint = "nota_engine_return_track_count")]
    internal static partial int ReturnTrackCount(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_return_index")]
    internal static partial int TrackReturnIndex(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_get_track_info")]
    internal static partial int GetTrackInfo(IntPtr engine, int index, out NotaTrackInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_clip_info")]
    internal static partial int GetClipInfo(IntPtr engine, int trackId, int clipIndex, out NotaClipInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_clip_move")]
    internal static partial NotaResult ClipMove(IntPtr engine, int trackId, int clipIndex, double newStartBeat);

    [LibraryImport(Lib, EntryPoint = "nota_clip_move_to_track")]
    internal static partial NotaResult ClipMoveToTrack(IntPtr engine, int srcTrackId, int clipIndex, int destTrackId, double newStartBeat);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_move")]
    internal static partial NotaResult ClipsBlockMove(IntPtr engine, int[] trackIds, int[] clipIndices, int[] destTrackIds, double[] newStarts, int n);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_copy_at")]
    internal static partial NotaResult ClipsBlockCopyAt(IntPtr engine, int[] trackIds, int[] clipIndices, int[] destTrackIds, double[] newStarts, int n);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_link_at")]
    internal static partial NotaResult ClipsBlockLinkAt(IntPtr engine, int[] trackIds, int[] clipIndices, int[] destTrackIds, double[] newStarts, int n);

    [LibraryImport(Lib, EntryPoint = "nota_clip_trim")]
    internal static partial NotaResult ClipTrim(IntPtr engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Lib, EntryPoint = "nota_clip_stretch_midi")]
    internal static partial NotaResult ClipStretchMidi(IntPtr engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Lib, EntryPoint = "nota_clip_resize_audio")]
    internal static partial NotaResult ClipResizeAudio(IntPtr engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_source_region")]
    internal static partial NotaResult ClipSetSourceRegion(IntPtr engine, int trackId, int clipIndex, double offsetFrames, long lengthFrames);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_warp_trim")]
    internal static partial NotaResult ClipSetWarpTrim(IntPtr engine, int trackId, int clipIndex, double playStart, double playEnd);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_gain")]
    internal static partial NotaResult ClipSetGain(IntPtr engine, int trackId, int clipIndex, float gain);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_adsr")]
    internal static partial int ClipGetAdsr(IntPtr engine, int trackId, int clipIndex, out ClipAdsr adsr);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_adsr")]
    internal static partial NotaResult ClipSetAdsr(IntPtr engine, int trackId, int clipIndex, in ClipAdsr adsr);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_active")]
    internal static partial NotaResult ClipSetActive(IntPtr engine, int trackId, int clipIndex, int active);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_pitch")]
    internal static partial NotaResult ClipSetPitch(IntPtr engine, int trackId, int clipIndex, float semitones);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_reverse")]
    internal static partial NotaResult ClipSetReverse(IntPtr engine, int trackId, int clipIndex, int reversed);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_warp")]
    internal static partial NotaResult ClipSetWarp(IntPtr engine, int trackId, int clipIndex, int enabled, int mode);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_warp_length")]
    internal static partial NotaResult ClipSetWarpLength(IntPtr engine, int trackId, int clipIndex, double beats);

    [LibraryImport(Lib, EntryPoint = "nota_clip_auto_warp")]
    internal static partial double ClipAutoWarp(IntPtr engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_beat_warp")]
    internal static partial double ClipBeatWarp(IntPtr engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_defer_warp_build")]
    internal static partial void SetDeferWarpBuild(IntPtr engine, int defer);

    [LibraryImport(Lib, EntryPoint = "nota_engine_warp_build_step")]
    internal static partial long WarpBuildStep(IntPtr engine, int maxFrames);

    [LibraryImport(Lib, EntryPoint = "nota_engine_warp_build_remaining")]
    internal static partial long WarpBuildRemaining(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_warp_build_poll")]
    internal static partial long WarpBuildPoll(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_clip_volume_env_get")]
    internal static partial int ClipVolumeEnvGet(IntPtr engine, int trackId, int clipIndex, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_volume_env_set")]
    internal static partial NotaResult ClipVolumeEnvSet(IntPtr engine, int trackId, int clipIndex, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_pan_env_get")]
    internal static partial int ClipPanEnvGet(IntPtr engine, int trackId, int clipIndex, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_pan_env_set")]
    internal static partial NotaResult ClipPanEnvSet(IntPtr engine, int trackId, int clipIndex, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_env_get")]
    internal static partial int MidiClipEnvGet(IntPtr engine, int trackId, int clipIndex, int kind, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_env_set")]
    internal static partial NotaResult MidiClipEnvSet(IntPtr engine, int trackId, int clipIndex, int kind, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_ctl_list")]
    internal static partial int MidiClipCtlList(IntPtr engine, int trackId, int clipIndex, [Out] int[]? outCtls, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_ctl_get")]
    internal static partial int MidiClipCtlGet(IntPtr engine, int trackId, int clipIndex, int ctl, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_midi_clip_ctl_set")]
    internal static partial NotaResult MidiClipCtlSet(IntPtr engine, int trackId, int clipIndex, int ctl, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_session_ctl_list")]
    internal static partial int SessionCtlList(IntPtr engine, int trackId, int scene, [Out] int[]? outCtls, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_session_ctl_get")]
    internal static partial int SessionCtlGet(IntPtr engine, int trackId, int scene, int ctl, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_session_ctl_set")]
    internal static partial NotaResult SessionCtlSet(IntPtr engine, int trackId, int scene, int ctl, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_warp_markers")]
    internal static partial NotaResult ClipSetWarpMarkers(IntPtr engine, int trackId, int clipIndex, [In] double[] srcFrames, [In] double[] beats, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_warp_markers")]
    internal static partial int ClipGetWarpMarkers(IntPtr engine, int trackId, int clipIndex, [Out] double[] outSrc, [Out] double[] outBeat, int maxCount);

    [LibraryImport(Lib, EntryPoint = "nota_clip_split")]
    internal static partial int ClipSplit(IntPtr engine, int trackId, int clipIndex, double atBeat);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_split_fades")]
    internal static partial void EngineSetSplitFades(IntPtr engine, int on);

    [LibraryImport(Lib, EntryPoint = "nota_engine_split_fades")]
    internal static partial int EngineSplitFades(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_clips_fade_splits")]
    internal static partial NotaResult ClipsFadeSplits(IntPtr engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_duplicate")]
    internal static partial int ClipDuplicate(IntPtr engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_delete")]
    internal static partial NotaResult ClipDelete(IntPtr engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_copy")]
    internal static partial NotaResult ClipCopy(IntPtr engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_cut")]
    internal static partial NotaResult ClipCut(IntPtr engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_paste")]
    internal static partial int ClipPaste(IntPtr engine, int destTrackId, double atBeat);

    [LibraryImport(Lib, EntryPoint = "nota_clip_clipboard_kind")]
    internal static partial int ClipClipboardKind(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_copy")]
    internal static partial NotaResult ClipsBlockCopy(IntPtr engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_cut")]
    internal static partial NotaResult ClipsBlockCut(IntPtr engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_paste")]
    internal static partial int ClipsBlockPaste(IntPtr engine, double atBeat, int destTrackId);

    [LibraryImport(Lib, EntryPoint = "nota_clips_to_session")]
    internal static partial int ClipsToSession(IntPtr engine, [In] int[] trackIds, [In] int[] clipIndices, int count, int startScene);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_paste_to_session")]
    internal static partial int ClipsBlockPasteToSession(IntPtr engine, int destTrackId, int startScene);

    [LibraryImport(Lib, EntryPoint = "nota_session_slots_to_arrangement")]
    internal static partial int SessionSlotsToArrangement(IntPtr engine, [In] int[] trackIds, [In] int[] scenes, int count, double atBeat, int destTrackId);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_duplicate")]
    internal static partial double ClipsBlockDuplicate(IntPtr engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clips_block_count")]
    internal static partial int ClipsBlockCount(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_clips_copy_range")]
    internal static partial NotaResult ClipsCopyRange(IntPtr engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_clips_cut_range")]
    internal static partial NotaResult ClipsCutRange(IntPtr engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_clips_delete_range")]
    internal static partial NotaResult ClipsDeleteRange(IntPtr engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_clips_duplicate_range")]
    internal static partial double ClipsDuplicateRange(IntPtr engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_arrangement_insert_time")]
    internal static partial NotaResult ArrangementInsertTime(IntPtr engine, double at, double len, int duplicate);

    [LibraryImport(Lib, EntryPoint = "nota_clips_split_range")]
    internal static partial NotaResult ClipsSplitRange(IntPtr engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_clips_consolidate_range")]
    internal static partial NotaResult ClipsConsolidateRange(IntPtr engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_automation_lock")]
    internal static partial void SetAutomationLock(IntPtr engine, int locked);

    [LibraryImport(Lib, EntryPoint = "nota_engine_automation_lock")]
    internal static partial int AutomationLock(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_last_move_kept_device_automation")]
    internal static partial int LastMoveKeptDeviceAutomation(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_clips_last_placed")]
    internal static partial int ClipsLastPlaced(IntPtr engine, [Out] int[]? outTrackIds, [Out] int[]? outClipIndices, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult ClipSetName(IntPtr engine, int trackId, int clipIndex, string name);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_name")]
    internal static partial int ClipGetName(IntPtr engine, int trackId, int clipIndex, [Out] byte[] outBuf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_clip_source_id")]
    internal static partial ulong ClipSourceId(IntPtr engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_arrangement_loop")]
    internal static partial int ClipGetArrangementLoop(nint engine, int trackId, int clipIndex, out double begin, out double end, out double offset);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_arrangement_loop")]
    internal static partial NotaResult ClipSetArrangementLoop(nint engine, int trackId, int clipIndex, double begin, double end,
        double offset, double duration, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_clip_clear_arrangement_loop")]
    internal static partial NotaResult ClipClearArrangementLoop(nint engine, int trackId, int clipIndex, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_clip_restore_source_id")]
    internal static partial NotaResult ClipRestoreSourceId(IntPtr engine, int trackId, int clipIndex, ulong sourceId);

    [LibraryImport(Lib, EntryPoint = "nota_clip_audio_loop_timing")]
    internal static partial int ClipAudioLoopTiming(nint engine, int trackId, int clipIndex,
        out double offset, out double duration, out int fades);

    [LibraryImport(Lib, EntryPoint = "nota_clip_restore_audio_loop_timing")]
    internal static partial NotaResult ClipRestoreAudioLoopTiming(nint engine, int trackId, int clipIndex,
        double offset, double duration, int fades);

    [LibraryImport(Lib, EntryPoint = "nota_clip_make_loop_occurrence_unique")]
    internal static partial int ClipMakeLoopOccurrenceUnique(nint engine, int trackId, int clipIndex, double beat);

    [LibraryImport(Lib, EntryPoint = "nota_clip_make_unique")]
    internal static partial NotaResult ClipMakeUnique(IntPtr engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult TrackSetName(IntPtr engine, int trackId, string name);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_name")]
    internal static partial int TrackGetName(IntPtr engine, int trackId, [Out] byte[] outBuf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_color")]
    internal static partial NotaResult TrackSetColor(IntPtr engine, int trackId, int colorIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_color")]
    internal static partial int TrackGetColor(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_piano_fold")]
    internal static partial NotaResult TrackSetPianoFold(IntPtr engine, int trackId, int on);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_piano_fold")]
    internal static partial int TrackGetPianoFold(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_edit_link")]
    internal static partial NotaResult TrackSetEditLink(IntPtr engine, int trackId, int on);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_edit_link")]
    internal static partial int TrackGetEditLink(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_copy")]
    internal static partial NotaResult TrackCopy(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_paste")]
    internal static partial int TrackPaste(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_copy_many")]
    internal static partial NotaResult TrackCopyMany(IntPtr engine, [In] int[] trackIds, int n);

    [LibraryImport(Lib, EntryPoint = "nota_track_paste_after")]
    internal static partial int TrackPasteAfter(IntPtr engine, int afterTrackId, [Out] int[] outIds, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_has_clipboard")]
    internal static partial int TrackHasClipboard(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_record_input")]
    internal static partial NotaResult TrackSetRecordInput(IntPtr engine, int trackId, int source);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_record_input")]
    internal static partial int TrackGetRecordInput(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_input_channels")]
    internal static partial NotaResult TrackSetInputChannels(IntPtr engine, int trackId, int channels);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_input_channels")]
    internal static partial int TrackGetInputChannels(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_input")]
    internal static partial NotaResult TrackSetInput(IntPtr engine, int trackId, int first, int width);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_input")]
    internal static partial int TrackGetInput(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_input_available")]
    internal static partial int TrackInputAvailable(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_audio_input_channel_count")]
    internal static partial int AudioInputChannelCount(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_audio_input_channel_name")]
    internal static partial int AudioInputChannelName(IntPtr engine, int index, [Out] byte[] outBuf, int cap);

    // --- output routing (specs/089) ---
    [LibraryImport(Lib, EntryPoint = "nota_audio_output_channel_count")]
    internal static partial int AudioOutputChannelCount(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_audio_output_channel_name")]
    internal static partial int AudioOutputChannelName(IntPtr engine, int index, [Out] byte[] outBuf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_audio_set_output_routing")]
    internal static partial NotaResult AudioSetOutputRouting(IntPtr engine, int mainFirst, int mainWidth, int cueFirst, int cueWidth);

    [LibraryImport(Lib, EntryPoint = "nota_audio_output_routing_state")]
    internal static partial int AudioOutputRoutingState(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_test_output_device")]
    internal static partial void EngineSetTestOutputDevice(IntPtr engine, int channels);

    [LibraryImport(Lib, EntryPoint = "nota_audio_scatter_test")]
    internal static partial int AudioScatterTest(IntPtr engine, float[] mainIn, float[]? cueIn, [Out] float[] deviceOut, int deviceChannels, int frames);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_input_uid", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult TrackSetMidiInputUid(IntPtr engine, int trackId, string? uid, int channel);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_midi_input_uid")]
    internal static partial int TrackGetMidiInputUid(IntPtr engine, int trackId, [Out] byte[] outBuf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_input")]
    internal static partial NotaResult TrackSetMidiInput(IntPtr engine, int trackId, int source, int channel);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_midi_input")]
    internal static partial int TrackGetMidiInput(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_midi_source_of_uid", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MidiSourceOfUid(IntPtr engine, string uid);

    [LibraryImport(Lib, EntryPoint = "nota_engine_push_midi_for_test")]
    internal static partial void EnginePushMidiForTest(IntPtr engine, int source, int status, int channel, int d1, int d2);

    [LibraryImport(Lib, EntryPoint = "nota_audio_input_set_disabled")]
    internal static partial void AudioInputSetDisabled(IntPtr engine, int[] channels, int count);

    [LibraryImport(Lib, EntryPoint = "nota_audio_input_probe")]
    internal static partial int AudioInputProbe(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_feed_input_test")]
    internal static partial void EngineFeedInputTest(IntPtr engine, float[] interleaved, int frames, int channels);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_test_input_device")]
    internal static partial void EngineSetTestInputDevice(IntPtr engine, int channels);

    [LibraryImport(Lib, EntryPoint = "nota_take_record_test_n")]
    internal static partial int TakeRecordTestN(IntPtr engine, int trackId, float[] interleaved, int channels, int frames, double startBeat);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_monitor")]
    internal static partial NotaResult TrackSetMonitor(IntPtr engine, int trackId, int on);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_monitor")]
    internal static partial int TrackGetMonitor(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_push_monitor_frames")]
    internal static partial void EnginePushMonitorFrames(IntPtr engine, float[] interleavedStereo, int frames);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_monitor_input_test")]
    internal static partial void EngineSetMonitorInputTest(IntPtr engine, double sampleRate, int blockFrames);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_source")]
    internal static partial NotaResult TrackSetMidiSource(IntPtr engine, int trackId, int sourceTrackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_midi_source")]
    internal static partial int TrackGetMidiSource(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_offset_ms")]
    internal static partial NotaResult TrackSetMidiOffsetMs(IntPtr engine, int trackId, double ms);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_midi_offset_ms")]
    internal static partial double TrackGetMidiOffsetMs(IntPtr engine, int trackId);

    // --- articulation maps (specs/085) ---
    [LibraryImport(Lib, EntryPoint = "nota_track_set_articulation_map")]
    internal static partial NotaResult TrackSetArticulationMap(IntPtr engine, int trackId, int defaultId,
        NotaArticulationEntry[] entries, int entryCount, NotaArticulationAction[] actions, int actionCount,
        byte[] mapJson, int mapJsonLen);

    [LibraryImport(Lib, EntryPoint = "nota_track_clear_articulation_map")]
    internal static partial NotaResult TrackClearArticulationMap(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_articulation_map_json")]
    internal static partial int TrackGetArticulationMapJson(IntPtr engine, int trackId, byte[]? output, int maxLen);

    // --- freeze (M7) ---
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_begin")]
    internal static partial long TrackFreezeBegin(IntPtr engine, int trackId, double lengthBeats);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_end")]
    internal static partial void TrackFreezeEnd(IntPtr engine, int trackId);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_cancel")]
    internal static partial void TrackFreezeCancel(IntPtr engine);
    [LibraryImport(Lib, EntryPoint = "nota_track_bounce_begin")]
    internal static partial long TrackBounceBegin(IntPtr engine, int trackId, double lengthBeats);
    [LibraryImport(Lib, EntryPoint = "nota_track_bounce_range_begin")]
    internal static partial long TrackBounceRangeBegin(IntPtr engine, int trackId, double startBeat, double endBeat);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_take")]
    internal static partial long TrackFreezeTake(IntPtr engine, [Out] float[] outFrames, long capFrames);
    [LibraryImport(Lib, EntryPoint = "nota_track_paste_audio_frames", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TrackPasteAudioFrames(IntPtr engine, int trackId, [In] float[] interleaved,
                                                      long frames, double atBeat, string? name);
    [LibraryImport(Lib, EntryPoint = "nota_track_unfreeze")]
    internal static partial void TrackUnfreeze(IntPtr engine, int trackId);
    [LibraryImport(Lib, EntryPoint = "nota_track_is_frozen")]
    internal static partial int TrackIsFrozen(IntPtr engine, int trackId);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_get_state")]
    internal static partial int TrackFreezeGetState(IntPtr engine, int trackId, [Out] byte[]? outBytes, int cap);
    [LibraryImport(Lib, EntryPoint = "nota_track_freeze_set_state")]
    internal static partial void TrackFreezeSetState(IntPtr engine, int trackId, [In] byte[] data, int size);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_peaks")]
    internal static partial int ClipGetPeaks(IntPtr engine, int trackId, int clipIndex,
                                             [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_source_peaks")]
    internal static partial int ClipGetSourcePeaks(IntPtr engine, int trackId, int clipIndex,
                                                   [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_warp_full_peaks")]
    internal static partial int ClipGetWarpFullPeaks(IntPtr engine, int trackId, int clipIndex,
                                                     [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_warp_peaks_range")]
    internal static partial int ClipGetWarpPeaksRange(IntPtr engine, int trackId, int clipIndex, double beat0, double beat1,
                                                      [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_source_peaks_range")]
    internal static partial int ClipGetSourcePeaksRange(IntPtr engine, int trackId, int clipIndex, double frame0, double frame1,
                                                        [Out] float[] outMinMax, int maxPoints);

    internal const int ClipLevelsPlayed = 0, ClipLevelsSource = 1, ClipLevelsWarpFull = 2,
                       ClipLevelsWarpRange = 3, ClipLevelsSourceRange = 4, ClipLevelsOverview = 0x100;   // NOTA_CLIP_LEVELS_*

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_levels")]
    internal static partial int ClipGetLevels(IntPtr engine, int trackId, int clipIndex, int view, double a, double b,
                                              [Out] float[] outMinMax, [Out] float[]? outRms, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_instrument_track")]
    internal static partial int AddInstrumentTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_physical_synth_track")]
    internal static partial int AddPhysicalSynthTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_wavetable_synth_track")]
    internal static partial int AddWavetableSynthTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_volt_synth_track")]
    internal static partial int AddVoltSynthTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_bass_synth_track")]
    internal static partial int AddBassSynthTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_pendulum_synth_track")]
    internal static partial int AddPendulumSynthTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_operator_synth_track")]
    internal static partial int AddOperatorSynthTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_grain_synth_track")]
    internal static partial int AddGrainSynthTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_flux_synth_track")]
    internal static partial int AddFluxSynthTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_rhythm_track")]
    internal static partial int AddRhythmTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_monolith_track")]
    internal static partial int AddMonolithTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_pentad_track")]
    internal static partial int AddPentadTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_consort_track")]
    internal static partial int AddConsortTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_keys_track")]
    internal static partial int AddKeysTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_mosaic_track")]
    internal static partial int AddMosaicTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_twin_track")]
    internal static partial int AddTwinTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_mosaic_set_program", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MosaicSetProgram(IntPtr engine, int trackId, string text, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_track_mosaic_program")]
    internal static unsafe partial int MosaicProgram(IntPtr engine, int trackId, byte* output, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_mosaic_status")]
    internal static partial int MosaicStatus(IntPtr engine, int trackId, out NotaMosaicStatus status);

    [LibraryImport(Lib, EntryPoint = "nota_track_mosaic_zone_sample_id")]
    internal static partial long MosaicZoneSampleId(IntPtr engine, int trackId, int zone);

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
    internal static partial int AuroraSetTable(IntPtr engine, int trackId, int osc, IntPtr table, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_clear_table")]
    internal static partial int AuroraClearTable(IntPtr engine, int trackId, int osc);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_set_source")]
    internal static partial int AuroraSetSource(IntPtr engine, int trackId, int osc, int useCustom, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_set_missing", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuroraSetMissing(IntPtr engine, int trackId, int osc, string name);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_table_info")]
    internal static partial int AuroraTrackTableInfo(IntPtr engine, int trackId, int osc, out NotaAuroraTableInfoRaw info);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_table_read")]
    internal static unsafe partial long AuroraTableRead(IntPtr engine, int trackId, int osc, float* output, long cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_table_preview")]
    internal static unsafe partial int AuroraTablePreview(IntPtr engine, int trackId, int osc, int repFrames, int gridFrames, int points, float* output, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_aurora_state")]
    internal static unsafe partial int AuroraState(IntPtr engine, int trackId, int includeTables, byte* output, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_action")]
    internal static partial void InstrumentAction(IntPtr engine, int trackId, int id, int iarg, float farg);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_set_state_undoable")]
    internal static partial int InstrumentSetStateUndoable(IntPtr engine, int trackId, byte[] data, int size);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_grain_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetTrackGrainSample(IntPtr engine, int trackId, string path, int rootNote);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_grain_root")]
    internal static partial int SetTrackGrainRoot(IntPtr engine, int trackId, int rootNote);

    [LibraryImport(Lib, EntryPoint = "nota_track_grain_info")]
    internal static partial int TrackGrainInfo(IntPtr engine, int trackId, out NotaSamplerInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_track_rhythm_set_voice_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RhythmSetVoiceSample(IntPtr engine, int trackId, int voice, string path);

    [LibraryImport(Lib, EntryPoint = "nota_track_rhythm_voice_info")]
    internal static partial int RhythmVoiceInfo(IntPtr engine, int trackId, int voice, out NotaSamplerInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_track_rhythm_voice_source")]
    internal static partial int RhythmVoiceSource(IntPtr engine, int trackId, int voice);

    // Nota Rhythm per-voice insert chains + kit label.
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_count")]
    internal static partial int RhythmVoiceDeviceCount(IntPtr engine, int trackId, int voice);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_add_voice_device")]
    internal static partial int RhythmAddVoiceDevice(IntPtr engine, int trackId, int voice, int kind);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_remove_voice_device")]
    internal static partial int RhythmRemoveVoiceDevice(IntPtr engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_move_voice_device")]
    internal static partial int RhythmMoveVoiceDevice(IntPtr engine, int trackId, int voice, int from, int to);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_name")]
    internal static partial IntPtr RhythmVoiceDeviceName(IntPtr engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_builtin_kind")]
    internal static partial int RhythmVoiceDeviceBuiltinKind(IntPtr engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_count")]
    internal static partial int RhythmVoiceDeviceParamCount(IntPtr engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_name")]
    internal static partial IntPtr RhythmVoiceDeviceParamName(IntPtr engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_min")]
    internal static partial float RhythmVoiceDeviceParamMin(IntPtr engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_max")]
    internal static partial float RhythmVoiceDeviceParamMax(IntPtr engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_get")]
    internal static partial float RhythmVoiceDeviceParamGet(IntPtr engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_param_set")]
    internal static partial void RhythmVoiceDeviceParamSet(IntPtr engine, int trackId, int voice, int dev, int param, float value);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_bypassed")]
    internal static partial int RhythmVoiceDeviceBypassed(IntPtr engine, int trackId, int voice, int dev);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_gain_reduction")]
    internal static partial float RhythmVoiceDeviceGainReduction(IntPtr engine, int trackId, int voice, int dev);
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_scope")]
    internal static partial int RhythmVoiceDeviceScope(IntPtr engine, int trackId, int voice, int dev, [Out] float[] outSamples, int maxSamples);
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_layer_wave")]
    internal static partial int RhythmVoiceDeviceLayerWave(IntPtr engine, int trackId, int voice, int dev, int layer, [Out] float[] outSamples, int maxSamples);
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_text")]
    internal static partial int RhythmVoiceDeviceText(IntPtr engine, int trackId, int voice, int dev, int id, [Out] byte[]? outBytes, int cap);
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_voice_device_action")]
    internal static partial void RhythmVoiceDeviceAction(IntPtr engine, int trackId, int voice, int dev, int id, int iarg, float farg);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_voice_device_bypassed")]
    internal static partial void RhythmSetVoiceDeviceBypassed(IntPtr engine, int trackId, int voice, int dev, int bypassed);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_kit_name")]
    internal static partial IntPtr RhythmKitName(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_kit_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RhythmSetKitName(IntPtr engine, int trackId, string name);

    // Nota Rhythm macros: names + mappings (the values are the macro1..8 plugin params).
    [LibraryImport(Lib, EntryPoint = "nota_rhythm_macro_name")]
    internal static partial IntPtr RhythmMacroName(IntPtr engine, int trackId, int macro);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_macro_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RhythmSetMacroName(IntPtr engine, int trackId, int macro, string name);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_add_macro_mapping")]
    internal static partial int RhythmAddMacroMapping(IntPtr engine, int trackId, int macro, int voice, int device, int param, float lo, float hi);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_macro_mapping_count")]
    internal static partial int RhythmMacroMappingCount(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_macro_mapping_info")]
    internal static partial int RhythmMacroMappingInfo(IntPtr engine, int trackId, int index, out int macro, out int voice,
        out int device, out int param, out float lo, out float hi, out int curve);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_remove_macro_mapping")]
    internal static partial int RhythmRemoveMacroMapping(IntPtr engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_macro_mapping_range")]
    internal static partial int RhythmSetMacroMappingRange(IntPtr engine, int trackId, int index, float lo, float hi);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_set_macro_mapping_curve")]
    internal static partial int RhythmSetMacroMappingCurve(IntPtr engine, int trackId, int index, int curve);

    [LibraryImport(Lib, EntryPoint = "nota_rhythm_clear_macros")]
    internal static partial void RhythmClearMacros(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_grain_play_positions")]
    internal static partial int TrackGrainPlayPositions(IntPtr engine, int trackId, [Out] float[] outPos, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_track_active_voices")]
    internal static partial int TrackActiveVoices(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_held_notes")]
    internal static partial int TrackHeldNotes(IntPtr engine, int trackId, [Out] int[] outNotes, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_engine_live_held_notes")]
    internal static partial int LiveHeldNotes(IntPtr engine, [Out] int[] outNotes, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_scope")]
    internal static partial int TrackInstrumentScope(IntPtr engine, int trackId, [Out] float[] outv, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_output")]
    internal static partial int TrackInstrumentOutput(IntPtr engine, int trackId, [Out] float[] outv, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_sampler_track", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddSamplerTrack(IntPtr engine, string path, int rootNote, int loop);

    [LibraryImport(Lib, EntryPoint = "nota_engine_add_sampler_instrument_track")]
    internal static partial int AddSamplerInstrumentTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_sampler_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetTrackSamplerSample(IntPtr engine, int trackId, string path, int rootNote);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_sampler_root")]
    internal static partial int SetTrackSamplerRoot(IntPtr engine, int trackId, int rootNote);

    [LibraryImport(Lib, EntryPoint = "nota_track_sampler_play_position")]
    internal static partial float SamplerPlayPosition(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_midi_clip")]
    internal static partial int AddMidiClip(IntPtr engine, int trackId, double startBeat, double lengthBeats);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_notes")]
    internal static partial NotaResult ClipSetNotes(IntPtr engine, int trackId, int clipIndex,
                                                    [In] NotaNote[] notes, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_set_notes_live")]
    internal static partial NotaResult ClipSetNotesLive(IntPtr engine, int trackId, int clipIndex,
                                                        [In] NotaNote[] notes, int count);

    [LibraryImport(Lib, EntryPoint = "nota_clip_get_notes")]
    internal static partial int ClipGetNotes(IntPtr engine, int trackId, int clipIndex,
                                             [Out] NotaNote[] outNotes, int maxNotes);

    [LibraryImport(Lib, EntryPoint = "nota_note_expr_create")]
    internal static partial int NoteExprCreate(IntPtr engine, [In] NotaExprPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_note_expr_points")]
    internal static partial int NoteExprPoints(IntPtr engine, int exprId, [Out] NotaExprPoint[]? outPoints, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_clip_note_count")]
    internal static partial int ClipNoteCount(IntPtr engine, int trackId, int clipIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_armed")]
    internal static partial NotaResult SetTrackArmed(IntPtr engine, int trackId, int armed);

    [LibraryImport(Lib, EntryPoint = "nota_track_get_audio_clip_info")]
    internal static partial int GetAudioClipInfo(IntPtr engine, int trackId, int clipIndex, out NotaAudioClipInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_audio_clip_ex", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddAudioClipEx(IntPtr engine, int trackId, string path, double startBeat,
                                               double sourceOffsetFrames, long lengthFrames, float gain);

    [LibraryImport(Lib, EntryPoint = "nota_sample_get_info")]
    internal static partial int SampleGetInfo(IntPtr engine, long sampleId, out NotaSampleInfo info);

    [LibraryImport(Lib, EntryPoint = "nota_sample_read")]
    internal static partial long SampleRead(IntPtr engine, long sampleId, [Out] float[]? outBuffer, long cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_sampler_info")]
    internal static partial int TrackSamplerInfo(IntPtr engine, int trackId, out NotaSamplerInfo info);


    // --- MIDI input list (specs/115) ---
    [LibraryImport(Lib, EntryPoint = "nota_track_set_midi_inputs", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult TrackSetMidiInputs(IntPtr engine, int trackId, int all, ushort allChannels,
        string[] uids, string[] names, ushort[] masks, int count);

    [LibraryImport(Lib, EntryPoint = "nota_track_midi_input_count")]
    internal static partial int TrackMidiInputCount(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_midi_input_all_channels")]
    internal static partial ushort TrackMidiInputAllChannels(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_midi_input_at")]
    internal static partial int TrackMidiInputAt(IntPtr engine, int trackId, int index, int field, [Out] byte[]? buf, int cap, out ushort mask);

    // --- External MIDI (specs/115) ---
    [LibraryImport(Lib, EntryPoint = "nota_engine_add_external_midi_track")]
    internal static partial int AddExternalMidiTrack(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_external_midi_set", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult ExternalMidiSet(IntPtr engine, int trackId, string outputUid, string outputName,
        string roleId, int channel);

    [LibraryImport(Lib, EntryPoint = "nota_external_midi_text")]
    internal static partial int ExternalMidiText(IntPtr engine, int trackId, int field, [Out] byte[]? buf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_external_midi_channel")]
    internal static partial int ExternalMidiChannel(IntPtr engine, int trackId);


    [LibraryImport(Lib, EntryPoint = "nota_external_midi_status")]
    internal static partial int ExternalMidiStatus(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_external_midi_dropped")]
    internal static partial uint ExternalMidiDropped(IntPtr engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_midi_roles_set", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult MidiRolesSet(IntPtr engine, string[] ids, string[] names, string[] uids, string[] outNames, int count);

    [LibraryImport(Lib, EntryPoint = "nota_midi_role_count")]
    internal static partial int MidiRoleCount(IntPtr engine);

    [LibraryImport(Lib, EntryPoint = "nota_midi_role_text")]
    internal static partial int MidiRoleText(IntPtr engine, int index, int field, [Out] byte[]? buf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_midi_role_rebind", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult MidiRoleRebind(IntPtr engine, string roleId, string uid, string name);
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
