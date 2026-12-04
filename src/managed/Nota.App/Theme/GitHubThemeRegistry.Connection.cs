// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nota.Infrastructure;

namespace Nota.App;

internal static partial class GitHubThemeRegistry
{
    internal static string? ClientId { get; } = Environment.GetEnvironmentVariable("NOTA_GITHUB_CLIENT_ID")?.Trim() is { Length: > 0 } fromEnvironment
        ? fromEnvironment
        : typeof(GitHubThemeRegistry).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "NotaGitHubClientId")?.Value;
    internal static Uri VerificationPage { get; } = new("https://github.com/login/device");
    internal static Account? ConnectedAccount { get; private set; }
    internal sealed record Account(string Login, string Token);
    internal sealed record DeviceCode(string Code, string UserCode, int Interval, int ExpiresIn);

    // The token lives in the system's secret store (SecretStore), never in settings; where there
    // is none, the connection lasts for the session only.
    private const string SecretAccount = "github";
    private static Task? _restore;
    private static Task _secretWork = Task.CompletedTask;   // store changes, one after another, off the UI thread
    private static int _changes;                             // Connect / Disconnect count (UI thread)

    /// <summary>Whether this system has a password store to keep the connection in.</summary>
    internal static bool HasSecretStore => SecretStore.IsAvailable;

    /// <summary>Whether the current connection is saved and will outlive the session: false when
    /// there is no store or the store refused the token.</summary>
    internal static bool ConnectionSaved { get; private set; }

    /// <summary>Connects and saves the token; the result says whether the save worked.</summary>
    internal static async Task<bool> ConnectAsync(Account account)
    {
        _changes++;
        ConnectedAccount = account;
        ConnectionSaved = false;
        var token = account.Token;
        bool saved = await QueueSecretWork(() => SecretStore.Write(SecretAccount, token));
        if (ReferenceEquals(ConnectedAccount, account)) ConnectionSaved = saved;
        return saved;
    }

    /// <summary>Disconnects and waits until the saved token is gone, so a restart right after
    /// cannot bring the account back. False when the store would not delete it.</summary>
    internal static Task<bool> DisconnectAsync()
    {
        ConnectedAccount = null;
        ConnectionSaved = false;
        _changes++;
        _restore = Task.CompletedTask;   // nothing to restore this session
        return QueueSecretWork(() => SecretStore.Delete(SecretAccount));
    }

    /// <summary>GitHub refused the token (revoked or expired): drop the connection and its saved copy.</summary>
    internal static Task ForgetRevokedAsync(Account account) =>
        ReferenceEquals(ConnectedAccount, account) ? DisconnectAsync() : Task.CompletedTask;

    /// <summary>Waits (up to <paramref name="timeout"/>) for saves and deletions still running, so
    /// quitting right after Connect or Disconnect keeps what the user did.</summary>
    internal static void FlushSecretWork(TimeSpan timeout)
    {
        try { _secretWork.Wait(timeout); }
        catch (AggregateException) { }
    }

    private static Task<bool> QueueSecretWork(Func<bool> work)
    {
        var next = _secretWork.ContinueWith(_ => work(), CancellationToken.None,
            TaskContinuationOptions.None, TaskScheduler.Default);
        _secretWork = next;
        return next;
    }

    /// <summary>Reconnects with the saved token once per session: asks GitHub who it belongs to,
    /// and forgets it when GitHub no longer accepts it (revoked, expired). Offline, the token is
    /// kept for the next try.</summary>
    internal static Task RestoreAsync() => _restore ??= RestoreCoreAsync();

    private static async Task RestoreCoreAsync()
    {
        if (ConnectedAccount is not null) return;
        int changes = _changes;   // a Connect or Disconnect while this runs wins over it
        var token = await Task.Run(() => SecretStore.Read(SecretAccount));
        if (string.IsNullOrEmpty(token)) return;
        try
        {
            using var identity = await ApiAsync(HttpMethod.Get, "user", CancellationToken.None, token,
                allowed: System.Net.HttpStatusCode.Unauthorized);
            if (identity is null)
            {
                if (changes == _changes) await QueueSecretWork(() => SecretStore.Delete(SecretAccount));
                return;
            }
            if (ConnectedAccount is null && changes == _changes)
            {
                ConnectedAccount = new(identity.RootElement.GetProperty("login").GetString()!, token);
                ConnectionSaved = true;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or InvalidDataException or InvalidOperationException or KeyNotFoundException)
        {
            _restore = null;   // offline or GitHub unreachable: try again next time
        }
    }

    internal static async Task<DeviceCode> StartAuthorizationAsync(CancellationToken ct)
    {
        using var response = await OAuthAsync("device/code", new()
        {
            ["client_id"] = ClientId!,
            ["scope"] = "public_repo",
        }, ct);
        var data = response.RootElement;
        return new(data.GetProperty("device_code").GetString()!, data.GetProperty("user_code").GetString()!,
            data.GetProperty("interval").GetInt32(), data.GetProperty("expires_in").GetInt32());
    }

    internal static async Task<Account?> FinishAuthorizationAsync(DeviceCode code, CancellationToken ct)
    {
        using var expiration = CancellationTokenSource.CreateLinkedTokenSource(ct);
        expiration.CancelAfter(TimeSpan.FromSeconds(code.ExpiresIn));
        var interval = Math.Max(1, code.Interval);
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(interval), expiration.Token);
                using var result = await OAuthAsync("oauth/access_token", new()
                {
                    ["client_id"] = ClientId!,
                    ["device_code"] = code.Code,
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                }, expiration.Token);
                if (result.RootElement.TryGetProperty("access_token", out var accessToken))
                {
                    var token = accessToken.GetString()!;
                    using var identity = await ApiAsync(HttpMethod.Get, "user", expiration.Token, token);
                    return new(identity!.RootElement.GetProperty("login").GetString()!, token);
                }

                switch (result.RootElement.GetProperty("error").GetString())
                {
                    case "authorization_pending": break;
                    case "slow_down": interval += 5; break;
                    case "access_denied":
                    case "expired_token": return null;
                    default: throw new InvalidDataException();
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && expiration.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task<JsonDocument> OAuthAsync(string path, Dictionary<string, string> fields, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://github.com/login/{path}")
        {
            Content = new FormUrlEncodedContent(fields),
        };
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await Http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }
}
