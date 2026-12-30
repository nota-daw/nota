// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// An app that has nothing but the package and the README's XAML. It opens without a screen,
// drags the knob, changes the theme and leaves a picture.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.UI;

namespace MyApp;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}

public partial class MainWindow : Window
{
    public MainWindow() => AvaloniaXamlLoader.Load(this);
}

internal static class Program
{
    private static int Main(string[] args)
    {
        var desktop = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppBuilder.Configure<App>().UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithNotaFonts().SetupWithLifetime(desktop);
        var window = new MainWindow { Width = 240, Height = 160 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        int failures = 0;
        void Check(bool ok, string label)
        {
            if (!ok) failures++;
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {label}");
        }

        var knob = window.GetVisualDescendants().OfType<Knob>().Single();
        Check(knob.Bounds.Width > 0 && knob.Value == 1000, $"the README's knob is on screen at its value ({knob.Value})");
        var at = knob.TranslatePoint(new Point(knob.Bounds.Width / 2, knob.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at - new Point(0, 40));
        window.MouseUp(at - new Point(0, 40), MouseButton.Left);
        Check(knob.Value > 1000, $"dragging up raises it ({knob.Value:0})");

        var typeface = new Typeface(FontManager.Current.DefaultFontFamily);
        Check(FontManager.Current.TryGetGlyphTypeface(typeface, out var face) && face.FamilyName == "Geist", $"text is in the package's font ({face?.FamilyName})");

        var look = Application.Current!.Styles.OfType<NotaTheme>().Single();
        var seen = new HashSet<Color>();   // each theme has a ground of its own
        foreach (var theme in NotaThemes.BuiltIn)
        {
            look.Theme = theme.Id;
            Dispatcher.UIThread.RunJobs();
            Check(window.Background is ISolidColorBrush { Color.A: 255 } ground && seen.Add(ground.Color), $"the window wears {theme.Name}");
        }
        look.Theme = "studio-dark";
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        if (args is [var picture, ..])
        {
            using var frame = window.CaptureRenderedFrame();
            using var file = File.Create(picture);
            frame!.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        Console.WriteLine(failures == 0 ? "EMPTY APP OK" : $"EMPTY APP FAILED ({failures})");
        return failures == 0 ? 0 : 1;
    }
}
