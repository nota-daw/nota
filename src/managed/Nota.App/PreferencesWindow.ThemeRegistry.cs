// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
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

        // The registry's index.json (cached for a day, used offline) lists every theme with its
        // file; each is validated here again, so a damaged entry is skipped, never shown.
        var registry = App.Services.GetRequiredService<IThemeRegistry>();
        CancellationTokenSource? request = null;
        async Task Load(bool fresh)
        {
            using var load = new CancellationTokenSource();
            request?.Cancel();
            request = load;
            var ct = load.Token;
            refresh.IsEnabled = false;
            items.Children.Clear();
            status.Text = Loc.T("preferences.theme_registry.loading");
            try
            {
                var themes = await registry.FetchAsync(fresh, ct);
                ct.ThrowIfCancellationRequested();
                int skipped = 0;
                foreach (var entry in themes)
                {
                    var validation = entry.Json.Length <= ThemeFile.MaxFileBytes ? NotaThemes.Validate(entry.Json) : null;
                    if (validation?.Theme is { } parsed && validation.IsValid
                        && parsed.Id == entry.Id && !NotaThemes.IsBuiltIn(parsed.Id))
                        items.Children.Add(RegistryCard(NotaThemes.FromParsed(validation, ThemeSource.Preview)));
                    else
                        skipped++;
                }
                status.Text = skipped > 0 ? Loc.Plural("preferences.theme_registry.skipped", skipped)
                    : items.Children.Count == 0 ? Loc.T("preferences.theme_registry.empty") : "";
            }
            catch (StoreException ex)
            {
                if (!ct.IsCancellationRequested) status.Text = ex.Message;
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (ReferenceEquals(request, load))
                {
                    request = null;
                    refresh.IsEnabled = true;
                }
            }
        }

        host.AttachedToVisualTree += (_, _) => _ = Load(fresh: false);
        host.DetachedFromVisualTree += (_, _) => request?.Cancel();
        refresh.Click += (_, _) => _ = Load(fresh: true);
        return host;
    }

    private static Control RegistryCard(NotaColourTheme theme)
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
                    writer.Write(NotaThemes.ToFile(theme));   // the validated theme, in Nota's own layout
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
