// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_track_graph_revision")]
    internal static partial ulong GraphRevision(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_insertion_begin")]
    internal static partial EngineResult BeginInsertion(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_insertion_commit")]
    internal static partial EngineResult CommitInsertion(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_insertion_abort")]
    internal static partial EngineResult AbortInsertion(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_audio_track")]
    internal static partial int AddAudioTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_empty_instrument_track")]
    internal static partial int AddEmptyInstrumentTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_instrument_track")]
    internal static partial int AddInstrumentTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_track_count")]
    internal static partial int TrackCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_get_track_info")]
    internal static partial int GetTrackInfo(EngineHandle engine, int index, out NativeTrackInfo info);

    [LibraryImport(Library, EntryPoint = "nota_track_set_pan")]
    internal static partial EngineResult SetTrackPan(EngineHandle engine, int trackId, float pan);

    [LibraryImport(Library, EntryPoint = "nota_track_add_audio_clip", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddAudioClip(EngineHandle engine, int trackId, string path, double startBeat);

    [LibraryImport(Library, EntryPoint = "nota_track_add_midi_clip")]
    internal static partial int AddMidiClip(EngineHandle engine, int trackId, double startBeat, double lengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_notes")]
    internal static unsafe partial EngineResult SetClipNotes(EngineHandle engine, int trackId, int clipIndex,
        NativeMidiNote* notes, int count);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_notes_live")]
    internal static unsafe partial EngineResult SetClipNotesLive(EngineHandle engine, int trackId, int clipIndex,
        NativeMidiNote* notes, int count);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_notes")]
    internal static unsafe partial int GetClipNotes(EngineHandle engine, int trackId, int clipIndex,
        NativeMidiNote* notes, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_clip_note_count")]
    internal static partial int ClipNoteCount(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_set_volume")]
    internal static partial EngineResult SetTrackVolume(EngineHandle engine, int trackId, float volume);

    [LibraryImport(Library, EntryPoint = "nota_track_set_mute")]
    internal static partial EngineResult SetTrackMute(EngineHandle engine, int trackId, int mute);

    [LibraryImport(Library, EntryPoint = "nota_track_set_cue")]
    internal static partial EngineResult SetTrackCue(EngineHandle engine, int trackId, int on);

    [LibraryImport(Library, EntryPoint = "nota_track_get_cue")]
    internal static partial int GetTrackCue(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_set_solo")]
    internal static partial EngineResult SetTrackSolo(EngineHandle engine, int trackId, int solo);

    [LibraryImport(Library, EntryPoint = "nota_track_set_solo_safe")]
    internal static partial EngineResult SetTrackSoloSafe(EngineHandle engine, int trackId, int on);

    [LibraryImport(Library, EntryPoint = "nota_track_get_solo_safe")]
    internal static partial int GetTrackSoloSafe(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_read_track_mix")]
    internal static partial int ReadTrackMix(EngineHandle engine, [Out] TrackMixState[] states, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_track_set_mute_before_solo")]
    internal static partial EngineResult SetTrackMuteBeforeSolo(EngineHandle engine, int trackId, int on);

    [LibraryImport(Library, EntryPoint = "nota_track_get_mute_before_solo")]
    internal static partial int GetTrackMuteBeforeSolo(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_duplicate_track")]
    internal static partial int DuplicateTrack(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_track_like")]
    internal static partial int AddTrackLike(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_remove_track")]
    internal static partial EngineResult RemoveTrack(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_move_track")]
    internal static partial EngineResult MoveTrack(EngineHandle engine, int trackId, int toIndex);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_group_track")]
    internal static partial int AddGroupTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_create_group")]
    internal static partial int CreateGroup(EngineHandle engine, [In] int[] trackIds, int n);

    [LibraryImport(Library, EntryPoint = "nota_engine_ungroup")]
    internal static partial EngineResult Ungroup(EngineHandle engine, int groupId);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_track_group")]
    internal static partial EngineResult SetTrackGroup(EngineHandle engine, int trackId, int groupId);

    [LibraryImport(Library, EntryPoint = "nota_engine_duplicate_tracks")]
    internal static partial int DuplicateTracks(EngineHandle engine, [In] int[] trackIds, int n, [Out] int[] outIds, int cap);

    [LibraryImport(Library, EntryPoint = "nota_engine_remove_tracks")]
    internal static partial EngineResult RemoveTracks(EngineHandle engine, [In] int[] trackIds, int n);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_return_track")]
    internal static partial int AddReturnTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_set_send")]
    internal static partial EngineResult SetTrackSend(EngineHandle engine, int trackId, int bus, float level);

    [LibraryImport(Library, EntryPoint = "nota_track_get_send")]
    internal static partial float GetTrackSend(EngineHandle engine, int trackId, int bus);

    [LibraryImport(Library, EntryPoint = "nota_engine_return_track_count")]
    internal static partial int ReturnTrackCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_return_index")]
    internal static partial int TrackReturnIndex(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_set_armed")]
    internal static partial EngineResult SetTrackArmed(EngineHandle engine, int trackId, int armed);

    [LibraryImport(Library, EntryPoint = "nota_track_set_send_connections")]
    internal static partial EngineResult SetTrackSendConnections(EngineHandle engine, int track, [In] int[] returnTracks, [In] float[] levels, int count);

    [LibraryImport(Library, EntryPoint = "nota_track_main_output")]
    internal static partial int TrackMainOutput(EngineHandle engine, int track);

    [LibraryImport(Library, EntryPoint = "nota_track_set_midi_sources")]
    internal static partial EngineResult SetTrackMidiSources(EngineHandle engine, int track, [In] int[] sources, int count);

    [LibraryImport(Library, EntryPoint = "nota_track_midi_source_count")]
    internal static partial int TrackMidiSourceCount(EngineHandle engine, int track);

    [LibraryImport(Library, EntryPoint = "nota_track_midi_source_at")]
    internal static partial int TrackMidiSourceAt(EngineHandle engine, int track, int index);

    [LibraryImport(Library, EntryPoint = "nota_routing_request_key_activity")]
    internal static partial void RequestRoutingKeyActivity(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_routing_output_activity")]
    internal static partial void RoutingOutputActivity(EngineHandle engine, int track, int rack, int chain, int kind,
        int slot, ulong identity, out float peak, out ulong midi);

    [LibraryImport(Library, EntryPoint = "nota_routing_key_activity")]
    internal static partial void RoutingKeyActivity(EngineHandle engine, int track, int rack, int chain, int kind,
        int slot, ulong identity, out float peak, out ulong midi);

    [LibraryImport(Library, EntryPoint = "nota_routing_sidechain_kind")]
    internal static partial int RoutingSidechainKind(EngineHandle engine, int track, int rack, int chain, int kind, int slot);

    [LibraryImport(Library, EntryPoint = "nota_routing_set_sidechain")]
    internal static partial int SetRoutingSidechain(EngineHandle engine, int track, int rack, int chain, int kind, int slot,
        int source, int part, int pre, float gain, float mix);

    [LibraryImport(Library, EntryPoint = "nota_routing_sidechain")]
    internal static partial int RoutingSidechain(EngineHandle engine, int track, int rack, int chain, int kind, int slot,
        out int source, out int part, out int pre, out float gain, out float mix);

    [LibraryImport(Library, EntryPoint = "nota_routing_midi_output_serial")]
    internal static partial ulong RoutingMidiOutputSerial(EngineHandle engine, int track, ulong identity);

    [LibraryImport(Library, EntryPoint = "nota_routing_object_id")]
    internal static partial ulong RoutingObjectId(EngineHandle engine, int track, int rack, int chain, int kind, int slot);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_defer_warp_build")]
    internal static partial void SetDeferWarpBuild(EngineHandle engine, int defer);

    [LibraryImport(Library, EntryPoint = "nota_engine_warp_build_step")]
    internal static partial long WarpBuildStep(EngineHandle engine, int maxFrames);

    [LibraryImport(Library, EntryPoint = "nota_engine_warp_build_remaining")]
    internal static partial long WarpBuildRemaining(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_warp_build_poll")]
    internal static partial long WarpBuildPoll(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_ctl_list")]
    internal static partial int SessionCtlList(EngineHandle engine, int trackId, int scene, [Out] int[]? outCtls, int cap);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_split_fades")]
    internal static partial void EngineSetSplitFades(EngineHandle engine, int on);

    [LibraryImport(Library, EntryPoint = "nota_engine_split_fades")]
    internal static partial int EngineSplitFades(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_session_slots_to_arrangement")]
    internal static partial int SessionSlotsToArrangement(EngineHandle engine, [In] int[] trackIds, [In] int[] scenes, int count, double atBeat, int destTrackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_automation_lock")]
    internal static partial void SetAutomationLock(EngineHandle engine, int locked);

    [LibraryImport(Library, EntryPoint = "nota_engine_automation_lock")]
    internal static partial int AutomationLock(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_last_move_kept_device_automation")]
    internal static partial int LastMoveKeptDeviceAutomation(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_set_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult TrackSetName(EngineHandle engine, int trackId, string name);

    [LibraryImport(Library, EntryPoint = "nota_track_get_name")]
    internal static partial int TrackGetName(EngineHandle engine, int trackId, [Out] byte[] outBuf, int cap);

    [LibraryImport(Library, EntryPoint = "nota_track_set_color")]
    internal static partial EngineResult TrackSetColor(EngineHandle engine, int trackId, int colorIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_get_color")]
    internal static partial int TrackGetColor(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_set_piano_fold")]
    internal static partial EngineResult TrackSetPianoFold(EngineHandle engine, int trackId, int on);

    [LibraryImport(Library, EntryPoint = "nota_track_get_piano_fold")]
    internal static partial int TrackGetPianoFold(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_set_edit_link")]
    internal static partial EngineResult TrackSetEditLink(EngineHandle engine, int trackId, int on);

    [LibraryImport(Library, EntryPoint = "nota_track_get_edit_link")]
    internal static partial int TrackGetEditLink(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_tracks_active")]
    internal static partial EngineResult SetTracksActive(EngineHandle engine, [In] int[] trackIds, int n, int on);

    [LibraryImport(Library, EntryPoint = "nota_track_get_active")]
    internal static partial int TrackGetActive(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_is_off")]
    internal static partial int TrackIsOff(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_loading_plugins")]
    internal static partial int TrackLoadingPlugins(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_copy")]
    internal static partial EngineResult TrackCopy(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_paste")]
    internal static partial int TrackPaste(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_copy_many")]
    internal static partial EngineResult TrackCopyMany(EngineHandle engine, [In] int[] trackIds, int n);

    [LibraryImport(Library, EntryPoint = "nota_track_paste_after")]
    internal static partial int TrackPasteAfter(EngineHandle engine, int afterTrackId, [Out] int[] outIds, int cap);

    [LibraryImport(Library, EntryPoint = "nota_track_has_clipboard")]
    internal static partial int TrackHasClipboard(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_set_record_input")]
    internal static partial EngineResult TrackSetRecordInput(EngineHandle engine, int trackId, int source);

    [LibraryImport(Library, EntryPoint = "nota_track_get_record_input")]
    internal static partial int TrackGetRecordInput(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_set_input_channels")]
    internal static partial EngineResult TrackSetInputChannels(EngineHandle engine, int trackId, int channels);

    [LibraryImport(Library, EntryPoint = "nota_track_get_input_channels")]
    internal static partial int TrackGetInputChannels(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_set_input")]
    internal static partial EngineResult TrackSetInput(EngineHandle engine, int trackId, int first, int width);

    [LibraryImport(Library, EntryPoint = "nota_track_get_input")]
    internal static partial int TrackGetInput(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_input_available")]
    internal static partial int TrackInputAvailable(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_audio_input_channel_count")]
    internal static partial int AudioInputChannelCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_audio_input_channel_name")]
    internal static partial int AudioInputChannelName(EngineHandle engine, int index, [Out] byte[] outBuf, int cap);

    // --- output routing (specs/089) ---
    [LibraryImport(Library, EntryPoint = "nota_audio_output_channel_count")]
    internal static partial int AudioOutputChannelCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_audio_output_channel_name")]
    internal static partial int AudioOutputChannelName(EngineHandle engine, int index, [Out] byte[] outBuf, int cap);

    [LibraryImport(Library, EntryPoint = "nota_audio_set_output_routing")]
    internal static partial EngineResult AudioSetOutputRouting(EngineHandle engine, int mainFirst, int mainWidth, int cueFirst, int cueWidth);

    [LibraryImport(Library, EntryPoint = "nota_audio_output_routing_state")]
    internal static partial int AudioOutputRoutingState(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_test_output_device")]
    internal static partial void EngineSetTestOutputDevice(EngineHandle engine, int channels);

    [LibraryImport(Library, EntryPoint = "nota_audio_scatter_test")]
    internal static partial int AudioScatterTest(EngineHandle engine, float[] mainIn, float[]? cueIn, [Out] float[] deviceOut, int deviceChannels, int frames);

    [LibraryImport(Library, EntryPoint = "nota_track_set_midi_input_uid", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult TrackSetMidiInputUid(EngineHandle engine, int trackId, string? uid, int channel);

    [LibraryImport(Library, EntryPoint = "nota_track_get_midi_input_uid")]
    internal static partial int TrackGetMidiInputUid(EngineHandle engine, int trackId, [Out] byte[] outBuf, int cap);

    [LibraryImport(Library, EntryPoint = "nota_track_set_midi_input")]
    internal static partial EngineResult TrackSetMidiInput(EngineHandle engine, int trackId, int source, int channel);

    [LibraryImport(Library, EntryPoint = "nota_track_get_midi_input")]
    internal static partial int TrackGetMidiInput(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_midi_source_of_uid", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MidiSourceOfUid(EngineHandle engine, string uid);

    [LibraryImport(Library, EntryPoint = "nota_engine_push_midi_for_test")]
    internal static partial void EnginePushMidiForTest(EngineHandle engine, int source, int status, int channel, int d1, int d2);

    [LibraryImport(Library, EntryPoint = "nota_audio_input_set_disabled")]
    internal static partial void AudioInputSetDisabled(EngineHandle engine, int[] channels, int count);

    [LibraryImport(Library, EntryPoint = "nota_audio_input_probe")]
    internal static partial int AudioInputProbe(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_feed_input_test")]
    internal static partial void EngineFeedInputTest(EngineHandle engine, float[] interleaved, int frames, int channels);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_test_input_device")]
    internal static partial void EngineSetTestInputDevice(EngineHandle engine, int channels);

    [LibraryImport(Library, EntryPoint = "nota_take_record_test_n")]
    internal static partial int TakeRecordTestN(EngineHandle engine, int trackId, float[] interleaved, int channels, int frames, double startBeat);

    [LibraryImport(Library, EntryPoint = "nota_track_set_monitor")]
    internal static partial EngineResult TrackSetMonitor(EngineHandle engine, int trackId, int on);

    [LibraryImport(Library, EntryPoint = "nota_track_get_monitor")]
    internal static partial int TrackGetMonitor(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_push_monitor_frames")]
    internal static partial void EnginePushMonitorFrames(EngineHandle engine, float[] interleavedStereo, int frames);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_monitor_input_test")]
    internal static partial void EngineSetMonitorInputTest(EngineHandle engine, double sampleRate, int blockFrames);

    [LibraryImport(Library, EntryPoint = "nota_track_set_midi_source")]
    internal static partial EngineResult TrackSetMidiSource(EngineHandle engine, int trackId, int sourceTrackId);

    [LibraryImport(Library, EntryPoint = "nota_track_get_midi_source")]
    internal static partial int TrackGetMidiSource(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_set_midi_offset_ms")]
    internal static partial EngineResult TrackSetMidiOffsetMs(EngineHandle engine, int trackId, double ms);

    [LibraryImport(Library, EntryPoint = "nota_track_get_midi_offset_ms")]
    internal static partial double TrackGetMidiOffsetMs(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_clear_articulation_map")]
    internal static partial EngineResult TrackClearArticulationMap(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_get_articulation_map_json")]
    internal static partial int TrackGetArticulationMapJson(EngineHandle engine, int trackId, byte[]? output, int maxLen);

    // --- freeze (M7) ---
    [LibraryImport(Library, EntryPoint = "nota_track_freeze_begin")]
    internal static partial long TrackFreezeBegin(EngineHandle engine, int trackId, double lengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_track_freeze_end")]
    internal static partial void TrackFreezeEnd(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_freeze_cancel")]
    internal static partial void TrackFreezeCancel(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_bounce_begin")]
    internal static partial long TrackBounceBegin(EngineHandle engine, int trackId, double lengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_track_bounce_range_begin")]
    internal static partial long TrackBounceRangeBegin(EngineHandle engine, int trackId, double startBeat, double endBeat);

    [LibraryImport(Library, EntryPoint = "nota_track_freeze_take")]
    internal static partial long TrackFreezeTake(EngineHandle engine, [Out] float[] outFrames, long capFrames);

    [LibraryImport(Library, EntryPoint = "nota_track_paste_audio_frames", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TrackPasteAudioFrames(EngineHandle engine, int trackId, [In] float[] interleaved,
                                                      long frames, double atBeat, string? name);

    [LibraryImport(Library, EntryPoint = "nota_track_unfreeze")]
    internal static partial void TrackUnfreeze(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_is_frozen")]
    internal static partial int TrackIsFrozen(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_freeze_get_state")]
    internal static partial int TrackFreezeGetState(EngineHandle engine, int trackId, [Out] byte[]? outBytes, int cap);

    [LibraryImport(Library, EntryPoint = "nota_track_freeze_set_state")]
    internal static partial void TrackFreezeSetState(EngineHandle engine, int trackId, [In] byte[] data, int size);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_physical_synth_track")]
    internal static partial int AddPhysicalSynthTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_wavetable_synth_track")]
    internal static partial int AddWavetableSynthTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_volt_synth_track")]
    internal static partial int AddVoltSynthTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_bass_synth_track")]
    internal static partial int AddBassSynthTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_pendulum_synth_track")]
    internal static partial int AddPendulumSynthTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_operator_synth_track")]
    internal static partial int AddOperatorSynthTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_grain_synth_track")]
    internal static partial int AddGrainSynthTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_flux_synth_track")]
    internal static partial int AddFluxSynthTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_rhythm_track")]
    internal static partial int AddRhythmTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_monolith_track")]
    internal static partial int AddMonolithTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_pentad_track")]
    internal static partial int AddPentadTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_consort_track")]
    internal static partial int AddConsortTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_keys_track")]
    internal static partial int AddKeysTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_mosaic_track")]
    internal static partial int AddMosaicTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_twin_track")]
    internal static partial int AddTwinTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_custom_instrument_track")]
    internal static partial int AddCustomInstrumentTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_path_root_set", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void PathRootSet(string name, string path);

    [LibraryImport(Library, EntryPoint = "nota_file_decode_mono", StringMarshalling = StringMarshalling.Utf8)]
    internal static unsafe partial long FileDecodeMono(string path, double maxSeconds, float* output, long cap, out double sampleRate);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_action")]
    internal static partial void InstrumentAction(EngineHandle engine, int trackId, int id, int iarg, float farg);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_set_state_undoable")]
    internal static partial int InstrumentSetStateUndoable(EngineHandle engine, int trackId, byte[] data, int size);

    [LibraryImport(Library, EntryPoint = "nota_track_set_grain_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetTrackGrainSample(EngineHandle engine, int trackId, string path, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_track_set_grain_root")]
    internal static partial int SetTrackGrainRoot(EngineHandle engine, int trackId, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_track_rhythm_set_voice_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RhythmSetVoiceSample(EngineHandle engine, int trackId, int voice, string path);

    [LibraryImport(Library, EntryPoint = "nota_track_rhythm_voice_source")]
    internal static partial int RhythmVoiceSource(EngineHandle engine, int trackId, int voice);

    [LibraryImport(Library, EntryPoint = "nota_track_grain_play_positions")]
    internal static partial int TrackGrainPlayPositions(EngineHandle engine, int trackId, [Out] float[] outPos, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_track_active_voices")]
    internal static partial int TrackActiveVoices(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_held_notes")]
    internal static partial int TrackHeldNotes(EngineHandle engine, int trackId, [Out] int[] outNotes, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_track_sounding_notes")]
    internal static unsafe partial int TrackSoundingNotes(EngineHandle engine, int trackId, ulong* outBits);

    [LibraryImport(Library, EntryPoint = "nota_engine_live_held_notes")]
    internal static partial int LiveHeldNotes(EngineHandle engine, [Out] int[] outNotes, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_scope")]
    internal static partial int TrackInstrumentScope(EngineHandle engine, int trackId, [Out] float[] outv, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_output")]
    internal static partial int TrackInstrumentOutput(EngineHandle engine, int trackId, [Out] float[] outv, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_sampler_track", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddSamplerTrack(EngineHandle engine, string path, int rootNote, int loop);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_sampler_instrument_track")]
    internal static partial int AddSamplerInstrumentTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_set_sampler_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetTrackSamplerSample(EngineHandle engine, int trackId, string path, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_track_set_sampler_root")]
    internal static partial int SetTrackSamplerRoot(EngineHandle engine, int trackId, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_track_add_audio_clip_ex", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddAudioClipEx(EngineHandle engine, int trackId, string path, double startBeat,
                                               double sourceOffsetFrames, long lengthFrames, float gain);

    [LibraryImport(Library, EntryPoint = "nota_sample_reader_open")]
    internal static partial SampleReaderHandle OpenSampleReader(EngineHandle engine, long sampleId);

    [LibraryImport(Library, EntryPoint = "nota_sample_reader_read")]
    internal static partial long ReadSampleBlock(SampleReaderHandle reader, [Out] float[] buffer, long capacity);

    [LibraryImport(Library, EntryPoint = "nota_sample_reader_close")]
    internal static partial void CloseSampleReader(IntPtr reader);

    [LibraryImport(Library, EntryPoint = "nota_sample_read")]
    internal static partial long SampleRead(EngineHandle engine, long sampleId, [Out] float[]? outBuffer, long cap);

    [LibraryImport(Library, EntryPoint = "nota_sample_peaks")]
    internal static partial int SamplePeaks(EngineHandle engine, long sampleId, [Out] float[] outMinMax, int maxPoints);

    // --- MIDI input list (specs/115) ---
    [LibraryImport(Library, EntryPoint = "nota_track_set_midi_inputs", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult TrackSetMidiInputs(EngineHandle engine, int trackId, int all, ushort allChannels,
        string[] uids, string[] names, ushort[] masks, int count);

    [LibraryImport(Library, EntryPoint = "nota_track_midi_input_count")]
    internal static partial int TrackMidiInputCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_midi_input_all_channels")]
    internal static partial ushort TrackMidiInputAllChannels(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_midi_input_at")]
    internal static partial int TrackMidiInputAt(EngineHandle engine, int trackId, int index, int field, [Out] byte[]? buf, int cap, out ushort mask);

    // --- External MIDI (specs/115) ---
    [LibraryImport(Library, EntryPoint = "nota_engine_add_external_midi_track")]
    internal static partial int AddExternalMidiTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_external_midi_set", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult ExternalMidiSet(EngineHandle engine, int trackId, string outputUid, string outputName,
        string roleId, int channel);

    [LibraryImport(Library, EntryPoint = "nota_external_midi_text")]
    internal static partial int ExternalMidiText(EngineHandle engine, int trackId, int field, [Out] byte[]? buf, int cap);

    [LibraryImport(Library, EntryPoint = "nota_external_midi_channel")]
    internal static partial int ExternalMidiChannel(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_external_midi_status")]
    internal static partial int ExternalMidiStatus(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_external_midi_dropped")]
    internal static partial uint ExternalMidiDropped(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_midi_roles_set", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult MidiRolesSet(EngineHandle engine, string[] ids, string[] names, string[] uids, string[] outNames, int count);

    [LibraryImport(Library, EntryPoint = "nota_midi_role_count")]
    internal static partial int MidiRoleCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_midi_role_text")]
    internal static partial int MidiRoleText(EngineHandle engine, int index, int field, [Out] byte[]? buf, int cap);

    [LibraryImport(Library, EntryPoint = "nota_midi_role_rebind", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult MidiRoleRebind(EngineHandle engine, string roleId, string uid, string name);

    [LibraryImport(Library, EntryPoint = "nota_track_set_main_output")]
    internal static partial int SetTrackMainOutput(EngineHandle engine, int track, int destination);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_retained_audio_timing")]
    internal static unsafe partial int GetRetainedAudioTiming(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        out NativeRetainedAudioTiming timing,
        NativeAutomationPoint* points,
        int cap);

    [LibraryImport(Library, EntryPoint = "nota_clip_restore_retained_audio_timing")]
    internal static unsafe partial EngineResult RestoreRetainedAudioTiming(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        in NativeRetainedAudioTiming timing,
        NativeAutomationPoint* points,
        int count);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_adsr")]
    internal static partial int ClipGetAdsr(EngineHandle engine, int trackId, int clipIndex, out NativeClipAdsr adsr);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_adsr")]
    internal static partial EngineResult ClipSetAdsr(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        in NativeClipAdsr adsr);

    [LibraryImport(Library, EntryPoint = "nota_clip_volume_env_get")]
    internal static unsafe partial int ClipVolumeEnvGet(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        NativeAutomationPoint* outPoints,
        int cap);

    [LibraryImport(Library, EntryPoint = "nota_clip_volume_env_set")]
    internal static unsafe partial EngineResult ClipVolumeEnvSet(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        NativeAutomationPoint* points,
        int count);

    [LibraryImport(Library, EntryPoint = "nota_clip_pan_env_get")]
    internal static unsafe partial int ClipPanEnvGet(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        NativeAutomationPoint* outPoints,
        int cap);

    [LibraryImport(Library, EntryPoint = "nota_clip_pan_env_set")]
    internal static unsafe partial EngineResult ClipPanEnvSet(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        NativeAutomationPoint* points,
        int count);

    [LibraryImport(Library, EntryPoint = "nota_midi_clip_env_get")]
    internal static unsafe partial int MidiClipEnvGet(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        int kind,
        NativeAutomationPoint* outPoints,
        int cap);

    [LibraryImport(Library, EntryPoint = "nota_midi_clip_env_set")]
    internal static unsafe partial EngineResult MidiClipEnvSet(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        int kind,
        NativeAutomationPoint* points,
        int count);

    [LibraryImport(Library, EntryPoint = "nota_midi_clip_ctl_get")]
    internal static unsafe partial int MidiClipCtlGet(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        int ctl,
        NativeAutomationPoint* outPoints,
        int cap);

    [LibraryImport(Library, EntryPoint = "nota_midi_clip_ctl_set")]
    internal static unsafe partial EngineResult MidiClipCtlSet(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        int ctl,
        NativeAutomationPoint* points,
        int count);

    [LibraryImport(Library, EntryPoint = "nota_session_ctl_get")]
    internal static unsafe partial int SessionCtlGet(
        EngineHandle engine,
        int trackId,
        int scene,
        int ctl,
        NativeAutomationPoint* outPoints,
        int cap);

    [LibraryImport(Library, EntryPoint = "nota_session_ctl_set")]
    internal static unsafe partial EngineResult SessionCtlSet(
        EngineHandle engine,
        int trackId,
        int scene,
        int ctl,
        NativeAutomationPoint* points,
        int count);

    // --- articulation maps (specs/085) ---
    [LibraryImport(Library, EntryPoint = "nota_track_set_articulation_map")]
    internal static unsafe partial EngineResult TrackSetArticulationMap(
        EngineHandle engine,
        int trackId,
        int defaultId,
        NativeArticulationEntry* entries,
        int entryCount,
        NativeArticulationAction* actions,
        int actionCount,
        byte[] mapJson,
        int mapJsonLen);

    [LibraryImport(Library, EntryPoint = "nota_track_mosaic_status")]
    internal static partial int MosaicStatus(EngineHandle engine, int trackId, out NativeMosaicStatus status);

    [LibraryImport(Library, EntryPoint = "nota_aurora_table_info")]
    internal static partial int AuroraTableInfo(AuroraTableHandle table, out NotaAuroraTableInfoRaw info);

    [LibraryImport(Library, EntryPoint = "nota_track_aurora_table_info")]
    internal static partial int AuroraTrackTableInfo(
        EngineHandle engine,
        int trackId,
        int osc,
        out NotaAuroraTableInfoRaw info);

    [LibraryImport(Library, EntryPoint = "nota_track_grain_info")]
    internal static partial int TrackGrainInfo(EngineHandle engine, int trackId, out NativeSamplerInfo info);

    [LibraryImport(Library, EntryPoint = "nota_track_rhythm_voice_info")]
    internal static partial int RhythmVoiceInfo(
        EngineHandle engine,
        int trackId,
        int voice,
        out NativeSamplerInfo info);

    [LibraryImport(Library, EntryPoint = "nota_note_expr_create")]
    internal static unsafe partial int NoteExprCreate(EngineHandle engine, NativeExprPoint* points, int count);

    [LibraryImport(Library, EntryPoint = "nota_note_expr_points")]
    internal static unsafe partial int NoteExprPoints(
        EngineHandle engine,
        int exprId,
        NativeExprPoint* outPoints,
        int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_track_get_audio_clip_info")]
    internal static partial int GetAudioClipInfo(
        EngineHandle engine,
        int trackId,
        int clipIndex,
        out NativeAudioClipInfo info);

    [LibraryImport(Library, EntryPoint = "nota_sample_get_info")]
    internal static partial int SampleGetInfo(EngineHandle engine, long sampleId, out NativeSampleInfo info);

    [LibraryImport(Library, EntryPoint = "nota_track_sampler_info")]
    internal static partial int TrackSamplerInfo(EngineHandle engine, int trackId, out NativeSamplerInfo info);
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeTrackInfo
{
    public int Id;
    public int Kind;
    public int ClipCount;
    public int Muted;
    public int Soloed;
    public int Armed;
    public float Volume;
    public float Pan;
    public int GroupId;
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct NativeMidiNote(int pitch, double startBeat, double lengthBeats, float velocity,
    int expressionId, int articulationId, int muted)
{
    public readonly int Pitch = pitch;
    public readonly double StartBeat = startBeat;
    public readonly double LengthBeats = lengthBeats;
    public readonly float Velocity = velocity;
    public readonly int ExpressionId = expressionId;
    public readonly int ArticulationId = articulationId;
    public readonly int Muted = muted;
}
