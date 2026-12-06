// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A model server's address as the user typed it, made into a base URL the clients append
// paths to (specs/124, contracts/model-servers.md § Address handling): a bare host:port gets
// http://, a trailing slash goes, and for an OpenAI-compatible server a pasted ".../v1" goes
// too (LM Studio's and llama-server's docs show it), since the client adds /v1 itself.

namespace Nota.Application.Assistant.Model;

public static class ModelAddress
{
    /// <summary>The base URL, or null when the text isn't an http(s) address.</summary>
    public static Uri? Normalize(string? text, ModelSourceKind kind)
    {
        var s = (text ?? "").Trim();
        if (s.Length == 0) return null;
        if (!s.Contains("://", StringComparison.Ordinal)) s = "http://" + s;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0)
            return null;
        var path = uri.AbsolutePath.TrimEnd('/');
        if (kind == ModelSourceKind.OpenAiCompatible && path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            path = path[..^3];
        var b = new UriBuilder(uri) { Path = path.Length == 0 ? "/" : path + "/", Query = "", Fragment = "" };
        return b.Uri;
    }

    /// <summary>The base with a path appended ("api/tags", "v1/models").</summary>
    public static Uri Combine(Uri baseUri, string path) => new(baseUri, path.TrimStart('/'));
}
