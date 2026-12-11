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
    Check(engine.Transport.TrySetMeterMarkers([new MeterMarker(0, 7, 8)]), "transport accepts a bar-zero meter marker");
    Check(engine.Transport.GetMeterMarkers() is [{ Numerator: 7, Denominator: 8 }], "meter markers round trip");
    engine.Transport.SetLoop(true, 0, 4);
    Check(engine.Transport.LoopEnabled && engine.Transport.LoopEnd == 4, "transport exposes the active loop region");
    engine.Mixer.SetMasterVolume(0.75f);
    track.SetVolume(0.5f);
    Check(engine.Mixer.MasterVolume == 0.75f && track.TryGetSnapshot(out var trackState) && trackState.Volume == 0.5f,
        "master and track gains round trip through the engine");

    engine.Transport.SetBpm(120);
    engine.Transport.Seek(0);
    engine.Transport.Play();
    var stereo = new float[4800 * 2];
    engine.RenderOffline(stereo, 48_000);
    Check(stereo.All(float.IsFinite) && stereo.Any(value => Math.Abs(value) > 0.001f), "offline stereo render is audible and finite");
    Check(engine.Transport.PositionBeats > 0 && engine.Transport.TryGetSnapshot(out var snapshot)
        && snapshot.IsPlaying && snapshot.Bpm == 120, "transport advances and publishes a playing block snapshot");

    Span<TrackMeter> meters = stackalloc TrackMeter[1];
    Check(engine.Mixer.ReadTrackMeters(meters) >= 1 && meters[0].TrackId == track.Id, "bulk metering reports the authored track");

    engine.Transport.Stop();
    engine.History.Clear();
    track.Clips.Move(clip, 4);
    Check(track.Clips.TryGetSnapshot(clip, out var moved) && moved.StartBeat == 4, "clip moves at its current position");
    Check(engine.History.CanUndo && engine.History.Undo() && track.Clips.TryGetSnapshot(clip, out var restored)
        && restored.StartBeat == 0, "history restores the clip without invalidating the track");

    engine.Session.AddMidiClip(track, 0);
    engine.Session.SetNotes(track, 0, phrase);
    Check(engine.Session.GetSlotState(track, 0) == SlotState.Filled && engine.Session.GetNotes(track, 0).SequenceEqual(phrase),
        "session slots expose positional MIDI authoring");
    int lane = track.Automation.Add(AutomationTarget.Volume);
    track.Automation.SetPoints(lane, [new AutomationPoint(0, 0.5f)]);
    Span<AutomationPoint> points = stackalloc AutomationPoint[1];
    Check(track.Automation.ReadPoints(lane, points) == 1 && points[0].Value == 0.5f,
        "automation points round trip through a track's lanes");

    AudioEffect effect = track.Devices.AddAudioEffect(4) ?? throw new InvalidOperationException("Cannot add Utility.");
    AudioEffect following = track.Devices.AddAudioEffect(2) ?? throw new InvalidOperationException("Cannot add Reverb.");
    effect.Move(1);
    effect.SetBypassed(true);
    Check(effect.TryGetIndex(out int effectIndex) && effectIndex == 1 && effect.IsBypassed && !following.IsBypassed,
        "an audio effect handle follows its identity after a reorder");

    var rack = track.Devices.AddAudioEffect(5)?.AsRack() ?? throw new InvalidOperationException("Cannot add an audio effect rack.");
    int chain = rack.AddChain();
    Check(chain >= 0 && rack.AddAudioEffect(chain, 4) >= 0, "an effect rack exposes positional chains and child effects");

    Track nestedHost = engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
    int nestedChain = nestedHost.Rack.AddChain((int)InstrumentKind.DrumRack);
    EffectRack nested = nestedHost.Rack.NestedRack(nestedChain);
    int nestedSubChain = nested.AddChain();
    Check(nestedChain >= 0 && nested.ChainCount == 1 && nestedSubChain >= 0 && nested.AddAudioEffect(nestedSubChain, 4) >= 0,
        "a nested rack is addressed by its positional chain and exposes its own positional chains");

    engine.Tracks.Move(nestedHost, 0);
    Check(engine.Tracks.FindById(track.Id) == track && track.Clips.GetNotes(clip).SequenceEqual(phrase),
        "track lookup follows its identity after a reorder");

    using (var audition = engine.Preview.CreateAuditionRig())
    {
        Check(audition.SetInstrument(0) && audition.Render([new AuditionNote(0, 0.25, 60, 0.8f)], 120, 0.5, 0) > 0,
            "a detached audition renders without an audio device");
        Check(engine.Preview.StoreAudition(audition, "standalone-smoke") && engine.Preview.IsAuditionCached("standalone-smoke"),
            "an audition stores its rendered result in the engine preview cache");
    }

    using (var cancelled = engine.Preview.CreateAuditionRig())
    {
        Check(cancelled.SetInstrument(0), "a detached audition can be configured before cancellation");
        cancelled.Cancel();
        Check(cancelled.Render([new AuditionNote(0, 0.25, 60, 0.8f)], 120, 0.5, 0) == -1,
            "a cancelled audition produces no rendered result");
        cancelled.Dispose();
        cancelled.Cancel();
        Throws<ObjectDisposedException>(() => _ = cancelled.Seconds);
    }

    string audioPath = Path.Combine(dataDirectory, "phrase.flac");
    using (var encoder = AudioEncoder.OpenFlac(audioPath, 48_000, 24))
        encoder.Write(stereo);
    using (var import = AudioImport.Open(audioPath) ?? throw new InvalidOperationException("Cannot open the encoded phrase."))
    {
        Check(import.Step(48_000) >= 0, "encoded audio decodes successfully");
        var status = import.GetStatus();
        Check(status.IsDone && status.SampleRate == 48_000 && status.TotalFrames == stereo.Length / 2 && status.Channels == 2,
            "FLAC encoder and import job agree on the source format");
        Check(engine.Tracks.AddAudio().Clips.AddImported(import, 0) >= 0, "a decoded import can be attached to a track");
        import.Dispose();
        Throws<ObjectDisposedException>(() => import.Step(512));
    }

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
