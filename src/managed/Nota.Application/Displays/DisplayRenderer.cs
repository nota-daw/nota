// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One frame of a device page's LED display (specs/114, FR-011): the page's picture under a
// header row — "DEVICE PAGE" on the left, the page's short readout on the right — or, while a
// knob turns, an inverted bar with the knob's name and value. A picture that throws (a device
// removed mid-frame) leaves the bars instead of a broken frame.

using Nota.Application.Controllers;

namespace Nota.Application.Displays;

public static class DisplayRenderer
{
    public const int HeaderRows = 8;

    /// <summary>Draw <paramref name="c"/>'s page into <paramref name="f"/>; <paramref name="overlay"/>
    /// (e.g. "CUTOFF 1.20 KHZ") replaces the header while a knob turns.</summary>
    public static void Render(DisplayContext c, LedFrame f, string? overlay)
    {
        f.Clear();
        var page = DeviceDisplays.Find(c.TypeKey, c.Page, c.PageName, c.Pad)
            ?? (EmptyRack(c) ? DeviceDisplays.PadPicture : null);
        string readout = "";
        try
        {
            if (page is not null) page.Draw(c, f); else DeviceDisplays.Bars(c, f);
            readout = page?.Readout?.Invoke(c) ?? "";
        }
        catch (Exception)
        {
            f.Clear();
            try { DeviceDisplays.Bars(c, f); } catch (Exception) { f.Clear(); }
        }
        bool titled = c.Title is { Length: > 0 };   // a track or a pad can be without a name
        Header(f, titled ? c.Title! : c.DeviceName, titled ? "" : c.PageName, readout, overlay);
        Strip(f, c.Values, c.Turning);
    }

    // A Drum Rack without pads keeps its Pad page, which says what to do.
    private static bool EmptyRack(DisplayContext c)
        => c is { Page: 0, PageName: Controllers.DeviceWalk.PadPage } && c.Address.Section == FocusSection.Instrument && c.Track.Devices.InstrumentKind == Controllers.DeviceWalk.DrumRackKind;

    /// <summary>Where each knob stands, one cell per knob, the turned one brighter; an empty knob has
    /// no cell (specs/163 FR-001).</summary>
    public static void Strip(LedFrame f, IReadOnlyList<double?> values, int turning)
    {
        const int rows = 2, width = 14;
        for (int y = LedFrame.Strip - 2; y < LedFrame.H; y++)
            for (int x = 0; x < LedFrame.W; x++) f.Put(x, y, 0);
        for (int k = 0; k < values.Count && k < LedFrame.W / 16; k++)
        {
            if (values[k] is not { } v) continue;
            int x = k * 16 + 1;
            f.Rect(x, LedFrame.Strip, width, rows, 2);
            f.Rect(x, LedFrame.Strip, 1 + Math.Round(Math.Clamp(v, 0, 1) * (width - 1)), rows, k == turning ? 15 : 8);
        }
    }

    /// <summary>A frame that only says <paramref name="message"/> ("NO DEVICES").</summary>
    public static void Message(LedFrame f, string message, string title = "")
    {
        f.Clear();
        if (title.Length > 0) Header(f, title, "", "", null);
        string m = LedFrame.Fit(message, LedFrame.W - 4);
        f.Text(m, (LedFrame.W - LedFrame.TextWidth(m)) / 2, (LedFrame.Top + LedFrame.Bottom) / 2 - 2, 10);
    }

    public static void Header(LedFrame f, string device, string page, string readout, string? overlay)
    {
        for (int i = 0; i < LedFrame.W * HeaderRows; i++) f.Dots[i] = 0;
        if (overlay is { Length: > 0 })
        {
            f.Rect(0, 0, LedFrame.W, 7, 13);
            f.Text(LedFrame.Fit(overlay, LedFrame.W - 4), 2, 1, 0, overwrite: true);
            return;
        }
        string right = LedFrame.Fit(readout, 48);
        int rw = LedFrame.TextWidth(right);
        string left = LedFrame.Fit(page.Length > 0 ? $"{device} {page}" : device, LedFrame.W - rw - (rw > 0 ? 6 : 0));
        f.Text(left, 0, 0, 15);
        if (rw > 0) f.Text(right, LedFrame.W - rw, 0, 8);
        f.HLine(0, LedFrame.W - 1, 6, 2, dotted: true);
    }

    /// <summary>The overlay text for a turned knob: its name and value, upper case.</summary>
    public static string Overlay(string name, string value) => $"{name} {value}".Trim();

    /// <summary>A short device name for the header: "Nota Volt" → "Volt".</summary>
    public static string ShortName(string name)
        => name.StartsWith("Nota ", StringComparison.OrdinalIgnoreCase) ? name[5..] : name;
}
