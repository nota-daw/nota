// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>MIDI input enumeration and messages addressed to the engine.</summary>
public sealed class MidiIo
{
    private readonly Engine _engine;

    internal MidiIo(Engine engine) => _engine = engine;

    public static IReadOnlyList<ConnectedDevice> GetInputDevices()
    {
        NativeMethods.MidiRefreshDevices();
        int count = NativeMethods.MidiInputDeviceCount();
        var devices = new ConnectedDevice[Math.Max(0, count)];
        for (int i = 0; i < devices.Length; i++)
        {
            string uid = NativeText.PtrToUtf8(NativeMethods.MidiInputDeviceUid(i)) ?? "";
            string name = NativeText.PtrToUtf8(NativeMethods.MidiInputDeviceName(i)) ?? "";
            devices[i] = new ConnectedDevice(uid, name);
        }
        return devices;
    }

    public void NoteOn(Track track, int pitch, float velocity) => EngineException.Check(
        NativeMethods.TrackNoteOn(HandleFor(track), track.Id, pitch, velocity), nameof(NoteOn));

    public void NoteOff(Track track, int pitch) => EngineException.Check(
        NativeMethods.TrackNoteOff(HandleFor(track), track.Id, pitch), nameof(NoteOff));

    public void SendController(Track track, int controller, float value) => EngineException.Check(
        NativeMethods.TrackController(HandleFor(track), track.Id, controller, value), nameof(SendController));

    public unsafe int CreateNoteExpression(ReadOnlySpan<ExpressionPoint> points)
    {
        if (points.IsEmpty)
            return 0;
        EngineHandle handle = _engine.Handle;
        NativeExprPoint[]? rented = null;
        Span<NativeExprPoint> native = points.Length <= 64
            ? stackalloc NativeExprPoint[points.Length]
            : (rented = ArrayPool<NativeExprPoint>.Shared.Rent(points.Length)).AsSpan(0, points.Length);
        try
        {
            for (int i = 0; i < points.Length; i++)
                native[i] = new NativeExprPoint { Dim = points[i].Dimension, Beat = points[i].Beat, Value = points[i].Value };
            fixed (NativeExprPoint* pointer = native)
                return NativeMethods.NoteExprCreate(handle, pointer, native.Length);
        }
        finally
        {
            if (rented is not null)
                ArrayPool<NativeExprPoint>.Shared.Return(rented);
        }
    }

    public unsafe ExpressionPoint[] GetNoteExpression(int expressionId)
    {
        if (expressionId <= 0)
            return [];
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.NoteExprPoints(handle, expressionId, null, 0);
        if (count <= 0)
            return [];
        NativeExprPoint[]? rented = null;
        Span<NativeExprPoint> native = count <= 64
            ? stackalloc NativeExprPoint[count]
            : (rented = ArrayPool<NativeExprPoint>.Shared.Rent(count)).AsSpan(0, count);
        try
        {
            int written;
            fixed (NativeExprPoint* pointer = native)
                written = Math.Clamp(NativeMethods.NoteExprPoints(handle, expressionId, pointer, count), 0, count);
            var points = new ExpressionPoint[written];
            for (int i = 0; i < written; i++)
                points[i] = new ExpressionPoint(native[i].Dim, native[i].Beat, native[i].Value);
            return points;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<NativeExprPoint>.Shared.Return(rented);
        }
    }

    public int SourceIndexOfUid(string uid) => NativeMethods.MidiSourceOfUid(_engine.Handle, uid);

    public int ReadLiveHeldNotes(int[] outNotes)
    {
        ArgumentNullException.ThrowIfNull(outNotes);
        return NativeMethods.LiveHeldNotes(_engine.Handle, outNotes, outNotes.Length);
    }

    public IReadOnlyList<MidiRoleInfo> GetRoles()
    {
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.MidiRoleCount(handle);
        var roles = new List<MidiRoleInfo>(Math.Max(0, count));
        for (int i = 0; i < count; i++)
        {
            string ReadField(int field)
            {
                int length = NativeMethods.MidiRoleText(handle, i, field, null, 0);
                if (length <= 0)
                    return "";
                var buffer = new byte[length + 1];
                NativeMethods.MidiRoleText(handle, i, field, buffer, buffer.Length);
                return Encoding.UTF8.GetString(buffer, 0, length);
            }
            roles.Add(new MidiRoleInfo(ReadField(0), ReadField(1), ReadField(2), ReadField(3)));
        }
        return roles;
    }

    public bool SetRoles(IReadOnlyList<MidiRoleInfo> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var ids = new string[roles.Count];
        var names = new string[roles.Count];
        var uids = new string[roles.Count];
        var outNames = new string[roles.Count];
        for (int i = 0; i < roles.Count; i++)
        {
            ids[i] = roles[i].Id;
            names[i] = roles[i].Name;
            uids[i] = roles[i].OutputUid ?? "";
            outNames[i] = roles[i].OutputName ?? "";
        }
        return NativeMethods.MidiRolesSet(_engine.Handle, ids, names, uids, outNames, roles.Count) == EngineResult.Ok;
    }

    public bool RebindRole(string roleId, string outputUid, string outputName) =>
        NativeMethods.MidiRoleRebind(_engine.Handle, roleId, outputUid ?? "", outputName ?? "") == EngineResult.Ok;

    private EngineHandle HandleFor(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        track.EnsureOwnedBy(_engine);
        return _engine.Handle;
    }
}

public readonly record struct ExpressionPoint(int Dimension, float Beat, float Value);
public readonly record struct MidiRoleInfo(string Id, string Name, string? OutputUid, string? OutputName);
