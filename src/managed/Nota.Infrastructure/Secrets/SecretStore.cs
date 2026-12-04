// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A secret Nota keeps between sessions (the GitHub connection for theme submissions) goes to
// the operating system's own store, never to a settings file: Windows Credential Manager, the
// macOS login keychain, or the freedesktop Secret Service on Linux (through secret-tool). Where
// no store is reachable, IsAvailable is false and the caller keeps the secret for the session
// only. No call throws: a store that refuses is reported as a failed write or a missing secret.

namespace Nota.Infrastructure;

public static class SecretStore
{
    private static readonly ISecretBackend? Backend =
        OperatingSystem.IsWindows() ? new WindowsCredentials()
        : OperatingSystem.IsMacOS() ? new MacKeychain()
        : OperatingSystem.IsLinux() ? LinuxSecretTool.Find()
        : null;

    /// <summary>Whether this system has a store Nota can use.</summary>
    public static bool IsAvailable => Backend is not null;

    /// <summary>The secret saved under <paramref name="account"/>, or null.</summary>
    public static string? Read(string account) => Guard(() => Backend?.Read(account));

    /// <summary>Saves (or replaces) the secret; false when the store refused it.</summary>
    public static bool Write(string account, string secret) => Guard(() => Backend?.Write(account, secret) ?? false);

    /// <summary>Forgets the secret; true when none is left (also when there was none, or no store).</summary>
    public static bool Delete(string account) => Backend is null || Guard(() => Backend.Delete(account));

    internal const string Service = "Nota";

    private static T? Guard<T>(Func<T?> action)
    {
        try { return action(); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or System.ComponentModel.Win32Exception
                                  or InvalidOperationException or IOException or System.Runtime.InteropServices.MarshalDirectiveException)
        {
            return default;
        }
    }
}

internal interface ISecretBackend
{
    string? Read(string account);
    bool Write(string account, string secret);
    bool Delete(string account);
}
