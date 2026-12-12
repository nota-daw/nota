// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Settings › General › Experimental (specs/127 FR-040): large new features that ship off,
// one switch each with a line on what it adds. A flag is read when Nota starts, so a switch
// that differs from the running value says it applies at the next start.

using System.Collections.Generic;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Features;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private Control ExperimentalPane()
    {
        var settings = App.Services.GetService<ISettingsService>();
        var rows = new StackPanel { Spacing = 10 };
        foreach (var flag in FeatureFlags.All)
        {
            bool stored = settings?.Current.ExperimentalFeatures.GetValueOrDefault(flag.Id) ?? false;
            var pending = Caption(Loc.T("preferences.experimental.next_start"));
            pending.Foreground = NotaPalette.Warning;
            pending.IsVisible = stored != FeatureFlags.IsOn(flag.Id);
            rows.Children.Add(SwitchRow(flag.Title, stored, on =>
            {
                if (settings is null) return;
                settings.Current.ExperimentalFeatures[flag.Id] = on;
                settings.Save();
                pending.IsVisible = on != FeatureFlags.IsOn(flag.Id);
            }));
            rows.Children.Add(Caption(flag.Description));
            rows.Children.Add(pending);
        }
        return Sections(
            Section(Loc.T("preferences.experimental.features"), 10,
                Caption(Loc.T("preferences.experimental.intro")), rows));
    }
}
