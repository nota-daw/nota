// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.OnScreenController;

/// <summary>The parts of the on-screen controller, as they stand from left to right.</summary>
public enum ControllerPart { Keys, Transport, Display, Knobs, Perform, Pads }

/// <summary>A tab. <see cref="Main"/> brings back the parts shown when no tab is picked.</summary>
public enum ControllerTab { Main, Keys, Transport, Display, Knobs, Perform, Pads }

/// <summary>What stands beside the glass in the display's section.</summary>
public enum DisplaySide { None, Steppers, Transport, LoopAndMetronome }

public readonly record struct LayoutRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

/// <summary>Which controls the strip above the keys has room for. What it has not is in Perform.</summary>
public readonly record struct KeyboardStripFit(bool Wheels, bool Velocity, bool Sustain, bool Letters)
{
    public bool Complete => Wheels && Velocity && Sustain && Letters;
}

/// <summary>The inside of the display's section. The glass keeps the picture's 128 : 48 with an
/// equal bezel; the buttons around it take all the room it leaves.</summary>
/// <param name="Glass">The glass, bezel included.</param>
/// <param name="Above">The buttons over the glass; empty when there are none.</param>
/// <param name="AboveRows">1: track and device in one row. 2 or 3: one under the other, then pages.
/// Beside a side of transport keys, 2 is track and device in one row, then pages.</param>
/// <param name="Beside">The buttons at the glass's right; empty when there are none.</param>
public readonly record struct DisplayPlan(LayoutRect Glass, LayoutRect Above, int AboveRows, LayoutRect Beside, DisplaySide Side, bool Pages);

/// <summary>Where everything on the on-screen controller goes for a size and a picked tab
/// (specs/151 R9, from the agreed mockup). Parts leave the surface by importance (pads first, then
/// transport, knobs and the display) and what has left has a tab.</summary>
public sealed class ControllerLayout
{
    public const double MinWidth = 340, MinHeight = 190;
    public const double Bezel = 6, Gap = 6, HeaderHeight = 33, TabRowHeight = 28;
    private const double SideInset = 12, BodyTop = 6, BodyInsets = 18, TabsInHeaderFrom = 760;
    private const double DeckMin = 160, KeysMin = 104, RowMin = 130, TwoRowsFrom = 300, WheelsWidth = 76;
    // Inside a section: its padding, the gap between the glass and its buttons, and a button row.
    private const double PadSide = 6, PadTop = 5, PadHeight = 11, GlassGap = 5, ButtonRow = 24;

    public required double Width { get; init; }
    public required double Height { get; init; }

    /// <summary>The device parts are over the keys, not instead of them.</summary>
    public required bool Stacked { get; init; }

    /// <summary>In order; empty when everything is on the surface.</summary>
    public required IReadOnlyList<ControllerTab> Tabs { get; init; }

    /// <summary>What <see cref="ControllerTab.Main"/> shows, for its name: itself when the display and
    /// the knobs are both there, else the one part.</summary>
    public required ControllerTab MainTab { get; init; }

    /// <summary>The tab in force: the picked one if it is offered, else the first; null without tabs.</summary>
    public required ControllerTab? ActiveTab { get; init; }

    /// <summary>The tabs have a row of their own under the header.</summary>
    public required bool TabRow { get; init; }

    public required IReadOnlyDictionary<ControllerPart, LayoutRect> Parts { get; init; }

    /// <summary>The wheels beside the keys; null when they are in Perform or the keys are away.</summary>
    public required LayoutRect? Wheels { get; init; }

    public required KeyboardStripFit Strip { get; init; }
    public required DisplayPlan? Display { get; init; }

    public bool Shows(ControllerPart part) => Parts.ContainsKey(part);

    /// <summary>The header names the track when the display, which has the steppers, is away.</summary>
    public bool TrackInHeader => !Shows(ControllerPart.Display);

    /// <summary>The header has stop, play and record when nothing on the surface does.</summary>
    public bool TransportInHeader => !Shows(ControllerPart.Transport) && Display?.Side != DisplaySide.Transport;

