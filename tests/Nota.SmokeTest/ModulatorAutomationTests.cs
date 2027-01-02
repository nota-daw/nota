// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Automation lanes on Modular's CV nodes (specs/164): the fields that take one, saving and
// loading with new node ids, removing a node, and the MCP target.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --cv-automation`.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

internal static class ModulatorAutomationTests
{
    private static readonly AutomationPoint[] Curve = [new(0, 0.2f), new(4, 0.8f, 0.3f)];

    public static IEnumerable<(bool ok, string label)> Run() => Fields().Concat(Files()).Concat(Tools());

    private static IEnumerable<(bool, string)> Fields()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddAudio();
        foreach (var kind in Enum.GetValues<ModulatorKind>())
        {
            int id = track.Modulation.AddId(kind);
            var known = ModulatorFields.Of(kind).Select(f => f.Id).ToHashSet();
            var taken = Enumerable.Range(-1, 21).Where(f => track.Automation.Add(AutomationTarget.ModulatorParameter, id, f) >= 0).ToHashSet();
            yield return (id > 0 && known.SetEquals(taken), $"cv lanes: {kind} takes lanes on [{string.Join(' ', known.Order())}] and no other field (engine: [{string.Join(' ', taken.Order())}])");
            foreach (var f in ModulatorFields.Of(kind))
            {
                bool ends = true;
                foreach (float end in new[] { f.Min, f.Max })
                {
                    track.Modulation.SetFieldById(id, f.Id, end);
                    ends &= Math.Abs(track.Modulation.ReadFieldById(id, f.Id) - end) < 1e-4f;
                }
                if (!ends) yield return (false, $"cv lanes: {kind} {f.Name} reaches both ends of its range");
            }
        }
        yield return (track.Automation.Add(AutomationTarget.ModulatorParameter, 9999, ModulatorFields.Depth) < 0, "cv lanes: a node that is not there takes none");

        var other = eng.Tracks.AddAudio();
        int a = other.Modulation.AddId(ModulatorKind.Lfo), b = other.Modulation.AddId(ModulatorKind.Macro);
        int la = other.Automation.Add(AutomationTarget.ModulatorParameter, a, ModulatorFields.Depth);
        other.Automation.SetPoints(la, Curve);
        other.Automation.SetPoints(other.Automation.Add(AutomationTarget.ModulatorParameter, b, ModulatorFields.Depth), Curve);
        other.Modulation.RemoveById(a);
        bool one = other.Automation.Count == 1 && other.Automation.TryGetInfo(0, out var left) && left.DeviceIndex == b;
        bool back = eng.History.Undo() && other.Automation.Count == 2;
        yield return (one && back, $"cv lanes: a removed node takes its lanes with it and undo brings both back ({one}/{back})");
    }

    private static IEnumerable<(bool, string)> Files()
    {
        using var eng = new Nota.Engine.Engine();
        foreach (var track in new[] { eng.Tracks.AddAudio(), eng.Tracks.Master })
        {
            int gone = track.Modulation.AddId(ModulatorKind.Lfo);
            int kept = track.Modulation.AddId(ModulatorKind.Macro);
            track.Modulation.RemoveById(gone);   // so the ids a load hands out differ from the saved ones
            track.Automation.SetPoints(track.Automation.Add(AutomationTarget.ModulatorParameter, kept, ModulatorFields.Depth), Curve);
        }
        var doc = ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>());
        using var again = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(doc, again.Project(), "");
        foreach (var (name, track) in new[] { ("a track", again.Tracks.At(0)!), ("the master", again.Tracks.Master) })
        {
            bool found = track.Automation.Count == 1 && track.Automation.TryGetInfo(0, out var info)
                && info.Target == AutomationTarget.ModulatorParameter && track.Modulation.GetKindById(info.DeviceIndex) == ModulatorKind.Macro
                && info.ParameterIndex == ModulatorFields.Depth;
            bool points = found && track.Automation.GetPoints(0).SequenceEqual(Curve);
            yield return (found && points && warnings.Count == 0 && doc.FormatVersion == ProjectService.CurrentFormatVersion,
                $"cv lanes: on {name}, a saved lane finds its node again with its curve ({found}/{points}; {string.Join("; ", warnings)})");
        }
    }

    private static IEnumerable<(bool, string)> Tools()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddAudio();
        int node = track.Modulation.AddId(ModulatorKind.Lfo);
        var tools = new AutomationTools(eng.Tracks, eng.History, new SyncDispatch(), new NoRefresh());
        int lane = tools.AddAutomationLane(track.Id, "cv_param", node, ModulatorFields.RateHz).Result;
        var listed = tools.ListAutomation(track.Id).Result;
        yield return (lane > 0 && listed.Length == 1 && listed[0].Target == "cv_param" && listed[0].Id == lane, "MCP lanes: cv_param adds a lane on a node's field");
        string refusal = "";
        try { _ = tools.AddAutomationLane(track.Id, "cv_param", node, 1).Result; }
        catch (Exception e) { refusal = (e.InnerException ?? e).Message; }
        yield return (refusal.Contains($"{node} = Lfo") && refusal.Contains("2 Rate (Hz)"), $"MCP lanes: a wrong cv_param says what there is ({refusal})");
    }
}
