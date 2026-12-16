// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFont automation (specs/134 FR-019, FR-024, SC-006): a Volume lane changes the level of
// a held note in the arrangement, and the lane comes back unchanged after save and reopen.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Infrastructure.SoundFonts;
using Nota.Presentation;
using Nota.Tests.SoundFont;

namespace Nota.SmokeTest;

internal static partial class SoundFontTests
{
    private static IEnumerable<(bool, string)> Automation(string dir, string single)
    {
        const float high = 0.70710678f, low = 0.35355339f;
        double expected = HoldAndRelease(single, d => d.SetPluginParameter(-1, SoundFontModel.Volume, low)).held
                          / Math.Max(1e-9, HoldAndRelease(single).held);
        AutomationPoint[] points = [new(0, high), new(3.99, high), new(4, low), new(8, low)];

        // Beats 0–4 at full Volume, 4–8 at the lower one (120 BPM: a beat is half a second).
        double Ratio(Nota.Engine.Engine e)
        {
            e.Transport.Seek(0);
            e.Transport.Play();
            var out_ = Render(e, Sr * 4);
            e.Transport.Stop();
            return Rms(out_, 0, Sr * 5 / 2, Sr * 39 / 10) / Math.Max(1e-9, Rms(out_, 0, Sr / 2, Sr * 19 / 10));
        }

        string bundle = Path.Combine(dir, "automation.nota");
        double before;
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            var t = Loaded(e, single);
            int clip = t.Clips.AddMidi(0, 8);
            t.Clips.SetNotes(clip, [new MidiNote(Sf2TestFiles.RootKey, 0, 8, 1f)]);
            int lane = t.Automation.AddPluginLane(-1, "volume");
            t.Automation.SetPoints(lane, points);
            before = Ratio(e);
            yield return (lane >= 0 && Math.Abs(before - expected) < expected * 0.1,
                $"automating Volume changes a held note's level as the knob does (×{before:0.000}, knob ×{expected:0.000})");
            var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
            ProjectService.Save(doc, bundle, e.Audio);
        }

        using (var e2 = new Nota.Engine.Engine())
        {
            ProjectService.Apply(ProjectService.Load(bundle), e2.Project(), bundle);
            var back = SoundFontTracks(e2).Single();
            Settle(e2, back);
            Render(e2, 256);
            var kept = back.Automation.Count > 0 ? back.Automation.GetPoints(0) : [];
            bool same = kept.Length == points.Length
                        && kept.Zip(points).All(p => Math.Abs(p.First.Beat - p.Second.Beat) < 1e-9 && Math.Abs(p.First.Value - p.Second.Value) < 1e-6);
            double after = Ratio(e2);
            yield return (same && Math.Abs(after - before) < before * 0.05,
                $"the Volume lane survives save and reopen and sounds the same (×{after:0.000}, before ×{before:0.000})");
        }
    }
}
