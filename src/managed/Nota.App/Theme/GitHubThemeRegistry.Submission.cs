// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nota.App;

internal static partial class GitHubThemeRegistry
{
    internal static async Task<Uri?> SubmitAsync(Account account, string id, string name, string json, CancellationToken ct)
    {
        var token = account.Token;
        var file = $"contents/themes/{Uri.EscapeDataString(id)}.json";
        using var settings = await ApiAsync(HttpMethod.Get, Upstream, ct, token);
        var baseBranch = settings!.RootElement.GetProperty("default_branch").GetString()!;
        var escapedBase = Uri.EscapeDataString(baseBranch);
        using var published = await ApiAsync(HttpMethod.Get, $"{Upstream}/{file}?ref={escapedBase}", ct,
            token, allowed: HttpStatusCode.NotFound);
        if (published is not null) return null;

        byte[] payload = Encoding.UTF8.GetBytes(json);
        string digest = Convert.ToHexString(SHA256.HashData(payload))[..16].ToLowerInvariant();
        string branch = $"nota-theme-{digest}";
        var existing = await FindPullRequestAsync(account, branch, ct);
        if (existing is not null) return existing;

        using var upstreamRef = await ApiAsync(HttpMethod.Get, $"{Upstream}/git/ref/heads/{escapedBase}", ct, token);
        var upstreamSha = upstreamRef!.RootElement.GetProperty("object").GetProperty("sha").GetString();
        var forkPath = $"repos/{Uri.EscapeDataString(account.Login)}/{Repo}";

        using (var fork = await ApiAsync(HttpMethod.Get, forkPath, ct, token, allowed: HttpStatusCode.NotFound))
        {
            if (fork is null)
            {
                using var created = await ApiAsync(HttpMethod.Post, $"{Upstream}/forks", ct, token,
                    new { default_branch_only = true });
            }
        }

        bool ready = false;
        for (int i = 0; i < 10; i++)
        {
            using var fork = await ApiAsync(HttpMethod.Get, forkPath, ct, token, allowed: HttpStatusCode.NotFound);
            if (fork is not null && fork.RootElement.TryGetProperty("source", out var source))
            {
                if (!string.Equals(source.GetProperty("full_name").GetString(), $"{Owner}/{Repo}", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                using var forkBase = await ApiAsync(HttpMethod.Get, $"{forkPath}/git/ref/heads/{escapedBase}", ct,
                    token, allowed: HttpStatusCode.NotFound);
                if (forkBase is not null)
                {
                    ready = true;
                    break;
                }
            }
            else if (fork is not null && !fork.RootElement.GetProperty("fork").GetBoolean())
            {
                throw new InvalidDataException();
            }
            if (i < 9) await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
        if (!ready) throw new InvalidDataException();

        using (var branchRef = await ApiAsync(HttpMethod.Get, $"{forkPath}/git/ref/heads/{branch}", ct,
            token, allowed: HttpStatusCode.NotFound))
        {
            if (branchRef is null)
            {
                using var created = await ApiAsync(HttpMethod.Post, $"{forkPath}/git/refs", ct, token,
                    new { @ref = $"refs/heads/{branch}", sha = upstreamSha });
            }
        }

        using var stored = await ApiAsync(HttpMethod.Get, $"{forkPath}/{file}?ref={branch}", ct, token,
            allowed: HttpStatusCode.NotFound);
        if (stored is null)
        {
            using var committed = await ApiAsync(HttpMethod.Put, $"{forkPath}/{file}", ct, token,
                new { message = $"Add theme {id}", content = Convert.ToBase64String(payload), branch });
        }
        else if (!Convert.FromBase64String(stored.RootElement.GetProperty("content").GetString()!)
            .AsSpan().SequenceEqual(payload))
        {
            throw new InvalidDataException();
        }

        using var pull = await ApiAsync(HttpMethod.Post, $"{Upstream}/pulls", ct, token,
            new { title = $"Add theme {name}", head = $"{account.Login}:{branch}", @base = baseBranch },
            allowed: HttpStatusCode.UnprocessableEntity);
        return pull is null
            ? await FindPullRequestAsync(account, branch, ct) ?? throw new InvalidDataException()
            : PullRequestUri(pull.RootElement.GetProperty("number").GetInt32());
    }

    private static async Task<Uri?> FindPullRequestAsync(Account account, string branch, CancellationToken ct)
    {
        string head = Uri.EscapeDataString($"{account.Login}:{branch}");
        using var result = await ApiAsync(HttpMethod.Get, $"{Upstream}/pulls?state=open&head={head}", ct, account.Token);
        var pulls = result!.RootElement;
        return pulls.GetArrayLength() == 0 ? null : PullRequestUri(pulls[0].GetProperty("number").GetInt32());
    }

    private static Uri PullRequestUri(int number) => new($"https://github.com/{Owner}/{Repo}/pull/{number}");
}
