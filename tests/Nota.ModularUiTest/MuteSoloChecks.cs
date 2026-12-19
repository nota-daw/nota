// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Issue #419: the header Mute and Solo chips stay mutually exclusive in the engine and
// refresh both their lit states and the row VM after each click.

using System;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;

internal static class MuteSoloChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var track = engine.Tracks.AddAudio();
        var arrangement = new ArrangementView(engine);
        var host = new Window { Width = 1000, Height = 620, Content = arrangement };
        host.Show();
        pump();

        var headers = (Control)typeof(ArrangementView)
            .GetField("_headers", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(arrangement)!;

        TextBlock ChipText(string text) => headers.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Text == text && t.Parent is Border { Child: TextBlock });

        Border Chip(string text) => (Border)ChipText(text).Parent!;

        bool Lit(string text) => ReferenceEquals(Chip(text).Background,
            text == "M" ? NotaPalette.Mute : NotaPalette.Solo);

        (bool Muted, bool Soloed) State()
        {
            track.TryGetSnapshot(out var snapshot);
            return (snapshot.IsMuted, snapshot.IsSoloed);
        }

        void Click(string text)
        {
            var chip = Chip(text);
            var point = chip.TranslatePoint(new Point(chip.Bounds.Width / 2, chip.Bounds.Height / 2), host)!.Value;
            host.MouseDown(point, MouseButton.Left);
            host.MouseUp(point, MouseButton.Left);
            pump();
        }

        check(State() == (false, false) && !Lit("M") && !Lit("S"),
            "Mute and Solo chips start off");

        Click("M");
        check(State() == (true, false) && Lit("M") && !Lit("S"),
            "Clicking Mute lights Mute");

        Click("S");
        check(State() == (false, true) && !Lit("M") && Lit("S"),
            "Clicking Solo while muted clears the Mute chip");

        Click("S");
        check(State() == (true, false) && Lit("M") && !Lit("S"),
            "Clicking Solo off restores the Mute chip");

        Click("M");
        Click("S");
        Click("M");
        check(State() == (true, false) && Lit("M") && !Lit("S"),
            "Clicking Mute while soloed cancels Solo and lights Mute");

        Click("M");
        check(State() == (false, false) && !Lit("M") && !Lit("S"),
            "Turning Mute off does not bring Solo back");

        host.Close();
        pump();

        // Live-freeze hand-offs also keep Mute and Solo mutually exclusive.
        using var freezeEngine = new Engine();
        var source = freezeEngine.Tracks.AddAudio();
        var frozen = freezeEngine.Tracks.AddAudio();
        static (bool Muted, bool Soloed) Mix(Track track)
        {
            track.TryGetSnapshot(out var snapshot);
            return (snapshot.IsMuted, snapshot.IsSoloed);
        }
        static bool Valid(params Track[] tracks) => tracks.All(t =>
        {
            t.TryGetSnapshot(out var snapshot);
            return !(snapshot.IsMuted && snapshot.IsSoloed);
        });

        source.SetSolo(true);
        FreezeMix.Start(source, frozen);
        check(Mix(source) == (true, false) && Mix(frozen) == (false, true) && Valid(source, frozen),
            "Freezing a soloed source moves Solo to the bounce and sleeps the source");

        FreezeMix.BeginEdit(freezeEngine.Tracks, source.Id, frozen.Id);
        check(Mix(source) == (false, true) && Mix(frozen) == (true, false) && Valid(source, frozen),
            "Editing hands Solo back to the source and sleeps the bounce");

        FreezeMix.HandOffToFrozen(freezeEngine.Tracks, source.Id, frozen.Id);
        check(Mix(source) == (true, false) && Mix(frozen) == (false, true) && Valid(source, frozen),
            "Committing hands Solo back to the bounce and keeps the pair valid");

        FreezeMix.Unfreeze(freezeEngine.Tracks, source.Id, frozen.Id, restoreFromFrozen: true);
        check(freezeEngine.Tracks.FindById(frozen.Id) is null && Mix(source) == (false, true) && Valid(source),
            "Unfreezing restores Solo on the source");

        source.SetMute(true);
        check(Mix(source) == (true, false) && Valid(source),
            "Mute on a soloed source cancels Solo without leaving a contradiction");

        // The hidden Mute that Solo temporarily overrode survives a freeze/edit hand-off.
        source.ApplyMuteSolo(default);
        source.SetMute(true);
        source.SetSolo(true);
        var nextFrozen = freezeEngine.Tracks.AddAudio();
        FreezeMix.Start(source, nextFrozen);
        FreezeMix.BeginEdit(freezeEngine.Tracks, source.Id, nextFrozen.Id);
        source.SetSolo(false);
        check(Mix(source) == (true, false) && Valid(source, nextFrozen),
            "Freeze hand-offs keep the Mute that Solo overrode");

        // Deleting either side of a live-freeze link restores the active pair to the survivor.
        var lostSource = freezeEngine.Tracks.AddAudio();
        var lostBounce = freezeEngine.Tracks.AddAudio();
        lostSource.SetMute(true);
        lostSource.SetSolo(true);
        var lostMix = FreezeMix.Start(lostSource, lostBounce);
        var lostLink = new FreezeLink { SourceId = lostSource.Id, FrozenId = lostBounce.Id, Mix = lostMix };
        freezeEngine.Tracks.Remove(lostBounce);
        FreezeMix.PartnerLost(freezeEngine.Tracks, lostLink, hasSource: true, hasFrozen: false);
        bool restoredSolo = Mix(lostSource) == (false, true) && Valid(lostSource);
        lostSource.SetSolo(false);
        check(restoredSolo && Mix(lostSource) == (true, false),
            "Deleting the bounce restores Solo and its saved Mute on the sleeping source");

        var editingSource = freezeEngine.Tracks.AddAudio();
        var editingBounce = freezeEngine.Tracks.AddAudio();
        editingSource.SetSolo(true);
        var editingMix = FreezeMix.Start(editingSource, editingBounce);
        FreezeMix.BeginEdit(freezeEngine.Tracks, editingSource.Id, editingBounce.Id);
        var editingLink = new FreezeLink
        {
            SourceId = editingSource.Id, FrozenId = editingBounce.Id, State = LinkState.Editing, Mix = editingMix,
        };
        freezeEngine.Tracks.Remove(editingSource);
        FreezeMix.PartnerLost(freezeEngine.Tracks, editingLink, hasSource: false, hasFrozen: true);
        check(Mix(editingBounce) == (false, true) && Valid(editingBounce),
            "Deleting the source while editing restores Solo on the sleeping bounce");

        // Changing Mute/Solo on the active side after freezing is captured right before removal.
        var staleSource = freezeEngine.Tracks.AddAudio();
        var staleBounce = freezeEngine.Tracks.AddAudio();
        var staleLink = new FreezeLink
        {
            SourceId = staleSource.Id,
            FrozenId = staleBounce.Id,
            Mix = FreezeMix.Start(staleSource, staleBounce),
        };
        var activeLinks = new[] { staleLink };
        void OnRemoving() => FreezeMix.RefreshActive(activeLinks, freezeEngine.Tracks);
        freezeEngine.Tracks.Removing += OnRemoving;
        try
        {
            staleBounce.SetMute(true);
            staleBounce.SetSolo(true);
            freezeEngine.Tracks.Remove(staleBounce);
            FreezeMix.PartnerLost(freezeEngine.Tracks, staleLink, hasSource: true, hasFrozen: false);
            bool staleRestoredSolo = Mix(staleSource) == (false, true) && Valid(staleSource);
            staleSource.SetSolo(false);
            check(staleRestoredSolo && Mix(staleSource) == (true, false),
                "Deleting a bounce after changing its Solo/Mute restores the latest pair to the source");

            var staleEditSource = freezeEngine.Tracks.AddAudio();
            var staleEditBounce = freezeEngine.Tracks.AddAudio();
            var staleEditLink = new FreezeLink
            {
                SourceId = staleEditSource.Id,
                FrozenId = staleEditBounce.Id,
                State = LinkState.Editing,
                Mix = FreezeMix.Start(staleEditSource, staleEditBounce),
            };
            FreezeMix.BeginEdit(freezeEngine.Tracks, staleEditSource.Id, staleEditBounce.Id);
            activeLinks = new[] { staleEditLink };
            staleEditSource.SetMute(true);
            staleEditSource.SetSolo(true);
            freezeEngine.Tracks.Remove(new[] { staleEditSource.Id });
            FreezeMix.PartnerLost(freezeEngine.Tracks, staleEditLink, hasSource: false, hasFrozen: true);
            bool editRestoredSolo = Mix(staleEditBounce) == (false, true) && Valid(staleEditBounce);
            staleEditBounce.SetSolo(false);
            check(editRestoredSolo && Mix(staleEditBounce) == (true, false),
                "Deleting an editing source after changing its Solo/Mute restores the latest pair to the bounce");
        }
        finally { freezeEngine.Tracks.Removing -= OnRemoving; }

        var fallbackBounce = freezeEngine.Tracks.AddAudio();
        fallbackBounce.SetMute(true);
        FreezeMix.HandOffToFrozen(freezeEngine.Tracks, sourceId: -999, fallbackBounce.Id, new TrackMuteSolo(false, true, true));
        bool fallbackSolo = Mix(fallbackBounce) == (false, true) && Valid(fallbackBounce);
        fallbackBounce.SetSolo(false);
        check(fallbackSolo && Mix(fallbackBounce) == (true, false),
            "HandOffToFrozen keeps the saved pair when the source is already gone");
    }
}
