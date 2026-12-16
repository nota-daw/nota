// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — custom audio effects (specs/127 T104, contracts/dsp-script.md). The AI reads the
// DSP library and a device's script, checks scripts and writes a draft for a device. The draft
// stays silent until the user applies it in the device's editor (FR-021a).

using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Engine;

namespace Nota.Mcp.Tools;

[McpServerToolType, FeatureGate(Nota.Application.Features.FeatureFlags.Scripting)]
public sealed class CustomDeviceTools(EditHistory editHistory, IEngineDispatch dispatch, IArrangementRefresh refresh, IServiceProvider services)
    : ToolGroup(dispatch, refresh, editHistory.BeginGroup, editHistory.EndGroup)
{
    private ICustomDeviceAuthoring Devices => services.GetService<ICustomDeviceAuthoring>()
        ?? throw new InvalidOperationException("Custom devices are not available in this session");

    private const string Language =
        "A device script is JavaScript in a small real-time subset: export default device({ kind: \"audio\", name, "
        + "params: { gain: db(default, min, max) | percent(default) | hz(default, min, max) | ms(default, min, max) | cents(default) | "
        + "number(default, min, max, unit) | int(default, min, max) | toggle(default) | choice([..], default) | noteValue(\"1/8\") "
        + "(each may end in .describe(\"…\")) }, inputs: { sidechain: true }, latency: samples, init() { … }, block() { … }, "
        + "process(l, r) { … return [l, r] } }). Top level: let (state kept between samples), const (numbers or arrow functions), "
        + "buffer(seconds, channels) read with d.read(samples, ch) and written with d.write(x, ch), table(size, i => expr) read with t[i] or t.at(x). "
        + "Parameters read as numbers in their unit; smooth(p) gives a de-zippered value. Math: sin cos tan tanh exp log sqrt abs floor ceil round pow "
        + "min max clamp wrap fold, pi tau e, sr bpm beat playing, ms(x) in samples, plus the library (list_dsp_library). "
        + "Loops only as for (let i = a; i < N; i++) with N fixed and at most 256. No objects, text, arrays, closures, while, recursion or try.";

    private const string Patch =
        " Instead of a script, the source may be a device patch: JSON { \"format\": \"nota.patch\", \"formatVersion\": 1, "
        + "\"kind\": \"audioEffect\" | \"midiEffect\" | \"instrument\", \"meta\": { \"name\" }, \"params\": [{ id, name, min, max, default, unit }], "
        + "\"blocks\": [{ id, type, params: { input: value } }], \"wires\": [{ \"from\": \"block.port\", \"to\": \"block.port\" }] }, "
        + "boxes from list_patch_blocks. A formula box adds \"inputs\", \"outputs\" (names) and \"formula\" (a few lines of DSP script; "
        + "let at the top keeps state from sample to sample). A wire may loop back only through audio.delay.";

    [McpServerTool(Name = "list_dsp_library"), ToolSafety(Safety.Read), Description(
        "List the DSP library a custom audio effect can call (filters, oscillators, smoothing, dynamics, taps, math): "
        + "name, family, arguments (name=default when optional), how many values it gives, and what it does.")]
    public Task<IReadOnlyList<DspLibraryEntry>> ListDspLibrary() => Read(() => Devices.Library());

    [McpServerTool(Name = "read_custom_device"), ToolSafety(Safety.Read), Description(
        "Read a Custom audio effect's script: its applied source, a pending draft, its state (running, no program, "
        + "untrusted, stopped by a fault) and its parameters. " + "Address it by track id and device index.")]
    public Task<CustomDeviceScript> ReadCustomDevice(
        [Description("Track id")] int trackId,
        [Description("The device's index in the track's audio effects")] int deviceIndex)
        => Read(() => Devices.Read(trackId, deviceIndex));

    [McpServerTool(Name = "check_dsp"), ToolSafety(Safety.Read), Description(
        "Check a custom audio effect script without applying it: the problems with line and column (in a patch, the box "
        + "or wire), or an empty list when a device can run it. " + Language + Patch)]
    public Task<IReadOnlyList<string>> CheckDsp([Description("The device script, or a device patch's JSON")] string source)
        => Read(() => Devices.Check(source));

    [McpServerTool(Name = "list_patch_blocks"), ToolSafety(Safety.Read), Description(
        "List the boxes a device patch can use for a kind (audioEffect, midiEffect, instrument): the device's in and out, "
        + "parameters, numbers, formula and delay boxes, and every DSP library function as a box, with its ports "
        + "(audio is a stereo signal, control one number a sample or an event, midi a note) and defaults." + Patch)]
    public Task<IReadOnlyList<PatchBlockEntry>> ListPatchBlocks(
        [Description("audioEffect, midiEffect or instrument")] string kind = "audioEffect")
        => Read(() => Devices.PatchBlocks(kind));

    [McpServerTool(Name = "draft_custom_device"), ToolSafety(Safety.Change), Description(
        "Write a script for a Custom audio effect as a DRAFT: the user reviews and applies it in the device's editor; "
        + "until then the device keeps running its applied script. Add the device first with add_device (\"Custom audio effect\"). "
        + "Fails with line and column when the script does not compile (check it with check_dsp). " + Language + Patch)]
    public Task<string> DraftCustomDevice(
        [Description("Track id")] int trackId,
        [Description("The device's index in the track's audio effects")] int deviceIndex,
        [Description("The device script, or a device patch's JSON")] string source,
        [Description("What the user asked for, in a few words, shown above the draft")] string? request = null)
        => Read(() =>
        {
            Devices.Draft(trackId, deviceIndex, source, AssistantToken.CanBeCanceled ? "assistant" : "mcp", request ?? "");
            return "Draft saved: the user reviews and applies it in the device's editor.";
        });
}
