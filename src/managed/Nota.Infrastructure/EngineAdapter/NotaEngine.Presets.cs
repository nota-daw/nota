// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Preset tags (specs/048): which preset a device was loaded from, and whether it still holds
// that preset's values.

using Nota.Application;
using Nota.Engine;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    public int DevicePresetTag(int trackId, PresetSurface surface, int index)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.GetPresetTag((PresetSurfaceKind)surface, index) ?? -1;
    }

    public int SetDevicePresetTag(int trackId, PresetSurface surface, int index, string presetId, string name, float[]? loaded = null)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.SetPresetTag((PresetSurfaceKind)surface, index, presetId, name, loaded) ?? -1;
    }

    public PresetTag? PresetTagInfo(int tag)
    {
        ThrowIfDisposed();
        var data = DeviceChain.GetPresetTagInfo(_engine, tag);
        return data is null ? null : new PresetTag(data.Id, data.Name, data.Loaded);
    }

    public int DevicePresetModified(int trackId, PresetSurface surface, int index)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.IsPresetModified((PresetSurfaceKind)surface, index) ?? -1;
    }

    public bool PresetTagSelfTest()
    {
        ThrowIfDisposed();
        return DeviceChain.RunPresetTagSelfTest(_engine);
    }
}
