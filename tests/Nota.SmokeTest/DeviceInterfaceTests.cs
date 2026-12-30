// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// specs/143 part A: one device interface. The four device tools reach every profile the per-device
// tools served, read the same values, change devices all or nothing in one undo step, and fall back
// to raw parameters for any device. The tool list shrinks.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application.Tools;
using Nota.Engine;
using Nota.Mcp;
using Nota.Mcp.Assistant;
using Nota.Mcp.Devices;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

internal static class DeviceInterfaceTests
{
    // The 78 per-device tools spec 143 removes (contracts/migration.md).
    internal static readonly string[] Removed =
    [
        "get_device_params", "set_device_param", "get_device_text", "device_action", "read_dynamics", "read_filter_motion",
        "read_vintage", "read_valve", "read_utility", "read_shutter", "read_auto_shift", "read_beat_repeat", "read_ceiling",
        "read_crush", "read_forge", "set_forge", "set_forge_stage", "read_level", "set_level", "level_match", "read_orbit",
        "read_flanger", "set_flanger", "read_phaser", "set_phaser", "read_chorus", "set_chorus", "read_dynamic_eq",
        "set_dynamic_eq_band", "set_dynamic_eq", "read_eq3", "set_eq3", "read_eq8", "set_eq8_band", "set_eq8", "read_analyzer",
        "get_instrument_params", "set_instrument_param", "set_instrument_param_by_id", "read_physical", "read_pendulum",
        "set_pendulum", "read_keys", "set_keys", "get_midi_fx_params", "set_midi_fx_param", "get_arp", "set_arp", "set_arp_lane",
        "set_arp_step", "restart_arp", "get_chord", "set_chord", "set_chord_shift", "get_scale", "set_scale", "set_scale_note",
        "get_length", "set_length", "get_velocity", "set_velocity", "get_random", "set_random", "get_plugin_params",
        "set_plugin_param", "read_sampler", "set_sampler", "read_mosaic", "set_mosaic", "read_twin",
        "get_chain_instrument_params", "set_chain_instrument_param", "get_rack_chain_midi_fx_params",
        "set_rack_chain_midi_fx_param", "get_effect_rack_chain_params", "set_effect_rack_chain_param",
        "get_midi_rack_chain_params", "set_midi_rack_chain_param",
    ];

    private static readonly string[] Added = ["describe_device", "get_device_state", "set_device_params", "run_device_action"];

    // Part B's skill tools (list_skills, search_skills, get_skill), which replace the device guides.
    private static readonly string[] SkillToolsAdded = ["list_skills", "search_skills", "get_skill"];

    // Part C's download tools: skills from the registry, plug-ins and sample packs from Nota's stores.
    private static readonly string[] DownloadToolsAdded = ["list_downloads", "install_downloads", "remove_downloads"];

    // Generate audio (specs/152).
    private static readonly string[] GenerateToolsAdded = ["generate_audio"];

    // Tool count before spec 143 part A; the budget check keeps the list from growing back.
    private const int ToolsBefore = 407;

    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        var services = new ServiceCollection();
        AssistantToolTests.AddCapabilities(services, e);
        services.AddSingleton<IEngineDispatch>(new SyncDispatch());
        services.AddSingleton<IArrangementRefresh>(new NoRefresh());
        // The Mosaic tools also browse packs and presets; the readers here need none of them.
        services.AddSingleton<Nota.Application.IMosaicPacks>(new Nota.Infrastructure.Mosaic.MosaicPackLibrary(
            Path.Combine(Path.GetTempPath(), "nota-device-interface-packs")));
        services.AddSingleton<Nota.Application.IFactoryPresets>(new Nota.Infrastructure.FactoryPresetCatalog());
        services.AddSingleton<Nota.Application.IPresetStore>(sp0 => new Nota.Infrastructure.PresetStore(e.Tracks, e.History,
            sp0.GetRequiredService<Nota.Application.Samples.SampleProvenance>(), e.Audio));
        using var sp = services.BuildServiceProvider();
        var tools = ActivatorUtilities.CreateInstance<DeviceInterfaceTools>(sp);
        var devices = ActivatorUtilities.CreateInstance<DeviceTools>(sp);
        var midi = ActivatorUtilities.CreateInstance<MidiFxTools>(sp);

