// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a device page's picture reads (specs/114): the device's parameters, the page and its
// knobs, the time for anything that moves, and the live measurements Nota already takes for the
// desktop cards (research R4) — an instrument's output spectrum, a device's scope telemetry, a
// dynamics device's gain reduction, the track's level, a MIDI effect's last note. Every tap is
// read lazily, at most once per frame, on the UI thread that renders; none touches the audio
// thread beyond the lock-free reads the cards already make.

using Nota.Application.Controllers;
using Nota.Engine;

namespace Nota.Application.Displays;

public sealed class DisplayContext
{
    private readonly Nota.Engine.Engine _engine;
    private readonly DisplayState _state;
    private float[]? _scope;
    private int _scopeN = -1;
    private double? _level, _gr, _lvl01;

    public DisplayContext(Nota.Engine.Engine engine, Track track, DeviceAddress address, DisplayParams p, DisplayState state, double time,
        string typeKey, string deviceName, int page, string pageName, IReadOnlyList<string?> knobs, int turning)
    {
        _engine = engine;
        Track = track;
        _state = state;
        Address = address;
        P = p;
        Time = time;
        TypeKey = typeKey;
        DeviceName = deviceName;
        Page = page;
        PageName = pageName;
        Knobs = knobs;
        Turning = turning;
    }

    public DeviceAddress Address { get; }
    public int TrackId => Address.TrackId;
    public Track Track { get; }
    public DisplayParams P { get; }
    /// <summary>Seconds, for anything that moves (an LFO, a playhead).</summary>
    public double Time { get; }
    public string TypeKey { get; }
    public string DeviceName { get; }
    public int Page { get; }
    public string PageName { get; }
    /// <summary>The page's eight parameter names (null = an empty knob).</summary>
    public IReadOnlyList<string?> Knobs { get; }
    /// <summary>The knob being turned (0..7), −1 for none.</summary>
    public int Turning { get; }
    /// <summary>The page's knob positions, 0..1 (null = an empty knob).</summary>
    public IReadOnlyList<double?> Values { get => _values ??= KnobValues(); init => _values = value; }
    private IReadOnlyList<double?>? _values;
    /// <summary>The Drum Rack chain a Pad page shows, −1 for none, and its level since it was last struck (specs/163).</summary>
    public int Pad { get; init; } = -1;
    public IReadOnlyList<(long Ms, float Level)> PadHit { get; init; } = [];
    public Transport Transport => _engine.Transport;
    public TrackCollection Tracks => _engine.Tracks;
    public Mixer Mixer => _engine.Mixer;
    public Session Session => _engine.Session;
    public Recorder Recorder => _engine.Recorder;
    public AudioIo Audio => _engine.Audio;
    public DisplayState State => _state;
    public bool Playing => _engine.Transport.IsPlaying;
    /// <summary>What the header names in place of the device and page (a pad, a clip), set while the picture is drawn.</summary>
    public string? Title { get; set; }

    /// <summary>Seconds since the track's newest note began and since the last one ended; −1 when none is
    /// held, or none was heard yet.</summary>
    public (double On, double Off) Note()
    {
        _notes ??= _state.Notes.Update(Track, Time);
        return _notes.Value;
    }
    private (double, double)? _notes;

    /// <summary>The bar and beat a song position falls in, both counted from 1.</summary>
    public (int Bar, int Beat) BarOf(double beats)
    {
        _meter ??= _engine.Transport.GetMeterMarkers();
        beats = Math.Max(0, beats);
        double at = 0;
        for (int i = 0; ; i++)
        {
            var m = i < _meter.Length ? _meter[i] : new MeterMarker(0, 4, 4);
            double unit = 4.0 / Math.Max(1, m.Denominator), bar = Math.Max(1, m.Numerator) * unit;
            double next = i + 1 < _meter.Length ? at + (_meter[i + 1].Bar - m.Bar) * bar : double.PositiveInfinity;
            if (beats >= next) { at = next; continue; }
            double into = beats - at + 1e-9;
            int bars = (int)(into / bar);
            return (m.Bar + bars + 1, (int)((into - bars * bar) / unit) + 1);
        }
    }
    private MeterMarker[]? _meter;

