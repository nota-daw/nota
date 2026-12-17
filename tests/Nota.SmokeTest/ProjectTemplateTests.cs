// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Default project template (specs/004-default-project-template): the new-project content
// (instrument + audio track, "Reverb" and "Delay" returns, both wet only), the
// nota_engine_clear_undo_history baseline it relies on, and a save/load round trip.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --template`.

using Nota.Application;
using Nota.Infrastructure;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class ProjectTemplateTests
{
    private const int ReverbWetOnly = 19, DelayWetOnly = 22;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in ClearUndo()) yield return r;
        foreach (var r in Template()) yield return r;
        foreach (var r in RoundTrip()) yield return r;
    }

    // The ABI primitive: history goes, the session stays, later edits undo as usual.
    private static IEnumerable<(bool, string)> ClearUndo()
    {
        using var eng = new Nota.Engine.Engine();
        int a = eng.Tracks.AddAudio().Id;
        yield return (eng.History.CanUndo, "clear-undo: an edit is undoable before clearing");
        eng.History.Clear();
        yield return (!eng.History.CanUndo && !eng.History.CanRedo, "clear-undo: no undo/redo after clearing");
        yield return (!eng.History.Undo(), "clear-undo: Undo reports nothing to undo");
        yield return (eng.Tracks.Count == 1 && eng.Tracks.TryGetSnapshot(0, out var t) && t.Id == a,
            "clear-undo: the session is untouched");
        eng.Tracks.AddAudio();
        yield return (eng.History.CanUndo, "clear-undo: the next edit is undoable");
        yield return (eng.History.Undo() && eng.Tracks.Count == 1 && !eng.History.CanUndo,
            "clear-undo: Undo goes back to the cleared baseline, no further");
    }

    // Tracks in order, as plain tracks first, then the return section.
    private static (List<TrackSnapshot> tracks, List<TrackSnapshot> returns) Split(Nota.Engine.Engine eng)
    {
        var tracks = new List<TrackSnapshot>();
        var returns = new List<TrackSnapshot>();
        for (int i = 0; i < eng.Tracks.Count; i++)
            if (eng.Tracks.TryGetSnapshot(i, out var t)) (t.Kind == TrackKind.Return ? returns : tracks).Add(t);
        return (tracks, returns);
    }

    private static bool ReturnHolds(Track? track, string name, int kind, int wetOnly)
    {
        if (track is null || track.Name != name) return false;
        var devices = track.Devices;
        return devices.AudioEffectCount == 1
            && devices.GetAudioEffectBuiltinKind(0) == kind
            && devices.GetAudioEffectParameterName(0, wetOnly) == "Wet Only"
            && devices.GetAudioEffectParameter(0, wetOnly) >= 0.5f;
    }

    // Checks shared by the fresh template and its reloaded copy.
    private static IEnumerable<(bool, string)> Shape(Nota.Engine.Engine eng, string tag)
    {
        var (tracks, returns) = Split(eng);
        yield return (tracks.Count == 2 && returns.Count == 2,
            $"{tag}: 2 tracks + 2 returns (got {tracks.Count} + {returns.Count})");
        if (tracks.Count != 2 || returns.Count != 2) yield break;
        var inst = tracks[0];
        var audio = tracks[1];
        yield return (inst.Kind == TrackKind.Instrument && (eng.Tracks.FindById(inst.Id)?.Devices.InstrumentKind ?? -2) == 6, $"{tag}: track 1 is an instrument with Nota Volt");
        yield return (inst.ClipCount == 1 && eng.Tracks.TryGetClipSnapshot(inst.Id, 0, out var c)
                      && c.Kind == ClipKind.Midi && c.StartBeat == 0.0 && c.LengthBeats == 4.0,
            $"{tag}: the instrument has the seed 1-bar MIDI clip");
        yield return (audio.Kind == TrackKind.Audio && audio.ClipCount == 0, $"{tag}: track 2 is an empty audio track");
        yield return (eng.Tracks.GetReturnIndex(returns[0].Id) == 0 && eng.Tracks.GetReturnIndex(returns[1].Id) == 1,
            $"{tag}: returns are buses A and B");
        yield return (ReturnHolds(eng.Tracks.FindById(returns[0].Id), "Reverb", 2, ReverbWetOnly), $"{tag}: return A = \"Reverb\" with Nota Reverb, Wet Only on");
        yield return (ReturnHolds(eng.Tracks.FindById(returns[1].Id), "Delay", 3, DelayWetOnly), $"{tag}: return B = \"Delay\" with Nota Delay, Wet Only on");
    }

    private static IEnumerable<(bool, string)> Template()
    {
        using var eng = new Nota.Engine.Engine();
        int inst = ProjectTemplate.ApplyDefault(eng.Tracks, eng.Mixer, eng.History);
        foreach (var r in Shape(eng, "template")) yield return r;
        var (tracks, _) = Split(eng);
        yield return (tracks.Count > 0 && tracks[0].Id == inst, "template: returns the instrument track id");

        // Sends start where a hand-added track's sends start (off).
        using var refEng = new Nota.Engine.Engine();
        var refTrack = refEng.Tracks.AddAudio();
        refEng.Tracks.AddReturn();
        float off = refTrack.GetSend(0);
        bool sendsOff = tracks.All(t => (eng.Tracks.FindById(t.Id)?.GetSend(0) ?? 0) == off && (eng.Tracks.FindById(t.Id)?.GetSend(1) ?? 0) == off);
        yield return (sendsOff, $"template: every send starts at the default level ({off})");

        yield return (!eng.History.CanUndo && !eng.History.CanRedo, "template: the undo history is empty");
        if (tracks.Count == 2)
        {
            int audio = tracks[1].Id;
            eng.Tracks.Remove(eng.Tracks.FindById(audio)!);
            yield return (eng.History.Undo() && Split(eng).tracks.Any(t => t.Id == audio) && !eng.History.CanUndo,
                "template: deleting a template track undoes back to the template");
        }
    }

    private static IEnumerable<(bool, string)> RoundTrip()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-template-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var eng = new Nota.Engine.Engine();
            ProjectTemplate.ApplyDefault(eng.Tracks, eng.Mixer, eng.History);
            var warnings = new List<string>();
            var doc = ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), warnings);
            ProjectService.Save(doc, dir, eng.Audio);
            using var eng2 = new Nota.Engine.Engine();
            var applied = ProjectService.Apply(ProjectService.Load(dir), eng2.Project(), dir);
            yield return (warnings.Count == 0 && applied.Count == 0, "round-trip: saved and reloaded without warnings");
            foreach (var r in Shape(eng2, "round-trip")) yield return r;
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }
}