        foreach (var r in Catalog(sp)) yield return r;
        foreach (var r in Profiles()) yield return r;
        foreach (var r in EveryProfile(e, sp, tools)) yield return r;

        var audio = e.Tracks.AddAudio();
        int phaser = audio.Devices.AddAudioEffectIndex(24);
        int eq = audio.Devices.AddAudioEffectIndex(0);
        int level = audio.Devices.AddAudioEffectIndex(18);
        var phaserRef = new DeviceRef(audio.Id, "audio", phaser);
        var eqRef = new DeviceRef(audio.Id, "audio", eq);

        // describe_device: identity, profile values, parts and readouts.
        var d = tools.DescribeDevice(eqRef).Result;
        yield return (d.Identity.Kind == 0 && d.Profile?.Slug == "nota-eq-8" && d.Profile.Parts.Any(p => p.Name == "band" && p.Count == 8)
            && d.Profile.Values.Length > 0 && d.Profile.Readouts.Any(r => r.Name == "bands") && d.Parameters is Array { Length: > 0 }
            && d.Skill == "nota-eq-8",
            "describe_device: EQ-8 has its profile, the band part, readouts, raw parameters and its skill");

        // Parity: the profile readouts are what the old reader returns.
        var state = tools.GetDeviceState(phaserRef).Result;
        var old = devices.ReadPhaser(audio.Id, phaser).Result;
        yield return (Same(state.Readouts, old) && state.Identity.Profile == "nota-phaser" && state.Summary.Length > 0,
            "get_device_state: Phaser readouts equal the per-device reader's");

        // set_device_params with values: one undo step, read back in units.
        e.History.Clear();
        var set = tools.SetDeviceParams(phaserRef, Values(new { stages = 8, mixPercent = 40.0 })).Result;
        var phaserNow = devices.ReadPhaser(audio.Id, phaser).Result;
        yield return (phaserNow.Stages == 8 && Math.Abs(phaserNow.MixPercent - 40) < 0.6 && Same(set.Readouts, phaserNow),
            "set_device_params: values in units change the device and the state reads back");
        yield return (e.History.Undo() && devices.ReadPhaser(audio.Id, phaser).Result.Stages == old.Stages
            && Math.Abs(devices.ReadPhaser(audio.Id, phaser).Result.MixPercent - old.MixPercent) < 0.6 && !e.History.CanUndo,
            "set_device_params: one undo reverts the whole call");

        // All or nothing: a bad name and a bad type are both reported and nothing changes.
        var before = devices.ReadPhaser(audio.Id, phaser).Result;
        string error = Error(() => tools.SetDeviceParams(phaserRef, Values(new { stages = 4, bogus = 1, mixPercent = "loud" })).Wait());
        var after = devices.ReadPhaser(audio.Id, phaser).Result;
        yield return (error.Contains("bogus") && error.Contains("mixPercent") && Same(before, after) && !e.History.CanUndo,
            $"set_device_params: invalid values change nothing and list every problem ({error})");

        // A raw edit that cannot apply stops the values beside it too.
        error = Error(() => tools.SetDeviceParams(phaserRef, Values(new { stages = 4 }),
            raw: [new DeviceInterfaceTools.RawEdit(Index: 99999, Value: 0.5f), new DeviceInterfaceTools.RawEdit(Index: 0, Value: 1e9f)]).Wait());
        after = devices.ReadPhaser(audio.Id, phaser).Result;
        yield return (error.Contains("raw[0].index") && error.Contains("raw[1].value") && after.Stages == before.Stages && !e.History.CanUndo,
            $"set_device_params: a bad raw index or value keeps the values beside it from applying ({error})");

