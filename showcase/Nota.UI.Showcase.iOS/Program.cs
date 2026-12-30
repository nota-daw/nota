// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.iOS;
using Avalonia.Threading;
using Foundation;
using Nota.UI;
using Nota.UI.Showcase;
using UIKit;

UIApplication.Main(args, null, typeof(AppDelegate));

/// <summary>Starts the gallery. With NOTA_SHOWCASE_TOUR set, it goes through every page by itself
/// and writes what it finds to its output (showcase/check-ios.sh).</summary>
[Register("AppDelegate")]
public class AppDelegate : AvaloniaAppDelegate<App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithNotaFonts().AfterSetup(_ =>
        {
            if (Environment.GetEnvironmentVariable("NOTA_SHOWCASE_TOUR") is not null) Dispatcher.UIThread.Post(StartTour, DispatcherPriority.Background);
        });

    private static void StartTour()
    {
        var view = (MainView)((ISingleViewApplicationLifetime)Application.Current!.ApplicationLifetime!).MainView!;
        _ = Tour.Run(view, Console.WriteLine, Turn);
    }

    private static void Turn(bool onItsSide)
    {
        if (!OperatingSystem.IsIOSVersionAtLeast(16)) return;
        var scene = UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIWindowScene>().First();
        scene.RequestGeometryUpdate(new UIWindowSceneGeometryPreferencesIOS(
            onItsSide ? UIInterfaceOrientationMask.LandscapeRight : UIInterfaceOrientationMask.Portrait), error => Console.WriteLine("TOUR FAIL turning: " + error));
    }
}
