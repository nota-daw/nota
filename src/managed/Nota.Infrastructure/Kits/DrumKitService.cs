// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// IDrumKits over the code-defined kit catalog: renders a kit's one-shots on demand
// (KitLibrary) and assembles a Drum Rack from them — one Sampler chain per pad, with
// the pad's trigger note, choke group, pan, gain, name and effects (KitFx), plus the
// kit's swing, humanize and macros (KitMacros). Loading a kit is an ordinary sequence of engine calls, so the
// result is an ordinary Drum Rack the user can take apart pad by pad.
//
// The same kits load into Nota Rhythm: each of its eight voices takes the kit's pad on the
// voice's own MIDI note (Kick 36, Snare 38, Clap 39, Rim 37, the hats 42 / 46, Tom 45) and
// a percussion pad for Perc, with that pad's effects on the voice's insert chain — so a
// kit sounds the same in either instrument.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nota.Application;
using Nota.Infrastructure.Kits;
using Nota.Application.Localization;

using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.Infrastructure;

public sealed class DrumKitService : IDrumKits
{
    public string Root => KitLibrary.Root;

    public string DefaultRhythmKit => "kompakt";

    public IReadOnlyList<DrumKitInfo> All()
    {
        var list = new List<DrumKitInfo>(KitCatalog.All.Count);
        foreach (var k in KitCatalog.All) list.Add(new DrumKitInfo(k.Id, k.Name, k.Blurb, k.Pads.Count));
        return list;
    }

    public string FolderOf(string id)
    {
        var kit = KitCatalog.ById(id);
        return kit is null ? "" : KitLibrary.DirOf(kit);
    }

    public bool IsRendered(string id)
    {
        var kit = KitCatalog.ById(id);
        return kit is not null && KitLibrary.IsRendered(kit);
    }

    public int EnsureRendered(string id = "")
    {
        if (string.IsNullOrEmpty(id)) return KitLibrary.EnsureAll();
        var kit = KitCatalog.ById(id);
        return kit is null ? 0 : KitLibrary.Ensure(kit);
    }

    public int CreateTrack(TrackCollection tracks, EditHistory history, SampleProvenance samples, string id, out string warning)
    {
        var kit = KitCatalog.ById(id);
        if (kit is null) { warning = Loc.T("kits.drum_kit.unknown_drum_kit"); return -1; }
        history.BeginGroup();
        try
        {
            Track track;
            try { track = tracks.AddInstrument(InstrumentKind.DrumRack); }
            catch (InvalidOperationException) { warning = Loc.T("kits.drum_kit.couldnt_create_a_drum_rack"); return -1; }
            Fill(track.Devices.EffectRackAt(-1), samples, kit, out warning);
            return track.Id;
        }
        finally { history.EndGroup(); }
    }

    public int CreateRhythmTrack(TrackCollection tracks, SampleProvenance samples, string id, out string warning)
    {
        var kit = KitCatalog.ById(id);
        if (kit is null) { warning = Loc.T("kits.drum_kit.unknown_drum_kit"); return -1; }
        Track track;
        try { track = tracks.AddInstrument(InstrumentKind.RhythmMachine); }
        catch (InvalidOperationException) { warning = Loc.T("kits.drum_kit.couldnt_create_a_nota_rhythm"); return -1; }
        FillRhythm(track, samples, kit, out warning);
        return track.Id;
    }

    public bool LoadInto(Track track, EditHistory history, SampleProvenance samples, string id, out string warning)
    {
        if (track.Devices.InstrumentKind == RhythmModel.Kind)
        {
            var kit = KitCatalog.ById(id);
            if (kit is null) { warning = Loc.T("kits.drum_kit.unknown_drum_kit"); return false; }
            FillRhythm(track, samples, kit, out warning);
            return true;
        }
        history.BeginGroup();
        try { return LoadRack(track.Devices.EffectRackAt(-1), samples, id, out warning); }
        finally { history.EndGroup(); }
    }

    public bool LoadRack(EffectRack rack, SampleProvenance samples, string id, out string warning)
    {
        var kit = KitCatalog.ById(id);
        if (kit is null) { warning = Loc.T("kits.drum_kit.unknown_drum_kit"); return false; }
        for (int c = rack.ChainCount - 1; c >= 0; c--) rack.RemoveChain(c);
        Fill(rack, samples, kit, out warning);
        return true;
    }

