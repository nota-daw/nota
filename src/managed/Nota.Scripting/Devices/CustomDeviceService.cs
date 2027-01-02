// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Custom devices (specs/127 steps 4–6, T097, T098, T105, T121): the DSP script behind each Custom
// audio effect, MIDI effect and instrument, compiled here and handed to the engine, which
// verifies the program and runs it. A Custom instrument's samples are kept the same way as
// scripts: by fingerprint, which its state names.
// Sources are kept by the program's fingerprint: a device's state names that fingerprint, so
// after an undo or a project opening the device asks for its program again and Sync() gives
// it. Applying in this Nota allows the source (trust by its text, FR-014); a project's source
// this Nota has not allowed stays off (pass-through) until the user allows it.
// Compiling is quick (a few ms for a long script) and happens on the calling thread; the
// engine's calls are message-thread safe.

using Nota.Application.Tools;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Scripting.Dsp;
using Nota.Application.Patches;
using Nota.Scripting.Patches;
using Nota.Scripting.Trust;

namespace Nota.Scripting.Devices;

/// <summary>The result of applying a script to a custom device.</summary>
public sealed record CustomApplyResult(bool Ok, IReadOnlyList<DspDiagnostic> Errors, string Fingerprint)
{
    public static CustomApplyResult Failed(params DspDiagnostic[] errors) => new(false, errors, "");
}

public sealed partial class CustomDeviceService : IProjectCustomDevices, ICustomDeviceAuthoring, ICustomDeviceEditing
{
    /// <summary>The engine's kind for a Custom audio effect (AudioEffectKind::Custom).</summary>
    public const int AudioKind = CustomDeviceKinds.Audio;

    /// <summary>The engine's kind for a Custom MIDI effect (MidiEffectKind::Custom).</summary>
    public const int MidiKind = CustomDeviceKinds.Midi;

    /// <summary>The engine's chain number for a track's MIDI effects (chain 0 is its audio chain).</summary>
    public const int MidiChain = CustomDeviceKinds.MidiChain;

    /// <summary>The engine's kind for a Custom instrument (InstrumentKind::Custom).</summary>
    public const int InstrumentKind = CustomDeviceKinds.Instrument;

    /// <summary>The device index that names a track's instrument (on chain 0).</summary>
    public const int InstrumentDevice = CustomDeviceKinds.InstrumentDevice;

    /// <summary>How long a sample may be, in seconds.</summary>
    public const double MaxSampleSeconds = 600;

    /// <summary>What a new Custom instrument starts with (US8): two detuned saws through a
    /// low-pass filter, with an envelope.</summary>
    public const string InstrumentStarterScript =
        """
        // A custom instrument: write one voice, Nota plays as many as you ask for.
        // Change it and press Apply (Ctrl+S).
        export default device({
          kind: "instrument",
          name: "Custom",
          voices: 8,
          params: {
            cutoff: hz(2400, 40, 18000).describe("Filter cutoff"),
            detune: cents(7, 0, 50).describe("How far apart the two saws are"),
            release: ms(300, 5, 4000).describe("How long a note fades after it is let go"),
          },
          voice: {
            process() {
              const env = adsr(note.gate, 5, 200, 0.7, release);
              const spread = cents2ratio(detune);
              const osc = (saw(note.hz * spread) + saw(note.hz / spread)) * 0.25;
              const out = lowpass(osc, smooth(cutoff), 0.7) * env * note.velocity;
              return [out, out];
            },
          },
        });
        """;

    /// <summary>What a new Custom MIDI effect starts with (US6): every note plus a fifth above,
    /// an eighth note later, at half velocity.</summary>
    public const string MidiStarterScript =
        """
        // A custom MIDI effect. Change it and press Apply (Ctrl+S).
        export default device({
          kind: "midi",
          name: "Custom",
          params: {
            interval: int(7, -24, 24).describe("How many semitones above the echo plays"),
            delay: noteValue("1/8").describe("How late the echo plays"),
          },
          onNote(n) {
            send(n);
            send({ ...n, pitch: n.pitch + interval, velocity: n.velocity * 0.5, at: n.at + beats(delay) });
          },
        });
        """;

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