        // Parts: an EQ-8 band in its own numbering.
        tools.SetDeviceParams(eqRef, Values(new { on = true, freqHz = 1000.0, gainDb = 6.0 }), part: "band",
            partIndex: JsonSerializer.SerializeToElement(3)).Wait();
        var band = devices.ReadEq8(audio.Id, eq).Result.Bands.First(b => b.Band == 3);
        yield return (band.On && Math.Abs(band.FreqHz - 1000) < 5 && Math.Abs(band.GainDb - 6) < 0.1,
            "set_device_params: part band 3 edits that EQ-8 band");
        error = Error(() => tools.SetDeviceParams(eqRef, Values(new { on = true }), part: "stage",
            partIndex: JsonSerializer.SerializeToElement(1)).Wait());
        yield return (error.Contains("part"), "set_device_params: an unknown part is refused");

        // Raw fallback by index, same values the per-device raw tool wrote.
        var raw0 = devices.GetDeviceParams(audio.Id, phaser).Result[0];
        float target = raw0.Min + (raw0.Max - raw0.Min) * 0.25f;
        tools.SetDeviceParams(phaserRef, raw: [new DeviceInterfaceTools.RawEdit(Index: 0, Value: target)]).Wait();
        yield return (Math.Abs(devices.GetDeviceParams(audio.Id, phaser).Result[0].Value - target) < 1e-4,
            "set_device_params: raw edits by index reach any parameter");

        // Actions: a named profile action and a numbered command.
        // Level's MATCH needs measured audio: reaching that answer shows the action ran on that device.
        error = Error(() => tools.RunDeviceAction(new DeviceRef(audio.Id, "audio", level), action: "match").Wait());
        yield return (error.Contains("measured"), $"run_device_action: Level match runs on the Level ({error})");
        var reset = tools.RunDeviceAction(new DeviceRef(audio.Id, "audio", level), id: 0).Result;
        yield return (reset is DeviceInterfaceTools.DeviceState { Identity.Profile: "nota-level" },
            "run_device_action: a numbered command runs and returns the device state");
        error = Error(() => tools.RunDeviceAction(eqRef, action: "match").Wait());
        yield return (error.Contains("action"), "run_device_action: an action the device lacks is refused");

        // MIDI effects and instruments.
        var keys = e.Tracks.AddInstrument(InstrumentKind.Keys);
        int arp = keys.Devices.AddMidiEffect(0);
        var arpRef = new DeviceRef(keys.Id, "midi", arp);
        tools.SetDeviceParams(arpRef, Values(new { velocity = 64f }), part: "step", partIndex: JsonSerializer.SerializeToElement(2)).Wait();
        var arpState = midi.GetArp(keys.Id, arp).Result;
        var arpRead = tools.GetDeviceState(arpRef).Result;
        yield return (Same(arpRead.Readouts, arpState) && arpRead.Identity.Profile == "nota-arp",
            "MIDI effects: Arp parts set and its state reads like get_arp did");
        var arpParts = tools.DescribeDevice(arpRef).Result.Profile!.Parts;
        yield return (arpParts.Single(p => p.Name == "lane").Guide?.Contains("ratchet") == true,
            "describe_device: a part carries its setter's help (Arp lane names and units)");
        var instrument = tools.DescribeDevice(new DeviceRef(keys.Id, "instrument")).Result;
        yield return (instrument.Identity.Profile == "nota-keys" && instrument.Parameters is Array { Length: > 0 },
            "instruments: Keys has its profile and raw parameters");

        // The master is a track id like any other (get_overview masterTrackId).
        var master = e.Tracks.Master;
        int masterEq = master.Devices.AddAudioEffectIndex(16);
        var masterState = tools.GetDeviceState(new DeviceRef(master.Id, "audio", masterEq)).Result;
        yield return (masterState.Identity.Profile == "nota-eq-3", "device addresses: the master's devices resolve by its track id");

