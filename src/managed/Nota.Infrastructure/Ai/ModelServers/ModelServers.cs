// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Infrastructure side of the Assistant's model connection (specs/124): which client
// speaks to which kind of server, and the server keys kept in the system's secret store.

using Nota.Application.Assistant.Model;

namespace Nota.Infrastructure.Ai.ModelServers;

public static class ModelServers
{
    /// <summary>The client for a source; <paramref name="handler"/> lets tests intercept HTTP.</summary>
    public static IChatModel Create(ModelSourceKind kind, Uri address, string? key, HttpMessageHandler? handler = null) => kind switch
    {
        ModelSourceKind.Ollama => new OllamaClient(address, key, handler),
        ModelSourceKind.OpenAiCompatible => new OpenAiCompatibleClient(address, key, handler),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "no server client for this source"),
    };
}

/// <summary>Server keys in the system's secret store (Credential Manager, keychain, Secret Service).</summary>
public sealed class SecretStoreKeys : IAssistantKeys
{
    public bool Persistent => SecretStore.IsAvailable;
    public string? Read(string account) => SecretStore.Read(account);
    public bool Write(string account, string key) => SecretStore.Write(account, key);
    public bool Delete(string account) => SecretStore.Delete(account);
}
