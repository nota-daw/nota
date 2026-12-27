// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a theme is worn with, worked out from the theme alone. NotaThemeService puts it on the running app.

using System;
using System.Collections.Generic;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Themes;

namespace Nota.App;

/// <summary>The colours, corners and values typeface a theme is worn with.</summary>
internal sealed record ThemeOutfit(NotaColourTheme Colours, SkinGeometry Geometry, FontFamily Values)
{
    /// <summary><paramref name="theme"/> in <paramref name="look"/>; <paramref name="colours"/> are its colours there,
    /// accent included.</summary>
    public static ThemeOutfit Of(NotaColourTheme theme, NotaColourTheme colours, Look look)
    {
        var g = Looks.Compose(theme.Geometry, look);
        var values = g.ValuesFamily is { } name && NotaThemes.IsFontInstalled(name) ? new FontFamily(name)
                   : look == Look.Classic ? NotaFonts.MonoFamily : NotaFonts.UiFamily;
        return new(colours, g, values);
    }

    /// <summary>The resources that are values rather than brushes: Studio's elevation, built from the theme's
    /// colours (geometry is structure — specs/010 data-model § Elevation), and the accent ramp Fluent's own
    /// templates read.</summary>
    public static Dictionary<string, object> Resources(NotaColourTheme t)
    {
        var res = new Dictionary<string, object>();
        res["Shadow.Raised"] = new BoxShadows(new BoxShadow { IsInset = true, OffsetY = 1, Color = t["ShadowBevel"] });
        res["Shadow.Sunken"] = new BoxShadows(new BoxShadow { IsInset = true, Spread = 1, Color = t["Rule"] });
        res["Shadow.Popover"] = new BoxShadows(new BoxShadow { Spread = 1, Color = t["Seam"] },
            new[] { new BoxShadow { OffsetY = 10, Blur = 28, Color = t["ShadowPopover"] } });
        res["Shadow.Modal"] = new BoxShadows(new BoxShadow { Spread = 1, Color = t["Seam"] },
            new[] { new BoxShadow { OffsetY = 24, Blur = 64, Color = t["ShadowModal"] } });

        // Depth inside device cards (style guide, spec 038): 1px lines and 1–2px shadows, no
        // gradients. The dark inner shadows are plain black at a strength set by the theme's kind.
        Color Black(double dark, double light) => Color.FromArgb((byte)Math.Round((t.IsDark ? dark : light) * 255), 0x00, 0x00, 0x00);
        res["Shadow.SwitchInset"] = new BoxShadows(new BoxShadow { IsInset = true, OffsetY = 1, Blur = 2, Color = Black(.5, .15) });
        res["Shadow.Card"] = new BoxShadows(new BoxShadow { Spread = 1, Color = t["Seam"] },
            new[] { new BoxShadow { IsInset = true, OffsetY = 1, Color = t["Bevel"] } });
        res["Shadow.Section"] = new BoxShadows(new BoxShadow { IsInset = true, Spread = 1, Color = t["DeviceSectionEdge"] },
            new[] { new BoxShadow { IsInset = true, OffsetY = 1, Blur = t.IsDark ? 2 : 1, Color = Black(.25, .06) } });
        res["Shadow.Groove"] = new BoxShadows(new BoxShadow { IsInset = true, OffsetY = 1, Blur = 2, Color = Black(.45, .18) });
        res["Shadow.Lifted"] = t.IsDark
            ? new BoxShadows(new BoxShadow { IsInset = true, OffsetY = 1, Color = t["Bevel"] },
                new[] { new BoxShadow { OffsetY = 1, Blur = 2, Color = Black(.45, .45) } })
            : new BoxShadows(new BoxShadow { Spread = 1, Color = Black(.1, .1) },
                new[] { new BoxShadow { OffsetY = 1, Blur = 2, Color = Black(.15, .15) } });

        res["SystemAccentColor"] = t["SystemAccent"];
        for (int i = 1; i <= 3; i++)
        {
            res[$"SystemAccentColorLight{i}"] = t[$"SystemAccentLight{i}"];
            res[$"SystemAccentColorDark{i}"] = t[$"SystemAccentDark{i}"];
        }
        return res;
    }
}
