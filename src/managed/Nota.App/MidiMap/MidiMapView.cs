// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The "MIDI Map" browser tab (specs/154): the learned mappings grouped by what they drive, each
// with its source, output range, Invert and delete.
//
// Nothing announces a renamed track or a replaced device, so while the tab is visible it compares
// what it shows with what it should show, as the track inspector does. Only what differs is
// touched and a mapping keeps its row, so the scroll position and a value being typed survive;
// while a value is dragged the update waits.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal sealed class MidiMapView : UserControl
{
    // Tab widths, without the browser's rail.
    private const double NarrowMax = 250, TightMax = 190;

    private readonly MidiLearnService _learn;
    private readonly MidiMapContents _contents;
    private readonly Func<bool> _engineSuspended;
    private readonly DispatcherTimer _poll;
    private readonly TextBlock _title, _total;
    private readonly Border _footer;
    private readonly StackPanel _list = new();
    private readonly ScrollViewer _scroll;
    private readonly Control _empty;
    private readonly Dictionary<MidiMapping, MidiMapRow> _rows = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(MidiMapGroupKind, int), MidiMapGroupView> _groups = [];
    private List<MidiMapGroup>? _shown;
    private MidiMapLayout _layout;

    public MidiMapView(MidiLearnService learn, TrackCollection tracks, Func<bool> engineSuspended)
    {
        _learn = learn;
        _contents = new MidiMapContents(tracks, learn);
        _engineSuspended = engineSuspended;
        _poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _poll.Tick += (_, _) => { if (IsEffectivelyVisible) Refresh(); };

        _title = new TextBlock
        {
            Text = Loc.T("midi_map.midi_mappings"), FontSize = NotaType.Title, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        var header = new Border { Height = 38, Child = _title };
        _total = new TextBlock
        {
            FontSize = NotaType.Body, Foreground = NotaPalette.TextTertiary,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        _footer = new Border { Height = 30, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 0), Child = _total };
        _scroll = new ScrollViewer
        {
            Content = new Border { Child = _list, Padding = new Thickness(0, 0, 0, 8) },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        // A value that Tab brings into view stops under the heading that sticks to the top, not behind it.
        _list.AddHandler(RequestBringIntoViewEvent, (_, e) => e.TargetRect = e.TargetRect.Inflate(new Thickness(0, MidiMapGroupView.HeadingH, 0, 0)));
        _scroll.ScrollChanged += (_, _) => StickHeadings();
        _list.LayoutUpdated += (_, _) => StickHeadings();
        _empty = Steps();
        ValueEntry.SetScope(this, true);   // Tab in a value box: minimum, maximum, the next mapping

        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_footer, Dock.Bottom);
        Content = new DockPanel { Children = { header, _footer, new Panel { Children = { _scroll, _empty } } } };
        ApplyLayout();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _learn.MappingsChanged += Refresh;
        Refresh();
        _poll.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _poll.Stop();
        _learn.MappingsChanged -= Refresh;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var layout = e.NewSize.Width <= TightMax ? MidiMapLayout.Tight : e.NewSize.Width <= NarrowMax ? MidiMapLayout.Narrow : MidiMapLayout.Wide;
        if (layout == _layout) return;
        _layout = layout;
        ApplyLayout();
    }

    private void ApplyLayout()
    {
        double left = _layout == MidiMapLayout.Tight ? 8 : 12;
        _title.Margin = _total.Margin = new Thickness(left, 0, 8, 0);
        foreach (var g in _groups.Values) g.SetLayout(_layout);
        foreach (var r in _rows.Values) r.SetLayout(_layout);
    }

    // ---- refresh --------------------------------------------------------------------------

    private void Refresh()
    {
        // Freeze and export replace the session on a worker; the poll catches up afterwards.
        if (_engineSuspended() || _rows.Values.Any(r => r.Setting)) return;
        var now = _contents.Read();
        foreach (var text in now.SelectMany(g => g.Rows))
            if (_rows.TryGetValue(text.Mapping, out var row)) row.Show(text);   // its range may have changed
        if (_shown is not null && _shown.Count == now.Count && _shown.Zip(now).All(p => p.First.SameAs(p.Second))) return;
        _shown = now;

        int total = now.Sum(g => g.Rows.Count);
        _total.Text = total == 0 ? Loc.T("midi_map.count_none") : Loc.Plural("midi_map.count", total);
        _scroll.IsVisible = total > 0;
        _empty.IsVisible = total == 0;

        var live = now.SelectMany(g => g.Rows).Select(r => r.Mapping).ToHashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var gone in _rows.Keys.Where(m => !live.Contains(m)).ToList()) _rows.Remove(gone);
        var keys = now.Select(g => (g.Kind, g.TrackId)).ToHashSet();
        foreach (var gone in _groups.Keys.Where(k => !keys.Contains(k)).ToList())
            if (_groups.Remove(gone, out var view)) view.Rows.Children.Clear();   // its rows may be needed elsewhere

        // A row that moves to another group leaves the old one first: a control has one parent.
        var groups = now.Select(g => (Data: g, View: GroupFor(g), Rows: g.Rows.Select(RowFor).ToList())).ToList();
        foreach (var g in groups) DropOthers(g.View.Rows.Children, g.Rows);
        foreach (var g in groups) Arrange(g.View.Rows.Children, g.Rows);
        var views = groups.Select(g => g.View).ToList();
        DropOthers(_list.Children, views);
        Arrange(_list.Children, views);
    }

    private MidiMapGroupView GroupFor(MidiMapGroup group)
    {
        if (!_groups.TryGetValue((group.Kind, group.TrackId), out var view))
        {
            _groups[(group.Kind, group.TrackId)] = view = new MidiMapGroupView();
            view.SetLayout(_layout);
        }
        view.Show(group);
        return view;
    }

    private MidiMapRow RowFor(MidiMapRowText text)
    {
        if (!_rows.TryGetValue(text.Mapping, out var row))
        {
            _rows[text.Mapping] = row = new MidiMapRow(text.Mapping, _learn.RemoveMapping);
            row.SetLayout(_layout);
            row.Released += () => Dispatcher.UIThread.Post(Refresh);
            row.Show(text);
        }
        return row;
    }

    private static void DropOthers(Avalonia.Controls.Controls children, IReadOnlyCollection<Control> keep)
    {
        for (int i = children.Count - 1; i >= 0; i--)
            if (!keep.Contains(children[i])) children.RemoveAt(i);
    }

    private static void Arrange(Avalonia.Controls.Controls children, IReadOnlyList<Control> wanted)
    {
        for (int i = 0; i < wanted.Count; i++)
        {
            if (i < children.Count && ReferenceEquals(children[i], wanted[i])) continue;
            children.Remove(wanted[i]);
            children.Insert(i, wanted[i]);
        }
    }

    private void StickHeadings()
    {
        foreach (var g in _groups.Values) g.Stick(_scroll.Offset.Y);
    }

    // ---- the empty tab ----------------------------------------------------------------------

    private static StackPanel Steps()
    {
        var steps = new StackPanel { Spacing = 9, MaxWidth = 220 };
        // The button's name is set apart from the sentence, wherever a language puts it.
        const char gap = '\u0001';
        string[] first = Loc.F("midi_map.step_turn_on", gap).Split(gap);
        steps.Children.Add(Step(1, new Run(first[0]),
            new Run(Loc.T("midi_map.midi_button")) { FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextSecondary },
            new Run(first.Length > 1 ? first[1] : "")));
        steps.Children.Add(Step(2, new Run(Loc.T("midi_map.step_click"))));
        steps.Children.Add(Step(3, new Run(Loc.T("midi_map.step_move"))));
        return new StackPanel
        {
            Spacing = 12, Margin = new Thickness(20, 0), VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = Loc.T("midi_map.empty_title"), FontSize = NotaType.Title, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextSecondary,
                    TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                },
                steps,
            },
        };
    }

    private static DockPanel Step(int number, params Run[] words)
    {
        var n = new TextBlock { Text = NotaNum.Str(number, "0"), FontSize = NotaType.Body, Width = 20, Foreground = NotaPalette.TextDisabled };
        DockPanel.SetDock(n, Dock.Left);
        var text = new TextBlock { FontSize = NotaType.Body, Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap };
        text.Inlines!.AddRange(words);
        return new DockPanel { Children = { n, text } };
    }
}
