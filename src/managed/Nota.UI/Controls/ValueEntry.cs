// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Typing an exact value into any parameter control (HANDOFF §4: "all numerics editable by
// drag (vertical) and double-click-type"; specs/035-typed-value-entry). One gesture scheme
// for every knob, fader, slider, graph handle and matrix cell:
//
//   double-click   on the control restores the default (or clears a route)
//   ⌥/Alt-click    (and a double-click on the read-out) turns the read-out itself editable
//                  (a field marked AltResets keeps ⌥-click on the control as a reset) —
//                  a borderless text box in its place (an adorner, so it works whatever panel
//                  the read-out sits in) with a 1px accent line under it and the whole
//                  read-out selected, unit included (#661); Enter or a click away commits,
//                  Escape cancels, Tab / Shift+Tab commit and move to the next / previous
//                  value on the same card (the nearest Scope), wrapping
//   right-click    a parameter menu — Type value…, Reset to default / Clear — unless the
//                  control has its own menu, which then adds MenuItems itself
//
// The pointer handlers run in the tunnel phase, so the control's own press handling (a drag)
// never sees these clicks. A control hands over a ValueField (one value) or is an
// IValueEntryHost (several handles, asked for the fields under the pointer; null lets the
// event through). The typed text is read by ValueText against the field's own read-out,
// and a commit is one Begin / Set / End — one undo step and one automation gesture, like a
// drag. Return outside the box keeps its transport meaning (Stop), so a control does not
// open entry on Enter.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Nota.UI;

/// <summary>A control that writes its own value inside itself (the value bar): a double-click on
/// that text types, like a double-click on a separate read-out; elsewhere it still resets.</summary>
internal interface IInlineReadout
{
    bool ReadoutAt(Point p);
}

internal static class ValueEntry
{
    // ---- attaching -----------------------------------------------------------------------

    // What Tab needs to find a control's values again: the fields and where each one's box goes.
    private sealed class Entry(Control owner, Func<IReadOnlyList<ValueField>> fields, Func<ValueField, Anchor> anchor)
    {
        public readonly WeakReference<Control> Owner = new(owner);
        public readonly Func<IReadOnlyList<ValueField>> Fields = fields;
        public readonly Func<ValueField, Anchor> AnchorOf = anchor;
        public Action<TextBlock?>? MoveReadout { get; init; }
    }

    /// <summary>Where a box sits: a rectangle in <c>Visual</c>'s coordinates; <c>Font</c> is the read-out
    /// it replaces (its font and alignment), null over a control without one.</summary>
    private readonly record struct Anchor(Visual Visual, Rect Rect, TextBlock? Font);

    private static readonly ConditionalWeakTable<Control, Entry> Entries = new();

    /// <summary>Whether a control takes typed values already.</summary>
    public static bool IsAttached(Control control) => Entries.TryGetValue(control, out _);

    /// <summary>Marks a Tab-chain root: a device card, a mixer strip, an editor panel.</summary>
    public static readonly AttachedProperty<bool> ScopeProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Scope", typeof(ValueEntry));
    public static bool GetScope(Control c) => c.GetValue(ScopeProperty);
    public static void SetScope(Control c, bool v) => c.SetValue(ScopeProperty, v);

    /// <summary>A text typed as it stands, over the read-out that shows it.</summary>
    public static void AttachPlainReadout(TextBlock readout, Action<string> commit)
    {
        var field = new ValueField("", () => 0, _ => readout.Text ?? "", _ => {}) { CommitPlainText = commit };
        Attach(readout, field, readout, menu: false);
    }

