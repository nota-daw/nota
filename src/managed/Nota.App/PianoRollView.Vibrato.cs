// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;
using AutomationPoint = Nota.Engine.AutomationPoint;
using Dim = Nota.Engine.ExpressionDimension;

namespace Nota.App;

public sealed partial class PianoRollView
{
    internal string GenerateVibrato(double depthCents, double rate, double phaseOffset, double delay, double fade,
        int controller, bool replaceBend)
    {
        double bpm = Bpm?.Invoke() ?? 0;
        var selected = _selection.Where(i => !IsLocked(i) && !_notes[i].IsMuted)
            .OrderBy(i => _notes[i].StartBeat).ToArray();
        if (!double.IsFinite(bpm) || bpm <= 0 || selected.Length == 0 || !(depthCents > 0 && depthCents <= 100)
            || !(rate >= 4 && rate <= 8) || !(delay >= 0 && delay <= 1) || !(fade >= 0.01 && fade <= 1))
            return Loc.T("clip_props.vibrato_no_notes");

        double beatsPerSecond = bpm / 60;
        if (controller >= 0)
            return GenerateVibratoController(selected, beatsPerSecond, depthCents, delay, fade, controller);

        if (CreateExpression is null) return Loc.T("clip_props.vibrato_no_notes");
        bool changed = false;
        for (int i = 0; i < selected.Length; i++)
        {
            int index = selected[i];
            var note = _notes[index];
            bool hasBend = CurveOf(note, Dim.Bend).Count != 0;
            if (replaceBend != hasBend) continue;
            double duration = note.LengthBeats / beatsPerSecond;

            // A stable variation tied to the note's clip-local position and pitch.
            double start = _set.ToLocal(_owner[index], note.StartBeat);
            double variation = Math.IEEERemainder(start * 0.61803398875 + note.Pitch * 0.41421356237, 1);
            double hz = Math.Clamp(rate + variation * 0.6, 4, 8);
            if (duration - delay - fade < 1 / hz) continue;
            var settings = new ManualVibrato(hz, depthCents, variation * Math.Tau + phaseOffset, delay, fade, false);
            var updated = StorePitch(note, settings.Render(ExprOf(note.ExpressionId), note.LengthBeats,
                1 / beatsPerSecond, replace: true));
            if (updated.ExpressionId == note.ExpressionId) continue;
            _notes[index] = updated;
            changed = true;
        }
        if (!changed) return replaceBend ? Loc.T("clip_props.vibrato_no_bend") : Loc.T("clip_props.vibrato_no_notes");
        CommitNotes();
        if (BendPick == BendLaneRange.Default) BendPick = BendLaneRange.Vibrato;
        SetLaneMode(LaneMode.Bend);
        Invalidate();
        Changed?.Invoke();
        return "";
    }

    private string GenerateVibratoController(int[] selected, double beatsPerSecond,
        double depthCents, double delay, double fade, int controller)
    {
        // Channel CC is shared. Keep generation inside the active clip and protect
        // existing data and notes that would hear another note's controller envelope.
        if (GetController is null || SetController is null || MidiController.IsReserved(controller)
            || MidiController.IsSwitch(controller) || ControllerAutomated?.Invoke(controller) == true
            || ControllerPoints(controller).Length != 0 || selected.Any(i => _owner[i] != _set.Active))
            return Loc.T("clip_props.vibrato_cc_unavailable");

        var points = new List<AutomationPoint>();
        foreach (int index in selected)
        {
            var note = _notes[index];
            double end = note.StartBeat + note.LengthBeats;
            if (Enumerable.Range(0, _notes.Count).Any(i => i != index && !_notes[i].IsMuted
                && _notes[i].StartBeat < end && _notes[i].StartBeat + _notes[i].LengthBeats > note.StartBeat))
                return Loc.T("clip_props.vibrato_cc_unavailable");

            double duration = note.LengthBeats / beatsPerSecond;
            if (duration <= delay + 2 * fade) continue;
            double start = _set.ToLocal(_set.Active, note.StartBeat);
            double stop = start + note.LengthBeats;
            if (start < 0 || stop > ActiveLengthBeats + 1e-9)
                return Loc.T("clip_props.vibrato_cc_unavailable");
            float depth = (float)(depthCents / 100);
            double onset = start + delay * beatsPerSecond;
            if (points.Count == 0 || points[^1].Beat < onset)
                points.Add(new AutomationPoint(onset, 0));
            points.Add(new AutomationPoint(start + (delay + fade) * beatsPerSecond, depth));
            points.Add(new AutomationPoint(stop - fade * beatsPerSecond, depth));
            points.Add(new AutomationPoint(stop, 0));
        }
        if (points.Count == 0) return Loc.T("clip_props.vibrato_no_notes");
        StoreController(controller, points);
        SelectController(controller);
        Changed?.Invoke();
        return "";
    }

