// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct NativeAraInfo
{
    public int Capable, HasDocument, PlaysClips, CanStretch, SharesNotes, Clips, Analysing, EditsUnsaved;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeAraClipInfo
{
    public int Version, State;
    public float Progress;
    public int Stretches, Plays;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeAraNote
{
    public double StartBeat, LengthBeats;
    public int Pitch;
    public float Velocity;
}

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_pluginhost_plugin_has_ara")]
    internal static partial int PluginHasAra(int index);

    [LibraryImport(Library, EntryPoint = "nota_ara_device")]
    internal static partial int AraDevice(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_ara_info")]
    internal static partial EngineResult AraInfo(EngineHandle engine, int trackId, int deviceIndex, out NativeAraInfo info);

    [LibraryImport(Library, EntryPoint = "nota_ara_clip_info")]
    internal static partial EngineResult AraClipInfo(EngineHandle engine, int trackId, int clipIndex, out NativeAraClipInfo info);

    [LibraryImport(Library, EntryPoint = "nota_ara_clip_notes")]
    internal static partial int AraClipNotes(EngineHandle engine, int trackId, int clipIndex, [Out] NativeAraNote[]? notes, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_ara_pending")]
    internal static partial int AraPending(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_ara_revision")]
    internal static partial int AraRevision(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_ara_show_clip")]
    internal static partial EngineResult AraShowClip(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_ara_clip_version")]
    internal static partial int AraClipVersion(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_ara_restore_clip_version")]
    internal static partial EngineResult AraRestoreClipVersion(EngineHandle engine, int trackId, int clipIndex, int version);

    [LibraryImport(Library, EntryPoint = "nota_ara_take_version")]
    internal static partial int AraTakeVersion(EngineHandle engine, int trackId, int takeId);

    [LibraryImport(Library, EntryPoint = "nota_ara_restore_take_version")]
    internal static partial EngineResult AraRestoreTakeVersion(EngineHandle engine, int trackId, int takeId, int version);

    [LibraryImport(Library, EntryPoint = "nota_ara_editor_attach")]
    internal static partial EngineResult AraEditorAttach(EngineHandle engine, int trackId, int deviceIndex, nint parentWindow, ref int width, ref int height);

    [LibraryImport(Library, EntryPoint = "nota_ara_editor_resize")]
    internal static partial EngineResult AraEditorResize(EngineHandle engine, int trackId, int deviceIndex, ref int width, ref int height);

    [LibraryImport(Library, EntryPoint = "nota_ara_editor_clip")]
    internal static partial EngineResult AraEditorClip(EngineHandle engine, int trackId, int deviceIndex, int x, int y, int width, int height);

    [LibraryImport(Library, EntryPoint = "nota_ara_editor_detach")]
    internal static partial void AraEditorDetach(EngineHandle engine, int trackId, int deviceIndex);
}