    public string Identify(Track track) => track.Devices.InstrumentKind == RhythmModel.Kind
        ? KitCatalog.ById(track.Rhythm.KitName)?.Id ?? ""
        : IdentifyRack(track.Devices.EffectRackAt(-1));

    public string IdentifyRack(EffectRack rack)
    {
        int chains = rack.ChainCount;
        if (chains <= 0) return "";
        var pads = new HashSet<(int Note, string Name)>();
        for (int c = 0; c < chains; c++)
        {
            int note = rack.GetChainTriggerNote(c);
            if (note >= 0) pads.Add((note, rack.GetChainName(c)));
        }

        // The kit sharing the most pads wins, if it shares at least three quarters of its
        // own and no other kit ties it — most kits have a Kick on 36 and a Snare on 38, so
        // a near-empty rack must not read as whichever kit happens to come first.
        string best = "";
        int bestScore = 0, runnerUp = 0;
        foreach (var kit in KitCatalog.All)
        {
            int score = 0;
            foreach (var p in kit.Pads) if (pads.Contains((p.Note, p.Name))) score++;
            if (score > bestScore) { runnerUp = bestScore; bestScore = score; best = kit.Id; }
            else if (score > runnerUp) runnerUp = score;
        }
        var winner = KitCatalog.ById(best);
        return winner is not null && bestScore * 4 >= winner.Pads.Count * 3 && bestScore > runnerUp ? best : "";
    }

    private static void Fill(EffectRack rack, SampleProvenance samples, KitDefinition kit, out string warning)
    {
        KitLibrary.Ensure(kit);

        var missing = new List<string>();
        var loaded = new List<(int Slot, KitPad Pad)>();
        foreach (var pad in kit.Pads)
        {
            var path = KitLibrary.PathOf(kit, pad);
            if (!File.Exists(path)) { missing.Add(pad.Name); continue; }

            // rootNote = the pad's own note, so the sample plays back untransposed and
            // the pad's Tune control stays the only pitch offset.
            int chain = rack.AddSamplerChain(path, pad.Note, false);
            if (chain < 0) { missing.Add(pad.Name); continue; }

            if (rack.TryGetChainSamplerInfo(chain, out var sample)) samples.RememberSample(sample.SampleId, path);
            rack.SetChainTriggerNote(chain, pad.Note);
            rack.SetChainName(chain, pad.Name);
            if (pad.Choke > 0) rack.SetChainChoke(chain, pad.Choke);
            if (pad.Pan != 0f) rack.SetChainPan(chain, pad.Pan);
            if (Math.Abs(pad.Gain - 1f) > 1e-3f) rack.SetChainGain(chain, pad.Gain);
            int c = chain;
            KitFx.Apply(KitFx.For(kit, pad), k => rack.AddAudioEffect(c, k),
                d => rack.GetChainDeviceParameterCount(c, d), (d, p) => rack.GetChainDeviceParameterName(c, d, p),
                (d, p, v) => rack.SetChainDeviceParameter(c, d, p, v));
            loaded.Add((chain, pad));
        }

        rack.Swing = kit.Swing;
        rack.Humanize = kit.Humanize;
        ApplyRackMacros(rack, kit, loaded);

        warning = missing.Count == 0
            ? ""
            : $"{kit.Name}: {missing.Count} pad(s) couldn't be loaded ({string.Join(", ", missing)}).";
    }

    /// <summary>The kit's pad for each Rhythm voice (null = the kit has none for it).</summary>
    public static KitPad?[] RhythmVoicePads(KitDefinition kit)
    {
        KitPad? At(int note) => kit.Pads.FirstOrDefault(p => p.Note == note);
        var pads = new KitPad?[RhythmModel.Voices];
        for (int v = 0; v < RhythmModel.Voices; v++) pads[v] = At(RhythmModel.MidiNotes[v]);
        // Tom: the high tom Rhythm's note names, else the nearest tom; Perc: the kit's own
        // percussion (the 47 / 48 / 50 slots), since Rhythm's note 41 is the low tom in a kit.
        pads[6] ??= new[] { 43, 41, 47, 48, 50 }.Select(At).FirstOrDefault(p => p is not null);
        pads[7] = new[] { 47, 50, 48, 51, 41 }.Select(At).FirstOrDefault(p => p is not null && KitFx.RoleOf(p) == PadRole.Perc)
                  ?? At(47) ?? pads[7];
        return pads;
    }

