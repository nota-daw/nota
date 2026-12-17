// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MainRoutingHybridTests
{
    private const int Rate = 48000, Block = 128;
    public static IEnumerable<(bool, string)> Run()
    {
        foreach (double offsetMs in new[] { 500.0, -500.0 })
        {
            var direct = ShiftedRepeat(LookaheadMode.Off, offsetMs);
            var hybrid = ShiftedRepeat(LookaheadMode.Auto, offsetMs);
            double difference = direct.Audio.Zip(hybrid.Audio, (a, b) => Math.Abs((double)a - b)).Max();
            yield return (direct.Audio.Max(Math.Abs) > 0.001f && hybrid.Stats.CacheHits > 0 && difference < 1e-5,
                $"hybrid repeat with {offsetMs} ms offset matches realtime playback (hits={hybrid.Stats.CacheHits}, misses={hybrid.Stats.CacheMisses}, drops={hybrid.Stats.DropTicks}, diff={difference:G3})");
        }

        string path = Path.Combine(Path.GetTempPath(), "nota-main-hybrid-" + Guid.NewGuid().ToString("N") + ".wav");
        WavWriter.WriteStereo(path, 2, Rate, i => (0.08 * Math.Sin(2 * Math.PI * 337 * i / Rate), 0));
        try
        {
            (float[] Audio, LookaheadStatistics Stats, bool Live) Mix(LookaheadMode mode)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = 4;
                e.Diagnostics.Lookahead = mode;
                e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
                var receiver = e.Tracks.AddAudio(); var audio = e.Tracks.AddAudio();
                var instrument = e.Tracks.AddInstrument(InstrumentKind.VoltSynth); var live = e.Tracks.AddInstrument();
                foreach (var t in new[] { receiver, audio, instrument, live }) t.SetPan(-1);
                int own = receiver.Clips.AddAudio(path, 0); audio.Clips.AddAudio(path, 0); audio.SetVolume(0.3f);
                int gain = receiver.Devices.AddAudioEffectIndex(4); receiver.Devices.SetAudioEffectParameter(gain, 0, -6);
                instrument.Devices.AddAudioEffectIndex(0); instrument.SetVolume(0.05f);
                int clip = instrument.Clips.AddMidi(0, 4); instrument.Clips.SetNotes(clip, [new MidiNote(48, 0, 4, 0.8f)]);
                foreach (var t in new[] { audio, instrument, live }) t.RouteOutputTo(receiver);
                live.SetArmed(true); e.RenderOffline(new float[Block * 2], Block, Rate); e.Transport.Seek(0); e.Transport.Play();
                // Read past the 8192-frame ring wrap while the worker keeps appending.
                const int blockCount = 96;
                var all = new float[blockCount * Block * 2]; var block = new float[Block * 2];
                for (int i = 0; i < blockCount; ++i)
                {
                    e.Diagnostics.RenderDeviceBlock(block, Block); block.CopyTo(all, i * block.Length);
                    if (mode == LookaheadMode.Auto && i == 0) Thread.Sleep(25);
                    else if (mode == LookaheadMode.Auto && i % 6 == 0) Thread.Sleep(4);
                }
                var stats = e.Diagnostics.ReadLookaheadStatistics();
                audio.SetMute(true); instrument.SetMute(true); receiver.Clips.SetActive(own, false);
                e.Diagnostics.RenderDeviceBlock(block, Block); float quiet = block.Max(Math.Abs);
                e.Midi.NoteOn(live, 72, 0.95f); e.Diagnostics.RenderDeviceBlock(block, Block); float immediate = block.Max(Math.Abs);
                e.Midi.NoteOff(live, 72);
                return (all, stats, quiet < 1e-6 && immediate > 0.001f);
            }
            var off = Mix(LookaheadMode.Off); var auto = Mix(LookaheadMode.Auto);
            double difference = off.Audio.Zip(auto.Audio, (a, b) => Math.Abs((double)a - b)).Max();
            yield return (difference == 0 && auto.Audio.Max(Math.Abs) > 0.01 && auto.Stats.CacheHits > 128
                && auto.Stats.AnticipativeTracks == 2 && auto.Stats.LiveTracks == 2 && auto.Live,
                $"custom main hybrid: audio/instrument sources use lookahead across a cache ring wrap, receiving/live tracks stay realtime, audio is exact and live notes respond immediately (hits={auto.Stats.CacheHits}, ant={auto.Stats.AnticipativeTracks}, live={auto.Stats.LiveTracks}, misses={auto.Stats.CacheMisses}, drops={auto.Stats.DropTicks}, diff={difference:G3})");

            (float[] Audio, bool Changes, long Hits, LookaheadStatistics After) Edits(LookaheadMode mode)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = 4;
                e.Diagnostics.Lookahead = mode;
                e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
                var receiver = e.Tracks.AddAudio(); var source = e.Tracks.AddAudio();
                receiver.SetPan(-1); source.SetPan(-1); source.Clips.AddAudio(path, 0);
                source.RouteOutputTo(receiver); e.RenderOffline(new float[Block * 2], Block, Rate); e.Transport.Play();
                var all = new List<float>(); var block = new float[Block * 2];
                float Tick()
                {
                    // This is a device callback cadence, not an offline cache-starvation test.
                    if (mode == LookaheadMode.Auto) Thread.Sleep(4);
                    e.Diagnostics.RenderDeviceBlock(block, Block); all.AddRange(block); return block.Max(Math.Abs);
                }
                for (int i = 0; i < 24; ++i)
                { Tick(); if (mode == LookaheadMode.Auto && i == 0) Thread.Sleep(25); else if (mode == LookaheadMode.Auto && i % 4 == 0) Thread.Sleep(4); }
                var before = e.Diagnostics.ReadLookaheadStatistics();
                source.DisconnectOutput(); bool silent = Tick() == 0;
                bool undone = e.History.Undo(); bool restored = Tick() > 0.01f;
                source.SetVolume(0.25f); Tick();
                var next = e.Tracks.AddAudio(); next.SetPan(-1); next.SetVolume(0.5f);
                source.RouteOutputTo(next); bool reconnected = Tick() > 0.001f;
                source.SetArmed(true); Tick();
                var after = e.Diagnostics.ReadLookaheadStatistics();
                return (all.ToArray(), silent && undone && restored && reconnected
                    && (mode == LookaheadMode.Off || after.Invalidations > before.Invalidations), before.CacheHits, after);
            }
            var offEdits = Edits(LookaheadMode.Off); var autoEdits = Edits(LookaheadMode.Auto);
            double editDiff = offEdits.Audio.Zip(autoEdits.Audio, (a, b) => Math.Abs((double)a - b)).Max();
            yield return (offEdits.Changes && autoEdits.Changes && autoEdits.Hits > 0 && editDiff == 0,
                $"custom main hybrid route disconnect/undo/reconnect, live fader and arming match realtime rendering (hits={autoEdits.Hits}, misses={autoEdits.After.CacheMisses}, drops={autoEdits.After.DropTicks}, diff={editDiff:G3})");
            // A cached rack child must stop supplying its old samples as soon as it is edited.
            using var rackEngine = new Nota.Engine.Engine();
            rackEngine.Diagnostics.RenderThreads = 4;
            rackEngine.Diagnostics.Lookahead = LookaheadMode.Auto;
            var rackTarget = rackEngine.Tracks.AddAudio(); var rackSource = rackEngine.Tracks.AddAudio();
            rackEngine.Transport.SetMetronome(false); rackTarget.SetPan(-1); rackSource.SetPan(-1);
            rackSource.Clips.AddAudio(path, 0); rackSource.RouteOutputTo(rackTarget);
            int rackIdx = rackSource.Devices.AddAudioEffectIndex(5);
            var rack = rackSource.Devices.EffectRackAt(rackIdx);
            while (rack.ChainCount > 0) rack.RemoveChain(0);
            int chain = rack.AddChain(-1);
            int utility = rack.AddAudioEffect(chain, 4);
            rack.DryWet = 1;
            rackEngine.RenderOffline(new float[Block * 2], Block, Rate); rackEngine.Transport.Play();
            var rackBlock = new float[Block * 2];
            for (int i = 0; i < 24; ++i)
            {
                rackEngine.Diagnostics.RenderDeviceBlock(rackBlock, Block);
                if (i == 0) Thread.Sleep(25); else if (i % 4 == 0) Thread.Sleep(4);
            }
            var rackBefore = rackEngine.Diagnostics.ReadLookaheadStatistics();
            rack.SetChainDeviceParameter(chain, utility, 6, 1); // Utility mute
            rackEngine.Diagnostics.RenderDeviceBlock(rackBlock, Block);
            double dryTail = 0, mutedTail = 0;
            for (int i = Block / 2; i < Block; ++i)
            {
                double dry = 0.08 * Math.Sin(2 * Math.PI * 337 * (24 * Block + i) / Rate);
                dryTail += dry * dry; mutedTail += rackBlock[i * 2] * rackBlock[i * 2];
            }
            bool immediateChange = mutedTail < dryTail * 0.8;
            // Allow the documented gain smoother to settle, but never consume stale lookahead.
            for (int i = 0; i < 32; ++i)
            { Thread.Sleep(4); rackEngine.Diagnostics.RenderDeviceBlock(rackBlock, Block); }
            var rackAfter = rackEngine.Diagnostics.ReadLookaheadStatistics();
            bool silentChild = rackBlock.Max(Math.Abs) < 1e-6;
            rack.SetChainDeviceBypassed(chain, utility, true);
            rackEngine.Diagnostics.RenderDeviceBlock(rackBlock, Block);
            bool bypassAudible = rackBlock.Max(Math.Abs) > 0.01f
                && rackEngine.Diagnostics.ReadLookaheadStatistics().Invalidations > rackAfter.Invalidations;
            yield return (rackBefore.CacheHits > 0 && rackAfter.Invalidations > rackBefore.Invalidations
                && immediateChange && silentChild && bypassAudible,
                $"custom main hybrid nested rack parameter/bypass edits invalidate cached audio (hits={rackBefore.CacheHits}, invalidations={rackAfter.Invalidations - rackBefore.Invalidations}, peak={rackBlock.Max(Math.Abs):G3})");
        }
        finally { File.Delete(path); }
    }

    private static (float[] Audio, LookaheadStatistics Stats) ShiftedRepeat(LookaheadMode mode, double offsetMs)
    {
        using var e = new Nota.Engine.Engine();
        e.Diagnostics.RenderThreads = 4;
        e.Diagnostics.Lookahead = mode;
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        var receiver = e.Tracks.AddAudio();
        var track = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
        track.RouteOutputTo(receiver);
        track.SetMidiOffsetMs(offsetMs);
        int clip = track.Clips.AddMidi(0, 0.5);
        track.Clips.SetNotes(clip, [new MidiNote(60, 0.1, 0.15, 0.8f)]);
        if (!track.Clips.SetArrangementLoop(clip, 0, 0.5, 0, 4, checkpoint: true))
            throw new InvalidOperationException("Could not set up the shifted MIDI repeat.");

        const int blocks = 384;
        var output = new float[blocks * Block * 2];
        var buffer = new float[Block * 2];
        e.RenderOffline(buffer, Block, Rate);
        e.Transport.Seek(0);
        e.Transport.Play();
        for (int i = 0; i < blocks; ++i)
        {
            e.Diagnostics.RenderDeviceBlock(buffer, Block);
            buffer.CopyTo(output, i * buffer.Length);
            if (mode == LookaheadMode.Auto && i == 0) Thread.Sleep(25);
            else if (mode == LookaheadMode.Auto && i % 6 == 0) Thread.Sleep(4);
        }
        return (output, e.Diagnostics.ReadLookaheadStatistics());
    }

}
