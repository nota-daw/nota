// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Infrastructure;
using Dim = Nota.Engine.ExpressionDimension;

namespace Nota.App;

public sealed partial class PianoRollView
{
    internal enum LiltAction { Apply, Vibrato, Attack, Release, Drift, Bypass, Remove }
    internal sealed record LiltState(LiltControls Controls, LiltSeeds Seeds, float Route, bool Bypassed,
        float Phase = 0)
    {
        // Versioned fields use exact float indices, independent of clip time.
        internal float[] Fields() =>
        [
            5, Seeds.Vibrato, Seeds.Attack, Seeds.Release, Seeds.Drift,
            (float)Controls.Speed, (float)Controls.Depth, (float)Controls.Humanization,
            (float)Controls.Asymmetry, (float)Controls.Onset, (float)Controls.FadeIn,
            (float)Controls.FadeOut, (float)Controls.Attack, (float)Controls.Release,
            (float)Controls.Drift, Route, Bypassed ? 1 : 0, Phase,
        ];

        internal static LiltState? Read(ExpressionPoint[] points)
        {
            var f = new float[18];
            int mask = 0;
            foreach (var p in points)
            {
                if (p.Dimension != (int)Dim.LiltSettings || p.Beat is not (>= 0 and < 18) || !float.IsFinite(p.Value)) continue;
                f[(int)p.Beat] = p.Value;
                mask |= 1 << (int)p.Beat;
            }
            if ((mask & 0x1ffff) != 0x1ffff || f[0] != 5 || f[15] is < 0 or > 524287) return null;
            return new(new(f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14]),
                new((int)f[1], (int)f[2], (int)f[3], (int)f[4]), f[15], f[16] != 0, f[17]);
        }
    }

    internal LiltState? LiltOf(MidiNote note) => LiltState.Read(ExprOf(note.ExpressionId));

    private static LiltState NextState(LiltState? old, LiltAction action, LiltControls controls, float route)
    {
        static int Seed() => Random.Shared.Next(1 << 24);
        if (old == null || action == LiltAction.Apply)
            return new(controls, new(Seed(), Seed(), Seed(), Seed()), route, false,
                old == null ? 0 : FreshPhase(old.Phase));
        if (action == LiltAction.Bypass) return old with { Bypassed = !old.Bypassed };
        var seeds = old.Seeds;
        return old with
        {
            // Give even a perfectly regular (zero humanization) take a distinct phase.
            Phase = action == LiltAction.Vibrato ? FreshPhase(old.Phase) : old.Phase,
            Seeds = action switch
            {
                LiltAction.Vibrato => seeds with { Vibrato = (seeds.Vibrato + 1 + Random.Shared.Next(0xffffff)) & 0xffffff },
                LiltAction.Attack => seeds with { Attack = Seed() },
                LiltAction.Release => seeds with { Release = Seed() },
                LiltAction.Drift => seeds with { Drift = Seed() },
                _ => seeds,
            },
        };
    }

    private bool RouteAvailable(int index, float route, Dictionary<int, LiltState> selected)
    {
        var (channel, _, cc) = NoteBendRoute.Decode(route);
        if (cc >= 0 && (MidiController.IsReserved(cc) || MidiController.IsSwitch(cc) || cc is 0 or 32)) return false;
        int lane = cc < 0 ? MidiController.PitchWheel : cc;
        if (channel != 0 && (ControllerAutomated?.Invoke(lane) == true || ControllerPoints(lane).Length != 0))
            return false;
        if (channel == 0) return true;
        var n = _notes[index];
        for (int i = 0; i < _notes.Count; i++)
        {
            var other = _notes[i];
            if (i == index || other.IsMuted || other.StartBeat >= n.StartBeat + n.LengthBeats
                || n.StartBeat >= other.StartBeat + other.LengthBeats) continue;
            var target = selected.TryGetValue(i, out var planned) ? planned : LiltOf(other);
            int ch = target is { Bypassed: false } ? NoteBendRoute.Decode(target.Route).Channel : 1;
            if (ch == channel || (ch == 0 && channel > 1)) return false;
        }
        return true;
    }

    private sealed record PitchPreview(ClipSet Clip, int[] Indices, MidiNote[] Original, MidiNote[] Updated);
    private PitchPreview? _pitchPreview;
    internal string? LiltRuntime => _liltFiles?.Runtime;
    private readonly SemaphoreSlim _pitchWorker = new(1, 1);

    internal void EndPitchPreview(bool commit)
    {
        var preview = _pitchPreview;
        _pitchPreview = null;
        if (preview == null || !ReferenceEquals(preview.Clip, _set)) return;
        // Restore the engine baseline before taking the gesture's single undo checkpoint.
        if (HasLivePath) PushLive(_notes, _owner);
        if (commit && preview.Indices.Select((j, i) => j < _notes.Count && _selection.Contains(j)
            && !IsLocked(j) && _notes[j] == preview.Original[i]).All(ok => ok))
        {
            for (int i = 0; i < preview.Indices.Length; i++) _notes[preview.Indices[i]] = preview.Updated[i];
            CommitNotes();
            Changed?.Invoke();
        }
        Invalidate();
    }

    private List<(float Beat, float Value)>? PreviewBend(int index)
    {
        if (_pitchPreview is not { } preview || !ReferenceEquals(preview.Clip, _set)) return null;
        int i = Array.IndexOf(preview.Indices, index);
        return i < 0 ? null : CurveOf(preview.Updated[i], Dim.Bend);
    }

    internal async Task<string> EditLilt(LiltAction action, LiltControls controls, float route,
        string? runtime, string models, Func<LiltState, LiltState>? adjust = null, CancellationToken cancel = default)
    {
        var clip = _set;
        var clipKey = _clipKey;
        var selection = _selection.ToArray();
        double bpm = Bpm?.Invoke() ?? 0;
        bool infer = action is not (LiltAction.Bypass or LiltAction.Remove);
        int[] indices = selection.Where(i => i >= 0 && i < _notes.Count && !IsLocked(i) &&
            !_notes[i].IsMuted && _owner[i] == _set.Active
            && ((action == LiltAction.Apply && adjust == null) || LiltOf(_notes[i]) != null)).ToArray();
        if (indices.Length == 0 || CreateExpression == null || !(bpm > 0 && double.IsFinite(bpm)))
            return Loc.T("clip_props.lilt_select");
        var notes = indices.Select(i => _notes[i]).ToArray();
        double seconds = 60 / bpm;
        if (notes.Length > 4096 || notes.Sum(n => n.LengthBeats) * seconds > 3600 ||
            notes.Any(n => infer && n.LengthBeats * seconds is not (>= .01 and <= 600)))
            return Loc.T("clip_props.lilt_duration");
        var source = notes.Select(n => ExprOf(n.ExpressionId)).ToArray();
        var old = source.Select(LiltState.Read).ToArray();
        var states = old.Select(x => adjust != null ? adjust(x!) : NextState(x, action, controls, route)).ToArray();
        var planned = indices.Zip(states).ToDictionary(pair => pair.First, pair => pair.Second);
        bool Safe() => action == LiltAction.Remove || planned.All(pair => pair.Value.Bypassed
            || RouteAvailable(pair.Key, pair.Value.Route, planned));
        if (!Safe()) return Loc.T("clip_props.lilt_conflict");
        if (infer && (runtime == null || !File.Exists(Path.Combine(models, "LILT_Vibrato_v1.onnx"))
            || !File.Exists(Path.Combine(models, "LILT_Expression_v2.onnx")))) return Loc.T("clip_props.lilt_missing");

        ExpressionPoint[][] output;
        try
        {
            await _pitchWorker.WaitAsync(cancel);
            try
            {
                output = await Task.Run(() =>
                {
                    using var generator = infer ? new LiltGenerator(runtime!, models) : null;
                    var result = new ExpressionPoint[notes.Length][];
                    for (int i = 0; i < notes.Length; i++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        var n = notes[i];
                        var take = generator?.Generate(n.LengthBeats * seconds, n.Pitch, n.Velocity,
                            states[i].Controls, states[i].Seeds, states[i].Phase);
                        result[i] = ComposeLilt(source[i], old[i], states[i], action, take, seconds);
                    }
                    return result;
                }, cancel);
            }
            finally { _pitchWorker.Release(); }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return ""; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Loc.T("clip_props.lilt_failed") + " " + ex.Message;
        }
        if (cancel.IsCancellationRequested) return "";
        if (!ReferenceEquals(clip, _set) || _clipKey != clipKey || !_selection.SetEquals(selection) ||
            Bpm?.Invoke() != bpm || CreateExpression == null ||
            indices.Where((j, i) => j >= _notes.Count || !_selection.Contains(j) || IsLocked(j)
                || _owner[j] != _set.Active || notes[i] != _notes[j]).Any() || !Safe())
            return Loc.T("clip_props.lilt_stale");
        for (int i = 0; i < notes.Length; i++)
        {
            int id = output[i].Length == 0 ? 0 : CreateExpression(output[i]);
            if (id <= 0 && output[i].Length != 0) return Loc.T("clip_props.lilt_failed");
            if (id > 0) _exprCache[id] = output[i];
            notes[i] = notes[i] with { ExpressionId = id };
        }
        if (infer) _liltFiles = (runtime!, models);
        _expr.ForgetPoints();
        if (adjust != null)
        {
            _pitchPreview = new(clip, indices, indices.Select(i => _notes[i]).ToArray(), notes);
            if (HasLivePath)
            {
                var preview = _notes.ToArray();
                for (int i = 0; i < indices.Length; i++) preview[indices[i]] = notes[i];
                PushLive(preview, _owner);
            }
        }
        else
        {
            for (int i = 0; i < indices.Length; i++) _notes[indices[i]] = notes[i];
            CommitNotes();
        }
        if (BendPick == BendLaneRange.Default) BendPick = BendLaneRange.Vibrato;
        SetLaneMode(LaneMode.Bend);
        Invalidate();
        if (adjust == null) Changed?.Invoke();
        return "";
    }

    private static ExpressionPoint[] ComposeLilt(ExpressionPoint[] source, LiltState? old, LiltState state,
        LiltAction action, LiltTake? take, double secondsPerBeat, float? end = null)
    {
        var result = source.Where(p => !ExpressionCurve.IsPitchData((Dim)p.Dimension)).ToList();
        var terms = new List<(ExpressionPoint[] Curve, int Sign)>();
        var bend = source.Where(p => p.Dimension == (int)Dim.Bend).ToArray();
        if (bend.Length != 0) terms.Add((bend, 1));
        void Layer(Dim dim, LiltAction retake, double[]? samples)
        {
            var previous = source.Where(p => p.Dimension == (int)dim).ToArray();
            bool replace = action == LiltAction.Apply || action == retake;
            var next = previous;
            if (replace && samples != null)
            {
                var raw = samples.Select((x, i) => ((float)(i / (LiltGenerator.Rate * secondsPerBeat)), (float)(x / 100))).ToList();
                next = Thin(raw, .0001f).Select(p => new ExpressionPoint((int)dim, p.Beat, p.Value)).ToArray();
            }
            bool wasOn = old is { Bypassed: false } ||
                (old == null && dim == Dim.LiltVibrato && ManualVibrato.Read(source) != null);
            bool on = action != LiltAction.Remove && !state.Bypassed;
            if (action != LiltAction.Remove) result.AddRange(next);
            if (!replace && wasOn == on) return;
            if (wasOn && previous.Length > 0) terms.Add((previous, -1));
            if (on && next.Length > 0) terms.Add((next, 1));
        }
        Layer(Dim.LiltVibrato, LiltAction.Vibrato, take?.Vibrato);
        Layer(Dim.LiltExpression, LiltAction.Attack, take?.Attack);
        Layer(Dim.LiltRelease, LiltAction.Release, take?.Release);
        Layer(Dim.LiltDrift, LiltAction.Drift, take?.Drift);

        AddBend(result, terms, !state.Bypassed && action != LiltAction.Remove, end);
        if (action != LiltAction.Remove)
        {
            if (!state.Bypassed) result.Add(new((int)Dim.BendRoute, 0, state.Route));
            result.AddRange(state.Fields().Select((v, i) => new ExpressionPoint((int)Dim.LiltSettings, i, v)));
        }
        return BendRouting.SortedWithRoute(result);
    }

    private static void AddBend(List<ExpressionPoint> result, List<(ExpressionPoint[] Curve, int Sign)> terms,
        bool keepFlat, float? end = null)
    {
        // Preserve authored edits by adding only the changed layers' difference at
        // the union of breakpoints. Each interpolator walks its curve just once.
        var cursor = new int[terms.Count];
        var combined = new List<(float Beat, float Value)>();
        var beats = terms.SelectMany(t => t.Curve).Select(p => p.Beat);
        if (end is float stop) beats = beats.Where(b => b < stop).Append(stop);
        foreach (float beat in beats.Distinct().Order())
        {
            double value = 0;
            for (int j = 0; j < terms.Count; j++)
            {
                var (curve, sign) = terms[j];
                ref int k = ref cursor[j];
                while (k + 1 < curve.Length && curve[k + 1].Beat <= beat) k++;
                var a = curve[k];
                var b = curve[Math.Min(k + 1, curve.Length - 1)];
                double t = b.Beat > a.Beat ? Math.Max(0, (beat - a.Beat) / (b.Beat - a.Beat)) : 0;
                value += sign * (a.Value + t * (b.Value - a.Value));
            }
            combined.Add((beat, (float)Math.Clamp(value, -96, 96)));
        }
        if (keepFlat || combined.Any(p => Math.Abs(p.Value) > .00001f))
            result.AddRange(Thin(combined, .000001f).Select(p => new ExpressionPoint((int)Dim.Bend, p.Beat, p.Value)));
    }
}