    /// <summary>Make <paramref name="control"/> typeable (and its <paramref name="readout"/>, where the
    /// box then sits). <paramref name="menu"/> false: the control shows its own right-click menu
    /// and adds its menu items to it.</summary>
    public static void Attach(Control control, ValueField field, TextBlock? readout = null, bool menu = true)
    {
        Anchor AnchorOf(ValueField _) => readout is { IsEffectivelyVisible: true }
            ? new Anchor(readout, new Rect(readout.Bounds.Size), readout)
            : new Anchor(control, new Rect(control.Bounds.Size), null);
        var fields = new[] { field };
        if (control is TextBlock tb) tb.Background ??= Brushes.Transparent;
        Entries.AddOrUpdate(control, new Entry(control, () => fields, AnchorOf) { MoveReadout = MoveReadout });
        void Press(object? s, PointerPressedEventArgs e)
        {
            bool onReadout = control is TextBlock || readout is not null && ReferenceEquals(s, readout)
                             || control is IInlineReadout ir && ir.ReadoutAt(e.GetPosition(control));
            if (Pressed(e, s as Visual ?? control, field, onReadout: onReadout)) Open(control, field, AnchorOf(field));
        }
        void Listen()
        {
            if (readout is null || ReferenceEquals(readout, control)) return;
            readout.Background ??= Brushes.Transparent;   // the whole column takes the click, not just the glyphs
            readout.AddHandler(InputElement.PointerPressedEvent, Press, RoutingStrategies.Tunnel);
            if (menu) readout.AddHandler(Control.ContextRequestedEvent, Context);
        }
        void MoveReadout(TextBlock? next)
        {
            if (readout is not null && !ReferenceEquals(readout, control))
            {
                readout.RemoveHandler(InputElement.PointerPressedEvent, Press);
                readout.RemoveHandler(Control.ContextRequestedEvent, Context);
            }
            readout = next;
            Listen();
        }
        control.AddHandler(InputElement.PointerPressedEvent, Press, RoutingStrategies.Tunnel);
        Listen();
        if (!menu) return;
        void Context(object? s, ContextRequestedEventArgs e)
        {
            if (e.Handled) return;
            e.Handled = true;
            ShowMenu(control, field, () => Open(control, field, AnchorOf(field)));
        }
        control.AddHandler(Control.ContextRequestedEvent, Context);
        RightClickRaisesContext(control);
    }

    /// <summary>Give an attached control another read-out to type on, or none.</summary>
    public static void MoveReadout(Control control, TextBlock? readout)
    {
        if (Entries.TryGetValue(control, out var entry)) entry.MoveReadout?.Invoke(readout);
    }

