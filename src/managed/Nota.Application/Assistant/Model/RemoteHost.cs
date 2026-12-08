// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Whether a model server's address is on this computer (specs/124 FR-006, research R10).
// "On this computer" means the host only ever means loopback: localhost, 127.0.0.0/8, ::1.
// Anything else — another machine on the network, a cloud provider — gets a badge in
// Preferences and a one-time confirmation before Nota sends it anything.

using System.Net;
using System.Net.Sockets;

namespace Nota.Application.Assistant.Model;

public static class RemoteHost
{
    /// <summary>True when every address the host resolves to is loopback. A name that doesn't
    /// resolve within the timeout counts as not on this computer.</summary>
    public static bool IsOnThisComputer(Uri address, TimeSpan? timeout = null)
    {
        string host = address.IdnHost.Trim('[', ']');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            return true;
        if (IPAddress.TryParse(host, out var ip)) return IPAddress.IsLoopback(ip);
        try
        {
            var lookup = Dns.GetHostAddressesAsync(host);
            if (!lookup.Wait(timeout ?? TimeSpan.FromSeconds(1))) return false;
            var all = lookup.Result;
            return all.Length > 0 && all.All(IPAddress.IsLoopback);
        }
        catch (Exception e) when (e is SocketException or AggregateException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Plain http to a host not on this computer: the key and the questions travel unencrypted.</summary>
    public static bool IsUnencryptedRemote(Uri address) =>
        address.Scheme == Uri.UriSchemeHttp && !IsOnThisComputer(address);

    /// <summary>The key the confirmation and the secret store use for a server: "host:port".</summary>
    public static string HostKey(Uri address) => address.IdnHost.ToLowerInvariant() + ":" + address.Port;
}
