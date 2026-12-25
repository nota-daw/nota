// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The commands of a clip envelope in the command palette (specs/146, FR-025). They act on the
// envelope on screen. Cut, Copy, Paste, Duplicate and Delete are the Edit commands, which go to the
// envelope that has the keyboard (EnvelopeKeys).

using System;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Palette;

namespace Nota.App;

internal static class EnvelopeCommands
{
    public static void Bind(ICommandRegistry registry)
    {
        // needs: what is missing, or null.
        void B(string id, Action<ClipEnvelopeEditor> run, Func<ClipEnvelopeEditor, string?> needs)
            => registry.Bind(id, (_, _) => { if (EnvelopeKeys.OnScreen is { } editor) run(editor); },
                _ => (EnvelopeKeys.OnScreen is { } editor ? needs(editor) : Loc.T("clip_envelope.needs_envelope")) is { } why ? Availability.No(why) : Availability.Yes);
        static string? Points(ClipEnvelopeEditor e) => e.IsEmpty ? Loc.T("clip_envelope.needs_points") : null;
        static string? Selected(ClipEnvelopeEditor e) => e.HasSelection ? null : Loc.T("clip_envelope.needs_selection");
        static string? Two(ClipEnvelopeEditor e) => e.CanTransform ? null : Loc.T("clip_envelope.needs_two");

        B("envelope.selectAll", e => { e.SelectAll(); e.TakeKeys(); }, Points);
        B("envelope.invertSelection", e => { e.InvertSelection(); e.TakeKeys(); }, Points);
        B("envelope.clearSelection", e => e.ClearSelection(), Selected);
        B("envelope.pasteBetween", e => EnvelopeCopies.Paste(e, between: true), _ => EnvelopeCopies.CanPaste ? null : Loc.T("clip_envelope.needs_copy"));
        B("envelope.reverseTime", e => e.ReverseTime(), Two);
        B("envelope.flipValues", e => e.FlipValues(), Two);
        B("envelope.insertShape", e => e.OpenSection?.Invoke(ClipPanelSections.Shapes), _ => null);
        B("envelope.cleanUp", e => e.OpenSection?.Invoke(ClipPanelSections.CleanUp), e => e.Items.Length > 2 ? null : Loc.T("clip_envelope.needs_three"));
        B("envelope.reset", e => e.Reset([e.Kind]), Points);
        B("envelope.resetRange", e => e.ResetRange(), e => e.HasRange ? Points(e) : Loc.T("main.commands.select_a_time_range_first"));
        B("envelope.resetAll", e => e.ResetAll?.Invoke(), _ => null);
    }
}
