// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class PluginAvailabilityTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        var catalog = new FakePluginCatalog(
            "Synth | VST3 | inst | Vendor",
            "synth | VST2 | inst | VENDOR",
            "Synth | VST2 | fx | Vendor",
            "Ambiguous | VST3 | fx | Vendor",
            "Ambiguous | VST3 | fx | Vendor",
            "Ambiguous | VST2 | fx | Vendor",
            "Unknown | VST3 | fx | ?",
            "Unknown | VST2 | fx | ?",
            "Synth | VST2 | inst | Another vendor",
            "Piano | CLAP | inst | Vendor")
        {
            Formats = [new("VST2", "VST2", true), new("AudioUnit", "Audio Unit", false), new("VST3", "VST3", true), new("CLAP", "CLAP", true)],
        };
        var work = Directory.CreateTempSubdirectory("nota-plugin-availability-");
        try
        {
            string path = Path.Combine(work.FullName, "settings.json");
            File.WriteAllText(path, "{}");
            var settings = new SettingsService(path);
            var plugins = new PluginAvailability(catalog, settings);
            var browser = new BrowserViewModel(catalog, new EmptyPresetLibrary(), new FactoryPresetCatalog(), settings, plugins: plugins);
            string vst3 = catalog.Id(0)!;
            string vst2 = catalog.Id(1)!;

            var defaultOrder = plugins.FormatPriority().Select(f => f.Id).ToArray();
            yield return (defaultOrder.SequenceEqual(["VST3", "CLAP", "VST2", "AudioUnit"]),
                $"plugin availability: default priority places CLAP above VST2 and AU ({string.Join(" > ", defaultOrder)})");

            var initial = plugins.ReviewDuplicates();
            yield return (plugins.Entries().Count() == catalog.Count && initial.Count == 1
                && initial[0].Disabled.Id == vst2 && initial[0].Preferred.Id == vst3,
                "plugin availability: old settings enable every entry, review matches exact product not ambiguous candidates");

            var staleChoice = browser.InstrumentTree.Single(e => e.PluginId == vst3);
            plugins.SetEnabled(vst3, false);
            yield return (!browser.InstrumentTree.Any(e => e.PluginId == vst3) && staleChoice.ResolvePluginIndex(plugins) < 0
                && plugins.Entries(includeDisabled: true).Count() == catalog.Count && catalog.IndexOfId(vst3) == 0,
                "plugin availability: disable refreshes browser and stale choice, retaining settings and restoration lookups");
            yield return (plugins.ReviewDuplicates().Count == 0 && !plugins.ApplyDuplicates(initial) && plugins.IsEnabled(vst2),
                "plugin availability: stale proposal cannot disable the only remaining variant");

            plugins.SetEnabled(vst3, true);
            plugins.SetEnabled(catalog.Id(4)!, false);
            plugins.MoveFormat(2, 0);
            var revised = plugins.ReviewDuplicates();
            yield return (browser.InstrumentTree.Any(e => e.PluginId == vst3) && revised.Count == 1
                && revised[0].Disabled.Id == vst3 && revised[0].Preferred.Id == vst2 && plugins.IsEnabled(vst3),
                "plugin availability: change order and preview without changing checkboxes or matching ambiguous formats");

            yield return (plugins.ApplyDuplicates(revised) && !plugins.IsEnabled(vst3) && plugins.IsEnabled(vst2)
                && !plugins.IsEnabled(catalog.Id(4)!) && plugins.ReviewDuplicates().Count == 0,
                "plugin availability: confirmation disables only the reviewed lower-ranked entries");

            var restarted = new PluginAvailability(catalog, new SettingsService(path));
            browser.RefreshPluginCatalog();
            yield return (!restarted.IsEnabled(vst3) && restarted.IsEnabled(vst2)
                && restarted.FormatPriority()[0].Id == "VST2" && !browser.InstrumentTree.Any(e => e.PluginId == vst3),
                "plugin availability: disabled IDs and format priority survive rescanning and settings reload");

            string clap = catalog.Id(9)!;
            bool visible = browser.InstrumentTree.Any(e => e.PluginId == clap);
            plugins.MoveFormat(2, 0);
            plugins.SetEnabled(clap, false);
            var reloaded = new PluginAvailability(catalog, new SettingsService(path));
            yield return (visible && !browser.InstrumentTree.Any(e => e.PluginId == clap)
                && !reloaded.IsEnabled(clap) && reloaded.FormatPriority()[0].Id == "CLAP",
                "plugin availability: CLAP follows the same visibility and priority settings");

            // Whole formats (#306): off hides and isn't scanned, on gives each plug-in its own choice back.
            plugins.SetEnabled(clap, true);
            plugins.SetEnabled(vst3, true);
            var choice = browser.InstrumentTree.Single(e => e.PluginId == clap);
            bool all = plugins.FormatsToScan() is null;
            plugins.SetFormatEnabled("CLAP", false);
            yield return (all && plugins.IsEnabled(clap) && !browser.InstrumentTree.Any(e => e.PluginId == clap) && choice.ResolvePluginIndex(plugins) < 0
                && !plugins.CanInsert(9) && plugins.Entries().All(e => e.Format != "CLAP") && catalog.IndexOfId(clap) == 9,
                "plugin availability: a format that is off is offered nowhere, and saved projects still find its plug-ins");
            yield return (plugins.FormatsToScan()!.Order().SequenceEqual(["AudioUnit", "VST2", "VST3"]) && plugins.FormatPriority().Count == 4,
                "plugin availability: a rescan leaves out the format that is off, and it keeps its place in the order");
            bool pair = plugins.ReviewDuplicates().Count == 1;
            plugins.SetFormatEnabled("VST2", false);
            yield return (pair && plugins.ReviewDuplicates().Count == 0, "plugin availability: duplicates of a format that is off are not reviewed");
            yield return (!new PluginAvailability(catalog, new SettingsService(path)).IsFormatEnabled("CLAP"), "plugin availability: a format stays off after a restart");
            plugins.SetFormatEnabled("VST2", true);
            plugins.SetFormatEnabled("CLAP", true);
            yield return (plugins.FormatsToScan() is null && browser.InstrumentTree.Any(e => e.PluginId == clap) && !plugins.IsEnabled(catalog.Id(4)!),
                "plugin availability: a format turned on again brings its plug-ins back, each with its own choice");
            foreach (var format in catalog.Formats) plugins.SetFormatEnabled(format.Id, false);
            yield return (plugins.FormatsToScan() is { Count: 0 } && !plugins.Entries().Any(), "plugin availability: with every format off nothing is scanned or offered");
        }
        finally { work.Delete(recursive: true); }
    }
}
