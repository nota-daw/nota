// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Custom devices (specs/127 step 4, T097, T098, T105): the DSP script behind each Custom audio
// effect, compiled here and handed to the engine, which verifies the program and runs it.
// Sources are kept by the program's fingerprint: a device's state names that fingerprint, so
// after an undo or a project opening the device asks for its program again and Sync() gives
// it. Applying in this Nota allows the source (trust by its text, FR-014); a project's source
// this Nota has not allowed stays off (pass-through) until the user allows it.
// Compiling is quick (a few ms for a long script) and happens on the calling thread; the
// engine's calls are message-thread safe.

using Nota.Application;
using Nota.Scripting.Dsp;
using Nota.Scripting.Trust;

namespace Nota.Scripting.Devices;

/// <summary>The result of applying a script to a custom device.</summary>
public sealed record CustomApplyResult(bool Ok, IReadOnlyList<DspDiagnostic> Errors, string Fingerprint)
{
    public static CustomApplyResult Failed(params DspDiagnostic[] errors) => new(false, errors, "");
}

public sealed class CustomDeviceService : IProjectCustomDevices, Nota.Mcp.ICustomDeviceAuthoring
{
    /// <summary>The engine's kind for a Custom audio effect (AudioEffectKind::Custom).</summary>
    public const int AudioKind = 28;

    /// <summary>What a new Custom audio effect starts with (US10-1).</summary>
    public const string StarterScript =
        """
        // A custom audio effect. Change it and press Apply (Ctrl+S).
        export default device({
          kind: "audio",
          name: "Custom",
          params: {
            gain: db(0, -24, 24).describe("Output level"),
          },
          process(l, r) {
            const g = dbToGain(smooth(gain));
            return [l * g, r * g];
          },
        });
        """;

    private readonly IAudioEngine _engine;
    private readonly TrustStore _trust;
    private readonly Dictionary<string, string> _sources = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private DspIntrinsics? _library;

    /// <summary>A device's program or trust changed (the card and editor follow).</summary>
    public event Action? Changed;

    private readonly string? _libraryDir;

    /// <param name="libraryDir">The data folder's scripting/devices/: every script applied here
    /// is kept there by its program's fingerprint, so a device whose project lacks its script
    /// (pasted from another project, a bundle missing the file) finds it again. Null: none.</param>
    public CustomDeviceService(IAudioEngine engine, TrustStore trust, string? libraryDir = null)
    {
        _engine = engine;
        _trust = trust;
        _libraryDir = libraryDir;
    }

