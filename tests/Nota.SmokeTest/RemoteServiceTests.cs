// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Remote through the port the app uses: its server follows the settings, and the popup and
// Preferences read the address, the code and the trusted phones from it.

using System.Net;
using System.Net.Sockets;
using Nota.Application;
using Nota.Application.Remote;
using Nota.Remote;

namespace Nota.SmokeTest;

internal static class RemoteServiceTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        string folder = Directory.CreateTempSubdirectory("nota-remote-").FullName;
        string store = Path.Combine(folder, "trusted.json");
        using var engine = new Nota.Engine.Engine();
        var settings = new AssistantChatTests.MemorySettings();
        try
        {
            string paired;
            {
                var first = new RemotePairing(store);
                paired = first.Pair(first.Code, "Studio phone", "test", out _)!.Value.Device.Id;
            }
            var service = new RemoteService(engine, settings, new NoLog(), store);
            IPhoneRemote remote = service;
            int news = 0;
            remote.Changed += () => news++;
            void Apply() => remote.ApplyAsync().GetAwaiter().GetResult();

            settings.Current.RemoteEnabled = false;
            Apply();
            yield return (!remote.Running && remote.Error is null, "phone service: off in the settings, it doesn't listen");

            using (var taken = new TcpListener(IPAddress.Any, 0))
            {
                taken.ExclusiveAddressUse = true;
                taken.Start();
                settings.Current.RemoteEnabled = true;
                settings.Current.RemotePort = ((IPEndPoint)taken.LocalEndpoint).Port;
                Apply();
                yield return (!remote.Running && remote.Error is not null, $"phone service: a taken port is an error to show ({remote.Error})");
            }
            settings.Current.RemotePort = AssistantToolTests.FreePort();
            news = 0;
            Apply();
            yield return (remote.Running && remote.Error is null && news == 1, $"phone service: on in the settings, it listens and says so once ({news})");
            yield return (remote.Url is null ? remote.QrText is null : remote.QrText == $"{remote.Url}/#p={remote.Code}" && remote.Url.EndsWith($":{settings.Current.RemotePort}"),
                "phone service: the QR holds the address and the code");
            yield return (remote.Code.Length == 4 && remote.CodeRemaining > TimeSpan.Zero && remote.CodeRemaining <= remote.CodeLifetime, "phone service: the code and the time it has left");
            yield return (remote.Devices.Count == 0 && remote.PlayersOf(1).Count == 0 && remote.HostName.Length > 0, "phone service: no phone is connected");

            yield return (remote.Trusted is [{ Name: "Studio phone" } phone] && phone.Id == paired, "phone service: the trusted phones come from its file");
            remote.Forget(paired);
            yield return (remote.Trusted.Count == 0 && new RemotePairing(store).Trusted.Count == 0, "phone service: a forgotten phone is gone from the file too");

            remote.ShutdownAsync().GetAwaiter().GetResult();
            bool stopped = !remote.Running;
            Apply();
            yield return (stopped && !remote.Running, "phone service: after the shutdown it stays stopped");
        }
        finally { Directory.Delete(folder, true); }
    }

    private sealed class NoLog : ILogSink
    {
        public void Write(LogLevel level, string message) { }
        public IReadOnlyList<string> Recent() => [];
        public string Snapshot() => "";
    }
}
