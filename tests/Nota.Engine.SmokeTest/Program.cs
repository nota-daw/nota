// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;

string dataDirectory = Directory.CreateTempSubdirectory("nota-managed-engine-").FullName;
try
{
    Engine.SetDataDirectory(dataDirectory);
    using var engine = new Engine();
    Track track = engine.Tracks.AddInstrument();
    track.SetPan(-0.2f);
    int clip = track.Clips.AddMidi(0, 4);
    MidiNote[] phrase = [new(60, 0, 1, 0.8f), new(64, 1.25, 0.5, 0.75f, IsMuted: true)];
    track.Clips.SetNotes(clip, phrase);
    Check(track.Clips.GetNotes(clip).SequenceEqual(phrase), "MIDI note fields round trip");
    Check(engine.Tracks.Count == 1 && engine.Tracks.At(0)?.Id == track.Id, "enumeration locates the authored track");

    engine.Transport.SetBpm(120);
    engine.Transport.Seek(0);
    engine.Transport.Play();
    var stereo = new float[4800 * 2];
    engine.RenderOffline(stereo, 48_000);
    Check(stereo.All(float.IsFinite) && stereo.Any(value => Math.Abs(value) > 0.001f), "offline stereo render is audible and finite");
    Check(engine.Transport.PositionBeats > 0 && engine.Transport.TryGetSnapshot(out var snapshot)
        && snapshot.IsPlaying && snapshot.Bpm == 120, "transport advances and publishes a playing block snapshot");

    engine.Reset();
    Track replacement = engine.Tracks.AddInstrument();
    Check(replacement.Id == track.Id && !track.IsAvailable && replacement.IsAvailable,
        "reset expires handles even when the new project reuses their IDs");
    Throws<InvalidOperationException>(() => track.Clips.AddMidi(0, 4));
    Check(replacement.Clips.AddMidi(0, 4) == 0, "expired track cannot create a clip on the replacement");

    engine.Dispose();
    Check(!replacement.IsAvailable, "disposal expires track references");
    Throws<ObjectDisposedException>(() => engine.Transport.Play());
    engine.Dispose();
}
finally
{
    Directory.Delete(dataDirectory, recursive: true);
}

Console.WriteLine("NOTA.ENGINE SMOKE TEST PASSED");

static void Check(bool success, string label)
{
    if (!success) throw new InvalidOperationException(label);
    Console.WriteLine($"  [PASS] {label}");
}

static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}
