// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// P1–P2 (#1247, 015): project edits survive open and save. P1: opening a saved copy
// round-trips its contents. P2: a cancelled or failed save keeps the dirty project.

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Presentation;

internal static class ProjectOpenChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static void Run(Action<bool, string> check, Action pump)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        pump();
        object? Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, args);
        T Await<T>(object? task)
        {
            var t = (Task<T>)task!;
            for (var until = DateTime.UtcNow.AddSeconds(30); !t.IsCompleted && DateTime.UtcNow < until;)
            {
                pump();
                Thread.Sleep(10);
            }
            return t.IsCompleted ? t.Result : throw new TimeoutException("project operation did not finish");
        }
        var pathField = typeof(MainWindow).GetField("_projectPath", Flags)!;
        string? Path() => (string?)pathField.GetValue(window);
        bool Dirty() => (bool)Call("HasUnsavedChanges")!;
        string? Fingerprint() => (string?)Call("CurrentFingerprint");
        // Save As to a place the save panel would have returned.
        var pick = typeof(MainWindow).GetField("_pickProjectPath", Flags)!;
        bool SaveAs(string to)
        {
            pick.SetValue(window, new Func<Task<string?>>(() => Task.FromResult<string?>(to)));
            try { return Await<bool>(Call("DoSaveAsync", true, null)); }
            finally { pick.SetValue(window, null); }
        }
        var scratch = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nota-015-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(scratch);

        // ---- P1: a saved copy opens with the same contents
        // Tempo is left alone: with audio stopped no thread applies tempo commands to the engine.
        var track = engine.Tracks.AddInstrument();
        track.Clips.AddMidi(0, 4);
        track.Name = "Round trip";
        string saved = System.IO.Path.Combine(scratch, "Copy.nota");
        pathField.SetValue(window, saved);
        bool wrote = Await<bool>(Call("DoSaveAsync", false, null));
        string? savedPrint = Fingerprint();
        int savedTracks = engine.Tracks.Count;
        bool cleanAfterSave = !Dirty();
        engine.Tracks.AddAudio();
        bool dirtied = Dirty();
        bool opened = Await<bool>(Call("OpenProjectAsync", saved));
        check(wrote && cleanAfterSave && dirtied && opened && Fingerprint() == savedPrint && engine.Tracks.Count == savedTracks
              && engine.Tracks.Count > 0 && Enumerable.Range(0, engine.Tracks.Count).Any(i => engine.Tracks.At(i)?.Name == "Round trip")
              && !Dirty() && Path() == saved,
            $"P1 Opening a saved copy round-trips its contents (saved {wrote}, opened {opened}, tracks {engine.Tracks.Count}/{savedTracks}, "
            + $"same fingerprint {Fingerprint() == savedPrint}, dirty after open {Dirty()})");

        // ---- P2: a cancelled save keeps the dirty, unnamed project
        engine.Tracks.AddAudio();
        pathField.SetValue(window, null);
        int dirtyTracks = engine.Tracks.Count;
        bool cancelled = !Await<bool>(Call("DoSaveAsync", false, null));
        check(cancelled && Dirty() && Path() is null && engine.Tracks.Count == dirtyTracks,
            $"P2 Cancelling the save panel keeps the dirty project (saved {!cancelled}, dirty {Dirty()}, named {Path() is not null}, tracks {engine.Tracks.Count}/{dirtyTracks})");

        // ---- P2: a failed save keeps the dirty project and its name
        string blocked = System.IO.Path.Combine(scratch, "Blocked.nota");
        File.WriteAllText(blocked, "a file where the bundle folder should go");
        pathField.SetValue(window, blocked);
        bool failed = !Await<bool>(Call("DoSaveAsync", false, null));
        check(failed && Dirty() && Path() == blocked && engine.Tracks.Count == dirtyTracks && File.Exists(blocked),
            $"P2 A failed save keeps the dirty project (saved {!failed}, dirty {Dirty()}, path kept {Path() == blocked}, status \"{vm.StatusText}\")");

        // ---- P2: a failed Save As over another project keeps that project's history
        string other = System.IO.Path.Combine(scratch, "Other.nota");
        pathField.SetValue(window, other);
        bool otherSaved = Await<bool>(Call("DoSaveAsync", false, null));
        string history = System.IO.Path.Combine(other, ".history");
        bool hadHistory = Directory.Exists(history);
        // The other project's manifest can't be replaced (a folder stands where its file goes),
        // so saving over it fails after the save has begun.
        string manifest = System.IO.Path.Combine(other, "project.json");
        File.Delete(manifest);
        Directory.CreateDirectory(manifest);
        pathField.SetValue(window, saved);
        engine.Tracks.AddAudio();   // edits not saved anywhere yet
        bool overFailed = !SaveAs(other);
        check(otherSaved && hadHistory && overFailed && Directory.Exists(history) && Path() == saved && Dirty(),
            $"P2 A failed Save As over another project keeps that project's history (failed {overFailed}, history {(Directory.Exists(history) ? "kept" : hadHistory ? "erased" : "never made")}, "
            + $"still {System.IO.Path.GetFileName(Path())}, dirty {Dirty()})");

        // ---- P2: the same when the project file is written but a sidecar can't be: the MIDI map's
        // file can't be replaced (a folder stands where it goes)
        string sidecarCase = System.IO.Path.Combine(scratch, "Sidecar.nota");
        pathField.SetValue(window, sidecarCase);
        Await<bool>(Call("DoSaveAsync", false, null));
        string sidecarHistory = System.IO.Path.Combine(sidecarCase, ".history");
        bool sidecarHad = Directory.Exists(sidecarHistory);
        string map = System.IO.Path.Combine(sidecarCase, "midimap.json");
        if (File.Exists(map)) File.Delete(map);
        Directory.CreateDirectory(map);
        pathField.SetValue(window, saved);
        engine.Tracks.AddAudio();
        bool sidecarFailed = !SaveAs(sidecarCase);
        check(sidecarHad && sidecarFailed && Directory.Exists(sidecarHistory) && Path() == saved && Dirty(),
            $"P2 A Save As whose sidecar fails keeps the other project's history (failed {sidecarFailed}, history {(Directory.Exists(sidecarHistory) ? "kept" : sidecarHad ? "erased" : "never made")}, "
            + $"still {System.IO.Path.GetFileName(Path())}, dirty {Dirty()})");

        // ---- P2: a Save As over another project that succeeds still replaces that project's history
        var projectHistory = App.Services.GetRequiredService<Nota.Application.IProjectHistory>();
        string replaced = System.IO.Path.Combine(scratch, "Replaced.nota");
        engine.Tracks.AddAudio();
        pathField.SetValue(window, replaced);
        Await<bool>(Call("DoSaveAsync", false, null));
        var oldIds = projectHistory.Read(replaced).Versions.Select(v => v.Id).ToHashSet();
        var ownIds = projectHistory.Read(saved).Versions.Select(v => v.Id).ToHashSet();
        pathField.SetValue(window, saved);
        engine.Tracks.AddAudio();
        bool overWrote = SaveAs(replaced);
        var nowIds = projectHistory.Read(replaced).Versions.Select(v => v.Id).ToList();
        check(overWrote && oldIds.Count > 0 && !nowIds.Any(oldIds.Contains) && ownIds.All(nowIds.Contains) && Path() == replaced && !Dirty(),
            $"P2 A Save As over another project replaces its history with this project's (saved {overWrote}, its old versions left {nowIds.Count(oldIds.Contains)}/{oldIds.Count}, "
            + $"this project's carried {ownIds.Count(nowIds.Contains)}/{ownIds.Count})");

        pathField.SetValue(window, null);
        window.Close();
        pump();
        try { Directory.Delete(scratch, recursive: true); } catch (IOException) { }
    }
}
