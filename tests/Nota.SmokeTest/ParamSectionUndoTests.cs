// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Undo for device parameters and arrangement sections (specs/016-device-param-section-undo):
// a parameter drag is one exact step on an effect, a MIDI effect and the instrument; the
// automation-write touch every card sends opens it; parameter, note and section steps share one
// ordered history; playback and loads add none; sections live in the project, undo and redo,
// survive save / load and migrate from the old sidecar; MIDI Learn and MCP each make one step.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --paramundo`.

using Nota.Engine;
using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class ParamSectionUndoTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in Gestures()) yield return r;
        foreach (var r in Touches()) yield return r;
        foreach (var r in OneHistory()) yield return r;
        foreach (var r in NotEdits()) yield return r;
        foreach (var r in Sections()) yield return r;
        foreach (var r in SectionFiles()) yield return r;
        foreach (var r in Sources()) yield return r;
    }

    private const int Eq8 = 0, Reverb = 2;

    // ---- G1, G2: value gestures on the three parameter kinds ----------------------------

    private static IEnumerable<(bool, string)> Gestures()
    {
        using var eng = new Nota.Engine.Engine();
        int t = eng.Tracks.AddInstrument().Id;
        int d = eng.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Reverb) ?? -1;
        int m = eng.Tracks.FindById(t)?.Devices.AddMidiEffect(0) ?? -1;   // Nota Arp
        yield return (d >= 0 && m >= 0 && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameterCount(d) ?? 0) > 1 && (eng.Tracks.FindById(t)?.Devices.GetMidiEffectParameterCount(m) ?? 0) > 1
                      && (eng.Tracks.FindById(t)?.Devices.GetPluginParameterCount(-1) ?? 0) > 1, "param undo: test track has an effect, a MIDI effect and an instrument");
        eng.History.Clear();

        eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 0.123f);   // a plain set: never a step
        yield return (!eng.History.CanUndo, "param undo: a plain parameter set makes no step");

        // G1 on an audio effect: 50 values, one step, exact both ways.
        float start = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0;
        int h = eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.DeviceParameter(t, d, 1));
        for (int i = 1; i <= 50; i++) eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 0.2f + i * 0.0119f);
        float last = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0;
        eng.Mixer.EndMixGesture(h);
        bool one = eng.History.CanUndo;
        eng.History.Undo();
        bool back = (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) == start && !eng.History.CanUndo;
        eng.History.Redo();
        yield return (h > 0 && one && back && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) == last,
            $"param undo: a 50-value effect drag is one step, undo → exactly {start}, redo → exactly {last}");

        // G1 on a MIDI effect.
        eng.History.Clear();
        float m0 = eng.Tracks.FindById(t)?.Devices.GetMidiEffectParameter(m, 3) ?? 0;
        Gesture(eng, Nota.Engine.MixGestureTarget.MidiDeviceParameter(t, m, 3), () => eng.Tracks.FindById(t)?.Devices.SetMidiEffectParameter(m, 3, m0 == 0.75f ? 0.25f : 0.75f));
        float m1 = eng.Tracks.FindById(t)?.Devices.GetMidiEffectParameter(m, 3) ?? 0;
        eng.History.Undo(); bool mBack = (eng.Tracks.FindById(t)?.Devices.GetMidiEffectParameter(m, 3) ?? 0) == m0 && !eng.History.CanUndo;
        eng.History.Redo();
        yield return (mBack && (eng.Tracks.FindById(t)?.Devices.GetMidiEffectParameter(m, 3) ?? 0) == m1 && m1 != m0, "param undo: a MIDI effect parameter undoes and redoes exactly");

        // G1 on the instrument (normalized, device -1).
        eng.History.Clear();
        float p0 = eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, 1) ?? 0;
        float pWant = p0 > 0.5f ? 0.1f : 0.9f;
        Gesture(eng, Nota.Engine.MixGestureTarget.PluginParameter(t, -1, 1), () => eng.Tracks.FindById(t)!.Devices.SetPluginParameter(-1, 1, pWant));
        float p1 = eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, 1) ?? 0;
        eng.History.Undo(); bool pBack = (eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, 1) ?? 0) == p0 && !eng.History.CanUndo;
        eng.History.Redo();
        yield return (pBack && (eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, 1) ?? 0) == p1 && p1 != p0, $"param undo: an instrument parameter undoes and redoes exactly ({p0} ↔ {p1})");

        // G2: no change, or a drag back to the start, is no step.
        eng.History.Clear();
        eng.Mixer.EndMixGesture(eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.DeviceParameter(t, d, 1)));
        float s0 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0;
        Gesture(eng, Nota.Engine.MixGestureTarget.DeviceParameter(t, d, 1), () => { eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 0.9f); eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, s0); });
        yield return (!eng.History.CanUndo, "param undo: a gesture without a net change makes no step");

        // A target that doesn't exist is refused.
        yield return (eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.DeviceParameter(t, 99, 0)) == 0 && eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.DeviceParameter(t, d, 9999)) == 0
                      && eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.MidiDeviceParameter(t, 99, 0)) == 0 && eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.PluginParameter(t, 5, 0)) == 0,
            "param undo: a gesture on a missing device or parameter is refused");

        // Several parameters in one step (an A/B switch), also past one gesture's 64 targets.
        eng.History.Clear();
        int pc = eng.Tracks.FindById(t)?.Devices.GetPluginParameterCount(-1) ?? 0;
        var before = Enumerable.Range(0, pc).Select(i => eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, i) ?? 0).ToArray();
        MixEdit.Step(eng.Mixer, eng.History, () => { for (int i = 0; i < pc; i++) eng.Tracks.FindById(t)!.Devices.SetPluginParameter(-1, i, before[i] > 0.5f ? 0.2f : 0.8f); },
            Enumerable.Range(0, pc).Select(i => Nota.Engine.MixGestureTarget.PluginParameter(t, -1, i)).ToArray());
        eng.History.Undo();
        bool all = Enumerable.Range(0, pc).All(i => (eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, i) ?? 0) == before[i]);
        yield return (all && !eng.History.CanUndo, $"param undo: setting all {pc} instrument parameters at once is one step");
    }

    // ---- G3, G7: the automation-write touch opens the gesture ----------------------------

    private static IEnumerable<(bool, string)> Touches()
    {
        var buf = new float[512 * 2];
        using var eng = new Nota.Engine.Engine();
        eng.Transport.SetBpm(120);
        int t = eng.Tracks.AddInstrument().Id;
        int d = eng.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Reverb) ?? -1;
        int m = eng.Tracks.FindById(t)?.Devices.AddMidiEffect(0) ?? -1;
        eng.History.Clear();

        // G3: an unlatched touch on each kind is one step.
        float v0 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 2) ?? 0;
        eng.Automation.BeginWrite(eng.Tracks.FindById(t)!, AutomationTarget.DeviceParameter, d, 2, "");
        for (int i = 0; i < 20; i++) eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 2, 0.1f + i * 0.03f);
        eng.Automation.EndWrite(eng.Tracks.FindById(t)!, AutomationTarget.DeviceParameter, d, 2, "");
        eng.History.Undo();
        yield return ((eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 2) ?? 0) == v0 && !eng.History.CanUndo, "param undo: a knob touch (automation write) on an effect is one step");

        string pid = eng.Tracks.FindById(t)?.Devices.GetPluginParameterId(-1, 2) ?? "";
        float i0 = eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, 2) ?? 0;
        eng.Automation.BeginWrite(eng.Tracks.FindById(t)!, AutomationTarget.PluginParameter, -1, -1, pid);
        eng.Tracks.FindById(t)!.Devices.SetPluginParameter(-1, 2, i0 > 0.5f ? 0.05f : 0.95f);
        eng.Automation.EndWrite(eng.Tracks.FindById(t)!, AutomationTarget.PluginParameter, -1, -1, pid);
        bool iStep = eng.History.CanUndo;
        eng.History.Undo();
        yield return (iStep && (eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, 2) ?? 0) == i0 && !eng.History.CanUndo, "param undo: a knob touch on the instrument is one step");

        float a0 = eng.Tracks.FindById(t)?.Devices.GetMidiEffectParameter(m, 3) ?? 0;
        eng.Automation.BeginWrite(eng.Tracks.FindById(t)!, AutomationTarget.MidiEffectParameter, m, 3, "");
        eng.Tracks.FindById(t)?.Devices.SetMidiEffectParameter(m, 3, a0 == 0.6f ? 0.3f : 0.6f);
        eng.Automation.EndWrite(eng.Tracks.FindById(t)!, AutomationTarget.MidiEffectParameter, m, 3, "");
        bool aStep = eng.History.CanUndo;
        eng.History.Undo();
        yield return (aStep && (eng.Tracks.FindById(t)?.Devices.GetMidiEffectParameter(m, 3) ?? 0) == a0 && !eng.History.CanUndo, "param undo: a knob touch on a MIDI effect is one step");

        // A latched (hardware) write opens nothing: its source makes the step.
        eng.Automation.BeginWrite(eng.Tracks.FindById(t)!, AutomationTarget.DeviceParameter, d, 2, "", latch: true);
        eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 2, 0.77f);
        eng.Automation.EndWrite(eng.Tracks.FindById(t)!, AutomationTarget.DeviceParameter, d, 2, "");
        yield return (!eng.History.CanUndo, "param undo: a latched automation write makes no step of its own");

        // A gesture the caller already holds and the touch on top of it are still one step.
        eng.History.Clear();
        float n0 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 2) ?? 0;
        int h = eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.DeviceParameter(t, d, 2));
        eng.Automation.BeginWrite(eng.Tracks.FindById(t)!, AutomationTarget.DeviceParameter, d, 2, "");
        eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 2, 0.31f);
        eng.Automation.EndWrite(eng.Tracks.FindById(t)!, AutomationTarget.DeviceParameter, d, 2, "");
        eng.Mixer.EndMixGesture(h);
        eng.History.Undo();
        bool nestedOne = (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 2) ?? 0) == n0;
        yield return (nestedOne, $"param undo: an outer gesture plus the touch undo together in one go ({eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 2) ?? 0}, want {n0})");

        // G7: recording a touch — the lane it creates and the value are one step.
        eng.History.Clear();
        float r0 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 2) ?? 0;
        int lanes0 = eng.Tracks.FindById(t)?.Automation.Count ?? 0;
        eng.Automation.IsRecording = true;
        eng.Transport.Seek(0); eng.Transport.Play();
        eng.Automation.BeginWrite(eng.Tracks.FindById(t)!, AutomationTarget.DeviceParameter, d, 2, "");
        for (int i = 0; i < 40; i++) { eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 2, 0.2f + i * 0.01f); eng.RenderOffline(buf, 512, 48000); }
        eng.Automation.EndWrite(eng.Tracks.FindById(t)!, AutomationTarget.DeviceParameter, d, 2, "");
        eng.Transport.Stop();
        eng.Automation.IsRecording = false;
        int lanes1 = eng.Tracks.FindById(t)?.Automation.Count ?? 0;
        float r1 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 2) ?? 0;
        eng.History.Undo();
        bool undone = (eng.Tracks.FindById(t)?.Automation.Count ?? 0) == lanes0 && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 2) ?? 0) == r0 && !eng.History.CanUndo;
        eng.History.Redo();
        yield return (lanes1 > lanes0 && undone && (eng.Tracks.FindById(t)?.Automation.Count ?? 0) == lanes1 && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 2) ?? 0) == r1,
            $"param undo: a recorded touch — lane and value — undoes and redoes as one step ({lanes0}→{lanes1} lanes)");
    }

    // ---- G4, G5: one ordered history with notes, sections and structure ------------------

    private static IEnumerable<(bool, string)> OneHistory()
    {
        using var eng = new Nota.Engine.Engine();
        int t = eng.Tracks.AddInstrument().Id;
        int d = eng.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Reverb) ?? -1;
        int c = eng.Tracks.FindById(t)!.Clips.AddMidi(0, 4);
        eng.History.Clear();

        // notes → knob → section → knob, then undo each in reverse (#30's report: undo skipped the knob).
        var notes1 = new[] { new Nota.Engine.MidiNote(60, 0, 1, 0.8f) };
        eng.Tracks.FindById(t)!.Clips.SetNotes(c, notes1);
        float k0 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0;
        Gesture(eng, Nota.Engine.MixGestureTarget.DeviceParameter(t, d, 1), () => eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 0.33f));
        eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(0, 16, "Intro") });
        Gesture(eng, Nota.Engine.MixGestureTarget.DeviceParameter(t, d, 1), () => eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 0.66f));

        eng.History.Undo(); bool s3 = (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) == 0.33f && eng.Transport.GetSections().Count == 1 && Notes(eng, t, c) == 1;
        eng.History.Undo(); bool s2 = eng.Transport.GetSections().Count == 0 && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) == 0.33f && Notes(eng, t, c) == 1;
        eng.History.Undo(); bool s1 = (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) == k0 && Notes(eng, t, c) == 1;
        eng.History.Undo(); bool s0 = Notes(eng, t, c) == 0 && !eng.History.CanUndo;
        yield return (s3 && s2 && s1 && s0, $"param undo: note, knob, section, knob undo in reverse order ({s3},{s2},{s1},{s0})");
        eng.History.Redo(); eng.History.Redo(); eng.History.Redo(); eng.History.Redo();
        yield return (Notes(eng, t, c) == 1 && eng.Transport.GetSections().Count == 1 && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) == 0.66f && !eng.History.CanRedo,
            "param undo: …and redo replays them in order");

        // G5: a device removed mid-gesture: the removal is the only step.
        eng.History.Clear();
        int d2 = eng.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Eq8) ?? -1;
        eng.History.Clear();
        int h = eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.DeviceParameter(t, d2, 1));
        eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d2, 1, 0.4f);
        eng.Tracks.FindById(t)!.Devices.RemoveAudioEffectOrThrow(d2);
        eng.Mixer.EndMixGesture(h);
        eng.History.Undo();
        yield return ((eng.Tracks.FindById(t)?.Devices.AudioEffectCount ?? 0) == 2 && !eng.History.CanUndo, "param undo: a device removed mid-gesture leaves only the removal step");

        // Knob, then remove the device: undo brings the device back, then its value.
        eng.History.Clear();
        float e0 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d2, 1) ?? 0;
        Gesture(eng, Nota.Engine.MixGestureTarget.DeviceParameter(t, d2, 1), () => eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d2, 1, e0 == 0.25f ? 0.75f : 0.25f));
        float e1 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d2, 1) ?? 0;
        eng.Tracks.FindById(t)!.Devices.RemoveAudioEffectOrThrow(d2);
        eng.History.Undo(); bool devBack = (eng.Tracks.FindById(t)?.Devices.AudioEffectCount ?? 0) == 2 && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d2, 1) ?? 0) == e1;
        eng.History.Undo();
        yield return (devBack && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d2, 1) ?? 0) == e0, "param undo: undo restores a removed device, then its value");

        // Steps on two tracks, then one of the tracks removed: each undoes in its turn.
        eng.History.Clear();
        int t2 = eng.Tracks.AddAudio().Id;
        int d3 = eng.Tracks.FindById(t2)?.Devices.AddAudioEffectIndex(Eq8) ?? -1;
        eng.History.Clear();
        Gesture(eng, Nota.Engine.MixGestureTarget.DeviceParameter(t, d, 1), () => eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 0.1f));
        Gesture(eng, Nota.Engine.MixGestureTarget.DeviceParameter(t2, d3, 1), () => eng.Tracks.FindById(t2)!.Devices.SetAudioEffectParameter(d3, 1, (eng.Tracks.FindById(t2)?.Devices.GetAudioEffectParameter(d3, 1) ?? 0) == 0.5f ? 0.2f : 0.5f));
        eng.Tracks.Remove(eng.Tracks.FindById(t2)!);
        eng.History.Undo();                       // the removal
        eng.History.Undo();                       // t2's value
        eng.History.Undo();                       // t's value
        yield return ((eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) == 0.66f && !eng.History.CanUndo, "param undo: steps on two tracks and a removal undo in order");
    }

    // ---- G6 and loads: no steps ---------------------------------------------------------

    private static IEnumerable<(bool, string)> NotEdits()
    {
        var buf = new float[512 * 2];
        using (var eng = new Nota.Engine.Engine())
        {
            eng.Transport.SetBpm(120);
            int t = eng.Tracks.AddInstrument().Id;
            int d = eng.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Reverb) ?? -1;
            int lane = eng.Tracks.FindById(t)?.Automation.Add(AutomationTarget.DeviceParameter, d, 1) ?? -1;
            eng.Tracks.FindById(t)!.Automation.SetPoints(lane, new[] { new AutomationPoint(0, 0.1f), new AutomationPoint(8, 0.9f) });
            eng.History.Clear();
            float a = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0;
            eng.Transport.Seek(0); eng.Transport.Play();
            for (int i = 0; i < 200; i++) eng.RenderOffline(buf, 512, 48000);
            eng.Transport.Stop();
            yield return (!eng.History.CanUndo && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) != a,
                $"param undo: automation playback moves a device parameter ({a} → {eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0}) and adds no step");
        }

        using (var eng = new Nota.Engine.Engine())
        {
            ProjectTemplate.ApplyDefault(eng.Tracks, eng.Mixer, eng.History);
            int t = eng.Tracks.AddInstrument().Id;
            int d = eng.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Reverb) ?? -1;
            eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 0.42f);
            eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(0, 8, "A") });
            string dir = TempDir();
            try
            {
                eng.ProjectStore().Save(new TransportState(120, 1, false, false), dir);
                using var e2 = new Nota.Engine.Engine();
                e2.ProjectStore().Load(dir);
                // Loading replays the tracks through edit ops, which the history keeps; the sections
                // are the baseline under all of them, so no undo after a load takes them away.
                bool kept = e2.Transport.GetSections().Count == 1;
                for (int i = 0; i < 300 && e2.History.CanUndo; i++) { e2.History.Undo(); kept &= e2.Transport.GetSections().Count == 1; }
                yield return (kept, "param undo: undoing after a load never removes the loaded sections");
            }
            finally { Cleanup(dir); }
        }
    }

    // ---- US3: sections as project data ---------------------------------------------------

    private static IEnumerable<(bool, string)> Sections()
    {
        using var eng = new Nota.Engine.Engine();
        yield return (eng.Transport.GetSections().Count == 0, "sections: a new engine has none");
        eng.History.Clear();

        // create → rename → move → resize → duplicate → delete, each one step.
        var steps = new List<Nota.Engine.ArrangementSection[]>
        {
            new[] { new Nota.Engine.ArrangementSection(0, 16, "Section 1") },
            new[] { new Nota.Engine.ArrangementSection(0, 16, "Intro") },
            new[] { new Nota.Engine.ArrangementSection(8, 16, "Intro") },
            new[] { new Nota.Engine.ArrangementSection(8, 32, "Intro") },
            new[] { new Nota.Engine.ArrangementSection(8, 32, "Intro"), new Nota.Engine.ArrangementSection(40, 32, "Intro") },
            new[] { new Nota.Engine.ArrangementSection(40, 32, "Intro") },
        };
        foreach (var s in steps) eng.Transport.SetSections(s);
        bool atEnd = Same(eng.Transport.GetSections(), steps[^1]);
        bool reverse = true;
        for (int i = steps.Count - 2; i >= 0; i--) { eng.History.Undo(); reverse &= Same(eng.Transport.GetSections(), steps[i]); }
        eng.History.Undo(); reverse &= eng.Transport.GetSections().Count == 0 && !eng.History.CanUndo;
        yield return (atEnd && reverse, "sections: create, rename, move, resize, duplicate and delete undo one at a time");
        bool forward = true;
        foreach (var s in steps) { eng.History.Redo(); forward &= Same(eng.Transport.GetSections(), s); }
        yield return (forward && !eng.History.CanRedo, "sections: …and redo replays them");

        // The same list again is no step; the engine normalises what it is given.
        eng.History.Clear();
        eng.Transport.SetSections(steps[^1]);
        yield return (!eng.History.CanUndo, "sections: setting the same list makes no step");
        eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(32, 8, "B"), new Nota.Engine.ArrangementSection(-4, 8, "A"), new Nota.Engine.ArrangementSection(4, 0, "empty"), new Nota.Engine.ArrangementSection(8, double.NaN, "nan") });
        var norm = eng.Transport.GetSections();
        yield return (norm.Count == 2 && norm[0] == new Nota.Engine.ArrangementSection(0, 8, "A") && norm[1] == new Nota.Engine.ArrangementSection(32, 8, "B"),
            $"sections: stored sorted, start clamped to 0, empty spans dropped ({string.Join("; ", norm)})");

        // UTF-8 names survive the boundary.
        eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(0, 4, "Куплет · drop ✦") });
        yield return (eng.Transport.GetSections().Count == 1 && eng.Transport.GetSections()[0].Name == "Куплет · drop ✦", "sections: a non-ASCII name round-trips");

        // A load-style set (checkpoint off) is no step; reset clears them.
        eng.History.Clear();
        eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(0, 4, "x") }, checkpoint: false);
        bool noStep = !eng.History.CanUndo && eng.Transport.GetSections().Count == 1;
        eng.Reset();
        yield return (noStep && eng.Transport.GetSections().Count == 0, "sections: a baseline set makes no step and reset clears them");

        // Sections survive edits that publish a new graph (a track add) and undo of those edits.
        eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(0, 4, "keep") }, checkpoint: false);
        eng.History.Clear();
        int t = eng.Tracks.AddAudio().Id;
        eng.Tracks.FindById(t)?.Name = "x";
        eng.History.Undo();
        yield return (eng.Transport.GetSections().Count == 1 && eng.Transport.GetSections()[0].Name == "keep", "sections: structural edits and their undo keep the sections");
    }

    private static IEnumerable<(bool, string)> SectionFiles()
    {
        // Save → load keeps them; the manifest holds them.
        string dir = TempDir();
        try
        {
            using var eng = new Nota.Engine.Engine();
            ProjectTemplate.ApplyDefault(eng.Tracks, eng.Mixer, eng.History);
            var want = new[] { new Nota.Engine.ArrangementSection(0, 16, "Intro"), new Nota.Engine.ArrangementSection(16, 32, "Verse") };
            eng.Transport.SetSections(want);
            eng.ProjectStore().Save(new TransportState(120, 1, false, false), dir);
            var json = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "project.json")))!;
            bool inManifest = json["sections"] is JsonArray arr && arr.Count == 2;
            using var e2 = new Nota.Engine.Engine();
            e2.ProjectStore().Load(dir);
            yield return (inManifest && Same(e2.Transport.GetSections(), want), "sections: saved in project.json and loaded back");

            // An older bundle: no `sections` member, a sections.json sidecar → migrated, and the
            // next save drops the sidecar.
            json.AsObject().Remove("sections");
            File.WriteAllText(Path.Combine(dir, "project.json"), json.ToJsonString());
            File.WriteAllText(Path.Combine(dir, ProjectService.LegacySectionsSidecar),
                "[{\"Start\":4,\"Length\":8,\"Name\":\"Old\"},{\"Start\":12,\"Length\":0,\"Name\":\"bad\"}]");
            using var e3 = new Nota.Engine.Engine();
            e3.ProjectStore().Load(dir);
            bool migrated = e3.Transport.GetSections().Count == 1 && e3.Transport.GetSections()[0] == new Nota.Engine.ArrangementSection(4, 8, "Old");
            e3.ProjectStore().Save(new TransportState(120, 1, false, false), dir);
            bool sidecarGone = !File.Exists(Path.Combine(dir, ProjectService.LegacySectionsSidecar));
            using var e4 = new Nota.Engine.Engine();
            e4.ProjectStore().Load(dir);
            yield return (migrated && sidecarGone && e4.Transport.GetSections().Count == 1, "sections: an older project's sidecar is read once and removed on save");

            // A corrupt sidecar is no sections, not a failed load.
            json = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "project.json")))!;
            json.AsObject().Remove("sections");
            File.WriteAllText(Path.Combine(dir, "project.json"), json.ToJsonString());
            File.WriteAllText(Path.Combine(dir, ProjectService.LegacySectionsSidecar), "{not json");
            using var e5 = new Nota.Engine.Engine();
            e5.ProjectStore().Load(dir);
            yield return (e5.Transport.GetSections().Count == 0, "sections: a corrupt sidecar loads as none");
        }
        finally { Cleanup(dir); }
    }

    // ---- US4: MIDI Learn movement and MCP -------------------------------------------------

    private static IEnumerable<(bool, string)> Sources()
    {
        using var eng = new Nota.Engine.Engine();
        int t = eng.Tracks.AddInstrument().Id;
        int d = eng.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Eq8) ?? -1;
        eng.History.Clear();

        // A controller knob on a device parameter: one step per movement.
        float c0 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 3) ?? 0;
        var knob = new MixMovement(eng.Mixer, Nota.Engine.MixGestureTarget.DeviceParameter(t, d, 3), TimeSpan.FromSeconds(1));
        knob.Touch(() => eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 3, 0.3f), 0);
        knob.Touch(() => eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 3, 0.35f), 400);
        knob.Poll(1400);
        knob.Touch(() => eng.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 3, 0.6f), 3000);
        knob.Poll(4100);
        eng.History.Undo(); bool first = (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 3) ?? 0) == 0.35f;
        eng.History.Undo();
        yield return (first && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 3) ?? 0) == c0 && !eng.History.CanUndo,
            "param undo: two controller movements on a device parameter are two steps");

        // MCP: the plain parameter tools and a multi-field device tool are one step each.
        var dev = new Nota.Mcp.Tools.DeviceTools(eng.Tracks, eng.Mixer, eng.History, new SyncDispatch(), new NoRefresh());
        var plug = new Nota.Mcp.Tools.InstrumentTools(eng.Tracks, eng.Mixer, eng.Audio, eng.History, new SyncDispatch(), new NoRefresh());
        eng.History.Clear();
        float q0 = eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0;
        dev.SetDeviceParam(t, d, 1, q0 == 0.4f ? 0.6f : 0.4f).GetAwaiter().GetResult();
        float i0 = eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, 1) ?? 0;
        plug.SetInstrumentParam(t, 1, i0 > 0.5f ? 0.2f : 0.8f).GetAwaiter().GetResult();
        eng.History.Undo(); bool instBack = (eng.Tracks.FindById(t)?.Devices.GetPluginParameter(-1, 1) ?? 0) == i0 && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) != q0;
        eng.History.Undo();
        yield return (instBack && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 1) ?? 0) == q0 && !eng.History.CanUndo,
            "param undo: MCP set_device_param and set_instrument_param are one step each");

        eng.History.Clear();
        var bandBefore = Enumerable.Range(0, 5).Select(i => eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 5 + i) ?? 0).ToArray();
        dev.SetEq8Band(t, d, 2, on: true, freqHz: 1234, gainDb: 4.5, q: 2).GetAwaiter().GetResult();
        bool changed = Enumerable.Range(0, 5).Any(i => (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 5 + i) ?? 0) != bandBefore[i]);
        eng.History.Undo();
        bool bandBack = Enumerable.Range(0, 5).All(i => (eng.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(d, 5 + i) ?? 0) == bandBefore[i]);
        yield return (changed && bandBack && !eng.History.CanUndo, "param undo: MCP set_eq8_band (four fields) is one step");

        // MCP sections round-trip, one step.
        var proj = new Nota.Mcp.Tools.ProjectTools(eng.Tracks, eng.Transport, eng.History, new SyncDispatch(), new NoRefresh());
        eng.History.Clear();
        var stored = proj.SetSections(new[] { new Nota.Mcp.Tools.ProjectTools.Section(16, 8, "Drop"), new Nota.Mcp.Tools.ProjectTools.Section(0, 16, "Build") })
            .GetAwaiter().GetResult();
        var listed = proj.ListSections().GetAwaiter().GetResult();
        bool ok = stored.Length == 2 && stored[0].Name == "Build" && listed.SequenceEqual(stored);
        eng.History.Undo();
        yield return (ok && eng.Transport.GetSections().Count == 0 && !eng.History.CanUndo, "sections: MCP set_sections / list_sections round-trip as one step");
    }

    // ---- helpers ------------------------------------------------------------------------

    private static void Gesture(Nota.Engine.Engine e, Nota.Engine.MixGestureTarget t, Action set)
    {
        int h = e.Mixer.BeginMixGesture(t);
        set();
        e.Mixer.EndMixGesture(h);
    }

    private static int Notes(Nota.Engine.Engine e, int t, int c) => e.Tracks.FindById(t)!.Clips.GetNotes(c).Length;

    private static bool Same(IReadOnlyList<Nota.Engine.ArrangementSection> a, IReadOnlyList<Nota.Engine.ArrangementSection> b) => a.Count == b.Count && a.SequenceEqual(b);

    private static string TempDir() => Path.Combine(Path.GetTempPath(), "nota-paramundo-" + Guid.NewGuid().ToString("N"));

    private static void Cleanup(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
    }
}
