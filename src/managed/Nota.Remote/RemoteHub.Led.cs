// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Macros screen's LED display (specs/114, contracts/remote-led.md). On each UI tick the hub
// has its DisplaySession render one frame per device page some phone shows — never one for a page
// nobody watches — and sends it, RLE4 in base64, to each phone on that page whose last frame
// differs. Two phones on one page get the same bytes and sequence number.

using Nota.Application.Controllers;
using Nota.Application.Displays;

namespace Nota.Remote;

public sealed partial class RemoteHub
{
    private readonly DisplaySession _displays;

    /// <summary>Send <paramref name="c"/> its Macros page's frame when it changed.</summary>
    private void PushLed(IRemoteHost host, RemoteClient c)
    {
        // Only phones that know the display get frames (an older client would drop them).
        if (c.Screen != "Macros" || !c.PagedMacros) { c.SentLed = null; c.SentLedKey = null; return; }
        var devs = MacroDevicesFor(host, c.TrackId);
        string key;
        string json;
        if (devs.Count == 0)
        {
            key = "none|" + c.TrackId;
            if (c.SentLedKey == key) return;
            var frame = new LedFrame();
            DisplayRenderer.Message(frame, "NO DEVICES");
            json = LedJson(c.TrackId, 0, 0, 0, Convert.ToBase64String(frame.Rle4()));
            c.Send(json);
            c.SentLedKey = key;
            c.SentLed = null;
            return;
        }
        // A phone that hasn't drained what it was sent gets no new frame: frames are the bulk of
        // the traffic, and queued old ones would hold back the knob values and page changes
        // behind them. The next tick sends the newest frame once the queue is clear.
        if (c.Backlog > 1) return;
        int di = Math.Clamp(c.MacroDevice, 0, devs.Count - 1);
        var dev = devs[di];
        int pg = Math.Clamp(c.MacroPage, 0, dev.Pages.Count - 1);
        key = DisplaySession.Key(dev, pg);
        var lp = _displays.Render(dev, pg);
        if (lp.Bytes is null) return;
        if (c.SentLedKey == key && ReferenceEquals(c.SentLed, lp.Bytes)) return;
        c.Send(LedJson(c.TrackId, di, pg, lp.Seq, lp.Base64!));
        c.SentLed = lp.Bytes;
        c.SentLedKey = key;
    }

    private static string LedJson(int trackId, int di, int pg, int seq, string b64) => Json(w =>
    {
        w.WriteString("t", "led");
        w.WriteNumber("id", trackId);
        w.WriteNumber("di", di);
        w.WriteNumber("pg", pg);
        w.WriteNumber("w", LedFrame.W);
        w.WriteNumber("h", LedFrame.H);
        w.WriteNumber("bpp", 4);
        w.WriteString("enc", "rle4");
        w.WriteNumber("seq", seq);
        w.WriteString("f", b64);
    });

    /// <summary>The frame a phone on <paramref name="trackId"/>'s device <paramref name="di"/>, page
    /// <paramref name="pg"/> would get now (tests, MCP later); null when there is no such page.</summary>
    public LedFrame? RenderDisplay(int trackId, int di, int pg)
    {
        if (Host is not { } host) return null;
        var devs = MacroDevicesFor(host, trackId);
        if (di < 0 || di >= devs.Count || pg < 0 || pg >= devs[di].Pages.Count) return null;
        _tick++;
        _displays.NextTick();
        return _displays.Render(devs[di], pg).Bytes is { } b ? LedFrame.FromRle4(b) : null;
    }
}
