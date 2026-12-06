// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Assistant's port to a language model (specs/124, contracts/model-servers.md): list the
// models a server has, describe one, and chat with it as a stream of text pieces and complete
// tool calls. Ollama and OpenAI-compatible servers implement it in Nota.Infrastructure; the
// smoke test talks to a fake server through the same clients. Nothing here knows HTTP.

namespace Nota.Application.Assistant.Model;

/// <summary>Where the Assistant's answers come from (spec FR-001).</summary>
public enum ModelSourceKind { SearchOnly, Ollama, OpenAiCompatible, Bundled }

/// <summary>Whether a model can call tools: from the server when it says, otherwise learned
/// from the first attempt (research R2).</summary>
public enum ToolSupport { Unknown, Yes, No }

/// <summary>One model a server offers. Optional fields are null when the server doesn't say.</summary>
public sealed record ModelInfo(
    string Id,
    long? SizeBytes = null,
    string? Family = null,
    string? Parameters = null,
    string? Quantization = null,
    int? ContextLength = null,
    ToolSupport Tools = ToolSupport.Unknown)
{
    /// <summary>"qwen2 · 7.6B · Q4_K_M" — the parts the server gave, for the model list.</summary>
    public string Details => string.Join(" · ", new[] { Family, Parameters, Quantization }.Where(s => !string.IsNullOrEmpty(s)));
}

public enum WireRole { System, User, Assistant, Tool }

/// <summary>A tool call the model made: its id (OpenAI) or "" (Ollama), name and JSON arguments.</summary>
public sealed record WireToolCall(string Id, string Name, string ArgumentsJson);

/// <summary>One message sent to the model. A tool result carries the call's id and name.</summary>
public sealed record WireMessage(
    WireRole Role,
    string Content,
    IReadOnlyList<WireToolCall>? ToolCalls = null,
    string? ToolCallId = null,
    string? ToolName = null);

/// <summary>A tool offered to the model: name, description, JSON schema of its arguments.</summary>
public sealed record ToolSchema(string Name, string Description, string ParametersJson);

public sealed record ChatRequest(
    string Model,
    IReadOnlyList<WireMessage> Messages,
    IReadOnlyList<ToolSchema> Tools,
    int ContextLength,
    double Temperature = 0.2);

/// <summary>A streamed piece of the model's reply.</summary>
public abstract record ChatDelta;
public sealed record TextDelta(string Text) : ChatDelta;
public sealed record ToolProgressDelta : ChatDelta;
public sealed record ToolCallDelta(WireToolCall Call) : ChatDelta;
public sealed record EndDelta(string Reason) : ChatDelta;

public interface IChatModel
{
    /// <summary>The models the server has, in its order.</summary>
    Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct);

    /// <summary>More about one model (context length, tool support) where the server tells;
    /// otherwise the model as listed.</summary>
    Task<ModelInfo> DescribeAsync(string model, CancellationToken ct);

    /// <summary>Chat: text pieces and complete tool calls as they arrive, then one end.</summary>
    IAsyncEnumerable<ChatDelta> ChatAsync(ChatRequest request, CancellationToken ct);

    /// <summary>Whether the model is in memory now (a cold one is slow to start, R9); null when
    /// the server doesn't say.</summary>
    Task<bool?> IsLoadedAsync(string model, CancellationToken ct) => Task.FromResult<bool?>(null);
}

public enum ModelServerError { Unreachable, Unauthorized, NotFound, ToolsUnsupported, BadResponse, Timeout }

/// <summary>A server call that failed. The message is safe to show and to log: it never
/// contains the key.</summary>
public sealed class ModelServerException(ModelServerError kind, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public ModelServerError Kind { get; } = kind;
}
