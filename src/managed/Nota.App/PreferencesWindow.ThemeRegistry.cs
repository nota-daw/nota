// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application.Localization;
using Nota.Application.Themes;

namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private Control ThemesCatalogPane()
    {
        var items = new WrapPanel { Orientation = Orientation.Horizontal };
        var status = Caption("", muted: true);
        var refresh = Btn(Loc.T("preferences.theme_registry.refresh"));
        var appearance = Btn(Loc.T("preferences.appearance"));
        appearance.Click += (_, _) => ShowPage("Appearance");
        var host = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { refresh, appearance } },
                status, items,
            },
        };

        CancellationTokenSource? request = null;
        async Task Load()
        {
            using var load = new CancellationTokenSource();
            request?.Cancel();
            request = load;
            var ct = load.Token;
            refresh.IsEnabled = false;
            items.Children.Clear();
            status.Text = Loc.T("preferences.theme_registry.loading");
            int skipped = 0;
            try
            {
                var files = await GitHubThemeRegistry.ListAsync(ct);
                foreach (var file in files.OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    try
                    {
                        var json = await GitHubThemeRegistry.ReadThemeAsync(file, ThemeFile.MaxFileBytes, ct);
                        ct.ThrowIfCancellationRequested();
                        var validation = json is null ? null : NotaThemes.Validate(json);
                        if (validation?.Theme is { } theme && validation.IsValid
                            && file.Name == theme.Id + ".json" && !NotaThemes.IsBuiltIn(theme.Id))
                        {
                            items.Children.Add(RegistryCard(NotaThemes.FromParsed(validation, ThemeSource.Preview), json!));
                            continue;
                        }
                    }
                    catch (Exception ex) when (ex is InvalidDataException or JsonException or FormatException)
                    {
                        // A damaged registry entry must not hide the other themes.
                    }
                    skipped++;
                }
                status.Text = skipped > 0 ? Loc.Plural("preferences.theme_registry.skipped", skipped)
                    : items.Children.Count == 0 ? Loc.T("preferences.theme_registry.empty") : "";
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException
                or InvalidOperationException or System.Collections.Generic.KeyNotFoundException)
            {
                if (!ct.IsCancellationRequested) status.Text = Loc.T("preferences.theme_registry.failed");
            }
            finally
            {
                if (ReferenceEquals(request, load))
                {
                    request = null;
                    refresh.IsEnabled = true;
                }
            }
        }

        host.AttachedToVisualTree += (_, _) => _ = Load();
        host.DetachedFromVisualTree += (_, _) => request?.Cancel();
        refresh.Click += (_, _) => _ = Load();
        return host;
    }

    private static Control RegistryCard(NotaColourTheme theme, string json)
    {
        var install = Btn(Loc.T("preferences.theme_registry.install"));
        var feedback = Caption("", muted: true);
        void Update()
        {
            var local = NotaThemes.Find(theme.Id);
            bool matches = local is not null && NotaThemes.ToFile(local) == NotaThemes.ToFile(theme);
            install.IsVisible = local is null;
            feedback.Text = local is null ? "" : matches
                ? Loc.T("preferences.theme_registry.installed") : Loc.T("preferences.theme_registry.conflict");
        }
        var card = new StackPanel
        {
            Spacing = 6, Width = ThemePreview.W, Margin = new Thickness(0, 0, 16, 16),
            Children = { ThemeCard(theme), install, feedback },
        };
        card.AttachedToVisualTree += (_, _) => NotaThemes.ThemesChanged += Update;
        card.DetachedFromVisualTree += (_, _) => NotaThemes.ThemesChanged -= Update;
        install.Click += (_, _) =>
        {
            string folder = NotaThemes.ThemesFolder;
            string temp = Path.Combine(folder, $".{Guid.NewGuid():N}.tmp");
            try
            {
                Directory.CreateDirectory(folder);
                NotaThemes.ReloadUser();
                if (NotaThemes.Find(theme.Id) is not null) return;
                using (var writer = new StreamWriter(new FileStream(temp, FileMode.CreateNew)))
                    writer.Write(json);
                File.Move(temp, Path.Combine(folder, theme.Id + ".json"));
                NotaThemes.ReloadUser();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                feedback.Text = Loc.T("preferences.theme_registry.install_failed");
            }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        };
        Update();
        return card;
    }
}
