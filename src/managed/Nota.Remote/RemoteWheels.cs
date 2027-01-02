// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Remote;

/// <summary>One phone's pitch wheel, modulation wheel and sustain (specs/167). They play the phone's
/// track straight from its socket, as notes do. A bend and a sustain are let go on the track they were
/// played on; modulation stays where it was left, as on the on-screen controller (specs/151). The
/// engine is called under the lock, so a repeat can't overtake a newer value.</summary>
/// <param name="send">Track, controller and value, as the engine takes them.</param>
internal sealed class RemoteWheels(Action<int, int, float> send)
{
    public const int Bend = 128, Modulation = 1, Sustain = 64;

    private readonly object _gate = new();
    private readonly Dictionary<int, (int Track, float Value, bool Held)> _wheels = [];

    /// <summary>The controller a <c>wheel</c> message names; null for an unknown name.</summary>
    public static int? Named(string name) => name switch
    {
        "bend" => Bend,
        "mod" => Modulation,
        "sus" => Sustain,
        _ => null,
    };

    /// <param name="held">A finger is on the wheel: it repeats what it says (<see cref="Repeat"/>).</param>
    public void Set(int controller, int track, double value, bool held)
    {
        float v = (float)Math.Clamp(value, controller == Bend ? -1 : 0, 1);
        lock (_gate)
        {
            if (_wheels.TryGetValue(controller, out var was) && was.Track != track) Rest(controller, was);
            _wheels[controller] = (track, v, held);
            send(track, controller, v);
        }
    }

    /// <summary>The phone plays <paramref name="track"/> now: what it held elsewhere is let go.</summary>
    public void Keep(int track)
    {
        lock (_gate)
            foreach (var (controller, wheel) in _wheels.Where(w => w.Value.Track != track).ToList())
            {
                _wheels.Remove(controller);
                Rest(controller, wheel);
            }
    }

    /// <summary>Let go of everything: the phone left the screen or went away.</summary>
    public void Release() => Keep(0);

    /// <summary>Another project is open: the tracks these were played on are gone.</summary>
    public void Forget()
    {
        lock (_gate) _wheels.Clear();
    }

    /// <summary>Repeat what the held wheels say. A take joins the values it gets with straight lines, so
    /// a wheel held still and then let go would otherwise play back as a slow slide.</summary>
    public void Repeat()
    {
        lock (_gate)
            foreach (var (controller, wheel) in _wheels)
                if (wheel.Held) send(wheel.Track, controller, wheel.Value);
    }

    private void Rest(int controller, (int Track, float Value, bool Held) wheel)
    {
        if (controller != Modulation && wheel.Value != 0) send(wheel.Track, controller, 0);
    }
}
