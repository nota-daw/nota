// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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

    internal sealed record RegistryFile(string Name, string Revision);

    internal static async Task<IReadOnlyList<RegistryFile>> ListAsync(CancellationToken ct)
    {
        using var head = await ApiAsync(HttpMethod.Get, $"{Upstream}/commits/HEAD", ct,
            allowed: HttpStatusCode.Conflict);
        if (head is null) return Array.Empty<RegistryFile>();
        var revision = head.RootElement.GetProperty("sha").GetString();
        if (revision is not { Length: 40 } || !revision.All(Uri.IsHexDigit)) throw new InvalidDataException();

        // Pin the directory and every download to the same commit. File bodies use GitHub's
        // raw host, so opening the catalog does not spend one REST rate-limit slot per theme.
        using var result = await ApiAsync(HttpMethod.Get, $"{Upstream}/contents/themes?ref={revision}", ct,
            allowed: HttpStatusCode.NotFound);
        if (result is null) return Array.Empty<RegistryFile>();
        var files = new List<RegistryFile>();
        foreach (var entry in result.RootElement.EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString()!;
            if (entry.GetProperty("type").GetString() == "file"
                && name.EndsWith(".json", StringComparison.Ordinal))
                files.Add(new(name, revision));
        }
        return files;
    }

    internal static async Task<string?> ReadThemeAsync(RegistryFile file, int maxBytes, CancellationToken ct)
    {
        var url = $"https://raw.githubusercontent.com/{Owner}/{Repo}/{file.Revision}/themes/{Uri.EscapeDataString(file.Name)}";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(Http.Timeout);
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        try
        {
            var bytes = await ReadBoundedAsync(response, maxBytes, deadline.Token);
            return Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
        }
        catch (InvalidDataException) { return null; }
    }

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