    /// <param name="hasPages">The shown track has a device, so there are pages to step.</param>
    /// <param name="performAndPads">False while those two parts are not built.</param>
    public static ControllerLayout Plan(double width, double height, ControllerTab? picked, bool hasPages, bool performAndPads = true)
    {
        width = Math.Max(width, MinWidth);
        height = Math.Max(height, MinHeight);
        var layout = new Planner(width, height, picked, hasPages, performAndPads, tabRow: false).Plan();
        return layout.Tabs.Count > 0 && width < TabsInHeaderFrom
            ? new Planner(width, height, picked, hasPages, performAndPads, tabRow: true).Plan()
            : layout;
    }

    // The glass for a width, and back. The bezel is the same on all four sides.
    private static double GlassHeight(double width) => (width - 2 * Bezel) * 48 / 128 + 2 * Bezel;
    private static double GlassWidth(double height) => (height - 2 * Bezel) * 128 / 48 + 2 * Bezel;

    private sealed class Planner(double width, double height, ControllerTab? picked, bool hasPages, bool performAndPads, bool tabRow)
    {
        private readonly double _inner = width - 2 * SideInset;
        private readonly double _innerHeight = height - HeaderHeight - (tabRow ? TabRowHeight : 0) - BodyInsets;
        private readonly double _top = HeaderHeight + (tabRow ? TabRowHeight : 0) + BodyTop;
        private double _displayMin;

        public ControllerLayout Plan()
        {
            bool stacked = _innerHeight >= DeckMin + KeysMin + Gap;
            double deck = stacked ? DeckOverKeys() : _innerHeight;
            // With the height given, a narrow display would leave its buttons absurdly tall: it asks for more width.
            _displayMin = stacked ? 230 : Math.Min(_inner, Math.Max(230, GlassWidth(_innerHeight - PadHeight - GlassGap - 73) + 2 * PadSide));
            double keys = stacked ? _innerHeight - deck - Gap : _innerHeight;
            var strip = new KeyboardStripFit(Wheels: _inner >= 620 && keys >= 100, Velocity: _inner >= 560, Sustain: _inner >= 400, Letters: _inner >= 690);

            var parts = Offered(strip);
            int rowsMax = deck >= TwoRowsFrom ? 2 : 1;
            var rows = Pack(parts, null, rowsMax);
            var away = parts.Where(p => !rows.Any(r => r.Contains(p))).ToList();
            var tabs = TabsFor(stacked, away);
            var main = parts.Except(away).ToList();
            var mainTab = main.Contains(ControllerPart.Knobs) ? ControllerTab.Main : TabOf(main[0]);
            ControllerTab? active = tabs.Count == 0 ? null : picked is { } p && tabs.Contains(p) ? p : tabs[0];
            if (active == ControllerTab.Keys) rows = [];
            else if (away.FindIndex(a => TabOf(a) == active) is >= 0 and var i) rows = Pack(parts, away[i], rowsMax);

            if (stacked) deck = Trimmed(deck, rows);
            var placed = new Dictionary<ControllerPart, LayoutRect>();
            Place(rows, deck, placed);
            LayoutRect? wheels = null;
            if (stacked) wheels = PlaceKeys(_top + deck + Gap, _innerHeight - deck - Gap, strip.Wheels, placed);
            else if (active == ControllerTab.Keys) wheels = PlaceKeys(_top, _innerHeight, strip.Wheels, placed);
            return new()
            {
                Width = width, Height = height, Stacked = stacked, Tabs = tabs, MainTab = mainTab, ActiveTab = active, TabRow = tabRow,
                Parts = placed, Wheels = wheels, Strip = strip,
                Display = placed.TryGetValue(ControllerPart.Display, out var d) ? PlanDisplay(d, placed) : null,
            };
        }

