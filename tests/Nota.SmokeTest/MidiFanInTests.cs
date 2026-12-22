// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Engine;
using AutomationPoint = Nota.Engine.AutomationPoint;

namespace Nota.SmokeTest;

internal static class MidiFanInTests
{
    private const string Port = "fanin";
    private static void Tick(Nota.Engine.Engine e)
    {
        var buffer = new float[512];
        for (int i = 0; i < 4; ++i) { e.RenderOffline(buffer, 256, 48000); e.Poll(); }
    }
    private static void Advance(Nota.Engine.Engine e, double beats)
    {
        var buffer = new float[512];
        for (int i = 0; i < beats * 24000; i += 256) { e.RenderOffline(buffer, 256, 48000); e.Poll(); }
    }
    private static float Peak(Nota.Engine.Engine e, double beats)
    {
        var buffer = new float[512]; float peak = 0;
        for (int n = 0; n < beats * 24000; n += 256)
        {
            e.RenderOffline(buffer, 256, 48000);
            foreach (float value in buffer) peak = Math.Max(peak, Math.Abs(value));
        }
        return peak;
    }
    private static Nota.Engine.Engine Setup(out Track a, out Track b, out Track destination)
    {
        var e = new Nota.Engine.Engine(); e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        a = e.Tracks.AddInstrument(); b = e.Tracks.AddInstrument();
        a.Devices.SetInstrument(0); b.Devices.SetInstrument(0);
        a.SetMute(true); b.SetMute(true);
        e.Midi.AddTestPort(Port); destination = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        destination.SetExternalMidi("test:" + Port, 3);
        destination.SetMidiSources([a.Id, b.Id]); Tick(e); Read(e);
        return e;
    }
    private static byte[][] Read(Nota.Engine.Engine e) => e.Midi.ReadTestOutput(Port).Select(x => x.Bytes).ToArray();
    private static bool On(byte[] b, int pitch) => b.Length == 3 && (b[0] & 0xf0) == 0x90 && b[1] == pitch && b[2] > 0;
    private static bool Off(byte[] b, int pitch) => b.Length == 3 && b[1] == pitch
        && ((b[0] & 0xf0) == 0x80 || (b[0] & 0xf0) == 0x90 && b[2] == 0);
    private static bool Cc(byte[] b, int ctl, int value) => b.Length == 3 && (b[0] & 0xf0) == 0xb0 && b[1] == ctl && b[2] == value;