    /// <summary>What <paramref name="key"/> holds, made anew by <paramref name="read"/> at most once per
    /// <paramref name="seconds"/> or when the key changes.</summary>
    public float[]? Kept(string key, double seconds, Func<float[]?> read) => _state.Kept(key, Time, seconds, read);

    /// <summary>A sample as min/max pairs, read once while its page is watched; null when it is gone.</summary>
    public float[]? Wave(long sampleId) => _state.Wave(_engine.Audio, sampleId);

    /// <summary>The name of the knob being turned, or null.</summary>
    public string? TurningName => Turning >= 0 && Turning < Knobs.Count ? Knobs[Turning] : null;

    /// <summary>Whether <paramref name="name"/> is the parameter being turned.</summary>
    public bool IsTurning(string name) => TurningName is { } n && string.Equals(n, name, StringComparison.OrdinalIgnoreCase);

    private double?[] KnobValues()
    {
        var values = new double?[DevicePage.Knobs];
        for (int k = 0; k < values.Length; k++)
            values[k] = k < Knobs.Count && Knobs[k] is { Length: > 0 } n && P.Has(n) ? P.N(n) : null;
        return values;
    }

    // ---- live taps ----------------------------------------------------------------------------

    /// <summary>The instrument's output spectrum: 64 log bands 20 Hz–20 kHz in dB (−120 = silent).
    /// Smoothed across frames — quick to rise, slow to fall. Empty when the device is not the
    /// track's instrument.</summary>
    public double[] Spectrum()
    {
        if (Address.Section != FocusSection.Instrument) return _state.Silent;
        _state.Spectrum.Update(Track, _engine.Audio.SampleRate);
        return _state.Spectrum.Bands;
    }

    /// <summary>The device's scope telemetry (its own layout, see each card); count read.</summary>
    public int Scope(out float[] data, int max = 8192)
    {
        if (_scopeN < 0)
        {
            _scope = _state.ScopeBuffer(max);
            _scopeN = Address.Section switch
            {
                FocusSection.Audio when Address.Rack is null => Track.Devices.ReadAudioEffectScope(Address.Index, _scope, _scope.Length),
                FocusSection.Instrument => Track.ReadInstrumentScope(_scope),
                FocusSection.Midi => Track.Devices.ReadMidiEffectScope(Address.Index, _scope),
                _ => 0,
            };
        }
        data = _scope!;
        return Math.Max(0, _scopeN);
    }

    /// <summary>The device's gain reduction in dB (≥ 0); 0 for devices without one.</summary>
    public double GainReduction() => _gr ??= Address.Section == FocusSection.Audio && Address.Rack is null
        ? Math.Max(0, Track.Devices.GetAudioEffectGainReduction(Address.Index)) : 0;

    /// <summary>The track's output peak in dB (−90 when silent).</summary>
    public double TrackLevelDb()
    {
        if (_level is { } l) return l;
        double peak = _engine.Mixer.TryReadTrackMeter(TrackId, out var m) ? Math.Max(m.PeakLeft, m.PeakRight) : 0;
        return (_level = peak > 1e-5 ? 20 * Math.Log10(peak) : -90).Value;
    }

    /// <summary>The track's level as 0..1 on a −60..0 dB scale, smoothed (falls slowly).</summary>
    public double TrackLevel() => _lvl01 ??= _state.SmoothLevel(Math.Clamp((TrackLevelDb() + 60) / 60, 0, 1));

    /// <summary>The track level over the last ~4 s (0..1 per frame, oldest first), one entry added per frame.</summary>
    public IReadOnlyList<double> LevelHistory() => _state.History(TrackLevel());

    /// <summary>A MIDI effect's last note in / out (−1 none).</summary>
    public (int In, int Out) MidiLast() => Address.Section == FocusSection.Midi
        ? (Track.Devices.GetMidiEffectLastIn(Address.Index), Track.Devices.GetMidiEffectLastOut(Address.Index)) : (-1, -1);

