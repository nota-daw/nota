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

namespace Nota.App;

internal static partial class GitHubThemeRegistry
{
    internal static string? ClientId { get; } = Environment.GetEnvironmentVariable("NOTA_GITHUB_CLIENT_ID")?.Trim()
        ?? typeof(GitHubThemeRegistry).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "NotaGitHubClientId")?.Value;
    internal static Uri VerificationPage { get; } = new("https://github.com/login/device");
    internal static Account? ConnectedAccount { get; private set; }
    internal sealed record Account(string Login, string Token);
    internal sealed record DeviceCode(string Code, string UserCode, int Interval, int ExpiresIn);

    internal static void Connect(Account account) => ConnectedAccount = account;
    internal static void Disconnect() => ConnectedAccount = null;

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
