// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_sf2_inspect", StringMarshalling = StringMarshalling.Utf8)]
    internal static unsafe partial int Sf2Inspect(string path, byte* output, int cap);

    [LibraryImport(Library, EntryPoint = "nota_sf2_inspect_bytes")]
    internal static unsafe partial int Sf2InspectBytes(byte* data, int len, byte* output, int cap);

    [LibraryImport(Library, EntryPoint = "nota_sf2_import_preset", StringMarshalling = StringMarshalling.Utf8)]
    internal static unsafe partial int Sf2ImportPreset(string path, int bank, int program, int presetIndex, byte* output, int cap);
}
