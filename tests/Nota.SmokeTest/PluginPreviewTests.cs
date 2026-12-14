// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Plug-in card preview (specs/046): the picture of a plug-in's window lives on the engine
// device. Only hosted plug-ins capture one (CI has none, so that part is checked by hand), but
// the storage is the device's, so built-ins exercise it here: the C ABI round trip, the serial,
// clearing and bad input, a move / duplicate / copy-paste / duplicated track carrying it,
// save/load, and a device grouped into a rack keeping it through the rack's blob (a duplicated
// rack, a reopened project); a v26 project opens without previews. Also runnable alone:
// `dotnet run --project tests/Nota.SmokeTest -- --preview`.

using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class PluginPreviewTests
{
    private const int Eq = 0, Utility = 4;

    // Not a real JPEG: the engine stores bytes and never decodes them.
    private static byte[] Blob(byte seed, int n = 3000)
    {
        var b = new byte[n];
        for (int i = 0; i < n; i++) b[i] = (byte)(seed + i * 7);
        return b;
    }

    private static bool Same(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);

    public static IEnumerable<(bool ok, string label)> Run()
    {
        using var eng = new Nota.Engine.Engine();
        int t = eng.Tracks.AddInstrument().Id;
        int eq = eng.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Eq) ?? -1, ut = eng.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Utility) ?? -1;
        yield return (eq == 0 && ut == 1, "preview: a track with an instrument and two effects");
        yield return ((eng.Tracks.FindById(t)?.Devices.GetPluginPreview(eq) ?? []).Length == 0 && (eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(eq) ?? 0) == 0
                      && (eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(-1) ?? 0) == 0,
            "preview: new devices have none (serial 0)");

        var a = Blob(1);
        bool setA = eng.Tracks.FindById(t)?.Devices.SetPluginPreview(eq, a) ?? false;
        int sa = eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(eq) ?? 0;
        yield return (setA && sa > 0 && Same(eng.Tracks.FindById(t)?.Devices.GetPluginPreview(eq) ?? [], a) && (eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(ut) ?? 0) == 0,
            "preview: set/get round-trips on one effect only");
        var b = Blob(2, 5000);
        eng.Tracks.FindById(t)?.Devices.SetPluginPreview(eq, b);
        int sb = eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(eq) ?? 0;
        yield return (sb > 0 && sb != sa && Same(eng.Tracks.FindById(t)?.Devices.GetPluginPreview(eq) ?? [], b), "preview: a new picture gets a new serial");
        var i1 = Blob(3);
        yield return ((eng.Tracks.FindById(t)?.Devices.SetPluginPreview(-1, i1) ?? false) && Same(eng.Tracks.FindById(t)?.Devices.GetPluginPreview(-1) ?? [], i1) && (eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(-1) ?? 0) > 0,
            "preview: the instrument holds one too");

        yield return (!(eng.Tracks.FindById(t)?.Devices.SetPluginPreview(99, a) ?? false) && !(eng.Tracks.FindById(9999)?.Devices.SetPluginPreview(0, a) ?? false)
                      && (eng.Tracks.FindById(t)?.Devices.GetPluginPreview(99) ?? []).Length == 0 && (eng.Tracks.FindById(9999)?.Devices.GetPluginPreviewSerial(0) ?? 0) == 0,
            "preview: an unknown device is refused and reads none");
        yield return (!(eng.Tracks.FindById(t)?.Devices.SetPluginPreview(ut, new byte[4 * 1024 * 1024 + 1]) ?? false) && (eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(ut) ?? 0) == 0,
            "preview: over 4 MB is refused");

        // It's on the device, so it travels with it.
        eng.Tracks.FindById(t)!.Devices.MoveAudioEffect(0, 1);
        yield return ((eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(0) ?? 0) == 0 && (eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(1) ?? 0) == sb && (eng.Tracks.FindById(t)?.Devices.GetAudioEffectBuiltinKind(1) ?? -1) == Eq,
            "preview: a moved device keeps its picture");
        int dup = eng.Tracks.FindById(t)?.Devices.DuplicateAudioEffect(1) ?? -1;
        yield return (dup == 2 && Same(eng.Tracks.FindById(t)?.Devices.GetPluginPreview(dup) ?? [], b) && (eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(dup) ?? 0) == sb,
            "preview: a duplicate shares the picture");
        int t2 = eng.Tracks.AddAudio().Id;
        int pasted = eng.Tracks.FindById(t)?.Devices.CopyAudioEffect(1) ?? false ? eng.Tracks.FindById(t2)?.Devices.PasteAudioEffect(-1) ?? -1 : -1;
        yield return (pasted == 0 && Same(eng.Tracks.FindById(t2)?.Devices.GetPluginPreview(pasted) ?? [], b), "preview: copy/paste onto another track carries it");
        int t3 = eng.Tracks.Duplicate(eng.Tracks.FindById(t)!)?.Id ?? -1;
        yield return (t3 > 0 && Same(eng.Tracks.FindById(t3)?.Devices.GetPluginPreview(1) ?? [], b), "preview: a duplicated track's devices keep theirs");
        eng.Tracks.FindById(t)!.Devices.RemoveAudioEffectOrThrow(2);
        yield return (eng.History.Undo() && Same(eng.Tracks.FindById(t)?.Devices.GetPluginPreview(2) ?? [], b), "preview: undoing a delete brings the picture back");

        eng.Tracks.FindById(t)?.Devices.SetPluginPreview(2, Array.Empty<byte>());
        yield return ((eng.Tracks.FindById(t)?.Devices.GetPluginPreview(2) ?? []).Length == 0 && (eng.Tracks.FindById(t)?.Devices.GetPluginPreviewSerial(2) ?? 0) == 0 && Same(eng.Tracks.FindById(t)?.Devices.GetPluginPreview(1) ?? [], b),
            "preview: empty clears it (the shared copy elsewhere stays)");

        // Save/load keeps each device's picture.
        string dir = Path.Combine(Path.GetTempPath(), "nota-preview-" + Guid.NewGuid().ToString("N"));
        try
        {
            var doc = ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, dir, eng.Audio);
            using var eng2 = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir), eng2.Project(), dir);
            int r = -1;
            for (int i = 0; i < eng2.Tracks.Count && r < 0; i++)
                if (eng2.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == Nota.Engine.TrackKind.Instrument) r = ti.Id;
            yield return (r > 0 && (eng2.Tracks.FindById(r)?.Devices.AudioEffectCount ?? 0) == 3, "preview: the project reopens with its chain");
            yield return (r > 0 && (eng2.Tracks.FindById(r)?.Devices.GetPluginPreviewSerial(0) ?? 0) == 0 && Same(eng2.Tracks.FindById(r)?.Devices.GetPluginPreview(1) ?? [], b)
                          && (eng2.Tracks.FindById(r)?.Devices.GetPluginPreviewSerial(2) ?? 0) == 0 && Same(eng2.Tracks.FindById(r)?.Devices.GetPluginPreview(-1) ?? [], i1),
                "preview: save/load keeps exactly the pictures there were");

            // A picture that can't be read is decoration lost, not a project that won't open.
            if (!OperatingSystem.IsWindows())
            {
                var rels = doc.Tracks.SelectMany(tr => tr.Devices.Select(d => d.Preview).Append(tr.Instrument?.Preview))
                                     .OfType<string>().Distinct().ToList();
                foreach (var rel in rels) File.SetUnixFileMode(Path.Combine(dir, rel), UnixFileMode.None);
                bool opened; int r3 = -1; bool plain = false;
                try
                {
                    using var eng3 = new Nota.Engine.Engine();
                    ProjectService.Apply(ProjectService.Load(dir), eng3.Project(), dir);
                    for (int i = 0; i < eng3.Tracks.Count && r3 < 0; i++)
                        if (eng3.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == Nota.Engine.TrackKind.Instrument) r3 = ti.Id;
                    // Root reads a mode-000 file anyway; then the pictures are simply back.
                    plain = Environment.UserName == "root"
                            || ((eng3.Tracks.FindById(r3)?.Devices.GetPluginPreviewSerial(1) ?? 0) == 0 && (eng3.Tracks.FindById(r3)?.Devices.GetPluginPreviewSerial(-1) ?? 0) == 0);
                    opened = r3 > 0 && (eng3.Tracks.FindById(r3)?.Devices.AudioEffectCount ?? 0) == 3;
                }
                catch (Exception) { opened = false; }
                foreach (var rel in rels) File.SetUnixFileMode(Path.Combine(dir, rel), UnixFileMode.UserRead | UnixFileMode.UserWrite);
                yield return (rels.Count == 2 && opened && plain, "preview: unreadable pictures leave the cards plain and the project opens");
            }
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }

        // Grouped into a rack, a device's picture rides the rack's blob: a duplicated rack and a
        // saved and reopened one both give it back on ungroup.
        using (var re = new Nota.Engine.Engine())
        {
            int rt = re.Tracks.AddAudio().Id;
            int rEq = re.Tracks.FindById(rt)?.Devices.AddAudioEffectIndex(Eq) ?? -1;
            re.Tracks.FindById(rt)?.Devices.SetPluginPreview(rEq, b);
            bool wrapped = (re.Tracks.FindById(rt)?.Devices.WrapInRack(rEq) ?? -1) >= 0 && (re.Tracks.FindById(rt)?.Devices.GetAudioEffectBuiltinKind(0) ?? -1) != Eq;
            var transport = new TransportState(120, 1, false, false);
            var store = re.ProjectStore();
            byte[] previousState = re.Tracks.FindById(rt)?.Devices.GetPluginState(0) ?? [];
            string saved = store.Fingerprint(transport);
            bool refreshed = re.Tracks.FindById(rt)!.Devices.UngroupRack((int)DeviceFamily.Audio, 0, out _) >= 0
                             && (re.Tracks.FindById(rt)?.Devices.SetPluginPreview(0, a) ?? false)
                             && (re.Tracks.FindById(rt)?.Devices.WrapInRack(0) ?? -1) >= 0;
            yield return (refreshed && !Same(re.Tracks.FindById(rt)?.Devices.GetPluginState(0) ?? [], previousState)
                          && store.Fingerprint(transport) == saved,
                "fingerprint: refreshing only a rack child's editor picture leaves the project clean");
            float oldValue = re.Tracks.FindById(rt)?.Devices.EffectRackAt(0)?.GetChainDeviceParameter(0, 0, 0) ?? 0;
            float maxValue = re.Tracks.FindById(rt)?.Devices.EffectRackAt(0)?.GetChainDeviceParameterMax(0, 0, 0) ?? 1f;
            float newValue = oldValue == maxValue ? re.Tracks.FindById(rt)?.Devices.EffectRackAt(0)?.GetChainDeviceParameterMin(0, 0, 0) ?? 0 : maxValue;
            re.Tracks.FindById(rt)?.Devices.EffectRackAt(0)?.SetChainDeviceParameter(0, 0, 0, newValue);
            yield return (store.Fingerprint(transport) != saved,
                "fingerprint: a rack child's settings still make the project dirty");
            re.Tracks.FindById(rt)!.Devices.SetPluginState(0, previousState);
            int copy = re.Tracks.FindById(rt)?.Devices.DuplicateAudioEffect(0) ?? -1;
            bool dupBack = copy == 1 && re.Tracks.FindById(rt)!.Devices.UngroupRack((int)DeviceFamily.Audio, 1, out _) >= 0
                           && (re.Tracks.FindById(rt)?.Devices.GetAudioEffectBuiltinKind(1) ?? -1) == Eq && Same(re.Tracks.FindById(rt)?.Devices.GetPluginPreview(1) ?? [], b);
            yield return (wrapped && dupBack, "preview: a duplicated rack's device gives its picture back on ungroup");
            re.Tracks.FindById(rt)!.Devices.RemoveAudioEffectOrThrow(1);

            string rdir = Path.Combine(Path.GetTempPath(), "nota-preview-rack-" + Guid.NewGuid().ToString("N"));
            try
            {
                var doc = ProjectService.Capture(re.Project(), new TransportState(120, 1, false, false), new List<string>());
                ProjectService.Save(doc, rdir, re.Audio);
                using var re2 = new Nota.Engine.Engine();
                ProjectService.Apply(ProjectService.Load(rdir), re2.Project(), rdir);
                int rt2 = -1;
                for (int i = 0; i < re2.Tracks.Count && rt2 < 0; i++)
                    if (re2.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind != Nota.Engine.TrackKind.Instrument && (re2.Tracks.FindById(ti.Id)?.Devices.AudioEffectCount ?? 0) == 1) rt2 = ti.Id;
                bool back = rt2 > 0 && re2.Tracks.FindById(rt2)!.Devices.UngroupRack((int)DeviceFamily.Audio, 0, out _) >= 0
                            && (re2.Tracks.FindById(rt2)?.Devices.GetAudioEffectBuiltinKind(0) ?? -1) == Eq && Same(re2.Tracks.FindById(rt2)?.Devices.GetPluginPreview(0) ?? [], b);
                yield return (back, "preview: a saved and reopened rack's device gives its picture back on ungroup");
            }
            finally
            {
                try { if (Directory.Exists(rdir)) Directory.Delete(rdir, recursive: true); } catch (IOException) { }
            }
        }

        var old = ProjectMigrations.Migrate(new JsonObject { ["formatVersion"] = 26 });
        yield return ((old["formatVersion"]?.GetValue<int>() ?? 0) == ProjectService.CurrentFormatVersion
                      && ProjectService.CurrentFormatVersion >= 27 && new DeviceDto().Preview is null && new InstrumentDto().Preview is null,
            "preview: a v26 project migrates and opens with none");
    }
}
