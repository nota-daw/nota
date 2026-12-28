// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text;
using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Localization;

namespace Nota.Infrastructure.Generation;

/// <summary>How one model is started and asked (specs/152 contracts/generator-servers.md).</summary>
internal abstract class GeneratorProtocol(GeneratorModel model)
{
    public GeneratorModel Model { get; } = model;
    public abstract IReadOnlyList<GenerationStep> Steps { get; }
    public abstract IEnumerable<string> Arguments(IModelStore store, bool lowMemory);
    public virtual bool HasLowMemoryMode => false;
    public abstract Task<AudioData> MakeAsync(GeneratorServer server, GenerationRequest request, int seed, Action<GenerationStep> step, CancellationToken ct);

    protected static JsonObject Common(GenerationRequest r, int seed) => new()
    {
        ["caption"] = r.Caption, ["bpm"] = (int)Math.Round(r.AskedBpm), ["duration"] = r.AskedSeconds,
        ["keyscale"] = r.Key?.Long ?? "", ["timesignature"] = r.Metre, ["seed"] = seed, ["lm_seed"] = seed, ["output_format"] = "wav16",
    };

    protected static AudioData Read(ReadOnlySpan<byte> wav)
        => AudioData.FromWav(wav) ?? throw new GenerationException(GenerationFailure.NoAudio, Loc.T("generate.error.no_audio"));
}

/// <summary>ACE Music V1 Flash: one request writes the score and renders it.</summary>
internal sealed class FlashProtocol(GeneratorModel model) : GeneratorProtocol(model)
{
    public override IReadOnlyList<GenerationStep> Steps => [GenerationStep.Loading, GenerationStep.Making];
    public override bool HasLowMemoryMode => true;

    public override IEnumerable<string> Arguments(IModelStore store, bool lowMemory)
    {
        string[] args =
        [
            "--lm", store.ModelPath(Model.Id)!, "--dit", store.ModelFile(Model.Id, GeneratorCatalog.FlashDit)!,
            "--decoder", store.ModelFile(Model.Id, GeneratorCatalog.FlashDecoder)!,
        ];
        return lowMemory ? [.. args, "--low-vram"] : args;
    }

    public override async Task<AudioData> MakeAsync(GeneratorServer server, GenerationRequest request, int seed, Action<GenerationStep> step, CancellationToken ct)
    {
        step(GenerationStep.Making);
        var body = Common(request, seed);
        body["lyrics"] = request.Kind == GenerationKind.Vocal ? request.Lyrics : "";
        body["language"] = request.Kind == GenerationKind.Vocal ? request.Language : "";
        return Read(await server.RunAsync("synth", body, "stream=0", ct).ConfigureAwait(false));
    }
}

/// <summary>ACE-Step 1.5: a language model writes audio codes, then the synth renders them.</summary>
internal sealed class AceStepProtocol(GeneratorModel model) : GeneratorProtocol(model)
{
    private const int Tries = 3, CodesPerSecond = 5, LastCode = 63999;

    public override IReadOnlyList<GenerationStep> Steps => [GenerationStep.Loading, GenerationStep.Composing, GenerationStep.Making];

    public override IEnumerable<string> Arguments(IModelStore store, bool lowMemory)
        => ["--models", Path.GetDirectoryName(store.ModelPath(Model.Id)!)!];

    public override async Task<AudioData> MakeAsync(GeneratorServer server, GenerationRequest request, int seed, Action<GenerationStep> step, CancellationToken ct)
    {
        step(GenerationStep.Composing);
        var body = Common(request, seed);
        bool sung = request.Kind == GenerationKind.Vocal && request.Lyrics.Trim().Length > 0;
        body["lyrics"] = sung ? request.Lyrics : "[Instrumental]";
        body["vocal_language"] = sung && request.Language.Length > 0 ? request.Language : "unknown";
        body["use_cot_caption"] = false;
        body["lm_model"] = GeneratorCatalog.AceLm;
        body["synth_model"] = GeneratorCatalog.AceDit;

        JsonObject? score = null;
        for (int t = 0; t < Tries && score is null; t++)
        {
            body["lm_seed"] = seed + 100000 * t;
            var answer = await server.RunAsync("lm", body.DeepClone(), "result=1", ct).ConfigureAwait(false);
            score = Checked(answer, request.AskedSeconds);
        }
        if (score is null) throw new GenerationException(GenerationFailure.NoAudio, Loc.T("generate.error.no_audio"));

        step(GenerationStep.Making);
        foreach (var (name, value) in body)
            if (!score.ContainsKey(name)) score[name] = value?.DeepClone();
        var made = await server.RunAsync("synth", score, "result=1", ct).ConfigureAwait(false);
        // Multipart, and the first part is the audio.
        int head = made.AsSpan().IndexOf("\r\n\r\n"u8);
        return Read(head < 0 ? made : made.AsSpan(head + 4));
    }

    /// <summary>The score if it can be rendered. The language model sometimes stops early, repeats a
    /// few codes for ever, or writes codes that don't exist; the first two are not worth rendering.</summary>
    internal static JsonObject? Checked(byte[] answer, double seconds)
    {
        JsonObject? score;
        try { score = (JsonNode.Parse(answer) as JsonArray)?.FirstOrDefault() as JsonObject; }
        catch (System.Text.Json.JsonException) { return null; }
        var node = score?["audio_codes"];
        if (score is null || node is null) return null;
        bool text = node is JsonValue;
        int[] codes;
        try
        {
            codes = text ? node.GetValue<string>().Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => int.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
                : node.AsArray().Select(c => c!.GetValue<int>()).ToArray();
        }
        catch (Exception e) when (e is FormatException or OverflowException or InvalidOperationException) { return null; }
        if (codes.Length < 0.8 * CodesPerSecond * seconds || codes.Distinct().Count() < 8) return null;
        int bad = codes.Count(c => c is < 0 or > LastCode);
        if (bad == 0) return score;
        if (bad > 0.05 * codes.Length) return null;
        int last = codes.First(c => c is >= 0 and <= LastCode);
        for (int i = 0; i < codes.Length; i++)
            if (codes[i] is < 0 or > LastCode) codes[i] = last;
            else last = codes[i];
        score["audio_codes"] = text ? string.Join(',', codes) : new JsonArray(codes.Select(c => (JsonNode)c).ToArray());
        return score;
    }
}