        // A stable instrument id stands in for set_instrument_param_by_id.
        var keysParams = ActivatorUtilities.CreateInstance<InstrumentTools>(sp).GetInstrumentParams(keys.Id).Result;
        var firstId = keysParams.First(p => p.Id.Length > 0);
        float idTarget = firstId.Value > 0.5f ? 0.2f : 0.8f;
        tools.SetDeviceParams(new DeviceRef(keys.Id, "instrument"), raw: [new DeviceInterfaceTools.RawEdit(Id: firstId.Id, Value: idTarget)]).Wait();
        var secondIndex = firstId.Index + 1;
        var secondBefore = keys.Devices.GetPluginParameter(-1, secondIndex);
        error = Error(() => tools.SetDeviceParams(new DeviceRef(keys.Id, "instrument"), raw: [
            new DeviceInterfaceTools.RawEdit(Index: secondIndex, Value: secondBefore > 0.5f ? 0.1f : 0.9f),
            new DeviceInterfaceTools.RawEdit(Id: firstId.Id, Value: 2f)]).Wait());
        yield return (error.Contains("outside") && keys.Devices.GetPluginParameter(-1, secondIndex) == secondBefore,
            $"set_device_params: an id edit out of range is refused before anything is written ({error})");
        error = Error(() => tools.SetDeviceParams(new DeviceRef(keys.Id, "instrument"), raw: [new DeviceInterfaceTools.RawEdit(Id: "no-such-id", Value: 0.5f)]).Wait());
        yield return (error.Contains("no-such-id"), $"set_device_params: an unknown id is refused ({error})");
        float eqFirst = audio.Devices.GetAudioEffectParameter(eq, 0);
        error = Error(() => tools.SetDeviceParams(eqRef, raw: [new DeviceInterfaceTools.RawEdit(Id: "", Value: 0.5f)]).Wait());
        yield return (error.Contains("empty") && audio.Devices.GetAudioEffectParameter(eq, 0) == eqFirst,
            $"set_device_params: an empty id is refused, not matched to a parameter without an id ({error})");
        yield return (Math.Abs(keys.Devices.GetPluginParameter(-1, firstId.Index) - idTarget) < 1e-4,
            $"set_device_params: raw id {firstId.Id} sets a built-in instrument parameter");

        // A unit setter that writes some values and reports another as an error changes nothing.
        var keysRef = new DeviceRef(keys.Id, "instrument");
        var allBefore = Enumerable.Range(0, keys.Devices.GetPluginParameterCount(-1)).Select(i => keys.Devices.GetPluginParameter(-1, i)).ToArray();
        error = Error(() => tools.SetDeviceParams(keysRef, Values(new { hardnessPercent = 80.0, pickup = "Mars" })).Wait());
        var allAfter = Enumerable.Range(0, keys.Devices.GetPluginParameterCount(-1)).Select(i => keys.Devices.GetPluginParameter(-1, i)).ToArray();
        yield return (error.Contains("Mars") && allBefore.SequenceEqual(allAfter),
            $"set_device_params: a value a unit setter cannot use puts the whole call back ({error})");

        // Inside a script's own undo group the failed call is still put back.
        var eqBefore = devices.GetDeviceParams(audio.Id, eq).Result.Select(p => p.Value).ToArray();
        e.History.BeginGroup();
        error = Error(() => tools.SetDeviceParams(eqRef, Values(new { outputDb = 3.0, analyzer = "Bogus" })).Wait());
        var eqDuring = devices.GetDeviceParams(audio.Id, eq).Result.Select(p => p.Value).ToArray();
        e.History.EndGroup();
        yield return (error.Length > 0 && eqBefore.SequenceEqual(eqDuring),
            $"set_device_params: a failed call inside an open undo group leaves the device as it was ({error})");

