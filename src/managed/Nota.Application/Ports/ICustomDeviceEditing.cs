// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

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

    /// <summary>The engine's instrument kind for a Custom instrument.</summary>
    public const int Instrument = 20;

    /// <summary>The device index that names a track's instrument (on chain 0).</summary>
    public const int InstrumentDevice = -1;

    /// <summary>A device patch's kind for a device kind (0, 1, 2): audioEffect, midiEffect, instrument.</summary>
    public static string PatchKind(int kind) => kind switch { 1 => "midiEffect", 2 => "instrument", _ => "audioEffect" };

    /// <summary>What a device at an index on a chain is: 0 an audio effect, 1 a MIDI effect, 2 an instrument.</summary>
    public static int KindAt(int deviceIndex, int chain) =>
        chain == MidiChain ? 1 : chain == 0 && deviceIndex == InstrumentDevice ? 2 : 0;
}

/// <summary>A parameter a device's script declares, as its card shows it.
/// <see cref="Kind"/> is number, toggle or choice; a choice lists its <see cref="Choices"/>.
/// <see cref="Exponential"/>: the knob's travel is logarithmic (a frequency).</summary>
public sealed record CustomParamView(int Slot, string Name, string Description, double Min, double Max, Func<double, string> Format,
    string Kind = "number", IReadOnlyList<string>? Choices = null, bool Exponential = false)
{
    /// <summary>A value in the parameter's unit as the knob's 0–1 position.</summary>
    public double ToNorm(double value)
    {
        if (Max <= Min) return 0;
        double v = Math.Clamp(value, Min, Max);
        return Exponential && Min > 0 ? Math.Log(v / Min) / Math.Log(Max / Min) : (v - Min) / (Max - Min);
    }

    /// <summary>A knob's 0–1 position as a value in the parameter's unit.</summary>
    public double FromNorm(double norm)
    {
        double n = Math.Clamp(norm, 0, 1);
        return Exponential && Min > 0 && Max > Min ? Min * Math.Pow(Max / Min, n) : Min + (Max - Min) * n;
    }
}

/// <summary>A script the Assistant proposed for a device and the request it answered.</summary>
public sealed record CustomDraftView(string Source, string Request);

/// <summary>A problem in a device's source: its line (0 when it has none), what to say, and in a
/// device patch the box it belongs to.</summary>
public sealed record CustomScriptProblem(int Line, string Text, string? Block = null);

/// <summary>A section of a custom device's card: its title and the parameters (by name) whose
/// knobs it holds, in order (specs/127 T131).</summary>
public sealed record CustomCardSection(string Title, IReadOnlyList<string> Params);

/// <summary>A name the script editor offers as the user types, and what it is.</summary>
public sealed record CustomCompletion(string Name, string Detail);

/// <summary>What a custom device's card and editor need from its scripts (specs/127): its
/// parameters, its script and draft, trust, and checking and applying a new script. A device
/// is a track, its index on its chain, and the chain (<see cref="CustomDeviceKinds.MidiChain"/>
/// for a MIDI effect, 0 for an audio effect; a Custom instrument is device
/// <see cref="CustomDeviceKinds.InstrumentDevice"/> on chain 0).</summary>
public interface ICustomDeviceEditing
{
    /// <summary>The script a new device starts with.</summary>
    string StarterScript(int deviceIndex, int chain);

    /// <summary>The device's parameters, in slot order; empty when its script is unknown.</summary>
    IReadOnlyList<CustomParamView> ParamsOf(int trackId, int deviceIndex, int chain);

    /// <summary>Compile and give the device a script; one undo step when
    /// <paramref name="checkpoint"/>. Empty when it took; else why not (it does not compile, it
    /// is for another kind of device, the device refused it).</summary>
    IReadOnlyList<CustomScriptProblem> Apply(int trackId, int deviceIndex, string source, bool checkpoint, int chain);

    /// <summary>The device's script; null when it is unknown.</summary>
    string? SourceOf(int trackId, int deviceIndex, int chain);

    /// <summary>The boxes the device's patch is drawn from (specs/127 step 7).</summary>
    Nota.Application.Patches.IPatchCatalog PatchCatalog(int deviceIndex, int chain);

    /// <summary>The code a device patch stands for, as Convert to code gives it; null when the
    /// patch does not lower.</summary>
    string? PatchCode(string patch);

    /// <summary>A code-written device as a patch: one script box that holds its source.</summary>
    string ScriptAsPatch(string source, int deviceIndex, int chain, string name);

    /// <summary>The sections the device's card is laid out in; null when its source sets none.</summary>
    IReadOnlyList<CustomCardSection>? CardOf(int trackId, int deviceIndex, int chain);

    /// <summary>The device's card as its source sets it (a patch's card, a script's card: { … }); null when none.</summary>
    System.Text.Json.Nodes.JsonNode? CardJsonOf(int trackId, int deviceIndex, int chain);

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
    IReadOnlyList<CustomCompletion> Completions(int deviceIndex, int chain);

    /// <summary>The parameters a script declares; null when it does not compile.</summary>
    IReadOnlyList<CustomCompletion>? ParamCompletions(string source);

    /// <summary>The voices an instrument's script asks for; 0 when it is unknown.</summary>
    int VoicesOf(int trackId, int deviceIndex, int chain);

    /// <summary>The samples a track's Custom instrument declares, in slot order.</summary>
    IReadOnlyList<string> SampleNamesOf(int trackId);

    /// <summary>A sample slot's length in seconds; 0 when it is empty, null when its audio is missing.</summary>
    double? SampleSeconds(int trackId, int slot);

    /// <summary>Load an audio file into a sample slot; the reason when it cannot.</summary>
    string? LoadSample(int trackId, int slot, string path);

    /// <summary>Empty a sample slot.</summary>
    void ClearSample(int trackId, int slot);
}
