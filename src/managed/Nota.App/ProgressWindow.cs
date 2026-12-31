// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Progress reporting for long operations. Two surfaces share one report type:
//   • ProgressWindow — a modal dialog for UI-blocking work (export, MIDI convert).
//   • the status bar's background strip — for work the user can keep playing over
//     (see MainWindow.RunBackgroundAsync + the StatusBar in MainWindow.axaml).
// Both consume ProgressReport through IProgress<ProgressReport>, so an operation is
// written once and can be surfaced either way.

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>One progress tick. <see cref="Fraction"/> is 0..1, or &lt; 0 for an
/// indeterminate state (the phase length isn't known yet). <see cref="Message"/> is the
/// label shown next to the bar.</summary>
public readonly record struct ProgressReport(double Fraction, string Message)
{
    public static ProgressReport Indeterminate(string message) => new(-1.0, message);
    public static ProgressReport At(double fraction, string message) => new(fraction, message);
}

/// <summary>Modal progress dialog for operations that take over the engine / block the UI
/// (export, MIDI conversion). A label over a thin bar, in the shared window chrome. Drive it
/// through <see cref="RunAsync"/>, which shows it for the lifetime of a unit of work.</summary>
public sealed class ProgressWindow : NotaWindow
{
    private readonly TextBlock _label;
    private readonly ProgressBar _bar;
    private readonly CancellationTokenSource? _cancel;
    private readonly Button? _stop;

    public ProgressWindow(string title, string initial, CancellationTokenSource? cancel = null)
    {
        _cancel = cancel;
        Title = title;
        CanResize = false;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Height;
        Width = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _label = new TextBlock
        {
            Text = initial,
            Foreground = Brush("Brush.TextPrimary"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Height = 4,
            IsIndeterminate = true,
            Foreground = Brush("Brush.Accent"),
            Background = Brush("Brush.BorderDefault"),
        };
        var body = new StackPanel { Spacing = 14, Margin = new Thickness(20) };
        body.Children.Add(_label);
        body.Children.Add(_bar);
        if (cancel is not null)
        {
            var stop = new Button { Content = Loc.T("common.cancel"), Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Right };
            stop.Click += (_, _) => CancelWork();
            body.Children.Add(_stop = stop);
        }
        SetBody(body);
    }

    /// <summary>Apply a report to the bar/label. Safe to call from any thread.</summary>
    public void Report(ProgressReport r)
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(() => Report(r)); return; }
        if (_cancel?.IsCancellationRequested == true) return;   // keep "Cancelling…" up
        if (!string.IsNullOrEmpty(r.Message)) _label.Text = r.Message;
        if (r.Fraction < 0.0) _bar.IsIndeterminate = true;
        else { _bar.IsIndeterminate = false; _bar.Value = Math.Clamp(r.Fraction, 0.0, 1.0) * 100.0; }
    }

    /// <summary>Show a modal progress dialog over <paramref name="owner"/> for the duration of
    /// <paramref name="work"/>, which reports through the supplied progress sink. The dialog
    /// closes when the work finishes; an exception from the work propagates after it closes.</summary>
    public static async Task RunAsync(Window owner, string title, string initial,
                                      Func<IProgress<ProgressReport>, Task> work)
    {
        await Over(owner, new ProgressWindow(title, initial), work);
    }

    /// <summary><see cref="RunAsync(Window, string, string, Func{IProgress{ProgressReport}, Task})"/>
    /// with a Cancel button: <paramref name="work"/> gets a token that Cancel trips. A cancelled
    /// run returns false (the work's <see cref="OperationCanceledException"/> is swallowed);
    /// other exceptions propagate.</summary>
    public static async Task<bool> RunAsync(Window owner, string title, string initial,
                                            Func<IProgress<ProgressReport>, CancellationToken, Task> work)
    {
        using var cts = new CancellationTokenSource();
        try { await Over(owner, new ProgressWindow(title, initial, cts), progress => work(progress, cts.Token)); return true; }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return false; }
    }

    private static async Task Over(Window owner, ProgressWindow win, Func<IProgress<ProgressReport>, Task> work)
    {
        var progress = new Progress<ProgressReport>(win.Report);
        var opened = new TaskCompletionSource();
        win.Opened += (_, _) => opened.TrySetResult();
        var dialog = win.ShowDialog(owner);   // modal; completes when the window closes
        await opened.Task;                    // don't close before it's actually on screen
        try { await work(progress); }
        finally { win.Close(); await dialog; }
    }

    /// <summary>Its close button does what Cancel does. The window itself stays until the work has stopped:
    /// without it the user could edit what the work is using.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.IsProgrammatic || e.CloseReason != WindowCloseReason.WindowClosing) return;
        e.Cancel = true;
        CancelWork();
    }

    private void CancelWork()
    {
        if (_stop is not { IsEnabled: true } || _cancel is null) return;
        _stop.IsEnabled = false;
        _label.Text = Loc.T("progress.cancelling");
        _cancel.Cancel();
    }

    private static IBrush Brush(string key) => (IBrush?)NotaPalette.ByKey(key) ?? NotaPalette.TextTertiary;
}
