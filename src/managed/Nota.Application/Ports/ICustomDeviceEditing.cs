// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Application;

/// <summary>Custom devices as the engine numbers them (specs/127).</summary>
public static class CustomDeviceKinds
{
    /// <summary>The engine's audio-effect kind for a Custom audio effect.</summary>
    public const int Audio = 28;

    /// <summary>The engine's MIDI-effect kind for a Custom MIDI effect.</summary>
    public const int Midi = 7;

    /// <summary>The chain a Custom MIDI effect sits on (0 is the audio-effect chain).</summary>
    public const int MidiChain = 1;
}

/// <summary>A parameter a device's script declares, as its card shows it.</summary>
public sealed record CustomParamView(int Slot, string Name, string Description, double Min, double Max, Func<double, string> Format);

/// <summary>A script the Assistant proposed for a device and the request it answered.</summary>
public sealed record CustomDraftView(string Source, string Request);

/// <summary>A problem in a script: its line, and the text that says it.</summary>
public sealed record CustomScriptProblem(int Line, string Text);

/// <summary>A name the script editor offers as the user types, and what it is.</summary>
public sealed record CustomCompletion(string Name, string Detail);

/// <summary>What a custom device's card and editor need from its scripts (specs/127): its
/// parameters, its script and draft, trust, and checking and applying a new script. A device
/// is a track, its index on its chain, and the chain (<see cref="CustomDeviceKinds.MidiChain"/>
/// for a MIDI effect, 0 for an audio effect).</summary>
public interface ICustomDeviceEditing
{
    /// <summary>The script a new device of a chain starts with.</summary>
    string StarterScript(int chain);

    /// <summary>The device's parameters, in slot order; empty when its script is unknown.</summary>
    IReadOnlyList<CustomParamView> ParamsOf(int trackId, int deviceIndex, int chain);

    /// <summary>Compile and give the device a script; one undo step when
    /// <paramref name="checkpoint"/>. False when it does not compile or load.</summary>
    bool Apply(int trackId, int deviceIndex, string source, bool checkpoint, int chain);

    /// <summary>The device's script; null when it is unknown.</summary>
    string? SourceOf(int trackId, int deviceIndex, int chain);

    /// <summary>The device's script came from elsewhere and is not allowed here.</summary>
    bool NeedsTrust(int trackId, int deviceIndex, int chain);

    /// <summary>Allow the device's script: every device running it starts.</summary>
    void Allow(int trackId, int deviceIndex, int chain);

    /// <summary>Give every custom device the program its state names. Returns how many changed.</summary>
    int Sync();

    /// <summary>The Assistant's draft for the device, if any.</summary>
    CustomDraftView? DraftOf(int trackId, int deviceIndex, int chain);

    void DiscardDraft(int trackId, int deviceIndex, int chain);

    /// <summary>The problems in a script as typed: the compiler's, then the engine's verifier.</summary>
    IReadOnlyList<CustomScriptProblem> Check(string source);

    /// <summary>The names the editor offers for any script on a chain: the library, the
    /// entry points and the parameter kinds.</summary>
    IReadOnlyList<CustomCompletion> Completions(int chain);

    /// <summary>The parameters a script declares; null when it does not compile.</summary>
    IReadOnlyList<CustomCompletion>? ParamCompletions(string source);
}