    // The manual generator stores its own version tag and resolved timing so a
    // later resize does not need the optional instrument timing controller.
    private sealed record ManualVibrato(double Hz, double Depth, double Phase, double Delay, double Fade, bool Auto)
    {
        internal static ManualVibrato? Read(ExpressionPoint[] points)
        {
            var fields = points.Where(x => x.Dimension == (int)Dim.LiltSettings).OrderBy(x => x.Beat).Select(x => x.Value).ToArray();
            return fields is [-1, > 0 and <= 100, > 0 and <= 100, _, >= 0 and <= 1, > 0 and <= 1, _]
                ? new(fields[1], fields[2], fields[3], fields[4], fields[5], fields[6] != 0) : null;
        }

        internal ExpressionPoint[] Render(ExpressionPoint[] source, double length, double seconds, bool replace)
        {
            double duration = length * seconds;
            double end = Auto ? duration - Delay : duration;
            var curve = new List<(float, float)> { (0, 0) };
            if (end > Delay && (Auto || duration - Delay - Fade >= 1 / Hz))
            {
                if (Delay > 0) curve.Add(((float)(Delay / seconds), 0));
                int frames = (int)Math.Clamp(Math.Ceiling((end - Delay) * 200), 2, 120000);
                for (int i = 1; i < frames; i++)
                {
                    double t = Delay + (end - Delay) * i / frames;
                    double gain = VibratoGain(t, end, Delay, Fade, Fade);
                    double value = Math.Cos((Auto ? t : t - Delay) * Hz * Math.Tau - Phase) * gain * Depth / 100;
                    curve.Add(((float)(t / seconds), (float)value));
                }
                if (end < duration) curve.Add(((float)(end / seconds), 0));
            }
            curve.Add(((float)length, 0));
            var layer = Thin(curve, .0001f).Select(x => new ExpressionPoint((int)Dim.LiltVibrato, x.Beat, x.Value)).ToArray();
            var result = source.Where(x => !ExpressionCurve.IsPitchData((Dim)x.Dimension) || x.Dimension == (int)Dim.BendRoute).ToList();
            var terms = new List<(ExpressionPoint[], int)> { (layer, 1) };
            if (!replace)
            {
                var bend = source.Where(x => x.Dimension == (int)Dim.Bend).ToArray();
                var prior = source.Where(x => x.Dimension == (int)Dim.LiltVibrato).ToArray();
                if (bend.Length > 0) terms.Add((bend, 1));
                if (prior.Length > 0) terms.Add((prior, -1));
            }
            AddBend(result, terms, true, (float)length);
            result.AddRange(layer);
            float[] fields = [-1, (float)Hz, (float)Depth, (float)Phase, (float)Delay, (float)Fade, Auto ? 1 : 0];
            result.AddRange(fields.Select((v, i) => new ExpressionPoint((int)Dim.LiltSettings, i, v)));
            return BendRouting.SortedWithRoute(result);
        }
    }

    private static double VibratoGain(double time, double duration, double delay, double fadeIn, double fadeOut)
        => Math.Clamp((time - delay) / fadeIn, 0, 1) * Math.Clamp((duration - time) / fadeOut, 0, 1);
}
