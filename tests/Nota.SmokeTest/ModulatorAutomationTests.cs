// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Automation lanes on Modular's CV nodes (specs/164): the fields that take one, saving and
// loading with new node ids, removing a node, and the MCP target.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --cv-automation`.

using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

internal static class ModulatorAutomationTests
{
    private static readonly AutomationPoint[] Curve = [new(0, 0.2f), new(4, 0.8f, 0.3f)];

    public static IEnumerable<(bool ok, string label)> Run() => Fields().Concat(Cycles()).Concat(Files()).Concat(Tools());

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

    // The lane's clock is what LFO, Random and Steps play (specs/170), also with a cable on top.
    private static IEnumerable<(bool, string)> Cycles()
    {
        foreach (var kind in new[] { ModulatorKind.Lfo, ModulatorKind.Random, ModulatorKind.Steps })
        {
            float[] Play(Action<Track, int> rate, double from = 0)
            {
                using var eng = new Nota.Engine.Engine();
                var track = eng.Tracks.AddAudio();
                int id = track.Modulation.AddId(kind), pan = track.Devices.AddAudioEffectIndex(4);
                track.Modulation.SetFieldById(id, ModulatorFields.Seed, 7);
                track.Modulation.SetFieldById(id, ModulatorFields.TempoSync, 0);
                track.Modulation.SetFieldById(id, ModulatorFields.RateUnit, 1);
                track.Modulation.SetFieldById(id, ModulatorFields.RateHz, 2);
                rate(track, id);
                track.Modulation.RestoreCvRoute(new(0, id, -1, -1, -1, -1, 0, -1, pan, -1, -1, 0, 0.5f), 0, 0);
                eng.Transport.Seek(from);
                eng.Transport.Play();
                var block = new float[2 * 480];
                var seen = new float[200];
                for (int i = 0; i < seen.Length; i++) { eng.RenderOffline(block, 480, 48000); seen[i] = track.Modulation.GetValueById(id); }
                return seen;
            }
            static void Lane(Track t, int id, params AutomationPoint[] points) =>
                t.Automation.SetPoints(t.Automation.Add(AutomationTarget.ModulatorParameter, id, ModulatorFields.RateHz), points);
            static float Apart(float[] a, float[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max();
            var still = Play((_, _) => { });
            var flat = Play((t, id) => Lane(t, id, new AutomationPoint(0, 2)));
            var faster = Play((t, id) => Lane(t, id, new AutomationPoint(0, 2), new AutomationPoint(4, 12)));
            yield return (still.Max() - still.Min() > 0.3f && Apart(still, flat) < 1e-3f && Apart(still, faster) > 0.3f,
                $"cv lanes: a rate lane drives {kind} (flat {Apart(still, flat):G3}, rising {Apart(still, faster):G3})");
            void Push(Track t, int id, float depth)
            {
                int macro = t.Modulation.AddId(ModulatorKind.Macro);
                t.Modulation.SetFieldById(macro, ModulatorFields.Depth, 1);
                t.Modulation.RestoreCvRoute(new(0, macro, -1, -1, -1, -1, 3, -1, id, -1, -1, ModulatorFields.RateHz, depth), 0, 0);
            }
            var resting = Play((t, id) => { Lane(t, id, new AutomationPoint(0, 2)); Push(t, id, 0); });
            void Rising(Track t, int id) => Lane(t, id, new AutomationPoint(0, 2), new AutomationPoint(4, 12));
            var alone = Play(Rising, 3);
            var silent = Play((t, id) => { Rising(t, id); Push(t, id, 0); }, 3);
            yield return (alone.Max() - alone.Min() > 0.3f && Apart(alone, silent) < 1e-3f,
                $"cv lanes: a cable at 0 % leaves {kind} where its rate lane puts it ({Apart(alone, silent):G3})");
            var pushed = Play((t, id) => { Lane(t, id, new AutomationPoint(0, 2)); Push(t, id, 0.3f); });
            yield return (Apart(still, resting) < 2e-2f && Apart(still, pushed) > 0.3f,
                $"cv lanes: a cable moves the rate on top of {kind}'s lane (at 0 % {Apart(still, resting):G3}, at 30 % {Apart(still, pushed):G3})");
        }

        // A cable turned down while the song plays leaves the cycle where it is, until the song starts again.
        {
            using var eng = new Nota.Engine.Engine();
            var track = eng.Tracks.AddAudio();
            int id = track.Modulation.AddId(ModulatorKind.Lfo), macro = track.Modulation.AddId(ModulatorKind.Macro);
            track.Modulation.SetFieldById(id, ModulatorFields.TempoSync, 0);
            track.Modulation.SetFieldById(id, ModulatorFields.RateUnit, 1);
            track.Automation.SetPoints(track.Automation.Add(AutomationTarget.ModulatorParameter, id, ModulatorFields.RateHz), [new(0, 0.2f)]);
            track.Modulation.SetFieldById(macro, ModulatorFields.Depth, 1);
            track.Modulation.SetCvRoute(0, new(0, macro, -1, -1, -1, -1, 3, -1, id, -1, -1, ModulatorFields.RateHz, 0.1f));
            float[] Next(int blocks) => [.. Enumerable.Range(0, blocks).Select(_ => { eng.RenderOffline(new float[2 * 480], 480, 48000); return track.Modulation.GetValueById(id); })];
            static double Sine(double seconds) => Math.Sin(2 * Math.PI * 0.2 * seconds);
            eng.Transport.Play();
            float before = Next(70)[^1];
            track.Modulation.SetCvLinkDepth(0, 0);
            var after = Next(200);
            double jump = Math.Abs(after[0] - before), off = after.Select((v, i) => Math.Abs(v - Sine(0.7 + i * 0.01))).Max();
            eng.Transport.Stop(); eng.Transport.Seek(0); eng.Transport.Play();
            double again = Math.Abs(Next(20)[^1] - Sine(0.19));
            yield return (jump < 0.1 && off > 0.1 && again < 0.03,
                $"cv lanes: a rate cable turned down does not jump the cycle (step {jump:G3}, off the lane {off:G3}, after a restart {again:G3})");
        }

        foreach (float shape in new[] { 5f, 6f })
        {
            using var eng = new Nota.Engine.Engine();
            var track = eng.Tracks.AddAudio();
            int id = track.Modulation.AddId(ModulatorKind.Lfo);
            track.Automation.SetPoints(track.Automation.Add(AutomationTarget.ModulatorParameter, id, ModulatorFields.Choice), [new(0, shape)]);
            eng.Transport.Play();
            eng.RenderOffline(new float[2 * 480], 480, 48000);
            float now = track.Modulation.ReadFieldById(id, ModulatorFields.Choice);
            yield return (now == shape, $"cv lanes: a Waveform lane plays shape {shape} ({now})");
        }

        // A parameter drives the depth of another parameter's cable, with no modulator anywhere.
        float Gain(float depth)
        {
            using var eng = new Nota.Engine.Engine();
            var track = eng.Tracks.AddAudio();
            int from = track.Devices.AddAudioEffectIndex(4), to = track.Devices.AddAudioEffectIndex(4);
            track.Devices.SetAudioEffectParameter(from, 0, track.Devices.GetAudioEffectParameterMax(from, 0));
            track.Modulation.SetCvRoute(0, new(1, -1, from, -1, -1, 0, 0, -1, to, -1, -1, 0, 0));
            int number = track.Modulation.GetCvRoute(0)!.Value.Number;
            track.Modulation.SetCvRoute(0, new(1, -1, from, -1, -1, 0, 4, -1, number, -1, -1, 0, depth));
            eng.Transport.Play();
            for (int i = 0; i < 8; i++) eng.RenderOffline(new float[2 * 480], 480, 48000);
            return track.Modulation.CvLinkCount == 2 ? track.Devices.GetAudioEffectParameter(to, 0) : float.NaN;
        }
        float rest = Gain(0), driven = Gain(-0.5f);
        yield return (Math.Abs(rest - driven) > 0.1f, $"cv lanes: a parameter drives a cable's depth without any modulator ({rest:G3} to {driven:G3})");

        // A Phase lane is heard whatever unit Phase is shown in, and a move by hand is one undo step there.
        foreach (int unit in new[] { 0, 1, 2, 3 })
        {
            using var eng = new Nota.Engine.Engine();
            var mods = eng.Tracks.AddAudio().Modulation;
            int id = mods.AddId(ModulatorKind.Lfo);
            mods.SetFieldById(id, ModulatorFields.PhaseUnit, unit);
            var lanes = eng.Tracks.At(0)!.Automation;
            lanes.SetPoints(lanes.Add(AutomationTarget.ModulatorParameter, id, ModulatorFields.Phase), [new(0, 0.5f)]);
            eng.Transport.Play();
            eng.RenderOffline(new float[2 * 480], 480, 48000);
            double place = mods.ReadCycle(id);
            yield return (place is > 0.45 and < 0.6, $"cv lanes: a Phase lane plays with Phase in unit {unit} ({place:G3})");
            eng.Transport.Stop();
            lanes.Remove(0);
            float Time() => mods.ReadFieldById(id, unit switch { 0 => ModulatorFields.Phase, 1 => ModulatorFields.PhaseBeats, _ => ModulatorFields.PhaseMs });
            float was = Time();
            eng.History.Clear();
            MixEdit.Step(eng.Mixer, () => mods.SetFieldById(id, ModulatorFields.Phase, 0.25f), MixGestureTarget.ModulatorParameter(eng.Tracks.At(0)!.Id, id, ModulatorFields.Phase));
            float moved = Time();
            yield return (Math.Abs(moved - was / 2) < was * 0.01f && eng.History.Undo() && Time() == was && !eng.History.CanUndo,
                $"modulation: Phase in unit {unit} moves and comes back as one undo step ({was:G4}, {moved:G4}, {Time():G4})");
        }

        // A cable on Rate leaves the time picked for Phase as it is.
        {
            using var eng = new Nota.Engine.Engine();
            var mods = eng.Tracks.AddAudio().Modulation;
            int id = mods.AddId(ModulatorKind.Lfo), by = mods.AddId(ModulatorKind.Lfo);
            mods.SetFieldById(by, ModulatorFields.Choice, 3); // square: 1 at the start
            mods.SetFieldById(id, ModulatorFields.TempoSync, 0);
            mods.SetFieldById(id, ModulatorFields.PhaseUnit, 2);
            mods.SetFieldById(id, ModulatorFields.Phase, 0.25f);
            float own = mods.ReadFieldById(id, ModulatorFields.PhaseMs);
            mods.SetCvRoute(0, new(0, by, -1, -1, -1, -1, 3, -1, id, -1, -1, ModulatorFields.RateHz, 0.3f));
            eng.Transport.Play();
            eng.RenderOffline(new float[2 * 480], 480, 48000);
            bool rateMoved = Math.Abs(mods.ReadLiveField(id, ModulatorFields.RateHz) - mods.ReadFieldById(id, ModulatorFields.RateHz)) > 0.01f;
            mods.SetFieldById(id, ModulatorFields.Phase, 0.25f);
            float now = mods.ReadFieldById(id, ModulatorFields.PhaseMs);
            yield return (rateMoved && own > 0 && now == own, $"modulation: a cable on Rate does not change the time Phase is set to ({rateMoved}, {own:G4}, {now:G4})");
        }

        // Rnd is drawn with the values it plays.
        {
            using var eng = new Nota.Engine.Engine();
            var mods = eng.Tracks.AddAudio().Modulation;
            int id = mods.AddId(ModulatorKind.Lfo);
            mods.SetFieldById(id, ModulatorFields.Choice, 4);
            mods.SetFieldById(id, ModulatorFields.Depth, 1);
            var drawn = new float[8];
            mods.ReadPreview(id, drawn);
            eng.Transport.Play();
            eng.RenderOffline(new float[2 * 480], 480, 48000);
            float played = mods.GetValueById(id);
            yield return (drawn.Distinct().Count() > 4 && Math.Abs(drawn[0] - played) < 1e-4f, $"modulation: the Rnd graph shows what plays ({drawn[0]:G3}, {played:G3})");
        }

        // Tracks copied together: a cable into a rack on another of them goes into that rack's copy.
        foreach (bool clipboard in new[] { false, true })
        {
            using var eng = new Nota.Engine.Engine();
            var from = eng.Tracks.AddAudio();
            var to = eng.Tracks.AddAudio();
            int id = from.Modulation.AddId(ModulatorKind.Lfo);
            int at = to.Devices.AddAudioEffectIndex(5);
            var rack = to.Devices.EffectRackAt(at);
            int chain = rack.AddChain(), slot = rack.AddAudioEffect(chain, 4);
            int link = from.Modulation.AddNestedCvLink(0, id, -1, -1, -1, -1, 0, to.Id, at, chain, slot, 0);
            int[] copies = clipboard && eng.Tracks.Copy([from.Id, to.Id]) ? eng.Tracks.PasteAfter(to.Id) : [.. eng.Tracks.Duplicate([from.Id, to.Id]).Select(t => t.Id)];
            var route = copies.Length == 2 ? eng.Tracks.FindById(copies[0])!.Modulation.GetCvRoute(0)?.Route : null;
            yield return (link >= 0 && route is { } r && r.TargetTrack == copies[1] && r.TargetChain == chain && r.TargetSlot == slot,
                $"modulation: a cable into another copied track's rack follows it ({(clipboard ? "paste" : "duplicate")}, {route})");
        }

        using var engine = new Nota.Engine.Engine();
        var owner = engine.Tracks.AddAudio();
        int lfo = owner.Modulation.AddId(ModulatorKind.Lfo);
        owner.Automation.Add(AutomationTarget.ModulatorParameter, lfo, ModulatorFields.Choice);
        owner.Automation.Add(AutomationTarget.ModulatorParameter, lfo, ModulatorFields.Phase);
        owner.Modulation.SetCvRoute(0, new(0, lfo, -1, -1, -1, -1, 3, -1, lfo, -1, -1, ModulatorFields.Phase, 0.25f));
        int number = owner.Modulation.GetCvRoute(0)!.Value.Number;
        foreach (var (name, target, set, read) in new (string, MixGestureTarget, Action<float>, Func<float>)[]
        {
            ("a modulator's Min", MixGestureTarget.ModulatorParameter(owner.Id, lfo, ModulatorFields.Min),
                v => owner.Modulation.SetFieldById(lfo, ModulatorFields.Min, v), () => owner.Modulation.ReadFieldById(lfo, ModulatorFields.Min)),
            ("a cable's depth", MixGestureTarget.CableDepth(owner.Id, number),
                v => owner.Modulation.SetCvLinkDepth(0, v), () => owner.Modulation.GetCvRoute(0)!.Value.Route.Depth),
        })
        {
            float was = read();
            engine.History.Clear();
            int gesture = engine.Mixer.BeginMixGesture(target);
            set(0.5f); set(0.75f);
            engine.Mixer.EndMixGesture(gesture);
            bool undone = engine.History.Undo() && read() == was && !engine.History.CanUndo;
            yield return (gesture > 0 && undone && engine.History.Redo() && read() == 0.75f, $"modulation: moving {name} is one undo step ({gesture}, {was:G3}, {read():G3})");
        }
        owner.Modulation.RemoveRoutingCv(owner.Modulation.GetRoutingCvId(0));
        int lost = owner.Modulation.Replace(lfo, ModulatorKind.Steps);
        bool kept = owner.Automation.Count == 1 && owner.Automation.TryGetInfo(0, out var left) && left.ParameterIndex == ModulatorFields.Phase;
        bool back = engine.History.Undo() && owner.Automation.Count == 2;
        yield return (lost == 1 && kept && back, $"cv lanes: Replace keeps the lanes the new modulator has, and undo brings the rest back ({lost}/{kept}/{back})");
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
