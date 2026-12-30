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

    private static async Task Main()
    {
        await AppBuilder.Configure<App>().WithNotaFonts().StartBrowserAppAsync("app");
        View.Opened += page => OnOpened(page.Name, page.Address);
    }

    /// <summary>Tells the web page which page is open, so that its title and address follow.</summary>
    [JSImport("globalThis.gallery.opened")]
    private static partial void OnOpened(string name, string address);

    /// <summary>Open the page with <paramref name="address"/>, such as "meters"; an unknown one changes nothing.</summary>
    [JSExport]
    internal static void Open(string address)
    {
        if (Page.Find(address) is { } page && page != View.Current) View.Open(page);
        else OnOpened(View.Current.Name, View.Current.Address);
    }

    /// <summary>The address of every page, in the order of the list.</summary>
    [JSExport]
    internal static string[] Pages() => Page.All.Select(p => p.Address).ToArray();
}
