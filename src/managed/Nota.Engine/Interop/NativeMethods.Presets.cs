// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_track_device_preset_tag")]
    internal static partial int DevicePresetTag(EngineHandle engine, int trackId, int surface, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_device_set_preset_tag", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int DeviceSetPresetTag(EngineHandle engine, int trackId, int surface, int index,
        string? presetId, string? name, [In] float[]? baseValues, int baseCount);

    [LibraryImport(Library, EntryPoint = "nota_preset_tag_info")]
    internal static partial int PresetTagInfo(EngineHandle engine, int tag, [Out] byte[] presetId, int idCap,
        [Out] byte[] name, int nameCap, [Out] float[]? baseValues, int baseCap);

    [LibraryImport(Library, EntryPoint = "nota_track_device_preset_modified")]
    internal static partial int DevicePresetModified(EngineHandle engine, int trackId, int surface, int index);

    [LibraryImport(Library, EntryPoint = "nota_engine_preset_tag_selftest")]
    internal static partial int PresetTagSelfTest(EngineHandle engine);
}
