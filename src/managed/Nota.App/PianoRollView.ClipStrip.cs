// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The clip strip of the multi-clip editor (specs/029-multi-clip-editing): a row under the
// ruler, on the roll's own beat axis, with one bar per open clip over its span. Clips of
// different tracks that overlap stack in rows. The active clip is the chosen one: a solid
// track-colour bar with derived ink and an accent outline. The others are panel-toned with a
// track-colour stripe; a reference (locked) clip's name steps down an ink and its lock is
// shut. A click makes a clip active; the lock on a non-active bar toggles reference. Shown
// only while two or more clips are open.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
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
        private const double BarInset = 2, LockW = 16, Stripe = 3;
        private readonly PianoRollView _o;
        private readonly record struct Bar(int Track, int Clip, double Start, double End, int Slot, ISolidColorBrush Brush);
        private readonly List<(Bar Bar, int Row)> _bars = new();
        private readonly List<(int Track, ToggleButton Button)> _eyes = new();
        public Canvas Gutter { get; } = new() { Background = KeysBg };

        public ClipStrip(PianoRollView o)
        {
            _o = o;
            Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(this, Loc.T("piano_roll.clip_strip.click_a_clip_to_edit"));
        }

        /// <summary>Re-stacks the bars (clips added, removed, moved) and sizes the strip.</summary>
        public void Relayout()
        {
            var set = _o._set;
            var clips = new List<Bar>();
            for (int k = 0; k < set.Count; k++)
            {
                var clip = set.Clips[k];
                clips.Add(new Bar(clip.TrackId, clip.ClipIndex, set.EditorStart(k), set.EditorEnd(k), k,
                    k < _o._slotBrushes.Count ? _o._slotBrushes[k] : _o._trackBrush));
            }
            foreach (var (track, clip) in _o._referenceClips)
                if (set.IndexOf(track.Id, clip.ClipIndex) < 0)
                    clips.Add(new Bar(track.Id, clip.ClipIndex, clip.StartBeat - set.Origin,
                        clip.StartBeat + clip.LengthBeats - set.Origin, -1, ArrangementView.TrackBrush(track.ColorIndex)));
            IsVisible = set.IsMulti || clips.Count > set.Count;
            var bars = new List<(Bar Bar, int Row)>();
            int rows = 0;
            foreach (var track in clips.GroupBy(clip => clip.Track))
            {
                var rowEnds = new List<double>();
                foreach (var clip in track.OrderBy(clip => clip.Start))
                {
                    int row = rowEnds.FindIndex(end => end <= clip.Start + 1e-9);
                    if (row < 0) { row = rowEnds.Count; rowEnds.Add(clip.End); }
                    else rowEnds[row] = clip.End;
                    bars.Add((clip, rows + row));
                }
                rows += rowEnds.Count;
            }
            if (!_bars.SequenceEqual(bars))
            {
                _bars.Clear();
                _bars.AddRange(bars);
                _eyes.Clear();
                Gutter.Children.Clear();
                foreach (var row in _bars.DistinctBy(entry => entry.Row))
                {
                    int track = row.Bar.Track;
                    var eye = new ToggleButton
                    {
                        Width = 24, Height = RowH, Padding = new Thickness(0), Classes = { "icon", "ghost-eye" },
                    };
                    eye.Click += (_, _) =>
                    {
                        _o.SetGhostTrackVisible(track, eye.IsChecked == true);
                        RefreshEyes();
                    };
                    Canvas.SetLeft(eye, 4);
                    Canvas.SetTop(eye, row.Row * RowH);
                    Gutter.Children.Add(eye);
                    _eyes.Add((track, eye));
                }
                RefreshEyes();
            }
            Height = Math.Max(1, rows) * RowH;
            Gutter.Height = Height;
            _o.FitControllerLanes();
            InvalidateVisual();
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

        private Rect BarRect(Bar bar, int row)
        {
            double x0 = _o.BeatToX(bar.Start), x1 = _o.BeatToX(bar.End);
            return new Rect(x0 + 1, row * RowH + BarInset, Math.Max(2, x1 - x0 - 2), RowH - 2 * BarInset);
        }

        private NotaFormattedText? ClipLabel(Bar clip, Rect bar, bool active, IBrush ink, out Point position)
        {
            double x = bar.X + (active ? 6 : Stripe + 5);
            double room = bar.Right - x - (active ? 6 : LockW + 2);
            position = default;
            if (room <= 12) return null;
            string name = _o.ClipNameOf?.Invoke(clip.Track, clip.Clip) ?? Loc.F("common.track_n", clip.Track);
            var text = new NotaFormattedText(name, NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.SansMedium, 9, ink)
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
            foreach (var (clip, row) in _bars)
            {
                var r = BarRect(clip, row);
                if (r.Right < 0 || r.X > w) continue;
                bool active = clip.Slot == set.Active, locked = !set.IsEditable(clip.Slot);
                var track = clip.Brush as SolidColorBrush ?? NotaPalette.TextSecondary;
                using (ctx.PushClip(r))
                {
                    if (active)
                    {
                        ctx.FillRectangle(track, r, (float)NotaRadius.FieldValue);
                        ctx.DrawRectangle(null, new Pen(NotaPalette.Accent, 1), r.Deflate(0.5), NotaRadius.FieldValue, NotaRadius.FieldValue);
                    }
                    else
                    {
                        ctx.FillRectangle(NotaPalette.SurfaceRaised, r, (float)NotaRadius.FieldValue);
                        ctx.FillRectangle(track, new Rect(r.X, r.Y, Stripe, r.Height));
                    }
                    IBrush ink = active ? NotaPalette.InkOn(track) : locked ? NotaPalette.TextTertiary : NotaPalette.TextSecondary;
                    if (ClipLabel(clip, r, active, ink, out var position) is { } text)
                        ctx.DrawText(text, position);
                    if (!active && r.Width >= LockW + Stripe + 4)
                        Glyph.Draw(ctx, locked ? GlyphKind.Lock : GlyphKind.LockOpen,
                            new Rect(r.Right - LockW + 2, r.Y + (r.Height - 11) / 2, 11, 11),
                            locked ? NotaPalette.TextSecondary : NotaPalette.TextTertiary);
                }
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            var p = e.GetPosition(this);
            var set = _o._set;
            // Topmost row first is irrelevant: bars in one row never overlap.
            foreach (var (clip, row) in _bars)
            {
                int k = clip.Slot;
                if (k < 0) continue;
                var r = BarRect(clip, row);
                if (!r.Contains(p)) continue;
                if (k != set.Active && p.X >= r.Right - LockW) _o.SetReference(k, set.IsEditable(k));
                else _o.SetActiveClip(k);
                e.Handled = true;
                return;
            }
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            _o.RouteWheel(e, e.GetPosition(this).X);
            base.OnPointerWheelChanged(e);
        }
    }
}
