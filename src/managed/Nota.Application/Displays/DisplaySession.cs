// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The LED frames of the device pages someone is watching (specs/114, specs/151): Nota Remote's
// Macros screens and the app's own controller. A page is rendered at most once per tick however
// many watch it, keeps its bytes while the picture is unchanged, and is forgotten when nobody has
// asked for it for a while. A knob that moves (on a surface, a controller, the mouse or
// automation) puts its name and value in the header for about a second. UI thread only.

using System.Diagnostics;
using Nota.Application.Controllers;
using Nota.Engine;

namespace Nota.Application.Displays;

/// <summary>A watched device page: the frame it last rendered and that frame's sequence number.</summary>
public sealed class DisplayPage
{
    // Its display state, parameter access and last knob values (to spot a turn).
    internal readonly DisplayState State = new();
    internal DisplayParams? Params;
    internal string ParamsKey = "";
    internal readonly double[] Knob = Enumerable.Repeat(double.NaN, DevicePage.Knobs).ToArray();
    internal int TurnKnob = -1;
    internal int Pad = -1;
    internal long TurnUntil;
    internal int RenderedTick = -1;
    internal long LastUsed;
    private string? _base64;

    /// <summary>The frame as RLE4; the same array until the picture changes. Null before the first.</summary>
    public byte[]? Bytes { get; private set; }
    /// <summary>Goes up by one with every new picture.</summary>
    public int Seq { get; private set; }
    /// <summary><see cref="Bytes"/> in base64, encoded once per picture.</summary>
    public string? Base64 => Bytes is null ? null : _base64 ??= Convert.ToBase64String(Bytes);

    internal void Show(byte[] bytes)
    {
        if (Bytes is not null && bytes.AsSpan().SequenceEqual(Bytes)) return;
        Bytes = bytes;
        _base64 = null;
        Seq++;
    }
}

public sealed class DisplaySession
{
    private const long OverlayMs = 1100;
    private const long IdleMs = 5000;

    private readonly Nota.Engine.Engine _engine;
    private readonly Func<long> _clock;
    private readonly Dictionary<string, DisplayPage> _pages = new();
    private readonly LedFrame _frame = new();

    /// <summary>Which Drum Rack pad each rack's Pad page shows, for a session with one surface (specs/163).</summary>
    public PadFocus Pads { get; }
    /// <summary>The same for one more surface: a phone beside others.</summary>
    public PadFocus NewPads() => new(_clock);
    private int _tick;

    /// <param name="engine">The engine the pages read.</param>
    /// <param name="clock">Milliseconds since some start; the system's clock when null.</param>
    public DisplaySession(Nota.Engine.Engine engine, Func<long>? clock = null)
    {
        _engine = engine;
        if (clock is null)
        {
            var watch = Stopwatch.StartNew();
            clock = () => watch.ElapsedMilliseconds;
        }
        _clock = clock;
        Pads = new PadFocus(clock);
    }

    /// <summary>A new UI tick: each page may render once more.</summary>
    public void NextTick() => _tick++;

    /// <summary>What tells two pages apart: the device, what it is, the page, and whose shown pad it has.</summary>
    public static string Key(WalkedDevice dev, int page)
        => $"{dev.Address}|{dev.TypeKey}|{page}" + (page < dev.ExtraPages && dev.Pads is { } pads ? $"|{pads.Id}" : "");

    /// <summary>A surface moved knob <paramref name="knob"/> of a page: show it at once.</summary>
    public void Turned(WalkedDevice dev, int page, int knob)
    {
        if (dev.Pages[page].Knobs[knob] is { } p && ControlParams.OfPad(p)) dev.Pads?.Touch(p.TrackId);
        if (!_pages.TryGetValue(Key(dev, page), out var shown)) return;
        shown.TurnKnob = knob;
        shown.TurnUntil = _clock() + OverlayMs;
    }

