// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

/// <summary>
/// Raw P/Invoke bindings to nota.engine's C ABI (see nota_engine.h).
/// Mirrors the header exactly; do not add logic here — wrap it in
/// <see cref="NotaEngine"/> instead. Bindings are split by domain across
/// the NativeMethods.*.cs partials; this file holds the shared plumbing and
/// the engine-global slice (lifecycle, transport, master, realtime, render).
/// </summary>
internal static partial class NativeMethods
{
    // Resolves to libnota_engine.dylib on macOS (placed next to the app binary).
    private const string Lib = "nota_engine";

    internal enum NotaResult
    {
        Ok = 0,
        Unknown = 1,
        InvalidArg = 2,
        AudioDevice = 3,
        AlreadyRunning = 4,
        NotRunning = 5,
    }

    [LibraryImport(Lib, EntryPoint = "nota_engine_start")]
    internal static partial NotaResult Start(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_stop")]
    internal static partial NotaResult Stop(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_test_tone")]
    internal static partial NotaResult SetTestTone(EngineHandle engine, int enabled);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_frequency")]
    internal static partial NotaResult SetFrequency(EngineHandle engine, float hz);

    [LibraryImport(Lib, EntryPoint = "nota_engine_sample_rate")]
    internal static partial double SampleRate(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_is_running")]
    internal static partial int IsRunning(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_transport_set_time_signature")]
    internal static partial NotaResult SetTimeSignature(EngineHandle engine, int num, int denom);

    [LibraryImport(Lib, EntryPoint = "nota_transport_set_meter_markers")]
    internal static unsafe partial NotaResult SetMeterMarkers(EngineHandle engine, MeterMarker* markers, int count);

    [LibraryImport(Lib, EntryPoint = "nota_transport_meter_marker_count")]
    internal static partial int MeterMarkerCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_transport_meter_marker")]
    internal static partial NotaResult GetMeterMarker(EngineHandle engine, int index, out MeterMarker marker);

    [LibraryImport(Lib, EntryPoint = "nota_transport_set_loop")]
    internal static partial NotaResult SetLoop(EngineHandle engine, int enabled, double startBeat, double endBeat);

    [LibraryImport(Lib, EntryPoint = "nota_transport_play_count_in")]
    internal static partial NotaResult TransportPlayCountIn(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_transport_set_count_in")]
    internal static partial NotaResult SetCountIn(EngineHandle engine, int bars);

    [LibraryImport(Lib, EntryPoint = "nota_transport_count_in_beats")]
    internal static partial double CountInBeats(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_transport_set_loop_record_mode")]
    internal static partial NotaResult SetLoopRecordMode(EngineHandle engine, int mode);

    [LibraryImport(Lib, EntryPoint = "nota_transport_loop_record_mode")]
    internal static partial int LoopRecordMode(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_click_sound_prepare", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr PrepareClickSound(string path);

    [LibraryImport(Lib, EntryPoint = "nota_click_sound_destroy")]
    internal static partial void DestroyClickSound(IntPtr sound);

    [LibraryImport(Lib, EntryPoint = "nota_transport_set_click_sound")]
    internal static partial NotaResult SetClickSound(EngineHandle engine, int strong, IntPtr sound);

    [LibraryImport(Lib, EntryPoint = "nota_transport_set_metronome")]
    internal static partial NotaResult SetMetronome(EngineHandle engine, int enabled);

    [LibraryImport(Lib, EntryPoint = "nota_transport_loop_enabled")]
    internal static partial int LoopEnabled(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_transport_loop_start")]
    internal static partial double LoopStart(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_transport_loop_end")]
    internal static partial double LoopEnd(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_master_volume")]
    internal static partial NotaResult SetMasterVolume(EngineHandle engine, float volume);

    [LibraryImport(Lib, EntryPoint = "nota_engine_track_meter")]
    internal static partial int TrackMeter(EngineHandle engine, int trackId, out NotaMeter meter);

    [LibraryImport(Lib, EntryPoint = "nota_engine_read_track_meters")]
    internal static unsafe partial int ReadTrackMeters(EngineHandle engine, TrackMeterReading* outEntries, int capacity);

    [LibraryImport(Lib, EntryPoint = "nota_engine_master_meter")]
    internal static partial NotaResult MasterMeter(EngineHandle engine, out NotaMeter meter);

    // --- Cue (specs/089) ---
    [LibraryImport(Lib, EntryPoint = "nota_engine_cue_meter")]
    internal static partial NotaResult CueMeter(EngineHandle engine, out NotaMeter meter);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_cue_volume")]
    internal static partial NotaResult SetCueVolume(EngineHandle engine, float gain);

    [LibraryImport(Lib, EntryPoint = "nota_engine_cue_volume")]
    internal static partial float CueVolume(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_transport_set_click_destination")]
    internal static partial NotaResult SetClickDestination(EngineHandle engine, int dest);

    [LibraryImport(Lib, EntryPoint = "nota_transport_click_destination")]
    internal static partial int ClickDestination(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_transport_set_click_volume")]
    internal static partial NotaResult SetClickVolume(EngineHandle engine, float gain);

    [LibraryImport(Lib, EntryPoint = "nota_engine_note_on")]
    internal static partial NotaResult NoteOn(EngineHandle engine, int pitch, float velocity);

    [LibraryImport(Lib, EntryPoint = "nota_engine_note_off")]
    internal static partial NotaResult NoteOff(EngineHandle engine, int pitch);

    [LibraryImport(Lib, EntryPoint = "nota_engine_note_off_velocity")]
    internal static partial NotaResult NoteOffVelocity(EngineHandle engine, int pitch, float releaseVelocity);

    [LibraryImport(Lib, EntryPoint = "nota_track_note_off_velocity")]
    internal static partial NotaResult TrackNoteOffVelocity(EngineHandle engine, int trackId, int pitch, float releaseVelocity);

    [LibraryImport(Lib, EntryPoint = "nota_track_note_on")]
    internal static partial NotaResult TrackNoteOn(EngineHandle engine, int trackId, int pitch, float velocity);

    [LibraryImport(Lib, EntryPoint = "nota_track_note_off")]
    internal static partial NotaResult TrackNoteOff(EngineHandle engine, int trackId, int pitch);

    [LibraryImport(Lib, EntryPoint = "nota_engine_note_expression")]
    internal static partial NotaResult NoteExpression(EngineHandle engine, int pitch, int dim, float value);

    [LibraryImport(Lib, EntryPoint = "nota_track_note_expression")]
    internal static partial NotaResult TrackNoteExpression(EngineHandle engine, int trackId, int pitch, int dim, float value);

    [LibraryImport(Lib, EntryPoint = "nota_engine_controller")]
    internal static partial NotaResult Controller(EngineHandle engine, int ctl, float value);

    [LibraryImport(Lib, EntryPoint = "nota_track_controller")]
    internal static partial NotaResult TrackController(EngineHandle engine, int trackId, int ctl, float value);

    [LibraryImport(Lib, EntryPoint = "nota_track_delivered_controller")]
    internal static partial float TrackDeliveredController(EngineHandle engine, int trackId, int ctl);

    [LibraryImport(Lib, EntryPoint = "nota_engine_midi_ctl_selftest")]
    internal static partial int MidiCtlSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_audition_track")]
    internal static partial void SetAuditionTrack(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_recording")]
    internal static partial NotaResult SetRecording(EngineHandle engine, int enabled);

    [LibraryImport(Lib, EntryPoint = "nota_engine_is_recording")]
    internal static partial int IsRecording(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_retry_take")]
    internal static partial int RetryTake(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_record_start_status")]
    internal static partial int RecordStartStatus(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_session_pass_selftest")]
    internal static partial int SessionPassSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_session_pass_spans")]
    internal static partial int SessionPassSpans(EngineHandle engine, [Out] NotaPassSpan[] buf, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_engine_audio_record_track")]
    internal static partial int AudioRecordTrack(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_audio_record_start_beat")]
    internal static partial double AudioRecordStartBeat(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_audio_record_length_beats")]
    internal static partial double AudioRecordLengthBeats(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_master_track_id")]
    internal static partial int MasterTrackId(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_audio_record_peaks")]
    internal static partial int AudioRecordPeaks(EngineHandle engine, [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_engine_recording_tracks")]
    internal static partial int RecordingTracks(EngineHandle engine, [Out] int[]? outIds, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_engine_audio_record_length_beats_of")]
    internal static partial double AudioRecordLengthBeatsOf(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_audio_record_peaks_of")]
    internal static partial int AudioRecordPeaksOf(EngineHandle engine, int trackId, [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Lib, EntryPoint = "nota_engine_record_skipped")]
    internal static partial int RecordSkipped(EngineHandle engine, [Out] int[]? trackIds, [Out] int[]? reasons, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_take_record_test_armed")]
    internal static partial int TakeRecordTestArmed(EngineHandle engine, float[] interleaved, int channels, int frames, double startBeat);

    [LibraryImport(Lib, EntryPoint = "nota_take_record_test_armed_disarm")]
    internal static partial int TakeRecordTestArmedDisarm(EngineHandle engine, float[] interleaved, int channels, int frames, double startBeat, int disarmTrackId, int disarmAtFrame);

    [LibraryImport(Lib, EntryPoint = "nota_engine_input_block_test")]
    internal static partial void InputBlockTest(EngineHandle engine, float[] interleaved, int frames, int channels);

    [LibraryImport(Lib, EntryPoint = "nota_engine_record_held_notes")]
    internal static partial int RecordHeldNotes(EngineHandle engine, [Out] NotaRecordHeldNote[] outNotes, int maxN,
                                                out int trackId, out int sessionScene, out double nowBeat);

    [LibraryImport(Lib, EntryPoint = "nota_engine_poll")]
    internal static partial NotaResult Poll(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_undo")]
    internal static partial NotaResult Undo(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_redo")]
    internal static partial NotaResult Redo(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_can_undo")]
    internal static partial int CanUndo(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_can_redo")]
    internal static partial int CanRedo(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_undo_group_begin")]
    internal static partial void UndoGroupBegin(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_undo_group_end")]
    internal static partial void UndoGroupEnd(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_clear_undo_history")]
    internal static partial void ClearUndoHistory(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_pan_law")]
    internal static partial NotaResult SetPanLaw(EngineHandle engine, int law, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_engine_pan_law")]
    internal static partial int PanLaw(EngineHandle engine);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NotaSection(double StartBeat, double LengthBeats, IntPtr Name);

    [LibraryImport(Lib, EntryPoint = "nota_engine_section_count")]
    internal static partial int SectionCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_section_start")]
    internal static partial double SectionStart(EngineHandle engine, int index);

    [LibraryImport(Lib, EntryPoint = "nota_engine_section_length")]
    internal static partial double SectionLength(EngineHandle engine, int index);

    [LibraryImport(Lib, EntryPoint = "nota_engine_section_name")]
    internal static partial IntPtr SectionName(EngineHandle engine, int index);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_sections")]
    internal static partial NotaResult SetSections(EngineHandle engine, [In] NotaSection[] sections, int count, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_section_move")]
    internal static partial NotaResult SectionMove(EngineHandle engine, int index, int toBoundary);

    [LibraryImport(Lib, EntryPoint = "nota_section_duplicate_with_content")]
    internal static partial NotaResult SectionDuplicateWithContent(EngineHandle engine, int index);

    [LibraryImport(Lib, EntryPoint = "nota_section_delete_with_content")]
    internal static partial NotaResult SectionDeleteWithContent(EngineHandle engine, int index);

    [LibraryImport(Lib, EntryPoint = "nota_section_overlaps")]
    internal static partial int SectionOverlaps(EngineHandle engine, int index);

    [LibraryImport(Lib, EntryPoint = "nota_mix_gesture_begin")]
    internal static partial int MixGestureBegin(EngineHandle engine, [In] MixTarget[] targets, int count);

    [LibraryImport(Lib, EntryPoint = "nota_mix_gesture_end")]
    internal static partial void MixGestureEnd(EngineHandle engine, int handle);

    [LibraryImport(Lib, EntryPoint = "nota_engine_master_volume")]
    internal static partial float MasterVolume(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_stereo_measures")]
    internal static partial int StereoMeasures(EngineHandle engine, [Out] StereoMeasure[] rows, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_engine_mix_undo_selftest")]
    internal static partial int MixUndoSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_render_device_block")]
    internal static partial NotaResult RenderDeviceBlock(EngineHandle engine, [Out] float[] outBuffer, int frames);

    [LibraryImport(Lib, EntryPoint = "nota_engine_render_device_block_cue")]
    internal static partial NotaResult RenderDeviceBlockCue(EngineHandle engine, [Out] float[] mainOut, [Out] float[]? cueOut, int frames);

    [LibraryImport(Lib, EntryPoint = "nota_engine_preview_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult PreviewFile(EngineHandle engine, string path);

    [LibraryImport(Lib, EntryPoint = "nota_engine_stop_preview")]
    internal static partial NotaResult StopPreview(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_preview_active")]
    internal static partial int PreviewActive(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_preview_file_at", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult PreviewFileAt(EngineHandle engine, string path, double startSeconds);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_preview_loop")]
    internal static partial NotaResult SetPreviewLoop(EngineHandle engine, int on);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_preview_gain")]
    internal static partial NotaResult SetPreviewGain(EngineHandle engine, float gain);

    [LibraryImport(Lib, EntryPoint = "nota_engine_preview_position")]
    internal static partial double PreviewPosition(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_preview_selftest")]
    internal static partial int PreviewSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_xrun_count")]
    internal static partial int XrunCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_xrun_selftest")]
    internal static partial int XrunSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_graph_retire_selftest")]
    internal static partial int GraphRetireSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_timed_events_selftest")]
    internal static partial int TimedEventsSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_articulation_selftest")]
    internal static partial int ArticulationSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_cpu_load")]
    internal static partial float CpuLoad(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_device_telemetry")]
    internal static partial NotaResult SetDeviceTelemetry(EngineHandle engine, int mode);

    [LibraryImport(Lib, EntryPoint = "nota_engine_device_telemetry")]
    internal static partial int DeviceTelemetry(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_render_threads")]
    internal static partial NotaResult SetRenderThreads(EngineHandle engine, int count);

    [LibraryImport(Lib, EntryPoint = "nota_engine_render_threads")]
    internal static partial int RenderThreads(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_render_threads_cpu_seconds")]
    internal static partial double RenderThreadsCpuSeconds(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_stream_threshold_bytes")]
    internal static partial NotaResult SetStreamThresholdBytes(EngineHandle engine, long bytes);

    [LibraryImport(Lib, EntryPoint = "nota_engine_stream_threshold_bytes")]
    internal static partial long StreamThresholdBytes(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_sample_load_policy")]
    internal static partial NotaResult SetSampleLoadPolicy(EngineHandle engine, int policy);

    [LibraryImport(Lib, EntryPoint = "nota_engine_sample_load_policy")]
    internal static partial int SampleLoadPolicy(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_sample_is_streaming")]
    internal static partial int IsSampleStreaming(EngineHandle engine, long sampleId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_streaming_stats")]
    internal static partial NotaResult StreamingStats(EngineHandle engine, out NotaStreamingStats stats);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_hybrid_buffering")]
    internal static partial NotaResult SetHybridBuffering(EngineHandle engine, int mode);

    [LibraryImport(Lib, EntryPoint = "nota_engine_hybrid_buffering")]
    internal static partial int HybridBuffering(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_hybrid_stats")]
    internal static partial NotaResult HybridStats(EngineHandle engine, out NotaHybridBufferStats stats);
}
