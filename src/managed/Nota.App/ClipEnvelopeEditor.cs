// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The points of one clip envelope, as the audio and the MIDI clip editors show and edit them
// (specs/145, #117; specs/146, #116). Select picks points by click or frame and drags the
// selected ones together, or transforms them by the handles of their frame (EnvelopeHandles);
// with Shift it picks a stretch of time, whose edits leave the line outside (EnvelopeRange);
// a segment bends; Draw, Line and Erase work as their names say. A drag
// is computed from the points at the press, plays while it lasts and is one undo step
// (LiveEnvelopeEdit); Esc or a lost pointer puts the envelope back. The host maps beats and
// values to its axes (EnvelopeFrame) and says where the clip sits in the song.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal sealed class ClipEnvelopeEditor
{
    private const double GrabPx = 7, DragPx = 3, FineRate = 0.25;

    private enum Grab { None, Points, Bend, Line, Erase, Frame, Handle, Amount, Anchor, Time, Range }

    private readonly Control _owner;
    private readonly Func<EnvelopeFrame> _frame;
    private EnvelopeItem[] _items = [];               // in time order
    private EnvelopeItem[] _before = [], _base = [];  // before the press, and what a drag starts from
    private EnvelopeRange? _range, _rangeBefore;      // the selected time, instead of single points
    private Grab _grab;
    private int _held = -1, _hover = -1;   // a point, or the left point of the bent segment
    private int _gesture;                  // counts gestures, so a late event knows its own
    private LiveEnvelopeEdit? _live;
    private IPointer? _pointer;
    private Point _from, _at;              // the press, and the last pointer position
    private Vector _travel;                // how far a drag of points went, slow steps counted slow
    private bool _moved, _toggles, _picksOne;
    private EnvelopeHandle _handle, _hot;  // held, and under the pointer
    private EnvelopeChange _change;        // what a handle or the panel makes of the selection
    private double _anchorFrom;
    private Rect _area;                    // where it was last drawn
    private string _says = "";             // the read-out, and where it goes
    private Point _saysAt;
    private string? _note;                 // what the last command did, until the next one
    private (double Beat, double Value) _lineFrom;

    public ClipEnvelopeEditor(Control owner, Func<EnvelopeFrame> frame, Func<EditTool?> activeTool)
    {
        (_owner, _frame) = (owner, frame);
        _cursorHover = new EnvelopeHover(this, activeTool);
        owner.WatchCursor(_cursorHover.Refresh);
        owner.KeyDown += (_, e) => { if (HasFocus) EnvelopeKeys.KeyDown(this, e); };
    }

    /// <summary>The clip's envelopes, and which one is shown.</summary>
    public ClipEnvelopes? Source { get; set; }
    public EnvelopeKind Kind => Source!.Kind;
    /// <summary>Puts a time on the grid.</summary>
    public Func<double, double> Snap { get; init; } = beat => beat;
    /// <summary>The grid's step in beats: how far an arrow key moves.</summary>
    public Func<double> GridStep { get; init; } = () => 0.25;
    /// <summary>The ruler above the envelope.</summary>
    public Func<EnvelopeRuler> Ruler { get; init; } = () => new(0, 1, 0, Meter.BeatsPerBar);
    /// <summary>A clip beat as the ruler writes it.</summary>
    public string Position(double beat) => Ruler().Write(beat, NotaNum.Culture);
    /// <summary>Where the playhead is in the clip, or null outside it.</summary>
    public Func<double?> Playhead { get; init; } = () => null;
    /// <summary>The clip's envelope was changed here.</summary>
    public Action? Changed { get; set; }
    /// <summary>What the status line says may have changed.</summary>
    public Action? SelectionChanged { get; set; }

    /// <summary>What the panel's transformations keep in place.</summary>
    public EnvelopeTransformOptions Options { get; set; } = new();

    /// <summary>The points on screen changed, by a drag too.</summary>
    public Action? Shown { get; set; }

    /// <summary>What a section of the panel would put in, drawn over the envelope and not heard.</summary>
    public Func<EnvelopeItem[]>? Preview { get; private set; }
    /// <summary>Opens a section of the panel.</summary>
    public Action<string>? OpenSection { get; set; }
    /// <summary>Resets everything the envelope picker offers.</summary>
    public Action? ResetAll { get; set; }

    public bool IsEmpty => _items.Length == 0;
    public bool IsDragging => _grab != Grab.None;
    public EnvelopeRange? Range => _range;
    public EnvelopeItem[] Items => _items;
    /// <summary>The points of one of the clip's envelopes, the edited one as it is on screen.</summary>
    public AutomationPoint[] PointsOf(EnvelopeKind kind) => ReferenceEquals(kind, Kind) ? _items.Points() : Source!.PointsOf(kind);
    public EnvelopeBounds Bounds => _frame().Bounds;
    public bool HasRange => _range is not null;
    public bool HasSelection => HasRange || _items.Any(i => i.Selected);
    public bool CanTransform => HasRange || SelectedCount > 1;
    /// <summary>What an edit of the selection would act on.</summary>
    public EnvelopeSpan? Selection => Cut().Span();
    public int SelectedCount => _items.Count(i => i.Selected);
    public bool HasFocus => _owner.IsFocused && IsOnScreen;
    public bool IsOnScreen => Source is not null && _owner is { Focusable: true, IsEffectivelyVisible: true } && TopLevel.GetTopLevel(_owner) is { PlatformImpl: not null };

    /// <summary>What the last command did, else the selected time, or how many points are selected
    /// and how long they last, or null.</summary>
    public string? Summary => _note is not null ? _note : _range is { } r ? Loc.F("clip_envelope.range", Position(r.Start), Position(r.End))
        : _items.Span() is not { } s ? null
        : s.Count == 1 ? Loc.Plural("clip_envelope.selected", 1)
        : Loc.Plural("clip_envelope.selected", s.Count) + " · " + ClipEditorKit.Duration(s.Last - s.First);

    /// <summary>Shows an envelope read from the clip. A drag in progress keeps its own points;
    /// selected points that are still there stay selected, and so does a selected time.</summary>
    public void Load(IEnumerable<AutomationPoint> points)
    {
        if (IsDragging) return;
        _hover = -1;
        if (_range is { } r) _range = EnvelopeRange.Between(r.Start, r.End, _frame().Bounds);   // the clip may be shorter now
        var items = _items.Carry(points);
        if (!items.Points().SequenceEqual(_items.Points())) _note = null;
        Show(_range?.Pick(items) ?? items.Select(_frame().Bounds, i => i.Selected));
    }

    /// <summary>Reads the envelope from the clip again.</summary>
    public void Reload()
    {
        if (Source?.Read() is { } now) Load(now.Points);
    }

    /// <summary>Shows another envelope of the clip.</summary>
    public void Pick(int kind)
    {
        Cancel();
        ClearSelection();
        Source!.Current = kind;
        Reload();
    }

    // ---- pointer ----

    /// <summary>A press with a tool. A right-click removes or straightens what is not selected, and
    /// opens the menu elsewhere.</summary>
    public void Press(PointerPressedEventArgs e, EditTool tool)
    {
        TakeKeys();
        DropPreview();
        if (IsDragging || Source is null) return;   // a second button during a drag
        var (f, p) = (_frame(), e.GetPosition(_owner));
        (_from, _at, _travel) = (p, p, default);
        (_moved, _toggles, _picksOne, _note) = (false, false, false, null);
        Reload();
        (_before, _rangeBefore) = (_items, _range);
        if (tool is EditTool.Draw or EditTool.Line or EditTool.Erase) _range = null;
        if (e.GetCurrentPoint(_owner).Properties.IsRightButtonPressed) RightPress(p, f);
        else if (tool == EditTool.Line) PressLine(e, f);
        else if (tool == EditTool.Erase) { if (Hold(e, Grab.Erase, -1)) Erase(p, p, f); }
        else if (MovesRange(p, f, e.KeyModifiers))
        {
            if (Hold(e, Grab.Range, HitPoint(p, f))) _base = Cut();
        }
        else if (HitPoint(p, f) is var point and >= 0) PressPoint(e, point, removes: tool != EditTool.Draw && e.ClickCount == 2);
        else if (tool != EditTool.Draw && HitHandle(p, f) is var handle and not EnvelopeHandle.None)
        {
            if (Hold(e, Grab.Handle, -1)) _handle = handle;
        }
        else if (tool != EditTool.Draw && OnAnchor(p, f))
        {
            _anchorFrom = Options.Set;
            Hold(e, Grab.Anchor, -1);
        }
        else PressLineOrSpace(e, tool, f);
    }

    // Off the points: bend a segment, add a point, or start selecting.
    private void PressLineOrSpace(PointerPressedEventArgs e, EditTool tool, EnvelopeFrame f)
    {
        if (Mode(e.KeyModifiers) == Pressed.Plain && HitSegment(_from, f) is var segment and >= 0)
        {
            if (tool != EditTool.Draw && e.ClickCount == 2) Straighten(segment);
            else if (Hold(e, Grab.Bend, segment)) _owner.Cursor = _owner.EditCursor(EditIcon.Curve);
        }
        else if (tool == EditTool.Draw) DrawPoint(e, f);
        else if (Mode(e.KeyModifiers) == Pressed.Adds) Hold(e, Grab.Time, -1);
        else
        {
            _toggles = Mode(e.KeyModifiers) == Pressed.Toggles;
            Hold(e, Grab.Frame, -1);
        }
    }

    private enum Pressed { Plain, Adds, Toggles }

    private static bool Fine(KeyModifiers keys) => (keys & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
    private static Pressed Mode(KeyModifiers keys) => Fine(keys) ? Pressed.Toggles : (keys & KeyModifiers.Shift) != 0 ? Pressed.Adds : Pressed.Plain;

    private void RightPress(Point p, EnvelopeFrame f)
    {
        int point = HitPoint(p, f);
        if (InRange(p, f)) ShowMenu(p, f);
        else if (point >= 0 && !(_items[point].Selected && SelectedCount > 1)) Apply(_items.Where((_, i) => i != point).ToArray());
        else if (point < 0 && HitSegment(p, f) is var segment and >= 0 && !(_items[segment].Selected && _items[segment + 1].Selected)) Straighten(segment);
        else ShowMenu(p, f);
    }

    private void ShowMenu(Point p, EnvelopeFrame f)
        => EnvelopeMenus.Commands(this, Math.Clamp(Snap(f.Beat(p.X)), 0, f.ClipBeats)).ShowAt(_owner, showAtPointer: true);

    private void PressPoint(PointerPressedEventArgs e, int point, bool removes)
    {
        var mode = Mode(e.KeyModifiers);
        _range = null;
        if (mode == Pressed.Toggles) Select((i, on) => i == point ? !on : on);
        else if (mode == Pressed.Plain && removes) Apply(_items.Where((_, i) => i != point).ToArray());
        else
        {
            if (!_items[point].Selected) Select((i, on) => i == point || (on && mode == Pressed.Adds));
            else _picksOne = mode == Pressed.Plain;   // a click, unless it becomes a drag
            Hold(e, Grab.Points, point);
        }
    }

    // Draw: the press adds a point, and the drag moves it.
    private void DrawPoint(PointerPressedEventArgs e, EnvelopeFrame f)
    {
        if (!Hold(e, Grab.Points, -1)) return;
        var added = NewPoint(_from, f, e.KeyModifiers);
        var items = _items.Select(i => i with { Selected = false }).Append(new(added, true)).OrderBy(i => i.Point.Beat).ToArray();
        (_base, _moved) = (items, true);
        Say(added, false, f);
        _held = Array.FindIndex(items, i => i.Selected);
        Play(items);
    }

    // The Line tool: a ramp from the press to the pointer replaces what lies between.
    private void PressLine(PointerPressedEventArgs e, EnvelopeFrame f)
    {
        bool atStart = Math.Abs(_from.X - f.X(0)) <= GrabPx * 2, atEnd = Math.Abs(_from.X - f.X(f.ClipBeats)) <= GrabPx * 2;
        double beat = atStart ? 0 : atEnd ? f.ClipBeats : Grid(f.Beat(_from.X), e.KeyModifiers);
        _lineFrom = (beat, (atStart || atEnd) && Kind.FadeEdges ? f.Min : f.Value(_from.Y));
        if (Hold(e, Grab.Line, -1)) Moved(e);
    }

    /// <summary>Follows the pointer with whatever is held. False when nothing is.</summary>
    public bool Moved(PointerEventArgs e)
    {
        if (!IsDragging) return false;
        var (f, p, from) = (_frame(), e.GetPosition(_owner), _at);
        _at = p;
        switch (_grab)
        {
            case Grab.Points: DragPoints(f, p - from, e.KeyModifiers); break;
            case Grab.Range: DragRange(f, p - from, e.KeyModifiers); break;
            case Grab.Time: if (_moved |= Apart(p, _from)) PickTime(f, p, e.KeyModifiers); break;
            case Grab.Bend: BendSegment(f, p); break;
            case Grab.Line: LineTo(f, p, e.KeyModifiers); break;
            case Grab.Erase: Erase(from, p, f); break;
            case Grab.Handle: DragHandle(f, p - from, e.KeyModifiers); break;
            case Grab.Anchor:
                Options.Set = Math.Clamp(Grid(f.Beat(p.X), e.KeyModifiers), 0, f.ClipBeats);
                Repaint();
                break;
            case Grab.Frame: if (_moved |= Apart(p, _from)) FrameTo(f, new Rect(_from, p).Normalize()); break;
        }
        return true;
    }

    /// <summary>Ends the gesture as one undo step, or none when it changed nothing. False when
    /// nothing was held.</summary>
    public bool Released(PointerReleasedEventArgs e)
    {
        if (!IsDragging || _grab == Grab.Amount) return false;
        if (e.GetCurrentPoint(_owner).Properties.IsLeftButtonPressed) return true;   // the other button came up
        var (grab, live, held) = (_grab, _live, _held);
        LetGo();
        e.Pointer.Capture(null);
        if (grab == Grab.Frame) { if (!_moved) ClickEmpty(e.KeyModifiers); }
        else if (grab == Grab.Range && !_moved) Select((i, _) => i == held);   // a click drops the range
        else if (grab == Grab.Points && !_moved) { if (_picksOne) Select((i, _) => i == held); }
        else if (live is not null) Finish(live);
        Repaint();
        SelectionChanged?.Invoke();
        return true;
    }

    private void Finish(LiveEnvelopeEdit live)
    {
        bool changed = !_items.Points().SequenceEqual(live.Before);
        live.Commit(_items.Points());
        Reload();
        if (changed) Changed?.Invoke();
    }

    // A click on empty space clears the selection, or adds a point when there is none.
    private void ClickEmpty(KeyModifiers keys)
    {
        if (Mode(keys) != Pressed.Plain || _toggles || ClearSelection()) return;
        Apply(_items.Append(new(NewPoint(_from, _frame(), keys))).OrderBy(i => i.Point.Beat).ToArray());
    }

    /// <summary>Drops the gesture: picture, sound and selection go back to before the press.</summary>
    public bool Cancel()
    {
        if (!IsDragging) return false;
        var (live, pointer, before) = (_live, _pointer, _before);
        if (_grab == Grab.Anchor) Options.Set = _anchorFrom;
        LetGo();
        live?.Cancel();
        (_items, _range) = (before, _rangeBefore);
        pointer?.Capture(null);
        Reload();
        SelectionChanged?.Invoke();
        return true;
    }

    /// <summary>The pointer was taken away. On macOS this can come before the button-up, so the
    /// release gets its turn first.</summary>
    public void CaptureLost()
    {
        if (!IsDragging) return;
        int gesture = _gesture;
        Dispatcher.UIThread.Post(() => { if (_gesture == gesture) Cancel(); });
    }

    private readonly EnvelopeHover _cursorHover;
    public void Hover(Point? p, KeyModifiers mods = default) => _cursorHover.Update(p, mods);

    private sealed class EnvelopeHover(ClipEnvelopeEditor editor, Func<EditTool?> activeTool)
    {
        private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);
        private static readonly Cursor Horizontal = new(StandardCursorType.SizeWestEast);
        private static readonly Cursor Vertical = new(StandardCursorType.SizeNorthSouth);

        internal void Refresh(Point p, KeyModifiers mods)
        {
            if (!editor.IsDragging && editor.Source != null && activeTool() != null) Update(p, mods);
        }

        internal void Update(Point? p, KeyModifiers mods)
        {
            var f = editor._frame();
            int hover = p is { } at ? editor.HitPoint(at, f) : -1;
            var hot = p is { } over && hover < 0 ? editor.HitHandle(over, f) : EnvelopeHandle.None;
            bool changed = hover != editor._hover || hot != editor._hot;
            (editor._hover, editor._hot) = (hover, hot);
            if (!editor.IsDragging && editor.Source != null && activeTool() is { } tool)
                editor._owner.Cursor = p is { } pos ? CursorAt(pos, f, tool, mods) : null;
            if (changed) editor._owner.InvalidateVisual();
        }

        private Cursor CursorAt(Point p, EnvelopeFrame f, EditTool tool, KeyModifiers mods)
        {
            var view = editor._owner;
            if (tool == EditTool.Line) return view.EditCursor(EditIcon.Line);
            if (tool == EditTool.Erase) return editor._hover >= 0 ? view.EditCursor(EditIcon.Eraser) : Cursor.Default;
            if (tool == EditTool.Split) return Cursor.Default;
            if (tool != EditTool.Draw && editor.MovesRange(p, f, mods)) return Vertical;   // first, as in a press: a point inside goes with its range
            if (editor._hover >= 0) return MoveCursor;
            if (tool != EditTool.Draw)
            {
                if (editor._hot is EnvelopeHandle.Left or EnvelopeHandle.Right) return Horizontal;
                if (editor._hot != EnvelopeHandle.None) return Vertical;
                if (editor.OnAnchor(p, f)) return MoveCursor;
            }
            if (Mode(mods) == Pressed.Plain && editor.HitSegment(p, f) >= 0) return view.EditCursor(EditIcon.Curve);
            return tool == EditTool.Draw ? view.EditCursor(EditIcon.Pencil) : Cursor.Default;
        }
    }

    /// <summary>A press here would take a point, a handle or a segment.</summary>
    public bool IsOver(Point p) => HitPoint(p, _frame()) >= 0 || HitHandle(p, _frame()) != EnvelopeHandle.None || OnAnchor(p, _frame()) || InRange(p, _frame()) || HitSegment(p, _frame()) >= 0;

    // ---- selection and commands ----

    public void SelectAll() => Command(() => Select((_, _) => true));
    public void InvertSelection() => Command(() => Select((_, on) => !on));
    public void DeleteSelected() => Command(() => Apply(_range?.Without(_items, Kind.Default, _frame().Bounds) ?? _items.Where(i => !i.Selected).ToArray()));

    /// <summary>Puts the selected time at what plays without points.</summary>
    public void ResetRange() => Command(() => { if (_range is { } r) Apply(r.Level(_items, Kind.Default, _frame().Bounds)); });

    /// <summary>False when nothing was selected.</summary>
    public bool ClearSelection()
    {
        if (IsDragging || !HasSelection) return false;
        _note = null;
        Select((_, _) => false);
        return true;
    }

    /// <summary>Moves the selected points by grid steps, and by 2 % of the value range. A selected
    /// time keeps its place.</summary>
    public void Nudge(double steps, double levels) => Change(items =>
    {
        var f = _frame();
        return items.Move(HasRange ? 0 : steps * GridStep(), levels * 0.02 * (f.Max - f.Min), f.Bounds).Items;
    });

    /// <summary>Mirrors the selected points in time.</summary>
    public void ReverseTime() => Change(items => items.ReverseTime());

    /// <summary>Mirrors the selected values, on Pan around the centre.</summary>
    public void FlipValues() => Change(items => items.FlipValues(aroundZero: Kind.Min < 0));

    /// <summary>Starts setting an amount from the panel. False when there is nothing to transform.</summary>
    /// <param name="alone">One point is enough.</param>
    public bool BeginAmount(bool alone = false)
    {
        if (IsDragging) return false;
        DropPreview();
        Reload();
        if (!(alone ? HasSelection : CanTransform) || Source?.Hold() is not { } live) return false;
        (_live, _grab, _before, _base, _moved) = (live, Grab.Amount, _items, Cut(), false);
        (_rangeBefore, _note) = (_range, null);
        _gesture++;
        return true;
    }

    /// <summary>Transforms the selection as it was at the start by this amount.</summary>
    public void SetAmount(EnvelopeAmount what, double amount)
        => SetAmount(items => EnvelopeHandles.Set(what, amount, items, Options, InDecibels, Bounds));

    public void SetAmount(Func<EnvelopeItem[], EnvelopeChange> change)
    {
        if (_grab != Grab.Amount) return;
        var f = _frame();
        _moved = true;
        Follow(change(_base));
        // Nothing may be selected any more: the envelope was changed elsewhere, which ended the drag.
        _saysAt = EnvelopeHandles.Frame(f, _items, _area)?.TopRight ?? (_items.Span() is { } s ? f.At(new(s.First, (float)s.Low)) : default);
    }

    /// <summary>Ends it as one undo step.</summary>
    public void EndAmount()
    {
        if (_grab != Grab.Amount || _live is not { } live) return;
        LetGo();
        Finish(live);
        Repaint();
        SelectionChanged?.Invoke();
    }

    public void Repaint() => _owner.InvalidateVisual();

    /// <summary>Gives the envelope the keyboard.</summary>
    public void TakeKeys()
    {
        EnvelopeKeys.Took(this);
        _owner.Focus();
    }

    /// <summary>Draws an edit before it is made. The next edit, press or Esc drops it.</summary>
    public void ShowPreview(Func<EnvelopeItem[]> result)
    {
        if (IsDragging) return;
        Preview = result;
        Repaint();
    }

    /// <summary>False when there was none.</summary>
    public bool DropPreview()
    {
        if (Preview is null) return false;
        Preview = null;
        Repaint();
        return true;
    }

    /// <summary>Takes every point of these envelopes, as one undo step.</summary>
    public void Reset(IEnumerable<EnvelopeKind> kinds) => Command(() =>
    {
        if (Source?.Reset(kinds) != true) return;
        Reload();
        Changed?.Invoke();
    });

    // A command acts on the clip as it is now, and does nothing while something is dragged.
    public void Command(Action run)
    {
        if (IsDragging) return;
        DropPreview();
        _note = null;
        Reload();
        run();
    }

    /// <summary>The same for the selection; a selected time is cut at its edges only when something changes.</summary>
    public void Change(Func<EnvelopeItem[], EnvelopeItem[]> edit) => Command(() =>
    {
        var cut = Cut();
        var items = edit(cut);
        if (!items.SequenceEqual(cut)) Apply(items);
    });

    /// <summary>Writes an envelope made elsewhere, with what it selects.</summary>
    public void Put(EnvelopeItem[] items, EnvelopeRange? range)
    {
        _range = range;
        if (items.Points().SequenceEqual(_items.Points())) Show(items);
        else Apply(items);
    }

    /// <summary>Tells the status line what a command did.</summary>
    public void Note(string says)
    {
        _note = says;
        SelectionChanged?.Invoke();
    }

    /// <summary>The points as an edit of the selection starts from them: a selected time is cut at its edges.</summary>
    public EnvelopeItem[] Cut() => _range?.Cut(_items, Kind.Default, _frame().Bounds) ?? _items;

    private void Select(Func<int, bool, bool> test)
    {
        _range = null;
        var bounds = _frame().Bounds;
        Show(_items.Select((item, i) => item with { Selected = bounds.Shows(item.Point) && test(i, item.Selected) }).ToArray());
    }

    // ---- editing ----

    private bool Hold(PointerPressedEventArgs e, Grab grab, int index)
    {
        LiveEnvelopeEdit? live = null;
        if (grab is not (Grab.Frame or Grab.Anchor or Grab.Time) && (live = Source?.Hold()) is null) return false;
        (_live, _grab, _held, _pointer, _base) = (live, grab, index, e.Pointer, _items);
        _gesture++;
        e.Pointer.Capture(_owner);
        _owner.InvalidateVisual();
        return true;
    }

    private void LetGo()
    {
        (_live, _grab, _held, _pointer) = (null, Grab.None, -1, null);
        _gesture++;
    }

    private void Show(EnvelopeItem[] items)
    {
        _items = items;
        _owner.InvalidateVisual();
        Shown?.Invoke();
        SelectionChanged?.Invoke();
    }

    // One change with no drag.
    private void Apply(EnvelopeItem[] items)
    {
        if (items.Points().SequenceEqual(_items.Points()) || Source?.Hold() is not { } live) return;
        live.Commit(items.Points());
        _hover = -1;
        Show(items);
        Reload();
        Changed?.Invoke();
    }

    private void Play(EnvelopeItem[] items)
    {
        if (HasRange && items.SequenceEqual(_base)) items = _before;   // back where it was: no cut either
        Show(items);
        if (_live is not { } live || live.Update(items.Points())) return;
        // The clip or its envelope changed elsewhere: it wins, and the editor reads it again.
        var pointer = _pointer;
        LetGo();
        pointer?.Capture(null);
        Reload();
    }

    private double Grid(double beat, KeyModifiers keys) => (keys & KeyModifiers.Alt) != 0 ? beat : Snap(beat);

    private AutomationPoint NewPoint(Point p, EnvelopeFrame f, KeyModifiers keys)
        => new(Math.Clamp(Grid(f.Beat(p.X), keys), 0, f.ClipBeats), (float)f.Value(p.Y));

    private static bool Apart(Point a, Point b) => Math.Abs(a.X - b.X) > DragPx || Math.Abs(a.Y - b.Y) > DragPx;

    // The selected points go with the pointer; the held one lands on the grid, the rest keep
    // their distance. Shift holds one direction, Ctrl or ⌘ slows down and leaves the grid.
    private void DragPoints(EnvelopeFrame f, Vector step, KeyModifiers keys)
    {
        bool fine = Fine(keys);
        _travel += fine ? step * FineRate : step;
        if (!(_moved |= Apart(_at, _from))) return;
        var way = _travel;
        if ((keys & KeyModifiers.Shift) != 0) way = Math.Abs(way.X) >= Math.Abs(way.Y) ? way.WithY(0) : way.WithX(0);
        var (beats, value) = f.Travel(way);
        var held = _base[_held].Point;
        if (!fine && (keys & KeyModifiers.Alt) == 0) beats = Math.Abs(way.X) <= DragPx ? 0 : Snap(held.Beat + beats) - held.Beat;
        var (items, atLimit) = _base.Move(beats, value, f.Bounds);
        var (was, now) = (_base.Span()!.Value, items.Span()!.Value);
        Say(new(held.Beat + now.First - was.First, (float)(held.Value + now.Low - was.Low)), atLimit, f);
        Play(items);
    }

    // Up and down only: the line outside the range stays.
    private void DragRange(EnvelopeFrame f, Vector step, KeyModifiers keys)
    {
        _travel += Fine(keys) ? step * FineRate : step;
        if (!(_moved |= Apart(_at, _from))) return;
        var (items, atLimit) = _base.Move(0, f.Travel(_travel).Value, f.Bounds);
        double by = items.Span()!.Value.Low - _base.Span()!.Value.Low;
        (_says, _saysAt) = (Limited(EnvelopeHandles.Signed(by / (f.Max - f.Min)), atLimit), _at);
        Play(items);
    }

    private void PickTime(EnvelopeFrame f, Point p, KeyModifiers keys)
    {
        _range = EnvelopeRange.Between(Grid(f.Beat(_from.X), keys), Grid(f.Beat(p.X), keys), f.Bounds);
        Show(_range?.Pick(_base) ?? _base.Select(f.Bounds, _ => false));
    }

    private bool InDecibels => Kind.InDecibels && Options.Decibels;

    // A side lands on the grid; Ctrl or ⌘ slows down and leaves it, Alt leaves it.
    private void DragHandle(EnvelopeFrame f, Vector step, KeyModifiers keys)
    {
        bool fine = Fine(keys);
        _travel += fine ? step * FineRate : step;
        if (!(_moved |= Apart(_at, _from))) return;
        var (beats, value) = f.Travel(_travel);
        bool free = fine || Math.Abs(_travel.X) <= DragPx;
        Follow(EnvelopeHandles.Drag(_handle, _base, beats, value, beat => free ? beat : Grid(beat, keys), InDecibels, f.Bounds));
        _saysAt = _at;
    }

    private void Follow(EnvelopeChange change)
    {
        (_change, _says) = (change, Limited(change.Says, change.Move.AtLimit));
        Play(change.Move.Items);
    }

    private void Say(AutomationPoint held, bool atLimit, EnvelopeFrame f)
        => (_says, _saysAt) = (Limited(Position(held.Beat) + " · " + Kind.Text(held.Value), atLimit), f.At(held));

    private static string Limited(string says, bool atLimit) => atLimit ? says + " · " + Loc.T("clip_envelope.at_the_limit") : says;

    private void FrameTo(EnvelopeFrame f, Rect area)
    {
        _range = null;
        Show(_base.Select(f.Bounds, i => area.Inflate(0.5).Contains(f.At(i.Point)) ? !_toggles || !i.Selected : _toggles && i.Selected));
    }

    private void BendSegment(EnvelopeFrame f, Point p)
    {
        if (_held + 1 >= _items.Length) return;
        float curve = SegmentBend.Bend(_items[_held].Point.Value, _items[_held + 1].Point.Value, f.Value(p.Y));
        // A segment of the selection takes the others along.
        bool all = _items.Segments().Any(s => s.From == _held);
        Play(all ? _items.Bend(_ => curve) : WithCurve(_held, curve));
    }

    private void Straighten(int segment) => Apply(WithCurve(segment, 0));

    private EnvelopeItem[] WithCurve(int segment, float curve)
        => _items.Select((item, i) => i == segment ? item with { Point = item.Point with { Curve = curve } } : item).ToArray();

    private void LineTo(EnvelopeFrame f, Point p, KeyModifiers keys)
    {
        var tool = ClipToolPrefs.Line;
        var ramp = LineStroke.Ramp(_lineFrom, (Math.Clamp(Grid(f.Beat(p.X), keys), 0, f.ClipBeats), f.Value(p.Y)), tool.Shape, tool.Step.Beats(4));
        Play(_base.Carry(EnvelopeLine.Replace(_live!.Before, ramp, f.Min, f.Max)));
    }

    // Erase takes the points a stroke passes over; the release writes them as one step.
    private void Erase(Point from, Point to, EnvelopeFrame f)
    {
        _hover = -1;
        Show(_items.Where(i => EnvelopeFrame.SegmentDistance(f.At(i.Point), from, to) > GrabPx).ToArray());
    }

    // ---- hit testing ----

    private int HitPoint(Point p, EnvelopeFrame f) => f.Nearest(_items, p, GrabPx);

    // A selected time has edges instead of a frame.
    private Rect? Framed(EnvelopeFrame f) => HasRange ? null : EnvelopeHandles.Frame(f, _items, _area);
    private EnvelopeHandle HitHandle(Point p, EnvelopeFrame f) => EnvelopeHandles.Hit(p, Framed(f), _area);
    private bool MovesRange(Point p, EnvelopeFrame f, KeyModifiers keys) => Mode(keys) == Pressed.Plain && InRange(p, f) && !OnAnchor(p, f);
    private bool InRange(Point p, EnvelopeFrame f) => _range is { } r && p.X >= f.X(r.Start) && p.X <= f.X(r.End);

    // The anchor set by hand can be dragged by its line.
    private bool AnchorIsSet => Options.Time == TimeAnchor.Set && CanTransform;
    private bool OnAnchor(Point p, EnvelopeFrame f) => AnchorIsSet && Math.Abs(p.X - f.X(Options.Set)) <= DragPx + 1;

    private int HitSegment(Point p, EnvelopeFrame f)
        => SegmentBend.Hit(_items.Select(i => new BendPoint(i.Point.Beat, i.Point.Value, i.Point.Curve)).ToList(), p.X, p.Y, f.X, f.Beat, f.Y);

    // ---- drawing ----

    /// <summary>Only the line: the envelope while another part of the clip is edited.</summary>
    public void DrawLine(DrawingContext ctx, IPen pen, double left, double right)
        => ClipEnvelopeDrawing.Line(ctx, _frame(), _items, pen, left, right);

    /// <summary>The envelope being edited, its line running from <paramref name="left"/> to
    /// <paramref name="right"/>.</summary>
    public void Draw(DrawingContext ctx, IPen pen, Rect area, double left, double right)
    {
        _area = area;
        if (Source is null) return;
        EnvelopeKeys.Drew(this);
        var f = _frame();
        bool transforms = _grab is Grab.Handle or Grab.Amount && _moved, drags = transforms || (_grab is Grab.Points or Grab.Range && _moved);
        if (_range is { } range) ClipEnvelopeDrawing.Range(ctx, f, range, area);
        if (Preview is { } preview) { ClipEnvelopeDrawing.Preview(ctx, f, _items, Kind, preview(), pen, left, right); return; }
        if (IsEmpty) ClipEnvelopeDrawing.Empty(ctx, f, Kind, area);
        if (drags) ClipEnvelopeDrawing.Ghost(ctx, f, _base);
        ClipEnvelopeDrawing.Line(ctx, f, _items, pen, left, right);
        if (transforms) EnvelopeHandles.Anchor(ctx, f, _change.AnchorBeat, _change.AnchorValue, area);
        else if (AnchorIsSet) EnvelopeHandles.Anchor(ctx, f, Options.Set, null, area);
        if (_grab != Grab.Frame && Framed(f) is { } r)
            EnvelopeHandles.Draw(ctx, r, area, _grab == Grab.Handle ? _handle : _hot, handles: _grab != Grab.Points);
        ClipEnvelopeDrawing.Points(ctx, f, _items, _hover);
        if (_grab == Grab.Frame && _moved) ClipEnvelopeDrawing.Marquee(ctx, new Rect(_from, _at).Normalize());
        if (drags) ClipEnvelopeDrawing.Readout(ctx, _says, _saysAt, area);
    }
}
