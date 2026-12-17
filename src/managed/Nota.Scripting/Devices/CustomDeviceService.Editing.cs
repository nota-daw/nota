// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The custom device card and editor's view of the service (specs/127): the desktop app reaches
// scripts only through ICustomDeviceEditing, so it never sees the compiler's types.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Scripting.Dsp;

namespace Nota.Scripting.Devices;

public sealed partial class CustomDeviceService
{
    private static readonly string[] AudioParts = ["process", "block", "init", "params", "card", "latency"];
    private static readonly string[] MidiParts = ["onNote", "onNoteOff", "onTick", "init", "params", "card"];
    private static readonly string[] InstrumentParts = ["voices", "voice", "noteOn", "noteOff", "process", "init", "params", "card"];
    private static readonly string[] VoiceNames = ["note", "pitch", "hz", "velocity", "gate", "pressure", "slide", "sample", "play", "read", "length", "rate"];
    private static readonly string[] EventNames = ["send", "noteOn", "noteOff", "beats", "pitch", "velocity", "channel", "at", "id"];
    private static readonly string[] ParamKinds = ["percent", "db", "hz", "ms", "cents", "noteValue", "number", "int", "choice", "toggle"];

    string ICustomDeviceEditing.StarterScript(int deviceIndex, int chain) => KindAt(deviceIndex, chain) switch
    {
        1 => MidiStarterScript,
        2 => InstrumentStarterScript,
        _ => StarterScript,
    };

    IReadOnlyList<CustomParamView> ICustomDeviceEditing.ParamsOf(int trackId, int deviceIndex, int chain) =>
        ParamsOf(trackId, deviceIndex, chain)
            .Select(p => new CustomParamView(p.Slot, p.Name, p.Description, p.Min, p.Max, v => Format(p, v),
                p.Helper is "toggle" or "choice" ? p.Helper : "number", p.Choices, p.Curve == DspCurve.Exponential))
            .ToList();

    IReadOnlyList<CustomScriptProblem> ICustomDeviceEditing.Apply(int trackId, int deviceIndex, string source, bool checkpoint, int chain) =>
        Apply(trackId, deviceIndex, source, checkpoint, chain) is { Ok: false } r
            ? r.Errors.Select(e => new CustomScriptProblem(e.Line, e.ToString(), e.Block)).DefaultIfEmpty(new CustomScriptProblem(0, Loc.T("custom.editor.not_applied"))).ToList()
            : [];

    string? ICustomDeviceEditing.SourceOf(int trackId, int deviceIndex, int chain) => SourceOf(trackId, deviceIndex, chain);

    Nota.Application.Patches.IPatchCatalog ICustomDeviceEditing.PatchCatalog(int deviceIndex, int chain)
    {
        int kind = KindAt(deviceIndex, chain);
        return new Patches.DevicePatchCatalog(new Patches.DeviceBlocks(CustomDeviceKinds.PatchKind(kind), LibraryOfKind(kind)));
    }

    string? ICustomDeviceEditing.PatchCode(string patch) =>
        Nota.Application.Patches.PatchDocument.Parse(patch).Doc is { } doc && Patches.DevicePatchCompiler.Lower(doc, LibraryFor(patch)) is { Ok: true } lowered
            ? lowered.Script : null;

    string ICustomDeviceEditing.ScriptAsPatch(string source, int deviceIndex, int chain, string name) =>
        Patches.DevicePatchCompiler.FromScript(source, KindAt(deviceIndex, chain), name).ToJson();

    IReadOnlyList<CustomCardSection>? ICustomDeviceEditing.CardOf(int trackId, int deviceIndex, int chain) =>
        CustomCardLayout.Read(SourceOf(trackId, deviceIndex, chain));

    System.Text.Json.Nodes.JsonNode? ICustomDeviceEditing.CardJsonOf(int trackId, int deviceIndex, int chain) =>
        CustomCardLayout.Json(SourceOf(trackId, deviceIndex, chain));

    bool ICustomDeviceEditing.NeedsTrust(int trackId, int deviceIndex, int chain) => NeedsTrust(trackId, deviceIndex, chain);

    void ICustomDeviceEditing.Allow(int trackId, int deviceIndex, int chain) => Allow(trackId, deviceIndex, chain);

    int ICustomDeviceEditing.Sync() => Sync();

    CustomDraftView? ICustomDeviceEditing.DraftOf(int trackId, int deviceIndex, int chain) =>
        DraftOf(trackId, deviceIndex, chain) is { } d ? new CustomDraftView(d.Source, d.Request) : null;

    void ICustomDeviceEditing.DiscardDraft(int trackId, int deviceIndex, int chain) => DiscardDraft(trackId, deviceIndex, chain);

    IReadOnlyList<CustomScriptProblem> ICustomDeviceEditing.Check(string source) =>
        Check(source).Select(e => new CustomScriptProblem(e.Line, e.ToString(), e.Block)).ToList();

    // What the editor offers: the DSP library, the numbers every script can read, the entry
    // points, a MIDI effect's event names and the parameter kinds.
    IReadOnlyList<CustomCompletion> ICustomDeviceEditing.Completions(int deviceIndex, int chain)
    {
        int kind = KindAt(deviceIndex, chain);
        bool midi = kind == 1;
        var all = new List<CustomCompletion>();
        foreach (var f in LibraryOfKind(kind).All)
            all.Add(new(f.Name, f.Name + "(" + string.Join(", ", f.Args.Select(ArgText)) + ")  " + f.Description));
        foreach (var (name, b) in DspIntrinsics.Builtins) all.Add(new(name, name + "(" + b.Args + ")"));
        foreach (var name in DspIntrinsics.Constants.Keys.Concat(DspIntrinsics.Globals.Keys)) all.Add(new(name, Loc.T("custom.editor.complete_value")));
        foreach (var name in kind switch { 1 => MidiParts, 2 => InstrumentParts, _ => AudioParts })
            all.Add(new(name, Loc.T("custom.editor.complete_part")));
        if (midi)
            foreach (var name in EventNames) all.Add(new(name, Loc.T("custom.editor.complete_event")));
        if (kind == 2)
            foreach (var name in VoiceNames) all.Add(new(name, Loc.T("custom.editor.complete_voice")));
        foreach (var name in ParamKinds) all.Add(new(name, Loc.T("custom.editor.complete_param_kind")));
        return all;
    }

    IReadOnlyList<CustomCompletion>? ICustomDeviceEditing.ParamCompletions(string source) =>
        Compile(source).Program?.Params.Select(x => new CustomCompletion(x.Name, Loc.F("custom.editor.complete_param", x.Unit))).ToList();

    int ICustomDeviceEditing.VoicesOf(int trackId, int deviceIndex, int chain) => ProgramOf(trackId, deviceIndex, chain)?.Voices ?? 0;

    IReadOnlyList<string> ICustomDeviceEditing.SampleNamesOf(int trackId) =>
        ProgramOf(trackId, InstrumentDevice)?.SampleNames ?? [];

    double? ICustomDeviceEditing.SampleSeconds(int trackId, int slot) => SampleSeconds(trackId, slot);

    string? ICustomDeviceEditing.LoadSample(int trackId, int slot, string path) => LoadSample(trackId, slot, path);

    void ICustomDeviceEditing.ClearSample(int trackId, int slot) => ClearSample(trackId, slot);

    private static string ArgText(DspIntrinsicArg a) => a.Default is { } d ? a.Name + " = " + d.ToString("0.###") : a.Name;
}
