// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Nota.UI.Showcase;

/// <summary>The gallery app: a window on a desktop, a single view in a browser or on a phone.</summary>
public partial class App : Application
{
    /// <summary>The theme the gallery wears, set up as any other app would.</summary>
    public static NotaTheme Look => Current!.Styles.OfType<NotaTheme>().First();

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new Window
            {
                Title = "Nota.UI Showcase", Width = 1180, Height = 780, MinWidth = 340, MinHeight = 420,
                Content = new MainView(),
            };
        else if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => new MainView();   // Android: each activity has its own
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
            single.MainView = new MainView();
        base.OnFrameworkInitializationCompleted();
    }
}
