// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Saved custom devices in the UI (specs/127 T137): a custom device's card menu has its own
// Save / Save as… / Export… section (a built-in device's has none), Save puts the device in
// the browser's Patch section after Built-in, and a saved copy with other text is offered
// back. --saved-devices [capture dir] also writes the menu and the browser tab.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Nota.App;
using Nota.App.CustomDevices;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;
using Nota.Tests.Browser;

internal static class SavedDeviceChecks
{
    private const string Source = """
        export default device({
          kind: "audio",
          name: "Drive",
          params: { drive: number(2, 1, 8) },
          process(l, r) {
            return [l * drive * 0.25, r * drive * 0.25];
          },
        });
        """;

    internal static void Run(Action<bool, string> check, Action pump, string? captures)
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-saved-devices-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        const string F = Nota.Application.Features.FeatureFlags.Scripting;
        bool was = Nota.Application.Features.FeatureFlags.IsOn(F);
        Nota.Application.Features.FeatureFlags.Override(F, true);
        using var e = new Engine();
        try
        {
            // With Scripting on, every palette command has its handler when the window checks
            // them at start (Import custom device… was bound too late once).
            string? startError = null;
            try { new MainWindow().Close(); }
            catch (InvalidOperationException ex) { startError = ex.Message; }
            check(startError is null, "the main window starts with Scripting on " + (startError ?? ""));

            var track = e.Tracks.AddAudio();
            int eq = track.Devices.AddAudioEffectIndex(0);
            int d = track.Devices.AddAudioEffectIndex(CustomDeviceKinds.Audio);
            e.RenderOffline(new float[256], 128, 48000);
            // The scripts service, by name: the harness stays off Nota.Scripting like the app's views.
            var trust = Activator.CreateInstance(Type.GetType("Nota.Scripting.Trust.TrustStore, Nota.Scripting", true)!, Path.Combine(dir, "trust"))!;
            object svc = Activator.CreateInstance(Type.GetType("Nota.Scripting.Devices.CustomDeviceService, Nota.Scripting", true)!,
                e.CustomDevices, e.Tracks, trust, Path.Combine(dir, "devices"))!;
            var editing = (ICustomDeviceEditing)svc;
            var saved = (ISavedDevices)svc;
            CustomDeviceUi.Use(() => editing, () => e.CustomDevices, () => saved);
            var applied = editing.Apply(track.Id, d, Source, false, 0);
            check(applied.Count == 0, "the test device builds: " + string.Join("; ", applied.Select(p => p.Text)));

            var host = new Window { Width = 320, Height = 240, Content = new Border() };
            host.Show();
            string status = "";
            MenuFlyout Menu(int index)
            {
                var flyout = new MenuFlyout();
                CustomDeviceSaveMenu.Add(flyout, track.Devices, track.Id, index, 0, host, s => status = s);
                return flyout;
            }
            static List<string> Headers(MenuFlyout f) => f.Items.OfType<MenuItem>().Select(m => m.Header?.ToString() ?? "").ToList();

            var custom = Menu(d);
            check(Headers(custom).SequenceEqual(["Save", "Save as…", "Export…"]) && custom.Items[^1] is Separator,
                $"a custom device's card menu has its own Save / Save as… / Export… section ({string.Join(", ", Headers(custom))})");
            check(Menu(eq).Items.Count == 0, "a built-in device's card menu has no such section");

            using var fixture = new BrowserFixture();
            var vm = fixture.Model;
            vm.SavedRows.Source = saved;
            check(!vm.Effects.Any(r => r.IsSaved), "the browser has no Patch section before anything is saved");
            custom.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            pump();
            var groups = vm.Effects.Where(r => r.IsGroup).Select(r => r.Name).ToList();
            check(status.Contains("Drive") && groups.LastOrDefault() == "PATCH" && vm.Effects.Any(r => r.IsSaved && r.Name == "Drive"),
                $"Save puts the device in the browser's Patch section ({string.Join(", ", groups)}; {status})");

            // A rack chain can't load a saved device yet, so it doesn't take a Patch row.
            var savedRow = vm.Effects.First(r => r.IsSaved);
            bool Takes(string name) => (bool)typeof(RackCardView).GetMethod(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .Invoke(null, [savedRow])!;
            check(!Takes("RcIsDevice") && !Takes("IsEffect"), "a rack chain refuses a Patch row instead of adding a blank custom device");

            editing.Apply(track.Id, d, Source.Replace("number(2, 1, 8)", "number(3, 1, 8)"), false, 0);
            check(Headers(Menu(d)).Contains("Use the saved version"), "a device whose saved copy has other text offers the saved version");

            if (captures is not null)
            {
                Directory.CreateDirectory(captures);
                vm.ToggleSection(vm.Effects.First(r => r.IsGroup));   // Built-in folded, so Patch shows
                var view = new BrowserView();
                view.SetViewModel(vm);
                typeof(BrowserView).GetMethod("SelectTab", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(view, [1]);
                var window = new Window { Content = view, Width = 340, Height = 420 };
                window.Show();
                pump();
                using (var frame = window.CaptureRenderedFrame()) frame?.Save(Path.Combine(captures, "saved-devices-browser.png"));
                window.Close();
                var menuHost = new Window { Width = 360, Height = 220, Content = new Border() };
                menuHost.Show();
                var shown = Menu(d);
                shown.ShowAt(menuHost);
                pump();
                using (var frame = menuHost.CaptureRenderedFrame()) frame?.Save(Path.Combine(captures, "saved-devices-menu.png"));
                shown.Hide();
                menuHost.Close();
            }
            host.Close();
        }
        finally
        {
            Nota.Application.Features.FeatureFlags.Override(F, was);
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
}
