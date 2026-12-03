// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Reflection;
using Nota.Infrastructure;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

internal static class Serum2AdapterTests
{
    private const string SerumId = "VST3-Serum 2-3dfe7ae4-c441d38e";

    public static void Run(Action<bool, string> check)
    {
        var engine = DispatchProxy.Create<IAudioEngine, Serum2HostSpy>();
        var spy = (Serum2HostSpy)(object)engine;
        var tools = new Serum2Tools(engine, new SyncDispatch(), new NoRefresh());
        var instances = tools.Find().GetAwaiter().GetResult();
        check(instances.Select(i => (i.TrackId, i.Status)).SequenceEqual([(1, "loaded"), (3, "unsupported_identity")]),
            "Serum 2 adapter distinguishes the verified instrument from Serum 2 FX and unfamiliar identities");

        var first = tools.Inspect(1, limit: 1).GetAwaiter().GetResult();
        var filters = tools.Inspect(1, "filters").GetAwaiter().GetResult();
        check(first.Total == 3 && first.NextOffset == 1 && filters.Controls.Single() is
            { Id: "2000003", DisplayValue: "640 Hz", OptionCount: 2, Editable: true }
            && filters.Controls[0].Options!.SequenceEqual(["Low", "High"]) && spy.Writes == 0,
            "Serum 2 inspection paginates, categorizes and exposes host display metadata without edits");

        var edit = tools.SetControl(1, "filter 1 freq", 0.7f).GetAwaiter().GetResult();
        check(edit.PreviousValue == 0.5f && edit.Control.Value == 0.7f && edit.MatchedRequestedValue && spy.Writes == 1,
            "Serum 2 edit resolves the stable ID at its live index and verifies readback");
        spy.StaleMapping = true;
        try { tools.SetControl(1, "Filter 1 Freq", 0.2f).GetAwaiter().GetResult(); }
        catch (InvalidOperationException) { check(spy.Writes == 1, "a stale Serum 2 mapping is rejected before writing"); return; }
        check(false, "a stale Serum 2 mapping is rejected before writing");
    }

    public static void RunReal(string catalogPath, Action<bool, string> check)
    {
        string scratch = Directory.CreateTempSubdirectory("nota-serum2-").FullName;
        File.Copy(catalogPath, Path.Combine(scratch, "plugins.xml"));
        NotaEngine.SetDataDir(scratch);
        try
        {
            int catalog = Enumerable.Range(0, NotaEngine.PluginCount)
                .Single(i => NotaEngine.PluginId(i) == SerumId);
            using var engine = new NotaEngine();
            int track = engine.AddPluginInstrumentTrack(catalog);
            engine.WaitPluginLoads(60000);
            var tools = new Serum2Tools(engine, new SyncDispatch(), new NoRefresh());
            var instance = tools.Find().GetAwaiter().GetResult().Single();
            var state = engine.GetPluginState(track, -1);
            var inventory = tools.Inspect(track).GetAwaiter().GetResult();
            check(instance.TrackId == track && instance.Status == "loaded" && inventory.Total > 2000,
                $"disposable Serum 2 instance discovered with {inventory.Total} exposed controls");
            check(state.Length > 0 && state.SequenceEqual(engine.GetPluginState(track, -1)),
                "Serum 2 inspection preserves the live plugin state");
            int verified = 0;
            foreach (string category in new[] { "oscillators", "filters", "envelopes", "lfos", "macros", "global" })
            {
                int offset = 0;
                do
                {
                    var page = tools.Inspect(track, category, offset, 128).GetAwaiter().GetResult();
                    foreach (var control in page.Controls.Where(c => c.Editable))
                    {
                        verified++;
                        float target = control.Value < 0.5f ? 1 : 0;
                        var edit = tools.SetControl(track, control.Name, target).GetAwaiter().GetResult();
                        bool undone = engine.Undo();
                        var restored = tools.Inspect(track, category, offset, 128).GetAwaiter().GetResult()
                            .Controls.Single(c => c.Id == control.Id);
                        check(edit.MatchedRequestedValue && undone && Math.Abs(restored.Value - control.Value) < 0.0001f,
                            $"Serum 2 {control.Name} changes, reads back and undoes");
                    }
                    offset = page.NextOffset ?? -1;
                } while (offset >= 0);
            }
            check(verified == 30, $"all 30 named Serum 2 mappings verified ({verified} tested)");
        }
        finally
        {
            NotaEngine.SetDataDir(null);
            Directory.Delete(scratch, true);
        }
    }
}

public class Serum2HostSpy : DispatchProxy
{
    public bool StaleMapping { get; set; }
    public int Writes { get; private set; }
    private float _value = 0.5f;

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        var a = args ?? [];
        return method?.Name switch
        {
            "get_TrackCount" => 3,
            "TryGetTrackInfo" => TrackInfo(a),
            "TrackInstrumentPluginId" => (int)a[0]! switch
            {
                1 => "VST3-Serum 2-97d12514-c441d38e",
                2 => "VST3-Serum 2 FX-3dfe7ae4-c445b4f4",
                _ => "VST3-Serum 2-unknown",
            },
            "GetTrackName" => "Test instrument",
            "DevicePluginLoadState" => PluginLoadState.Loaded,
            "PluginParamCount" => 3,
            "PluginParamId" => new[] { "500000000", "2000003", "3000000" }[(int)a[2]!],
            "PluginParamName" => new[] { "CC0 Chan 1", StaleMapping ? "Unexpected" : "Filter 1 Freq", "Env 1 Attack" }[(int)a[2]!],
            "PluginParamGet" => _value,
            "PluginParamText" => "640 Hz",
            "PluginParamDefault" => 0.5f,
            "PluginParamSteps" => 2,
            "PluginParamStepText" => (int)a[3]! == 0 ? "Low" : "High",
            "PluginParamSet" => Write(a),
            "WaitPluginLoads" => 0,
            "BeginMixGesture" => 1,
            "EndMixGesture" or "BeginUndoGroup" or "EndUndoGroup" => null,
            _ => throw new NotSupportedException(method?.Name),
        };
    }

    private static bool TrackInfo(object?[] args)
    {
        args[1] = new NotaTrackInfo { Id = (int)args[0]! + 1 };
        return true;
    }

    private object? Write(object?[] args)
    {
        if ((int)args[2]! != 1) throw new InvalidOperationException("Wrong parameter index.");
        _value = (float)args[3]!;
        Writes++;
        return null;
    }
}