    // Loads the kit's samples, levels and effects onto a Rhythm's voices. A voice's sample
    // plays as recorded — tune centred, the full file, no decay shortening, the tone open and
    // no drive (the kit's own effects do the colouring) — and the steps are left alone.
    private static void FillRhythm(Track track, SampleProvenance samples, KitDefinition kit, out string warning)
    {
        KitLibrary.Ensure(kit);
        int pc = track.Devices.GetPluginParameterCount(-1);
        var idx = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < pc; i++) idx[track.Devices.GetPluginParameterId(-1, i)] = i;
        void Set(string id, float v) { if (idx.TryGetValue(id, out int i)) track.Devices.SetPluginParameter(-1, i, v); }

        var missing = new List<string>();
        var loaded = new List<(int Slot, KitPad Pad)>();
        var pads = RhythmVoicePads(kit);
        track.Rhythm.ClearMacros();   // the old kit's mappings would point at devices about to go
        for (int v = 0; v < RhythmModel.Voices; v++)
        {
            while (track.Rhythm.GetVoiceDeviceCount(v) > 0) track.Rhythm.RemoveVoiceDevice(v, 0);
            var pad = pads[v];
            if (pad is null) { track.SendInstrumentAction(RhythmModel.A_SetSource, v, 0f); continue; }
            var path = KitLibrary.PathOf(kit, pad);
            if (!track.Rhythm.SetVoiceSample(v, path)) { missing.Add(pad.Name); continue; }
            if (track.Rhythm.TryGetVoiceInfo(v, out var sample)) samples.RememberSample(sample.SampleId, path);
            Set(RhythmModel.Id(v, "tune"), 0.5f);
            Set(RhythmModel.Id(v, "decay"), 1f);
            Set(RhythmModel.Id(v, "tone"), 1f);
            Set(RhythmModel.Id(v, "drive"), 0f);
            Set(RhythmModel.Id(v, "start"), 0f);
            Set(RhythmModel.Id(v, "length"), 1f);
            Set(RhythmModel.Id(v, "reverse"), 0f);
            Set(RhythmModel.Id(v, "level"), Math.Clamp(RhythmLevel * pad.Gain, 0f, 1f));
            Set(RhythmModel.Id(v, "pan"), Math.Clamp(0.5f + pad.Pan * 0.5f, 0f, 1f));
            int vv = v;
            KitFx.Apply(KitFx.For(kit, pad), k => track.Rhythm.AddVoiceDevice(vv, k),
                d => track.Rhythm.GetVoiceDeviceParameterCount(vv, d), (d, p) => track.Rhythm.GetVoiceDeviceParameterName(vv, d, p),
                (d, p, x) => track.Rhythm.SetVoiceDeviceParameter(vv, d, p, x));
            loaded.Add((v, pad));
        }
        Set("swing", kit.Swing);
        Set("humanize", kit.Humanize);
        track.Rhythm.KitName = kit.Id;
        ApplyRhythmMacros(track, kit, loaded, idx);

