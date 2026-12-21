// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    private const string Library = "nota_engine";

    [LibraryImport(Library, EntryPoint = "nota_engine_create")]
    internal static partial IntPtr Create();

    [LibraryImport(Library, EntryPoint = "nota_engine_destroy")]
    internal static partial void Destroy(IntPtr engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_version")]
    internal static partial IntPtr Version();

    [LibraryImport(Library, EntryPoint = "nota_set_data_dir", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult SetDataDirectory(string path);

    [LibraryImport(Library, EntryPoint = "nota_get_data_dir")]
    internal static partial IntPtr DataDirectory();

    [LibraryImport(Library, EntryPoint = "nota_engine_reset")]
    internal static partial void Reset(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_offline_render")]
    internal static partial EngineResult SetOfflineRender(EngineHandle engine, int offline, double sampleRate);

    [LibraryImport(Library, EntryPoint = "nota_engine_render_offline")]
    internal static unsafe partial EngineResult RenderOffline(EngineHandle engine, float* buffer, int frames);

    [LibraryImport(Library, EntryPoint = "nota_engine_render_offline_at")]
    internal static unsafe partial EngineResult RenderOfflineAt(EngineHandle engine, float* buffer, int frames, double sampleRate);

    [LibraryImport(Library, EntryPoint = "nota_engine_start")]
    internal static partial EngineResult Start(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_stop")]
    internal static partial EngineResult Stop(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_test_tone")]
    internal static partial EngineResult SetTestTone(EngineHandle engine, int enabled);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_frequency")]
    internal static partial EngineResult SetFrequency(EngineHandle engine, float hz);

    [LibraryImport(Library, EntryPoint = "nota_engine_sample_rate")]
    internal static partial double SampleRate(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_is_running")]
    internal static partial int IsRunning(EngineHandle engine);

    // --- Cue (specs/089) ---
    [LibraryImport(Library, EntryPoint = "nota_engine_note_on")]
    internal static partial EngineResult NoteOn(EngineHandle engine, int pitch, float velocity);

    [LibraryImport(Library, EntryPoint = "nota_engine_note_off")]
    internal static partial EngineResult NoteOff(EngineHandle engine, int pitch);

    [LibraryImport(Library, EntryPoint = "nota_engine_note_off_velocity")]
    internal static partial EngineResult NoteOffVelocity(EngineHandle engine, int pitch, float releaseVelocity);

    [LibraryImport(Library, EntryPoint = "nota_track_note_off_velocity")]
    internal static partial EngineResult TrackNoteOffVelocity(EngineHandle engine, int trackId, int pitch, float releaseVelocity);

    [LibraryImport(Library, EntryPoint = "nota_track_note_on")]
    internal static partial EngineResult TrackNoteOn(EngineHandle engine, int trackId, int pitch, float velocity);

    [LibraryImport(Library, EntryPoint = "nota_track_note_off")]
    internal static partial EngineResult TrackNoteOff(EngineHandle engine, int trackId, int pitch);

    [LibraryImport(Library, EntryPoint = "nota_engine_note_expression")]
    internal static partial EngineResult NoteExpression(EngineHandle engine, int pitch, int dim, float value);

    [LibraryImport(Library, EntryPoint = "nota_track_note_expression")]
    internal static partial EngineResult TrackNoteExpression(EngineHandle engine, int trackId, int pitch, int dim, float value);

    [LibraryImport(Library, EntryPoint = "nota_engine_controller")]
    internal static partial EngineResult Controller(EngineHandle engine, int ctl, float value);

    [LibraryImport(Library, EntryPoint = "nota_track_controller")]
    internal static partial EngineResult TrackController(EngineHandle engine, int trackId, int ctl, float value);

    [LibraryImport(Library, EntryPoint = "nota_track_cc")]
    internal static partial EngineResult TrackCc(EngineHandle engine, int trackId, int cc, int value, int channel);

    [LibraryImport(Library, EntryPoint = "nota_track_delivered_controller")]
    internal static partial float TrackDeliveredController(EngineHandle engine, int trackId, int ctl);

    [LibraryImport(Library, EntryPoint = "nota_engine_midi_ctl_selftest")]
    internal static partial int MidiCtlSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_audition_track")]
    internal static partial void SetAuditionTrack(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_recording")]
    internal static partial EngineResult SetRecording(EngineHandle engine, int enabled);

    [LibraryImport(Library, EntryPoint = "nota_engine_is_recording")]
    internal static partial int IsRecording(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_retry_take")]
    internal static partial int RetryTake(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_record_start_status")]
    internal static partial int RecordStartStatus(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_session_pass_selftest")]
    internal static partial int SessionPassSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_record_track")]
    internal static partial int AudioRecordTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_record_start_beat")]
    internal static partial double AudioRecordStartBeat(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_record_length_beats")]
    internal static partial double AudioRecordLengthBeats(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_master_track_id")]
    internal static partial int MasterTrackId(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_record_peaks")]
    internal static partial int AudioRecordPeaks(EngineHandle engine, [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_engine_recording_tracks")]
    internal static partial int RecordingTracks(EngineHandle engine, [Out] int[]? outIds, int cap);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_record_length_beats_of")]
    internal static partial double AudioRecordLengthBeatsOf(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_record_peaks_of")]
    internal static partial int AudioRecordPeaksOf(EngineHandle engine, int trackId, [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_record_peaks_range")]
    internal static partial int AudioRecordPeaksRange(EngineHandle engine, int trackId, [Out] float[] outMinMax, int maxPoints, double fromBeat, double toBeat);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_record_channels")]
    internal static partial int AudioRecordChannels(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_engine_audio_record_peaks_range_ch")]
    internal static partial int AudioRecordPeaksRangeCh(EngineHandle engine, int trackId, int channel, [Out] float[] outMinMax, int maxPoints, double fromBeat, double toBeat);

    [LibraryImport(Library, EntryPoint = "nota_engine_record_skipped")]
    internal static partial int RecordSkipped(EngineHandle engine, [Out] int[]? trackIds, [Out] int[]? reasons, int cap);

    [LibraryImport(Library, EntryPoint = "nota_take_record_test_armed")]
    internal static partial int TakeRecordTestArmed(EngineHandle engine, float[] interleaved, int channels, int frames, double startBeat);

    [LibraryImport(Library, EntryPoint = "nota_take_record_test_armed_disarm")]
    internal static partial int TakeRecordTestArmedDisarm(EngineHandle engine, float[] interleaved, int channels, int frames, double startBeat, int disarmTrackId, int disarmAtFrame);

    [LibraryImport(Library, EntryPoint = "nota_engine_input_block_test")]
    internal static partial void InputBlockTest(EngineHandle engine, float[] interleaved, int frames, int channels);

    [LibraryImport(Library, EntryPoint = "nota_engine_poll")]
    internal static partial EngineResult Poll(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_section_count")]
    internal static partial int SectionCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_section_start")]
    internal static partial double SectionStart(EngineHandle engine, int index);

    [LibraryImport(Library, EntryPoint = "nota_engine_section_length")]
    internal static partial double SectionLength(EngineHandle engine, int index);

    [LibraryImport(Library, EntryPoint = "nota_engine_section_name")]
    internal static partial IntPtr SectionName(EngineHandle engine, int index);

    [LibraryImport(Library, EntryPoint = "nota_section_move")]
    internal static partial EngineResult SectionMove(EngineHandle engine, int index, int toBoundary);

    [LibraryImport(Library, EntryPoint = "nota_section_duplicate_with_content")]
    internal static partial EngineResult SectionDuplicateWithContent(EngineHandle engine, int index);

    [LibraryImport(Library, EntryPoint = "nota_section_delete_with_content")]
    internal static partial EngineResult SectionDeleteWithContent(EngineHandle engine, int index);

    [LibraryImport(Library, EntryPoint = "nota_section_overlaps")]
    internal static partial int SectionOverlaps(EngineHandle engine, int index);

    [LibraryImport(Library, EntryPoint = "nota_mix_gesture_end")]
    internal static partial void MixGestureEnd(EngineHandle engine, int handle);

    [LibraryImport(Library, EntryPoint = "nota_engine_mix_undo_selftest")]
    internal static partial int MixUndoSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_preview_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult PreviewFile(EngineHandle engine, string path);

    [LibraryImport(Library, EntryPoint = "nota_engine_stop_preview")]
    internal static partial EngineResult StopPreview(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_preview_active")]
    internal static partial int PreviewActive(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_preview_file_at", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult PreviewFileAt(EngineHandle engine, string path, double startSeconds);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_preview_loop")]
    internal static partial EngineResult SetPreviewLoop(EngineHandle engine, int on);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_preview_gain")]
    internal static partial EngineResult SetPreviewGain(EngineHandle engine, float gain);

    [LibraryImport(Library, EntryPoint = "nota_engine_preview_position")]
    internal static partial double PreviewPosition(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_preview_selftest")]
    internal static partial int PreviewSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_xrun_count")]
    internal static partial int XrunCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_xrun_selftest")]
    internal static partial int XrunSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_graph_retire_selftest")]
    internal static partial int GraphRetireSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_timed_events_selftest")]
    internal static partial int TimedEventsSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_articulation_selftest")]
    internal static partial int ArticulationSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_cpu_load")]
    internal static partial float CpuLoad(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_device_telemetry")]
    internal static partial EngineResult SetDeviceTelemetry(EngineHandle engine, int mode);

    [LibraryImport(Library, EntryPoint = "nota_engine_device_telemetry")]
    internal static partial int DeviceTelemetry(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_render_threads")]
    internal static partial EngineResult SetRenderThreads(EngineHandle engine, int count);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_stream_threshold_bytes")]
    internal static partial EngineResult SetStreamThresholdBytes(EngineHandle engine, long bytes);

    [LibraryImport(Library, EntryPoint = "nota_engine_stream_threshold_bytes")]
    internal static partial long StreamThresholdBytes(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_sample_load_policy")]
    internal static partial EngineResult SetSampleLoadPolicy(EngineHandle engine, int policy);

    [LibraryImport(Library, EntryPoint = "nota_engine_sample_load_policy")]
    internal static partial int SampleLoadPolicy(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_sample_is_streaming")]
    internal static partial int IsSampleStreaming(EngineHandle engine, long sampleId);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_hybrid_buffering")]
    internal static partial EngineResult SetHybridBuffering(EngineHandle engine, int mode);

    [LibraryImport(Library, EntryPoint = "nota_engine_hybrid_buffering")]
    internal static partial int HybridBuffering(EngineHandle engine);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NotaSection(double StartBeat, double LengthBeats, IntPtr Name);

    [LibraryImport(Library, EntryPoint = "nota_engine_session_pass_spans")]
    internal static unsafe partial int SessionPassSpans(EngineHandle engine, NativePassSpan* buf, int cap);

    [LibraryImport(Library, EntryPoint = "nota_engine_record_held_notes")]
    internal static unsafe partial int RecordHeldNotes(
        EngineHandle engine,
        NativeRecordHeldNote* outNotes,
        int maxN,
        out int trackId,
        out int sessionScene,
        out double nowBeat);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_sections")]
    internal static partial EngineResult SetSections(
        EngineHandle engine,
        [In] NotaSection[] sections,
        int count,
        int checkpoint);

    [LibraryImport(Library, EntryPoint = "nota_mix_gesture_begin")]
    internal static unsafe partial int MixGestureBegin(EngineHandle engine, NativeMixTarget* targets, int count);

    [LibraryImport(Library, EntryPoint = "nota_engine_stereo_measures")]
    internal static unsafe partial int StereoMeasures(EngineHandle engine, NativeStereoMeasure* rows, int cap);

    [LibraryImport(Library, EntryPoint = "nota_engine_streaming_stats")]
    internal static partial EngineResult StreamingStats(EngineHandle engine, out NativeStreamingStats stats);

    [LibraryImport(Library, EntryPoint = "nota_engine_hybrid_stats")]
    internal static partial EngineResult HybridStats(EngineHandle engine, out NativeHybridBufferStats stats);
}

internal enum EngineResult
{
    Ok = 0,
    Unknown = 1,
    InvalidArg = 2,
    AudioDevice = 3,
    AlreadyRunning = 4,
    NotRunning = 5,
}
