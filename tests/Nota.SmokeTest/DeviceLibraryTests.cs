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
        string unnamed = Half.Replace("  name: \"Half\",\n", "", StringComparison.Ordinal);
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

        // A saved device on another track plays the same.
        var other = e.Tracks.AddAudio();
        int od = other.Devices.AddAudioEffectIndex(CustomDeviceKinds.Audio);
        bool loaded = svc.Load(other.Id, od, 0, copy!.Id);
        yield return (loaded && svc.DeviceName(other.Id, od, 0) == "Three quarters" && !svc.NeedsTrust(other.Id, od, 0),
            "a saved device goes on another track, allowed (it was made here)");
        yield return (!svc.Load(other.Id, od, CustomDeviceKinds.MidiChain, copy.Id), "a saved audio effect does not go on the MIDI chain");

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

        // Files that are not device files.
        string bad = Path.Combine(dir, "bad" + DeviceLibrary.Extension);
        File.WriteAllText(bad, "{ \"format\": \"nota.device\", \"formatVersion\": 9, \"id\": \"" + Guid.NewGuid() + "\", \"kind\": \"audioEffect\", \"source\": \"x\" }");
        var (none, newer) = stranger.Import(bad);
        File.WriteAllText(bad, "not json");
        var (none2, notOne) = stranger.Import(bad);
        string wrongKind = DeviceLibrary.ToJson(new LibraryDevice(Guid.NewGuid(), 1, "Mislabelled", Half));
        var (none3, mismatch) = DeviceLibrary.Read(wrongKind);
        yield return (none is null && newer!.Contains('9') && none2 is null && notOne is not null && none3 is null && mismatch is not null,
            $"a newer format, a file that is not one and a kind that does not match its source are refused ({newer} | {mismatch})");
    }
}
