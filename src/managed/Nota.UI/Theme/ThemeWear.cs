// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Puts an outfit on the running app: the palette's brushes and the values built from them, the
// corners, the values typeface, then a repaint. Which theme to wear is the app's choice.

using Avalonia;
using Avalonia.VisualTree;

namespace Nota.UI;

internal static class ThemeWear
{
    /// <summary>Put the slot brushes into the application resources. They are re-tinted in place
    /// afterwards, so the entries never need replacing.</summary>
    public static void Publish(Application app)
    {
        if (app.Resources.ContainsKey("Brush.TextSecondary")) return;
        foreach (var (key, brush) in NotaPalette.AllKeys) app.Resources[key] = brush;
        // The glyphs of the caption buttons Avalonia draws on Windows read this Fluent key;
        // point it at the secondary-text brush so they follow the theme like our own icons.
        app.Resources["CaptionButtonForeground"] = app.Resources["Brush.TextSecondary"];
    }

    /// <summary>The slot brushes take the colours in place; the values built from them are set anew.</summary>
    public static void Colour(Application app, NotaColourTheme theme)
    {
        NotaPalette.Apply(theme);
        foreach (var (key, value) in ThemeOutfit.Resources(theme)) app.Resources[key] = value;
    }

    /// <summary>Wear <paramref name="outfit"/> in every open view.</summary>
    public static void Wear(Application app, ThemeOutfit outfit)
    {
        Colour(app, outfit.Colours);
        bool reshaped = NotaSkin.Set(outfit.Geometry);
        reshaped |= NotaFonts.SetMeasure(outfit.Values);
        if (reshaped) NotaSkin.Reapply();
        // Custom-drawn views read palette brushes inside Render() without ever binding to
        // them, so a colour change is invisible until the visual is asked to draw again.
        foreach (var root in OpenRoots.All) Invalidate(root);
    }

    private static void Invalidate(Visual v)
    {
        v.InvalidateVisual();
        // An open popup's content lives in its own popup root, outside the window's visual
        // tree — reach it through the popup, or an open ComboBox list stays in the old colours.
        if (v is Avalonia.Controls.Primitives.Popup { IsOpen: true, Child: { } content }) Invalidate(content);
        foreach (var child in v.GetVisualChildren()) Invalidate(child);
    }
}
