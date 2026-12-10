// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers;
using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class ClipCollection
{
    public unsafe AutomationPoint[] GetVolumeEnvelope(int index) =>
        ReadEnvelope(index, (handle, track, clip, ptr, cap) => NativeMethods.ClipVolumeEnvGet(handle, track, clip, ptr, cap));

    public unsafe void SetVolumeEnvelope(int index, ReadOnlySpan<AutomationPoint> points) =>
        WriteEnvelope(index, points, nameof(SetVolumeEnvelope),
            (handle, track, clip, ptr, count) => NativeMethods.ClipVolumeEnvSet(handle, track, clip, ptr, count));

    public unsafe AutomationPoint[] GetPanEnvelope(int index) =>
        ReadEnvelope(index, (handle, track, clip, ptr, cap) => NativeMethods.ClipPanEnvGet(handle, track, clip, ptr, cap));

    public unsafe void SetPanEnvelope(int index, ReadOnlySpan<AutomationPoint> points) =>
        WriteEnvelope(index, points, nameof(SetPanEnvelope),
            (handle, track, clip, ptr, count) => NativeMethods.ClipPanEnvSet(handle, track, clip, ptr, count));

    public unsafe AutomationPoint[] GetMidiEnvelope(int index, MidiEnvelopeKind kind) =>
        ReadEnvelope(index, (handle, track, clip, ptr, cap) => NativeMethods.MidiClipEnvGet(handle, track, clip, (int)kind, ptr, cap));

    public unsafe void SetMidiEnvelope(int index, MidiEnvelopeKind kind, ReadOnlySpan<AutomationPoint> points) =>
        WriteEnvelope(index, points, nameof(SetMidiEnvelope),
            (handle, track, clip, ptr, count) => NativeMethods.MidiClipEnvSet(handle, track, clip, (int)kind, ptr, count));

    public int[] GetMidiControllers(int index)
    {
        _track.EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.MidiClipCtlList(handle, _track.Id, index, null, 0);
        if (count <= 0)
            return [];
        var buffer = new int[count];
        int written = NativeMethods.MidiClipCtlList(handle, _track.Id, index, buffer, count);
        return written == count ? buffer : buffer[..Math.Max(0, written)];
    }

    public unsafe AutomationPoint[] GetMidiController(int index, int controller) =>
        ReadEnvelope(index, (handle, track, clip, ptr, cap) => NativeMethods.MidiClipCtlGet(handle, track, clip, controller, ptr, cap));

    public unsafe void SetMidiController(int index, int controller, ReadOnlySpan<AutomationPoint> points) =>
        WriteEnvelope(index, points, nameof(SetMidiController),
            (handle, track, clip, ptr, count) => NativeMethods.MidiClipCtlSet(handle, track, clip, controller, ptr, count));

    internal unsafe delegate int NativeEnvelopeReader(EngineHandle handle, int trackId, int clipIndex, NativeAutomationPoint* points, int capacity);
    internal unsafe delegate EngineResult NativeEnvelopeWriter(EngineHandle handle, int trackId, int clipIndex, NativeAutomationPoint* points, int count);
    internal unsafe delegate EngineResult NativePointAction(NativeAutomationPoint* points, int count);
    internal unsafe delegate int NativePointReader(NativeAutomationPoint* points, int capacity);

    private unsafe AutomationPoint[] ReadEnvelope(int index, NativeEnvelopeReader read)
    {
        _track.EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        return ReadPoints((ptr, cap) => read(handle, _track.Id, index, ptr, cap));
    }

    private unsafe void WriteEnvelope(int index, ReadOnlySpan<AutomationPoint> points, string operation, NativeEnvelopeWriter write)
    {
        _track.EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        EngineException.Check(WithNativePoints(points, (ptr, count) => write(handle, _track.Id, index, ptr, count)), operation);
    }

    internal static unsafe AutomationPoint[] ReadPoints(NativePointReader read)
    {
        int count = read(null, 0);
        if (count <= 0)
            return [];
        NativeAutomationPoint[]? rented = null;
        Span<NativeAutomationPoint> native = count <= 128
            ? stackalloc NativeAutomationPoint[count]
            : (rented = ArrayPool<NativeAutomationPoint>.Shared.Rent(count)).AsSpan(0, count);
        try
        {
            int written;
            fixed (NativeAutomationPoint* pointer = native)
                written = Math.Clamp(read(pointer, count), 0, count);
            var points = new AutomationPoint[written];
            for (int i = 0; i < written; i++)
                points[i] = new AutomationPoint(native[i].Beat, native[i].Value, native[i].Curve);
            return points;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<NativeAutomationPoint>.Shared.Return(rented);
        }
    }

    internal static unsafe EngineResult WithNativePoints(ReadOnlySpan<AutomationPoint> points, NativePointAction action)
    {
        NativeAutomationPoint[]? rented = null;
        Span<NativeAutomationPoint> native = points.Length <= 128
            ? stackalloc NativeAutomationPoint[points.Length]
            : (rented = ArrayPool<NativeAutomationPoint>.Shared.Rent(points.Length)).AsSpan(0, points.Length);
        try
        {
            for (int i = 0; i < points.Length; i++)
            {
                native[i] = new NativeAutomationPoint
                {
                    Beat = points[i].Beat,
                    Value = points[i].Value,
                    Curve = points[i].Curve,
                };
            }
            fixed (NativeAutomationPoint* pointer = native)
                return action(pointer, native.Length);
        }
        finally
        {
            if (rented is not null)
                ArrayPool<NativeAutomationPoint>.Shared.Return(rented);
        }
    }
}

public enum MidiEnvelopeKind { Velocity = 0, Volume = 1 }
