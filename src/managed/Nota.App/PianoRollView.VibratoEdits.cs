// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Infrastructure;
using Dim = Nota.Engine.ExpressionDimension;

namespace Nota.App;

public sealed partial class PianoRollView
{
    private (string Runtime, string Models)? _liltFiles;

    private static float FreshPhase(double previous) =>
        (float)Math.IEEERemainder(previous + (.15 + .7 * Random.Shared.NextDouble()) * Math.Tau, Math.Tau);

    private sealed record PitchEdit(int Index, MidiNote Note, double OldLength, ExpressionPoint[] Source,
        LiltState Previous, LiltState Next);

    // All edits in one gesture share one model session and one undo checkpoint. Never
    // run the decoder during the mouse-move preview or access the live roll on the worker.
    private void RetimePitches(List<MidiNote> notes, IEnumerable<(int Index, double OldLength)> edits,
        bool duplicate = false)
    {
        if (CreateExpression == null) return;
        double bpm = Bpm?.Invoke() ?? 120;
        double seconds = double.IsFinite(bpm) && bpm > 0 ? 60 / bpm : .5;
        var jobs = new List<PitchEdit>();
        foreach (var (index, oldLength) in edits)
        {
            var note = notes[index];
            if (note.ExpressionId <= 0 || oldLength <= 0 || (!duplicate && oldLength == note.LengthBeats)) continue;
            var source = ExprOf(note.ExpressionId);
            if (LiltState.Read(source) is { } state)
            {
                var next = NextState(state, LiltAction.Vibrato, state.Controls, state.Route);
                jobs.Add(new(index, note, oldLength, source, state, next));
            }
            else if (ManualVibrato.Read(source) is { } manual)
            {
                var next = manual with { Phase = FreshPhase(manual.Phase) };
                notes[index] = StorePitch(note, next.Render(source, note.LengthBeats, seconds, replace: false));
            }
            else notes[index] = StretchDrawnPitch(note, oldLength);
        }
        if (jobs.Count == 0) return;
        string? runtime = _liltFiles?.Runtime ?? (App.Services?.GetService(typeof(IModelStore)) as IModelStore)?.RuntimePath;
        string models = _liltFiles?.Models ?? Path.Combine(AppContext.BaseDirectory, "LILT");
        var output = Task.Run(() =>
        {
            using var generator = TryOpenLilt(runtime, models);
            return jobs.Select(job => RebuildTake(job, seconds, generator)).ToArray();
        }).GetAwaiter().GetResult();
        for (int i = 0; i < jobs.Count; i++)
            notes[jobs[i].Index] = StorePitch(jobs[i].Note, output[i]);
    }

    private static LiltGenerator? TryOpenLilt(string? runtime, string models)
    {
        if (runtime == null || !File.Exists(runtime) || !File.Exists(Path.Combine(models, "LILT_Vibrato_v1.onnx"))
            || !File.Exists(Path.Combine(models, "LILT_Expression_v2.onnx"))) return null;
        try { return new LiltGenerator(runtime, models); }
        catch (Exception e) when (e is StoreException or IOException or DllNotFoundException or TypeInitializationException)
        {
            return null;
        }
    }

    private static ExpressionPoint[] RebuildTake(PitchEdit edit, double seconds, LiltGenerator? generator)
    {
        var note = edit.Note;
        var state = edit.Next;
        double duration = note.LengthBeats * seconds;
        bool resized = edit.OldLength != note.LengthBeats;
        if (generator != null && duration is >= .01 and <= 600)
        {
            try
            {
                var take = generator.Generate(duration, note.Pitch, note.Velocity, state.Controls, state.Seeds, state.Phase);
                return ComposeLilt(edit.Source, edit.Previous, state, resized ? LiltAction.Apply : LiltAction.Vibrato,
                    take, seconds, resized ? (float)note.LengthBeats : null);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // A broken local installation must not prevent a note edit.
            }
        }
        return ReflowStoredTake(edit, seconds);
    }

    // With no model installed, keep the recorded components. Only the tail envelope
    // moves. Continue the oscillator at its configured rate without stretching cycles.
    private static ExpressionPoint[] ReflowStoredTake(PitchEdit edit, double seconds)
    {
        var state = edit.Next;
        var p = state.Controls;
        float end = (float)edit.Note.LengthBeats;
        var result = edit.Source.Where(x => !ExpressionCurve.IsPitchData((Dim)x.Dimension) || x.Dimension == (int)Dim.BendRoute).ToList();
        var terms = new List<(ExpressionPoint[], int)>();
        var bend = edit.Source.Where(x => x.Dimension == (int)Dim.Bend).ToArray();
        if (bend.Length > 0) terms.Add((bend, 1));
        foreach (var dim in new[] { Dim.LiltVibrato, Dim.LiltExpression, Dim.LiltRelease, Dim.LiltDrift })
        {
            var old = edit.Source.Where(x => x.Dimension == (int)dim).ToArray();
            if (old.Length == 0) continue;
            ExpressionPoint[] next;
            if (dim == Dim.LiltVibrato)
            {
                double duration = edit.Note.LengthBeats * seconds;
                var curve = new List<(float, float)>();
                int frames = (int)Math.Clamp(Math.Ceiling(duration * LiltGenerator.Rate), 2, 120000);
                for (int i = 0; i <= frames; i++)
                {
                    double t = duration * i / frames;
                    double gain = VibratoGain(t, duration, Math.Min(p.Onset, duration / 4), Math.Max(.001, p.FadeIn),
                        Math.Max(.001, p.FadeOut));
                    double value = Math.Sin(Math.Tau * p.Speed * t + state.Phase) * gain * p.Depth / 100;
                    curve.Add(((float)(t / seconds), (float)value));
                }
                next = Thin(curve, .0001f).Select(x => new ExpressionPoint((int)dim, x.Beat, x.Value)).ToArray();
            }
            else if (edit.OldLength == edit.Note.LengthBeats) next = old;
            else
            {
                double shift = dim == Dim.LiltRelease ? edit.Note.LengthBeats - edit.OldLength : 0;
                next = old.Select(x => new ExpressionPoint((int)dim, Math.Clamp((float)(x.Beat + shift), 0, end), x.Value))
                    .GroupBy(x => x.Beat).Select(g => g.Key == 0 ? g.First() : g.Last()).ToArray();
            }
            result.AddRange(next);
            if (!state.Bypassed) { terms.Add((old, -1)); terms.Add((next, 1)); }
        }
        AddBend(result, terms, !state.Bypassed, end);
        result.AddRange(state.Fields().Select((v, i) => new ExpressionPoint((int)Dim.LiltSettings, i, v)));
        return BendRouting.SortedWithRoute(result);
    }
}
