// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The clip strip of the multi-clip and Track-mode editor (specs/029, specs/125 US7): a band
// under the ruler, on the roll's own beat axis, with one row per track — the edited track
// first, then the reference tracks in arrangement order, at most three rows; further tracks
// sit behind a "+N" chip in the gutter with their eye toggles. Clips of one track that overlap
// are layered in their row (a later start on top) with a count on the overlap; a click picks
// the top clip, a second click on the same spot the one below. The active clip is a solid
// track-colour bar with derived ink and the ink-1 selected-clip outline (never orange); the
// others are panel-toned with a track-colour stripe, a reference (locked) clip's name one ink
// down with its lock shut. The lock on a non-active bar toggles reference. The gutter's
// chevron lists every open clip by name and bar; picking one makes it active and scrolls to it.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PianoRollView
{
    private readonly ScrollViewer _clipStripScroll = new()
    {
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
    };

    private sealed class ClipStrip : Control
    {
        public const double RowH = 18;
        public const int MaxRows = 3;
        private const double BarInset = 2, LockW = 16, Stripe = 3, SameSpotPx = 4;
        private const double EyeX = 2, EyeW = 20, ChipX = 23, ChipW = 23;
        private readonly PianoRollView _o;
        private readonly record struct Bar(int Track, int Clip, double Start, double End, int Slot, ISolidColorBrush Brush, string? TrackName);
        private readonly List<Bar> _bars = new();
        private ClipStripLayout _layout = ClipStripLayout.Build(Array.Empty<ClipStripLayout.Bar>(), -1, Array.Empty<int>());
        private readonly List<(int Track, ToggleButton Button)> _eyes = new();
        private int _lastPick = -1;
        private Point _lastPickAt;
        public Canvas Gutter { get; } = new() { Background = KeysBg };

        public ClipStrip(PianoRollView o)
        {
            _o = o;
            Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(this, Loc.T("piano_roll.clip_strip.click_a_clip_to_edit"));
        }

        /// <summary>Re-lays the bars (clips added, removed, moved) and sizes the strip.</summary>
        public void Relayout()
        {
            var set = _o._set;
            var bars = new List<Bar>();
            for (int k = 0; k < set.Count; k++)
            {
                var clip = set.Clips[k];
                bars.Add(new Bar(clip.TrackId, clip.ClipIndex, set.EditorStart(k), set.EditorEnd(k), k,
                    k < _o._slotBrushes.Count ? _o._slotBrushes[k] : _o._trackBrush, null));
            }
            var referenceOrder = new List<int>();
            foreach (var (track, clip) in _o._referenceClips)
            {
                if (!referenceOrder.Contains(track.Id)) referenceOrder.Add(track.Id);
                if (set.IndexOf(track.Id, clip.ClipIndex) < 0)
                    bars.Add(new Bar(track.Id, clip.ClipIndex, clip.StartBeat - set.Origin,
                        clip.StartBeat + clip.LengthBeats - set.Origin, -1, ArrangementView.TrackBrush(track.ColorIndex), track.Name));
            }
            IsVisible = set.IsMulti || bars.Count > set.Count;
            var layout = ClipStripLayout.Build(
                bars.Select(b => new ClipStripLayout.Bar(b.Track, b.Clip, b.Start, b.End, b.Slot < 0)).ToList(),
                set.ActiveClip.TrackId, referenceOrder, MaxRows);
            bool sameRows = layout.RowTracks.SequenceEqual(_layout.RowTracks) && layout.OverflowTracks.SequenceEqual(_layout.OverflowTracks);
            if (!_bars.SequenceEqual(bars)) _lastPick = -1;   // a click that re-laid the strip keeps its step-down
            _bars.Clear();
            _bars.AddRange(bars);
            _layout = layout;
            if (!sameRows || Gutter.Children.Count == 0) BuildGutter();
            Height = Math.Max(1, layout.RowCount) * RowH;
            Gutter.Height = Height;
            _o.FitControllerLanes();
            InvalidateVisual();
        }

        // One eye per shown row; the clip menu beside row 0's eye, the "+N" chip beside the
        // last row's when tracks overflow (they only overflow with all three rows shown).
        private void BuildGutter()
        {
            _eyes.Clear();
            Gutter.Children.Clear();
            for (int row = 0; row < _layout.RowCount; row++)
            {
                int track = _layout.RowTracks[row];
                var eye = new ToggleButton
                {
                    Width = EyeW, Height = RowH, Padding = new Thickness(0), Classes = { "icon", "ghost-eye" },
                };
                eye.Click += (_, _) =>
                {
                    _o.SetGhostTrackVisible(track, eye.IsChecked == true);
                    RefreshEyes();
                };
                Canvas.SetLeft(eye, EyeX);
                Canvas.SetTop(eye, row * RowH);
                Gutter.Children.Add(eye);
                _eyes.Add((track, eye));
            }
            var clips = GutterButton(new Glyph(GlyphKind.ChevronDown, 12) { Foreground = NotaPalette.TextSecondary },
                Loc.T("piano_roll.clip_strip.go_to_a_clip"));
            clips.Click += (_, _) => ClipMenu().ShowAt(clips);
            Canvas.SetLeft(clips, ChipX);
            Canvas.SetTop(clips, 0);
            Gutter.Children.Add(clips);
            if (_layout.OverflowTracks.Count > 0)
            {
                var more = GutterButton(new TextBlock
                {
                    Text = Loc.F("piano_roll.clip_strip.more_n", _layout.OverflowTracks.Count),
                    Classes = { "Value" }, Foreground = NotaPalette.TextSecondary,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                }, Loc.T("piano_roll.clip_strip.more_tracks"));
                more.Click += (_, _) => OverflowMenu().ShowAt(more);
                Canvas.SetLeft(more, ChipX);
                Canvas.SetTop(more, (_layout.RowCount - 1) * RowH);
                Gutter.Children.Add(more);
            }
            RefreshEyes();
        }

        private static Button GutterButton(Control content, string tip)
        {
            var b = new Button
            {
                Width = ChipW, Height = RowH, Padding = new Thickness(0), Classes = { "icon" },
                Content = content,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
            };
            ToolTip.SetTip(b, tip);
            Avalonia.Automation.AutomationProperties.SetName(b, tip);
            return b;
        }

        private string ClipName(int track, int clip) =>
            _o.ClipNameOf?.Invoke(track, clip) ?? Loc.F("common.track_n", track);

        // Every clip of the open tracks, in time order, by name and the bar it starts on.
        private MenuFlyout ClipMenu()
        {
            var set = _o._set;
            var menu = new MenuFlyout();
            int beatsPerBar = Math.Max(1, _o.BeatsPerBar);
            for (int k = 0; k < set.Count; k++)
            {
                int slot = k;
                var clip = set.Clips[k];
                int bar = (int)Math.Floor((set.Origin + set.EditorStart(k)) / beatsPerBar + 1e-9) + 1;
                var item = new MenuItem
                {
                    Header = Loc.F("piano_roll.clip_strip.clip_at_bar", ClipName(clip.TrackId, clip.ClipIndex), bar),
                    ToggleType = MenuItemToggleType.Radio,
                    IsChecked = slot == set.Active,
                };
                item.Click += (_, _) =>
                {
                    _o.SetActiveClip(slot);
                    _o.RevealClip(slot);
                };
                menu.Items.Add(item);
            }
            return menu;
        }

        // The tracks behind "+N", each with its ghost-notes toggle.
        private MenuFlyout OverflowMenu()
        {
            var menu = new MenuFlyout();
            foreach (int track in _layout.OverflowTracks)
            {
                int id = track;
                string name = _bars.FirstOrDefault(b => b.Track == id && b.TrackName is { Length: > 0 }).TrackName
                              ?? Loc.F("common.track_n", id);
                bool shown = !_o._hiddenGhostTracks.Contains(id);
                var item = new MenuItem { Header = name, ToggleType = MenuItemToggleType.CheckBox, IsChecked = shown };
                ToolTip.SetTip(item, shown ? Loc.T("piano_roll.clip_strip.hide_ghosts") : Loc.T("piano_roll.clip_strip.show_ghosts"));
                item.Click += (_, _) => _o.SetGhostTrackVisible(id, !shown);
                menu.Items.Add(item);
            }
            return menu;
        }

        private void RefreshEyes()
        {
            foreach (var (track, eye) in _eyes)
            {
                bool shown = !_o._hiddenGhostTracks.Contains(track);
                string label = shown ? Loc.T("piano_roll.clip_strip.hide_ghosts") : Loc.T("piano_roll.clip_strip.show_ghosts");
                eye.IsChecked = shown;
                eye.Content = new Glyph(shown ? GlyphKind.Eye : GlyphKind.EyeOff, 13)
                {
                    Foreground = shown ? NotaPalette.TextSecondary : NotaPalette.TextMuted,
                };
                ToolTip.SetTip(eye, label);
                Avalonia.Automation.AutomationProperties.SetName(eye, label);
            }
        }

        private Rect BarRect(int index)
        {
            var bar = _bars[index];
            int row = _layout.Rows[index];
            double x0 = _o.BeatToX(bar.Start), x1 = _o.BeatToX(bar.End);
            return new Rect(x0 + 1, row * RowH + BarInset, Math.Max(2, x1 - x0 - 2), RowH - 2 * BarInset);
        }

        private NotaFormattedText? ClipLabel(Bar clip, Rect bar, bool active, bool lockShown, IBrush ink, out Point position)
        {
            double x = bar.X + (active ? 6 : Stripe + 5);
            double room = bar.Right - x - (lockShown ? LockW + 2 : 6);
            position = default;
            if (room <= 12) return null;
            var text = new NotaFormattedText(ClipName(clip.Track, clip.Clip), NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.SansMedium, 9, ink)
            {
                MaxTextWidth = room,
                Trimming = TextTrimming.CharacterEllipsis,
                MaxLineCount = 1,
            };
            position = new Point(x, bar.Y + (bar.Height - text.Height) / 2);
            return text;
        }

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 0) return;
            ctx.FillRectangle(KeysBg, new Rect(0, 0, w, h));
            ctx.DrawLine(new Pen(Divider, 1), new Point(0, h - 0.5), new Point(w, h - 0.5));
            var set = _o._set;
            foreach (int i in _layout.PaintOrder())
            {
                var clip = _bars[i];
                var r = BarRect(i);
                if (r.Right < 0 || r.X > w) continue;
                bool active = clip.Slot == set.Active, inSet = clip.Slot >= 0;
                bool locked = !inSet || !set.IsEditable(clip.Slot);
                bool lockShown = inSet && !active && r.Width >= LockW + Stripe + 4;
                var track = clip.Brush as SolidColorBrush ?? NotaPalette.TextSecondary;
                using (ctx.PushClip(r))
                {
                    if (active)
                    {
                        ctx.FillRectangle(track, r, (float)NotaRadius.FieldValue);
                        ctx.DrawRectangle(null, new Pen(NotaPalette.TextPrimary, 1), r.Deflate(0.5), NotaRadius.FieldValue, NotaRadius.FieldValue);
                    }
                    else
                    {
                        // A layered bar keeps a seam round it, so the one below reads apart.
                        ctx.DrawRectangle(NotaPalette.SurfaceRaised, new Pen(Divider, 1), r.Deflate(0.5), NotaRadius.FieldValue, NotaRadius.FieldValue);
                        ctx.FillRectangle(track, new Rect(r.X, r.Y, Stripe, r.Height));
                    }
                    IBrush ink = active ? NotaPalette.InkOn(track) : locked ? NotaPalette.TextTertiary : NotaPalette.TextSecondary;
                    if (ClipLabel(clip, r, active, lockShown, ink, out var position) is { } text)
                        ctx.DrawText(text, position);
                    if (lockShown)
                        Glyph.Draw(ctx, locked ? GlyphKind.Lock : GlyphKind.LockOpen,
                            new Rect(r.Right - LockW + 2, r.Y + (r.Height - 11) / 2, 11, 11),
                            locked ? NotaPalette.TextSecondary : NotaPalette.TextTertiary);
                }
            }
            // The overlap count, at the right end of each layered stretch wide enough to hold it.
            foreach (var o in _layout.Overlaps)
            {
                double x0 = Math.Max(0, _o.BeatToX(o.Start)), x1 = Math.Min(w, _o.BeatToX(o.End));
                if (x1 - x0 < 14) continue;
                var count = new NotaFormattedText(o.Count.ToString(NotaNum.Culture), NotaNum.Culture, FlowDirection.LeftToRight,
                    NotaFonts.SansMedium, 8.5, NotaPalette.TextPrimary);
                double bw = Math.Max(11, count.Width + 5), bh = RowH - 2 * BarInset - 2;
                var badge = new Rect(x1 - bw - 2, o.Row * RowH + BarInset + 1, bw, bh);
                ctx.DrawRectangle(NotaPalette.BgSunken, new Pen(Divider, 1), badge.Deflate(0.5), NotaRadius.FineValue, NotaRadius.FineValue);
                ctx.DrawText(count, new Point(badge.X + (bw - count.Width) / 2, badge.Y + (bh - count.Height) / 2));
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            var p = e.GetPosition(this);
            int row = (int)Math.Floor(p.Y / RowH);
            bool sameSpot = _lastPick >= 0 && Math.Abs(p.X - _lastPickAt.X) <= SameSpotPx && (int)Math.Floor(_lastPickAt.Y / RowH) == row;
            int pick = _layout.Pick(row, _o.XToBeat(p.X), sameSpot ? _lastPick : -1);
            if (pick < 0) { _lastPick = -1; return; }
            _lastPick = pick;
            _lastPickAt = p;
            int k = _bars[pick].Slot;
            if (k < 0) return;   // a reference track's clip: shown for timing, edited in its own track
            var set = _o._set;
            var r = BarRect(pick);
            if (k != set.Active && p.X >= r.Right - LockW && r.Width >= LockW + Stripe + 4) _o.SetReference(k, set.IsEditable(k));
            else _o.SetActiveClip(k);
            e.Handled = true;
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            _o.RouteWheel(e, e.GetPosition(this).X);
            base.OnPointerWheelChanged(e);
        }
    }
}
