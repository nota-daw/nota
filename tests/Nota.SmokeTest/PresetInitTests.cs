// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Init in the preset list (#57): after a factory preset, ResetInPlace puts every parameter of a
// built-in instrument, audio effect or MIDI effect back to its default, as on a freshly added
// device, and keeps the card size (the instrument's view param, a MIDI effect's "View").
// Nota Mosaic (#165): Init also empties its program, back to a fresh Mosaic, in one undo step.

using Nota.Application;
using Nota.Application.Mosaic;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class PresetInitTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        var cat = new FactoryPresetCatalog();
        using var e = new Nota.Engine.Engine();
        var samples = new SampleProvenance(e.Tracks);

        // ---- instrument: Nota Synth after a factory preset ---------------------------------
        var track = e.Tracks.AddInstrument();
        track.Devices.SetInstrument(0);
        int pc = track.Devices.GetPluginParameterCount(-1);
        int view = InstrumentView.Index(track.Devices);
        var preset = cat.All().First(p => p.IsInstrument && p.BuiltinKind == 0 && p.DisplayName == "Warm Pad");
        yield return (cat.ApplyInPlace(track, e.History, samples, preset.Id, -1).Length == 0, "a Synth factory preset applies in place");
        int moved = Enumerable.Range(0, pc).Count(i => i != view && Math.Abs(track.Devices.GetPluginParameter(-1, i) - track.Devices.GetInstrumentParameterDefault(i)) > 1e-4);
        if (view >= 0) track.Devices.SetPluginParameter(-1, view, 1f - track.Devices.GetInstrumentParameterDefault(view));   // the other card size
        float viewBefore = view >= 0 ? track.Devices.GetPluginParameter(-1, view) : 0f;
        yield return (cat.ResetInPlace(track, e.History, samples, -1, midiEffect: false).Length == 0, "Init on the instrument reports no warning");
        int off = Enumerable.Range(0, pc).Count(i => i != view && Math.Abs(track.Devices.GetPluginParameter(-1, i) - track.Devices.GetInstrumentParameterDefault(i)) > 1e-4);
        yield return (moved > 0 && off == 0, $"Init puts every Synth param back to its default ({moved} moved by the preset, {off} left off)");
        yield return (view < 0 || Math.Abs(track.Devices.GetPluginParameter(-1, view) - viewBefore) < 1e-6, "Init keeps the instrument card's size");

        // ---- audio effect: a Delay after a factory preset ----------------------------------
        int d = track.Devices.AddAudioEffectIndex(3);
        var fx = cat.All().First(p => !p.IsInstrument && !p.IsMidiEffect && p.BuiltinKind == 3);
        cat.ApplyInPlace(track, e.History, samples, fx.Id, d);
        int dc = track.Devices.GetAudioEffectParameterCount(d);
        int fxMoved = Enumerable.Range(0, dc).Count(i => Math.Abs(track.Devices.GetAudioEffectParameter(d, i) - track.Devices.GetAudioEffectParameterDefault(d, i)) > 1e-4);
        cat.ResetInPlace(track, e.History, samples, d, midiEffect: false);
        int fxOff = Enumerable.Range(0, dc).Count(i => Math.Abs(track.Devices.GetAudioEffectParameter(d, i) - track.Devices.GetAudioEffectParameterDefault(d, i)) > 1e-4);
        yield return (fxMoved > 0 && fxOff == 0, $"Init puts every Delay param back to its default ({fxMoved} moved by \"{fx.DisplayName}\", {fxOff} left off)");

        // A pre-macro Prism preset must clear the strength/time/trim left by a previous sound.
        int prism = track.Devices.AddAudioEffectIndex(21);
        float Read(int i) => track.Devices.GetAudioEffectParameter(prism, i);
        void Set(int i, float value) => track.Devices.SetAudioEffectParameter(prism, i, value);
        const int firstMacro = 53, prismView = 52;
        var old = new PresetDocument { Type = "builtin-effect", BuiltinKind = 21, Params = Enumerable.Range(0, firstMacro).Select(Read).ToArray() };
        Set(prismView, 1);
        float[] edits = [0.2f, 0.3f, 0.4f, 0.6f];
        for (int i = 0; i < edits.Length; ++i) Set(firstMacro + i, edits[i]);
        var saved = PresetService.Capture(track, e.Audio, samples, prism, "Edited Prism")!;
        bool Neutral() => Read(53) == 0.5f && Read(54) == 1 && Read(55) == 1 && Read(56) == 0.5f;
        yield return (PresetService.ApplyInPlace(old, track, e.History, samples, prism) == "" && Neutral() && Read(prismView) == 1,
            "a positional Prism preset resets the new controls and keeps the card size");
        yield return (PresetService.ApplyInPlace(saved, track, e.History, samples, prism) == "" &&
            Enumerable.Range(firstMacro, edits.Length).Select(Read).SequenceEqual(edits), "Prism saves and restores all four appended controls by name");
        yield return (cat.ApplyInPlace(track, e.History, samples, "prism/Upward Squash", prism) == "" && Neutral() && Read(12) == 0.65f,
            "Upward Squash keeps its original mix and resets the new controls");
        yield return (cat.ApplyInPlace(track, e.History, samples, "prism/OTT", prism) == "" && Read(0) == 1 && Read(12) == 1 &&
            Read(8) == 1 && Read(prismView) == 1, "OTT loads at full depth and mix with soft clip and preserves the compact card");

        // ---- MIDI effect: every param but View --------------------------------------------
        int m = track.Devices.AddMidiEffect(0);
        int mc = track.Devices.GetMidiEffectParameterCount(m);
        int mView = Enumerable.Range(0, mc).FirstOrDefault(i => track.Devices.GetMidiEffectParameterName(m, i) == "View", -1);
        for (int i = 0; i < mc; i++)
        {
            float def = track.Devices.GetMidiEffectParameterDefault(m, i);
            track.Devices.SetMidiEffectParameter(m, i, def == 0f ? 1f : 0f);
        }
        float mViewBefore = mView >= 0 ? track.Devices.GetMidiEffectParameter(m, mView) : 0f;
        cat.ResetInPlace(track, e.History, samples, m, midiEffect: true);
        int mOff = Enumerable.Range(0, mc).Count(i => i != mView && Math.Abs(track.Devices.GetMidiEffectParameter(m, i) - track.Devices.GetMidiEffectParameterDefault(m, i)) > 1e-4);
        yield return (mc > 0 && mOff == 0, $"Init puts every MIDI effect param back to its default ({mOff} of {mc} left off)");
        yield return (mView < 0 || Math.Abs(track.Devices.GetMidiEffectParameter(m, mView) - mViewBefore) < 1e-6, "Init keeps the MIDI effect card's size (View)");

        // ---- Nota Mosaic: its sound is the program, so Init empties it (#165) ---------------
        var msTrack = e.Tracks.AddInstrument();
        msTrack.Devices.SetInstrument(MosaicModel.Kind);
        int msc = msTrack.Devices.GetPluginParameterCount(-1), msView = InstrumentView.Index(msTrack.Devices);
        msTrack.SetMosaicProgram(new MosaicProgram { Name = "Test Piano", SourceKind = "files" }.Serialize());
        for (int i = 0; i < msc; i++)
            if (i != msView) msTrack.Devices.SetPluginParameter(-1, i, msTrack.Devices.GetInstrumentParameterDefault(i) < 0.5f ? 0.9f : 0.1f);
        bool held = msTrack.GetMosaicProgram().Length > 0;
        yield return (cat.ResetInPlace(msTrack, e.History, samples, -1, midiEffect: false).Length == 0, "Init on Mosaic reports no warning");
        int msOff = Enumerable.Range(0, msc).Count(i => i != msView && Math.Abs(msTrack.Devices.GetPluginParameter(-1, i) - msTrack.Devices.GetInstrumentParameterDefault(i)) > 1e-4);
        yield return (held && msTrack.GetMosaicProgram().Length == 0 && msOff == 0,
            $"Init empties Mosaic's program and resets its params (program held before: {held}, {msOff} params left off)");
        yield return (e.History.Undo() && MosaicProgram.Parse(msTrack.GetMosaicProgram()).Name == "Test Piano", "undo brings Mosaic's program back");
    }
}