        warning = missing.Count == 0
            ? ""
            : $"{kit.Name}: {missing.Count} voice(s) couldn't be loaded ({string.Join(", ", missing)}).";
    }

    // ---- macros -----------------------------------------------------------------------------

    // The kit's macros on a Drum Rack: names and values first, then the mappings (a mapping applies
    // its macro's value at once, and every range puts that value on the pad's current setting).
    // Pad Tune / Decay are the pad's own controls; the effects are the pad chain's devices.
    private static void ApplyRackMacros(EffectRack rack, KitDefinition kit, List<(int Slot, KitPad Pad)> pads)
    {
        var (macros, plan) = KitMacros.Resolve(kit, pads,
            t => t.Param switch
            {
                MacroParam.Tune => rack.GetChainTune(t.Slot),
                MacroParam.Decay => rack.GetChainDecay(t.Slot),
                _ => rack.GetChainDeviceParameter(t.Slot, t.Device, t.FxParamIndex),
            },
            (chain, kind, name) => FindFx(kind, name, rack.GetChainDeviceCount(chain),
                d => rack.GetChainDeviceBuiltinKind(chain, d), d => rack.GetChainDeviceParameterCount(chain, d),
                (d, p) => rack.GetChainDeviceParameterName(chain, d, p)));
        for (int m = 0; m < KitMacros.Count; m++)
        {
            var km = macros.FirstOrDefault(x => x.Slot == m);
            rack.SetMacroName(m, km?.Name ?? "");
            rack.SetMacro(m, km?.Value ?? 0f);
        }
        foreach (var it in plan)
        {
            var t = it.Target;
            if (t.Param == MacroParam.Fx) rack.AddMacroMapping(it.Macro, t.Slot, t.Device, t.FxParamIndex, it.Lo, it.Hi);
            else rack.AddMacroMapping(it.Macro, t.Slot, RackMapping.PadControls,
                t.Param == MacroParam.Tune ? RackMapping.PadTune : RackMapping.PadDecay, it.Lo, it.Hi);
        }
    }

    // The kit's macros on a Rhythm: the voices' Tune / Decay params (Tune given in semitones —
    // a sample voice's ±12 st over 0..1) and the voices' FX. The macro values are its macro1..8.
    private static void ApplyRhythmMacros(Track track, KitDefinition kit, List<(int Slot, KitPad Pad)> voices,
                                          Dictionary<string, int> idx)
    {
        int P(int v, MacroParam p) => idx.TryGetValue(RhythmModel.Id(v, p == MacroParam.Tune ? "tune" : "decay"), out int i) ? i : -1;
        var (macros, plan) = KitMacros.Resolve(kit, voices,
            t => t.Param switch
            {
                MacroParam.Tune => RhythmModel.SampleSemis(track.Devices.GetPluginParameter(-1, P(t.Slot, t.Param))),
                MacroParam.Decay => track.Devices.GetPluginParameter(-1, P(t.Slot, t.Param)),
                _ => track.Rhythm.GetVoiceDeviceParameter(t.Slot, t.Device, t.FxParamIndex),
            },
            (v, kind, name) => FindFx(kind, name, track.Rhythm.GetVoiceDeviceCount(v),
                d => track.Rhythm.GetVoiceDeviceBuiltinKind(v, d), d => track.Rhythm.GetVoiceDeviceParameterCount(v, d),
                (d, p) => track.Rhythm.GetVoiceDeviceParameterName(v, d, p)));
        for (int m = 0; m < KitMacros.Count; m++)
        {
            var km = macros.FirstOrDefault(x => x.Slot == m);
            track.Rhythm.SetMacroName(m, km?.Name ?? "");
            if (idx.TryGetValue(RhythmModel.MacroId(m), out int mi)) track.Devices.SetPluginParameter(-1, mi, km?.Value ?? 0f);
        }
        foreach (var it in plan)
        {
            var t = it.Target;
            if (t.Param == MacroParam.Fx) { track.Rhythm.AddMacroMapping(it.Macro, t.Slot, t.Device, t.FxParamIndex, it.Lo, it.Hi); continue; }
            int p = P(t.Slot, t.Param);
            if (p < 0) continue;
            float lo = it.Lo, hi = it.Hi;
            if (t.Param == MacroParam.Tune) { lo = RhythmModel.SampleSemisNorm(lo); hi = RhythmModel.SampleSemisNorm(hi); }
            track.Rhythm.AddMacroMapping(it.Macro, t.Slot, -1, p, lo, hi);
        }
    }

    // A chain's first device of a built-in kind, and a param of it by name.
    private static (int, int) FindFx(int kind, string param, int count, Func<int, int> kindOf, Func<int, int> paramCount, Func<int, int, string> paramName)
    {
        for (int d = 0; d < count; d++)
        {
            if (kindOf(d) != kind) continue;
            int n = paramCount(d);
            for (int p = 0; p < n; p++) if (paramName(d, p) == param) return (d, p);
            return (d, -1);
        }
        return (-1, -1);
    }

    /// <summary>A kit voice's Level: the kit's own gain on the headroom Rhythm leaves a voice.</summary>
    private const float RhythmLevel = 0.8f;
}
