// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Device fold (specs/022): the Devices panel's "folded into a strip" flag lives on the engine
// device. It round-trips through the C ABI for audio effects, MIDI effects and the instrument,
// is safe out of range, follows a move and a delete + undo, and survives save/load; a v22
// project opens unfolded. Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --fold`.

using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class DeviceFoldTests
{
    private const int Eq = 0, Utility = 4, Arp = 0;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        using var eng = new Nota.Engine.Engine();
        var devices = eng.Tracks.AddInstrument().Devices;
        int eq = devices.AddAudioEffectIndex(Eq);
        int ut = devices.AddAudioEffectIndex(Utility);
        int arp = devices.AddMidiEffect(Arp);
        yield return (eq == 0 && ut == 1 && arp == 0, "fold: a track with an instrument, two effects and a MIDI effect");
        yield return (!devices.IsDeviceFolded(-1) && !devices.IsDeviceFolded(eq) && !devices.IsDeviceFolded(ut) && !devices.IsMidiEffectFolded(arp),
            "fold: new devices start unfolded");

        devices.SetDeviceFolded(eq, true);
        devices.SetDeviceFolded(-1, true);
        devices.SetMidiEffectFolded(arp, true);
        yield return (devices.IsDeviceFolded(eq) && !devices.IsDeviceFolded(ut) && devices.IsDeviceFolded(-1) && devices.IsMidiEffectFolded(arp),
            "fold: set/get round-trips for an effect, the instrument and a MIDI effect");
        yield return (!devices.IsAudioEffectBypassed(eq) && !devices.IsAudioEffectBypassed(-1) && !devices.IsMidiEffectBypassed(arp), "fold: folding doesn't bypass");
        // The folded instrument strip's switch is the instrument's bypass (#148): it toggles while folded.
        devices.SetAudioEffectBypassed(-1, true);
        bool offFolded = devices.IsAudioEffectBypassed(-1) && devices.IsDeviceFolded(-1);
        devices.SetAudioEffectBypassed(-1, false);
        yield return (offFolded && !devices.IsAudioEffectBypassed(-1) && devices.IsDeviceFolded(-1),
            "fold: a folded instrument switches off and on and stays folded");

        devices.SetDeviceFolded(99, true);
        devices.SetMidiEffectFolded(99, true);
        yield return (!devices.IsDeviceFolded(99) && !devices.IsMidiEffectFolded(99) && eng.Tracks.FindById(9999) is null,
            "fold: out of range is a no-op and reads unfolded");

        // The flag is on the device, so it travels with it.
        devices.MoveAudioEffect(0, 1);
        yield return (!devices.IsDeviceFolded(0) && devices.IsDeviceFolded(1) && devices.GetAudioEffectBuiltinKind(1) == Eq,
            "fold: a moved device keeps its fold");
        devices.RemoveAudioEffectOrThrow(1);
        yield return (devices.AudioEffectCount == 1 && !devices.IsDeviceFolded(0), "fold: delete the folded device");
        yield return (eng.History.Undo() && devices.AudioEffectCount == 2 && devices.IsDeviceFolded(1) && !devices.IsDeviceFolded(0),
            "fold: undoing the delete brings the device back folded");

        // Save/load keeps exactly the folded devices folded.
        string dir = Path.Combine(Path.GetTempPath(), "nota-fold-" + Guid.NewGuid().ToString("N"));
        try
        {
            var doc = ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, dir, eng.Audio);
            using var eng2 = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir), eng2.Project(), dir);
            var restored = eng2.Tracks.At(0)?.Devices;
            yield return (restored is { AudioEffectCount: 2, MidiEffectCount: 1 },
                "fold: the project reopens with its chain");
            yield return (restored is not null && !restored.IsDeviceFolded(0) && restored.IsDeviceFolded(1)
                          && restored.IsDeviceFolded(-1) && restored.IsMidiEffectFolded(0),
                "fold: save/load keeps the effect, instrument and MIDI-effect folds");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }

        // A v22 document has no folds: it migrates past v23 (to the current format) and every
        // device opens unfolded.
        var old = ProjectMigrations.Migrate(new JsonObject { ["formatVersion"] = 22 });
        int migrated = old["formatVersion"]?.GetValue<int>() ?? 0;
        yield return (migrated >= 23 && migrated == ProjectService.CurrentFormatVersion,
            "fold: a v22 project migrates to v23 and on");
        yield return (!new DeviceDto().Folded && !new MidiDeviceDto().Folded && !new InstrumentDto().Folded,
            "fold: absent means unfolded");
    }
}
