// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The boxes a device patch is made of (specs/127 T128, contracts/patch-format.md § Kinds): the
// device's ends (audio.in, audio.out, midi.in, midi.out, voice.note), its parameters
// (param.out), constants (value.number), the one-sample delay that lets a wire loop back
// (audio.delay), formula boxes, the whole script of a code-written device (script), and every
// function of the engine's DSP library drawn as a box. Ports are `audio` (a stereo signal),
// `control` (one number a sample or an event), `midi` (a note) or `trigger`; a wire joins equal
// types, and control may feed audio (both channels get it). Built per library, so the boxes
// and the engine can never disagree.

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
        all.Add(new("param.out", "Parameters", Values, "The device's parameters, one output each.", [], []));
        all.Add(new("value.number", "Number", Values, "A fixed number.", [], [new("out", DevicePort.Control)]));
        all.Add(new("formula", "Formula", Values, "A few lines of DSP script over the box's inputs.", [], []));
        all.Add(new("script", "Script", Values, "The whole script of a device written as code.", [], []));
        if (kind != "midiEffect")
            all.Add(new("audio.delay", "Delay 1 sample", Values,
                "The input one sample later: a wire may loop back through it.",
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
                yield return new("audio.in", "Audio in", Ends, "The sound coming into the device.", [], [new("out", DevicePort.Audio)]);
                yield return new("audio.out", "Audio out", Ends, "The sound the device plays.", [new("in", DevicePort.Audio)], []);
                yield return new("audio.gain", "Gain", Ends, "The input times an amount.",
                    [new("in", DevicePort.Audio), new("amount", DevicePort.Control, 1)], [new("out", DevicePort.Audio)]);
                break;
            case "instrument":
                yield return new("voice.note", "Note", Ends, "The note a voice plays: pitch, hz, velocity, gate, pressure, slide.", [],
                [
                    new("pitch", DevicePort.Control), new("hz", DevicePort.Control), new("velocity", DevicePort.Control),
                    new("gate", DevicePort.Control), new("pressure", DevicePort.Control), new("slide", DevicePort.Control),
                ]);
                yield return new("audio.out", "Voice out", Ends, "The sound each voice plays.", [new("in", DevicePort.Audio)], []);
                yield return new("audio.gain", "Gain", Ends, "The input times an amount.",
                    [new("in", DevicePort.Audio), new("amount", DevicePort.Control, 1)], [new("out", DevicePort.Audio)]);
                break;
            case "midiEffect":
                yield return new("midi.in", "Notes in", Ends, "Each note coming into the device: the note, its pitch and velocity.", [],
                    [new("note", DevicePort.Midi), new("pitch", DevicePort.Control), new("velocity", DevicePort.Control)]);
                yield return new("midi.out", "Notes out", Ends,
                    "Send the note, with the pitch, velocity and delay (in samples) wired to it.",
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