    private readonly CustomDevices _custom;
    private readonly TrackCollection _tracks;
    private readonly TrustStore _trust;
    private readonly Dictionary<string, string> _sources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _samples = new(StringComparer.Ordinal);   // fingerprint → WAV bytes
    private readonly object _gate = new();
    private DspIntrinsics? _library;

    /// <summary>A device's program or trust changed (the card and editor follow).</summary>
    public event Action? Changed;

    private readonly string? _libraryDir;

    /// <param name="libraryDir">The data folder's scripting/devices/: every script applied here
    /// is kept there by its program's fingerprint, so a device whose project lacks its script
    /// (pasted from another project, a bundle missing the file) finds it again. Null: none.</param>
    public CustomDeviceService(CustomDevices custom, TrackCollection tracks, TrustStore trust, string? libraryDir = null)
    {
        _custom = custom;
        _tracks = tracks;
        _trust = trust;
        _libraryDir = libraryDir;
    }

    // The script for a program fingerprint: this session's, else the library's.
    private string? SourceFor(string fp, int trackId)
    {
        if (TemplateFor(trackId)?.Scripts.TryGetValue(fp, out var embedded) == true) return embedded;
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
        return DspCompiler.Compile(text, LibraryFor(text), slots);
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
    public DspIntrinsics Library => _library ??= DspIntrinsics.FromJson(_custom.IntrinsicsJson(0));

    private DspIntrinsics? _midiLibrary;

    /// <summary>The library the engine offers for MIDI effects.</summary>
    public DspIntrinsics MidiLibrary => _midiLibrary ??= DspIntrinsics.FromJson(_custom.IntrinsicsJson(1));

    private DspIntrinsics? _instrumentLibrary;

    /// <summary>The library the engine offers for instruments.</summary>
    public DspIntrinsics InstrumentLibrary => _instrumentLibrary ??= DspIntrinsics.FromJson(_custom.IntrinsicsJson(2));

    /// <summary>The library for a device kind: 0 audio effect, 1 MIDI effect, 2 instrument.</summary>
    public DspIntrinsics LibraryOfKind(int kind) => kind switch { 1 => MidiLibrary, 2 => InstrumentLibrary, _ => Library };

    /// <summary>The library a script is compiled against: its kind's.</summary>
    public DspIntrinsics LibraryFor(string source) => LibraryOfKind(DspCompiler.KindOf(source));

    /// <summary>The kind of device on a chain slot: 0 audio effect, 1 MIDI effect, 2 instrument.</summary>
    public static int KindAt(int deviceIndex, int chain) => CustomDeviceKinds.KindAt(deviceIndex, chain);

    public DspCompileResult Compile(string source) => DspCompiler.Compile(source, LibraryFor(source));

    /// <summary>Errors in a script as the user types: the compiler's, then the engine's verifier.</summary>
    public IReadOnlyList<DspDiagnostic> Check(string source)
    {
        var result = Compile(source);
        if (!result.Ok) return result.Errors;
        return _custom.CheckProgram(result.Bytes) is { } e ? [ToDiagnostic(result.Program!, e, source)] : [];
    }

    /// <summary>Compile a script and give it to a device: one undo step ("Edit custom device")
    /// when <paramref name="checkpoint"/>. Applying here allows the text (FR-014).</summary>
    public CustomApplyResult Apply(int trackId, int deviceIndex, string source, bool checkpoint = true, int chain = 0) =>
        Apply(trackId, deviceIndex, source, checkpoint, chain, allow: true);

    // allow: false puts a source on a device without allowing it (a saved device that came from
    // elsewhere): the device runs it only if this Nota allowed that text before.
    private CustomApplyResult Apply(int trackId, int deviceIndex, string source, bool checkpoint, int chain, bool allow)
    {
        string previous = _custom.GetFingerprint(trackId, deviceIndex, chain: chain);
        var slots = SourceFor(previous, trackId) is { } old ? CompileStored(old).Program?.SlotIds : null;
        var result = DspCompiler.Compile(source, LibraryFor(source), slots ?? []);
        if (result.Ok && result.Program!.Kind != KindAt(deviceIndex, chain))
            return CustomApplyResult.Failed(new DspDiagnostic(1, 1, KindAt(deviceIndex, chain) switch
            {
                1 => "This is a MIDI effect: its script needs kind: \"midi\".",
                2 => "This is an instrument: its script needs kind: \"instrument\".",
                _ => "This is an audio effect: its script needs kind: \"audio\".",
            }));
        if (!result.Ok) return new CustomApplyResult(false, result.Errors, "");
        var program = result.Program!;
        string stored = program.SlotIds.SequenceEqual(program.Params.Select(p => p.Id))
            ? source : source + SlotMarker + string.Join(",", program.SlotIds);
        string fp = DspProgram.FingerprintOf(result.Bytes);
        lock (_gate) _sources[fp] = stored;
        bool trusted = allow || _trust.IsAllowed(Fingerprint.Of(source)), wasTrusted = !NeedsTrust(trackId, deviceIndex, chain);
        // Text this Nota has not allowed never reaches the audio thread trusted, not even for a
        // block: the gate closes before the program goes in (as Sync does).
        if (!trusted) _custom.SetTrusted(trackId, deviceIndex, false, chain);
        if (_custom.SetProgram(trackId, deviceIndex, result.Bytes, checkpoint, chain) is { } error)
        {
            // Refused (over the memory limit, say): the old program stays, and so does its trust.
            if (!trusted) _custom.SetTrusted(trackId, deviceIndex, wasTrusted, chain);
            return CustomApplyResult.Failed(ToDiagnostic(result.Program!, error, source));
        }
        if (allow) _trust.Allow(ItemId(fp), source);
        _custom.SetTrusted(trackId, deviceIndex, trusted, chain);
        Keep(fp, stored);
        var key = (trackId, DeviceIdOf(trackId, deviceIndex, chain));
        lock (_gate)
            if (_drafts.TryGetValue(key, out var d) && d.Source == source) _drafts.Remove(key);
        Changed?.Invoke();
        return new CustomApplyResult(true, [], fp);
    }

    /// <summary>The script behind a device's program; null when it is unknown (a device from a
    /// project whose source went missing) or the device is not custom.</summary>
    public string? SourceOf(int trackId, int deviceIndex, int chain = 0)
    {
        return SourceFor(_custom.GetFingerprint(trackId, deviceIndex, chain: chain), trackId) is { } stored ? Unpack(stored).Text : null;
    }

    private readonly Dictionary<string, DspProgram> _programs = new(StringComparer.Ordinal);

    /// <summary>A device's parameters as its script declares them (names, units, choices), in
    /// slot order; empty when its source is unknown.</summary>
    public IReadOnlyList<DspParam> ParamsOf(int trackId, int deviceIndex, int chain = 0) =>
        ProgramOf(trackId, deviceIndex, chain)?.Params ?? [];

    /// <summary>A device's program as its script compiles (its voices and sample names
    /// included); null when its source is unknown.</summary>
    public DspProgram? ProgramOf(int trackId, int deviceIndex, int chain = 0)
    {
        string fp = _custom.GetFingerprint(trackId, deviceIndex, chain: chain);
        if (SourceFor(fp, trackId) is not { } source) return null;
        lock (_gate)
            if (_programs.TryGetValue(fp, out var hit)) return hit;
        if (CompileStored(source).Program is not { } program) return null;
        lock (_gate) _programs[fp] = program;
        return program;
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

    public bool IsCustom(int trackId, int deviceIndex, int chain = 0) => KindAt(deviceIndex, chain) switch
    {
        1 => _tracks.FindById(trackId)?.Devices is { } md && deviceIndex >= 0 && deviceIndex < md.MidiEffectCount
            && md.GetMidiEffectKind(deviceIndex) == MidiKind,
        2 => _tracks.FindById(trackId)?.Devices.InstrumentKind == InstrumentKind,
        _ => _tracks.FindById(trackId)?.Devices.GetAudioEffectBuiltinKind(deviceIndex) == AudioKind,
    };

    // ---- samples (instruments, T121) ---------------------------------------------------------

    /// <summary>Load an audio file into a Custom instrument's sample slot (mixed to mono, at most
    /// <see cref="MaxSampleSeconds"/>). Not an undo step. Returns an error, or null.</summary>
    public string? LoadSample(int trackId, int slot, string path)
    {
        if (slot is < 0 or >= DspCompiler.MaxSamples) return Loc.T("custom.sample.slots");
        float[]? mono;
        double rate;
        try { mono = Nota.Engine.AudioMedia.DecodeMono(path, MaxSampleSeconds, out rate); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
        if (mono is not { Length: > 0 }) return Loc.T("custom.sample.unreadable");
        return SetSample(trackId, slot, SampleWav.Write(mono, rate)) ? null : Loc.T("custom.sample.refused");
    }

    /// <summary>Empty a sample slot.</summary>
    public void ClearSample(int trackId, int slot)
    {
        _custom.SetSample(trackId, InstrumentDevice, slot, [], 1, 48000);
        Changed?.Invoke();
    }

    private bool SetSample(int trackId, int slot, byte[] wav)
    {
        if (SampleWav.Read(wav) is not { } audio) return false;
        string fp = SampleWav.FingerprintOf(wav);
        lock (_gate) _samples[fp] = wav;
        KeepSample(fp, wav);
        bool ok = _custom.SetSample(trackId, InstrumentDevice, slot, audio.Frames, 1, audio.Rate, fp);
        if (ok) Changed?.Invoke();
        return ok;
    }

    /// <summary>A sample slot's length in seconds; 0 when it is empty, null when its audio is missing.</summary>
    public double? SampleSeconds(int trackId, int slot)
    {
        string fp = _custom.GetSampleFingerprint(trackId, InstrumentDevice, slot);
        if (IsZero(fp)) return 0;
        return SampleFor(fp, trackId) is { } wav ? SampleWav.Seconds(wav) : null;
    }

    // A sample's bytes: this session's, else the library's.
    private byte[]? SampleFor(string fp, int trackId) =>
        TemplateFor(trackId)?.Samples.GetValueOrDefault(fp) ?? SampleFor(fp);

    private byte[]? SampleFor(string fp)
    {
        lock (_gate)
            if (_samples.TryGetValue(fp, out var known)) return known;
        if (SampleDir is not { } dir || fp.Length != 64 || !fp.All(Uri.IsHexDigit)) return null;
        string path = Path.Combine(dir, fp + ".wav");
        byte[]? bytes;
        try { bytes = File.Exists(path) ? File.ReadAllBytes(path) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        if (bytes is null || SampleWav.FingerprintOf(bytes) != fp) return null;
        lock (_gate) _samples[fp] = bytes;
        return bytes;
    }

    private string? SampleDir => _libraryDir is null ? null : Path.Combine(_libraryDir, "samples");

    private void KeepSample(string fp, byte[] wav)
    {
        if (SampleDir is not { } dir) return;
        try
        {
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fp + ".wav");
            if (!File.Exists(path)) File.WriteAllBytes(path, wav);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Give an instrument the samples its state names (after undo, redo or a project opening).
    private bool SyncSamples(int trackId)
    {
        bool changed = false;
        for (int s = 0; s < DspCompiler.MaxSamples; s++)
        {
            string wanted = _custom.GetSampleFingerprint(trackId, InstrumentDevice, s);
            string loaded = _custom.GetSampleFingerprint(trackId, InstrumentDevice, s, loaded: true);
            if (wanted == loaded) continue;
            if (IsZero(wanted)) _custom.SetSample(trackId, InstrumentDevice, s, [], 1, 48000);
            else if (SampleFor(wanted, trackId) is { } wav && SampleWav.Read(wav) is { } audio)
                _custom.SetSample(trackId, InstrumentDevice, s, audio.Frames, 1, audio.Rate, wanted);
            // Missing here: the slot goes silent rather than keep its earlier audio, and the
            // state still names the sample, so it loads once it is found.
            else if (!IsZero(loaded)) _custom.SetSample(trackId, InstrumentDevice, s, [], 1, 48000, wanted);
            else continue;
            changed = true;
        }
        return changed;
    }

    /// <summary>A device's script came from elsewhere (a project, a preset) and is not allowed here.</summary>
    public bool NeedsTrust(int trackId, int deviceIndex, int chain = 0) =>
        SourceFor(_custom.GetFingerprint(trackId, deviceIndex, chain: chain), trackId) is { } s &&
        !_trust.IsAllowed(Fingerprint.Of(Unpack(s).Text));

    /// <summary>The user allowed a device's script: every device running it starts.</summary>
    public void Allow(int trackId, int deviceIndex, int chain = 0)
    {
        string fp = _custom.GetFingerprint(trackId, deviceIndex, chain: chain);
        if (SourceFor(fp, trackId) is not { } source) return;
        _trust.Allow(ItemId(fp), Unpack(source).Text);
        Sync();
    }

    /// <summary>Give every custom device the program its state names (after undo, redo or a
    /// project opening) and its trust. Returns how many devices changed program.</summary>
    public int Sync() => Sync(null);

    private int Sync(IReadOnlySet<int>? only)
    {
        int changed = 0;
        foreach (var (t, d, chain) in Devices())
        {
            if (only is not null && !only.Contains(t)) continue;
            if (KindAt(d, chain) == 2 && SyncSamples(t)) changed++;
            string wanted = _custom.GetFingerprint(t, d, chain: chain);
            string running = _custom.GetFingerprint(t, d, running: true, chain: chain);
            string? source = IsZero(wanted) ? null : SourceFor(wanted, t);
            bool allowed = source is not null && _trust.IsAllowed(Fingerprint.Of(Unpack(source).Text));
            // Close the gate before publishing any untrusted program to the audio thread.
            if (!allowed) _custom.SetTrusted(t, d, false, chain);
            if (wanted != running && source is not null)
            {
                var result = CompileStored(source);
                // A newer compiler may give other bytes: the device still runs its source.
                if (result.Ok && _custom.SetProgram(t, d, result.Bytes, chain: chain) is null)
                {
                    string now = DspProgram.FingerprintOf(result.Bytes);
                    if (now != wanted)
                    {
                        lock (_gate)
                        {
                            if (TemplateFor(t) is { } resources && resources.Scripts.ContainsKey(wanted))
                                _templateResources[t] = resources with
                                {
                                    Scripts = new Dictionary<string, string>(resources.Scripts) { [now] = source }
                                };
                            else _sources[now] = source;
                        }
                    }
                    changed++;
                }
                else allowed = false;
            }
            _custom.SetTrusted(t, d, allowed, chain);
        }
        if (changed > 0 && only is null) Changed?.Invoke();
        return changed;
    }

    /// <summary>How many custom devices wait for the user's Allow (the trust bar counts them).</summary>
    public int UntrustedCount() => Devices().Count(x => NeedsTrust(x.Track, x.Device, x.Chain));

    /// <summary>Every custom audio effect on a track's chain now.</summary>
    public IEnumerable<(int Track, int Device, int Chain)> Devices() => _custom.EnumerateDevices();

    // MIDI effects keep their identity in the upper half, so the two chains never share a key;
    // a track's instrument is -1 (a track has one).
    private long DeviceIdOf(int trackId, int deviceIndex, int chain = 0) => KindAt(deviceIndex, chain) switch
    {
        1 => (long)((_tracks.FindById(trackId)?.Devices.GetMidiEffectIdentity(deviceIndex) ?? 0) | (1UL << 63)),
        2 => -1,
        _ => _tracks.FindById(trackId)?.Devices.GetAudioEffectId(deviceIndex) ?? 0,
    };

    // Undo and device cards also call Sync(). A global cache entry would let an
    // unrelated device with a missing source start on the next refresh.
    private readonly Dictionary<int, CustomDeviceSources> _templateResources = new();
    private long _templateGeneration;

    private CustomDeviceSources? TemplateFor(int trackId)
    {
        lock (_gate)
            return _tracks.ProjectGeneration == _templateGeneration ? _templateResources.GetValueOrDefault(trackId) : null;
    }

    void IProjectCustomDevices.ApplyTracks(IReadOnlySet<int> trackIds, CustomDeviceSources resources)
    {
        foreach (var (fp, wav) in resources.Samples)
            if (SampleWav.FingerprintOf(wav) != fp) throw new InvalidDataException(fp);
        lock (_gate)
        {
            if (_templateGeneration != _tracks.ProjectGeneration)
            {
                _templateResources.Clear();
                _templateGeneration = _tracks.ProjectGeneration;
            }
            foreach (int id in trackIds) _templateResources[id] = resources;
        }
        Sync(trackIds);
    }

    CustomDeviceSources IProjectCustomDevices.CaptureTracks(IReadOnlySet<int> trackIds)
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        var samples = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (track, device, chain) in Devices())
        {
            if (!trackIds.Contains(track)) continue;
            string program = _custom.GetFingerprint(track, device, chain: chain);
            if (!IsZero(program))
                sources[program] = SourceFor(program, track) ??
                    throw new FileNotFoundException(Loc.T("track_templates.custom_missing"), program);
            if (KindAt(device, chain) != 2) continue;
            for (int slot = 0; slot < DspCompiler.MaxSamples; slot++)
            {
                string fp = _custom.GetSampleFingerprint(track, device, slot);
                if (!IsZero(fp))
                    samples[fp] = SampleFor(fp, track) ?? throw new FileNotFoundException(Loc.T("track_templates.custom_missing"), fp);
            }
        }
        return new CustomDeviceSources(sources, samples);
    }

    IReadOnlyDictionary<string, string> IProjectCustomDevices.Capture()
    {
        var used = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (t, d, chain) in Devices())
        {
            string fp = _custom.GetFingerprint(t, d, chain: chain);
            if (SourceFor(fp, t) is { } s) used[fp] = s;
        }
        return used;
    }

    IReadOnlyDictionary<string, byte[]> IProjectCustomDevices.CaptureSamples()
    {
        var used = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (t, d, chain) in Devices())
        {
            if (KindAt(d, chain) != 2) continue;
            for (int s = 0; s < DspCompiler.MaxSamples; s++)
            {
                string fp = _custom.GetSampleFingerprint(t, d, s);
                if (!IsZero(fp) && SampleFor(fp, t) is { } wav) used[fp] = wav;
            }
        }
        return used;
    }

    void IProjectCustomDevices.ApplySamples(IReadOnlyDictionary<string, byte[]> samples)
    {
        foreach (var (fp, wav) in samples)
        {
            if (SampleWav.FingerprintOf(wav) != fp) continue; // named by its content
            lock (_gate) _samples[fp] = wav;
            KeepSample(fp, wav);
        }
    }

    CustomDeviceSources? IProjectCustomDevices.CaptureDevice(int trackId, int deviceIndex, int chain)
    {
        string fp = _custom.GetFingerprint(trackId, deviceIndex, chain: chain);
        if (IsZero(fp) || SourceFor(fp, trackId) is not { } source) return null;
        var samples = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (KindAt(deviceIndex, chain) == 2)
            for (int s = 0; s < DspCompiler.MaxSamples; s++)
            {
                string sample = _custom.GetSampleFingerprint(trackId, deviceIndex, s);
                if (!IsZero(sample) && SampleFor(sample, trackId) is { } wav) samples[sample] = wav;
            }
        return new CustomDeviceSources(new Dictionary<string, string>(StringComparer.Ordinal) { [fp] = source }, samples);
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
    public DeviceDraft? DraftOf(int trackId, int deviceIndex, int chain = 0)
    {
        lock (_gate) return _drafts.GetValueOrDefault((trackId, DeviceIdOf(trackId, deviceIndex, chain)));
    }

    public void DiscardDraft(int trackId, int deviceIndex, int chain = 0)
    {
        lock (_gate) _drafts.Remove((trackId, DeviceIdOf(trackId, deviceIndex, chain)));
        Changed?.Invoke();
    }

    IReadOnlyList<DspLibraryEntry> ICustomDeviceAuthoring.Library() =>
        Library.All.Select(f => new DspLibraryEntry(f.Name, f.Family,
            f.Args.Select(a => a.Default is double d ? $"{a.Name}={d.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : a.Name).ToList(),
            f.Outputs, f.Description)).ToList();

    CustomDeviceScript ICustomDeviceAuthoring.Read(int trackId, int deviceIndex)
    {
        if (!IsCustom(trackId, deviceIndex)) throw new ArgumentException($"Device {deviceIndex} on track {trackId} is not a Custom audio effect");
        var fault = _custom.GetFault(trackId, deviceIndex);
        string state = NeedsTrust(trackId, deviceIndex) ? "untrusted" : fault.State switch
        {
            CustomFaultState.Running => "running",
            CustomFaultState.NoProgram => "no program",
            CustomFaultState.Untrusted => "untrusted",
            var f => "stopped: " + f.ToString(),
        };
        var ps = ParamsOf(trackId, deviceIndex)
            .Select(p => $"{p.Name} = {Format(p, _custom.GetParamDisplay(trackId, deviceIndex, p.Slot))}").ToList();
        return new CustomDeviceScript(trackId, deviceIndex, SourceOf(trackId, deviceIndex), DraftOf(trackId, deviceIndex)?.Source, state, ps);
    }

    IReadOnlyList<string> ICustomDeviceAuthoring.Check(string source) => Check(source).Select(d => d.ToString()).ToList();

    IReadOnlyList<PatchBlockEntry> ICustomDeviceAuthoring.PatchBlocks(string kind)
    {
        if (!DeviceBlocks.ScriptKinds.ContainsKey(kind)) throw new ArgumentException("kind is audioEffect, midiEffect or instrument");
        var blocks = new DeviceBlocks(kind, LibraryOfKind(kind switch { "midiEffect" => 1, "instrument" => 2, _ => 0 }));
        static string Port(DevicePortDef p) => $"{p.Name}: {p.Kind.ToString().ToLowerInvariant()}"
            + (p.Default is double d ? " = " + d.ToString(System.Globalization.CultureInfo.InvariantCulture) : "");
        return blocks.All.Select(b => new PatchBlockEntry(b.Type, b.Title, b.Group,
            b.Inputs.Select(Port).ToList(), b.Outputs.Select(Port).ToList(), b.Type switch
            {
                "param.out" => b.Description + " Its outputs are the patch's parameter ids.",
                "formula" => b.Description + " Its ports are its own \"inputs\" and \"outputs\".",
                "script" => b.Description + " A patch with a script box has nothing else.",
                _ => b.Description,
            })).ToList();
    }

    void ICustomDeviceAuthoring.Draft(int trackId, int deviceIndex, string source, string by, string request)
    {
        if (!IsCustom(trackId, deviceIndex)) throw new ArgumentException($"Device {deviceIndex} on track {trackId} is not a Custom audio effect");
        if (Check(source) is { Count: > 0 } errors) throw new ArgumentException(string.Join("\n", errors));
        lock (_gate) _drafts[(trackId, DeviceIdOf(trackId, deviceIndex))] = new DeviceDraft(source, by, request);
        Changed?.Invoke();
    }

    // The engine's refusal (a verifier error) as a diagnostic at the line it is about.
    private DspDiagnostic ToDiagnostic(DspProgram program, CustomProgramError e, string source)
    {
        int line = e.CodeOffset >= 0 ? program.LineAt(e.CodeOffset) : 0;
        var d = new DspDiagnostic(Math.Max(1, line), 1, e.Message);
        // A patch's program has the lowered script's lines: tell it against the box instead.
        if (PatchDocument.Looks(source) && PatchDocument.Parse(source).Doc is { } doc) return DevicePatchCompiler.Lower(doc, LibraryFor(source)).Map(d);
        return d;
    }

    private static bool IsZero(string fp) => fp.Length == 0 || fp.All(c => c == '0');

    // Trust records name an item; a device's is derived from its program.
    private static Guid ItemId(string fp) =>
        fp.Length >= 32 ? new Guid(Convert.FromHexString(fp[..32])) : Guid.Empty;
}
