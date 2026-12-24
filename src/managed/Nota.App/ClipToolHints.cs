// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>The MIDI clip editor's gesture hints: what a tool does in each place the pointer
/// can be (specs/125, #1395).</summary>
internal static class ClipToolHints
{
    /// <summary>The expression lanes: a gesture needs a note under it (US8).</summary>
    internal static string Expression(EditTool tool, bool overNote) => !overNote ? Loc.T("clip_tools.expr_outside_hint") : tool switch
    {
        EditTool.Draw => Loc.T("clip_tools.expr_draw_hint"),
        EditTool.Erase => Loc.T("clip_tools.expr_erase_hint"),
        EditTool.Paint => Loc.T("clip_tools.paint_lane_hint"),
        EditTool.Line => Loc.T("clip_tools.line_lane_hint"),
        _ => Loc.T("clip_tools.expr_select_hint"),
    };

    /// <summary>The velocity and controller lanes. Split and Mute act on notes only.</summary>
    internal static string Lane(EditTool tool) => tool switch
    {
        EditTool.Draw => Loc.T("clip_tools.draw_lane_hint"),
        EditTool.Erase => Loc.T("clip_tools.erase_lane_hint"),
        EditTool.Paint => Loc.T("clip_tools.paint_lane_hint"),
        EditTool.Line => Loc.T("clip_tools.line_lane_hint"),
        EditTool.Split => Loc.T("clip_tools.split_hint"),
        EditTool.Mute => Loc.T("clip_tools.mute_hint"),
        _ => Loc.T("clip_tools.select_lane_hint"),
    };

    /// <summary>A clip's envelope over the notes: Draw draws, every other tool selects (specs/146).</summary>
    internal static string Envelope(EditTool tool, ClipEnvelopeEditor? envelope) => tool == EditTool.Draw ? Loc.T("clip_tools.audio_draw_hint")
        : envelope?.HasRange == true ? MenuKit.Keys(Loc.T("clip_tools.envelope_range_hint"))
        : envelope?.SelectedCount > 1 ? MenuKit.Keys(Loc.T("clip_tools.envelope_group_hint"))
        : envelope?.SelectedCount > 0 ? MenuKit.Keys(Loc.T("clip_tools.envelope_selection_hint")) : MenuKit.Keys(Loc.T("clip_tools.envelope_hint"));

    internal static string Notes(EditTool tool) => tool switch
    {
        EditTool.Draw => Loc.T("clip_tools.draw_hint"),
        EditTool.Erase => Loc.T("clip_tools.erase_hint"),
        EditTool.Paint => Loc.T("clip_tools.paint_hint"),
        EditTool.Line => Loc.T("clip_tools.line_hint"),
        EditTool.Split => Loc.T("clip_tools.split_hint"),
        EditTool.Mute => Loc.T("clip_tools.mute_hint"),
        _ => PianoRollView.SingleClickAddsNote ? Loc.T("clip_props.note_grid_edit_hint") : Loc.T("clip_props.note_grid_edit_hint_double"),
    };
}
