// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Owns Nota Remote's server, hub and pairing for the app, and keeps the server in step with
// Settings → Remote (on/off, port, access). The app sees it as IPhoneRemote: the window sets
// its host and ticks it on the UI clock, and the top-bar button, the Connect Phone popup and
// the Settings page read it.

using System.Diagnostics;
using System.Net.NetworkInformation;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.Remote;

public sealed class RemoteService : IPhoneRemote
{
    private readonly ISettingsService _settings;
    private readonly ILogSink _log;
    private readonly RemoteServer _server = new();
    private readonly SemaphoreSlim _serverChanges = new(1, 1);
    private bool _shuttingDown;

    public RemoteHub Hub { get; }
    public RemotePairing Pairing { get; }
    public string HostName { get; } = ComputerName();

    /// <summary>Started, stopped, failed, a phone came or went, the code rotated.</summary>
    public event Action? Changed;

    public bool Running => _server.Running;
    /// <summary>The port the server listens on (0 before the first start).</summary>
    public int Port => _server.Port;
    /// <summary>Why the server isn't running although Remote is on (the port is taken…).</summary>
    public string? Error { get; private set; }

    /// <param name="trustedPath">Where the paired phones are kept.</param>
    public RemoteService(Nota.Engine.Engine engine, ISettingsService settings, ILogSink log, string trustedPath)
    {
        _settings = settings;
        _log = log;
        Pairing = new RemotePairing(trustedPath);
        Hub = new RemoteHub(engine, Pairing)
        {
            Access = () => _settings.Current.RemoteAccess == 0 ? RemoteAccess.PlayNotes : RemoteAccess.Control,
            HostName = HostName,
        };
        Pairing.Changed += RaiseChanged;
        NetworkChange.NetworkAddressChanged += OnNetworkAddress;
    }

    public IRemoteHost? Host { get => Hub.Host; set => Hub.Host = value; }
    public void Tick() => Hub.Tick();
    public string Code => Pairing.Code;
    public TimeSpan CodeRemaining => Pairing.CodeRemaining;
    public TimeSpan CodeLifetime => RemotePairing.CodeLifetime;
    public IReadOnlyList<RemoteDeviceInfo> Devices => Hub.Devices;
    public IReadOnlyList<string> PlayersOf(int trackId) => Hub.PlayersOf(trackId);
    public int ActivityCount => Hub.ActivityCount;
    public void Disconnect(int connectionId) => Hub.Disconnect(connectionId);
    public IReadOnlyList<TrustedPhone> Trusted => Pairing.Trusted.Select(d => new TrustedPhone(d.Id, d.Name, d.LastSeen)).ToList();
    public void Forget(string deviceId) => Hub.Forget(deviceId);

    // A cable plugged in, Wi-Fi dropped: the addresses (and the QR) follow within a beat, while
    // phones can connect.
    private void OnNetworkChanged()
    {
        _linksAt = DateTime.MinValue;   // the USB map may have changed with the addresses
        RemoteLinks.Invalidate();
        _networkRetry?.Dispose();
        _networkRetry = !Running ? null : new System.Threading.Timer(_ => { if (Running) RaiseChanged(); }, null, 800, -1);
    }

    private void OnNetworkAddress(object? sender, EventArgs e) => OnNetworkChanged();

    private System.Threading.Timer? _networkRetry;
    private DateTime _linksAt = DateTime.MinValue;
    private List<RemoteLink> _links = new();

    public void RaiseChanged() => Changed?.Invoke();

    private (bool Enabled, bool Running, int Port, string? Error) _told;

    // Applying settings that change nothing, as at a start with Remote off, is no news.
    private void RaiseIfChanged()
    {
        var now = (_settings.Current.RemoteEnabled, Running, Port, Error);
        if (now == _told) return;
        _told = now;
        RaiseChanged();
    }

    /// <summary>The addresses phones can open, USB first, then Wi-Fi/Ethernet (cached a beat —
    /// the popup asks every second).</summary>
    public IReadOnlyList<RemoteLink> Links
    {
        get
        {
            if (DateTime.UtcNow - _linksAt > TimeSpan.FromSeconds(1))
            {
                _links = RemoteLinks.All();
                _linksAt = DateTime.UtcNow;
            }
            return _links;
        }
    }

    /// <summary>The link a phone opens: the interface chosen in Settings → Remote or the
    /// Connect phone popup while it is up (#85), else the USB one when a cable link is up
    /// (millisecond latency, no radio), else Wi-Fi/Ethernet. Null without a network.</summary>
    public RemoteLink? Link => RemoteLinks.Pick(Links, _settings.Current.RemoteInterface);

    /// <summary>The address a phone opens (<see cref="Link"/>). Null without a network.</summary>
    public string? Url => Link is { } l ? $"http://{l.Address}:{_server.Port}" : null;

    /// <summary>Show <paramref name="iface"/>'s address in the link and the QR (null =
    /// Automatic). Remembered across restarts.</summary>
    public void ChooseInterface(string? iface)
    {
        _settings.Current.RemoteInterface = string.IsNullOrEmpty(iface) ? null : iface;
        _settings.Save();
        RaiseChanged();
    }

    /// <summary>What the QR holds: the address with the current code in the fragment, so the
    /// phone pairs the moment the page opens (a fragment never leaves the phone).</summary>
    public string? QrText => Url is { } u ? $"{u}/#p={Pairing.Code}" : null;

    /// <summary>Reconcile the server with Settings.</summary>
    public async Task ApplyAsync()
    {
        await _serverChanges.WaitAsync();
        try
        {
            if (_shuttingDown) return;
            var s = _settings.Current;
            if (_server.Running && (!s.RemoteEnabled || _server.Port != s.RemotePort))
            {
                Hub.DisconnectAll();
                await _server.StopAsync();
                Error = null;
                _log.Info("Nota Remote stopped");
            }
            if (s.RemoteEnabled && !_server.Running)
            {
                await _server.StartAsync(Hub, s.RemotePort);
                Error = null;
                _log.Info($"Nota Remote listening on port {s.RemotePort} ({Url ?? "no network"})");
            }
        }
        catch (Exception e)
        {
            Error = e is IOException || e.InnerException is System.Net.Sockets.SocketException
                ? Loc.F("remote.port_is_in_use_by", _settings.Current.RemotePort)
                : e.Message;
            _log.Error($"Nota Remote: {e.Message}");
        }
        finally { _serverChanges.Release(); }
        RaiseIfChanged();
    }

    /// <summary>Stop on quit, releasing every phone's held notes before the engine goes.</summary>
    public async Task ShutdownAsync()
    {
        await _serverChanges.WaitAsync();
        try
        {
            _shuttingDown = true;
            NetworkChange.NetworkAddressChanged -= OnNetworkAddress;
            Hub.DisconnectAll();
            await _server.StopAsync();
        }
        finally { _serverChanges.Release(); }
    }

    // The name people know the computer by ("Studio Mac"), not its network host name.
    private static string ComputerName()
    {
        if (OperatingSystem.IsMacOS())
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo("/usr/sbin/scutil", "--get ComputerName")
                    { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
                if (p is not null)
                {
                    string name = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit(1000);
                    if (name.Length > 0) return name;
                }
            }
            catch { /* fall back to the host name */ }
        }
        return Environment.MachineName;
    }
}
