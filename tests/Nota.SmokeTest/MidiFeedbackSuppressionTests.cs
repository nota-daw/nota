// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Plumbing #1021 leans on: a direct send to a MIDI test port's output is readable back, and the
// test port's wire carries every packet in order — identical bytes included. The suppression
// itself is application-layer (ControllerService.SendLeds) and asserted end to end by the
// --generic-feedback harness in Nota.ModularUiTest.

using Nota.Engine;

namespace Nota.SmokeTest;

internal static class MidiFeedbackSuppressionTests
{
    private const double Sr = 48000.0;
    private const double Spb = Sr * 60.0 / 120.0;
    private const int Chunk = 256;

    public static IEnumerable<(bool, string)> Run()
    {
        yield return DirectSendIsVisible();
        foreach (var r in SuppressionByEncodedStep()) yield return r;
    }

    // The harness's own plumbing: nota_midi_send to a test port's output must be readable back.
    // If this fails, nothing below can observe controller feedback at all.
    private static (bool, string) DirectSendIsVisible()
    {
        using var e = Engine();
        e.Midi.AddTestPort("P");
        bool sent = e.Midi.TrySend("test:P", new byte[] { 0xB0, 0x3C, 0x7F, 0x00 });
        Beats(e, 0.25);
        var got = e.Midi.ReadTestOutput("P");
        return (sent && got.Count == 1 && got[0].Bytes.SequenceEqual(new byte[] { 0xB0, 0x3C, 0x7F, 0x00 }),
            $"a direct send lands in the test output (sent={sent}, {got.Count} msg(s))");
    }

    // The wire itself never drops a packet: identical bytes arrive twice, in order, and so does a
    // packet whose bytes differ. That is what makes #1021 an application-layer rule — the
    // controller feedback must not re-send identical bytes — and what the --generic-feedback
    // harness in Nota.ModularUiTest asserts against the real ControllerService.
    private static IEnumerable<(bool, string)> SuppressionByEncodedStep()
    {
        using var e = Engine();
        e.Midi.AddTestPort("P");
        var first = new byte[] { 0xB0, 0x3C, 0x7F, 0x00 };
        var same = new byte[] { 0xB0, 0x3C, 0x7F, 0x00 };
        var next = new byte[] { 0xB0, 0x3C, 0x00, 0x41 };
        bool a = e.Midi.TrySend("test:P", first);
        Beats(e, 0.2);
        bool b = e.Midi.TrySend("test:P", same);
        Beats(e, 0.2);
        bool c = e.Midi.TrySend("test:P", next);
        Beats(e, 0.2);
        var got = e.Midi.ReadTestOutput("P").Select(m => m.Bytes).ToList();
        bool sameBytes = got.Count == 3 && got[0].SequenceEqual(first) && got[1].SequenceEqual(same) && got[2].SequenceEqual(next);
        yield return (a && b && c && sameBytes,
            $"the wire carries what was sent, in order (sent {a}/{b}/{c}, {got.Count} msg(s))");
    }

    private static Nota.Engine.Engine Engine()
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        return e;
    }

    private static void Beats(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk) { e.RenderOffline(b, Chunk, Sr); e.Poll(); }
    }
}