// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The launch splash (specs/150): the window shows the release's art with the mark, name,
// version and progress beside it, usual and holiday, and draws in every theme.
// NOTA_SPLASH_SHOTS=<folder> saves a picture of each.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;

internal static class SplashChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var summer = new DateTime(2027, 7, 1);
        var holiday = new DateTime(2026, 12, 24);
        // Between them these versions show all eight kinds of line and all four holiday pictures.
        foreach (var version in new[] { "0.64.0", "0.64.1", "0.64.2", "0.64.3", "0.64.4", "0.65.0", "0.66.4", "0.67.0" })
            foreach (var day in new[] { summer, holiday })
                Show(version, day, "studio-dark");
        foreach (var theme in new[] { "studio-light", "ember-graphite", "ember-paper" })
            foreach (var day in new[] { summer, holiday })
                Show("0.64.1", day, theme);
        NotaThemeService.Set(new AppearanceChoice(false, "studio-dark", "studio-dark", "studio-dark"));

        void Show(string version, DateTime day, string theme)
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            string name = $"splash-{version}-{(day == holiday ? "holiday" : "usual")}-{theme}";
            var window = new SplashWindow(version, day);
            window.Show();
            pump();
            var visuals = window.GetVisualDescendants().ToArray();
            check(visuals.OfType<SplashArtView>().Count() == 1 && visuals.OfType<BrandMark>().Count() == 1
                  && visuals.OfType<ProgressBar>().Count() == 1
                  && visuals.OfType<TextBlock>().Any(t => t.Text?.Contains(version, StringComparison.Ordinal) == true),
                $"{name}: art, mark, version and progress");
            using var frame = window.CaptureRenderedFrame();
            check(frame is not null, $"{name}: draws");
            if (Environment.GetEnvironmentVariable("NOTA_SPLASH_SHOTS") is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
                frame?.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
            }
            window.Close();
        }
    }
}
