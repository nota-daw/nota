// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Nota.UI.Showcase;

/// <summary>A walk through every page for a check on a phone or an emulator, where no test can look inside.
/// Each line starts with TOUR. After SHOT the screen stays still for a picture, and after FINGER a script
/// drags at the point it names, in pixels of the screen.</summary>
public static class Tour
{
    private static readonly TimeSpan Still = TimeSpan.FromSeconds(3);

    /// <summary>How long a page waits for its picture when nobody says that it is taken.</summary>
    private static readonly TimeSpan Pose = TimeSpan.FromSeconds(6);

    /// <summary>Go through the pages of <paramref name="view"/>. <paramref name="turn"/> puts the phone on its side or upright.
    /// <paramref name="posed"/> ends when the picture with that name is taken; without it a page waits a set time.</summary>
    public static async Task Run(MainView view, Action<string> write, Action<bool> turn, Func<string, Task>? posed = null)
    {
        int failed = 0;
        void Say(string line) => write("TOUR " + line);
        void Check(bool ok, string what) { if (!ok) failed++; Say((ok ? "PASS " : "FAIL ") + what); }
        try
        {
            await Task.Delay(Still);
            foreach (var page in Page.All)
            {
                view.Open(page);
                await Task.Delay(500);
                var scroller = view.Scroller;
                for (double y = 0; y < scroller.Extent.Height - scroller.Viewport.Height; y += scroller.Viewport.Height)
                {
                    scroller.Offset = new Vector(0, y);
                    await Task.Delay(60);
                }
                scroller.Offset = new Vector(0, scroller.Extent.Height);
                await Task.Delay(100);
                bool end = scroller.Offset.Y + scroller.Viewport.Height >= scroller.Extent.Height - 1;
                bool fits = scroller.Extent.Width <= scroller.Viewport.Width + .5;
                bool shown = page.Controls.All(type => scroller.GetVisualDescendants().Any(v => v.GetType() == type));
                Check(end && fits && shown, $"page {page.Address}{(end ? "" : ", does not scroll to its end")}{(fits ? "" : ", is wider than the screen")}{(shown ? "" : ", misses a control")}");
            }

            view.Open(Page.Find("overview")!);
            await Shot("overview");
            Check(view.IsNarrow && !view.PagesOpen, "an upright phone has one column");
            view.PagesOpen = true;
            await Shot("pages");
            view.PagesOpen = false;

            view.Open(Page.Find("knobs")!);
            await Task.Delay(500);
            var knob = view.Scroller.GetVisualDescendants().OfType<Knob>().First();
            await Finger("knob", knob, () => knob.Value);
            view.Open(Page.Find("sliders-and-faders")!);
            await Task.Delay(500);
            await Finger("page", view.Scroller.GetVisualDescendants().OfType<TextBlock>().First(t => t.FontSize > 14), () => 0);

            view.Scroller.Offset = new Vector(0, view.Scroller.Extent.Height * .55);
            await Task.Delay(300);
            string upright = AtTop();
            turn(true);
            await Task.Delay(Still);
            Check(view.Bounds.Width > view.Bounds.Height, $"the phone is on its side ({view.Bounds.Width:0} × {view.Bounds.Height:0})");
            Check(AtTop() == upright, $"on its side the page keeps its place ({upright}, {AtTop()})");
            Check(view.Scroller.Extent.Width <= view.Scroller.Viewport.Width + .5, "on its side nothing is wider than the screen");
            await Shot("on-its-side");
            turn(false);
            await Task.Delay(Still);
            Check(view.Bounds.Width < view.Bounds.Height && AtTop() == upright, $"upright again the page keeps its place ({AtTop()})");

            var heading = view.Scroller.GetVisualDescendants().OfType<TextBlock>().First(t => t.FontSize > 14);
            double size = heading.FontSize;
            var drawn = new Drawn();
            ((Panel)view.Scroller.Content!).Children.Add(drawn);
            view.TextSize.SelectedIndex = 3;
            view.Theme.SelectedIndex = 1;
            view.Scroller.Offset = default;
            await Task.Delay(Still);   // an emulator without a graphics card draws a new theme slowly
            await Shot("light");
            Check(heading.FontSize == size + 2, $"a larger text size applies at once ({size} → {heading.FontSize})");
            var light = NotaThemes.BuiltIn[1];
            Check(ColourOf(heading.Foreground) == light["TextHeading"] && ColourOf(view.Background) == light["BgApp"] && drawn.Colour == light["Accent"],
                $"another theme reaches the open page ({ColourOf(heading.Foreground)} on {ColourOf(view.Background)}, drawn in {drawn.Colour})");
        }
        catch (Exception e) { failed++; Say("FAIL " + e.ToString().ReplaceLineEndings(" | ")); }
        Say(failed == 0 ? "DONE" : $"DONE WITH {failed} FAILED");

        async Task Shot(string name)
        {
            await Task.Delay(700);
            Say("SHOT " + name);
            await (posed?.Invoke(name) ?? Task.Delay(Pose));
        }

        async Task Finger(string name, Visual at, Func<double> value)
        {
            var top = TopLevel.GetTopLevel(at)!;
            var point = top.PointToScreen(at.TranslatePoint(new Point(at.Bounds.Width / 2, at.Bounds.Height / 2), top)!.Value);
            double before = value();
            Say($"FINGER {name} {point.X} {point.Y}");
            await Task.Delay(Still * 2);
            Say(FormattableString.Invariant($"AFTER {name} value {before:0.###} {value():0.###} page {view.Scroller.Offset.Y:0}"));
        }

        static Color? ColourOf(IBrush? brush) => (brush as ISolidColorBrush)?.Color;

        string AtTop() => view.Scroller.GetVisualDescendants().OfType<Example>()
            .First(x => x.TranslatePoint(new Point(0, x.Bounds.Height), view.Scroller)!.Value.Y > 0).Title;
    }

    /// <summary>Knows the colour it was last drawn in. The theme's brushes change in place, so only this
    /// tells whether a control that draws itself was drawn again.</summary>
    public sealed class Drawn : Control
    {
        public Color? Colour { get; private set; }

        public Drawn() => Height = 2;

        public override void Render(DrawingContext context)
        {
            var accent = (ISolidColorBrush)this.FindResource("Brush.Accent")!;
            Colour = accent.Color;
            context.FillRectangle(accent, new Rect(Bounds.Size));
        }
    }
}