    /// <summary>The playhead in beats and the tempo, for patterns that run with the song.</summary>
    public double Beats => _engine.Transport.PositionBeats;
}

/// <summary>What a watched device page keeps between frames: the spectrum's smoothing, the
/// level's fall, a scope buffer. One per watched (device, page) in the hub.</summary>
public sealed class DisplayState
{
    internal readonly DisplaySpectrum Spectrum = new();
    internal readonly NoteClock Notes = new();
    internal readonly double[] Silent = Enumerable.Repeat(-120.0, DisplaySpectrum.BandCount).ToArray();
    private float[] _scope = Array.Empty<float>();
    private double _level;
    private readonly List<double> _history = new();
    private bool _pushed;

    // The waves of the samples shown lately: hits that alternate between pads read each one once.
    private const int WavePoints = 1024, WavesKept = 32;
    private readonly Dictionary<long, float[]> _waves = [];

    internal float[]? Wave(AudioIo audio, long sampleId)
    {
        if (sampleId == 0) return null;
        if (_waves.TryGetValue(sampleId, out var wave)) return wave;
        wave = new float[WavePoints * 2];
        if (audio.ReadSamplePeaks(sampleId, wave) == 0) return null;
        if (_waves.Count >= WavesKept) _waves.Clear();
        return _waves[sampleId] = wave;
    }

    internal PendulumModel.Snapshot? Pendulum;

    private string _keptKey = "";
    private double _keptAt;
    private float[]? _kept;

    internal float[]? Kept(string key, double now, double seconds, Func<float[]?> read)
    {
        if (key == _keptKey && now - _keptAt < seconds && now >= _keptAt) return _kept;
        (_keptKey, _keptAt) = (key, now);
        return _kept = read();
    }

    // The waves of an audio track's clips near the playhead. A stretched clip's wave follows its markers,
    // which nothing here can see, so each is read again after a while.
    private readonly Dictionary<int, (object Key, double At, float[]? Wave)> _clips = new();

    internal float[]? Clip(int index, object key, double now, Func<float[]?> read)
    {
        const double fresh = 2;
        if (_clips.TryGetValue(index, out var kept) && kept.Key.Equals(key) && now - kept.At < fresh && now >= kept.At) return kept.Wave;
        if (_clips.Count > 16) _clips.Clear();
        var wave = read();
        _clips[index] = (key, now, wave);
        return wave;
    }

    /// <summary>The output of the track, left and right, one entry per frame, oldest first.</summary>
    internal readonly List<(float L, float R)> Output = new();

    /// <summary>Called once per rendered frame.</summary>
    public void NextFrame() => _pushed = false;

    internal IReadOnlyList<double> History(double v)
    {
        if (!_pushed) { _history.Add(v); if (_history.Count > 128) _history.RemoveAt(0); _pushed = true; }
        return _history;
    }

    internal float[] ScopeBuffer(int n) => _scope.Length >= n ? _scope : _scope = new float[n];

    internal double SmoothLevel(double v)
    {
        _level = v > _level ? v : _level * 0.85 + v * 0.15;
        return _level;
    }
}

/// <summary>When the notes of a track began and ended, from which of them sound now: what an envelope's
/// playhead follows (specs/163 FR-002).</summary>
public sealed class NoteClock
{
    private ulong _low, _high;
    private double _on = double.NaN, _off = double.NaN;

    internal (double On, double Off) Update(Track track, double now)
    {
        track.ReadSoundingNotes(out ulong low, out ulong high);
        return Update(low, high, now);
    }

    /// <summary>Take the notes sounding at <paramref name="now"/>, as a 128-bit set.</summary>
    public (double On, double Off) Update(ulong low, ulong high, double now)
    {
        bool before = (_low | _high) != 0, held = (low | high) != 0;
        if (((low & ~_low) | (high & ~_high)) != 0) { _on = now; _off = double.NaN; }
        else if (before && !held) _off = now;
        (_low, _high) = (low, high);
        return (held && !double.IsNaN(_on) ? now - _on : -1, !held && !double.IsNaN(_off) ? now - _off : -1);
    }
}
