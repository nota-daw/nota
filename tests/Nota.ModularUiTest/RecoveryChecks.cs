// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// R2 (#1247, 016): crash recovery. Dismissing the recovery offer leaves the open project
// as it is.

using System.Reflection;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Presentation;

internal static class RecoveryChecks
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
        void Wait(Task t)
        {
            for (var until = DateTime.UtcNow.AddSeconds(30); !t.IsCompleted && DateTime.UtcNow < until;)
            {
                pump();
                Thread.Sleep(10);
            }
            if (!t.IsCompleted) throw new TimeoutException("project operation did not finish");
        }
        var pathField = typeof(MainWindow).GetField("_projectPath", Flags)!;
        var opens = typeof(MainWindow).GetField("_warpBuildGen", Flags)!;   // bumped by every project load
        string? Fingerprint() => (string?)Call("CurrentFingerprint");
        var history = App.Services.GetRequiredService<IProjectHistory>();
        var scratch = Path.Combine(Path.GetTempPath(), "nota-016-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(scratch);

        string bundle = Path.Combine(scratch, "Song.nota");
        pathField.SetValue(window, bundle);
        engine.Tracks.AddInstrument().Name = "First";
        Wait((Task)Call("DoSaveAsync", false, null)!);

        // ---- R2: dismissing the recovery offer leaves the open project as it is
        string snapshot = Path.Combine(scratch, "Snapshot.nota");
        var project = App.Services.GetRequiredService<IProjectStore>();
        project.Save((TransportState)Call("TransportSnapshot")!, snapshot);   // a crash snapshot elsewhere
        engine.Tracks.AddAudio().Name = "Unsaved";
        string? openPrint = Fingerprint();
        string? openPath = (string?)pathField.GetValue(window);
        int beforeOffer = (int)opens.GetValue(window)!;
        var offer = (Task)Call("OfferRecoveryDialogAsync", new RecoveryInfo(snapshot, bundle, DateTime.Now.ToString("o")))!;
        Window? dialog = null;
        for (var until = DateTime.UtcNow.AddSeconds(10); dialog is null && DateTime.UtcNow < until;)
        {
            pump();
            dialog = window.OwnedWindows.OfType<ConfirmWindow>().FirstOrDefault();
        }
        dialog?.Close(false);   // Discard
        Wait(offer);
        check(dialog is not null && Fingerprint() == openPrint && (string?)pathField.GetValue(window) == openPath
              && (int)opens.GetValue(window)! == beforeOffer,
            $"R2 Dismissing recovery leaves the current project unchanged (offered {dialog is not null}, same contents {Fingerprint() == openPrint}, "
            + $"same path {(string?)pathField.GetValue(window) == openPath}, loads {(int)opens.GetValue(window)! - beforeOffer})");

        pathField.SetValue(window, null);
        window.Close();
        pump();
        try { Directory.Delete(scratch, recursive: true); } catch (IOException) { }
    }
}
