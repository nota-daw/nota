// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation.Detail;

/// <summary>What the detached Devices/Clip window shows in its clip pane when it opens.</summary>
public enum DetachedClipContent
{
    /// <summary>The clip editor the docked panel shows now.</summary>
    Current,

    /// <summary>The clip editor shown most recently, kept while another tab was on screen.</summary>
    Last,

    /// <summary>A hint to select a clip.</summary>
    Placeholder,
}

/// <summary>
/// Moving the Devices/Clip editors between the docked panel and the detached window
/// (#1247, 011). The editors are moved, never rebuilt, so their selection and target carry
/// over; these rules pick what moves and where the panel lands.
/// </summary>
public static class EditorHostTransfer
{
    /// <summary>Undocking takes the clip editor on screen, else the last one shown, else a
    /// hint.</summary>
    public static DetachedClipContent Undock(bool dockedEditorShown, bool lastEditorKept)
        => dockedEditorShown ? DetachedClipContent.Current
         : lastEditorKept ? DetachedClipContent.Last
         : DetachedClipContent.Placeholder;

    /// <summary>Docking reopens Devices for the selected track, else for the last instrument
    /// track. Returns 0 when there is neither; the panel then stays as it is.</summary>
    public static int DockDevicesTrack(int selectedTrack, int lastInstrumentTrack)
        => selectedTrack > 0 ? selectedTrack : lastInstrumentTrack > 0 ? lastInstrumentTrack : 0;
}