        // Rack chains: an effect inside an Effect Rack chain, by its slot.
        int rackIndex = audio.Devices.AddAudioEffectIndex(5);
        var effectRack = audio.Devices.EffectRackAt(rackIndex);
        int inRack = effectRack.AddAudioEffect(0, 4);
        var rackRef = new DeviceRef(audio.Id, "audio", rackIndex, new RackRef(0, "audio", inRack));
        var rackDesc = tools.DescribeDevice(rackRef).Result;
        var rackTarget = effectRack.GetChainDeviceTarget(0, inRack)!;
        var (lo, hi) = rackTarget.GetParameterRange(0);
        float rackValue = lo + (hi - lo) * 0.75f;
        var rackAnswer = tools.SetDeviceParams(rackRef, raw: [new DeviceInterfaceTools.RawEdit(Index: 0, Value: rackValue)]).Result;
        yield return (rackAnswer.Parameters is Array { Length: > 0 }, "set_device_params: a device without a profile answers with its raw values");
        yield return (rackDesc.ParameterCount > 0 && rackDesc.Parameters is Array { Length: > 0 } && rackDesc.Identity.Kind == 4
            && rackTarget.TryGetParameter(0, out float rackNow) && Math.Abs(rackNow - rackValue) < 1e-4,
            "rack chains: an effect in an Effect Rack chain is described and set by its slot");
        error = Error(() => tools.DescribeDevice(new DeviceRef(audio.Id, "audio", rackIndex, new RackRef(0, "audio", 9))).Wait());
        yield return (error.Contains("device.rack"), $"rack chains: an empty slot is refused ({error})");

        // The script journal keeps instruments too: a listener's set_device_params is put back on stop.
        var journal = new Nota.Scripting.Runtime.EditJournal(e.Tracks, e.Transport, e.Mixer);
        var keysNow = keys.Devices.GetPluginParameter(-1, firstId.Index);
        journal.BeforeCall("set_device_params", JsonSerializer.SerializeToElement(new { device = new { track = keys.Id, chain = "instrument" } }));
        keys.Devices.SetPluginParameter(-1, firstId.Index, keysNow > 0.5f ? 0.1f : 0.9f);
        journal.AfterCall();
        journal.Revert();
        yield return (Math.Abs(keys.Devices.GetPluginParameter(-1, firstId.Index) - keysNow) < 1e-4,
            "script journal: an instrument edit through set_device_params is restored");

