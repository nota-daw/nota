// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The device editor's Patch view (specs/127 T130, mockups/device-editor.html § Patch): a custom
// device drawn as boxes and wires, in three columns. Left, the boxes this kind of device can
// use: a search that also finds boxes on the board (Ctrl+F; arrows and Enter add one), family
// chips, and a line about the highlighted box. Middle, the board with its zoom, Fit and map.
// Right, the inspector: the picked box, or the device's parameters, and every problem. Card
// mode shows the card designer instead (T131). A device written as code shows as one script
// box: Start a patch replaces it with a patch to draw (the code comes back with Undo). A
// patch-built device offers Convert to code, which makes the code the patch lowers to its
// source. Every change is one undo step here; the window applies the result as one undo step
// of the project, as it does a script. The window shows this view's Tools in its toolbar.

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

internal sealed class DevicePatchView : Panel
{
    private readonly int _kind;
    private readonly IPatchCatalog _catalog;
    private readonly Func<string, string> _scriptAsPatch;
    private readonly Func<string, string?> _patchCode;
    private readonly Func<string> _source;
    private readonly Action<string> _setSource;
    private readonly PatchBoard _board;
    private readonly DevicePatchParams _params;
    private readonly PatchInspector _inspector;
    private readonly CardDesigner _designer;
    private readonly DockPanel _patchPane = new();
    private readonly Border _cardStart;
    private readonly Stack<string> _undo = new(), _redo = new();
    // The shell's search field (well, icon, focus ring); Esc shows while there is a query to clear.
    private readonly TextBlock _esc = new() { Text = Loc.T("patch.find_esc"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private readonly SearchField _find;
    private TextBox _search => _find.Input;
    private readonly WrapPanel _chips = new() { Margin = new Thickness(8, 0, 8, 6) };
    private readonly StackPanel _browser = new();
    private readonly TextBlock _about = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap };
    private readonly Button _undoBtn, _redoBtn, _start, _convert, _back;
    // The last Convert to code: the patch and the code it became. While the source is still that
    // code, the toolbar offers Back to the patch where it offered Convert (not Start a patch,
    // which would put a new patch in the code's place).
    private (string Patch, string Code)? _converted;
    private readonly TextBlock _foot = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _zoomText = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center, Width = 40, TextAlignment = TextAlignment.Center };
    private readonly Border _codeHint;
    private PatchDocument _doc;
    private PatchDocument? _baseline;       // the applied patch, to mark what a draft or an edit changed
    private BlockDef? _dragging;
    private string _group = "";             // the family chip that is on ("" = all)
    private List<BlockDef> _shown = [];     // the box types the list shows, in order
    private int _hi = -1;                   // the highlighted one (arrow keys, Enter)
    private bool _cardMode;
    private string _diff = "";

    /// <summary>The version that is applied: boxes new or changed since it are ringed, and the
    /// footer counts what was removed (the draft diff, T132).</summary>
    public void SetBaseline(string applied)
    {
        _baseline = PatchDocument.Parse(applied).Doc;
        Show();
    }

    /// <summary>Convert to code: the window makes this text the source and shows the Code view.</summary>
    public event Action<string>? ConvertToCode;

    /// <summary>Undo, Redo, Start a patch and Convert to code: the window shows them in its toolbar.</summary>
    public Control Tools { get; }

    /// <summary>Show the card designer instead of the board.</summary>
    public bool CardMode
    {
        get => _cardMode;
        set { _cardMode = value; Show(); }
    }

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
        _inspector = new PatchInspector(() => _doc, () => _catalog, Edit, Reveal, _params);
        _designer = new CardDesigner(() => _doc, change => Edit("", change), () => _doc.Name) { IsVisible = false };
        _board.SelectionChanged += () => _inspector.Show(_board.SelectedBox);
        // The board shows the whole patch as it gets its size, until the user pans or zooms it.
        _board.SizeChanged += (_, e) =>
        {
            if (_board.Moved || e.NewSize.Width < 50 || _doc.Blocks.Count == 0) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(_board.Fit);
        };
        _board.ViewChanged += () => _zoomText.Text = Math.Round(_board.Zoom * 100).ToString("0", NotaNum.Culture) + "\u2009%";