    // The script for a program fingerprint: this session's, else the library's.
    private string? SourceFor(string fp)
    {
        lock (_gate)
            if (_sources.TryGetValue(fp, out var known)) return known;
        if (_libraryDir is null || fp.Length != 64 || !fp.All(Uri.IsHexDigit)) return null;
        string path = Path.Combine(_libraryDir, fp + ".js");
        string? text;
        try { text = File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        if (text is null) return null;
        lock (_gate) _sources[fp] = text;
        return text;
    }

    // Carry the layout with the source through project bundles, the library and undo.
    // Ordinary declaration-order programs keep their original source and fingerprint.
    private const string SlotMarker = "\n// nota:automation-slots ";

    private static (string Text, uint[] Slots) Unpack(string source)
    {
        int at = source.LastIndexOf(SlotMarker, StringComparison.Ordinal);
        if (at < 0) return (source, []);
        var parts = source[(at + SlotMarker.Length)..].Split(',');
        if (parts.Length > DspCompiler.MaxParams) return (source, []);
        var ids = new uint[parts.Length];
        for (int i = 0; i < ids.Length; i++)
            if (!uint.TryParse(parts[i], out ids[i])) return (source, []);
        return ids.Distinct().Count() == ids.Length ? (source[..at], ids) : (source, []);
    }

    private DspCompileResult CompileStored(string source)
    {
        var (text, slots) = Unpack(source);
        return DspCompiler.Compile(text, Library, slots);
    }

    private void Keep(string fp, string source)
    {
        if (_libraryDir is null) return;
        try
        {
            Directory.CreateDirectory(_libraryDir);
            string path = Path.Combine(_libraryDir, fp + ".js");
            if (!File.Exists(path)) File.WriteAllText(path, source);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>The DSP library the engine offers for audio effects.</summary>
    public DspIntrinsics Library => _library ??= DspIntrinsics.FromJson(_engine.CustomIntrinsicsJson(0));

    public DspCompileResult Compile(string source) => DspCompiler.Compile(source, Library);

    /// <summary>Errors in a script as the user types: the compiler's, then the engine's verifier.</summary>
    public IReadOnlyList<DspDiagnostic> Check(string source)
    {
        var result = Compile(source);
        if (!result.Ok) return result.Errors;
        return _engine.CustomCheckProgram(result.Bytes) is { } e ? [ToDiagnostic(result.Program!, e)] : [];
    }

    /// <summary>Compile a script and give it to a device: one undo step ("Edit custom device")
    /// when <paramref name="checkpoint"/>. Applying here allows the text (FR-014).</summary>
    public CustomApplyResult Apply(int trackId, int deviceIndex, string source, bool checkpoint = true)
    {
        string previous = _engine.CustomFingerprint(trackId, deviceIndex);
        var slots = SourceFor(previous) is { } old ? CompileStored(old).Program?.SlotIds : null;
        var result = DspCompiler.Compile(source, Library, slots ?? []);
        if (!result.Ok) return new CustomApplyResult(false, result.Errors, "");
        var program = result.Program!;
        string stored = program.SlotIds.SequenceEqual(program.Params.Select(p => p.Id))
            ? source : source + SlotMarker + string.Join(",", program.SlotIds);
        string fp = DspProgram.FingerprintOf(result.Bytes);
        lock (_gate) _sources[fp] = stored;
        if (_engine.CustomSetProgram(trackId, deviceIndex, result.Bytes, checkpoint) is { } error)
            return CustomApplyResult.Failed(ToDiagnostic(result.Program!, error));
        _trust.Allow(ItemId(fp), source);
        _engine.CustomSetTrusted(trackId, deviceIndex, true);
        Keep(fp, stored);
        var key = (trackId, _engine.TrackDeviceId(trackId, deviceIndex));
        lock (_gate)
            if (_drafts.TryGetValue(key, out var d) && d.Source == source) _drafts.Remove(key);
        Changed?.Invoke();
        return new CustomApplyResult(true, [], fp);
    }

    /// <summary>The script behind a device's program; null when it is unknown (a device from a
    /// project whose source went missing) or the device is not custom.</summary>
    public string? SourceOf(int trackId, int deviceIndex)
    {
        return SourceFor(_engine.CustomFingerprint(trackId, deviceIndex)) is { } stored ? Unpack(stored).Text : null;
    }

    private readonly Dictionary<string, DspProgram> _programs = new(StringComparer.Ordinal);

    /// <summary>A device's parameters as its script declares them (names, units, choices), in
    /// slot order; empty when its source is unknown.</summary>
    public IReadOnlyList<DspParam> ParamsOf(int trackId, int deviceIndex)
    {
        string fp = _engine.CustomFingerprint(trackId, deviceIndex);
        lock (_gate)
            if (_programs.TryGetValue(fp, out var hit)) return hit.Params;
        if (SourceFor(fp) is not { } source || CompileStored(source).Program is not { } program) return [];
        lock (_gate) _programs[fp] = program;
        return program.Params;
    }

    /// <summary>A parameter's value as the card shows it: a choice's label, else the number in its unit.</summary>
    public static string Format(DspParam p, double value)
    {
        if (p.Choices.Count > 0) return p.Choices[Math.Clamp((int)Math.Round(value), 0, p.Choices.Count - 1)];
        string unit = p.Unit;
        var c = System.Globalization.CultureInfo.InvariantCulture;
        string n = unit switch
        {
            "%" => (value * 100).ToString("0", c),
            "dB" => value.ToString("0.0", c),
            "Hz" when value >= 1000 => (value / 1000).ToString("0.0", c),
            "Hz" => value.ToString(value >= 100 ? "0" : "0.0", c),
            "ms" => value.ToString(value >= 100 ? "0" : "0.0", c),
            "ct" => value.ToString("0", c),
            _ when p.Curve == DspCurve.Toggle => value >= 0.5 ? "On" : "Off",
            _ when p.Curve == DspCurve.Stepped => value.ToString("0", c),
            _ => value.ToString("0.00", c),
        };
        if (unit == "Hz" && value >= 1000) unit = "kHz";
        return (unit.Length > 0 ? n + "\u2009" + unit : n).Replace('-', '\u2212');
    }

    public bool IsCustom(int trackId, int deviceIndex) => _engine.TrackDeviceBuiltinKind(trackId, deviceIndex) == AudioKind;

    /// <summary>A device's script came from elsewhere (a project, a preset) and is not allowed here.</summary>
    public bool NeedsTrust(int trackId, int deviceIndex, int chain = 0) =>
        SourceFor(_engine.CustomFingerprint(trackId, deviceIndex, chain: chain)) is { } s &&
        !_trust.IsAllowed(Fingerprint.Of(Unpack(s).Text));

    /// <summary>The user allowed a device's script: every device running it starts.</summary>
    public void Allow(int trackId, int deviceIndex, int chain = 0)
    {
        string fp = _engine.CustomFingerprint(trackId, deviceIndex, chain: chain);
        if (SourceFor(fp) is not { } source) return;
        _trust.Allow(ItemId(fp), Unpack(source).Text);
        Sync();
    }

    /// <summary>Give every custom device the program its state names (after undo, redo or a
    /// project opening) and its trust. Returns how many devices changed program.</summary>
    public int Sync()
    {
        int changed = 0;
        foreach (var (t, d, chain) in Devices())
        {
            string wanted = _engine.CustomFingerprint(t, d, chain: chain);
            string running = _engine.CustomFingerprint(t, d, running: true, chain: chain);
            string? source = IsZero(wanted) ? null : SourceFor(wanted);
            bool allowed = source is not null && _trust.IsAllowed(Fingerprint.Of(Unpack(source).Text));
            // Close the gate before publishing any untrusted program to the audio thread.
            if (!allowed) _engine.CustomSetTrusted(t, d, false, chain);
            if (wanted != running && source is not null)
            {
                var result = CompileStored(source);
                // A newer compiler may give other bytes: the device still runs its source.
                if (result.Ok && _engine.CustomSetProgram(t, d, result.Bytes, chain: chain) is null)
                {
                    string now = DspProgram.FingerprintOf(result.Bytes);
                    if (now != wanted) lock (_gate) _sources[now] = source;
                    changed++;
                }
                else allowed = false;
            }
            _engine.CustomSetTrusted(t, d, allowed, chain);
        }
        if (changed > 0) Changed?.Invoke();
        return changed;
    }

    /// <summary>How many custom devices wait for the user's Allow (the trust bar counts them).</summary>
    public int UntrustedCount() => Devices().Count(x => NeedsTrust(x.Track, x.Device, x.Chain));

    /// <summary>Every custom audio effect on a track's chain now.</summary>
    public IEnumerable<(int Track, int Device, int Chain)> Devices()
    {
        for (int i = -1; i < _engine.TrackCount; i++)
        {
            int track;
            if (i < 0) track = _engine.MasterTrackId;
            else if (_engine.TryGetTrackInfo(i, out var info)) track = info.Id;
            else continue;
            int n = _engine.TrackDeviceCount(track);
            foreach (var child in RackDevices(track, -1)) yield return child;
            for (int d = 0; d < n; d++)
            {
                int kind = _engine.TrackDeviceBuiltinKind(track, d);
                if (kind == AudioKind) yield return (track, d, 0);
                if (kind == 5) // Audio Effect Rack
                    foreach (var child in RackDevices(track, d)) yield return child;
            }
        }
    }

    // Matches customAt in nota_engine_custom.cpp. The rack may be the instrument (-1),
    // an audio effect, or a Drum Rack nested in an instrument chain.
    private IEnumerable<(int Track, int Device, int Chain)> RackDevices(int track, int rack)
    {
        int chains = _engine.RackDevChainCount(track, rack);
        for (int c = 0; c < chains; c++)
        {
            if (rack == -1 && _engine.RackDevChainInstrumentKind(track, rack, c) == 4)
                foreach (var child in RackDevices(track, RackMacroMapping.NestedRackBase - c)) yield return child;
            int count = _engine.RackDevChainDeviceCount(track, rack, c);
            for (int d = 0; d < count; d++)
                if (_engine.RackDevChainDeviceBuiltinKind(track, rack, c, d) == AudioKind)
                    yield return (track, (c << 16) | d, rack + 2);
        }
    }

    IReadOnlyDictionary<string, string> IProjectCustomDevices.Capture()
    {
        var used = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (t, d, chain) in Devices())
        {
            string fp = _engine.CustomFingerprint(t, d, chain: chain);
            if (SourceFor(fp) is { } s) used[fp] = s;
        }
        return used;
    }

    void IProjectCustomDevices.Apply(IReadOnlyDictionary<string, string> sources)
    {
        lock (_gate)
            foreach (var (fp, s) in sources) _sources[fp] = s;
        Sync();
    }

    // ---- drafts (the Assistant, FR-021a) -----------------------------------------------------

    public sealed record DeviceDraft(string Source, string By, string Request);
    private readonly Dictionary<(int, long), DeviceDraft> _drafts = new();

    /// <summary>The draft waiting for a device, if any; it never runs until the user applies it.</summary>
    public DeviceDraft? DraftOf(int trackId, int deviceIndex)
    {
        lock (_gate) return _drafts.GetValueOrDefault((trackId, _engine.TrackDeviceId(trackId, deviceIndex)));
    }

    public void DiscardDraft(int trackId, int deviceIndex)
    {
        lock (_gate) _drafts.Remove((trackId, _engine.TrackDeviceId(trackId, deviceIndex)));
        Changed?.Invoke();
    }

    IReadOnlyList<Nota.Mcp.DspLibraryEntry> Nota.Mcp.ICustomDeviceAuthoring.Library() =>
        Library.All.Select(f => new Nota.Mcp.DspLibraryEntry(f.Name, f.Family,
            f.Args.Select(a => a.Default is double d ? $"{a.Name}={d.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : a.Name).ToList(),
            f.Outputs, f.Description)).ToList();

    Nota.Mcp.CustomDeviceScript Nota.Mcp.ICustomDeviceAuthoring.Read(int trackId, int deviceIndex)
    {
        if (!IsCustom(trackId, deviceIndex)) throw new ArgumentException($"Device {deviceIndex} on track {trackId} is not a Custom audio effect");
        var fault = _engine.CustomFault(trackId, deviceIndex);
        string state = NeedsTrust(trackId, deviceIndex) ? "untrusted" : fault.State switch
        {
            CustomFaultState.Running => "running",
            CustomFaultState.NoProgram => "no program",
            CustomFaultState.Untrusted => "untrusted",
            var f => "stopped: " + f.ToString(),
        };
        var ps = ParamsOf(trackId, deviceIndex)
            .Select(p => $"{p.Name} = {Format(p, _engine.CustomParamDisplay(trackId, deviceIndex, p.Slot))}").ToList();
        return new Nota.Mcp.CustomDeviceScript(trackId, deviceIndex, SourceOf(trackId, deviceIndex), DraftOf(trackId, deviceIndex)?.Source, state, ps);
    }

    IReadOnlyList<string> Nota.Mcp.ICustomDeviceAuthoring.Check(string source) => Check(source).Select(d => d.ToString()).ToList();

    void Nota.Mcp.ICustomDeviceAuthoring.Draft(int trackId, int deviceIndex, string source, string by, string request)
    {
        if (!IsCustom(trackId, deviceIndex)) throw new ArgumentException($"Device {deviceIndex} on track {trackId} is not a Custom audio effect");
        if (Check(source) is { Count: > 0 } errors) throw new ArgumentException(string.Join("\n", errors));
        lock (_gate) _drafts[(trackId, _engine.TrackDeviceId(trackId, deviceIndex))] = new DeviceDraft(source, by, request);
        Changed?.Invoke();
    }

    // The engine's refusal (a verifier error) as a diagnostic at the line it is about.
    private static DspDiagnostic ToDiagnostic(DspProgram program, CustomProgramError e)
    {
        int line = e.CodeOffset >= 0 ? program.LineAt(e.CodeOffset) : 0;
        return new DspDiagnostic(Math.Max(1, line), 1, e.Message);
    }

    private static bool IsZero(string fp) => fp.Length == 0 || fp.All(c => c == '0');

    // Trust records name an item; a device's is derived from its program.
    private static Guid ItemId(string fp) =>
        fp.Length >= 32 ? new Guid(Convert.FromHexString(fp[..32])) : Guid.Empty;
}
