// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Util;
using Avalonia;
using Avalonia.Android;
using Nota.UI;
using Nota.UI.Showcase;

namespace Nota.UI.Showcase.Phone;

/// <summary>Starts Avalonia once for the process.</summary>
[Application(Label = "Nota.UI Showcase", Icon = "@drawable/icon")]
public class ShowcaseApplication(nint reference, JniHandleOwnership transfer) : AvaloniaAndroidApplication<App>(reference, transfer)
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).WithNotaFonts();
}

/// <summary>The gallery's one screen. Started with the extra "tour", it goes through every page by itself
/// and writes what it finds to the log (showcase/check-android.sh).</summary>
[Activity(Name = "org.nota.ui.showcase.MainActivity", Theme = "@style/Showcase", MainLauncher = true, Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize
        | ConfigChanges.ScreenLayout | ConfigChanges.UiMode | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (Intent?.HasExtra("tour") == true && Content is MainView view)
            _ = Tour.Run(view, line => Log.Info("NotaShowcase", line),
                onItsSide => RequestedOrientation = onItsSide ? ScreenOrientation.Landscape : ScreenOrientation.Portrait);
    }
}