        _undoBtn = Text(Loc.T("patch.undo"), Loc.T("patch.undo_tip"), Undo);
        _redoBtn = Text(Loc.T("patch.redo"), Loc.T("patch.redo_tip"), Redo);
        _start = Text(Loc.T("patch.device.start"), Loc.T("patch.device.start_tip"), StartPatch);
        _convert = Text(Loc.T("patch.device.convert"), Loc.T("patch.device.convert_tip"), Convert);
        _back = Text(Loc.T("patch.device.back"), Loc.T("patch.device.back_tip"), Back);
        Tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _undoBtn, _redoBtn, _start, _back, _convert } };

        // ---- left: the boxes this device can use ---------------------------------------------------
        _find = new SearchField(Loc.T("patch.find_box"), _esc) { Margin = new Thickness(10, 10, 10, 8) };
        _search.TextChanged += (_, _) => { _hi = -1; _esc.IsVisible = (_search.Text ?? "").Length > 0; RebuildBrowser(); };
        _search.KeyDown += OnSearchKey;
        var about = new Border { Padding = new Thickness(10, 8), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Child = _about, MinHeight = 56 };
        var left = new DockPanel { Width = 244 };
        DockPanel.SetDock(_find, Dock.Top);
        DockPanel.SetDock(_chips, Dock.Top);
        DockPanel.SetDock(about, Dock.Bottom);
        left.Children.Add(_find);
        left.Children.Add(_chips);
        left.Children.Add(about);
        left.Children.Add(new ScrollViewer { Content = _browser, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        var leftBorder = new Border { Background = NotaPalette.Panel, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 1, 0), Child = left };
        FillChips();

        // ---- middle: the board, its zoom and its map ------------------------------------------------
        var zoomOut = IconButton(GlyphKind.Minus, Loc.T("patch.zoom_out"), () => _board.Zoom /= 1.25);
        var zoomIn = IconButton(GlyphKind.Plus, Loc.T("patch.zoom_in"), () => _board.Zoom *= 1.25);
        var fit = IconButton(GlyphKind.Expand, Loc.T("patch.fit"), _board.Fit);
        _zoomText.Text = "100\u2009%";
        var zoomBar = new Border
        {
            Background = NotaPalette.Panel, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(1), CornerRadius = NotaRadius.Group,
            Padding = new Thickness(3), Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { zoomOut, _zoomText, zoomIn, fit } },
        };
        var map = new PatchMap(_board) { Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        _codeHint = new Border
        {
            Background = NotaPalette.Panel, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(1), CornerRadius = NotaRadius.Group,
            Padding = new Thickness(10, 6), Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = Loc.T("patch.device.code_hint"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
        };
        var centre = new Panel { ClipToBounds = true, Children = { _board, zoomBar, map, _codeHint } };

        var foot = new Border { Padding = new Thickness(12, 5), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Child = _foot };
        DockPanel.SetDock(foot, Dock.Bottom);
        DockPanel.SetDock(leftBorder, Dock.Left);
        DockPanel.SetDock(_inspector, Dock.Right);
        _patchPane.Children.Add(foot);
        _patchPane.Children.Add(leftBorder);
        _patchPane.Children.Add(_inspector);
        _patchPane.Children.Add(centre);

        // A code-written device has no card to lay out until it is drawn.
        var startHere = new Button { Content = Loc.T("patch.device.start"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Center };
        startHere.Click += (_, _) => StartPatch();
        _cardStart = new Border
        {
            IsVisible = false, Background = NotaPalette.CanvasBg,
            Child = new StackPanel
            {
                Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Children = { new TextBlock { Text = Loc.T("patch.card.code_hint"), Foreground = NotaPalette.TextTertiary, FontSize = NotaType.Body }, startHere },
            },
        };
        Children.Add(_patchPane);
        Children.Add(_designer);
        Children.Add(_cardStart);

        // A box dragged from the list lands where the pointer is let go over the board.
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (_dragging is not { } def) return;
            _dragging = null;
            var p = e.GetPosition(_board);
            if (p.X >= 0 && p.Y >= 0 && p.X < _board.Bounds.Width && p.Y < _board.Bounds.Height) Place(def, _board.ToPatch(p));
        }, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnKey, handledEventsToo: false);
        RebuildBrowser();
        Reload();
    }

    private static Button Text(string text, string tip, Action click)
    {
        var b = new Button { Classes = { "ghost" }, Content = text, Margin = new Thickness(4, 0, 0, 0) };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    private static Button IconButton(GlyphKind kind, string tip, Action click)
    {
        var b = new Button
        {
            Classes = { "ghost" }, Width = 24, Height = 24, Padding = new Thickness(0), Content = new Glyph(kind, 12),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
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
        var before = _doc.Blocks.Select(b => b.Id).ToHashSet();
        _doc = PatchDocument.Parse(source).Doc ?? PatchDocument.Parse(_scriptAsPatch(source)).Doc ?? new PatchDocument(CustomDeviceKinds.PatchKind(_kind), _doc.Name);
        Show();
        // Another patch altogether (a draft, a start, an undo of one) is shown whole; one box
        // added or removed leaves the view where it is.
        if (_doc.Blocks.Count(b => !before.Contains(b.Id)) > 1 || before.Count <= 1)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_board.Bounds.Width > 50) _board.Fit(); });
    }

    /// <summary>The source's problems: a box that has one is ringed red and says why; the
    /// inspector lists them all.</summary>
    public void SetProblems(IReadOnlyList<CustomScriptProblem> problems)
    {
        var byBox = new Dictionary<string, string>();
        foreach (var p in problems)
            if (p.Block is { } b && !byBox.ContainsKey(b))
                byBox[b] = p.Text.StartsWith(b + ": ", StringComparison.Ordinal) ? p.Text[(b.Length + 2)..] : p.Text;
        _board.SetErrors(byBox);
        _inspector.SetProblems(problems);
    }

    /// <summary>Pick a box and bring it into view (the board's search, a problem, a wire).</summary>
    public void Reveal(string id)
    {
        CardMode = false;
        _board.Reveal(id);
    }

    /// <summary>Put the keyboard in the search (Ctrl+F).</summary>
    public void FocusSearch()
    {
        _search.Focus();
        _search.SelectAll();
    }

    private void Show()
    {
        bool patch = IsPatch;
        bool back = !patch && _converted is { } c && c.Code == _source();
        _start.IsVisible = !patch && !back;
        _back.IsVisible = back;
        _convert.IsVisible = patch;
        _undoBtn.IsEnabled = _undo.Count > 0;
        _redoBtn.IsEnabled = _redo.Count > 0;
        _diff = patch ? Diff() : "";
        _codeHint.IsVisible = !patch;
        _browser.IsEnabled = patch;
        _patchPane.IsVisible = !_cardMode;
        _designer.IsVisible = _cardMode && patch;
        _cardStart.IsVisible = _cardMode && !patch;
        if (_cardMode && patch) _designer.Refresh();
        _board.Rebuild();
        _inspector.Show(_board.SelectedBox);
        if (_search.Text is { Length: > 0 }) RebuildBrowser();
        UpdateFoot();
    }

    private void UpdateFoot()
    {
        var parts = new List<string> { Loc.F("patch.foot.counts", _doc.Blocks.Count, _doc.Wires.Count, _doc.Params.Count) };
        if (_diff.Length > 0) parts.Add(_diff);
        parts.Add(Loc.T("patch.foot.keys"));
        _foot.Text = string.Join("  ·  ", parts);
    }

    // New boxes ringed in the picked tint, changed ones in steel; the footer says what was removed.
    private string Diff()
    {
        var marks = new Dictionary<string, IBrush>();
        if (_baseline is null)
        {
            _board.SetMarks(marks);
            return "";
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
        if (marks.Count == 0 && removed == 0 && wires == 0) return "";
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

    private void Back()
    {
        if (_converted is { } c && c.Code == _source()) Commit(c.Patch);
    }

    private void StartPatch() => Commit(StarterPatch(_kind, _doc.Name).ToJson());

    private void Convert()
    {
        if (_patchCode(_doc.ToJson()) is not { } code) return;
        _converted = (_source(), code);   // the patch as it was written, to come back to
        Commit(code);   // one undo step: Undo in Patch brings the graph back
        ConvertToCode?.Invoke(code);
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
        if (!mod) return;
        if (e.Key == Key.F && !_cardMode) { FocusSearch(); e.Handled = true; return; }
        if (e.Key == Key.D && !_cardMode && _board.SelectedBox is { } id) { Duplicate(id); e.Handled = true; return; }
        if (e.Key != Key.Z || e.Source is TextBox) return;
        if ((e.KeyModifiers & KeyModifiers.Shift) != 0) Redo(); else Undo();
        e.Handled = true;
    }

    // A copy of the box beside it, with its own values (not its wires).
    private void Duplicate(string id)
    {
        if (_doc.Block(id) is not { } b || b.Type is "audio.in" or "audio.out" or "midi.in" or "midi.out") return;
        var (x, y) = _doc.Position(id);
        Edit("", d =>
        {
            var copy = d.AddBlock(b.Type, x + 24, y + 24, (JsonObject)b.Params.DeepClone());
            if (b.Type == "formula") d.SetFormula(copy.Id, b.Inputs, b.Outputs, b.Formula);
        });
        _board.Select(_doc.Blocks.LastOrDefault()?.Id);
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

    // The family chips: All, then each group the list has, by its last word.
    private void FillChips()
    {
        _chips.Children.Clear();
        var groups = _catalog.All.Where(b => b.Type != "script").Select(b => b.Group).Distinct().ToList();
        _chips.Children.Add(Chip(Loc.T("patch.chip.all"), ""));
        foreach (var g in groups) _chips.Children.Add(Chip(ChipText(g), g));
    }

    private static string Short(string group) => group[(group.LastIndexOf('·') + 1)..].Trim();

    // A chip names its family in sentence case: "Filters", not "filters".
    private static string ChipText(string group)
    {
        string s = Short(group);
        return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    }

    private Control Chip(string text, string group)
    {
        bool on = _group == group;
        var chip = new Border
        {
            CornerRadius = NotaRadius.Cell, Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 4, 4),
            Background = on ? NotaPalette.AccentSoft : NotaPalette.Well, Cursor = new Cursor(StandardCursorType.Hand),
            Child = new TextBlock { Text = text, FontSize = NotaType.Caption, Foreground = on ? NotaPalette.AccentBright : NotaPalette.TextSecondary },
        };
        chip.PointerPressed += (_, e) =>
        {
            _group = _group == group ? "" : group;
            _hi = -1;
            FillChips();
            RebuildBrowser();
            e.Handled = true;
        };
        return chip;
    }

    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down: Highlight(Math.Min(_hi + 1, _shown.Count - 1)); e.Handled = true; break;
            case Key.Up: Highlight(Math.Max(_hi - 1, 0)); e.Handled = true; break;
            case Key.Enter when _hi >= 0 && _hi < _shown.Count && IsPatch:
                Place(_shown[_hi], _board.Centre - new Vector(80, 30));
                e.Handled = true;
                break;
            case Key.Escape when (_search.Text ?? "").Length > 0:
                _search.Text = "";
                e.Handled = true;
                break;
        }
    }

    private void Highlight(int index)
    {
        _hi = index;
        RebuildBrowser();
    }

    private void RebuildBrowser()
    {
        _browser.Children.Clear();
        string q = (_search.Text ?? "").Trim();
        _shown = _catalog.All
            .Where(b => b.Type != "script" && (_group.Length == 0 || b.Group == _group))
            .Where(b => Matches(q, b.Title, b.Description, b.Type))
            .ToList();
        if (_hi < 0 && q.Length > 0 && _shown.Count > 0) _hi = 0;
        _hi = Math.Min(_hi, _shown.Count - 1);
        AddTypes(q);
        if (q.Length > 0) AddOnBoard(q);
        var hi = _hi >= 0 ? _shown[_hi] : null;
        _about.Text = hi is null ? Loc.T("patch.find_hint") : $"{hi.Title} \u2014 {hi.Description}";
    }

    private static bool Matches(string q, params string?[] texts) =>
        q.Length == 0 || texts.Any(t => t is not null && t.Contains(q, StringComparison.OrdinalIgnoreCase));

    // The box types the search and the chip let through, by group.
    private void AddTypes(string q)
    {
        int i = 0;
        foreach (var group in _shown.GroupBy(b => b.Group))
        {
            _browser.Children.Add(GroupTitle($"{ChipText(group.Key)} \u00b7 {group.Count()}"));
            foreach (var def in group) _browser.Children.Add(Row(def, i++ == _hi, q));
        }
        if (_shown.Count == 0) _browser.Children.Add(new TextBlock
        {
            Text = Loc.T("patch.find_none"), FontSize = NotaType.Body, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(10, 10),
        });
    }

    // Boxes already on the board that the search finds: a click shows the box.
    private void AddOnBoard(string q)
    {
        var onBoard = _doc.Blocks
            .Select(b => (Block: b, Def: _catalog.Def(_doc, b)))
            .Where(t => Matches(q, t.Block.Id, t.Def?.Title, t.Block.Formula))
            .ToList();
        if (onBoard.Count == 0) return;
        _browser.Children.Add(GroupTitle(Loc.F("patch.on_board", onBoard.Count)));
        foreach (var (block, def) in onBoard) _browser.Children.Add(BoardRow(block, def));
    }

    private static TextBlock GroupTitle(string text) => new()
    {
        Text = text, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(10, 8, 8, 3),
    };

    // A title with the searched-for part in the picked orange.
    private static TextBlock Title(string title, string q)
    {
        var t = new TextBlock { FontSize = NotaType.Body, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        int at = q.Length > 0 ? title.IndexOf(q, StringComparison.OrdinalIgnoreCase) : -1;
        if (at < 0) { t.Text = title; return t; }
        t.Inlines = new Avalonia.Controls.Documents.InlineCollection
        {
            new Avalonia.Controls.Documents.Run(title[..at]),
            new Avalonia.Controls.Documents.Run(title.Substring(at, q.Length)) { Foreground = NotaPalette.AccentBright, FontWeight = FontWeight.SemiBold },
            new Avalonia.Controls.Documents.Run(title[(at + q.Length)..]),
        };
        return t;
    }

    // A dot in the colour of what the box carries: audio, notes or values.
    private static Control Dot(BlockDef def)
    {
        bool audio = def.Type.StartsWith("audio.", StringComparison.Ordinal) || def.Outputs.Any(o => o.Name == "out" && def.Group.Contains("Audio", StringComparison.OrdinalIgnoreCase));
        bool notes = def.Type.StartsWith("midi.", StringComparison.Ordinal) || def.Type.StartsWith("voice.", StringComparison.Ordinal);
        return new Border
        {
            Width = 6, Height = 6, CornerRadius = NotaRadius.Fine, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = notes ? NotaPalette.Steel : audio ? NotaPalette.Teal : NotaPalette.Accent,
        };
    }

    private Control Row(BlockDef def, bool hi, string q)
    {
        var line = new DockPanel { Children = { Dot(def), Title(def.Title, q) } };
        DockPanel.SetDock(line.Children[0], Dock.Left);
        var row = new Border
        {
            Padding = new Thickness(10, 3), Margin = new Thickness(4, 0), CornerRadius = NotaRadius.Cell, Cursor = new Cursor(StandardCursorType.Hand),
            Background = hi ? NotaPalette.AccentSoft : Brushes.Transparent, Child = line,
        };
        ToolTip.SetTip(row, def.Description);
        row.PointerEntered += (_, _) => { if (!hi) row.Background = NotaPalette.Well; };
        row.PointerExited += (_, _) => { if (!hi) row.Background = Brushes.Transparent; };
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

    private Control BoardRow(PatchBlock block, BlockDef? def)
    {
        var name = new TextBlock { Text = def?.Title ?? block.Type, FontSize = NotaType.Body, TextTrimming = TextTrimming.CharacterEllipsis };
        var id = new TextBlock { Text = block.Id, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { name, id } };
        Grid.SetColumn(id, 1);
        var row = new Border { Padding = new Thickness(10, 3), Margin = new Thickness(4, 0), CornerRadius = NotaRadius.Cell, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = grid };
        ToolTip.SetTip(row, Loc.T("patch.inspect.show_box"));
        row.PointerEntered += (_, _) => row.Background = NotaPalette.Well;
        row.PointerExited += (_, _) => row.Background = Brushes.Transparent;
        row.PointerPressed += (_, e) => { Reveal(block.Id); e.Handled = true; };
        return row;
    }
}
