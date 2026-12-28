// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The boxes a device patch is made of (specs/127 T128, contracts/patch-format.md § Kinds): the
// device's ends (audio.in, audio.out, midi.in, midi.out, voice.note), its parameters
// (param.out), constants (value.number), the one-sample delay that lets a wire loop back
// (audio.delay), formula boxes, the whole script of a code-written device (script), and every
// function of the engine's DSP library drawn as a box. Ports are `audio` (a stereo signal),
// `control` (one number a sample or an event), `midi` (a note) or `trigger`; a wire joins equal
// types, and control may feed audio (both channels get it). Built per library, so the boxes
// and the engine can never disagree. The built-in boxes' titles and descriptions are localized;
// a library box shows the library's own name and description.

using Nota.Application.Localization;
using Nota.Application.Patches;

namespace Nota.Scripting.Patches;

public enum DevicePort { Audio, Control, Midi, Trigger }

public sealed record DevicePortDef(string Name, DevicePort Kind, double? Default = null);

public sealed record DeviceBlockDef(
    string Type,
    string Title,
    string Group,
    string Description,
    IReadOnlyList<DevicePortDef> Inputs,
    IReadOnlyList<DevicePortDef> Outputs,
    string? Intrinsic = null)
{
    public DevicePortDef? Input(string name) => Inputs.FirstOrDefault(p => p.Name == name);
    public DevicePortDef? Output(string name) => Outputs.FirstOrDefault(p => p.Name == name);
}

public sealed class DeviceBlocks
{
    public const string Ends = "In and out", Values = "Values", Library = "Library";

    // The patch kinds and the library families their boxes come from.
    public static readonly IReadOnlyDictionary<string, string> ScriptKinds = new Dictionary<string, string>
    {
        ["audioEffect"] = "audio", ["midiEffect"] = "midi", ["instrument"] = "instrument",
    };

    private readonly Dictionary<string, DeviceBlockDef> _byType;

    public string Kind { get; }
    public Dsp.DspIntrinsics Intrinsics { get; }
    public IReadOnlyList<DeviceBlockDef> All { get; }
    public DeviceBlockDef? Find(string type) => _byType.GetValueOrDefault(type);

    /// <summary>The boxes for a patch kind ("audioEffect", "midiEffect", "instrument") over the
    /// library the engine lists for it.</summary>
    public DeviceBlocks(string kind, Dsp.DspIntrinsics library)
    {
        Kind = kind;
        Intrinsics = library;
        var all = new List<DeviceBlockDef>();
        all.AddRange(EndsFor(kind));
        all.Add(new("param.out", Loc.T("patch.box.params"), Values, Loc.T("patch.box.params_about"), [], []));
        all.Add(new("value.number", Loc.T("patch.box.number"), Values, Loc.T("patch.box.number_about"), [], [new("out", DevicePort.Control)]));
        all.Add(new("formula", Loc.T("patch.box.formula"), Values, Loc.T("patch.box.formula_about"), [], []));
        all.Add(new("script", Loc.T("patch.box.script"), Values, Loc.T("patch.box.script_about"), [], []));
        if (kind != "midiEffect")
            all.Add(new("audio.delay", Loc.T("patch.box.delay"), Values, Loc.T("patch.box.delay_about"),
                [new("in", DevicePort.Audio)], [new("out", DevicePort.Audio)]));
        foreach (var i in library.All)
            if (BoxFor(kind, i) is { } box) all.Add(box);
        All = all;
        _byType = all.ToDictionary(b => b.Type, StringComparer.Ordinal);
    }

    private static IEnumerable<DeviceBlockDef> EndsFor(string kind)
    {
        switch (kind)
        {
            case "audioEffect":
                yield return new("audio.in", Loc.T("patch.box.audio_in"), Ends, Loc.T("patch.box.audio_in_about"), [], [new("out", DevicePort.Audio)]);
                yield return new("audio.out", Loc.T("patch.box.audio_out"), Ends, Loc.T("patch.box.audio_out_about"), [new("in", DevicePort.Audio)], []);
                yield return new("audio.gain", Loc.T("patch.box.gain"), Ends, Loc.T("patch.box.gain_about"),
                    [new("in", DevicePort.Audio), new("amount", DevicePort.Control, 1)], [new("out", DevicePort.Audio)]);
                break;
            case "instrument":
                yield return new("voice.note", Loc.T("patch.box.note"), Ends, Loc.T("patch.box.note_about"), [],
                [
                    new("pitch", DevicePort.Control), new("hz", DevicePort.Control), new("velocity", DevicePort.Control),
                    new("gate", DevicePort.Control), new("pressure", DevicePort.Control), new("slide", DevicePort.Control),
                ]);
                yield return new("audio.out", Loc.T("patch.box.voice_out"), Ends, Loc.T("patch.box.voice_out_about"), [new("in", DevicePort.Audio)], []);
                yield return new("audio.gain", Loc.T("patch.box.gain"), Ends, Loc.T("patch.box.gain_about"),
                    [new("in", DevicePort.Audio), new("amount", DevicePort.Control, 1)], [new("out", DevicePort.Audio)]);
                break;
            case "midiEffect":
                yield return new("midi.in", Loc.T("patch.box.notes_in"), Ends, Loc.T("patch.box.notes_in_about"), [],
                    [new("note", DevicePort.Midi), new("pitch", DevicePort.Control), new("velocity", DevicePort.Control)]);
                yield return new("midi.out", Loc.T("patch.box.notes_out"), Ends, Loc.T("patch.box.notes_out_about"),
                    [new("note", DevicePort.Midi), new("pitch", DevicePort.Control), new("velocity", DevicePort.Control),
                     new("delay", DevicePort.Control, 0)], []);
                break;
        }
    }

    // A library function as a box: its first argument named x (a signal) makes it an audio
    // box, run on each channel; otherwise every input and its outputs are control values.
    private static DeviceBlockDef? BoxFor(string kind, Dsp.DspIntrinsic i)
    {
        string? ns = i.Family switch
        {
            "testing" => null,
            "voice" => kind == "instrument" ? "voice" : null,
            "midi" => kind == "midiEffect" ? "midi" : null,
            "taps" => kind == "midiEffect" ? null : "tap",
            _ => kind == "midiEffect" ? "control" : "audio",
        };
        if (ns is null || i.Name.StartsWith("sample", StringComparison.Ordinal)) return null; // samples need a slot name
        bool audio = kind != "midiEffect" && i.Args.Count > 0 && i.Args[0].Name == "x";
        var inputs = i.Args.Select((a, n) => new DevicePortDef(a.Name, audio && n == 0 ? DevicePort.Audio : DevicePort.Control, a.Default)).ToList();
        var outs = i.Outputs == 1
            ? new List<DevicePortDef> { new("out", audio ? DevicePort.Audio : DevicePort.Control) }
            : Enumerable.Range(0, i.Outputs).Select(n => new DevicePortDef("out" + (n + 1), audio ? DevicePort.Audio : DevicePort.Control)).ToList();
        return new(ns + "." + i.Name, i.Name, Library + " · " + i.Family, i.Description, inputs, outs, i.Name);
    }

    /// <summary>Whether a wire from one port kind may go into another.</summary>
    public static bool Joins(DevicePort from, DevicePort to) => from == to || (from == DevicePort.Control && to == DevicePort.Audio);
}
