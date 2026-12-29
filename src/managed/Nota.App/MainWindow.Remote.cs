// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Remote in the window: the top-bar Remote button (off / the number of phones, a dot that
// flashes on every touch, like the MIDI dot) and the Connect Phone popup it opens. The window
// ticks the hub on its UI clock; PhoneHost is what the phones see and do here.

using System;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Remote;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

public partial class MainWindow
{
    private RemoteService? _remote;
    private PhoneHost? _phoneHost;   // what the phones see and do here
    private int _remoteSeenActivity;
    private DateTime _remoteLastActivity;

    private void InitRemote()
    {
        if (_vm is null) return;
        var remote = _remote = App.Services.GetRequiredService<RemoteService>();
        _bindings.Assign<IRemoteHost>(_phoneHost = NewPhoneHost(_vm, remote), v => remote.Hub.Host = v);
        _bindings.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(SyncRemoteButton), h => remote.Changed += h, h => remote.Changed -= h);
        Timeline.PlayerBadge = id => _remote?.Hub.PlayersOf(id) is { Count: > 0 } p ? string.Join(", ", p) : null;
        _vm.PlayheadUpdated += _ =>
        {
            _remote?.Hub.Tick();
            SyncRemoteDot();
        };
        // Learn armed / a control picked: the phones show the banner and dashed outlines.
        SyncRemoteButton();
        _ = _remote.ApplyAsync();
    }

    private void OnRemoteClick(object? sender, RoutedEventArgs e) => ShowConnectPhone();

    private void OnMenuConnectPhone(object? sender, EventArgs e) => ShowConnectPhone();

    private void ShowConnectPhone()
    {
        if (_remote is null || _vm is null) return;
        var flyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Content = new ConnectPhoneView(_remote, _vm.Settings, _vm.Engine.Tracks, TrackBrush),
            FlyoutPresenterClasses = { "bare" },
        };
        flyout.ShowAt(RemoteBtn);
    }

    private void SyncRemoteButton()
    {
        if (_remote is null || _vm is null) return;
        bool on = _vm.Settings.Current.RemoteEnabled && _remote.Running;
        int n = _remote.Hub.Devices.Count;
        RemoteCount.Text = on ? n.ToString() : Loc.T("main.off_remote");   // short: the bar sheds this button when it is too wide
        RemoteBtn.Classes.Set("lit", on);
        ToolTip.SetTip(RemoteBtn, !_vm.Settings.Current.RemoteEnabled ? Loc.T("main.play_and_control_nota_from")
            : _remote.Error ?? (n == 0 ? Loc.T("main.remote.remote_is_on_scan_the") : Loc.Plural("main.remote.phones_connected", n)));
        Timeline.Refresh();
    }

    private void SyncRemoteDot()
    {
        if (_remote is null) return;
        int a = _remote.Hub.ActivityCount;
        if (a != _remoteSeenActivity) { _remoteSeenActivity = a; _remoteLastActivity = DateTime.UtcNow; }
        bool connected = _remote.Running && _remote.Hub.Devices.Count > 0;
        bool lit = connected && (DateTime.UtcNow - _remoteLastActivity).TotalMilliseconds < 150;
        var want = lit ? NotaPalette.AccentBright : connected ? NotaPalette.Success : NotaPalette.BorderStrong;
        if (!ReferenceEquals(RemoteDot.Fill, want)) RemoteDot.Fill = want;
    }

    private async System.Threading.Tasks.Task ShutdownRemoteAsync()
    {
        if (_remote is null) return;
        _remote.Hub.Host = null;
        await _remote.ShutdownAsync();
    }

    private PhoneHost NewPhoneHost(MainWindowViewModel vm, RemoteService remote) => new(vm, Timeline, new PhoneHost.Views
    {
        Name = () => remote.HostName,
        ShownRoll = () => _clipEditor is not null && ClipEditorShown(_clipEditor) && (DetailFloating || DetailClipBtn.IsChecked == true) ? _editorRoll : null,
        Session = () => _session,
        Controllers = () => _controllers,
        DevicePages = () => _devicePages,
        Learn = () => _learn,
        FocusDevice = device =>
        {
            if (_deviceChain is null) return;
            if (_deviceChain.TrackId != device.TrackId) ShowDevices(device.TrackId, takeOverPanel: false);
            _deviceChain.SelectAddress(device);
        },
        ToolsBusy = () => _assistant is { IsBusy: true } || vm.Scripts.Busy,
        StopTools = StopAssistantEditsAsync,
        EndRollEdits = () =>
        {
            _editorRoll?.FlushPendingDraw();
            _editorRoll?.EndVelocityWheel();
        },
        Undone = RefreshAfterUndoRedo,
        Changed = () => Outside.ValuesChanged(),
        LearnBound = () => { LearnOverlay.Refresh(); Browser.ShowMidiMap(); },
        PhonesChanged = remote.RaiseChanged,
    });
}
