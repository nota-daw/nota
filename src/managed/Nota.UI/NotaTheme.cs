// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;

namespace Nota.UI;

/// <summary>Nota's look for an app: add it to Application.Styles after FluentTheme. It styles the
/// standard controls and gives the app the Brush.*, Shadow.*, Radius.* and Font.* resources.
/// Every property can change while the app runs.</summary>
public sealed class NotaTheme : Styles
{
    /// <summary>The id of the theme to wear.</summary>
    public static readonly StyledProperty<string> ThemeProperty = AvaloniaProperty.Register<NotaTheme, string>(nameof(Theme), NotaThemes.Default.Id);

    /// <summary>The app's own accent colour, or null for the theme's.</summary>
    public static readonly StyledProperty<Color?> AccentProperty = AvaloniaProperty.Register<NotaTheme, Color?>(nameof(Accent));

    /// <summary>Points added to every text, from −1 to 2.</summary>
    public static readonly StyledProperty<int> TextSizeProperty = AvaloniaProperty.Register<NotaTheme, int>(nameof(TextSize));

    private readonly Dictionary<string, NotaColourTheme> _own = new();

    /// <summary>Studio Dark with its own accent.</summary>
    public NotaTheme()
    {
        NotaFonts.InstallTabular();
        NotaTextSize.Install();
        NotaSkin.Install();
        BorderInnerClip.Install();
        Add(new StyleInclude(new Uri("avares://Nota.UI/")) { Source = new Uri("avares://Nota.UI/Theme/NotaTheme.axaml") });
        Wear();
    }

    /// <summary>The id of the theme to wear: one of <see cref="NotaThemes.BuiltIn"/>, or one loaded with <see cref="TryLoad"/>.</summary>
    public string Theme { get => GetValue(ThemeProperty); set => SetValue(ThemeProperty, value); }

    /// <summary>The app's own accent colour, or null for the theme's. Its lightness is adjusted where
    /// the theme needs it; a colour no adjustment can save is not worn, see <see cref="AccentRefusal"/>.</summary>
    public Color? Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    /// <summary>Points added to every text, from −1 to 2.</summary>
    public int TextSize { get => GetValue(TextSizeProperty); set => SetValue(TextSizeProperty, value); }

    /// <summary>Why <see cref="Accent"/> is not worn in the current theme, or null when it is.</summary>
    public AccentRefusal? AccentRefusal { get; private set; }

    /// <summary>Raised after a theme or accent has been put on.</summary>
    public event EventHandler? Worn;

    /// <summary>Check a theme file and wear it. On a mistake nothing changes.</summary>
    /// <param name="json">The file's text, in Nota's theme file format.</param>
    /// <param name="problems">Every mistake in the file; empty when it is worn.</param>
    /// <returns>Whether the theme is worn now.</returns>
    public bool TryLoad(string json, out IReadOnlyList<ThemeProblem> problems)
    {
        var checkedFile = NotaThemes.Validate(json);
        problems = checkedFile.Problems;
        if (!checkedFile.IsValid) return false;
        var theme = NotaThemes.FromParsed(checkedFile, ThemeSource.TryOn);
        if (NotaThemes.IsBuiltIn(theme.Id))
        {
            problems = [new ThemeProblem("id", "id", UiText.Format("themes.problem.builtin_id", theme.Id))];
            return false;
        }
        _own[theme.Id] = theme;
        if (Theme == theme.Id) Wear();
        else SetCurrentValue(ThemeProperty, theme.Id);
        return true;
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ThemeProperty || change.Property == AccentProperty) Wear();
        else if (change.Property == TextSizeProperty) NotaTextSize.Set(TextSize);
    }

    private void Wear()
    {
        var theme = _own.GetValueOrDefault(Theme) ?? NotaThemes.Find(Theme)
            ?? throw new ArgumentException($"No theme '{Theme}'. Use one of: {string.Join(", ", NotaThemes.BuiltIn.Select(t => t.Id).Concat(_own.Keys))}.");
        var choice = Accent is { } colour ? new AccentChoice(UI.Accent.Custom, NotaAccent.ToRgb(colour)) : AccentChoice.Default;
        AccentRefusal = NotaAccent.Refusal(theme, choice);
        if (Application.Current is not { } app) return;
        ThemeWear.Publish(app);
        ThemeWear.Wear(app, ThemeOutfit.Of(NotaAccent.Wear(theme, choice), theme.Geometry, NotaFonts.UiFamily));
        app.RequestedThemeVariant = theme.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        Worn?.Invoke(this, EventArgs.Empty);
    }
}