    private static IEnumerable<(bool, string)> ExpressionOwnership()
    {
        (float[] Overlap, float[] Surviving) Render(bool storeWhileOverlapped, bool applyOnFallback, bool disconnect)
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument(); var b = e.Tracks.AddInstrument(); var target = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            a.SetMute(true); b.SetMute(true); target.SetMidiSources([a.Id, b.Id]);
            float[] Step()
            {
                var audio = new float[2048];
                e.RenderOffline(audio, 1024, 48000);
                return audio;
            }

            e.Midi.NoteOn(a, 60, 0.65f); Step();
            e.Midi.NoteOn(b, 60, 0.8f); Step();
            e.Midi.SendExpression(b, 60, ExpressionDimension.Bend, 7); Step();
            if (storeWhileOverlapped) e.Midi.SendExpression(a, 60, ExpressionDimension.Bend, -7);
            var overlap = Step();
            if (disconnect) target.SetMidiSources([a.Id]);
            else e.Midi.NoteOff(b, 60);
            if (applyOnFallback) e.Midi.SendExpression(a, 60, ExpressionDimension.Bend, -7);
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
            using var e = new Nota.Engine.Engine();
            var source = e.Tracks.AddInstrument(); var target = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            source.SetMute(true);
            float[] Step()
            {
                var audio = new float[2048];
                e.RenderOffline(audio, 1024, 48000);
                return audio;
            }

            e.Midi.NoteOn(source, 60, 0.8f); Step();
            e.Midi.SendExpression(source, 60, ExpressionDimension.Bend, 9); Step();
            target.SetMidiSources([source.Id]);
            if (explicitExpression) e.Midi.SendExpression(source, 60, ExpressionDimension.Bend, 9);
            var first = Step();
            target.SetMidiSources([]); Step();
            e.Midi.SendExpression(source, 60, ExpressionDimension.Bend, -7); Step();
            target.SetMidiSources([source.Id]);
            if (explicitExpression) e.Midi.SendExpression(source, 60, ExpressionDimension.Bend, -7);
            var reconnected = Step();
            e.Midi.NoteOff(source, 60); Step();
            e.Midi.NoteOn(source, 60, 0.8f);
            if (explicitExpression) e.Midi.SendExpression(source, 60, ExpressionDimension.Bend, 0);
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
            (LookaheadMode.Off, false), (LookaheadMode.Auto, false),
            (LookaheadMode.Off, true), (LookaheadMode.Auto, true)
        })
        {
            using var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = 4;
            e.Diagnostics.Lookahead = mode;
            e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
            var source = e.Tracks.AddInstrument(InstrumentKind.VoltSynth); var destination = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
            if (withEffect) source.Devices.AddMidiEffect(1);
            int clip = source.Clips.AddMidi(0, 8);
            var note = new MidiNote(60, 0, 2, 0.8f)
            {
                ExpressionId = e.Midi.CreateNoteExpression([new((int)ExpressionDimension.Pressure, 0, 0.5f)])
            };
            source.Clips.SetNotes(clip, [note]);
            source.Clips.SetMidiController(clip, 64, [new AutomationPoint(0, 1), new AutomationPoint(4, 0)]);
            e.Midi.AddTestPort(Port); destination.SetExternalMidi("test:" + Port, 3);
            destination.SetArmed(true); // Only the source may contribute to cache telemetry.
            var buffer = new float[256];
            e.RenderOffline(buffer, 128, 48000); e.Transport.Seek(0); e.Transport.Play();
            void Render(int blocks)
            {
                for (int i = 0; i < blocks; ++i)
                {
                    e.Diagnostics.RenderDeviceBlock(buffer, 128); e.Poll();
                    if (mode == LookaheadMode.Auto && i % 4 == 0) Thread.Sleep(i == 0 ? 25 : 4);
                }
            }
            Render(36);
            var before = e.Diagnostics.ReadLookaheadStatistics(); Read(e);
            destination.SetMidiSources([source.Id]); Render(12);
            var connected = Read(e);
            int[] pitches = connected.Where(bytes => bytes.Length == 3 && On(bytes, bytes[1]))
                .Select(bytes => (int)bytes[1]).Distinct().ToArray();
            destination.SetMidiSources([]); Render(12);
            var disconnected = Read(e);
            bool correctOwnership = mode == LookaheadMode.Off || (withEffect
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

    private static IEnumerable<(bool, string)> RemotePedalOwners()
    {
        using var e = Setup(out var a, out var b, out var target);
        byte[] Releases()
        {
            Tick(e);
            return Read(e).Where(m => Cc(m, 64, 0)).Select(m => m[0]).ToArray();
        }

        e.Midi.SendTrackCc(a.Id, 64, 127, 16);
        e.Midi.SendTrackCc(a.Id, 64, 127, 2);
        e.Midi.SendTrackCc(b.Id, 64, 127, 16);
        Tick(e);
        var down = Read(e);
        yield return (down.Any(m => Cc(m, 64, 127) && m[0] == 0xbf) && down.Any(m => Cc(m, 64, 127) && m[0] == 0xb1),
            "Remote CC routes sustain to both addressed channels");
        e.Midi.SendTrackCc(a.Id, 64, 0, 16);
        yield return (Releases().Length == 0, "Remote CC pedal-up respects another source on the same channel");
        e.Midi.SendTrackCc(a.Id, 64, 127, 16);
        Tick(e);
        Read(e);
        target.SetMidiSources([b.Id]);
        yield return (Releases() is [0xb1], "Remote CC disconnect releases only the removed source's unshared channel");
        target.SetMidiSources([]);
        yield return (Releases() is [0xbf], "Remote CC last disconnect releases sustain on channel 16");
        yield return (Releases().Length == 0, "Remote CC disconnect releases a held pedal only once");

        target.SetMidiSources([a.Id]);
        Tick(e);
        e.Midi.SendTrackCc(target.Id, 64, 127, 16);
        e.Midi.SendTrackCc(a.Id, 64, 100, 16);
        Tick(e);
        e.Midi.SendTrackCc(a.Id, 64, 127, 16);
        Tick(e);
        Read(e);
        target.SetMidiSources([]);
        yield return (Releases().Length == 0, "Remote CC disconnect preserves the receiver's own sustain");
        e.Midi.SendTrackCc(target.Id, 64, 0, 16);
        yield return (Releases() is [0xbf], "Remote CC repeated down values count as one hold per source");
    }

    private static IEnumerable<(bool, string)> RemoteChannels()
    {
        using var e = new Nota.Engine.Engine();
        e.Midi.AddTestPort(Port);
        var target = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        target.SetExternalMidi("test:" + Port, 3);
        Tick(e);
        Read(e);
        e.Midi.SendTrackCc(target.Id, 23, 83, 16);
        Tick(e);
        var direct = Read(e).Where(b => Cc(b, 23, 83)).ToArray();
        yield return (direct.Length == 1 && direct[0][0] == 0xbf,
            "Remote CC keeps channel 16 through a direct instrument render");

        var source = e.Tracks.AddInstrument();
        target.SetMidiSources([source.Id]);
        Tick(e);
        Read(e);
        e.Midi.SendTrackCc(source.Id, 23, 72, 16);
        e.Midi.SendTrackCc(source.Id, 23, 72, 1);
        Tick(e);
        var merged = Read(e).Where(b => Cc(b, 23, 72)).Select(b => b[0]).Order().ToArray();
        yield return (merged.SequenceEqual(new byte[] { 0xb0, 0xbf }),
            "Remote CC keeps equal values on separate channels through a routed MIDI merge");

        e.Midi.SendTrackController(target.Id, 23, 72f / 127);
        Tick(e);
        var normal = Read(e).Where(b => Cc(b, 23, 72)).ToArray();
        yield return (normal.Length == 1 && normal[0][0] == 0xb2,
            "Remote CC leaves the default channel and its controller state independent");

        e.Transport.Play();
        Tick(e);
        e.Midi.SendTrackCc(target.Id, 65, 127, 16);
        e.Midi.SendTrackCc(target.Id, 65, 127, 1);
        Tick(e);
        e.Midi.SendTrackCc(target.Id, 65, 0, 1);
        Tick(e);
        Read(e);
        e.Transport.Stop();
        Tick(e);
        var resets = Read(e).Where(b => Cc(b, 65, 0)).ToArray();
        yield return (resets.Length == 1 && resets[0][0] == 0xbf,
            "Remote CC stop resets only the channel that still holds the pedal");
    }

    // A default-route pedal and a Remote CC pedal that land on the same output channel are one
    // pedal: neither release lifts it while the other still holds it (#1158).
    private static IEnumerable<(bool, string)> RemoteSharedChannelPedal()
    {
        using var e = new Nota.Engine.Engine();
        e.Midi.AddTestPort(Port);
        var target = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        target.SetExternalMidi("test:" + Port, 3);
        Tick(e);
        Read(e);
        byte[] Ups()
        {
            Tick(e);
            return Read(e).Where(m => Cc(m, 64, 0)).Select(m => m[0]).ToArray();
        }

        e.Midi.SendTrackController(target.Id, 64, 1f);
        e.Midi.SendTrackCc(target.Id, 64, 127, 3);
        Tick(e);
        Read(e);
        e.Midi.SendTrackCc(target.Id, 64, 20, 3);
        Tick(e);
        yield return (!Read(e).Any(m => m.Length == 3 && (m[0] & 0xf0) == 0xb0 && m[1] == 64),
            "Remote CC pedal-up keeps the default route's sustain on the same channel");
        e.Midi.SendTrackController(target.Id, 64, 0f);
        yield return (Ups() is [0xb2], "the default route's pedal-up lifts sustain once the Remote hold is gone");

        e.Midi.SendTrackCc(target.Id, 64, 127, 3);
        e.Midi.SendTrackController(target.Id, 64, 1f);
        Tick(e);
        Read(e);
        e.Midi.SendTrackController(target.Id, 64, 0f);
        yield return (Ups().Length == 0, "the default route's pedal-up keeps a Remote hold on the same channel");
        e.Midi.SendTrackCc(target.Id, 64, 0, 3);
        yield return (Ups() is [0xb2], "the Remote pedal-up lifts sustain once the default route lets go");

        e.Midi.SendTrackController(target.Id, 64, 1f);
        e.Midi.SendTrackCc(target.Id, 64, 127, 5);
        Tick(e);
        Read(e);
        e.Midi.SendTrackCc(target.Id, 64, 0, 5);
        yield return (Ups() is [0xb4], "a Remote pedal-up on another channel still lifts that channel");
        e.Midi.SendTrackController(target.Id, 64, 0f);
        Tick(e);
    }

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var result in RemoteSharedChannelPedal()) yield return result;
        foreach (var result in RemoteChannels()) yield return result;
        foreach (var result in RemotePedalOwners()) yield return result;
        foreach (var result in HybridOwnershipHandback()) yield return result;
        yield return ChaseExpression();
        foreach (var result in ExpressionOwnership()) yield return result;
        foreach (var result in Session()) yield return result;
        foreach (var result in Recording()) yield return result;
        foreach (var result in RecordExpressionOwners()) yield return result;
        foreach (var result in RecordingLifecycle()) yield return result;
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
            var a = e.Tracks.AddInstrument(); var b = e.Tracks.AddInstrument(); var d = e.Tracks.AddInstrument();
            foreach (var track in new[] { a, b, d }) track.Devices.SetInstrument(0);
            a.SetMute(true); b.SetMute(true); d.SetMidiSources([a.Id, b.Id]);
            e.Midi.SendController(a, 64, 1); e.Midi.NoteOn(b, 60, 0.8f); Peak(e, 0.5);
            e.Midi.NoteOff(b, 60); Peak(e, 0.5); float sustained = Peak(e, 0.25);
            d.SetMidiSources([b.Id]); Peak(e, 2); float released = Peak(e, 0.25);
            yield return (sustained > 0.01f && released < 1e-4f,
                $"one source's sustain audibly holds another source's released note and disconnecting the pedal owner ends it ({sustained:F3} → {released:G2})");
        }
        using (var e = Setup(out var a, out _, out _))
        {
            a.Devices.AddMidiEffect(1); Tick(e); Read(e);
            e.Midi.NoteOn(a, 60, 0.8f); Advance(e, 0.25); Read(e);
            a.Devices.SetMidiEffectBypassed(0, false); a.Devices.MoveMidiEffect(0, 0); e.Tracks.AddAudio(); Tick(e);
            yield return (!Read(e).Any(x => (x[0] & 0xe0) == 0x80),
                "unchanged MIDI bypass/order and an unrelated graph edit preserve held routed voices");
        }
        foreach (string change in new[] { "remove", "reorder", "bypass", "bypass-roundtrip", "undo-remove" })
        using (var e = Setup(out var a, out var b, out _))
        {
            int chord = a.Devices.AddMidiEffect(1);
            int second = a.Devices.AddMidiEffect(2); // A separate passthrough slot makes reordering observable.
            a.Devices.SetMidiEffectBypassed(second, true);
            Tick(e); Read(e);
            e.Midi.NoteOn(a, 60, 0.8f); e.Midi.NoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] pitches = Read(e).Where(x => x.Length == 3 && (x[0] & 0xf0) == 0x90 && x[2] > 0 && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            e.History.Clear();
            if (change is "remove" or "undo-remove") a.Devices.RemoveMidiEffect(chord);
            else if (change == "reorder") a.Devices.MoveMidiEffect(chord, 1);
            else
            {
                a.Devices.SetMidiEffectBypassed(chord, true);
                if (change == "bypass-roundtrip") a.Devices.SetMidiEffectBypassed(chord, false);
            }
            Tick(e); var reset = Read(e);
            yield return (pitches.Length > 1 && pitches.All(p => reset.Count(x => Off(x, p)) == 1)
                && !reset.Any(x => Off(x, 84) || On(x, 84)),
                $"MIDI effect {change} closes its old expanded output without cutting another source (pitches={string.Join(",", pitches)}; messages={string.Join(" / ", reset.Select(x => Convert.ToHexString(x)))})");
            if (change == "undo-remove")
            {
                bool undone = e.History.Undo(); Tick(e); Read(e);
                e.Midi.NoteOff(a, 60); Tick(e); Read(e);
                e.Midi.NoteOn(a, 60, 0.8f); Advance(e, 0.25); var replay = Read(e);
                yield return (undone && pitches.All(p => replay.Any(x => On(x, p))),
                    "undoing MIDI effect removal restores an active pipeline without stale held output");
            }
            e.Midi.NoteOff(b, 84); Tick(e);
            yield return (Read(e).Count(x => Off(x, 84)) == 1,
                $"the other source retains its note ownership after MIDI effect {change}");
        }
        using (var e = Setup(out _, out var b, out var d))
        {
            int chord = d.Devices.AddMidiEffect(1); Tick(e); Read(e);
            e.Midi.NoteOn(d, 60, 0.8f); e.Midi.NoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] own = Read(e).Where(x => x.Length == 3 && (x[0] & 0xf0) == 0x90 && x[2] > 0 && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            d.Devices.RemoveMidiEffect(chord); Tick(e); var reset = Read(e);
            yield return (own.Length > 1 && own.All(p => reset.Count(x => Off(x, p)) == 1)
                && !reset.Any(x => Off(x, 84) || On(x, 84) || (x.Length == 3 && (x[0] & 0xf0) == 0xb0 && x[1] == 123)),
                "editing the receiver's own MIDI chain releases its local voices while incoming source notes stay held");
            e.Midi.NoteOff(b, 84); Tick(e);
            yield return (Read(e).Count(x => Off(x, 84)) == 1,
                "incoming note ownership survives removal of the receiver's local MIDI effect");
        }
        using (var e = Setup(out var a, out var b, out _))
        {
            a.Devices.AddMidiEffect(1); // Chord: the routed output owns expanded pitches, not just the input key.
            var target = e.Tracks.AddInstrument(); target.Devices.SetInstrument(0);
            e.Midi.NoteOn(a, 60, 0.8f); e.Midi.NoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] pitches = Read(e).Where(x => x.Length == 3 && (x[0] & 0xf0) == 0x90 && x[2] > 0 && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            int moved = a.Devices.TransferDevice((int)DeviceFamily.Midi, 0, target, -1, false, out _);
            Tick(e); var reset = Read(e);
            yield return (moved == 0 && pitches.Length > 1 && pitches.All(p => reset.Count(x => Off(x, p)) == 1)
                && !reset.Any(x => Off(x, 84) || On(x, 84)),
                "moving a source MIDI effect releases its expanded routed output without cutting another source");
            e.Midi.NoteOff(b, 84); Tick(e);
            yield return (Read(e).Count(x => Off(x, 84)) == 1,
                "the unaffected source releases normally after another source's MIDI effect move");
        }
        using (var e = Setup(out var a, out var b, out _))
        {
            a.Devices.AddMidiEffect(1); // Chord expands the input into several independently released pitches.
            e.Midi.NoteOn(a, 60, 0.8f); e.Midi.NoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] pitches = Read(e).Where(x => x.Length == 3 && (x[0] & 0xf0) == 0x90 && x[2] > 0 && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            int rack = a.Devices.GroupDevices(0, 1, false, -1, 0);
            Tick(e); var duringGroup = Read(e);
            e.Midi.NoteOff(a, 60); Tick(e); var release = Read(e);
            yield return (rack < -2 && pitches.Length > 1 && duringGroup.Length == 0
                && pitches.All(p => release.Count(x => Off(x, p)) == 1)
                && !release.Any(x => Off(x, 84) || On(x, 84)),
                $"grouping a live Chord keeps its expanded output sounding and releases it on the original key-up ({pitches.Length} pitches, {duringGroup.Length} edit messages, {release.Length} release messages)");
            e.Midi.NoteOff(b, 84); Tick(e);
            yield return (Read(e).Count(x => Off(x, 84)) == 1,
                "another source releases normally after a held chord is grouped");
        }
        foreach (bool remove in new[] { false, true })
        {
            using var e = Setup(out var a, out var b, out _);
            a.Devices.AddMidiEffect(1);
            e.Midi.NoteOn(a, 60, 0.8f); e.Midi.NoteOn(b, 84, 0.7f); Advance(e, 0.25);
            int[] pitches = Read(e).Where(x => x.Length == 3 && On(x, x[1]) && x[1] != 84)
                .Select(x => (int)x[1]).Distinct().ToArray();
            a.Devices.GroupDevices(0, 1, false, -1, 0);
            Tick(e); Read(e);
            bool edited = true;
            var mr = a.Devices.MidiRackAt(0);
            if (remove) edited = mr.RemoveChainDevice(0, 0);
            else mr.SetChainTranspose(0, 12);
            Tick(e); var edit = Read(e);
            e.Midi.NoteOff(a, 60); Tick(e); var release = Read(e);
            e.Midi.NoteOff(b, 84); Tick(e); var other = Read(e);
            yield return (edited && pitches.Length == 4 && pitches.All(p => (remove ? edit : release).Count(x => Off(x, p)) == 1)
                && !edit.Concat(release).Any(x => Off(x, 84) || On(x, 84)) && other.Count(x => Off(x, 84)) == 1,
                $"reconfiguring a just-grouped MIDI rack (remove processor={remove}) releases its original output and leaves the other source held ({edit.Length} edit messages, {release.Length} release messages)");
        }
        using (var e = Setup(out var a, out var b, out var d))
        {
            e.Midi.NoteOn(a, 60, 0.8f); e.Midi.NoteOn(b, 64, 0.7f); Tick(e);
            var starts = Read(e);
            yield return (starts.Count(x => On(x, 60)) == 1 && starts.Count(x => On(x, 64)) == 1
                && starts.All(x => (x[0] & 15) == 2), "both muted internal sources reach the External MIDI receiver on its actual channel");
            d.SetMidiSources([b.Id, a.Id]); Tick(e);
            yield return (!Read(e).Any(x => Off(x, 60) || Off(x, 64) || On(x, 60) || On(x, 64)),
                "reordering a MIDI source list preserves held ownership without releases or retriggers");
            d.SetMidiSources([b.Id]); Tick(e);
            var removed = Read(e);
            yield return (removed.Count(x => Off(x, 60)) == 1 && !removed.Any(x => Off(x, 64)),
                "disconnecting one source releases only its distinct held note");
            e.Midi.NoteOff(b, 64); Tick(e);
            yield return (Read(e).Count(x => Off(x, 64)) == 1, "the remaining source still releases its own note");
        }
        using (var e = Setup(out var a, out var b, out var d))
        {
            e.Midi.NoteOn(a, 60, 0.8f); e.Midi.NoteOn(b, 60, 0.7f); Tick(e);
            yield return (Read(e).Count(x => On(x, 60)) == 2, "same-pitch fan-in retains both source note-ons and their articulation");
            e.Midi.NoteOff(a, 60); Tick(e);
            yield return (!Read(e).Any(x => Off(x, 60)), "one source key-up cannot cut another source's same-pitch hold");
            d.SetMidiSources([]); Tick(e);
            yield return (Read(e).Count(x => Off(x, 60)) == 2, "removing the final owner closes every emitted same-pitch voice");
        }
        using (var e = Setup(out var a, out var b, out var d))
        {
            d.SetMidiSources([]); e.Midi.NoteOn(d, 60, 0.9f); Tick(e); Read(e);
            d.SetMidiSources([a.Id, b.Id]); e.Midi.NoteOn(a, 60, 0.8f); Tick(e); Read(e);
            d.SetMidiSources([]); Tick(e);
            yield return (!Read(e).Any(x => Off(x, 60)), "a local key held before adding routes survives their removal");
            e.Midi.NoteOff(d, 60); Tick(e);
            yield return (Read(e).Count(x => Off(x, 60)) == 2, "the preexisting local owner releases every remaining voice after fan-in disconnect");
        }
        using (var e = Setup(out _, out var b, out var d))
        {
            d.SetMidiSources([]); e.Midi.NoteOn(b, 67, 0.65f); Tick(e); Read(e);
            d.SetMidiSources([b.Id]); Tick(e);
            var chased = Read(e);
            yield return (chased.Count(x => On(x, 67)) == 1 && chased.Single(x => On(x, 67))[2] is >= 81 and <= 84,
                "a newly connected source chases an already-held post-FX key at its velocity");
            e.Midi.NoteOff(b, 67); Tick(e);
            yield return (Read(e).Count(x => Off(x, 67)) == 1, "a chased key ends with its source's later release");
        }
        using (var e = Setup(out var a, out var b, out var d))
        {
            e.Midi.SendController(a, 64, 1); Tick(e);
            yield return (Read(e).Count(x => Cc(x, 64, 127)) == 1, "a source pedal reaches the shared sustain wire once");
            e.Midi.SendController(b, 64, 1); Tick(e);
            yield return (!Read(e).Any(x => x.Length == 3 && (x[0] & 0xf0) == 0xb0 && x[1] == 64),
                "a second pedal owner does not duplicate effective sustain-down");
            e.Midi.SendController(a, 64, 0); Tick(e);
            yield return (!Read(e).Any(x => Cc(x, 64, 0)), "one pedal release keeps another source's sustain active");
            d.SetMidiSources([a.Id]); Tick(e);
            yield return (Read(e).Count(x => Cc(x, 64, 0)) == 1, "disconnecting the final pedal owner releases shared sustain");
        }
        using (var e = Setup(out var a, out var b, out var d))
        {
            e.Midi.SendController(a, 1, 0.25f); Tick(e); Read(e);
            e.Midi.SendController(b, 1, 0.75f); Tick(e);
            yield return (Read(e).Any(x => Cc(x, 1, 95)), "the later source controller value reaches the merged instrument");
            d.SetMidiSources([a.Id]); Tick(e);
            yield return (Read(e).Any(x => Cc(x, 1, 32)), "removing the last controller writer restores the surviving source value");
        }
        using (var e = Setup(out var a, out var b, out var d))
        {
            int clip = a.Clips.AddMidi(0, 8);
            a.Clips.SetMidiController(clip, 64, [new AutomationPoint(0, 1)]);
            e.Transport.Seek(0); e.Transport.Play(); Tick(e); bool down = Read(e).Any(x => Cc(x, 64, 127));
            e.Transport.Stop(); Tick(e); Read(e);
            d.SetMidiSources([b.Id]); Tick(e); Read(e);
            d.SetMidiSources([a.Id, b.Id]); Tick(e);
            yield return (down && !Read(e).Any(x => Cc(x, 64, 127)),
                "reconnecting after transport stop cannot chase a stopped clip's old pedal-down");
        }
        using (var e = Setup(out var a, out var b, out var d))
        {
            var other = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi); other.SetExternalMidi("test:" + Port, 5);
            other.SetMidiSources([a.Id, b.Id]); Tick(e); Read(e);
            e.Midi.NoteOn(a, 60, 0.8f); Tick(e); var on = Read(e);
            d.SetMidiSources([]); Tick(e); var disconnect = Read(e);
            e.Midi.NoteOff(a, 60); Tick(e); var off = Read(e);
            yield return (on.Count(x => On(x, 60)) == 2 && on.Where(x => On(x, 60)).Select(x => x[0] & 15).Order().SequenceEqual([2, 4])
                && disconnect.Count(x => Off(x, 60)) == 1 && disconnect.Any(x => Off(x, 60) && (x[0] & 15) == 2)
                && off.Count(x => Off(x, 60)) == 1 && off.Any(x => Off(x, 60) && (x[0] & 15) == 4),
                "fan-out receiver ownership is independent: disconnecting one receiver never releases the other");
        }
        using (var e = Setup(out var a, out var b, out var d))
        {
            e.Midi.NoteOn(a, 60, 0.8f); e.Midi.NoteOn(b, 64, 0.8f); Tick(e); Read(e); e.History.Clear();
            d.SetMidiSources([b.Id]); Tick(e); Read(e);
            bool undo = e.History.Undo(); Tick(e); var restored = Read(e);
            bool redo = e.History.Redo(); Tick(e); var removed = Read(e);
            yield return (undo && redo && restored.Count(x => On(x, 60)) == 1 && !restored.Any(x => Off(x, 64) || On(x, 64))
                && removed.Count(x => Off(x, 60)) == 1 && !removed.Any(x => Off(x, 64) || On(x, 64)),
                "MIDI route undo/redo chases and releases the changed owner without disturbing the held surviving source");
        }
        using (var e = Setup(out var a, out _, out var d))
        {
            d.SetMidiSources([]); e.Midi.SendController(a, 64, 1); e.Midi.NoteOn(a, 60, 0.8f); Tick(e); Read(e);
            d.SetMidiSources([a.Id]); e.Midi.NoteOff(a, 60); Tick(e); var messages = Read(e);
            int down = Array.FindIndex(messages, x => Cc(x, 64, 127));
            int on = Array.FindIndex(messages, x => On(x, 60)), off = Array.FindIndex(messages, x => Off(x, 60));
            yield return (down >= 0 && down < on && on < off,
                "connecting on the source key-up block chases its pedal before its balanced note-on/off, with no stuck onset");
        }
        using (var e = Setup(out var a, out var b, out var d))
        {
            d.SetMidiSources([a.Id]); e.Midi.SendController(a, 64, 1); e.Midi.SendController(b, 64, 1); Tick(e); Read(e);
            d.SetMidiSources([b.Id]); Tick(e);
            yield return (!Read(e).Any(x => Cc(x, 64, 0)),
                "atomic source replacement between held pedals never emits a transient sustain-up");
        }
    }

    private static IEnumerable<(bool, string)> RecordExpressionOwners()
    {
        foreach (string mode in new[] { "Arrangement", "Session", "held before REC" })
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120); e.Transport.SetMetronome(false); e.Transport.SetCountIn(0); e.Session.SetLaunchQuantization(0);
            var a = e.Tracks.AddInstrument(); var b = e.Tracks.AddInstrument(); var target = e.Tracks.AddInstrument();
            a.SetMute(true); b.SetMute(true);
            target.SetArmed(true); target.SetMidiSources([a.Id, b.Id]);
            // Identical pitch and sample position. Only source and note token distinguish the curves.
            if (mode == "Session")
            {
                foreach (var (source, velocity, bend) in new[] { (a, 0.4f, 4f), (b, 0.8f, -6f) })
                {
                    e.Session.AddMidiClip(source, 0, 4);
                    var note = new MidiNote(60, 0.25, 1, velocity)
                    {
                        ExpressionId = e.Midi.CreateNoteExpression([new((int)ExpressionDimension.Bend, 0, bend)])
                    };
                    e.Session.SetNotes(source, 0, [note]);
                }
                e.Transport.Play(); e.Session.LaunchScene(0); Tick(e);
                e.Recorder.RecordSlot(target, 0);
            }
            else
            {
                a.Clips.SetNotes(a.Clips.AddMidi(0, 4), [new MidiNote(60, 0.25, 1, 0.4f)]);
                b.Clips.SetNotes(b.Clips.AddMidi(0, 4), [new MidiNote(60, 0.25, 1, 0.8f)]);
                e.Transport.Seek(0); Tick(e);
                if (mode == "Arrangement") e.Recorder.Start();
                else e.Transport.Play();
            }
            Advance(e, 0.5);
            if (mode != "Session")
            {
                e.Midi.SendExpression(a, 60, ExpressionDimension.Bend, 4);
                e.Midi.SendExpression(b, 60, ExpressionDimension.Bend, -6);
            }
            Advance(e, 0.25);
            if (mode == "held before REC") e.Recorder.Start();
            Advance(e, 0.75);
            if (mode == "Session") e.Recorder.StopSessionRecording();
            else e.Recorder.Stop();
            Tick(e);
            var notes = (mode == "Session" ? e.Session.GetNotes(target, 0) : target.Clips.GetNotes(0))
                .OrderBy(n => n.Velocity).ToArray();
            float Bend(MidiNote note) => note.ExpressionId == 0 ? float.NaN : e.Midi.GetNoteExpression(note.ExpressionId)
                .Where(p => p.Dimension == (int)ExpressionDimension.Bend).Select(p => p.Value).DefaultIfEmpty(float.NaN).Last();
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
            using var e = new Nota.Engine.Engine(); e.Transport.SetBpm(120); e.Transport.SetMetronome(false); e.Transport.SetCountIn(0);
            var a = e.Tracks.AddInstrument(); var b = e.Tracks.AddInstrument(); var d = e.Tracks.AddInstrument();
            a.SetMute(true); b.SetMute(true); d.SetArmed(true); d.SetMidiSources([a.Id, b.Id]);
            if (mode == "muted") d.SetMute(true);
            if (mode == "bypassed") d.Devices.SetAudioEffectBypassed(-1, true);
            int ca = a.Clips.AddMidi(0, 8), cb = b.Clips.AddMidi(0, 8);
            a.Clips.SetNotes(ca, [new MidiNote(60, 0, mode == "disconnect" ? 7 : 1, 0.4f)]);
            if (mode != "disconnect") b.Clips.SetNotes(cb, [new MidiNote(mode == "overlap" ? 60 : 64, 0.25, 2, 0.8f)]);
            if (mode == "controllers")
            {
                a.Clips.SetMidiController(ca, 64, [new AutomationPoint(0, 1), new AutomationPoint(1, 0)]);
                b.Clips.SetMidiController(cb, 64, [new AutomationPoint(0, 0), new AutomationPoint(0.25, 1), new AutomationPoint(2, 0)]);
            }
            e.Transport.Seek(0); Tick(e); e.Recorder.Start(); Advance(e, mode == "disconnect" ? 1 : 3);
            if (mode == "disconnect") { d.SetMidiSources([]); Advance(e, 0.5); }
            e.Recorder.Stop(); e.Poll();
            var notes = d.Clips.GetNotes(0);
            d.Clips.TryGetSnapshot(0, out var clip);
            double Start(MidiNote n) => clip.StartBeat + n.StartBeat;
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
                var pedal = d.Clips.GetMidiController(0, 64);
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
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); e.Transport.SetMetronome(false); e.Transport.SetCountIn(0);
            var source = e.Tracks.AddInstrument(); var other = e.Tracks.AddInstrument(); var d = e.Tracks.AddInstrument();
            var target = e.Tracks.AddInstrument(); source.SetMute(true); other.SetMute(true);
            source.Devices.AddMidiEffect(1);
            int second = source.Devices.AddMidiEffect(2); source.Devices.SetMidiEffectBypassed(second, true);
            d.SetMidiSources([source.Id, other.Id]); d.SetArmed(true);
            e.Recorder.Start(); e.Midi.NoteOn(source, 60, 0.8f); e.Midi.NoteOn(other, 84, 0.7f); Advance(e, 0.5);
            if (change == "move") source.Devices.TransferDevice((int)DeviceFamily.Midi, 0, target, -1, false, out _);
            else if (change == "remove") source.Devices.RemoveMidiEffect(0);
            else if (change == "reorder") source.Devices.MoveMidiEffect(0, 1);
            else
            {
                source.Devices.SetMidiEffectBypassed(0, true);
                if (change == "bypass-roundtrip") source.Devices.SetMidiEffectBypassed(0, false);
            }
            Advance(e, 0.5);
            e.Midi.NoteOff(other, 84); Advance(e, 0.25); e.Recorder.Stop(); Tick(e);
            var notes = d.Clips.GetNotes(0); d.Clips.TryGetSnapshot(0, out var clip);
            var expanded = notes.Where(n => n.Pitch != 84).ToArray();
            yield return (expanded.Length > 1 && expanded.All(n => Math.Abs(clip.StartBeat + n.StartBeat + n.LengthBeats - 0.5) < 0.03)
                && notes.Count(n => n.Pitch == 84 && Math.Abs(n.LengthBeats - 1) < 0.04) == 1,
                $"source MIDI effect {change} closes expanded recorded notes at the edit while another source keeps recording");
        }
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); e.Transport.SetMetronome(false); e.Transport.SetCountIn(0);
            var source = e.Tracks.AddInstrument(); var d = e.Tracks.AddInstrument(); var other = e.Tracks.AddInstrument();
            source.SetMute(true);
            foreach (var target in new[] { d, other }) { target.SetMidiSources([source.Id]); target.SetArmed(true); }
            e.Transport.Play(); e.Midi.NoteOn(source, 60, 0.7f); Advance(e, 0.5);
            e.Recorder.Start(); Advance(e, 0.5); e.Midi.NoteOff(source, 60); Advance(e, 0.25); e.Recorder.Stop(); Tick(e);
            bool both = true;
            foreach (var target in new[] { d, other })
            {
                var notes = target.Clips.GetNotes(0); target.Clips.TryGetSnapshot(0, out var clip);
                both &= notes.Length == 1 && Math.Abs(clip.StartBeat + notes[0].StartBeat) < 0.03
                    && Math.Abs(notes[0].LengthBeats - 1) < 0.04;
            }
            yield return (both, "a routed key held before REC seeds both armed receivers from its original press without a shared seed cache");
        }
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); e.Transport.SetMetronome(false); e.Transport.SetCountIn(0);
            var source = e.Tracks.AddInstrument(); var d = e.Tracks.AddInstrument();
            d.SetMidiSources([source.Id]); d.SetArmed(true); source.SetMute(true);
            int clip = source.Clips.AddMidi(0, 8); source.Clips.SetNotes(clip, [new MidiNote(60, 0, 7, 0.8f)]);
            e.Recorder.Start(); Advance(e, 1); e.Recorder.Stop(); Tick(e);
            var notes = d.Clips.GetNotes(0);
            yield return (notes.Length == 1 && Math.Abs(notes[0].LengthBeats - 1) < 0.03,
                "stopping REC closes a still-held routed onset at the last capture boundary");
        }
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); e.Transport.SetMetronome(false); e.Transport.SetCountIn(0); e.Session.SetLaunchQuantization(0);
            var source = e.Tracks.AddInstrument(); var d = e.Tracks.AddInstrument();
            source.SetMute(true); d.SetMidiSources([source.Id]); d.SetArmed(true);
            e.Session.AddMidiClip(source, 0, 4); e.Session.SetNotes(source, 0, [new MidiNote(60, 0, 1, 0.8f)]);
            e.Transport.Play(); e.Session.LaunchSlot(source, 0); Advance(e, 0.25);
            e.Recorder.RecordSlot(d, 0); Advance(e, 1); e.Recorder.StopSessionRecording(); Tick(e);
            var notes = e.Session.GetNotes(d, 0);
            yield return (notes.Length == 1 && Math.Abs(notes[0].StartBeat) < 0.03 && Math.Abs(notes[0].LengthBeats - 0.75) < 0.05,
                "a Session take prints a held routed note on the receiver slot's own clock");
        }
    }

    private static IEnumerable<(bool, string)> Session()
    {
        using (var e = Setup(out var a, out var b, out var d))
        {
            e.Session.SetLaunchQuantization(0);
            foreach (var pair in new[] { (a, 60), (b, 64), (d, 72) })
            {
                e.Session.AddMidiClip(pair.Item1, 0, 8);
                e.Session.SetNotes(pair.Item1, 0, [new MidiNote(pair.Item2, 0, 7, 0.8f)]);
            }
            e.Tracks.TryMove(d, 0); e.Transport.Play(); e.Session.LaunchSlot(a, 0); e.Session.LaunchSlot(b, 0); e.Session.LaunchSlot(d, 0);
            Advance(e, 0.25); var started = Read(e);
            yield return (new[] { 60, 64, 72 }.All(p => started.Count(x => On(x, p)) == 1),
                "a Session receiver merges its own clip with both muted Session sources even when it renders before them");
            e.Session.StopSlot(d); Tick(e); var ownStopped = Read(e);
            yield return (ownStopped.Count(x => Off(x, 72)) == 1 && !ownStopped.Any(x => Off(x, 60) || Off(x, 64)
                || On(x, 60) || On(x, 64) || Cc(x, 123, 0) || Cc(x, 120, 0)),
                "stopping the receiver's own Session clip preserves incoming held notes without flushing or retriggering them");
            e.Session.StopSlot(a); Tick(e); var sourceStopped = Read(e);
            yield return (sourceStopped.Count(x => Off(x, 60)) == 1 && !sourceStopped.Any(x => Off(x, 64)),
                "stopping one muted Session source releases its routed ownership and preserves another source");
        }
        using (var e = Setup(out var a, out var b, out _))
        {
            e.Session.SetLaunchQuantization(0);
            e.Session.AddMidiClip(a, 0, 0.5); e.Session.SetNotes(a, 0, [new MidiNote(60, 0, 4, 0.8f)]);
            e.Session.TryGetClipProps(a, 0, out var props); e.Session.SetClipProps(a, 0, props with { Loop = false });
            e.Session.AddMidiClip(b, 0, 8); e.Session.SetNotes(b, 0, [new MidiNote(64, 0, 7, 0.8f)]);
            e.Transport.Play(); e.Session.LaunchSlot(a, 0); e.Session.LaunchSlot(b, 0); Advance(e, 0.2); Read(e);
            Advance(e, 0.6); var ended = Read(e);
            yield return (e.Session.GetSlotState(a, 0) == SlotState.Filled && ended.Count(x => Off(x, 60)) == 1
                && !ended.Any(x => Off(x, 64)),
                "a muted one-shot Session source closes a note longer than its clip without cutting another source");
        }
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); e.Transport.SetMetronome(false); e.Session.SetLaunchQuantization(0); e.Midi.AddTestPort(Port);
            var source = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi); var receiver = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
            source.SetExternalMidi("test:" + Port, 7); receiver.SetExternalMidi("test:" + Port, 3);
            receiver.SetMidiSources([source.Id]); source.Devices.AddMidiEffect(0);
            e.Session.AddMidiClip(source, 0, 4);
            e.Session.SetNotes(source, 0, [new MidiNote(60, 0, 4, 0.8f), new MidiNote(64, 0, 4, 0.8f)]);
            e.Transport.Play(); e.Session.LaunchSlot(source, 0); Advance(e, 1); var messages = e.Midi.ReadTestOutput(Port);
            var own = messages.Where(x => (x.Bytes[0] & 15) == 6 && (x.Bytes[0] & 0xe0) == 0x80).ToArray();
            var forwarded = messages.Where(x => (x.Bytes[0] & 15) == 2 && (x.Bytes[0] & 0xe0) == 0x80).ToArray();
            yield return (own.Length >= 3 && own.Length == forwarded.Length && own.Zip(forwarded)
                .All(p => p.First.DueNanoseconds == p.Second.DueNanoseconds && (p.First.Bytes[0] & 0xf0) == (p.Second.Bytes[0] & 0xf0)
                    && p.First.Bytes.AsSpan(1).SequenceEqual(p.Second.Bytes.AsSpan(1))),
                "a Session arpeggiator runs once: its own and routed MIDI have identical events and sample timestamps");
        }
    }
}