        // Addresses that do not resolve name the field.
        error = Error(() => tools.DescribeDevice(new DeviceRef(audio.Id, "audio", 42)).Wait());
        string chain = Error(() => tools.DescribeDevice(new DeviceRef(audio.Id, "sideways")).Wait());
        string track = Error(() => tools.DescribeDevice(new DeviceRef(987654, "audio")).Wait());
        yield return (error.Contains("device.index") && chain.Contains("device.chain") && track.Contains("device.track"),
            "device addresses: errors name the field that does not resolve");
    }

    private static IEnumerable<(bool, string)> Catalog(IServiceProvider sp)
    {
        var names = ToolCatalog.Build(sp).All.Select(t => t.Name).ToHashSet();
        var back = Removed.Where(names.Contains).ToArray();
        yield return (back.Length == 0, $"tool list: the per-device tools are gone ({string.Join(", ", back)})");
        yield return (Added.All(names.Contains), "tool list: the four device tools are listed");
        int budget = ToolsBefore - Removed.Length + Added.Length + SkillToolsAdded.Length + DownloadToolsAdded.Length + GenerateToolsAdded.Length;
        yield return (SkillToolsAdded.All(names.Contains), "tool list: the skill tools are listed");
        yield return (DownloadToolsAdded.All(names.Contains), "tool list: the download tools are listed");
        yield return (GenerateToolsAdded.All(names.Contains), "tool list: generate_audio is listed");
        yield return (names.Count <= budget, $"tool list: {names.Count} tools, budget {budget}");
    }

    private static IEnumerable<(bool, string)> Profiles()
    {
        var all = DeviceProfiles.All;
        int Count(ProfileFamily f) => all.Count(p => p.Family == f);
        yield return (Count(ProfileFamily.Audio) == 21 && Count(ProfileFamily.Midi) == 6 && Count(ProfileFamily.Instrument) == 6,
            $"profiles: {Count(ProfileFamily.Audio)} audio, {Count(ProfileFamily.Midi)} MIDI, {Count(ProfileFamily.Instrument)} instrument");
        yield return (all.Select(p => p.Slug).Distinct().Count() == all.Count && all.All(p => p.Guide is { Length: > 0 }),
            "profiles: unique slugs, each with its guide");
        foreach (var scope in new[] { "audio", "midi", "instrument", "plugin" })
            yield return (DeviceProfiles.Raw(scope) is { Get: not null, Set: not null }, $"raw parameters: {scope} reads and writes");
    }

    // Parity (SC-002): each profiled kind, addressed through the device object, reads exactly what its
    // reader returns when called with the old tool's arguments.
    private static IEnumerable<(bool, string)> EveryProfile(Nota.Engine.Engine e, IServiceProvider sp, DeviceInterfaceTools tools)
    {
        var readers = typeof(DeviceTools).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods())
            .Select(m => (Method: m, Attr: m.GetCustomAttributes(typeof(ProfileReadAttribute), false).OfType<ProfileReadAttribute>().FirstOrDefault()))
            .Where(x => x.Attr is not null)
            .OrderBy(x => x.Attr!.Family).ThenBy(x => x.Attr!.Kind);
        foreach (var (method, attr) in readers)
        {
            DeviceRef device;
            var args = new Dictionary<string, object?>();
            switch (attr!.Family)
            {
                case ProfileFamily.Audio:
                {
                    var t = e.Tracks.AddAudio();
                    int i = t.Devices.AddAudioEffectIndex(attr.Kind);
                    device = new(t.Id, "audio", i);
                    args["trackId"] = t.Id; args["deviceIndex"] = i;
                    break;
                }
                case ProfileFamily.Midi:
                {
                    var t = e.Tracks.AddInstrument(InstrumentKind.Synth);
                    int i = t.Devices.AddMidiEffect(attr.Kind);
                    device = new(t.Id, "midi", i);
                    args["trackId"] = t.Id; args["index"] = i;
                    break;
                }
                default:
                {
                    var t = e.Tracks.AddInstrument((InstrumentKind)attr.Kind);
                    device = new(t.Id, "instrument");
                    args["trackId"] = t.Id;
                    break;
                }
            }
            var state = tools.GetDeviceState(device).Result;
            var instance = ActivatorUtilities.CreateInstance(sp, method.DeclaringType!);
            var call = method.GetParameters().Select(p => args.TryGetValue(p.Name!, out var v) ? v : p.DefaultValue).ToArray();
            var task = (Task)method.Invoke(instance, call)!;
            task.Wait();
            object? direct = task.GetType().GetProperty("Result")!.GetValue(task);
            yield return (state.Identity.Profile == attr.Slug && state.Identity.Kind == attr.Kind && Same(state.Readouts, direct),
                $"parity: {attr.Family} kind {attr.Kind} ({attr.Slug}) reads the same through get_device_state");
        }
    }

    private static Dictionary<string, JsonElement> Values(object o) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(o))!;

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    // Live fields (meters, the step playing) move between reads; everything else must match.
    private static readonly HashSet<string> LiveFields = ["live", "currentStep", "running"];

    private static bool Same(object? a, object? b)
    {
        var x = JsonSerializer.SerializeToNode(a, Web)?.AsObject();
        var y = JsonSerializer.SerializeToNode(b, Web)?.AsObject();
        if (x is null || y is null) return false;
        foreach (var f in LiveFields) { x.Remove(f); y.Remove(f); }
        return System.Text.Json.Nodes.JsonNode.DeepEquals(x, y);
    }

    private static string Error(Action action)
    {
        try { action(); return ""; }
        catch (AggregateException a) when (a.InnerException is { } inner) { return inner.Message; }
        catch (Exception ex) { return ex.Message; }
    }
}
