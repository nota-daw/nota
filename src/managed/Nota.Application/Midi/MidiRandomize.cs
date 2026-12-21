// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.Application.Midi;

internal static class MidiRandomize
{
    internal static readonly MidiTool Tool = new("randomize", Loc.T("midi.randomize.name"),
        MidiToolKind.Transform, Loc.T("midi.randomize.description"),
        new[]
        {
            MidiToolParam.Percent("chance", Loc.T("midi.randomize.chance"), 0.5),
            MidiToolParam.Int("note", Loc.T("midi.randomize.note"), 0, 12, 7, " st"),
            MidiToolParam.Int("velocity", Loc.T("midi.randomize.velocity"), 0, 64, 0),
            MidiToolParam.Int("timing", Loc.T("midi.randomize.timing"), 0, 100, 0, " ms"),
            MidiToolParam.Percent("drop", Loc.T("device.random.drop"), 0),
            MidiToolParam.Int("octave", Loc.T("midi.randomize.octave"), 0, 2, 0),
            MidiToolParam.Choice("distribution", Loc.T("midi.randomize.shape"),
                new[] { Loc.T("midi.randomize.gauss"), Loc.T("midi.randomize.even"), Loc.T("midi.randomize.walk") }, 0),
            MidiToolParam.Choice("rate", Loc.T("midi.randomize.rate"),
                new[] { Loc.T("midi.randomize.per_note"), Loc.T("midi.randomize.per_bar") }, 0),
            MidiToolParam.Toggle("scale", Loc.T("midi.randomize.scale"), false),
            MidiToolParam.Int("bar", Loc.T("midi.randomize.bar"), 1, 10000, 1),
        }, Run);

    private static List<MidiNote> Run(IReadOnlyList<MidiNote> input, MidiToolSettings s, MidiToolContext ctx)
    {
        var result = new List<MidiNote>(input.Count);
        foreach (var group in MidiToolUtil.Sorted(input).GroupBy(n => Math.Floor(n.StartBeat / 4)))
        {
            var roll = new RandomRoll(ctx.Seed, s.Int("bar") - 1, s.Int("distribution"));
            foreach (var n in group)
            {
                var r = roll.Next(n.Pitch, n.StartBeat - group.Key * 4, n.Velocity, s.Flag("rate"),
                    (float)s["chance"], (float)s["drop"], s.Int("note"), s.Int("velocity"),
                    s.Int("timing"), s.Int("octave"));
                if (r.Drop) continue;
                double start = r.Milliseconds == 0 ? n.StartBeat : Math.Clamp(
                    n.StartBeat + r.Milliseconds * ctx.Bpm / 60000, 0, Math.Max(0, ctx.LengthBeats - n.LengthBeats));
                int pitch = r.Hit && s.Flag("scale") ? ctx.Snap(r.Pitch, -1) : r.Pitch;
                result.Add(n with { Pitch = pitch, StartBeat = start, Velocity = r.Velocity });
            }
        }
        return result;
    }
}