        private double DeckOverKeys()
        {
            double share = Math.Round((_innerHeight - Gap) * 0.57, MidpointRounding.AwayFromZero);
            return Math.Min(Math.Clamp(share, DeckMin, width < 700 ? 430 : 330), _innerHeight - Gap - KeysMin);
        }

        // By importance.
        private List<ControllerPart> Offered(KeyboardStripFit strip)
        {
            List<ControllerPart> parts = [ControllerPart.Display, ControllerPart.Knobs, ControllerPart.Transport];
            if (!performAndPads) return parts;
            if (!strip.Complete) parts.Add(ControllerPart.Perform);
            parts.Add(ControllerPart.Pads);
            return parts;
        }

        private static List<ControllerTab> TabsFor(bool stacked, List<ControllerPart> away)
        {
            var tabs = new List<ControllerTab>();
            if (!stacked) tabs.Add(ControllerTab.Keys);
            if (!stacked || away.Count > 0) tabs.Add(ControllerTab.Main);
            tabs.AddRange(away.Select(TabOf));
            return tabs;
        }

        // One row over the keys is no taller than the display's buttons need; the keys take the rest.
        private double Trimmed(double deck, List<List<ControllerPart>> rows)
        {
            if (rows.Count != 1 || !rows[0].Contains(ControllerPart.Display)) return deck;
            return Math.Max(DeckMin, Math.Min(deck, Math.Floor(TallestDisplay(RoomForDisplay(rows[0]), ButtonRows(rows)))));
        }

        private LayoutRect? PlaceKeys(double y, double h, bool wheels, Dictionary<ControllerPart, LayoutRect> placed)
        {
            wheels &= performAndPads;   // the wheels come with those parts
            double left = wheels ? WheelsWidth + Gap : 0;
            placed[ControllerPart.Keys] = new(SideInset + left, y, _inner - left, h);
            return wheels ? new(SideInset, y, WheelsWidth, h) : null;
        }

        private static ControllerTab TabOf(ControllerPart part) => Enum.Parse<ControllerTab>(part.ToString());

        private double Least(ControllerPart part) => part switch
        {
            ControllerPart.Display => _displayMin,
            ControllerPart.Knobs => 280,
            ControllerPart.Transport => 196,
            ControllerPart.Perform => 300,
            _ => 200,
        };

        // What fits, the most important first. A picked part comes before all, then whatever still
        // fits; otherwise nothing stays after a more important part has left.
        private List<List<ControllerPart>> Pack(List<ControllerPart> parts, ControllerPart? first, int rowsMax)
        {
            List<List<ControllerPart>> rows = [[]];
            List<double> used = [0];
            foreach (var part in first is { } f ? parts.Where(p => p != f).Prepend(f) : parts)
            {
                // Perform never rides along: it only repeats what the strip has lost.
                if (part == ControllerPart.Perform && first != part) continue;
                double least = Least(part);
                int r = Enumerable.Range(0, rows.Count).FirstOrDefault(i => used[i] + least + (rows[i].Count > 0 ? Gap : 0) <= _inner, -1);
                if (r < 0 && rows.Count < rowsMax && rows[0].Count > 0)
                {
                    rows.Add([]);
                    used.Add(0);
                    r = rows.Count - 1;
                }
                if (r < 0 && rows[0].Count == 0) r = 0;
                if (r < 0 && first is null) break;
                if (r < 0) continue;
                used[r] += least + (rows[r].Count > 0 ? Gap : 0);
                rows[r].Add(part);
            }
            foreach (var row in rows) row.Sort();
            return rows;
        }

        private static int ButtonRows(List<List<ControllerPart>> rows) => rows.Any(r => r.Contains(ControllerPart.Knobs)) ? 2 : 3;

        private double RoomForDisplay(List<ControllerPart> row) =>
            _inner - row.Where(p => p != ControllerPart.Display).Sum(p => Least(p) + Gap);

        // The tallest section of this width whose rows of buttons still look like buttons.
        private static double TallestDisplay(double width, int buttonRows) =>
            PadHeight + GlassGap + GlassHeight(width - 2 * PadSide) + buttonRows * 34 + (buttonRows - 1) * GlassGap;