    /// <summary>Avalonia raises ContextRequested from Control.OnPointerReleased, so a control that
    /// overrides it without calling base (a knob, an envelope or filter graph) never gets its
    /// right-click menu. Raise it here for such a control, only when nothing handled the release
    /// (a control that does call base has already shown the menu) and nothing handled the press
    /// (a cell around the control that opens its own menu on a right press keeps that menu alone).</summary>
    private static void RightClickRaisesContext(Control c)
    {
        static void Hook(TopLevel? top)
        {
            if (top is null || HookedTops.TryGetValue(top, out _)) return;
            HookedTops.Add(top, new object());
            // Bubble, handled events too: this runs after every handler on the route.
            top.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
            {
                if (e.GetCurrentPoint(top).Properties.IsRightButtonPressed) _rightPressHandled = e.Handled;
            }, RoutingStrategies.Bubble, handledEventsToo: true);
        }
        if (c.IsAttachedToVisualTree()) Hook(TopLevel.GetTopLevel(c));
        c.AttachedToVisualTree += (_, _) => Hook(TopLevel.GetTopLevel(c));
        c.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (e.Handled || _rightPressHandled || e.InitialPressMouseButton != MouseButton.Right || !ReferenceEquals(e.Source, c)) return;
            var args = new ContextRequestedEventArgs(e);
            c.RaiseEvent(args);
            e.Handled = args.Handled;
        });
    }

    private static readonly ConditionalWeakTable<TopLevel, object> HookedTops = new();
    private static bool _rightPressHandled;   // the last right press, as it left the window

    /// <summary>A knob and its value line: typed through its Format, or — without one — by reading
    /// <paramref name="readout"/> back after each probe. Nothing without either.</summary>
    public static void Attach(Knob knob, string name, TextBlock? readout = null, bool menu = true)
    {
        if ((knob.EntryField(name) ?? (readout is null ? null : knob.ProbingField(name, () => readout.Text ?? ""))) is { } f)
            Attach(knob, f, readout, menu);
    }

    /// <summary>A knob whose value line is refreshed elsewhere: <paramref name="text"/> formats the
    /// current value (read back after each probe when the knob has no Format).</summary>
    public static void Attach(Knob knob, string name, TextBlock readout, Func<string> text, bool menu = true)
        => Attach(knob, knob.EntryField(name) ?? knob.ProbingField(name, text), readout, menu);

    /// <summary>Make the handles of <paramref name="host"/> typeable.</summary>
    public static void AttachHost<T>(T host, bool menu = true) where T : Control, IValueEntryHost
        => AttachHost(host, host, menu);

    /// <summary>Make the handles of a graph typeable: <paramref name="handles"/>[k] are the fields of
    /// handle k (null or empty = that handle has none), in Tab order.</summary>
    public static void AttachHandles<T>(T view, params IReadOnlyList<ValueField>?[] handles) where T : Control, IValueHandles
        => AttachHost(view, new Handles(view, handles));

    /// <summary>A box anchor next to a handle at <paramref name="at"/>: a strip just above it (below
    /// it near the top of <paramref name="area"/>, the control's size), so the box never hides the
    /// handle it edits, kept inside the control sideways.</summary>
    public static Rect Near(Point at, Size area)
    {
        const double w = 48, h = 12;
        double x = Math.Clamp(at.X - w / 2, 0, Math.Max(0, area.Width - w));
        double y = at.Y - 10 - h >= 0 ? at.Y - 10 - h : at.Y + 10;
        return new Rect(x, y, w, h);
    }

    private sealed class Handles(IValueHandles view, IReadOnlyList<ValueField>?[] handles) : IValueEntryHost
    {
        public IReadOnlyList<ValueField>? FieldsAt(Point p)
            => view.HandleAt(p) is var k && k >= 0 && k < handles.Length && handles[k] is { Count: > 0 } fs ? fs : null;

        public Rect AnchorOf(ValueField field)
        {
            for (int k = 0; k < handles.Length; k++)
                if (handles[k] is { } fs && fs.Contains(field)) return view.HandleRect(k);
            return default;
        }

        public IReadOnlyList<ValueField> AllFields => handles.Where(h => h is not null).SelectMany(h => h!).ToArray();
    }

    /// <summary>A graph that is one handle all over (a drag anywhere moves it): ⌥-click anywhere
    /// types <paramref name="fields"/>, in order; the box sits at the top middle.</summary>
    public static void AttachAll(Control view, params ValueField[] fields)
        => AttachHost(view, new Whole(view, fields));

    private sealed class Whole(Control view, IReadOnlyList<ValueField> fields) : IValueEntryHost
    {
        public IReadOnlyList<ValueField>? FieldsAt(Point p) => fields;
        public Rect AnchorOf(ValueField field) => Near(new Point(view.Bounds.Width / 2, 0), view.Bounds.Size);
        public IReadOnlyList<ValueField> AllFields => fields;
    }

    private static void AttachHost(Control host, IValueEntryHost logic, bool menu = true)
    {
        Anchor AnchorOf(ValueField f) => new(host, logic.AnchorOf(f), null);
        Entries.AddOrUpdate(host, new Entry(host, () => logic.AllFields, AnchorOf));
        host.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (logic.FieldsAt(e.GetPosition(host)) is not { Count: > 0 } fs) return;
            if (Pressed(e, host, fs[0], fs)) Open(host, fs[0], AnchorOf(fs[0]));
        }, RoutingStrategies.Tunnel);
        if (!menu) return;
        host.AddHandler(Control.ContextRequestedEvent, (_, e) =>
        {
            if (e.Handled || !e.TryGetPosition(host, out var p) || logic.FieldsAt(p) is not { Count: > 0 } fs) return;
            e.Handled = true;
            ShowMenu(host, fs[0], () => Open(host, fs[0], AnchorOf(fs[0])), fs);
        });
        RightClickRaisesContext(host);
    }

    /// <summary>A slider row's read-out, typed by probing the row's own setter (<paramref name="setNorm"/>
    /// then <paramref name="text"/>). <paramref name="control"/> (its slider) takes the same gestures;
    /// <paramref name="reset"/> — by default the slider's own Reset — is what a double-click and the menu run.</summary>
    public static void Attach(TextBlock readout, Func<double> norm, Action<double> setNorm, Func<string> text,
        Action? begin = null, Action? end = null, Action? after = null, Action? reset = null, Control? control = null, string? name = null)
        => Attach(control ?? readout, Probing(name ?? UiText.Get("control.value_entry.value"), norm, setNorm, text, begin, end, after, reset ?? (control as SliderTrack)?.Reset), readout);

    /// <summary>A field typed by probing <paramref name="setNorm"/> + <paramref name="text"/>.</summary>
    public static ValueField Probing(string name, Func<double> norm, Action<double> setNorm, Func<string> text,
        Action? begin = null, Action? end = null, Action? after = null, Action? reset = null)
        => new(name, norm, n => { setNorm(n); return text(); }, setNorm, begin, end)
        { Probes = true, After = after, Reset = reset };

    // A left press: ⌥ opens the box; a double-click resets (every field of the handle) — or,
    // on the read-out, opens the box too.
    private static bool Pressed(PointerPressedEventArgs e, Visual at, ValueField field, IReadOnlyList<ValueField>? all = null,
        bool onReadout = false)
    {
        if (!e.GetCurrentPoint(at).Properties.IsLeftButtonPressed) return false;
        bool alt = (e.KeyModifiers & KeyModifiers.Alt) != 0;
        if (alt && field.AltResets && !onReadout) return false;   // the control's own ⌥-click reset runs
        if (alt || onReadout && (field.CommitPlainText is not null || e.ClickCount == 2))
        {
            e.Handled = true;
            return true;
        }
        if (e.ClickCount != 2) return false;
        var resets = (all ?? [field]).Where(f => f.CanReset && f.ResetOnDoubleClick).ToList();
        if (field.Clear is null && resets.Count == 0) return false;   // the control keeps its own double-click
        e.Handled = true;
        if (field.Clear is not null) Clear(field);
        else ResetAll(resets);
        return false;
    }

    // ---- reset / clear / commit ----------------------------------------------------------

    /// <summary>Groups several gestures into one undo step (the engine's undo group); set at start-up.</summary>
    public static (Action Begin, Action End)? UndoGroup { get; set; }

    // A handle's values back to their defaults as one undo step.
    private static void ResetAll(IReadOnlyList<ValueField> fs)
    {
        var todo = fs.Where(f => f.CanReset && !AtDefault(f)).ToList();
        if (todo.Count == 0) return;
        if (todo.Count == 1) { Reset(todo[0]); return; }
        UndoGroup?.Begin();
        try { foreach (var f in todo) Reset(f); }
        finally { UndoGroup?.End(); }
    }

    /// <summary>Back to the default as one gesture; nothing without a default or when already there.</summary>
    public static void Reset(ValueField f)
    {
        if (f.Reset is { } act) { f.Begin?.Invoke(); act(); f.End?.Invoke(); f.After?.Invoke(); return; }
        if (f.CurrentDefault is not { } d) return;
        d = Math.Clamp(d, 0, 1);
        if (Math.Abs(f.Get() - d) < 1e-9) return;
        f.Begin?.Invoke(); f.Set(d); f.End?.Invoke(); f.After?.Invoke();
    }

    private static void Clear(ValueField f) { f.Clear?.Invoke(); f.After?.Invoke(); }

    private static bool AtDefault(ValueField f) => f.Reset is null && f.CurrentDefault is { } d && Math.Abs(f.Get() - Math.Clamp(d, 0, 1)) < 1e-9;

    /// <summary>Apply typed text: the position whose read-out shows it, written as one gesture.
    /// Unreadable text or a value the read-out already shows changes nothing.</summary>
    internal static void Commit(ValueField f, string typed)
    {
        if (string.IsNullOrWhiteSpace(typed)) return;
        double before = f.Get();
        string was = f.TextAt(before);
        if (f.CommitTyped is { } commit)
        {
            if (typed != was) commit(typed);
            return;
        }
        double? to = ValueText.Solve(typed, was, f.TextAt);
        string? now = to is { } n ? f.TextAt(n) : null;
        if (f.Probes) f.Set(before);   // the probes moved it: the gesture must open on the old value (undo, specs/016)
        if (to is null || now == was) { f.After?.Invoke(); return; }
        f.Begin?.Invoke();
        f.Set(to.Value);
        f.End?.Invoke();
        f.After?.Invoke();
    }

    // ---- the parameter menu --------------------------------------------------------------

    /// <summary>Type value… and Reset to default (Clear for a route), for a control that builds
    /// its own right-click menu.</summary>
    public static IEnumerable<Control> MenuItems(Control control, ValueField field)
    {
        Anchor a = Entries.TryGetValue(control, out var en) ? en.AnchorOf(field) : new Anchor(control, new Rect(control.Bounds.Size), null);
        return MenuItems(field, () => Open(control, field, a));
    }

    /// <summary>The same items for an attached control's (first) value; none when it is not attached.</summary>
    public static IEnumerable<Control> MenuItems(Control control)
        => Entries.TryGetValue(control, out var en) && en.Fields() is { Count: > 0 } fs ? MenuItems(control, fs[0]) : [];

    /// <summary>Type value… and Reset to default for the attached field matching <paramref name="name"/>.</summary>
    public static IEnumerable<Control> MenuItemsForName(Control control, string name)
    {
        if (!Entries.TryGetValue(control, out var en)) return [];
        var field = en.Fields().FirstOrDefault(f => string.Equals(f.NameNow?.Invoke() ?? f.Name, name, StringComparison.Ordinal));
        return field is null ? [] : MenuItems(control, field);
    }

    /// <summary>Reset to default across all attached fields of a multi-parameter control.</summary>
    public static IEnumerable<Control> ResetAllMenuItem(Control control)
    {
        if (!Entries.TryGetValue(control, out var en) || en.Fields() is not { Count: > 1 } fs) yield break;
        if (fs.Any(f => f.Clear is not null)) yield break;
        yield return MenuParts.Item(UiText.Get("control.value_entry.reset_to_default"), GlyphKind.Cycle, () => ResetAll(fs),
            enabled: fs.Any(f => f.CanReset && !AtDefault(f)));
    }

    private static IEnumerable<Control> MenuItems(ValueField field, Action open, IReadOnlyList<ValueField>? all = null)
    {
        yield return MenuParts.Item(UiText.Get("common.type_value"), GlyphKind.Edit, open);
        var fs = all ?? [field];
        if (field.Clear is not null) yield return MenuParts.Danger(UiText.Get("common.clear"), GlyphKind.Trash, () => Clear(field));
        else yield return MenuParts.Item(UiText.Get("control.value_entry.reset_to_default"), GlyphKind.Cycle, () => ResetAll(fs),
            enabled: fs.Any(f => f.CanReset && !AtDefault(f)));
    }

    /// <summary>The parameter menu for a host's handle, for a host that shows menus on its own press.</summary>
    public static void ShowMenu(Control host, IReadOnlyList<ValueField> fields)
    {
        if (fields.Count == 0) return;
        ShowMenu(host, fields[0], () => Open(host, fields[0]), fields);
    }

    private static void ShowMenu(Control control, ValueField field, Action open, IReadOnlyList<ValueField>? all = null)
    {
        var fly = new MenuFlyout();
        fly.Items.Add(MenuParts.Header(field.NameNow?.Invoke() ?? field.Name, null, UiText.Get("control.value_entry.parameter")));
        fly.Items.Add(new Separator());
        foreach (var c in MenuItems(field, open, all)) fly.Items.Add(c);
        fly.ShowAt(control, showAtPointer: true);
    }

    // ---- the box -------------------------------------------------------------------------

    private static Action<bool>? _close;   // the open box (one at a time): close it, committing or not

    /// <summary>Open the box on <paramref name="field"/> of <paramref name="control"/> (the menu, Tab).</summary>
    public static void Open(Control control, ValueField field)
    {
        if (Entries.TryGetValue(control, out var en)) Open(control, field, en.AnchorOf(field));
    }

    /// <summary>Open the box over <paramref name="at"/> (in <paramref name="control"/>'s coordinates), for
    /// a value a custom-drawn view paints itself.</summary>
    public static void Open(Control control, ValueField field, Rect at) => Open(control, field, new Anchor(control, at, null));

    private static void Open(Control owner, ValueField field, Anchor at)
    {
        _close?.Invoke(true);
        if (AdornerLayer.GetAdornerLayer(at.Visual) is null) return;
        TopLevel? top = TopLevel.GetTopLevel(at.Visual);
        var font = at.Font;
        Rect r = at.Rect;
        double fontSize = font is { FontSize: > 0 } ? font.FontSize : 9;
        // The value line itself turns editable (TextBox.value): same font, size and alignment
        // as the read-out, a 1px accent line under it, the read-out's own ink hidden meanwhile.
        // Without a read-out (a fader, a bar) a value line is laid over the control instead.
        var align = font is null ? HorizontalAlignment.Center
            : font.TextAlignment == TextAlignment.Center || font.HorizontalAlignment == HorizontalAlignment.Center && double.IsNaN(font.Width)
                ? HorizontalAlignment.Center
            : font.TextAlignment is TextAlignment.Right or TextAlignment.End ? HorizontalAlignment.Right
            : HorizontalAlignment.Left;
        double w = Math.Max(r.Width, font is null ? 40 : 28) + 2, h = font is null ? fontSize + 6 : r.Height + 2;
        double x = align switch
        {
            HorizontalAlignment.Right => r.Right + 1 - w,
            HorizontalAlignment.Left => r.X - 1,
            _ => r.X + (r.Width - w) / 2,
        };
        double y = font is null ? r.Y + (r.Height - h) / 2 : r.Y;
        // Keep the box inside the window.
        if (top is not null && at.Visual.TranslatePoint(new Point(x, y), top) is { } p)
        {
            var size = top.ClientSize;
            if (p.X < 2) x += 2 - p.X; else if (p.X + w > size.Width - 2) x -= p.X + w - (size.Width - 2);
            if (p.Y < 2) y += 2 - p.Y; else if (p.Y + h > size.Height - 2) y -= p.Y + h - (size.Height - 2);
        }
        string was = font?.Text is { Length: > 0 } t ? t : field.TextAt(field.Get());
        var box = new TextBox
        {
            Classes = { "value" },
            Text = was, FontFamily = font?.FontFamily ?? NotaFonts.ValuesFamily, FontSize = fontSize,
            FontWeight = font?.FontWeight ?? FontWeight.Normal,
            Height = h, Width = w,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = align,
            Margin = new Thickness(x, y, 0, 0),
        };
        if (field.CommitPlainText is not null && font is not null)
        {
            box.Classes.Add("plain");
            box.Foreground = font.Foreground;
            box.Margin = new Thickness(r.X, r.Y, 0, 0);
            box.Height = r.Height;
        }
        if (font is null) box.Classes.Add("solid");
        // The read-out's size already carries the Text size step (or a card's fixed size):
        // copied as it is, the editor must not add the step a second time.
        if (font is not null) NotaTextSize.SetFixed(box, true);
        IBrush? ink = font?.Foreground;
        if (font is not null) font.Foreground = Brushes.Transparent;   // the box draws the value now
        bool done = false;
        EventHandler<PointerPressedEventArgs>? outside = null;
        EventHandler<VisualTreeAttachmentEventArgs>? gone = null;
        void Close(bool apply)
        {
            if (done) return;
            done = true;
            if (_close == Close) _close = null;
            if (outside is not null) top?.RemoveHandler(InputElement.PointerPressedEvent, outside);
            at.Visual.DetachedFromVisualTree -= gone;
            AdornerLayer.SetAdorner(at.Visual, null);
            if (font is not null && ReferenceEquals(font.Foreground, Brushes.Transparent)) font.Foreground = ink;
            if (apply)
            {
                string typed = box.Text ?? "";
                if (field.CommitPlainText is { } commit)
                {
                    if (typed != was) commit(typed);
                }
                else Commit(field, typed);
            }
        }
        _close = Close;
        box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Return) { Close(true); e.Handled = true; }
            else if (e.Key == Key.Escape) { Close(false); e.Handled = true; }
            else if (e.Key == Key.Tab)
            {
                e.Handled = true;
                Close(true);
                Step(owner, field, (e.KeyModifiers & KeyModifiers.Shift) != 0 ? -1 : 1);
            }
        }, RoutingStrategies.Tunnel);
        box.LostFocus += (_, _) => Close(true);
        gone = (_, _) => Close(false);
        at.Visual.DetachedFromVisualTree += gone;
        // A click on something that doesn't take focus (a canvas, a slider track) still ends the edit.
        outside = (_, e) => { if (e.Source is not Visual v || !box.IsVisualAncestorOf(v) && v != box) Close(true); };
        top?.AddHandler(InputElement.PointerPressedEvent, outside, RoutingStrategies.Tunnel, handledEventsToo: true);

        AdornerLayer.SetIsClipEnabled(box, false);   // it overhangs the read-out
        AdornerLayer.SetAdorner(at.Visual, box);
        Dispatcher.UIThread.Post(() =>
        {
            if (done) return;
            box.Focus();
            // Select the whole read-out, unit included, so typing replaces all of it (#661): a bare
            // number then takes the unit shown when it fits, else the unit that fits (ValueText.Pick)
            // — "500" over "2.00 kHz" reads 500 Hz, "12" over "10.0 ms" still reads 12 ms. Leaving
            // the unit in place turned "500" into "500 kHz", clamped to the top of the range.
            box.SelectAll();
        });
    }

    // ---- Tab -----------------------------------------------------------------------------

    // Every typeable value under the nearest Scope, in reading order: rows by top edge (within
    // half the smaller height), then left edge; a host's fields in its own order. Wraps.
    private static void Step(Control owner, ValueField from, int dir)
    {
        if (owner.GetVisualAncestors().OfType<Control>().FirstOrDefault(GetScope) is not { } scope) return;
        var items = new List<(Control owner, ValueField field, Rect at, int sub)>();
        foreach (var c in scope.GetVisualDescendants().OfType<Control>())
        {
            if (!Entries.TryGetValue(c, out var en) || !c.IsEffectivelyVisible || !c.IsEffectivelyEnabled) continue;
            if (c.TranslatePoint(default, scope) is not { } p) continue;
            var at = new Rect(p, c.Bounds.Size);
            var fs = en.Fields();
            for (int i = 0; i < fs.Count; i++) items.Add((c, fs[i], at, i));
        }
        // A value on a graph handle and on a read-out too (a range bar and its numbers) is one stop: the read-out.
        var written = items.Where(i => Entries.TryGetValue(i.owner, out var en) && en.AnchorOf(i.field).Font is not null).Select(i => i.field).ToHashSet<object>(ReferenceEqualityComparer.Instance);
        items.RemoveAll(i => written.Contains(i.field) && Entries.TryGetValue(i.owner, out var en) && en.AnchorOf(i.field).Font is null);
        if (items.Count == 0) return;
        var rows = new List<List<(Control owner, ValueField field, Rect at, int sub)>>();
        foreach (var it in items.OrderBy(i => i.at.Top))
        {
            var row = rows.LastOrDefault();
            if (row is not null && it.at.Top - row[0].at.Top <= Math.Min(row[0].at.Height, it.at.Height) / 2) row.Add(it);
            else rows.Add([it]);
        }
        var order = rows.SelectMany(r => r.OrderBy(i => i.at.Left).ThenBy(i => i.sub)).ToList();
        int k = order.FindIndex(i => i.owner == owner && ReferenceEquals(i.field, from));
        if (k < 0) k = order.FindIndex(i => ReferenceEquals(i.field, from));   // typed on the handle
        if (k < 0) k = order.FindIndex(i => i.owner == owner);
        var next = order[((k < 0 ? 0 : k) + dir + order.Count) % order.Count];
        next.owner.BringIntoView();
        Dispatcher.UIThread.Post(() => Open(next.owner, next.field), DispatcherPriority.Background);
    }
}
