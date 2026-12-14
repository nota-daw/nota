// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Text;
using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class DeviceChain
{
    public int GetPresetTag(PresetSurfaceKind surface, int index) =>
        NativeMethods.DevicePresetTag(Handle, _track.Id, (int)surface, index);

    /// <summary>Tag the device with a preset (empty clears). Does not create an undo step of its own;
    /// wrap inside a <see cref="MixGestureTarget.PresetTag"/> gesture for undo.</summary>
    public int SetPresetTag(PresetSurfaceKind surface, int index, string presetId, string name, float[]? loaded = null) =>
        NativeMethods.DeviceSetPresetTag(Handle, _track.Id, (int)surface, index, presetId, name, loaded, loaded?.Length ?? 0);

    public int IsPresetModified(PresetSurfaceKind surface, int index) =>
        NativeMethods.DevicePresetModified(Handle, _track.Id, (int)surface, index);

    public PresetTagData? GetPresetTagInfo(int tag) => GetPresetTagInfo(_engine, tag);

    public static PresetTagData? GetPresetTagInfo(Engine engine, int tag)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (tag <= 0)
            return null;
        EngineHandle handle = engine.Handle;
        var id = new byte[512];
        var name = new byte[512];
        int count = NativeMethods.PresetTagInfo(handle, tag, id, id.Length, name, name.Length, null, 0);
        if (count < 0)
            return null;
        var values = new float[count];
        if (count > 0)
            NativeMethods.PresetTagInfo(handle, tag, id, id.Length, name, name.Length, values, count);
        return new PresetTagData(ReadNullTerminatedUtf8(id), ReadNullTerminatedUtf8(name), values);
    }

    public static bool RunPresetTagSelfTest(Engine engine) => NativeMethods.PresetTagSelfTest(engine.Handle) != 0;

    private static string ReadNullTerminatedUtf8(byte[] bytes)
    {
        int length = Array.IndexOf(bytes, (byte)0);
        return Encoding.UTF8.GetString(bytes, 0, length < 0 ? bytes.Length : length);
    }
}

public enum PresetSurfaceKind { Effect = 0, Instrument = 1, MidiEffect = 2 }
public sealed record PresetTagData(string Id, string Name, float[] Loaded);