        private void Place(List<List<ControllerPart>> rows, double deck, Dictionary<ControllerPart, LayoutRect> placed)
        {
            if (rows.Count == 0) return;
            var heights = rows.Select(_ => (deck - Gap * (rows.Count - 1)) / rows.Count).ToArray();
            int displayRow = rows.FindIndex(r => r.Contains(ControllerPart.Display));
            double displayWidth = 0;
            if (displayRow >= 0)
            {
                bool alone = rows[displayRow].Count == 1;
                double room = RoomForDisplay(rows[displayRow]);
                if (rows.Count > 1)
                {
                    double wanted = alone
                        ? PadHeight + GlassGap + ButtonRow + GlassHeight(_inner - 2 * PadSide)
                        : Math.Min(heights[displayRow], TallestDisplay(room, ButtonRows(rows)));
                    heights[displayRow] = Math.Min(wanted, deck - Gap - RowMin);
                    heights[1 - displayRow] = deck - Gap - heights[displayRow];
                }
                double natural = GlassWidth(heights[displayRow] - PadHeight - GlassGap - ButtonRow) + 2 * PadSide;
                displayWidth = alone ? _inner : Math.Min(room, natural);
            }

            double y = _top;
            for (int r = 0; r < rows.Count; r++)
            {
                double x = SideInset;
                var others = rows[r].Where(p => p != ControllerPart.Display).ToArray();
                double spare = _inner - Gap * (rows[r].Count - 1) - (r == displayRow ? displayWidth : 0) - others.Sum(Least);
                foreach (var part in rows[r])
                {
                    double w = part == ControllerPart.Display ? displayWidth : Least(part) + spare * Share(part) / others.Sum(Share);
                    placed[part] = new(x, y, w, heights[r]);
                    x += w + Gap;
                }
                y += heights[r] + Gap;
            }
        }

        // How spare width in a row is shared out.
        private static double Share(ControllerPart part) => part switch
        {
            ControllerPart.Knobs => 1.5,
            ControllerPart.Transport => 0.55,
            ControllerPart.Pads => 0.6,
            _ => 1,
        };

        private DisplayPlan PlanDisplay(LayoutRect section, Dictionary<ControllerPart, LayoutRect> placed)
        {
            double x = section.X + PadSide, y = section.Y + PadTop, w = section.Width - 2 * PadSide, h = section.Height - PadHeight;
            bool pages = hasPages && !placed.ContainsKey(ControllerPart.Knobs);   // the knobs have them otherwise

            // Buttons over a glass as wide as the section.
            double above = h - GlassGap - GlassHeight(w);
            if (above >= ButtonRow - 0.5)
            {
                int rows = above >= 82 && pages ? 3 : above >= 53 ? 2 : 1;
                return new(new(x, y + above + GlassGap, w, GlassHeight(w)), new(x, y, w, above), rows, default, DisplaySide.None, pages && rows == 3);
            }

            // Buttons beside a glass as tall as the section.
            double glass = GlassWidth(h);
            if (w - glass - GlassGap >= 110)
                return new(new(x, y, glass, h), default, 0, new(x + glass + GlassGap, y, w - glass - GlassGap, h), DisplaySide.Steppers, pages);

            // Neither fits: steppers over the glass and transport keys beside it.
            glass = Math.Min(GlassWidth(h - ButtonRow - GlassGap), w - 115);
            double tall = GlassHeight(glass);
            above = h - GlassGap - tall;
            bool transport = !placed.ContainsKey(ControllerPart.Transport);
            bool two = transport && pages && above >= 53;
            return new(new(x, y + above + GlassGap, glass, tall), new(x, y, w, above), two ? 2 : 1,
                new(x + glass + GlassGap, y + above + GlassGap, w - glass - GlassGap, tall),
                transport ? DisplaySide.Transport : DisplaySide.LoopAndMetronome, two);
        }
    }
}
