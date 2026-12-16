// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Saved custom devices (specs/127 T137, contracts/device-file.md): Save keeps a device under
// its name and replaces that copy, Save as renames the device (one undo step) and keeps a new
// one, a saved device goes on another track and plays the same, an imported device stays off
// until allowed, and files that are not device files are refused with the reason.

using Nota.Application;
using Nota.Application.Patches;
using Nota.Engine;
using Nota.Scripting.Devices;
using Nota.Scripting.Library;
using Nota.Scripting.Trust;

namespace Nota.SmokeTest;

internal static class DeviceLibraryTests
{
    private const string Half = """
        export default device({
          kind: "audio",
          name: "Half",
          process(l, r) {
            return [l * 0.5, r * 0.5];
          },
        });
        """;

    public static IEnumerable<(bool, string)> Run(string dir)
    {
        // Names in a source: a script's name:, added when it has none, and a patch's.
        yield return (DeviceNames.Of(Half) == "Half" && DeviceNames.Of(DeviceNames.With(Half, "Soft \"half\"")) == "Soft \"half\"",
            "a script's name is read and replaced (quotes kept)");
        string unnamed = Half.ReplaceLineEndings("\n").Replace("  name: \"Half\",\n", "", StringComparison.Ordinal);   // CRLF on a Windows checkout
        string named = DeviceNames.With(unnamed, "Given");
        yield return (DeviceNames.Of(unnamed) == "" && DeviceNames.Of(named) == "Given" && named.Contains("process(l, r)", StringComparison.Ordinal),
            "a script without a name gets one, the rest kept: " + named.Split('\n')[1]);
        var patch = new PatchDocument("audioEffect", "Wired");
        yield return (DeviceNames.Of(DeviceNames.With(patch.ToJson(), "Rewired")) == "Rewired", "a patch's name is replaced");
        yield return (DeviceNames.Clean(" a\nb\t" + new string('x', 80)).Length == DeviceNames.MaxLength, "a name is one line of at most 64 characters");

        var (e, t, d) = CustomDeviceTests.Make(dir);
        using var _ = e;
        string devices = Path.Combine(dir, "devices-lib");
        var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-lib")), devices);
        int changes = 0;
        svc.SavedChanged += () => changes++;
        svc.Apply(t, d, Half);

        // Save, then Save again: one saved device, the same id, the newer source.
        var first = svc.Save(t, d, 0);
        string louder = Half.Replace("0.5", "0.75", StringComparison.Ordinal);
        svc.Apply(t, d, louder);
        var second = svc.Save(t, d, 0);
        yield return (first is { Name: "Half", Kind: 0 } && second?.Id == first.Id && svc.Saved().Count == 1 && changes == 2
            && svc.SavedLibrary!.Find(first.Id)?.Source == louder,
            $"Save keeps the device under its name; saving again replaces that copy ({svc.Saved().Count} saved)");

        // Save as: the device is renamed (one undo step) and a second saved device appears.
        var copy = svc.SaveAs(t, d, 0, "Three quarters");
        yield return (copy is { Name: "Three quarters" } && copy.Id != first.Id && svc.Saved().Count == 2
            && svc.DeviceName(t, d, 0) == "Three quarters",
            "Save as renames the device and keeps it as a new saved device");
        e.History.Undo();
        svc.Sync();
        yield return (svc.DeviceName(t, d, 0) == "Half" && svc.Saved().Count == 2, "Undo takes the rename back; the saved copy stays");

        // Save as renames this device only: another device running the same text keeps its name.
        var twinTrack = e.Tracks.AddAudio();
        int tw = twinTrack.Devices.AddAudioEffectIndex(CustomDeviceKinds.Audio);
        svc.Apply(twinTrack.Id, tw, svc.SourceOf(t, d)!);
        string nameBefore = svc.DeviceName(t, d, 0);
        var renamedCopy = svc.SaveAs(twinTrack.Id, tw, 0, "Twin");
        yield return (renamedCopy is { Name: "Twin" } && svc.DeviceName(twinTrack.Id, tw, 0) == "Twin" && svc.DeviceName(t, d, 0) == nameBefore
                      && e.CustomDevices.GetFingerprint(twinTrack.Id, tw) != e.CustomDevices.GetFingerprint(t, d),
            $"Save as renames only its own device ({svc.DeviceName(t, d, 0)} stays)");
        svc.Delete(renamedCopy!.Id);

        // The saved copy differs from the device (Save as saved the renamed text, Undo took the
        // name back; louder is saved under "Half"): offered, and Use the saved version takes it.
        svc.Apply(t, d, Half);
        bool differs = svc.SavedDiffers(t, d, 0);
        bool used = svc.UseSaved(t, d, 0);
        yield return (differs && used && svc.SourceOf(t, d) == louder && !svc.SavedDiffers(t, d, 0),
            "a device whose saved copy has other text offers it; Use the saved version takes it");

        // A saved device on another track plays the same.
        var other = e.Tracks.AddAudio();
        int od = other.Devices.AddAudioEffectIndex(CustomDeviceKinds.Audio);
        bool loaded = svc.Load(other.Id, od, 0, copy!.Id);
        yield return (loaded && svc.DeviceName(other.Id, od, 0) == "Three quarters" && !svc.NeedsTrust(other.Id, od, 0),
            "a saved device goes on another track, allowed (it was made here)");
        yield return (!svc.Load(other.Id, od, CustomDeviceKinds.MidiChain, copy.Id), "a saved audio effect does not go on the MIDI chain");

        // The browser: a Patch section after Built-in on the audio-effect tab, none on the others.
        const string F = Nota.Application.Features.FeatureFlags.Scripting;
        bool was = Nota.Application.Features.FeatureFlags.IsOn(F);
        Nota.Application.Features.FeatureFlags.Override(F, true);
        try
        {
            var vm = new Nota.Presentation.BrowserViewModel(new EmptyPluginCatalog(), new EmptyPresetLibrary(), new Nota.Infrastructure.FactoryPresetCatalog());
            vm.SavedRows.Source = svc;
            var groups = vm.Effects.Where(r => r.IsGroup).Select(r => r.Name).ToList();
            var rows = vm.Effects.SkipWhile(r => !(r.IsGroup && r.Name == "PATCH")).Skip(1).Where(r => r.Depth == 0).Select(r => r.Name).ToList();
            yield return (groups.SequenceEqual(["BUILT-IN", "PATCH"]) && rows.SequenceEqual(["Half", "Three quarters"])
                          && !vm.Instruments.Any(r => r.IsSaved) && !vm.MidiEffects.Any(r => r.IsSaved),
                $"the browser lists saved devices in a Patch section after Built-in, on their kind's tab ({string.Join(", ", groups)}: {string.Join(", ", rows)})");

            // Adding a Patch row from the browser makes a custom device with the saved source.
            var row = vm.Effects.First(r => r.IsSaved && r.Name == "Three quarters");
            var insert = new Nota.Presentation.DeviceInsertService(e.Tracks, e.Mixer, e.History, new Nota.Infrastructure.FactoryPresetCatalog(), null, null, saved: svc);
            var target = e.Tracks.AddAudio();
            var added = insert.RouteToTrack(row, target.Id);
            int at = target.Devices.AudioEffectCount - 1;
            yield return (added.Ok && target.Devices.GetAudioEffectBuiltinKind(at) == CustomDeviceKinds.Audio && svc.DeviceName(target.Id, at, 0) == "Three quarters",
                "a Patch row added from the browser is a custom device with its saved source");
            int before = vm.Effects.Count(r => r.IsSaved);
            svc.Delete(row.SavedId);
            yield return (vm.Effects.Count(r => r.IsSaved) == before - 1, "deleting a saved device takes its row out of the browser");
            copy = svc.Save(target.Id, at, 0);   // back, for the export below

            // A saved device that doesn't build changes nothing: no effect added, none replaced.
            string brokenFile = Path.Combine(dir, "broken" + DeviceLibrary.Extension);
            File.WriteAllText(brokenFile, DeviceLibrary.ToJson(new LibraryDevice(Guid.NewGuid(), 0, "Broken",
                Half.Replace("l * 0.5", "nowhere * 0.5", StringComparison.Ordinal).Replace("\"Half\"", "\"Broken\"", StringComparison.Ordinal))));
            var (brokenInfo, _) = svc.Import(brokenFile);
            int effects = target.Devices.AudioEffectCount;
            var refused = insert.RouteToTrack(Nota.Presentation.SavedDeviceRows.Row(brokenInfo!), target.Id);
            yield return (!svc.Loads(brokenInfo!.Id) && !refused.Ok && target.Devices.AudioEffectCount == effects,
                "a saved device that doesn't build is refused before the track changes");
            svc.Delete(brokenInfo.Id);
        }
        finally { Nota.Application.Features.FeatureFlags.Override(F, was); }

        // A saved version the engine refuses (a 10 s buffer is over its memory limit) leaves the
        // device as it was: its old program, still running.
        string bigFile = Path.Combine(dir, "big" + DeviceLibrary.Extension);
        File.WriteAllText(bigFile, DeviceLibrary.ToJson(new LibraryDevice(Guid.NewGuid(), 0, "Big",
            Half.Replace("export default", "const big = buffer(10, 1);\nexport default", StringComparison.Ordinal).Replace("\"Half\"", "\"Big\"", StringComparison.Ordinal))));
        var (big, _) = svc.Import(bigFile);
        string running = svc.SourceOf(t, d)!;
        bool bigLoaded = svc.Load(t, d, 0, big!.Id);
        yield return (!bigLoaded && svc.SourceOf(t, d) == running && !svc.NeedsTrust(t, d, 0)
                      && e.CustomDevices.GetFault(t, d).State != CustomFaultState.Untrusted,
            $"a saved version the engine refuses keeps the device's old program running ({e.CustomDevices.GetFault(t, d).State})");
        svc.Delete(big.Id);

        // A data folder that refuses the write saves nothing, and says so instead of throwing.
        string blocked = Path.Combine(dir, "devices-blocked");
        Directory.CreateDirectory(blocked);
        File.WriteAllText(Path.Combine(blocked, "library"), "a file where the folder goes");
        var refusing = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-blocked")), blocked);
        var (noImport, importError) = refusing.Import(bigFile);
        yield return (refusing.Save(t, d, 0) is null && noImport is null && importError is { Length: > 0 },
            $"a write the data folder refuses returns no saved device and a reason ({importError})");

        // Export, then import into another Nota: listed, but off until allowed.
        string file = Path.Combine(dir, "three-quarters" + DeviceLibrary.Extension);
        yield return (svc.Export(copy.Id, file) is null && File.Exists(file), "Export writes one device file");
        var stranger = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-stranger")),
            Path.Combine(dir, "devices-stranger"));
        var (imported, why) = stranger.Import(file);
        yield return (imported is { Name: "Three quarters" } && why is null && stranger.Saved().Count == 1, "Import adds it to the other Nota's library");
        var third = e.Tracks.AddAudio();
        int td = third.Devices.AddAudioEffectIndex(CustomDeviceKinds.Audio);
        stranger.Load(third.Id, td, 0, imported!.Id);
        yield return (stranger.NeedsTrust(third.Id, td, 0) && e.CustomDevices.GetFault(third.Id, td).State == CustomFaultState.Untrusted,
            "an imported device stays off until the user allows it");
        var (again, _) = stranger.Import(file);
        yield return (again is not null && again.Id != imported.Id && stranger.Saved().Count == 2, "importing the same file twice keeps both, with their own ids");

