// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Generation;
using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.Mcp.Tools;

/// <summary>Generate audio for assistants (specs/152 contracts/mcp-generate-audio.md): the panel's
/// fit, one variation. Models and their terms stay with the user.</summary>
[McpServerToolType]
public sealed class GenerateTools(TrackCollection tracks, Transport transport, EditHistory history, IEngineDispatch dispatch, IArrangementRefresh refresh,
    IAudioGenerator generator, GeneratorChoice choice, GeneratedClips clips, IProjectKeyAccess projectKey)
    : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    public sealed record GeneratedClip(int TrackId, int ClipIndex, string File, string Model, double HeardBpm, bool Aligned,
        [property: Description("Whether the notes fit the key; null when no key was asked for")] bool? FitsKey, int Semitones);

    [McpServerTool(Name = "generate_audio"), ToolSafety(Safety.Change), Description(
        "Make a loop, melody or vocal from a description with the AI model the user installed (ACE Music V1 Flash, https://acemusic.ai, or ACE-Step 1.5) "
        + "and place it as a warped clip that fits the bars, tempo and key. Runs on this computer; takes seconds to minutes. "
        + "Do not ask for a real singer's voice.")]
    public async Task<GeneratedClip> GenerateAudio(
        [Description("loop | melody | vocal")] string kind,
        [Description("Up to six words or phrases: genre, instrument or voice, character")] string description,
        [Description("Length in bars")] int bars,
        double startBeat,
        [Description("Audio track free at that place; -1 for a new track")] int trackId = -1,
        [Description("\"A minor\", project or none; empty: project, none for a loop")] string key = "",
        [Description("Vocal: words with [Verse] and [Chorus] marks")] string lyrics = "",
        [Description("Vocal: ISO code")] string language = "en",
        [Description("Vocal: cut the voice out of the song")] bool voiceOnly = true)
    {
        if (!Enum.TryParse<GenerationKind>(kind, ignoreCase: true, out var what) || !Enum.IsDefined(what)) throw new ArgumentException("kind must be loop, melody or vocal.");
        if (string.IsNullOrWhiteSpace(description)) throw new ArgumentException("Describe the sound.");
        if (bars is < 1 or > 128) throw new ArgumentException("bars must be 1 to 128.");
        if (startBeat < 0 || !double.IsFinite(startBeat)) throw new ArgumentException("startBeat must be 0 or more.");
        if (choice.InUse is not { } model)
            throw new InvalidOperationException("No audio model is installed. Ask the user to open Generate audio in Nota (View menu) and download one there.");
        bool vocal = what == GenerationKind.Vocal;
        if (vocal && choice.Find(model)?.Languages.Contains(language) != true) throw new ArgumentException($"The model in use cannot sing in '{language}'.");

        var (request, project) = await Read(() =>
        {
            var markers = transport.GetMeterMarkers();
            var (numerator, denominator) = projectKey.TimeSignature;
            var meter = new MeterGrid(markers.Length > 0 ? markers : [new MeterMarker(0, numerator, denominator)]).AtBeat(startBeat);
            double bpm = transport.TempoAt(startBeat);
            if (bars * meter.BarLength * 60 / bpm > MaxSeconds) throw new ArgumentException($"At this tempo that is longer than {MaxSeconds / 60} minutes.");
            return (new GenerationRequest(what, description, bars * meter.BarLength, bpm)
            {
                StepsPerBar = Math.Max(1, (int)Math.Round(meter.BarLength * 4)), Metre = GenerationRequest.MetreOf(meter.Marker.Numerator, meter.Marker.Denominator),
                Key = KeyOf(key, what), Lyrics = vocal ? lyrics : "", Language = vocal ? language : "", VoiceOnly = vocal && voiceOnly,
                Seed = Random.Shared.Next(1, 1_000_000_000),
            }, tracks.ProjectGeneration);
        });
        var made = (await generator.GenerateAsync(model, request, ct: AssistantToken))[0];
        return await Mutate(() =>
        {
            if (tracks.ProjectGeneration != project) throw new InvalidOperationException($"Another project was opened meanwhile. The audio is in {made.Path}.");
            var placed = clips.Place(made, tracks.FindById(trackId), startBeat);
            return new GeneratedClip(placed.Track.Id, clips.IndexOf(placed), made.Path, made.ModelName, Math.Round(made.HeardBpm, 2), made.Aligned,
                made.Key.Length == 0 ? null : made.FitsKey, made.Semitones);
        });
    }

    private const double MaxSeconds = 240;

    private MusicalKey? KeyOf(string key, GenerationKind kind)
    {
        string k = key.Trim().ToLowerInvariant();
        if (k == "none" || k.Length == 0 && kind == GenerationKind.Loop) return null;
        if (k is "" or "project") return MusicalKey.FromCode(projectKey.KeyCode);
        return MusicalKey.Parse(key) ?? throw new ArgumentException("key must be like \"A minor\", project or none.");
    }
}
