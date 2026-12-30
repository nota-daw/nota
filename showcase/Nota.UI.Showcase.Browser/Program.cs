// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices.JavaScript;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls.ApplicationLifetimes;
using Nota.UI;
using Nota.UI.Showcase;

/// <summary>Starts the gallery in the page's "app" element. main.js calls the exported methods.</summary>
internal static partial class Program
{
    private static MainView View => (MainView)((ISingleViewApplicationLifetime)Application.Current!.ApplicationLifetime!).MainView!;

    private static Task Main() => AppBuilder.Configure<App>().WithNotaFonts().StartBrowserAppAsync("app");

    /// <summary>Open the page with <paramref name="address"/>, such as "meters"; an unknown one changes nothing.</summary>
    /// <returns>The name of the page that is open now.</returns>
    [JSExport]
    internal static string Open(string address)
    {
        if (Page.Find(address) is { } page && page != View.Current) View.Open(page);
        return View.Current.Name;
    }

    /// <summary>The address of every page, in the order of the list.</summary>
    [JSExport]
    internal static string[] Pages() => Page.All.Select(p => p.Address).ToArray();
}