        // Save as on a device that was never allowed: renamed and saved, still off until allowed;
        // a name another saved device has gets a number instead of replacing that one.
        var renamed = stranger.SaveAs(third.Id, td, 0, "Three quarters");
        yield return (renamed is { Name: "Three quarters 2" } && stranger.Saved().Count == 3
                      && stranger.SavedLibrary!.Find(imported.Id)?.Name == "Three quarters"
                      && stranger.NeedsTrust(third.Id, td, 0) && e.CustomDevices.GetFault(third.Id, td).State == CustomFaultState.Untrusted,
            $"Save as allows nothing and never replaces another saved copy ({renamed?.Name})");

        // Files that are not device files.
        string bad = Path.Combine(dir, "bad" + DeviceLibrary.Extension);
        File.WriteAllText(bad, "{ \"format\": \"nota.device\", \"formatVersion\": 9, \"id\": \"" + Guid.NewGuid() + "\", \"kind\": \"audioEffect\", \"source\": \"x\" }");
        var (none, newer) = stranger.Import(bad);
        File.WriteAllText(bad, "not json");
        var (none2, notOne) = stranger.Import(bad);
        string wrongKind = DeviceLibrary.ToJson(new LibraryDevice(Guid.NewGuid(), 1, "Mislabelled", Half));
        var (none3, mismatch) = DeviceLibrary.Read(wrongKind);
        var (none4, typed) = DeviceLibrary.Read("{ \"format\": 123 }");
        var (none5, typed2) = DeviceLibrary.Read("{ \"format\": \"nota.device\", \"formatVersion\": 1, \"id\": \"" + Guid.NewGuid() + "\", \"kind\": \"audioEffect\", \"source\": 5 }");
        var (none6, typed3) = ScriptExchange.Read("{ \"format\": [1], \"name\": {} }");
        var (none7, effectSamples) = DeviceLibrary.Read(DeviceLibrary.ToJson(new LibraryDevice(Guid.NewGuid(), 0, "Half", Half, Samples: [new string('a', 64)])));
        yield return (none7 is null && effectSamples is not null, "an effect file that names samples is refused (only an instrument has them)");
        var (none8, emptyId) = DeviceLibrary.Read(DeviceLibrary.ToJson(new LibraryDevice(Guid.Empty, 0, "Half", Half)));
        yield return (none8 is null && emptyId is not null, "a device file with an empty id is refused (the browser reads it as not saved)");
        yield return (none4 is null && typed is not null && none5 is null && typed2 is not null && none6 is null && typed3 is not null,
            "a field of the wrong type refuses the file with a reason instead of throwing");
        yield return (none is null && newer!.Contains('9') && none2 is null && notOne is not null && none3 is null && mismatch is not null,
            $"a newer format, a file that is not one and a kind that does not match its source are refused ({newer} | {mismatch})");
    }
}
