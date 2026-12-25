// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.OnScreenController;

/// <summary>The controller's pitch wheel, mod wheel and sustain (specs/151 R13). They play the shown
/// track. Leaving it centres its pitch wheel and lifts its sustain; its mod wheel stays where it was
/// left and is there again when the track comes back.</summary>
/// <param name="send">Track, controller and value, as the engine takes them.</param>
public sealed class PlayExpression(Action<int, int, float> send)
{
    public const int PitchWheel = 128, Modulation = 1, Pedal = 64;

    private readonly Dictionary<int, double> _modulation = [];
    private readonly HashSet<int> _touched = [];

    /// <summary>The track that is played; 0 when there is none.</summary>
    public int TrackId { get; private set; }

    /// <summary>−1 to 1, and 0 at rest. The instrument has its own range.</summary>
    public double Bend { get; private set; }

    /// <summary>0 to 1.</summary>
    public double Mod => _modulation.GetValueOrDefault(TrackId);

    public bool Sustain { get; private set; }

    public event Action? Changed;

    /// <summary>What the hands hold belonged to the track that was left: a drag ends here.</summary>
    public event Action? Left;

    /// <param name="trackId">0 when nothing can be played.</param>
    public void SetTrack(int trackId)
    {
        if (trackId == TrackId) return;
        SetBend(0);
        SetSustain(false);
        TrackId = trackId;
        Left?.Invoke();
        Changed?.Invoke();
    }

    public void SetBend(double bend)
    {
        bend = Math.Clamp(bend, -1, 1);
        if (TrackId == 0 || bend == Bend) return;
        Bend = bend;
        Send(PitchWheel, bend);
    }

    public void SetMod(double mod)
    {
        mod = Math.Clamp(mod, 0, 1);
        if (TrackId == 0 || mod == Mod) return;
        _modulation[TrackId] = mod;
        Send(Modulation, mod);
    }

    public void SetSustain(bool on)
    {
        if (TrackId == 0 || on == Sustain) return;
        Sustain = on;
        Send(Pedal, on ? 1 : 0);
    }

    /// <summary>A hand takes a wheel, or lets it go. A take joins the values it gets with straight
    /// lines, so a wheel that is held still says so (<see cref="Hold"/>): without that, a bend held
    /// for a bar and let go would play back as a slow slide.</summary>
    public void Touch(int controller, bool on)
    {
        if (on) _touched.Add(controller); else _touched.Remove(controller);
        if (on) Repeat(controller);
    }

    /// <summary>Repeats what the held wheels say. Called on the view's tick.</summary>
    public void Hold()
    {
        foreach (int controller in _touched) Repeat(controller);
    }

    private void Repeat(int controller)
    {
        if (TrackId != 0) send(TrackId, controller, (float)(controller == PitchWheel ? Bend : Mod));
    }

    /// <summary>Another project is open: its tracks have the old ids and none of the old values.</summary>
    public void Forget()
    {
        _modulation.Clear();
        (Bend, Sustain) = (0, false);
        Left?.Invoke();
        Changed?.Invoke();
    }

    private void Send(int controller, double value)
    {
        send(TrackId, controller, (float)value);
        Changed?.Invoke();
    }
}
