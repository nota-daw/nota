// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nota.Engine;

namespace Nota.Infrastructure;

/// <summary>A track's modulators and cables in the project file. Cables wait until every track exists.</summary>
internal sealed class ModulationState(List<string> warnings)
{
    private readonly List<(Track Owner, CvLinkDto Dto, int Modulator)> _cables = new();
    private readonly Dictionary<int, Dictionary<int, int>> _ids = new(); // track -> saved modulator id -> new id

    public static (List<ModulatorDto> Modulators, List<CvLinkDto> Links) Capture(
        ProjectDocument doc, Track owner, int masterId, Dictionary<int, int> idToIndex)
    {
        var mod = owner.Modulation;
        var modulators = new List<ModulatorDto>();
        var links = new List<CvLinkDto>();
        for (int m = 0; m < mod.Count; m++)
        {
            if (mod.GetModulatorState(m) is not { } state) continue;
            var s = state.Settings;
            var dto = new ModulatorDto
            {
                Id = state.Id, Kind = (int)state.Kind, Waveform = s.Waveform, TempoSync = s.TempoSync, RateHz = s.RateHz,
                RateSyncBeats = s.RateSyncBeats, Depth = s.Depth, Phase = s.Phase, Attack = s.Attack, Release = s.Release,
                Decay = s.Decay, Sustain = s.Sustain, InputA = state.InputA, InputB = state.InputB, MathOffset = s.MathOffset,
                ScopeWindowMs = s.ScopeWindowMs, ScopeSync = s.ScopeSync, ScopeWindowBeats = s.ScopeWindowBeats,
                ScopeZoom = s.ScopeZoom, ScopeTrigger = s.ScopeTrigger, ScopeHeight = s.ScopeHeight, RateUnit = s.RateUnit,
                PhaseUnit = s.PhaseUnit, PhaseBeats = s.PhaseBeats, PhaseMs = s.PhaseMs, Retrigger = s.Retrigger, Min = s.Min,
                Max = s.Max, SlideAfter = s.SlideAfter, SlideAfterUnit = s.SlideAfterUnit, SlideBefore = s.SlideBefore,
                SlideBeforeUnit = s.SlideBeforeUnit, StepCount = s.StepCount, StepMode = s.StepMode, GateLength = s.GateLength,
                WavePosition = s.WavePosition, Seed = s.Seed,
            };
            if (state.Kind is ModulatorKind.Lfo or ModulatorKind.Random or ModulatorKind.Steps) CaptureShape(doc, owner, state.Id, dto);
            modulators.Add(dto);
        }
        for (int c = 0; c < mod.CvLinkCount; c++)
        {
            if (mod.GetCvRoute(c) is not { } link) continue;
            var route = link.Route;
            var curve = mod.ReadCvCurve(link.Identity);
            links.Add(new CvLinkDto
            {
                SourceChain = route.SourceChain >= 0 ? route.SourceChain : null,
                SourceSlot = route.SourceChain >= 0 ? route.SourceSlot : null,
                TargetChain = route.TargetChain >= 0 ? route.TargetChain : null,
                TargetSlot = route.TargetChain >= 0 ? route.TargetSlot : null,
                Source = route.SourceMod, SourceKind = route.SourceKind, SourceDevice = route.SourceDevice,
                SourceParam = route.SourceParam, TargetKind = route.TargetKind,
                TargetTrack = route.TargetTrack == masterId ? -2
                    : route.TargetTrack >= 0 && idToIndex.TryGetValue(route.TargetTrack, out int index) ? index : -1,
                Device = route.TargetDevice, Param = route.TargetParam, Depth = route.Depth, Mode = route.Mode, Base = link.Base,
                Number = link.Number, Curve = (int)curve.Kind,
                CurvePoints = curve.Kind == CvCurveKind.Drawn ? Flat(curve.Points) : null,
            });
        }
        return (modulators, links);
    }

