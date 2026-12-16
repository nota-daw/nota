// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The device editor's Patch view (specs/127 T130, mockup § 4): a custom device drawn as boxes
// and wires. Left, the boxes this kind of device can use (search; click to put one in the
// middle, or drag it onto the board) and the device's parameters. Middle, the board. A device
// written as code shows as one script box: Start a patch replaces it with a patch to draw (the
// code comes back with Undo). A patch-built device offers Convert to code, which makes the
// code the patch lowers to its source. Every change is one undo step here; the window applies
// the result as one undo step of the project, as it does a script.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.App.Scripting;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Patches;

namespace Nota.App.CustomDevices;

internal sealed class DevicePatchView : DockPanel
{
    private readonly int _kind;
    private readonly IPatchCatalog _catalog;
    private readonly Func<string, string> _scriptAsPatch;
    private readonly Func<string, string?> _patchCode;
    private readonly Func<string> _source;
    private readonly Action<string> _setSource;
    private readonly PatchBoard _board;
    private readonly DevicePatchParams _params;
    private readonly CardLayoutEditor _card;
    private readonly Avalonia.Controls.Primitives.ToggleButton _cardBtn;
    private readonly Stack<string> _undo = new(), _redo = new();
    private readonly TextBox _search = new() { Classes = { "search" }, Margin = new Thickness(8, 8, 8, 6) };
    private readonly StackPanel _browser = new();
    private readonly Button _undoBtn, _redoBtn, _start, _convert;
    private readonly TextBlock _hint = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
    private PatchDocument _doc;
    private PatchDocument? _baseline;       // the applied patch, to mark what a draft or an edit changed
    private BlockDef? _dragging;

    /// <summary>The version that is applied: boxes new or changed since it are ringed, and the
    /// hint counts what was removed (the draft diff, T132).</summary>
    public void SetBaseline(string applied)
    {
        _baseline = PatchDocument.Parse(applied).Doc;
        Show();
    }

    /// <summary>Convert to code: the window makes this text the source and shows the Code view.</summary>
    public event Action<string>? ConvertToCode;

