// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// GitHub for the community theme registry: connecting an account (.Connection.cs) and opening
// a pull request with a user theme (.Submission.cs). Browsing does not come here: the catalog
// is the registry's published index.json (IThemeRegistry), which needs no account.

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nota.App;

internal static partial class GitHubThemeRegistry
{
    private const string Owner = "nota-daw";
    private const string Repo = "nota-themes-registry";
    private const string Upstream = $"repos/{Owner}/{Repo}";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    private static async Task<JsonDocument?> ApiAsync(HttpMethod method, string path, CancellationToken ct,
        string? token = null, object? body = null, HttpStatusCode? allowed = null, int maxResponseBytes = 4 * 1024 * 1024)
    {
        using var request = new HttpRequestMessage(method, $"https://api.github.com/{path}");
        request.Headers.UserAgent.ParseAdd("Nota-Theme-Registry");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(Http.Timeout);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        if (response.StatusCode == allowed) return null;
        response.EnsureSuccessStatusCode();
        var bytes = await ReadBoundedAsync(response, maxResponseBytes, deadline.Token);
        return JsonDocument.Parse(bytes);
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, int maxBytes, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength > maxBytes) throw new InvalidDataException();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) != 0)
        {
            if (buffer.Length + read > maxBytes) throw new InvalidDataException();
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }
}