    private static void CaptureShape(ProjectDocument doc, Track owner, int id, ModulatorDto dto)
    {
        var mod = owner.Modulation;
        if (mod.ReadShape(id) is { } shape)
            dto.Shape = new ModulatorShapeDto
            {
                Points = Flat(shape.Points), Steps = [.. shape.Steps],
                Warps = [.. shape.Warps.Select(w => (int)w.Kind)], Amounts = [.. shape.Warps.Select(w => w.Amount)],
            };
        var (bank, info) = mod.ReadWavetable(id);
        if (bank >= 0) dto.WavetableBank = bank;
        else if (info.Missing)
            dto.Wavetable = new WavetableDto { Name = info.Name, Missing = true, Frame = FrameAt(mod.ReadWavetableFrames(id), 0) };
        else if (info.Frames > 0)
        {
            string rel;
            byte[]? frame = null;
            if (doc.SessionNames) rel = $"{BundleContent.SamplesDir}/table-{owner.Id}-m{id}-{info.Serial}.wav";
            else
            {
                var frames = mod.ReadWavetableFrames(id);
                if (frames.Length == 0) return;
                frame = FrameAt(frames, dto.WavePosition);
                var bytes = new byte[frames.Length * sizeof(float)];
                Buffer.BlockCopy(frames, 0, bytes, 0, bytes.Length);
                rel = BundleContent.SampleRel(BundleContent.BlobHash(bytes));
                doc.TableRefs.TryAdd(rel, frames);
            }
            dto.Wavetable = new WavetableDto { Sample = rel, Name = info.Name, Origin = info.Origin, Frames = info.Frames, Frame = frame };
        }
    }

    private const int FrameSize = 2048;

    // The frame at a position, between two frames as the LFO plays it.
    private static byte[]? FrameAt(float[] frames, float position)
    {
        int count = frames.Length / FrameSize;
        if (count == 0) return null;
        float at = Math.Clamp(position, 0, 1) * (count - 1);
        int low = (int)at, high = Math.Min(low + 1, count - 1);
        var frame = new float[FrameSize];
        for (int i = 0; i < FrameSize; i++)
            frame[i] = float.Lerp(frames[low * FrameSize + i], frames[high * FrameSize + i], at - low);
        return System.Runtime.InteropServices.MemoryMarshal.AsBytes(frame.AsSpan()).ToArray();
    }

    private static AuroraWavetable? SavedFrame(WavetableDto w, string name)
    {
        if (w.Frame is not { Length: FrameSize * sizeof(float) } bytes) return null;
        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(bytes).ToArray();
        return Array.TrueForAll(samples, float.IsFinite)
            && AuroraWavetable.FromFrames(samples, 1, name, w.Origin, out var table) == AuroraWavetableResult.Ok ? table : null;
    }

    /// <summary>Returns the new id of each saved modulator.</summary>
    public Dictionary<int, int> Restore(Track owner, List<ModulatorDto> modulators, List<CvLinkDto> links, string bundleDir)
    {
        var mod = owner.Modulation;
        var ids = _ids[owner.Id] = new Dictionary<int, int>();
        foreach (var m in modulators)
        {
            int id = mod.RestoreModulator((ModulatorKind)m.Kind, new ModulatorSettings(m.Waveform, m.TempoSync, m.RateHz,
                m.RateSyncBeats, m.Depth, m.Phase, m.Attack, m.Release, m.Decay, m.Sustain, m.MathOffset, m.ScopeWindowMs,
                m.ScopeSync, m.ScopeWindowBeats, m.ScopeZoom, m.ScopeTrigger, m.ScopeHeight, m.RateUnit, m.PhaseUnit,
                m.PhaseBeats, m.PhaseMs, m.Retrigger, m.Min, m.Max, m.SlideAfter, m.SlideAfterUnit, m.SlideBefore,
                m.SlideBeforeUnit, m.StepCount, m.StepMode, m.GateLength, m.WavePosition, m.Seed));
            if (id < 0) { warnings.Add("Couldn't recreate a modulator."); continue; }
            ids[m.Id] = id;
            if (m.Shape is { } s)
                mod.SetShape(id, new ModulatorShape(Points(s.Points),
                    [.. s.Warps.Take(ModulatorShape.MaxWarps).Select((w, i) => new ModulatorWarp((ModulatorWarpKind)w, i < s.Amounts.Length ? s.Amounts[i] : 0))],
                    s.Steps));
            RestoreWavetable(mod, id, m, bundleDir);
        }
        // Math and Scope inputs name other modulators, so after all of them exist.
        foreach (var m in modulators)
        {
            var kind = (ModulatorKind)m.Kind;
            if (!ids.TryGetValue(m.Id, out int target)) continue;
            if (kind is ModulatorKind.Math or ModulatorKind.Scope)
                mod.SetModulatorInput(target, ModulatorInput.A, ids.GetValueOrDefault(m.InputA, -1));
            if (kind == ModulatorKind.Math)
                mod.SetModulatorInput(target, ModulatorInput.B, ids.GetValueOrDefault(m.InputB, -1));
        }
        foreach (var l in links)
            if (l.SourceKind == 1) _cables.Add((owner, l, -1));
            else if (ids.TryGetValue(l.Source, out int source)) _cables.Add((owner, l, source));
        return ids;
    }

