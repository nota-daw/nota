// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

public sealed class AboutWindow : NotaWindow
{
    public AboutWindow() : base(32)
    {
        var build = App.Services.GetRequiredService<EngineBuildInfo>();
        Title = Loc.T("common.about_nota");
        Width = 508;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };

        SetBody(new StackPanel
        {
            Children =
            {
                Header(),
                Versions(AppInfo.Version, build.Version),
                Credits(),
            },
        });
    }

    private Control Header()
    {
        // A single canvas lets the wave reach into the drag area without clipping.
        // On Windows the native caption buttons occupy the upper right.
        var header = new Panel { Height = 144, Background = Brushes.Transparent };
        if (!NativeFrame) header.PointerPressed += OnChromePressed;
        header.Children.Add(new AboutWave
        {
            Margin = new Thickness(220, OperatingSystem.IsWindows() ? 32 : 0, 0, 0),
            IsHitTestVisible = false,
        });
        header.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 16,
            Margin = new Thickness(28, 48, 0, 40),
            Children =
            {
                new BrandMark(),
                new TextBlock
                {
                    Text = Loc.T("common.nota"), FontSize = 32, FontWeight = FontWeight.SemiBold,
                    Foreground = NotaPalette.TextHeading, VerticalAlignment = VerticalAlignment.Center,
                },
            },
        });
        return header;
    }

    private Control Versions(string app, string engine)
    {
        static Control Readout(string label, string value) => new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = label, Foreground = NotaPalette.TextMuted },
                new TextBlock { Text = value, Classes = { "Readout" } },
            },
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,Auto") };
        var engineValue = Readout(Loc.T("about.engine_label"), engine);
        var copy = CopyButton(Loc.F("about.version_pair", app, engine));
        Grid.SetColumn(engineValue, 1);
        Grid.SetColumn(copy, 2);
        grid.Children.Add(Readout(Loc.T("about.version_label"), app));
        grid.Children.Add(engineValue);
        grid.Children.Add(copy);
        return new Border
        {
            Padding = new Thickness(28, 20), Background = NotaPalette.SurfaceInset,
            BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 1),
            Child = grid,
        };
    }

    private Button CopyButton(string text)
    {
        var icon = new Glyph(GlyphKind.Copy, 16);
        var label = new TextBlock { Text = Loc.T("about.copy_versions") };
        var button = new Button
        {
            MinWidth = 124, VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8, Children = { icon, label },
            },
        };
        var reset = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
        reset.Tick += (_, _) =>
        {
            reset.Stop();
            icon.Kind = GlyphKind.Copy;
            label.Text = Loc.T("about.copy_versions");
        };
        Closed += (_, _) => reset.Stop();
        button.Click += async (_, _) =>
        {
            reset.Stop();
            bool copied = false;
            try
            {
                if (Clipboard is { } clipboard)
                {
                    await clipboard.SetTextAsync(text);
                    copied = true;
                }
            }
            catch (Exception) { /* Another application may own the clipboard. */ }
            if (!IsVisible) return;
            label.Text = copied ? Loc.T("about.copied") : Loc.T("about.copy_failed");
            icon.Kind = copied ? GlyphKind.Check : GlyphKind.Copy;
            reset.Start();
        };
        return button;
    }

    private Control Credits()
    {
        var links = new WrapPanel { Margin = new Thickness(-8, 12, 0, 0) };
        var content = new StackPanel();
        Glyph? active = null;
        void Section(string title, Func<Control> createBody)
        {
            Control? body = null;
            var arrow = new Glyph(GlyphKind.ChevronDown, 16);
            var button = new Button
            {
                Classes = { "ghost" }, Padding = new Thickness(8, 0), Margin = new Thickness(0, 0, 8, 0),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = { new TextBlock { Text = title, FontWeight = FontWeight.Medium }, arrow },
                },
            };
            button.Click += (_, _) =>
            {
                content.Children.Clear();
                if (active != null) active.Kind = GlyphKind.ChevronDown;
                active = active == arrow ? null : arrow;
                if (active == null) return;
                arrow.Kind = GlyphKind.ChevronUp;
                content.Children.Add(body ??= createBody());
            };
            links.Children.Add(button);
        }

        if (Contributors() is { } people) Section(Loc.T("about.contributors"), () => people);
        Section(Loc.T("about.third_party"), () => new AboutLibraries());
        return new StackPanel
        {
            Margin = new Thickness(28, 20),
            Children =
            {
                new TextBlock { Text = Loc.T("about.2026_nota_daw_team_and_contributors"), TextWrapping = TextWrapping.Wrap },
                new TextBlock
                {
                    Text = Loc.T("about.free_software_under_the_gnu"), Foreground = NotaPalette.TextMuted,
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
                },
                Maker(), links, content,
            },
        };
    }

    // Nota offers ACE Music's model, and its license asks for the link (specs/152 FR-033).
    private Control Maker()
    {
        var link = Generation.GeneratePanel.Maker(url => _ = Launcher.LaunchUriAsync(new Uri(url)), model: false);
        return new WrapPanel
        {
            Margin = new Thickness(0, 4, 0, 0),
            Children = { new TextBlock { Text = Loc.T("about.generate_audio_with"), Foreground = NotaPalette.TextMuted, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center }, link },
        };
    }

    private static Control? Contributors()
    {
        using var stream = typeof(AboutWindow).Assembly.GetManifestResourceStream("Nota.Contributors.txt");
        if (stream == null) return null;
        using var reader = new StreamReader(stream);
        var grid = new UniformGrid { Columns = 3 };
        while (reader.ReadLine() is { } name)
            grid.Children.Add(new TextBlock
            {
                Text = name, Foreground = NotaPalette.TextSecondary,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 6),
            });
        return grid.Children.Count == 0 ? null : new ScrollViewer
        {
            Content = grid, MaxHeight = 156, Margin = new Thickness(0, 12, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
    }
}

// The curves stay fixed. Only their colours follow the active theme.
internal sealed class AboutWave : Control
{
    private static readonly (Pen Pen, StreamGeometry Curve)[] Lines = CreateLines();

    private static (Pen, StreamGeometry)[] CreateLines()
    {
        const int steps = 30;
        var lines = new (Pen, StreamGeometry)[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps;
            var ink = NotaPalette.Derived(() =>
                SliderTrack.Mix(NotaPalette.TrackColors[3], NotaPalette.TrackColors[1], t));
            var handle = new Point(60 + 35 * t, 15 + 128 * t);
            var middle = new Point(126 + 36 * t, 80 - 12 * t);
            var curve = new StreamGeometry();
            using var path = curve.Open();
            path.BeginFigure(new Point(0, 78), false);
            path.CubicBezierTo(new Point(52, 78 + 10 * t), handle, middle);
            // Reflect the handle across the join for a continuous tangent.
            path.CubicBezierTo(new Point(2 * middle.X - handle.X, 2 * middle.Y - handle.Y),
                new Point(202 + 28 * t, 155 - 180 * t), new Point(340, 54 + 71 * t));
            path.EndFigure(false);
            lines[i] = (new Pen(ink, 0.85), curve);
        }
        return lines;
    }

    public override void Render(DrawingContext context)
    {
        using var clip = context.PushClip(new Rect(Bounds.Size));
        using var scale = context.PushTransform(Matrix.CreateScale(Bounds.Width / 288, Bounds.Height / 144));
        foreach (var (pen, curve) in Lines)
            context.DrawGeometry(null, pen, curve);
    }
}
