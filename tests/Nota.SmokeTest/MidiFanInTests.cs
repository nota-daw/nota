// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MidiFanInTests
{
    private const string Port = "fanin";
    private static void Tick(NotaEngine e)
    {
        var buffer = new float[512];
        for (int i = 0; i < 4; ++i) { e.RenderOffline(buffer, 256, 48000); e.Poll(); }
    }
    private static void Advance(NotaEngine e, double beats)
    {
        var buffer = new float[512];
        for (int i = 0; i < beats * 24000; i += 256) { e.RenderOffline(buffer, 256, 48000); e.Poll(); }
    }
    private static float Peak(NotaEngine e, double beats)
    {
        var buffer = new float[512]; float peak = 0;
        for (int n = 0; n < beats * 24000; n += 256)
        {
            e.RenderOffline(buffer, 256, 48000);
            foreach (float value in buffer) peak = Math.Max(peak, Math.Abs(value));
        }
        return peak;
    }
    private static NotaEngine Setup(out int a, out int b, out int destination)
    {
        var e = new NotaEngine(); e.SetBpm(120); e.SetMetronome(false);
        a = e.AddInstrumentTrack(); b = e.AddInstrumentTrack();
        e.SetTrackBuiltinInstrument(a, 0); e.SetTrackBuiltinInstrument(b, 0);
        e.SetTrackMute(a, true); e.SetTrackMute(b, true);
        e.MidiTestPortAdd(Port); destination = e.AddExternalMidiTrack();
        e.SetExternalMidi(destination, "test:" + Port, 3);
        e.SetTrackMidiSources(destination, [a, b]); Tick(e); Read(e);
        return e;
    }
    private static byte[][] Read(NotaEngine e) => e.MidiTestOutputRead(Port).Select(x => x.Bytes).ToArray();
    private static bool On(byte[] b, int pitch) => b.Length == 3 && (b[0] & 0xf0) == 0x90 && b[1] == pitch && b[2] > 0;
    private static bool Off(byte[] b, int pitch) => b.Length == 3 && b[1] == pitch
        && ((b[0] & 0xf0) == 0x80 || (b[0] & 0xf0) == 0x90 && b[2] == 0);
    private static bool Cc(byte[] b, int ctl, int value) => b.Length == 3 && (b[0] & 0xf0) == 0xb0 && b[1] == ctl && b[2] == value;

    private static IEnumerable<(bool, string)> ExpressionOwnership()
    {
        (float[] Overlap, float[] Surviving) Render(bool storeWhileOverlapped, bool applyOnFallback, bool disconnect)
        {
            using var e = new NotaEngine();
            int a = e.AddInstrumentTrack(), b = e.AddInstrumentTrack(), target = e.AddVoltSynthTrack();
            e.SetTrackMute(a, true); e.SetTrackMute(b, true); e.SetTrackMidiSources(target, [a, b]);
            float[] Step()
            {
                var audio = new float[2048];
                e.RenderOffline(audio, 1024, 48000);
                return audio;
            }

            e.TrackNoteOn(a, 60, 0.65f); Step();
            e.TrackNoteOn(b, 60, 0.8f); Step();
            e.TrackNoteExpression(b, 60, NoteExpressionDim.Bend, 7); Step();
            if (storeWhileOverlapped) e.TrackNoteExpression(a, 60, NoteExpressionDim.Bend, -7);
            var overlap = Step();
            if (disconnect) e.SetTrackMidiSources(target, [a]);
            else e.TrackNoteOff(b, 60);
            if (applyOnFallback) e.TrackNoteExpression(a, 60, NoteExpressionDim.Bend, -7);
            return (overlap, Step());
        }

        foreach (bool disconnect in new[] { false, true })
        {
            var automatic = Render(true, false, disconnect);
            var explicitFallback = Render(false, true, disconnect);
            float Delta(float[] a, float[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max();
            float overlap = Delta(automatic.Overlap, explicitFallback.Overlap);
            float fallback = Delta(automatic.Surviving, explicitFallback.Surviving);
            yield return (overlap == 0 && fallback == 0 && automatic.Surviving.Max(Math.Abs) > 0.001f,
                $"same-pitch expression stays with the current source and restores the survivor after {(disconnect ? "disconnect" : "note-off")} (overlap {overlap:G3}, survivor {fallback:G3})");
        }
    }

    private static (bool, string) ChaseExpression()
    {
        (float[] First, float[] Reconnected, float[] Fresh) Render(bool explicitExpression)
        {
            using var e = new NotaEngine();
            int source = e.AddInstrumentTrack(), target = e.AddVoltSynthTrack();
            e.SetTrackMute(source, true);
            float[] Step()
            {
                var audio = new float[2048];
                e.RenderOffline(audio, 1024, 48000);
                return audio;
            }

            e.TrackNoteOn(source, 60, 0.8f); Step();
            e.TrackNoteExpression(source, 60, NoteExpressionDim.Bend, 9); Step();
            e.SetTrackMidiSources(target, [source]);
            if (explicitExpression) e.TrackNoteExpression(source, 60, NoteExpressionDim.Bend, 9);
            var first = Step();
            e.SetTrackMidiSources(target, []); Step();
            e.TrackNoteExpression(source, 60, NoteExpressionDim.Bend, -7); Step();
            e.SetTrackMidiSources(target, [source]);
            if (explicitExpression) e.TrackNoteExpression(source, 60, NoteExpressionDim.Bend, -7);
            var reconnected = Step();
            e.TrackNoteOff(source, 60); Step();
            e.TrackNoteOn(source, 60, 0.8f);
            if (explicitExpression) e.TrackNoteExpression(source, 60, NoteExpressionDim.Bend, 0);
            return (first, reconnected, Step());
        }
        var chased = Render(false);
        var explicitValues = Render(true);
        float Delta(float[] x, float[] y) => x.Zip(y, (a, b) => Math.Abs(a - b)).Max();
        float first = Delta(chased.First, explicitValues.First);
        float reconnect = Delta(chased.Reconnected, explicitValues.Reconnected);
        float fresh = Delta(chased.Fresh, explicitValues.Fresh);
        return (first == 0 && reconnect == 0 && fresh == 0 && chased.First.Max(Math.Abs) > 0.001f,
            $"connecting to a held note restores its source expression on attach/reconnect and a new note starts neutral (first {first:G3}, again {reconnect:G3}, fresh {fresh:G3})");
    }

    private static IEnumerable<(bool, string)> HybridOwnershipHandback()
    {
        foreach (var (mode, withEffect) in new[]
        {
            (HybridBufferMode.Off, false), (HybridBufferMode.Auto, false),
            (HybridBufferMode.Off, true), (HybridBufferMode.Auto, true)
        })
        {
            using var e = new NotaEngine { RenderThreads = 4, HybridBuffering = mode };
            e.SetBpm(120); e.SetMetronome(false);
            int source = e.AddVoltSynthTrack(), destination = e.AddExternalMidiTrack();
            if (withEffect) e.AddMidiEffect(source, 1);
            int clip = e.AddMidiClip(source, 0, 8);
            var note = new NotaNote(60, 0, 2, 0.8f)
            {
                ExprId = e.CreateNoteExpression([new(NoteExpressionDim.Pressure, 0, 0.5f)])
            };
            e.SetClipNotes(source, clip, [note]);
            e.SetMidiClipController(source, clip, 64, [new AutomationPoint(0, 1), new AutomationPoint(4, 0)]);
            e.MidiTestPortAdd(Port); e.SetExternalMidi(destination, "test:" + Port, 3);
            e.SetTrackArmed(destination, true); // Only the source may contribute to cache telemetry.
            var buffer = new float[256];
            e.RenderOffline(buffer, 128, 48000); e.Seek(0); e.Play();
            void Render(int blocks)
            {
                for (int i = 0; i < blocks; ++i)
                {
                    e.RenderDeviceBlock(buffer, 128); e.Poll();
                    if (mode == HybridBufferMode.Auto && i % 4 == 0) Thread.Sleep(i == 0 ? 25 : 4);
                }
            }
            Render(36);
            var before = e.GetHybridStats(); Read(e);
            e.SetTrackMidiSources(destination, [source]); Render(12);
            var connected = Read(e);
            int[] pitches = connected.Where(bytes => bytes.Length == 3 && On(bytes, bytes[1]))
                .Select(bytes => (int)bytes[1]).Distinct().ToArray();
            e.SetTrackMidiSources(destination, []); Render(12);
            var disconnected = Read(e);
            bool correctOwnership = mode == HybridBufferMode.Off || (withEffect
                ? before.AnticipativeTracks == 0 && before.CacheHits == 0
                : before.AnticipativeTracks == 1 && before.CacheHits > 0);
            bool chasedPressure = connected.Any(x => x.Length == 3 && (x[0] & 0xf0) == 0xa0 && x[1] == 60 && x[2] == 64);
            yield return (correctOwnership && chasedPressure
                && pitches.Length == (withEffect ? 4 : 1) && connected.Count(x => Cc(x, 64, 127)) == 1
                && pitches.All(p => disconnected.Count(x => Off(x, p)) == 1)
                && disconnected.Count(x => Cc(x, 64, 0)) == 1,
                $"{mode}, MIDI FX {withEffect}: connecting chases held pitches, pressure and pedal, and removing the route releases them (cached tracks={before.AnticipativeTracks}, hits={before.CacheHits}, pitches={pitches.Length}, pressure={chasedPressure}, down={connected.Count(x => Cc(x, 64, 127))}, up={disconnected.Count(x => Cc(x, 64, 0))})");
        }
    }

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var result in HybridOwnershipHandback()) yield return result;
        yield return ChaseExpression();
        foreach (var result in ExpressionOwnership()) yield return result;
        foreach (var result in Session()) yield return result;
        foreach (var result in Recording()) yield return result;
        foreach (var result in RecordExpressionOwners()) yield return result;
        foreach (var result in RecordingLifecycle()) yield return result;
        using (var e = new NotaEngine())
        {
            e.SetBpm(120); e.SetMetronome(false);
            int a = e.AddInstrumentTrack(), b = e.AddInstrumentTrack(), d = e.AddInstrumentTrack();
            foreach (int track in new[] { a, b, d }) e.SetTrackBuiltinInstrument(track, 0);
            e.SetTrackMute(a, true); e.SetTrackMute(b, true); e.SetTrackMidiSources(d, [a, b]);
            e.SendTrackController(a, 64, 1); e.TrackNoteOn(b, 60, 0.8f); Peak(e, 0.5);
            e.TrackNoteOff(b, 60); Peak(e, 0.5); float sustained = Peak(e, 0.25);
            e.SetTrackMidiSources(d, [b]); Peak(e, 2); float released = Peak(e, 0.25);
            yield return (sustained > 0.01f && released < 1e-4f,
                $"one source's sustain audibly holds another source's released note and disconnecting the pedal owner ends it ({sustained:F3} → {released:G2})");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.AddMidiEffect(a, 1); Tick(e); Read(e);
            e.TrackNoteOn(a, 60, 0.8f); Advance(e, 0.25); Read(e);
            e.SetMidiEffectBypassed(a, 0, false); e.MoveMidiEffect(a, 0, 0); e.AddAudioTrack(); Tick(e);
            yield return (!Read(e).Any(x => (x[0] & 0xe0) == 0x80),
                "unchanged MIDI bypass/order and an unrelated graph edit preserve held routed voices");
        }
        foreach (string change in new[] { "remove", "reorder", "bypass", "bypass-roundtrip", "undo-remove" })
        using (var e = Setup(out int a, out int b, out int d))
        {
            int chord = e.AddMidiEffect(a, 1);
            int second = e.AddMidiEffect(a, 2); // A separate passthrough slot makes reordering observable.
            e.SetMidiEffectBypassed(a, second, true);
            Tick(e); Read(e);
            e.TrackNoteOn(a, 60, 0.8f); e.TrackNoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] pitches = Read(e).Where(x => x.Length == 3 && (x[0] & 0xf0) == 0x90 && x[2] > 0 && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            e.ClearUndoHistory();
            if (change is "remove" or "undo-remove") e.RemoveMidiEffect(a, chord);
            else if (change == "reorder") e.MoveMidiEffect(a, chord, 1);
            else
            {
                e.SetMidiEffectBypassed(a, chord, true);
                if (change == "bypass-roundtrip") e.SetMidiEffectBypassed(a, chord, false);
            }
            Tick(e); var reset = Read(e);
            yield return (pitches.Length > 1 && pitches.All(p => reset.Count(x => Off(x, p)) == 1)
                && !reset.Any(x => Off(x, 84) || On(x, 84)),
                $"MIDI effect {change} closes its old expanded output without cutting another source (pitches={string.Join(",", pitches)}; messages={string.Join(" / ", reset.Select(x => Convert.ToHexString(x)))})");
            if (change == "undo-remove")
            {
                bool undone = e.Undo(); Tick(e); Read(e);
                e.TrackNoteOff(a, 60); Tick(e); Read(e);
                e.TrackNoteOn(a, 60, 0.8f); Advance(e, 0.25); var replay = Read(e);
                yield return (undone && pitches.All(p => replay.Any(x => On(x, p))),
                    "undoing MIDI effect removal restores an active pipeline without stale held output");
            }
            e.TrackNoteOff(b, 84); Tick(e);
            yield return (Read(e).Count(x => Off(x, 84)) == 1,
                $"the other source retains its note ownership after MIDI effect {change}");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            int chord = e.AddMidiEffect(d, 1); Tick(e); Read(e);
            e.TrackNoteOn(d, 60, 0.8f); e.TrackNoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] own = Read(e).Where(x => x.Length == 3 && (x[0] & 0xf0) == 0x90 && x[2] > 0 && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            e.RemoveMidiEffect(d, chord); Tick(e); var reset = Read(e);
            yield return (own.Length > 1 && own.All(p => reset.Count(x => Off(x, p)) == 1)
                && !reset.Any(x => Off(x, 84) || On(x, 84) || (x.Length == 3 && (x[0] & 0xf0) == 0xb0 && x[1] == 123)),
                "editing the receiver's own MIDI chain releases its local voices while incoming source notes stay held");
            e.TrackNoteOff(b, 84); Tick(e);
            yield return (Read(e).Count(x => Off(x, 84)) == 1,
                "incoming note ownership survives removal of the receiver's local MIDI effect");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.AddMidiEffect(a, 1); // Chord: the routed output owns expanded pitches, not just the input key.
            int target = e.AddInstrumentTrack(); e.SetTrackBuiltinInstrument(target, 0);
            e.TrackNoteOn(a, 60, 0.8f); e.TrackNoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] pitches = Read(e).Where(x => x.Length == 3 && (x[0] & 0xf0) == 0x90 && x[2] > 0 && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            int moved = e.TransferDevice(a, DeviceFamily.Midi, 0, target, -1, false, out _);
            Tick(e); var reset = Read(e);
            yield return (moved == 0 && pitches.Length > 1 && pitches.All(p => reset.Count(x => Off(x, p)) == 1)
                && !reset.Any(x => Off(x, 84) || On(x, 84)),
                "moving a source MIDI effect releases its expanded routed output without cutting another source");
            e.TrackNoteOff(b, 84); Tick(e);
            yield return (Read(e).Count(x => Off(x, 84)) == 1,
                "the unaffected source releases normally after another source's MIDI effect move");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.AddMidiEffect(a, 1); // Chord expands the input into several independently released pitches.
            e.TrackNoteOn(a, 60, 0.8f); e.TrackNoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] pitches = Read(e).Where(x => x.Length == 3 && (x[0] & 0xf0) == 0x90 && x[2] > 0 && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            int rack = e.GroupDevices(a, 0, 1, false, -1, 0);
            Tick(e); var duringGroup = Read(e);
            e.TrackNoteOff(a, 60); Tick(e); var release = Read(e);
            yield return (rack < -2 && pitches.Length > 1 && duringGroup.Length == 0
                && pitches.All(p => release.Count(x => Off(x, p)) == 1)
                && !release.Any(x => Off(x, 84) || On(x, 84)),
                $"grouping a live Chord keeps its expanded output sounding and releases it on the original key-up ({pitches.Length} pitches, {duringGroup.Length} edit messages, {release.Length} release messages)");
            e.TrackNoteOff(b, 84); Tick(e);
            yield return (Read(e).Count(x => Off(x, 84)) == 1,
                "another source releases normally after a held chord is grouped");
        }
        foreach (bool remove in new[] { false, true })
        {
            using var e = Setup(out int a, out int b, out int d);
            e.AddMidiEffect(a, 1);
            e.TrackNoteOn(a, 60, 0.8f); e.TrackNoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] pitches = Read(e).Where(x => x.Length == 3 && On(x, x[1]) && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            e.GroupDevices(a, 0, 1, false, -1, 0);
            Tick(e); Read(e);
            bool edited = true;
            if (remove) edited = e.MidiRackChainDeviceRemove(a, 0, 0, 0);
            else e.MidiRackSetChainTranspose(a, 0, 0, 12);
            Tick(e); var edit = Read(e);
            e.TrackNoteOff(a, 60); Tick(e); var release = Read(e);
            e.TrackNoteOff(b, 84); Tick(e); var other = Read(e);
            yield return (edited && pitches.Length == 4 && pitches.All(p => (remove ? edit : release).Count(x => Off(x, p)) == 1)
                && !edit.Concat(release).Any(x => Off(x, 84) || On(x, 84)) && other.Count(x => Off(x, 84)) == 1,
                $"reconfiguring a just-grouped MIDI rack (remove processor={remove}) releases its original output and leaves the other source held ({edit.Length} edit messages, {release.Length} release messages)");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.TrackNoteOn(a, 60, 0.8f); e.TrackNoteOn(b, 64, 0.7f); Tick(e);
            var starts = Read(e);
            yield return (starts.Count(x => On(x, 60)) == 1 && starts.Count(x => On(x, 64)) == 1
                && starts.All(x => (x[0] & 15) == 2), "both muted internal sources reach the External MIDI receiver on its actual channel");
            e.SetTrackMidiSources(d, [b, a]); Tick(e);
            yield return (!Read(e).Any(x => Off(x, 60) || Off(x, 64) || On(x, 60) || On(x, 64)),
                "reordering a MIDI source list preserves held ownership without releases or retriggers");
            e.SetTrackMidiSources(d, [b]); Tick(e);
            var removed = Read(e);
            yield return (removed.Count(x => Off(x, 60)) == 1 && !removed.Any(x => Off(x, 64)),
                "disconnecting one source releases only its distinct held note");
            e.TrackNoteOff(b, 64); Tick(e);
            yield return (Read(e).Count(x => Off(x, 64)) == 1, "the remaining source still releases its own note");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.TrackNoteOn(a, 60, 0.8f); e.TrackNoteOn(b, 60, 0.7f); Tick(e);
            yield return (Read(e).Count(x => On(x, 60)) == 2, "same-pitch fan-in retains both source note-ons and their articulation");
            e.TrackNoteOff(a, 60); Tick(e);
            yield return (!Read(e).Any(x => Off(x, 60)), "one source key-up cannot cut another source's same-pitch hold");
            e.SetTrackMidiSources(d, []); Tick(e);
            yield return (Read(e).Count(x => Off(x, 60)) == 2, "removing the final owner closes every emitted same-pitch voice");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.SetTrackMidiSources(d, []); e.TrackNoteOn(d, 60, 0.9f); Tick(e); Read(e);
            e.SetTrackMidiSources(d, [a, b]); e.TrackNoteOn(a, 60, 0.8f); Tick(e); Read(e);
            e.SetTrackMidiSources(d, []); Tick(e);
            yield return (!Read(e).Any(x => Off(x, 60)), "a local key held before adding routes survives their removal");
            e.TrackNoteOff(d, 60); Tick(e);
            yield return (Read(e).Count(x => Off(x, 60)) == 2, "the preexisting local owner releases every remaining voice after fan-in disconnect");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.SetTrackMidiSources(d, []); e.TrackNoteOn(b, 67, 0.65f); Tick(e); Read(e);
            e.SetTrackMidiSources(d, [b]); Tick(e);
            var chased = Read(e);
            yield return (chased.Count(x => On(x, 67)) == 1 && chased.Single(x => On(x, 67))[2] is >= 81 and <= 84,
                "a newly connected source chases an already-held post-FX key at its velocity");
            e.TrackNoteOff(b, 67); Tick(e);
            yield return (Read(e).Count(x => Off(x, 67)) == 1, "a chased key ends with its source's later release");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.SendTrackController(a, 64, 1); Tick(e);
            yield return (Read(e).Count(x => Cc(x, 64, 127)) == 1, "a source pedal reaches the shared sustain wire once");
            e.SendTrackController(b, 64, 1); Tick(e);
            yield return (!Read(e).Any(x => x.Length == 3 && (x[0] & 0xf0) == 0xb0 && x[1] == 64),
                "a second pedal owner does not duplicate effective sustain-down");
            e.SendTrackController(a, 64, 0); Tick(e);
            yield return (!Read(e).Any(x => Cc(x, 64, 0)), "one pedal release keeps another source's sustain active");
            e.SetTrackMidiSources(d, [a]); Tick(e);
            yield return (Read(e).Count(x => Cc(x, 64, 0)) == 1, "disconnecting the final pedal owner releases shared sustain");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.SendTrackController(a, 1, 0.25f); Tick(e); Read(e);
            e.SendTrackController(b, 1, 0.75f); Tick(e);
            yield return (Read(e).Any(x => Cc(x, 1, 95)), "the later source controller value reaches the merged instrument");
            e.SetTrackMidiSources(d, [a]); Tick(e);
            yield return (Read(e).Any(x => Cc(x, 1, 32)), "removing the last controller writer restores the surviving source value");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            int clip = e.AddMidiClip(a, 0, 8);
            e.SetMidiClipController(a, clip, 64, [new AutomationPoint(0, 1)]);
            e.Seek(0); e.Play(); Tick(e); bool down = Read(e).Any(x => Cc(x, 64, 127));
            e.StopTransport(); Tick(e); Read(e);
            e.SetTrackMidiSources(d, [b]); Tick(e); Read(e);
            e.SetTrackMidiSources(d, [a, b]); Tick(e);
            yield return (down && !Read(e).Any(x => Cc(x, 64, 127)),
                "reconnecting after transport stop cannot chase a stopped clip's old pedal-down");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            int other = e.AddExternalMidiTrack(); e.SetExternalMidi(other, "test:" + Port, 5);
            e.SetTrackMidiSources(other, [a, b]); Tick(e); Read(e);
            e.TrackNoteOn(a, 60, 0.8f); Tick(e); var on = Read(e);
            e.SetTrackMidiSources(d, []); Tick(e); var disconnect = Read(e);
            e.TrackNoteOff(a, 60); Tick(e); var off = Read(e);
            yield return (on.Count(x => On(x, 60)) == 2 && on.Where(x => On(x, 60)).Select(x => x[0] & 15).Order().SequenceEqual(new[] { 2, 4 })
                && disconnect.Count(x => Off(x, 60)) == 1 && disconnect.Any(x => Off(x, 60) && (x[0] & 15) == 2)
                && off.Count(x => Off(x, 60)) == 1 && off.Any(x => Off(x, 60) && (x[0] & 15) == 4),
                "fan-out receiver ownership is independent: disconnecting one receiver never releases the other");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.TrackNoteOn(a, 60, 0.8f); e.TrackNoteOn(b, 64, 0.8f); Tick(e); Read(e); e.ClearUndoHistory();
            e.SetTrackMidiSources(d, [b]); Tick(e); Read(e);
            bool undo = e.Undo(); Tick(e); var restored = Read(e);
            bool redo = e.Redo(); Tick(e); var removed = Read(e);
            yield return (undo && redo && restored.Count(x => On(x, 60)) == 1 && !restored.Any(x => Off(x, 64) || On(x, 64))
                && removed.Count(x => Off(x, 60)) == 1 && !removed.Any(x => Off(x, 64) || On(x, 64)),
                "MIDI route undo/redo chases and releases the changed owner without disturbing the held surviving source");
        }
        using (var e = Setup(out int a, out _, out int d))
        {
            e.SetTrackMidiSources(d, []); e.SendTrackController(a, 64, 1); e.TrackNoteOn(a, 60, 0.8f); Tick(e); Read(e);
            e.SetTrackMidiSources(d, [a]); e.TrackNoteOff(a, 60); Tick(e); var messages = Read(e);
            int down = Array.FindIndex(messages, x => Cc(x, 64, 127));
            int on = Array.FindIndex(messages, x => On(x, 60)), off = Array.FindIndex(messages, x => Off(x, 60));
            yield return (down >= 0 && down < on && on < off,
                "connecting on the source key-up block chases its pedal before its balanced note-on/off, with no stuck onset");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.SetTrackMidiSources(d, [a]); e.SendTrackController(a, 64, 1); e.SendTrackController(b, 64, 1); Tick(e); Read(e);
            e.SetTrackMidiSources(d, [b]); Tick(e);
            yield return (!Read(e).Any(x => Cc(x, 64, 0)),
                "atomic source replacement between held pedals never emits a transient sustain-up");
        }
    }

    private static IEnumerable<(bool, string)> RecordExpressionOwners()
    {
        foreach (string mode in new[] { "Arrangement", "Session", "held before REC" })
        {
            using var e = new NotaEngine();
            e.SetBpm(120); e.SetMetronome(false); e.SetCountIn(0); e.SetLaunchQuant(0);
            int a = e.AddInstrumentTrack(), b = e.AddInstrumentTrack(), target = e.AddInstrumentTrack();
            e.SetTrackMute(a, true); e.SetTrackMute(b, true);
            e.SetTrackArmed(target, true); e.SetTrackMidiSources(target, [a, b]);
            // Identical pitch and sample position. Only source and note token distinguish the curves.
            if (mode == "Session")
            {
                foreach (var (source, velocity, bend) in new[] { (a, 0.4f, 4f), (b, 0.8f, -6f) })
                {
                    e.AddSessionMidiClip(source, 0, 4);
                    var note = new NotaNote(60, 0.25, 1, velocity)
                    {
                        ExprId = e.CreateNoteExpression([new(NoteExpressionDim.Bend, 0, bend)])
                    };
                    e.SetSessionNotes(source, 0, [note]);
                }
                e.Play(); e.LaunchScene(0); Tick(e);
                e.RecordSessionSlot(target, 0);
            }
            else
            {
                e.SetClipNotes(a, e.AddMidiClip(a, 0, 4), [new NotaNote(60, 0.25, 1, 0.4f)]);
                e.SetClipNotes(b, e.AddMidiClip(b, 0, 4), [new NotaNote(60, 0.25, 1, 0.8f)]);
                e.Seek(0); Tick(e);
                if (mode == "Arrangement") e.SetRecording(true);
                else e.Play();
            }
            Advance(e, 0.5);
            if (mode != "Session")
            {
                e.TrackNoteExpression(a, 60, NoteExpressionDim.Bend, 4);
                e.TrackNoteExpression(b, 60, NoteExpressionDim.Bend, -6);
            }
            Advance(e, 0.25);
            if (mode == "held before REC") e.SetRecording(true);
            Advance(e, 0.75);
            if (mode == "Session") e.StopSessionRecord();
            else e.SetRecording(false);
            Tick(e);
            var notes = (mode == "Session" ? e.GetSessionNotes(target, 0) : e.GetClipNotes(target, 0))
                .OrderBy(n => n.Velocity).ToArray();
            float Bend(NotaNote note) => note.ExprId == 0 ? float.NaN : e.GetNoteExpression(note.ExprId)
                .Where(p => p.Dim == NoteExpressionDim.Bend).Select(p => p.Value).DefaultIfEmpty(float.NaN).Last();
            float aBend = notes.Length == 2 ? Bend(notes[0]) : float.NaN;
            float bBend = notes.Length == 2 ? Bend(notes[1]) : float.NaN;
            string detail = string.Join(", ", notes.Select(n => $"{n.Pitch}@{n.StartBeat:G17}"));
            yield return (notes.Length == 2 && notes.All(n => n.Pitch == 60)
                && notes[0].StartBeat == notes[1].StartBeat && Math.Abs(aBend - 4) < 1e-5f && Math.Abs(bBend + 6) < 1e-5f,
                $"recording {mode} attaches separate expression to sources with the same pitch and onset ({detail}, bends {aBend:G9}/{bBend:G9})");
        }
    }

    private static IEnumerable<(bool, string)> Recording()
    {
        foreach (string mode in new[] { "overlap", "disconnect", "muted", "bypassed", "controllers" })
        {
            using var e = new NotaEngine(); e.SetBpm(120); e.SetMetronome(false); e.SetCountIn(0);
            int a = e.AddInstrumentTrack(), b = e.AddInstrumentTrack(), d = e.AddInstrumentTrack();
            e.SetTrackMute(a, true); e.SetTrackMute(b, true); e.SetTrackArmed(d, true); e.SetTrackMidiSources(d, [a, b]);
            if (mode == "muted") e.SetTrackMute(d, true);
            if (mode == "bypassed") e.SetDeviceBypassed(d, -1, true);
            int ca = e.AddMidiClip(a, 0, 8), cb = e.AddMidiClip(b, 0, 8);
            e.SetClipNotes(a, ca, [new NotaNote(60, 0, mode == "disconnect" ? 7 : 1, 0.4f)]);
            if (mode != "disconnect") e.SetClipNotes(b, cb, [new NotaNote(mode == "overlap" ? 60 : 64, 0.25, 2, 0.8f)]);
            if (mode == "controllers")
            {
                e.SetMidiClipController(a, ca, 64, [new AutomationPoint(0, 1), new AutomationPoint(1, 0)]);
                e.SetMidiClipController(b, cb, 64, [new AutomationPoint(0, 0), new AutomationPoint(0.25, 1), new AutomationPoint(2, 0)]);
            }
            e.Seek(0); Tick(e); e.SetRecording(true); Advance(e, mode == "disconnect" ? 1 : 3);
            if (mode == "disconnect") { e.SetTrackMidiSources(d, []); Advance(e, 0.5); }
            e.SetRecording(false); e.Poll();
            var notes = e.GetClipNotes(d, 0);
            e.TryGetClipInfo(d, 0, out var clip);
            double Start(NotaNote n) => clip.StartBeat + n.StartBeat;
            string Describe() => string.Join("; ", notes.Select(n => $"{n.Pitch}@{Start(n):F3}+{n.LengthBeats:F3}/{n.Velocity:F2}"));
            if (mode == "overlap")
                yield return (notes.Length == 2 && notes.Any(n => Math.Abs(Start(n)) < 0.02 && Math.Abs(n.Velocity - 0.4) < 0.01)
                    && notes.Any(n => Math.Abs(Start(n) - 0.25) < 0.02 && Math.Abs(n.Velocity - 0.8) < 0.01)
                    && notes.All(n => Math.Abs(Start(n) + n.LengthBeats - 2.25) < 0.02),
                    $"recorded fan-in retains both same-pitch onsets/velocities through the final owner release ({Describe()})");
            else if (mode == "disconnect")
                yield return (notes.Length == 1 && Math.Abs(Start(notes[0]) + notes[0].LengthBeats - 1) < 0.03,
                    $"disconnecting a held MIDI route closes its recorded note at the route edit ({Describe()})");
            else if (mode == "controllers")
            {
                var pedal = e.GetMidiClipController(d, 0, 64);
                yield return (pedal.Any(p => p.Value >= 0.5f && clip.StartBeat + p.Beat < 0.02)
                    && !pedal.Any(p => p.Value < 0.5f && clip.StartBeat + p.Beat < 1.98)
                    && pedal.Any(p => p.Value < 0.5f && Math.Abs(clip.StartBeat + p.Beat - 2) < 0.02),
                    "recorded sustain uses the shared effective pedal, including each source's release ownership");
            }
            else
                yield return (notes.Length == 2 && notes.Any(n => n.Pitch == 60) && notes.Any(n => n.Pitch == 64),
                    $"MIDI route capture is independent of the receiver's audio {mode} state ({Describe()})");
        }
    }

    private static IEnumerable<(bool, string)> RecordingLifecycle()
    {
        foreach (string change in new[] { "move", "remove", "reorder", "bypass", "bypass-roundtrip" })
        using (var e = new NotaEngine())
        {
            e.SetBpm(120); e.SetMetronome(false); e.SetCountIn(0);
            int source = e.AddInstrumentTrack(), other = e.AddInstrumentTrack(), d = e.AddInstrumentTrack();
            int target = e.AddInstrumentTrack(); e.SetTrackMute(source, true); e.SetTrackMute(other, true);
            e.AddMidiEffect(source, 1);
            int second = e.AddMidiEffect(source, 2); e.SetMidiEffectBypassed(source, second, true);
            e.SetTrackMidiSources(d, [source, other]); e.SetTrackArmed(d, true);
            e.SetRecording(true); e.TrackNoteOn(source, 60, 0.8f); e.TrackNoteOn(other, 84, 0.7f); Advance(e, 0.5);
            if (change == "move") e.TransferDevice(source, DeviceFamily.Midi, 0, target, -1, false, out _);
            else if (change == "remove") e.RemoveMidiEffect(source, 0);
            else if (change == "reorder") e.MoveMidiEffect(source, 0, 1);
            else
            {
                e.SetMidiEffectBypassed(source, 0, true);
                if (change == "bypass-roundtrip") e.SetMidiEffectBypassed(source, 0, false);
            }
            Advance(e, 0.5);
            e.TrackNoteOff(other, 84); Advance(e, 0.25); e.SetRecording(false); Tick(e);
            var notes = e.GetClipNotes(d, 0); e.TryGetClipInfo(d, 0, out var clip);
            var expanded = notes.Where(n => n.Pitch != 84).ToArray();
            yield return (expanded.Length > 1 && expanded.All(n => Math.Abs(clip.StartBeat + n.StartBeat + n.LengthBeats - 0.5) < 0.03)
                && notes.Count(n => n.Pitch == 84 && Math.Abs(n.LengthBeats - 1) < 0.04) == 1,
                $"source MIDI effect {change} closes expanded recorded notes at the edit while another source keeps recording");
        }
        using (var e = new NotaEngine())
        {
            e.SetBpm(120); e.SetMetronome(false); e.SetCountIn(0);
            int source = e.AddInstrumentTrack(), d = e.AddInstrumentTrack(), other = e.AddInstrumentTrack();
            e.SetTrackMute(source, true);
            foreach (int target in new[] { d, other }) { e.SetTrackMidiSources(target, [source]); e.SetTrackArmed(target, true); }
            e.Play(); e.TrackNoteOn(source, 60, 0.7f); Advance(e, 0.5);
            e.SetRecording(true); Advance(e, 0.5); e.TrackNoteOff(source, 60); Advance(e, 0.25); e.SetRecording(false); Tick(e);
            bool both = true;
            foreach (int target in new[] { d, other })
            {
                var notes = e.GetClipNotes(target, 0); e.TryGetClipInfo(target, 0, out var clip);
                both &= notes.Length == 1 && Math.Abs(clip.StartBeat + notes[0].StartBeat) < 0.03
                    && Math.Abs(notes[0].LengthBeats - 1) < 0.04;
            }
            yield return (both, "a routed key held before REC seeds both armed receivers from its original press without a shared seed cache");
        }
        using (var e = new NotaEngine())
        {
            e.SetBpm(120); e.SetMetronome(false); e.SetCountIn(0);
            int source = e.AddInstrumentTrack(), d = e.AddInstrumentTrack();
            e.SetTrackMidiSources(d, [source]); e.SetTrackArmed(d, true); e.SetTrackMute(source, true);
            int clip = e.AddMidiClip(source, 0, 8); e.SetClipNotes(source, clip, [new NotaNote(60, 0, 7, 0.8f)]);
            e.SetRecording(true); Advance(e, 1); e.SetRecording(false); Tick(e);
            var notes = e.GetClipNotes(d, 0);
            yield return (notes.Length == 1 && Math.Abs(notes[0].LengthBeats - 1) < 0.03,
                "stopping REC closes a still-held routed onset at the last capture boundary");
        }
        using (var e = new NotaEngine())
        {
            e.SetBpm(120); e.SetMetronome(false); e.SetCountIn(0); e.SetLaunchQuant(0);
            int source = e.AddInstrumentTrack(), d = e.AddInstrumentTrack();
            e.SetTrackMute(source, true); e.SetTrackMidiSources(d, [source]); e.SetTrackArmed(d, true);
            e.AddSessionMidiClip(source, 0, 4); e.SetSessionNotes(source, 0, [new NotaNote(60, 0, 1, 0.8f)]);
            e.Play(); e.LaunchSlot(source, 0); Advance(e, 0.25);
            e.RecordSessionSlot(d, 0); Advance(e, 1); e.StopSessionRecord(); Tick(e);
            var notes = e.GetSessionNotes(d, 0);
            yield return (notes.Length == 1 && Math.Abs(notes[0].StartBeat) < 0.03 && Math.Abs(notes[0].LengthBeats - 0.75) < 0.05,
                "a Session take prints a held routed note on the receiver slot's own clock");
        }
    }

    private static IEnumerable<(bool, string)> Session()
    {
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.SetLaunchQuant(0);
            foreach (var pair in new[] { (a, 60), (b, 64), (d, 72) })
            {
                e.AddSessionMidiClip(pair.Item1, 0, 8);
                e.SetSessionNotes(pair.Item1, 0, [new NotaNote(pair.Item2, 0, 7, 0.8f)]);
            }
            e.MoveTrack(d, 0); e.Play(); e.LaunchSlot(a, 0); e.LaunchSlot(b, 0); e.LaunchSlot(d, 0);
            Advance(e, 0.25); var started = Read(e);
            yield return (new[] { 60, 64, 72 }.All(p => started.Count(x => On(x, p)) == 1),
                "a Session receiver merges its own clip with both muted Session sources even when it renders before them");
            e.StopSlot(d); Tick(e); var ownStopped = Read(e);
            yield return (ownStopped.Count(x => Off(x, 72)) == 1 && !ownStopped.Any(x => Off(x, 60) || Off(x, 64)
                || On(x, 60) || On(x, 64) || Cc(x, 123, 0) || Cc(x, 120, 0)),
                "stopping the receiver's own Session clip preserves incoming held notes without flushing or retriggering them");
            e.StopSlot(a); Tick(e); var sourceStopped = Read(e);
            yield return (sourceStopped.Count(x => Off(x, 60)) == 1 && !sourceStopped.Any(x => Off(x, 64)),
                "stopping one muted Session source releases its routed ownership and preserves another source");
        }
        using (var e = Setup(out int a, out int b, out int d))
        {
            e.SetLaunchQuant(0);
            e.AddSessionMidiClip(a, 0, 0.5); e.SetSessionNotes(a, 0, [new NotaNote(60, 0, 4, 0.8f)]);
            e.TryGetSessionClipProps(a, 0, out var props); props.Loop = 0; e.SetSessionClipProps(a, 0, props);
            e.AddSessionMidiClip(b, 0, 8); e.SetSessionNotes(b, 0, [new NotaNote(64, 0, 7, 0.8f)]);
            e.Play(); e.LaunchSlot(a, 0); e.LaunchSlot(b, 0); Advance(e, 0.2); Read(e);
            Advance(e, 0.6); var ended = Read(e);
            yield return (e.SessionSlotState(a, 0) == 1 && ended.Count(x => Off(x, 60)) == 1
                && !ended.Any(x => Off(x, 64)),
                "a muted one-shot Session source closes a note longer than its clip without cutting another source");
        }
        using (var e = new NotaEngine())
        {
            e.SetBpm(120); e.SetMetronome(false); e.SetLaunchQuant(0); e.MidiTestPortAdd(Port);
            int source = e.AddExternalMidiTrack(), receiver = e.AddExternalMidiTrack();
            e.SetExternalMidi(source, "test:" + Port, 7); e.SetExternalMidi(receiver, "test:" + Port, 3);
            e.SetTrackMidiSources(receiver, [source]); e.AddMidiEffect(source, 0);
            e.AddSessionMidiClip(source, 0, 4);
            e.SetSessionNotes(source, 0, [new NotaNote(60, 0, 4, 0.8f), new NotaNote(64, 0, 4, 0.8f)]);
            e.Play(); e.LaunchSlot(source, 0); Advance(e, 1); var messages = e.MidiTestOutputRead(Port);
            var own = messages.Where(x => (x.Bytes[0] & 15) == 6 && (x.Bytes[0] & 0xe0) == 0x80).ToArray();
            var forwarded = messages.Where(x => (x.Bytes[0] & 15) == 2 && (x.Bytes[0] & 0xe0) == 0x80).ToArray();
            yield return (own.Length >= 3 && own.Length == forwarded.Length && own.Zip(forwarded)
                .All(p => p.First.DueNs == p.Second.DueNs && (p.First.Bytes[0] & 0xf0) == (p.Second.Bytes[0] & 0xf0)
                    && p.First.Bytes.AsSpan(1).SequenceEqual(p.Second.Bytes.AsSpan(1))),
                "a Session arpeggiator runs once: its own and routed MIDI have identical events and sample timestamps");
        }
    }
}
