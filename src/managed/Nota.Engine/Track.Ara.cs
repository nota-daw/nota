// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>What a device can do with its track's clips through ARA (specs/155).</summary>
/// <param name="Capable">The plug-in supports ARA in a format Nota offers it for.</param>
/// <param name="HasClips">It has this track's clips. One device per audio track can.</param>
/// <param name="PlaysClips">It plays them; otherwise it still processes the track's sound.</param>
/// <param name="EditsUnsaved">It failed to store its edits in the state read last: that has older ones, or none.</param>
public readonly record struct AraDeviceInfo(
    bool Capable, bool HasClips, bool PlaysClips, bool CanStretch, bool SharesNotes, int Clips, int Analysing, bool EditsUnsaved);

public enum AraClipState { AsRecorded, Analysing, Playing, Unreadable }

/// <param name="Version">The edited version the clip has, 0 for none. Parts of one clip share it.</param>
/// <param name="Stretches">The plug-in follows the clip's warp.</param>
/// <param name="Plays">The track has a plug-in that is on and plays clips.</param>
public readonly record struct AraClipInfo(int Version, AraClipState State, float Progress, bool Stretches, bool Plays);

/// <summary>A note the plug-in found, in beats from the clip's start.</summary>
public readonly record struct AraNote(double StartBeat, double LengthBeats, int Pitch, float Velocity);

public sealed partial class Track
{
    /// <summary>The device that has the track's clips, or -1.</summary>
    public int AraDeviceIndex
    {
        get { EnsureAvailable(); return NativeMethods.AraDevice(_engine.Handle, Id); }
    }

    public AraDeviceInfo GetAraInfo(int deviceIndex)
    {
        EnsureAvailable();
        return NativeMethods.AraInfo(_engine.Handle, Id, deviceIndex, out var i) == EngineResult.Ok
            ? new AraDeviceInfo(i.Capable != 0, i.HasDocument != 0, i.PlaysClips != 0, i.CanStretch != 0,
                i.SharesNotes != 0, i.Clips, i.Analysing, i.EditsUnsaved != 0)
            : default;
    }

    public AraClipInfo GetAraClipInfo(int clipIndex)
    {
        EnsureAvailable();
        return NativeMethods.AraClipInfo(_engine.Handle, Id, clipIndex, out var i) == EngineResult.Ok
            ? new AraClipInfo(i.Version, (AraClipState)i.State, i.Progress, i.Stretches != 0, i.Plays != 0)
            : default;
    }

    /// <summary>The notes the plug-in found in the clip, with the edits made there.</summary>
    public AraNote[] ReadAraNotes(int clipIndex)
    {
        EnsureAvailable();
        int count = NativeMethods.AraClipNotes(_engine.Handle, Id, clipIndex, null, 0);
        if (count <= 0) return [];
        var native = new NativeAraNote[count];
        count = Math.Min(count, NativeMethods.AraClipNotes(_engine.Handle, Id, clipIndex, native, count));
        return native.Take(count).Select(n => new AraNote(n.StartBeat, n.LengthBeats, n.Pitch, n.Velocity)).ToArray();
    }

    /// <summary>Selects the clip in the plug-in's editor.</summary>
    public bool ShowAraClip(int clipIndex)
    {
        EnsureAvailable();
        return NativeMethods.AraShowClip(_engine.Handle, Id, clipIndex) == EngineResult.Ok;
    }

    public int GetClipAraVersion(int clipIndex)
    {
        EnsureAvailable();
        return NativeMethods.AraClipVersion(_engine.Handle, Id, clipIndex);
    }

    /// <summary>For opening projects: makes no undo step.</summary>
    public bool RestoreClipAraVersion(int clipIndex, int version)
    {
        EnsureAvailable();
        return NativeMethods.AraRestoreClipVersion(_engine.Handle, Id, clipIndex, version) == EngineResult.Ok;
    }

    public int GetTakeAraVersion(int takeId)
    {
        EnsureAvailable();
        return NativeMethods.AraTakeVersion(_engine.Handle, Id, takeId);
    }

    /// <summary>For opening projects: makes no undo step.</summary>
    public bool RestoreTakeAraVersion(int takeId, int version)
    {
        EnsureAvailable();
        return NativeMethods.AraRestoreTakeVersion(_engine.Handle, Id, takeId, version) == EngineResult.Ok;
    }
}

public sealed partial class DeviceChain
{
    /// <summary>Opens the plug-in's editor inside a native window of the app. The size, in that
    /// window's pixels, is what is asked for and comes back as the editor took it. False where a
    /// plug-in can't be shown in another window.</summary>
    public bool AttachPluginEditor(int deviceIndex, nint parentWindow, ref int width, ref int height) =>
        NativeMethods.AraEditorAttach(Handle, _track.Id, deviceIndex, parentWindow, ref width, ref height) == EngineResult.Ok;

    /// <summary>Asks the editor for a size and reads the one it took; 0 × 0 only reads.</summary>
    public bool ResizePluginEditor(int deviceIndex, ref int width, ref int height) =>
        NativeMethods.AraEditorResize(Handle, _track.Id, deviceIndex, ref width, ref height) == EngineResult.Ok;

    /// <summary>Shows only this part of the window the editor is in. False where that can't be done.</summary>
    public bool ClipPluginEditor(int deviceIndex, int x, int y, int width, int height) =>
        NativeMethods.AraEditorClip(Handle, _track.Id, deviceIndex, x, y, width, height) == EngineResult.Ok;

    /// <summary>Whether the plug-in failed to store its ARA edits in the state read last.</summary>
    public bool HasUnsavedAraEdits(int deviceIndex) => _track.GetAraInfo(deviceIndex).EditsUnsaved;

    /// <summary>Closes it. Safe to call when it isn't open.</summary>
    public void DetachPluginEditor(int deviceIndex) =>
        NativeMethods.AraEditorDetach(Handle, _track.Id, deviceIndex);
}
