// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The freedesktop Secret Service (GNOME Keyring, KWallet) through libsecret's secret-tool.
// The secret goes in on standard input, never on the command line. Without secret-tool on the
// PATH there is no store, and the caller keeps the secret for the session only.

using System.Diagnostics;
using System.Runtime.Versioning;

namespace Nota.Infrastructure;

[SupportedOSPlatform("linux")]
internal sealed class LinuxSecretTool : ISecretBackend
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly string _tool;

    private LinuxSecretTool(string tool) => _tool = tool;

    public static LinuxSecretTool? Find()
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            var path = Path.Combine(dir, "secret-tool");
            if (File.Exists(path)) return new LinuxSecretTool(path);
        }
        return null;
    }

    private (int Exit, string Output) Run(string? input, params string[] args)
    {
        var start = new ProcessStartInfo(_tool)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in args) start.ArgumentList.Add(a);
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        if (input is not null) process.StandardInput.Write(input);
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(Timeout))
        {
            try { process.Kill(); } catch (InvalidOperationException) { }
            return (-1, "");
        }
        return (process.ExitCode, output.Result);
    }

    private static string[] Attributes(string account) => new[] { "service", SecretStore.Service, "account", account };

    public string? Read(string account)
    {
        var (exit, output) = Run(null, ["lookup", .. Attributes(account)]);
        return exit == 0 && output.Length > 0 ? output.TrimEnd('\n') : null;
    }

    public bool Write(string account, string secret) =>
        Run(secret, ["store", $"--label={SecretStore.Service} ({account})", .. Attributes(account)]).Exit == 0;

    public bool Delete(string account) => Run(null, ["clear", .. Attributes(account)]).Exit == 0 || Read(account) is null;
}
