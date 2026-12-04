// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia;
using System;

namespace Nota.App;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // How this run draws is fixed when Avalonia starts, so it is read first, from
        // settings.json, --safe-graphics and the failed-start marker (spec 121). No Avalonia here.
        GraphicsStartup.Read(args);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer. The designer never runs
    // Main, so it keeps Avalonia's own graphics defaults.
    public static AppBuilder BuildAvaloniaApp()
        => ApplyGraphics(AppBuilder.Configure<App>()
            .UsePlatformDetect())
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithNotaFonts()
            .WithLinuxFileDialogFallback()
            .LogToTrace()
            .WithImeLogNoiseFiltered();

    private static AppBuilder ApplyGraphics(AppBuilder builder)
        => GraphicsStartup.Current is { } graphics ? graphics.Apply(builder) : builder;
}
