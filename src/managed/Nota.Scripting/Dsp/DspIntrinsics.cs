// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The DSP library as the engine lists it (nota_engine_custom_intrinsics_json, research R16):
// the compiler resolves calls against it and the editor completes from it, so the three can
// never disagree. Plus the built-in functions that are single instructions.

using System.Text.Json;

namespace Nota.Scripting.Dsp;

public sealed record DspIntrinsicArg(string Name, double? Default);

public sealed record DspIntrinsic(ushort Id, string Name, string Family, IReadOnlyList<DspIntrinsicArg> Args,
    int Outputs, int State, int Cost, string Rate, string Description)
{
    public int Required => Args.Count(a => a.Default is null);
}

public sealed class DspIntrinsics
{
    private readonly Dictionary<string, DspIntrinsic> _byName;

    public DspIntrinsics(IEnumerable<DspIntrinsic> all)
    {
        All = all.ToList();
        _byName = All.ToDictionary(i => i.Name, StringComparer.Ordinal);
    }

    public IReadOnlyList<DspIntrinsic> All { get; }

    public DspIntrinsic? Find(string name) => _byName.GetValueOrDefault(name);

    public static DspIntrinsics Empty { get; } = new(Array.Empty<DspIntrinsic>());

    /// <summary>Read the engine's catalogue JSON; an unreadable one gives an empty library.</summary>
    public static DspIntrinsics FromJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var list = new List<DspIntrinsic>();
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                var args = new List<DspIntrinsicArg>();
                foreach (var a in e.GetProperty("args").EnumerateArray())
                    args.Add(new DspIntrinsicArg(a.GetProperty("name").GetString() ?? "",
                        a.TryGetProperty("default", out var d) ? d.GetDouble() : null));
                list.Add(new DspIntrinsic((ushort)e.GetProperty("id").GetInt32(), e.GetProperty("name").GetString() ?? "",
                    e.GetProperty("family").GetString() ?? "", args, e.GetProperty("outputs").GetInt32(),
                    e.GetProperty("state").GetInt32(), e.GetProperty("cost").GetInt32(),
                    e.GetProperty("rate").GetString() ?? "any", e.GetProperty("description").GetString() ?? ""));
            }
            return new DspIntrinsics(list);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return Empty;
        }
    }

    /// <summary>Functions that are one instruction: name → (opcode, argument count).</summary>
    public static readonly IReadOnlyDictionary<string, (DspOp Op, int Args)> Builtins = new Dictionary<string, (DspOp, int)>
    {
        ["sin"] = (DspOp.Sin, 1), ["cos"] = (DspOp.Cos, 1), ["tan"] = (DspOp.Tan, 1), ["tanh"] = (DspOp.Tanh, 1),
        ["exp"] = (DspOp.Exp, 1), ["log"] = (DspOp.Log, 1), ["sqrt"] = (DspOp.Sqrt, 1), ["abs"] = (DspOp.Abs, 1),
        ["floor"] = (DspOp.Floor, 1), ["ceil"] = (DspOp.Ceil, 1), ["round"] = (DspOp.Round, 1),
        ["pow"] = (DspOp.Pow, 2), ["min"] = (DspOp.Min, 2), ["max"] = (DspOp.Max, 2),
        ["clamp"] = (DspOp.Clamp, 3), ["wrap"] = (DspOp.Wrap, 2), ["fold"] = (DspOp.Fold, 2),
    };

    /// <summary>Constants: fixed numbers, and the transport values read per sample.</summary>
    public static readonly IReadOnlyDictionary<string, double> Constants = new Dictionary<string, double>
    {
        ["pi"] = Math.PI, ["tau"] = 2 * Math.PI, ["e"] = Math.E,
    };

    public static readonly IReadOnlyDictionary<string, DspGlobal> Globals = new Dictionary<string, DspGlobal>
    {
        ["sr"] = DspGlobal.SampleRate, ["bpm"] = DspGlobal.Bpm, ["beat"] = DspGlobal.Beat, ["playing"] = DspGlobal.Playing,
    };
}
