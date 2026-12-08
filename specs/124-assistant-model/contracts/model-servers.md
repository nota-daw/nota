# Contract: model servers

The subset of each protocol Nota uses (research R1, R2). The fake server in the smoke test
implements exactly this.

## Port

```csharp
public interface IChatModel
{
    Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct);
    Task<ModelInfo> DescribeAsync(string model, CancellationToken ct);           // context, tools
    IAsyncEnumerable<ChatDelta> ChatAsync(ChatRequest request, CancellationToken ct);
}

public sealed record ChatRequest(string Model, IReadOnlyList<WireMessage> Messages,
    IReadOnlyList<ToolSchema> Tools, int ContextLength, double Temperature = 0.2);

// A streamed piece: text, a complete tool call, or the end (with a finish reason).
public abstract record ChatDelta;
public sealed record TextDelta(string Text) : ChatDelta;
public sealed record ToolCallDelta(string Id, string Name, string ArgumentsJson) : ChatDelta;
public sealed record EndDelta(string Reason) : ChatDelta;
```

Errors surface as `ModelServerException(Kind: Unreachable | Unauthorized | NotFound |
ToolsUnsupported | BadResponse | Timeout, message)`; the message never contains the key.

## Ollama

| Call | Request | Used fields |
|---|---|---|
| list | `GET /api/tags` | `models[].name`, `size`, `details.family`, `details.parameter_size`, `details.quantization_level` |
| describe | `POST /api/show {"model"}` | `capabilities[]` (`"tools"`), `model_info["*.context_length"]` |
| loading? | `GET /api/ps` | `models[].name` (absent = cold, R9) |
| chat | `POST /api/chat {"model","messages","tools","stream":true,"options":{"num_ctx","temperature"}}` | NDJSON lines: `message.content`, `message.tool_calls[].function.{name,arguments(object)}`, `done`, `done_reason` |

Tool results go back as `{"role":"tool","tool_name":<name>,"content":<json string>}`.

## OpenAI-compatible

| Call | Request | Used fields |
|---|---|---|
| list (rich) | `GET /api/v0/models` (LM Studio; 404 → skip) | `data[].id`, `max_context_length`, `capabilities[]` (`"tool_use"`) |
| list | `GET /v1/models` | `data[].id` |
| chat | `POST /v1/chat/completions {"model","messages","tools":[{"type":"function","function":{name,description,parameters}}],"stream":true,"temperature"}` | SSE `data:` lines until `[DONE]`: `choices[0].delta.content`, `choices[0].delta.tool_calls[]` (`index`, `id`, `function.name`, `function.arguments` fragments), `finish_reason` |

Headers: `Authorization: Bearer <key>` only when a key is set. Tool results go back as
`{"role":"tool","tool_call_id":<id>,"content":<json string>}` after the assistant message that
carried the `tool_calls`.

`401/403` → `Unauthorized`; `404` on chat → `NotFound` (model gone, spec edge case);
`400/422` mentioning `tool`/`function` → `ToolsUnsupported` (R2).

## Address handling

- Base URL; `/v1` suffix stripped for the OpenAI-compatible kind and re-added per call.
- Scheme required (`http`/`https`); a bare `host:port` gets `http://`.
- Loopback test per R10 decides the "on this computer" badge and the confirmation.