    private void RestoreWavetable(ModulatorCollection mod, int id, ModulatorDto m, string bundleDir)
    {
        if (m.WavetableBank is { } bank) { mod.SetWavetableBank(id, bank); return; }
        if (m.Wavetable is not { } w) return;
        if (!w.Missing && ProjectService.ReadTable(bundleDir, w) is { } table)
            using (table)
                if (mod.SetWavetable(id, table)) return;
        string name = w.Name.Length > 0 ? w.Name : "table";
        warnings.Add($"The wavetable \"{name}\" of a modulator is missing.");
        using var frame = SavedFrame(w, name);
        mod.SetMissingWavetable(id, name, frame);
    }

    /// <summary>Connect the cables, now that every track, device and modulator exists. One into another
    /// cable's depth has to wait for that cable.</summary>
    public void Finish(Track master, IReadOnlyList<Track?> tracks)
    {
        var waiting = _cables.OrderBy(c => c.Dto.TargetKind == 4).ToList();
        var made = new HashSet<(int Track, int Number)>();
        while (waiting.Count > 0)
        {
            var later = new List<(Track, CvLinkDto, int)>();
            foreach (var cable in waiting)
            {
                var (owner, l, modulator) = cable;
                int track = l.TargetTrack == -2 ? master.Id
                    : l.TargetTrack >= 0 && l.TargetTrack < tracks.Count && tracks[l.TargetTrack] is { } t ? t.Id : -1;
                int target = track < 0 ? owner.Id : track, device = l.Device;
                if (l.TargetKind == 4 && !made.Contains((target, device))) { later.Add(cable); continue; }
                if (l.TargetKind == 3) device = _ids.GetValueOrDefault(target)?.GetValueOrDefault(device, -1) ?? -1;
                var route = new CvRoute(l.SourceKind, modulator, l.SourceDevice, l.SourceChain ?? -1, l.SourceSlot ?? -1,
                    l.SourceParam, l.TargetKind, track, device, l.TargetChain ?? -1, l.TargetSlot ?? -1, l.Param, l.Depth, l.Mode);
                if (!owner.Modulation.RestoreCvRoute(route, l.Base, l.Number)) { warnings.Add("Couldn't recreate a CV link."); continue; }
                made.Add((owner.Id, l.Number));
                if (l.Curve > 0)
                    owner.Modulation.SetCvCurve(owner.Modulation.GetRoutingCvId(owner.Modulation.CvLinkCount - 1),
                        new CvCurve((CvCurveKind)l.Curve, Points(l.CurvePoints ?? [])));
            }
            if (later.Count == waiting.Count)
            {
                warnings.AddRange(later.Select(_ => "Couldn't recreate a CV link."));
                return;
            }
            waiting = later;
        }
    }

    private static float[] Flat(IReadOnlyList<ShapePoint> points) => [.. points.SelectMany(p => new[] { p.X, p.Y })];

    private static ShapePoint[] Points(float[] flat) =>
        [.. Enumerable.Range(0, Math.Min(flat.Length / 2, ModulatorShape.MaxPoints)).Select(i => new ShapePoint(flat[i * 2], flat[i * 2 + 1]))];
}