    /// <param name="scriptAsPatch">A code-written device's source as a patch of one script box.</param>
    /// <param name="patchCode">The code a patch stands for; null when it does not lower.</param>
    public DevicePatchView(int kind, IPatchCatalog catalog, string name, Func<string> source, Action<string> setSource,
        Func<string, string> scriptAsPatch, Func<string, string?> patchCode)
    {
        _kind = kind;
        _catalog = catalog;
        _scriptAsPatch = scriptAsPatch;
        _patchCode = patchCode;
        _source = source;
        _setSource = setSource;
        _doc = new PatchDocument(CustomDeviceKinds.PatchKind(kind), name);
        _board = new PatchBoard(() => _doc, () => _catalog, Edit);
        _params = new DevicePatchParams(() => _doc.Params, ps => Edit("", d => d.SetParams(ps)));
        _card = new CardLayoutEditor(() => _doc, change => Edit("", change)) { IsVisible = false };
        _cardBtn = new Avalonia.Controls.Primitives.ToggleButton { Content = Loc.T("patch.card.mode"), Classes = { "ghost" }, Margin = new Thickness(6, 0, 0, 0) };
        ToolTip.SetTip(_cardBtn, Loc.T("patch.card.mode_tip"));
        _cardBtn.IsCheckedChanged += (_, _) => Show();

        _undoBtn = Text(Loc.T("patch.undo"), Loc.T("patch.undo_tip"), Undo);
        _redoBtn = Text(Loc.T("patch.redo"), Loc.T("patch.redo_tip"), Redo);
        _start = Text(Loc.T("patch.device.start"), Loc.T("patch.device.start_tip"), StartPatch);
        _convert = Text(Loc.T("patch.device.convert"), Loc.T("patch.device.convert_tip"), Convert);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { _undoBtn, _redoBtn, _cardBtn, _start, _convert } };
        var barGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { _hint, tools } };
        Grid.SetColumn(tools, 1);
        var bar = new Border { Padding = new Thickness(10, 5), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1), Child = barGrid };

        _search.PlaceholderText = Loc.T("patch.find_box");
        _search.TextChanged += (_, _) => RebuildBrowser();
        var left = new DockPanel { Width = 240 };
        DockPanel.SetDock(_search, Dock.Top);
        DockPanel.SetDock(_params, Dock.Bottom);
        left.Children.Add(_search);
        left.Children.Add(_params);
        left.Children.Add(new ScrollViewer { Content = _browser, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        var leftBorder = new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 1, 0), Child = left };

        SetDock(bar, Dock.Top);
        SetDock(leftBorder, Dock.Left);
        Children.Add(bar);
        Children.Add(leftBorder);
        Children.Add(new Panel { Children = { _board, _card } });

        // A box dragged from the list lands where the pointer is let go over the board.
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (_dragging is not { } def) return;
            _dragging = null;
            var p = e.GetPosition(_board);
            if (p.X >= 0 && p.Y >= 0 && p.X < _board.Bounds.Width && p.Y < _board.Bounds.Height) Place(def, _board.ToPatch(p));
        }, handledEventsToo: true);
        KeyDown += OnKey;
        RebuildBrowser();
        Reload();
    }

    private static Button Text(string text, string tip, Action click)
    {
        var b = new Button { Classes = { "ghost" }, Content = text, Margin = new Thickness(6, 0, 0, 0) };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Whether the device is drawn: its source is a patch rather than a script.</summary>
    public bool IsPatch => PatchDocument.Looks(_source());

    /// <summary>Show the source again (it changed outside: typed, applied, undone in the project).</summary>
    public void Reload()
    {
        string source = _source();
        _doc = PatchDocument.Parse(source).Doc ?? PatchDocument.Parse(_scriptAsPatch(source)).Doc ?? new PatchDocument(CustomDeviceKinds.PatchKind(_kind), _doc.Name);
        Show();
    }

    /// <summary>The source's problems: a box that has one is ringed red and says why.</summary>
    public void SetProblems(IReadOnlyList<CustomScriptProblem> problems)
    {
        var byBox = new Dictionary<string, string>();
        foreach (var p in problems)
            if (p.Block is { } b && !byBox.ContainsKey(b))
                byBox[b] = p.Text.StartsWith(b + ": ", StringComparison.Ordinal) ? p.Text[(b.Length + 2)..] : p.Text;
        _board.SetErrors(byBox);
    }

    private void Show()
    {
        bool patch = IsPatch;
        _start.IsVisible = !patch;
        _convert.IsVisible = patch;
        _undoBtn.IsEnabled = _undo.Count > 0;
        _redoBtn.IsEnabled = _redo.Count > 0;
        _hint.Text = patch ? Diff() : Loc.T("patch.device.code_hint");
        _params.IsVisible = patch;
        _browser.IsEnabled = patch;
        _cardBtn.IsVisible = patch;
        bool card = patch && _cardBtn.IsChecked == true;
        _card.IsVisible = card;
        _board.IsVisible = !card;
        _params.Refresh();
        if (card) _card.Refresh();
        _board.Rebuild();
    }

    // New boxes ringed in the picked tint, changed ones in steel; the hint says what was removed.
    private string Diff()
    {
        var marks = new Dictionary<string, IBrush>();
        if (_baseline is null)
        {
            _board.SetMarks(marks);
            return Loc.T("patch.device.hint");
        }
        var before = _baseline.Blocks.ToDictionary(b => b.Id, Sig);
        int added = 0, changed = 0;
        foreach (var b in _doc.Blocks)
        {
            if (!before.TryGetValue(b.Id, out var sig)) { marks[b.Id] = NotaPalette.AccentBright; added++; }
            else if (sig != Sig(b)) { marks[b.Id] = NotaPalette.Steel; changed++; }
        }
        var now = _doc.Blocks.Select(b => b.Id).ToHashSet();
        int removed = before.Keys.Count(id => !now.Contains(id));
        int wires = _doc.Wires.Except(_baseline.Wires).Count() + _baseline.Wires.Except(_doc.Wires).Count();
        _board.SetMarks(marks);
        if (marks.Count == 0 && removed == 0 && wires == 0) return Loc.T("patch.device.hint");
        return Loc.F("patch.device.diff", added, changed, removed, wires);
    }

    private static string Sig(PatchBlock b) =>
        string.Join("\u0001", b.Type, b.Params.ToJsonString(), string.Join(",", b.Inputs), string.Join(",", b.Outputs), b.Formula, b.Source);

    // ---- changes --------------------------------------------------------------------------------

    private void Edit(string what, Action<PatchDocument> change)
    {
        if (!IsPatch) return;   // a script box is changed in the Code view
        var next = _doc.Clone();
        change(next);
        Commit(next.ToJson());
    }

    private void Commit(string source)
    {
        string before = _source();
        if (source == before) return;
        _undo.Push(before);
        _redo.Clear();
        _setSource(source);
        Reload();
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(_source());
        _setSource(_undo.Pop());
        Reload();
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(_source());
        _setSource(_redo.Pop());
        Reload();
    }

    private void StartPatch() => Commit(StarterPatch(_kind, _doc.Name).ToJson());

    private void Convert()
    {
        if (_patchCode(_doc.ToJson()) is { } code) ConvertToCode?.Invoke(code);
    }

    /// <summary>The patch a device starts with when it is first drawn: the input wired to the output
    /// (an instrument: a saw through an envelope).</summary>
    public static PatchDocument StarterPatch(int kind, string name)
    {
        var doc = new PatchDocument(CustomDeviceKinds.PatchKind(kind), name);
        (string, string)[] wires;
        switch (kind)
        {
            case 1:
                doc.AddBlock("midi.in", 40, 60, id: "in");
                doc.AddBlock("midi.out", 340, 60, id: "out");
                wires = [("in.note", "out.note")];
                break;
            case 2:
                doc.AddBlock("voice.note", 40, 40, id: "note");
                doc.AddBlock("audio.saw", 240, 30, id: "osc");
                doc.AddBlock("voice.adsr", 240, 130, new JsonObject { ["attack"] = 5, ["decay"] = 200, ["sustain"] = 0.7, ["release"] = 300 }, id: "env");
                doc.AddBlock("audio.gain", 440, 60, id: "vca");
                doc.AddBlock("audio.out", 640, 60, id: "out");
                wires = [("note.hz", "osc.hz"), ("note.gate", "env.gate"), ("osc.out", "vca.in"), ("env.out", "vca.amount"), ("vca.out", "out.in")];
                break;
            default:
                doc.AddBlock("audio.in", 40, 60, id: "in");
                doc.AddBlock("audio.out", 340, 60, id: "out");
                wires = [("in.out", "out.in")];
                break;
        }
        foreach (var (a, b) in wires) doc.AddWire(PatchWire.Parse(a, b)!);
        return doc;
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        bool mod = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        if (!mod || e.Key != Key.Z) return;
        if ((e.KeyModifiers & KeyModifiers.Shift) != 0) Redo(); else Undo();
        e.Handled = true;
    }

    // ---- the list of boxes ----------------------------------------------------------------------

    private void Place(BlockDef def, Point at)
    {
        Edit("", d =>
        {
            var b = d.AddBlock(def.Type, at.X, at.Y);
            if (def.Type == "formula") d.SetFormula(b.Id, ["x"], ["out"], "out = x");
        });
        _board.Select(_doc.Blocks.LastOrDefault()?.Id);
    }

    private void RebuildBrowser()
    {
        _browser.Children.Clear();
        string q = (_search.Text ?? "").Trim();
        var shown = _catalog.All
            .Where(b => b.Type != "script")
            .Where(b => q.Length == 0 || b.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || b.Description.Contains(q, StringComparison.OrdinalIgnoreCase));
        foreach (var group in shown.GroupBy(b => b.Group))
        {
            _browser.Children.Add(new TextBlock
            {
                Text = $"{group.Key} · {group.Count()}", FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary,
                Margin = new Thickness(10, 8, 8, 3),
            });
            foreach (var def in group) _browser.Children.Add(Row(def));
        }
    }

    private Control Row(BlockDef def)
    {
        var row = new Border
        {
            Padding = new Thickness(10, 3), Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent,
            Child = new TextBlock { Text = def.Title, FontSize = NotaType.Body, TextTrimming = TextTrimming.CharacterEllipsis },
        };
        ToolTip.SetTip(row, def.Description);
        row.PointerEntered += (_, _) => row.Background = NotaPalette.Well;
        row.PointerExited += (_, _) => row.Background = Brushes.Transparent;
        row.PointerPressed += (_, e) => { if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) _dragging = def; };
        row.PointerReleased += (_, e) =>
        {
            // A click (released on the row itself) puts the box in the middle of the board.
            if (_dragging != def || !row.IsPointerOver) return;
            _dragging = null;
            Place(def, _board.Centre - new Vector(80, 30));
        };
        return row;
    }
}
