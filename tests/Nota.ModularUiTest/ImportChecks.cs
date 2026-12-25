// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Presentation;

internal static class ImportChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        pump();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        object? Call(string name, params object[] args) => typeof(MainWindow).GetMethod(name, flags)!.Invoke(window, args);
        var timeline = window.FindControl<ArrangementView>("Timeline")!;
        var pending = (System.Collections.ICollection)typeof(ArrangementView).GetField("_pendingImports", flags)!.GetValue(timeline)!;
        void Wait(Task task)
        {
            for (var until = DateTime.UtcNow.AddSeconds(30); !task.IsCompleted && DateTime.UtcNow < until;)
            {
                pump();
                Thread.Sleep(5);
            }
            if (!task.IsCompleted) throw new TimeoutException("Import did not finish");
            task.GetAwaiter().GetResult();
            pump();
        }

        var scratch = Directory.CreateTempSubdirectory("nota-import-");
        try
        {
            string midi = Path.Combine(scratch.FullName, "part.mid");
            // Format 0, 96 ticks per beat, one note at tick 48 lasting 96 ticks.
            File.WriteAllBytes(midi, [
                77,84,104,100, 0,0,0,6, 0,0, 0,1, 0,96,
                77,84,114,107, 0,0,0,12, 48,144,60,100, 96,128,60,0, 0,255,47,0]);
            var item = new BrowserItem { Name = "part", Path = midi, Kind = BrowserItemKind.MidiFile };
            var instrument = engine.Tracks.AddInstrument();
            foreach (double beat in new[] { 2.25, 10.25 })
            {
                Call("OnArrangementDrop", item, instrument.Id, beat);
                int index = beat == 2.25 ? 0 : 1;
                check(instrument.Clips.TryGetSnapshot(index, out var clip) && clip.StartBeat == beat && clip.LengthBeats == 4
                    && instrument.Clips.GetNotes(index) is [{ StartBeat: 0.5, LengthBeats: 1 }],
                    $"I1 MIDI drop at {beat} keeps note offset and duration");
            }

            string wav = Path.Combine(scratch.FullName, "take.wav");
            using (var writer = new BinaryWriter(File.Create(wav)))
            {
                const int bytes = 48000 * 2;
                writer.Write("RIFF"u8); writer.Write(36 + bytes); writer.Write("WAVEfmt "u8);
                writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(48000); writer.Write(96000); writer.Write((short)2); writer.Write((short)16);
                writer.Write("data"u8); writer.Write(bytes); writer.Write(new byte[bytes]);
            }
            Task Import(int target) => (Task)Call("ImportAudioInBackgroundAsync", wav, target, 3.5)!;
            var audio = engine.Tracks.AddAudio();
            Wait(Import(audio.Id));
            check(audio.Clips.TryGetSnapshot(0, out var take) && take.StartBeat == 3.5 && pending.Count == 0,
                "I1 Audio lands at the drop beat and clears progress");

            // Replace the graph before pumping the decode continuation.
            var old = Import(-1);
            check(pending.Count == 1, "I2 Import starts with one placeholder");
            engine.Reset();
            var replacement = engine.Tracks.AddAudio();
            Call("RefreshAfterLoad");
            vm.StatusText = "New project";
            Wait(old);
            check(replacement.IsAvailable && !replacement.Clips.TryGetSnapshot(0, out _) && pending.Count == 0
                && vm.StatusText == "New project", $"I2 New project keeps its track and status ({vm.StatusText})");

            int before = engine.Tracks.Count;
            var owned = Import(-1);
            var reused = Import(replacement.Id);
            Wait(Task.WhenAll(owned, reused, (Task)Call("ShutdownImportsAsync")!));
            check(pending.Count == 0 && engine.Tracks.Count == before && replacement.IsAvailable
                && !replacement.Clips.TryGetSnapshot(0, out _), "I2 Shutdown removes only the temporary track and clears progress");
            Call("OnArrangementDrop", item, -1, 0d);
            check(engine.Tracks.Count == before, "I2 Shutdown also rejects new MIDI imports");
        }
        finally
        {
            Call("MarkProjectClean");
            window.Close();
            pump();
            App.Shutdown(App.Services, engine, null);
            scratch.Delete(recursive: true);
        }
    }
}
