// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Remote as the window, the Connect Phone popup and Preferences see it. Nota.Remote
// implements it (RemoteService).

namespace Nota.Application.Remote;

/// <summary>A connected phone, as the popup and Settings list it.</summary>
public sealed record RemoteDeviceInfo(int ConnectionId, string DeviceId, string Name, string Model, int TrackId, int RttMs, string Screen, bool Usb);

/// <summary>One address a phone could open. <paramref name="Name"/> says what it is ("USB",
/// "Wi-Fi") for the popup's rows; <paramref name="Interface"/> is the system's name for its
/// network interface (en0, eth0, "Wi-Fi"), which a chosen address is remembered by (#85).</summary>
public readonly record struct RemoteLink(string Address, bool Usb, string Name, string Interface);

/// <summary>A phone that paired once and reconnects without a code.</summary>
public sealed record TrustedPhone(string Id, string Name, DateTime LastSeen);

public interface IPhoneRemote
{
    /// <summary>The app side. Until it is set, <see cref="Tick"/> does nothing (the window isn't up yet).</summary>
    IRemoteHost? Host { get; set; }
    /// <summary>Applies what the phones sent and answers them. The window calls it on its UI clock.</summary>
    void Tick();

    /// <summary>Started, stopped, failed, a phone came or went, the code rotated.</summary>
    event Action? Changed;
    void RaiseChanged();
    bool Running { get; }
    /// <summary>Why the server isn't running although Remote is on (the port is taken…).</summary>
    string? Error { get; }
    /// <summary>Reconcile the server with Settings.</summary>
    Task ApplyAsync();
    /// <summary>Stop on quit, releasing every phone's held notes before the engine goes.</summary>
    Task ShutdownAsync();

    /// <summary>The computer's name for the phone's banners.</summary>
    string HostName { get; }
    /// <summary>The addresses phones can open, USB first, then Wi-Fi/Ethernet.</summary>
    IReadOnlyList<RemoteLink> Links { get; }
    /// <summary>The link a phone opens: the chosen interface while it is up, else the best one.
    /// Null without a network.</summary>
    RemoteLink? Link { get; }
    /// <summary>The address a phone opens (<see cref="Link"/>). Null without a network.</summary>
    string? Url { get; }
    /// <summary>Show <paramref name="iface"/>'s address in the link and the QR (null = Automatic).</summary>
    void ChooseInterface(string? iface);
    /// <summary>What the QR holds: the address with the current code in the fragment.</summary>
    string? QrText { get; }
    /// <summary>The four-digit pairing code, and how long it still holds.</summary>
    string Code { get; }
    TimeSpan CodeRemaining { get; }
    TimeSpan CodeLifetime { get; }

    /// <summary>The paired phones connected right now.</summary>
    IReadOnlyList<RemoteDeviceInfo> Devices { get; }
    /// <summary>Names of the phones playing <paramref name="trackId"/> (the track-header badge).</summary>
    IReadOnlyList<string> PlayersOf(int trackId);
    /// <summary>Counts every message a phone sent, for the button's dot.</summary>
    int ActivityCount { get; }
    /// <summary>Drops a connected phone. It stays trusted.</summary>
    void Disconnect(int connectionId);
    IReadOnlyList<TrustedPhone> Trusted { get; }
    /// <summary>Disconnects a trusted phone and makes it ask for a code again.</summary>
    void Forget(string deviceId);
}
