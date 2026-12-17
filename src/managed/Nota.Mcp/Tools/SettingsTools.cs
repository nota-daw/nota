// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — engine info + audition. (Audio/MIDI device enumeration lives in separate services
// and is a Phase-2 addition.)

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Engine;
using Nota.Application;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class SettingsTools(AudioIo audio, EngineDiagnostics diagnostics, Session session, Preview preview, EditHistory history, IEngineDispatch dispatch, IArrangementRefresh refresh,
    IProcessCpu? processCpu = null)
    : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    public sealed record EngineInfo(double SampleRate, int Xruns, int SceneCount);
    public sealed record CpuLoadInfo(float DspLoad, double? ProcessCpu, int LogicalCpus);

    [McpServerTool(Name = "get_engine_info"), ToolSafety(Safety.Read), Description("Read engine status: sample rate, audio dropout (xrun) count, session scene count.")]
    public Task<EngineInfo> GetEngineInfo() => Read(() => new EngineInfo(audio.SampleRate, diagnostics.XrunCount, session.SceneCount));

    [McpServerTool(Name = "get_cpu_load"), ToolSafety(Safety.Read), Description("Read CPU load. DspLoad: audio-callback time / buffer length (0..1; dropouts near 1). " +
        "ProcessCpu: the whole Nota process's CPU over the last few seconds, in percent of ONE core on every OS " +
        "(can exceed 100; divide by LogicalCpus for percent of the whole machine, as Windows Task Manager shows); null while still measuring.")]
    public Task<CpuLoadInfo> GetCpuLoad() => Read(() => new CpuLoadInfo(
        Math.Clamp(diagnostics.CpuLoad, 0f, 1f), processCpu?.CorePercent(), processCpu?.LogicalCpus ?? Environment.ProcessorCount));

    [McpServerTool(Name = "preview_file"), ToolSafety(Safety.Change), Description("Audition an audio file (WAV/FLAC/MP3) through the master, without adding it to the project.")]
    public Task PreviewFile(string path) => Mutate(() => preview.PlayFile(path));

    [McpServerTool(Name = "stop_preview"), ToolSafety(Safety.Change), Description("Stop the file audition started by preview_file.")]
    public Task StopPreview() => Mutate(() => preview.Stop());
}