    /// <summary>Forget every page (another project).</summary>
    public void Clear()
    {
        _pages.Clear();
        Pads.Clear();
    }

    /// <summary>Forget pages nobody has watched for a while.</summary>
    public void Expire()
    {
        if (_pages.Count == 0) return;
        long cutoff = _clock() - IdleMs;
        foreach (var k in _pages.Where(kv => kv.Value.LastUsed < cutoff).Select(kv => kv.Key).ToList()) _pages.Remove(k);
    }

    /// <summary>Page <paramref name="pg"/> of <paramref name="dev"/>, rendered once this tick.</summary>
    public DisplayPage Render(WalkedDevice dev, int pg)
    {
        long now = _clock();
        string key = Key(dev, pg);
        if (!_pages.TryGetValue(key, out var shown)) _pages[key] = shown = new DisplayPage();
        shown.LastUsed = now;
        if (shown.RenderedTick == _tick) return shown;
        shown.RenderedTick = _tick;

        var page = dev.Pages[pg];
        var track = FindTrack(dev.Address.TrackId);
        if (track is null) return shown;
        // Parameter access by name, rebuilt when the device changes shape.
        string pk = dev.TypeKey + "|" + ParamCount(track.Devices, dev.Address);
        if (shown.Params is null || shown.ParamsKey != pk) { shown.Params = new DisplayParams(track, dev.Address); shown.ParamsKey = pk; }

        // Another pad's knobs stand elsewhere: that is not a turn (specs/163).
        int pad = page.Knobs.FirstOrDefault(p => p is not null && ControlParams.OfPad(p))?.DeviceIndex ?? -1;
        if (pad != shown.Pad)
        {
            shown.Pad = pad;
            Array.Fill(shown.Knob, double.NaN);
            shown.TurnUntil = 0;
        }

        // A knob that moved since the last frame (anyone's hand) takes the header.
        var names = new string?[DevicePage.Knobs];
        for (int k = 0; k < names.Length; k++)
        {
            var p = k < page.Knobs.Count ? page.Knobs[k] : null;
            names[k] = p?.Name;
            if (p is null) { shown.Knob[k] = double.NaN; continue; }
            double v = ControlParams.Get(FindTrack(p.TrackId), p);
            if (!double.IsNaN(shown.Knob[k]) && Math.Abs(v - shown.Knob[k]) > 0.0015) { shown.TurnKnob = k; shown.TurnUntil = now + OverlayMs; }
            shown.Knob[k] = v;
        }
        int turning = now < shown.TurnUntil ? shown.TurnKnob : -1;
        string? overlay = null;
        if (turning >= 0 && page.Knobs[turning] is { } tp)
            overlay = DisplayRenderer.Overlay(tp.Name, ControlParams.Text(FindTrack(tp.TrackId), tp, shown.Knob[turning]));

        shown.State.NextFrame();
        var ctx = new DisplayContext(_engine, track, dev.Address, shown.Params, shown.State, now / 1000.0, dev.TypeKey,
            DisplayRenderer.ShortName(dev.Name), pg, page.Name, names, turning)
        {
            Values = Array.ConvertAll(shown.Knob, v => double.IsNaN(v) ? (double?)null : v),
            Pad = pad,
            PadHit = dev.Pads?.Hit(track.Id) ?? [],
        };
        DisplayRenderer.Render(ctx, _frame, overlay);
        shown.Show(_frame.Rle4());
        return shown;
    }

    private Track? FindTrack(int trackId) => trackId > 0 ? _engine.Tracks.FindById(trackId) : null;

    private static int ParamCount(DeviceChain devices, DeviceAddress a) => a.Section switch
    {
        FocusSection.Track => 0,
        FocusSection.Instrument => devices.GetPluginParameterCount(-1),
        FocusSection.Audio => devices.GetAudioEffectParameterCount(a.Index) + devices.GetPluginParameterCount(a.Index) * 1000,
        _ => devices.GetMidiEffectParameterCount(a.Index),
    };
}
