// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MainRoutingHybridTests
{
    private const int Rate = 48000, Block = 128;
    public static IEnumerable<(bool, string)> Run()
    {
        foreach (double offsetMs in new[] { 500.0, -500.0 })
        {
            var direct = ShiftedRepeat(HybridBufferMode.Off, offsetMs);
            var hybrid = ShiftedRepeat(HybridBufferMode.Auto, offsetMs);
            double difference = direct.Audio.Zip(hybrid.Audio, (a, b) => Math.Abs((double)a - b)).Max();
            yield return (direct.Audio.Max(Math.Abs) > 0.001f && hybrid.Hits > 0 && difference < 1e-5,
                $"hybrid repeat with {offsetMs} ms offset matches realtime playback (hits={hybrid.Hits}, diff={difference:G3})");
        }

        string path = Path.Combine(Path.GetTempPath(), "nota-main-hybrid-" + Guid.NewGuid().ToString("N") + ".wav");
        WavWriter.WriteStereo(path, 2, Rate, i => (0.08 * Math.Sin(2 * Math.PI * 337 * i / Rate), 0));
        try
        {
            (float[] Audio, NotaHybridBufferStats Stats, bool Live) Mix(HybridBufferMode mode)
            {
                using var e = new NotaEngine { RenderThreads = 4, HybridBuffering = mode };
                e.SetBpm(120); e.SetMetronome(false);
                int receiver = e.AddAudioTrack(), audio = e.AddAudioTrack(), instrument = e.AddVoltSynthTrack(), live = e.AddInstrumentTrack();
                foreach (int t in new[] { receiver, audio, instrument, live }) e.SetTrackPan(t, -1);
                int own = e.AddAudioClip(receiver, path, 0); e.AddAudioClip(audio, path, 0); e.SetTrackVolume(audio, 0.3f);
                int gain = e.AddBuiltinDevice(receiver, 4); e.DeviceSetParam(receiver, gain, 0, -6);
                e.AddBuiltinDevice(instrument, 0); e.SetTrackVolume(instrument, 0.05f);
                int clip = e.AddMidiClip(instrument, 0, 4); e.SetClipNotes(instrument, clip, [new NotaNote(48, 0, 4, 0.8f)]);
                foreach (int t in new[] { audio, instrument, live }) e.SetTrackMainOutput(t, receiver);
                e.SetTrackArmed(live, true); e.RenderOffline(new float[Block * 2], Block, Rate); e.Seek(0); e.Play();
                // Read past the 8192-frame ring wrap while the worker keeps appending.
                const int blockCount = 96;
                var all = new float[blockCount * Block * 2]; var block = new float[Block * 2];
                for (int i = 0; i < blockCount; ++i)
                {
                    e.RenderDeviceBlock(block, Block); block.CopyTo(all, i * block.Length);
                    if (mode == HybridBufferMode.Auto && i == 0) Thread.Sleep(25);
                    else if (mode == HybridBufferMode.Auto && i % 6 == 0) Thread.Sleep(4);
                }
                var stats = e.GetHybridStats();
                e.SetTrackMute(audio, true); e.SetTrackMute(instrument, true); e.SetClipActive(receiver, own, false);
                e.RenderDeviceBlock(block, Block); float quiet = block.Max(Math.Abs);
                e.TrackNoteOn(live, 72, 0.95f); e.RenderDeviceBlock(block, Block); float immediate = block.Max(Math.Abs);
                e.TrackNoteOff(live, 72);
                return (all, stats, quiet < 1e-6 && immediate > 0.001f);
            }
            var off = Mix(HybridBufferMode.Off); var auto = Mix(HybridBufferMode.Auto);
            double difference = off.Audio.Zip(auto.Audio, (a, b) => Math.Abs((double)a - b)).Max();
            yield return (difference == 0 && auto.Audio.Max(Math.Abs) > 0.01 && auto.Stats.CacheHits > 128
                && auto.Stats.AnticipativeTracks == 2 && auto.Stats.LiveTracks == 2 && auto.Live,
                $"custom main hybrid: audio/instrument sources use lookahead across a cache ring wrap, receiving/live tracks stay realtime, audio is exact and live notes respond immediately (hits={auto.Stats.CacheHits}, ant={auto.Stats.AnticipativeTracks}, live={auto.Stats.LiveTracks}, diff={difference:G3})");

            (float[] Audio, bool Changes, long Hits) Edits(HybridBufferMode mode)
            {
                using var e = new NotaEngine { RenderThreads = 4, HybridBuffering = mode };
                e.SetBpm(120); e.SetMetronome(false);
                int receiver = e.AddAudioTrack(), source = e.AddAudioTrack();
                e.SetTrackPan(receiver, -1); e.SetTrackPan(source, -1); e.AddAudioClip(source, path, 0);
                e.SetTrackMainOutput(source, receiver); e.RenderOffline(new float[Block * 2], Block, Rate); e.Play();
                var all = new List<float>(); var block = new float[Block * 2];
                float Tick()
                {
                    // This is a device callback cadence, not an offline cache-starvation test.
                    if (mode == HybridBufferMode.Auto) Thread.Sleep(4);
                    e.RenderDeviceBlock(block, Block); all.AddRange(block); return block.Max(Math.Abs);
                }
                for (int i = 0; i < 24; ++i)
                { Tick(); if (mode == HybridBufferMode.Auto && i == 0) Thread.Sleep(25); else if (mode == HybridBufferMode.Auto && i % 4 == 0) Thread.Sleep(4); }
                var before = e.GetHybridStats();
                e.SetTrackMainOutput(source, -1); bool silent = Tick() == 0;
                bool undone = e.Undo(); bool restored = Tick() > 0.01f;
                e.SetTrackVolume(source, 0.25f); Tick();
                int next = e.AddAudioTrack(); e.SetTrackPan(next, -1); e.SetTrackVolume(next, 0.5f);
                e.SetTrackMainOutput(source, next); bool reconnected = Tick() > 0.001f;
                e.SetTrackArmed(source, true); Tick();
                var after = e.GetHybridStats();
                return (all.ToArray(), silent && undone && restored && reconnected
                    && (mode == HybridBufferMode.Off || after.Invalidations > before.Invalidations), before.CacheHits);
            }
            var offEdits = Edits(HybridBufferMode.Off); var autoEdits = Edits(HybridBufferMode.Auto);
            double editDiff = offEdits.Audio.Zip(autoEdits.Audio, (a, b) => Math.Abs((double)a - b)).Max();
            yield return (offEdits.Changes && autoEdits.Changes && autoEdits.Hits > 0 && editDiff == 0,
                $"custom main hybrid route disconnect/undo/reconnect, live fader and arming match realtime rendering (hits={autoEdits.Hits}, diff={editDiff:G3})");
            // A cached rack child must stop supplying its old samples as soon as it is edited.
            using var rackEngine = new NotaEngine { RenderThreads = 4, HybridBuffering = HybridBufferMode.Auto };
            int rackTarget = rackEngine.AddAudioTrack(), rackSource = rackEngine.AddAudioTrack();
            rackEngine.SetMetronome(false); rackEngine.SetTrackPan(rackTarget, -1); rackEngine.SetTrackPan(rackSource, -1);
            rackEngine.AddAudioClip(rackSource, path, 0); rackEngine.SetTrackMainOutput(rackSource, rackTarget);
            int rack = rackEngine.AddBuiltinDevice(rackSource, 5);
            while (rackEngine.RackDevChainCount(rackSource, rack) > 0) rackEngine.RackDevRemoveChain(rackSource, rack, 0);
            int chain = rackEngine.RackDevAddChain(rackSource, rack, -1);
            int utility = rackEngine.RackDevAddChainDevice(rackSource, rack, chain, 4);
            rackEngine.RackDevSetDryWet(rackSource, rack, 1);
            rackEngine.RenderOffline(new float[Block * 2], Block, Rate); rackEngine.Play();
            var rackBlock = new float[Block * 2];
            for (int i = 0; i < 24; ++i)
            {
                rackEngine.RenderDeviceBlock(rackBlock, Block);
                if (i == 0) Thread.Sleep(25); else if (i % 4 == 0) Thread.Sleep(4);
            }
            var rackBefore = rackEngine.GetHybridStats();
            rackEngine.RackDevChainDeviceParamSet(rackSource, rack, chain, utility, 6, 1); // Utility mute
            rackEngine.RenderDeviceBlock(rackBlock, Block);
            double dryTail = 0, mutedTail = 0;
            for (int i = Block / 2; i < Block; ++i)
            {
                double dry = 0.08 * Math.Sin(2 * Math.PI * 337 * (24 * Block + i) / Rate);
                dryTail += dry * dry; mutedTail += rackBlock[i * 2] * rackBlock[i * 2];
            }
            bool immediateChange = mutedTail < dryTail * 0.8;
            // Allow the documented gain smoother to settle, but never consume stale lookahead.
            for (int i = 0; i < 32; ++i)
            { Thread.Sleep(4); rackEngine.RenderDeviceBlock(rackBlock, Block); }
            var rackAfter = rackEngine.GetHybridStats();
            bool silentChild = rackBlock.Max(Math.Abs) < 1e-6;
            rackEngine.RackDevSetChainDeviceBypassed(rackSource, rack, chain, utility, true);
            rackEngine.RenderDeviceBlock(rackBlock, Block);
            bool bypassAudible = rackBlock.Max(Math.Abs) > 0.01f
                && rackEngine.GetHybridStats().Invalidations > rackAfter.Invalidations;
            yield return (rackBefore.CacheHits > 0 && rackAfter.Invalidations > rackBefore.Invalidations
                && immediateChange && silentChild && bypassAudible,
                $"custom main hybrid nested rack parameter/bypass edits invalidate cached audio (hits={rackBefore.CacheHits}, invalidations={rackAfter.Invalidations - rackBefore.Invalidations}, peak={rackBlock.Max(Math.Abs):G3})");
        }
        finally { File.Delete(path); }
    }

    private static (float[] Audio, long Hits) ShiftedRepeat(HybridBufferMode mode, double offsetMs)
    {
        using var e = new NotaEngine { RenderThreads = 4, HybridBuffering = mode };
        e.SetBpm(120);
        e.SetMetronome(false);
        int receiver = e.AddAudioTrack();
        int track = e.AddVoltSynthTrack();
        e.SetTrackMainOutput(track, receiver);
        e.SetTrackMidiOffsetMs(track, offsetMs);
        int clip = e.AddMidiClip(track, 0, 0.5);
        e.SetClipNotes(track, clip, [new NotaNote(60, 0.1, 0.15, 0.8f)]);
        if (!e.SetArrangementClipLoop(track, clip, 0, 0.5, 0, 4, checkpoint: true))
            throw new InvalidOperationException("Could not set up the shifted MIDI repeat.");

        const int blocks = 384;
        var output = new float[blocks * Block * 2];
        var buffer = new float[Block * 2];
        e.RenderOffline(buffer, Block, Rate);
        e.Seek(0);
        e.Play();
        for (int i = 0; i < blocks; ++i)
        {
            e.RenderDeviceBlock(buffer, Block);
            buffer.CopyTo(output, i * buffer.Length);
            if (mode == HybridBufferMode.Auto && i == 0) Thread.Sleep(25);
            else if (mode == HybridBufferMode.Auto && i % 6 == 0) Thread.Sleep(4);
        }
        return (output, e.GetHybridStats().CacheHits);
    }

}
