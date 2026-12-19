// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

internal static class TransportPlaybackChecks
{
    internal static void LaunchAnchor(Nota.Engine.Engine engine, float[] buf, int frames, Action<bool, string> check)
    {
        // --- Stop rewinds to the launch anchor (classic transport behaviour) ---
        // Seek sets the insert marker; Play launches from it; Stop returns the playhead there
        // (not where it happened to halt), so the next Play resumes from the marked spot.
        engine.Transport.Stop();
        engine.RenderOffline(buf, frames, sampleRate: null);                 // apply the stop
        engine.Transport.Seek(8.0);                        // insert marker at beat 8 (bar 3)
        engine.RenderOffline(buf, frames, sampleRate: null);
        check(Math.Abs(engine.Transport.PositionBeats - 8.0) < 0.05, $"seek parks the playhead at the anchor (beats={engine.Transport.PositionBeats:F3})");
        engine.Transport.Play();
        engine.RenderOffline(buf, frames, sampleRate: null);                 // advance past the anchor
        check(engine.Transport.PositionBeats > 8.0, $"playback advances from the anchor (beats={engine.Transport.PositionBeats:F3})");
        engine.Transport.Stop();
        engine.RenderOffline(buf, frames, sampleRate: null);                 // apply the stop
        check(Math.Abs(engine.Transport.PositionBeats - 8.0) < 0.05, $"stop rewinds to the launch anchor (beats={engine.Transport.PositionBeats:F3})");
        check(!engine.Transport.IsPlaying, "transport reports stopped after rewind");
    }
}
