// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// The test output must preserve duplicates so the generic feedback check can detect them.
namespace Nota.SmokeTest;

internal static class MidiFeedbackSuppressionTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        using var engine = new Nota.Engine.Engine();
        engine.Midi.AddTestPort("P");
        byte[] first = [0xB0, 0x10, 0x40];
        byte[] next = [0xB0, 0x10, 0x41];
        bool sent = engine.Midi.TrySend("test:P", first)
            && engine.Midi.TrySend("test:P", first)
            && engine.Midi.TrySend("test:P", next);
        var messages = engine.Midi.ReadTestOutput("P");
        yield return (sent && messages.Count == 3 && messages[0].Bytes.SequenceEqual(first)
            && messages[1].Bytes.SequenceEqual(first) && messages[2].Bytes.SequenceEqual(next),
            $"MIDI test output preserves duplicate packets and order (received {messages.Count})");
    }
}
