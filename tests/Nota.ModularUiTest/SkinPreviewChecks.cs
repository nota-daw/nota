// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;

/// <summary>--skins: a skin's pictures show that skin, change nothing the user chose or sees, and leave no window,
/// view or handler behind, also when one of them cannot be drawn.</summary>
internal static class SkinPreviewChecks
{
    private static readonly string[] Drawn = ["arrangement", "mixer", "device-rack", "piano-roll", "preferences", "menu", "dialog"];

    internal static void Run(Action<bool, string> check, Action pump) => ThemeChecks.OnDesktop(open => Pictures(check, pump, open));

    /// <summary>--skins --shots folder: every part in every built-in theme and look, to compare two builds.</summary>
    internal static void Shots(string folder) => ThemeChecks.OnDesktop(_ =>
    {
        Directory.CreateDirectory(folder);
        foreach (var theme in NotaThemes.BuiltIn)
        foreach (var look in new[] { Look.New, Look.Classic })
        foreach (var (name, png) in Render(theme.Id, look, Drawn))
            File.WriteAllBytes(Path.Combine(folder, $"{theme.Id}-{Looks.Id(look)}-{name}.png"), png);
    });

    private static void Pictures(Action<bool, string> check, Action pump, ICollection<Window> open)
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        int saves = 0, changes = 0;
        void Saved() => saves++;
        void Worn() => changes++;
        settings.Changed += Saved;
        NotaThemeService.Changed += Worn;
        // What the user sees meanwhile: a value, a word and a corner, in the look they chose.
        var value = new TextBlock { Text = "0.5", FontFamily = NotaFonts.ValuesFamily };
        var styled = new TextBlock { Text = "0.5" };
        styled.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        var chip = new Border { Width = 30, Height = 20, CornerRadius = NotaRadius.Card, Child = value };
        chip.BindResource(Border.BackgroundProperty, "Brush.Accent");
        var live = new Window { Width = 200, Height = 100, Content = new StackPanel { Children = { chip, styled } } };
        live.Show();
        open.Add(live);
        pump();
        string Seen() => $"{value.FontFamily} · {styled.FontFamily} · {chip.CornerRadius} · {(chip.Background as ISolidColorBrush)?.Color} · {live.FontFamily}";
        string Chosen() => $"{NotaThemeService.Choice} · {NotaThemeService.Accent} · {NotaThemeService.Look} · {NotaPalette.Theme?.Id} · {NotaFonts.MeasureFamily} · {NotaSkin.Geometry} · {NotaThemeService.InScope}";
        try
        {
            _ = Render("studio-light", Look.New, Drawn);   // builds the scene, which stays
            var (seen, chosen) = (Seen(), Chosen());
            foreach (var look in new[] { Look.New, Look.Classic })
            {
                var theme = look == Look.New ? "studio-light" : "ember-graphite";
                var pictures = Render(theme, look, Drawn);
                check(Drawn.All(pictures.ContainsKey), $"{theme} in {look}: every part is drawn ({string.Join(", ", Drawn.Where(d => !pictures.ContainsKey(d)))} missing)");
                check(Chosen() == chosen, $"{theme} in {look}: the choices are as they were ({chosen} -> {Chosen()})");
                pump();
                check(Seen() == seen, $"{theme} in {look}: an open window looks as before ({seen} -> {Seen()})");
            }
            check(saves == 0 && changes == 0, $"nothing is saved and no change is announced ({saves}, {changes})");

            var light = Render("studio-light", Look.New, ["dialog"])["dialog"];
            var dark = Render("studio-dark", Look.New, ["dialog"])["dialog"];
            check(!light.AsSpan().SequenceEqual(dark), "another skin gives another picture");
            check(light.AsSpan().SequenceEqual(Render("studio-light", Look.New, ["dialog"])["dialog"]), "and the same skin the same one");

            int listening = Listening();
            foreach (var name in Drawn) Released(check, pump, name);
            check(Listening() == listening, $"no view goes on listening to the sample engine or the shared grid ({listening} -> {Listening()})");
            Failing(check, pump);
            Registry(check);
        }
        finally
        {
            settings.Changed -= Saved;
            NotaThemeService.Changed -= Worn;
            open.Remove(live);
            live.Close();
            pump();
        }
    }

    private static Dictionary<string, byte[]> Render(string theme, Look look, string[] names)
    {
        var work = SkinPreviewRenderer.RenderAsync(NotaThemes.Find(theme)!, false, names, look);
        for (int i = 0; i < 2000 && !work.IsCompleted; i++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(1); }
        return work.GetAwaiter().GetResult().Images.ToDictionary(i => i.Name, i => i.Png);
    }

    private static int Listening()
    {
        static int Count(object of, string name) =>
            (of.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(of) as Delegate)?.GetInvocationList().Length ?? 0;
        return Count(SampleScene.Shared.Engine.Automation, "WriteStarted") + Count(EditorGrids.Shared, "Changed");
    }

    // The windows shown while something runs, without keeping them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> Shown(Action work, Action<Window>? also = null)
    {
        var shown = new List<WeakReference>();
        using var watch = Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) =>
        {
            shown.Add(new(w));
            if (w.Content is { } content) shown.Add(new(content));
            also?.Invoke(w);
        });
        work();
        return shown;
    }

    private static void Released(Action<bool, string> check, Action pump, string name)
    {
        var shown = Shown(() => Render("studio-light", Look.New, [name]));
        // The window shown last is held until the next one, whichever it is.
        Render("studio-light", Look.New, [name == "menu" ? "dialog" : "menu"]);
        for (int i = 0; i < 20 && shown.Any(w => w.IsAlive); i++)
        {
            pump();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        check(shown.Count > 0 && !shown.Any(w => w.IsAlive), $"{name}: nothing of it is kept ({shown.Count(w => w.IsAlive)} of {shown.Count})");
    }

    // The registry's account and pull requests know nothing of windows, themes on show or settings.
    private static void Registry(Action<bool, string> check)
    {
        const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var types = typeof(GitHubThemeRegistry).GetNestedTypes(All).Prepend(typeof(GitHubThemeRegistry));
        var used = types.SelectMany(t => t.GetFields(All).Select(f => f.FieldType).Concat(t.GetMethods(All)
            .SelectMany(m => (m.GetMethodBody()?.LocalVariables.Select(v => v.LocalType) ?? []).Concat(m.GetParameters().Select(p => p.ParameterType)).Append(m.ReturnType))));
        string[] ui = [.. used.SelectMany(t => t.GenericTypeArguments.Append(t))
            .Where(t => t.Namespace?.StartsWith("Avalonia", StringComparison.Ordinal) == true || t == typeof(ISettingsService) || t == typeof(NotaThemeService)).Select(t => t.Name).Distinct()];
        check(ui.Length == 0, $"the theme registry is apart from presentation and settings ({string.Join(", ", ui)})");
    }

    // One part that cannot be drawn is left out, and its window goes too.
    private static void Failing(Action<bool, string> check, Action pump)
    {
        var closed = new List<Window>();
        var opened = new List<Window>();
        using var gone = Window.WindowClosedEvent.AddClassHandler<Window>((w, _) => closed.Add(w));
        Dictionary<string, byte[]> pictures = [];
        Shown(() => pictures = Render("studio-light", Look.New, ["menu", "dialog"]), w =>
        {
            opened.Add(w);
            if (w is ConfirmWindow) throw new InvalidOperationException("cannot be drawn");
        });
        pump();
        check(pictures.ContainsKey("menu") && !pictures.ContainsKey("dialog"), $"a part that fails is left out, the rest are drawn ({string.Join(", ", pictures.Keys)})");
        check(opened.Count == 2 && opened.All(closed.Contains), $"and every window is closed ({closed.Count} of {opened.Count})");

        int listening = Listening();
        Shown(() => pictures = Render("studio-light", Look.New, ["arrangement"]), w =>
        {
            if (w.Content is ArrangementView) throw new InvalidOperationException("cannot be drawn");
        });
        pump();
        check(!pictures.ContainsKey("arrangement") && Listening() == listening, $"and an arrangement that fails listens to nothing any more ({listening} -> {Listening()})");
    }
}
