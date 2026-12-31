// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the preset panel shows (specs/159, mockup.html): a search, the categories and the presets,
// with Save as… and "Back to …" below. A device with a handful of presets gets the list alone.
// Presets load at once and the panel stays, so sounds can be compared one after another.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.App.Input;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Presets;

namespace Nota.App.Presets;

internal sealed class PresetPanelView : Border
{
    private const double FullWidth = 440, FullHeight = 380, SmallWidth = 240, SmallListMax = 320,
        CategoriesWidth = 140, RowHeight = 24, HeadingHeight = 25, FooterHeight = 36, SearchHeight = 40;

    private readonly IPresetSource _source;
    private readonly Action _close;
    private readonly Action<KeyEventArgs> _passOn;
    private readonly TextBox _search = new() { Classes = { "search" }, IsUndoEnabled = false };
    private readonly Control _clear;
    private readonly StackPanel _categories = new() { Margin = new Thickness(6) };
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _scroll;
    private readonly TextBlock _empty = new()
    {
        FontSize = NotaType.Body,
        Foreground = NotaPalette.TextTertiary, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20),
    };
    // The heading of the group at the top of the list stays in view while its presets scroll.
    private readonly Border _pinned = new() { VerticalAlignment = VerticalAlignment.Top, IsVisible = false, IsHitTestVisible = false };
    private readonly List<(Control Heading, string Text)> _headings = new();
    private readonly List<PresetRow> _shown = new();
    private readonly PanelButton _back;
    private readonly Border _footer;

    private PresetList _list;
    private readonly bool _short;
    private PresetView _view = PresetView.All;
    private string _category = "";

    // The sound before the first preset was tried, for "Back to …".
    private readonly PresetEntry? _startEntry;
    private readonly string _startTitle;
    private readonly bool _startModified;
    private IDeviceSnapshot? _start;
    private bool _tried, _startReloaded;
    // A preset was picked: letters are note keys, to hear it, until the search is used again.
    private bool _plays;

    /// <param name="passOn">Takes a key that is for the window, not the panel.</param>
    public PresetPanelView(IPresetSource source, Action close, Action<KeyEventArgs> passOn)
    {
        (_source, _close, _passOn) = (source, close, passOn);
        _list = ReadList();
        _short = _list.IsShort;
        _startEntry = source.Current(_list.All);
        _startTitle = source.Title;
        _startModified = source.IsModified;

        Focusable = true;
        FocusAdorner = null;
        Width = _short ? SmallWidth : FullWidth;
        if (!_short) Height = FullHeight;
        Background = NotaPalette.Panel; BorderBrush = NotaPalette.Seam; BorderThickness = new Thickness(1);
        CornerRadius = NotaRadius.Group; ClipToBounds = true;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        AutomationProperties.SetName(this, Loc.T("device.presets.title"));

        _scroll = new ScrollViewer { Content = _rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        if (_short) _scroll.MaxHeight = SmallListMax;
        _scroll.ScrollChanged += (_, _) => PinHeading();
        _clear = IconButton(GlyphKind.Close, 10, Loc.T("device.presets.clear_search"), () => { _search.Text = ""; _search.Focus(); Reveal(); });
        _back = new PanelButton(null, "", () => { if (_start is { CanRestore: true } start) { _startReloaded = false; _source.Restore(start); Sync(); _plays = true; TakeKeyboard(); Reveal(); } });
        ToolTip.SetTip(_back, Loc.T("device.presets.back_tip"));

        var root = new DockPanel();
        void Dock(Control part, Dock side) { DockPanel.SetDock(part, side); root.Children.Add(part); }
        if (!_short) Dock(SearchRow(), Avalonia.Controls.Dock.Top);
        Dock(_footer = Footer(), Avalonia.Controls.Dock.Bottom);
        if (!_short)
            Dock(new Border
            {
                Width = CategoriesWidth, Background = NotaPalette.SurfaceInset, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 1, 0),
                Child = new ScrollViewer { Content = _categories, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
            }, Avalonia.Controls.Dock.Left);
        root.Children.Add(new Panel { Children = { _scroll, _pinned, _empty } });
        Child = root;

        AddHandler(KeyDownEvent, OnPanelKey, RoutingStrategies.Tunnel);
        KeyDown += OnKeyLeft;
        AddHandler(KeyUpEvent, (_, e) => _passOn(e), RoutingStrategies.Bubble, handledEventsToo: true);
        Fill();
    }

    private PresetList ReadList() => new([.. _source.Listed, .. _source.Saved()], key => _source.User?.IsFavorite(key) == true);

    /// <summary>The panel is on screen: the keyboard goes to the search, the loaded preset into view.</summary>
    public void Start()
    {
        TakeKeyboard();
        Dispatcher.UIThread.Post(() => { TakeKeyboard(); Reveal(); }, DispatcherPriority.Loaded);
    }

    private void TakeKeyboard()
    {
        if (_short || _plays) Focus(); else _search.Focus();
    }

    // ---- parts ----------------------------------------------------------------------

    private Control SearchRow()
    {
        _search.PlaceholderText = Loc.Plural("device.presets.search", _list.Count);
        _search.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(_search, _search.PlaceholderText);
        _search.TextChanged += (_, _) => Fill();
        _search.GotFocus += (_, _) => _plays = false;
        var icon = new Glyph(GlyphKind.Search, 14) { Foreground = NotaPalette.TextTertiary };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 7 };
        Grid.SetColumn(_search, 1); Grid.SetColumn(_clear, 2);
        grid.Children.Add(icon); grid.Children.Add(_search); grid.Children.Add(_clear);
        return new Border
        {
            Height = SearchHeight, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(8, 0),
            Child = new Border
            {
                Height = NotaSize.Shell, Padding = new Thickness(8, 0, 4, 0), CornerRadius = NotaRadius.Field, Background = NotaPalette.Well,
                VerticalAlignment = VerticalAlignment.Center, Child = grid,
            },
        };
    }

    private Border Footer()
    {
        var bar = new DockPanel { LastChildFill = false };
        if (_source.Save is { } save)
        {
            var button = new PanelButton(GlyphKind.Save, Loc.T("device.presets.save_as"), () => { _close(); save(); });
            DockPanel.SetDock(button, Dock.Left);
            bar.Children.Add(button);
        }
        _back.MaxWidth = _short ? 124 : 260;
        DockPanel.SetDock(_back, Dock.Right);
        bar.Children.Add(_back);
        return new Border
        {
            Height = FooterHeight, Padding = new Thickness(8, 0), BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 0), Child = bar,
        };
    }

    private static Border Heading(string text) => new()
    {
        Height = HeadingHeight, Padding = new Thickness(7, 9, 7, 0), Background = NotaPalette.Panel,
        Child = new TextBlock { Text = text, FontSize = NotaType.Eyebrow, FontWeight = FontWeight.Medium, Foreground = NotaPalette.TextTertiary },
    };

    private static Border IconButton(GlyphKind kind, double size, string tip, Action click)
    {
        var glyph = new Glyph(kind, size) { Foreground = NotaPalette.TextTertiary, HorizontalAlignment = HorizontalAlignment.Center };
        var key = new Border { Width = 20, Height = 20, Background = Brushes.Transparent, CornerRadius = NotaRadius.Field, Child = glyph };
        key.PointerEntered += (_, _) => glyph.Foreground = NotaPalette.TextPrimary;
        key.PointerExited += (_, _) => glyph.Foreground = NotaPalette.TextTertiary;
        PanelKeys.Bind(key, tip, click);
        ToolTip.SetTip(key, tip);
        return key;
    }

    // ---- content --------------------------------------------------------------------

    private string Search => _short ? "" : (_search.Text ?? "").Trim();

    private void Fill()
    {
        string search = Search;
        FillCategories(search);
        _clear.IsVisible = search.Length > 0;
        _rows.Children.Clear();
        _headings.Clear();
        _shown.Clear();
        bool grouped = search.Length == 0 && _view == PresetView.All;
        string group = "";
        foreach (var entry in _list.Rows(_view, _category, search))
        {
            string of = GroupOf(entry);
            // The short list keeps only the heading that tells the user's presets from the device's.
            if (grouped && of != group && (!_short || _list.MineCount > 0))
            {
                string heading = of.Length > 0 && (!_short || entry.Origin == PresetOrigin.User) ? of : _short ? Loc.T("device.presets.factory") : "";
                if (heading.Length > 0 && (_headings.Count == 0 || _headings[^1].Text != heading))
                {
                    var line = Heading(heading);
                    _headings.Add((line, heading));
                    _rows.Children.Add(line);
                }
                group = of;
            }
            var row = new PresetRow(entry, search, search.Length > 0 || _view == PresetView.Favorites ? of : "", _source.User is not null);
            row.Picked += Pick;
            row.Starred += Star;
            row.Closed += _close;
            row.IsFavorite = _list.IsFavorite(entry);
            _shown.Add(row);
            _rows.Children.Add(row);
        }
        bool headed = _headings.Count > 0 && ReferenceEquals(_rows.Children[0], _headings[0].Heading);
        _rows.Margin = new Thickness(6, headed ? 0 : 6, 6, 6);
        _empty.IsVisible = _shown.Count == 0;
        _empty.Text = EmptyText(search);
        _scroll.Offset = default;
        PinHeading();
        Mark();
    }

    private string EmptyText(string search) => search.Length > 0 ? Loc.F("device.presets.no_match", search)
        : _view == PresetView.Favorites ? Loc.T("device.presets.no_favorites")
        : _source.Save is not null ? Loc.T("device.presets.none_saved") : Loc.T("device.presets.none_here");

    private static string GroupOf(PresetEntry entry) => entry.Origin == PresetOrigin.User ? Loc.T("device.presets.mine") : entry.Category;

    private void FillCategories(string search)
    {
        if (_short) return;
        _categories.Children.Clear();
        void Add(PresetView view, string category, string text, int count)
        {
            var item = new CategoryItem(text, count, picked: search.Length == 0 && _view == view && _category == category);
            PanelKeys.Bind(item, Loc.F("device.presets.category_count", text, count), () =>
            {
                (_view, _category) = (view, category);
                if (Search.Length > 0) _search.Text = ""; else Fill();   // clearing the search fills the list
                TakeKeyboard();
                Reveal();
            });
            _categories.Children.Add(item);
        }
        Add(PresetView.All, "", Loc.T("device.presets.all"), _list.Count);
        if (_source.User is not null)
        {
            Add(PresetView.Favorites, "", Loc.T("device.presets.favorites"), _list.FavoriteCount);
            Add(PresetView.Mine, "", Loc.T("device.presets.mine"), _list.MineCount);
        }
        if (_list.Categories.Count == 0) return;
        _categories.Children.Add(new Border { Height = 1, Background = NotaPalette.Rule, Margin = new Thickness(7, 6) });
        foreach (var (name, count) in _list.Categories) Add(PresetView.Category, name, name, count);
    }

    private void PinHeading()
    {
        string text = "";
        if (!_short && _scroll.Offset.Y > 0)
            foreach (var (heading, name) in _headings)
                if (heading.Bounds.Top <= _scroll.Offset.Y) text = name; else break;
        _pinned.IsVisible = text.Length > 0;
        if (text.Length > 0 && (_pinned.Child as Border)?.Tag as string != text)
        {
            var line = Heading(text);
            line.Tag = text;
            _pinned.Margin = new Thickness(6, 0, 14, 0);   // clear of the scroll bar
            _pinned.Child = line;
        }
    }

    // ---- the loaded preset ----------------------------------------------------------

    /// <summary>The device changed, here or elsewhere: mark the preset it holds now.</summary>
    public void Sync()
    {
        Mark();
        bool differs = _tried && _start is { CanRestore: true }
            && (_startReloaded || _source.Title != _startTitle || _source.IsModified != _startModified
                || _source.Current(_list.All)?.Id != _startEntry?.Id);
        _back.IsVisible = differs;
        _back.Text = Loc.F("device.presets.back_to", (_startTitle.Length > 0 ? _startTitle : Loc.T("device.card.init")) + (_startModified ? " *" : ""));
        _footer.IsVisible = differs || _source.Save is not null;
    }

    private void Mark()
    {
        var current = _source.Current(_list.All);
        foreach (var row in _shown) row.IsCurrent = row.Entry == current;
        // Tab reaches one star, not two hundred: the loaded preset's, or else the first.
        var stop = _shown.Find(r => r is { IsCurrent: true, CanStar: true }) ?? _shown.Find(r => r.CanStar);
        foreach (var row in _shown) row.TabsToStar = row == stop;
        if (!_tried) { _back.IsVisible = false; _footer.IsVisible = _source.Save is not null; }
    }

    private void Pick(PresetEntry entry)
    {
        if (!_tried) { _start = _source.Snapshot(); _tried = true; }
        // The starting preset loaded again: its name is the same, the changes made to it are gone.
        bool again = entry == _source.Current(_list.All) && entry == _startEntry
            && !_startModified && (_startTitle.Length == 0 || !_source.TracksChanges);
        if (_source.Apply(entry) && again) _startReloaded = true;
        Sync();
        _plays = true;
        TakeKeyboard();
    }

    private void Star(PresetEntry entry)
    {
        bool byKey = _shown.Exists(r => r.StarHasKeyboard);
        _source.User?.ToggleFavorite(entry.FavoriteKey);
        if (_view == PresetView.Favorites && Search.Length == 0)
        {
            var at = _scroll.Offset;
            Fill();
            _scroll.Offset = at;
        }
        else
        {
            foreach (var row in _shown) row.IsFavorite = _list.IsFavorite(row.Entry);
            FillCategories(Search);
            if (byKey) return;   // on to the next star
        }
        TakeKeyboard();
    }

    // Bring the loaded preset into view, below the heading that stays at the top.
    private void Reveal(bool near = false)
    {
        UpdateLayout();
        if (_shown.FirstOrDefault(r => r.IsCurrent) is not { } row) return;
        double top = row.Bounds.Top - (near ? HeadingHeight + 5 : 90), bottom = row.Bounds.Bottom + 6 - _scroll.Viewport.Height;
        double y = _scroll.Offset.Y;
        if (!near) y = top;
        else if (top < y) y = top;
        else if (bottom > y) y = bottom;
        _scroll.Offset = new Vector(0, Math.Clamp(y, 0, Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height)));
    }

    // ---- keys -----------------------------------------------------------------------

    private void OnPanelKey(object? sender, KeyEventArgs e)
    {
        // Undo and Redo take back presets, not the few letters of a search: they go to the window as if
        // pressed on the device.
        if (Keys.IsAny(e, "edit.undo", "edit.redo"))
        {
            e.Handled = true;
            _passOn(e);
            return;
        }
        if (e.KeyModifiers != KeyModifiers.None) return;
        switch (e.Key)
        {
            case Key.Down or Key.Up when _shown.Find(r => r.StarHasKeyboard) is { } from:
                StepStar(from, e.Key == Key.Down ? 1 : -1);
                break;
            case Key.Down or Key.Up:
                var rows = _shown.Select(r => r.Entry).ToArray();
                if (PresetList.Next(rows, _source.Current(rows), e.Key == Key.Down ? 1 : -1) is { } next) Pick(next);
                Reveal(near: true);
                break;
            case Key.Enter when e.Source is TextBox || ReferenceEquals(e.Source, this):
                // A search that left the loaded preset out: Enter takes the first one found.
                if (Search.Length > 0 && _shown.Count > 0 && !_shown.Exists(r => r.IsCurrent)) Pick(_shown[0].Entry);
                _close();
                break;
            case Key.Tab when !_short && ReferenceEquals(e.Source, this):
                _search.Focus(NavigationMethod.Tab);
                break;
            case Key.Escape when Search.Length > 0:
                _search.Text = "";
                TakeKeyboard();
                Reveal();
                break;
            case Key.Escape:
                _close();
                break;
            default: return;
        }
        e.Handled = true;
    }

    // From star to star, so a preset can be kept without loading it.
    private void StepStar(PresetRow from, int direction)
    {
        var rows = _shown.FindAll(r => r.CanStar);
        var to = rows[(rows.IndexOf(from) + direction + rows.Count) % rows.Count];
        to.BringIntoView();
        to.FocusStar();
    }

    // Keys stop at a popup: the window hears of one only if it is passed on. The note keys and Play are,
    // to hear a preset with the panel open. The rest are not: Delete here must not remove the device.
    // Every release is (above), or a note held while the search takes the keyboard would not end.
    private void OnKeyLeft(object? sender, KeyEventArgs e)
    {
        if (Keys.TakesText(e.Source)) return;
        if (Keys.NoteIndex(e) < 0 && !Keys.IsAny(e, "notes.octaveDown", "notes.octaveUp", "notes.velocityDown", "notes.velocityUp",
                "transport.playStop", "transport.playPause")) return;
        e.Handled = true;
        _passOn(e);
    }
}

/// <summary>One preset: its name, where it is from when the list mixes groups, and its star.</summary>
internal sealed class PresetRow : Border
{
    private readonly TextBlock _name, _from;
    private readonly Glyph? _glyph;
    private readonly Border? _star;
    private bool _current, _favorite;

    public PresetRow(PresetEntry entry, string search, string from, bool canStar)
    {
        Entry = entry;
        Height = 24; Padding = new Thickness(7, 0, 3, 0); CornerRadius = NotaRadius.Field;
        Cursor = new Cursor(StandardCursorType.Hand);
        _name = new TextBlock { FontSize = NotaType.Body, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        int at = search.Length > 0 ? PresetList.MatchAt(entry.Name, search) : -1;
        if (at < 0) _name.Text = entry.Name;
        else
            _name.Inlines!.AddRange(
            [
                new Run(entry.Name[..at]),
                new Run(entry.Name.Substring(at, search.Length)) { FontWeight = FontWeight.SemiBold, TextDecorations = TextDecorations.Underline },
                new Run(entry.Name[(at + search.Length)..]),
            ]);
        _from = new TextBlock { Text = from, FontSize = NotaType.Caption, VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6 };
        Grid.SetColumn(_from, 1);
        grid.Children.Add(_name); grid.Children.Add(_from);
        if (canStar && entry.FavoriteKey.Length > 0)
        {
            _glyph = new Glyph(GlyphKind.Star, 12) { HorizontalAlignment = HorizontalAlignment.Center };
            _star = new Border { Width = 22, Height = 22, Background = Brushes.Transparent, CornerRadius = NotaRadius.Field, Child = _glyph };
            PanelKeys.Bind(_star, "", () => Starred?.Invoke(Entry));
            _star.PointerEntered += (_, _) => Paint();
            _star.PointerExited += (_, _) => Paint();
            _star.GotFocus += (_, _) => Paint();
            _star.LostFocus += (_, _) => Paint();
            Grid.SetColumn(_star, 2);
            grid.Children.Add(_star);
        }
        Child = grid;
        AutomationProperties.SetName(this, from.Length > 0 ? entry.Name + ", " + from : entry.Name);
        PointerEntered += (_, _) => Paint();
        PointerExited += (_, _) => Paint();
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (e.ClickCount == 2) Closed?.Invoke(); else Picked?.Invoke(Entry);
        };
        Paint();
    }

    public PresetEntry Entry { get; }
    public bool CanStar => _star is not null;
    public bool TabsToStar { set { if (_star is not null) _star.IsTabStop = value; } }
    public bool StarHasKeyboard => _star is { IsFocused: true } && _star.Classes.Contains(":focus-visible");
    public void FocusStar() => _star?.Focus(NavigationMethod.Directional);
    public event Action<PresetEntry>? Picked, Starred;
    public event Action? Closed;

    public bool IsCurrent { get => _current; set { _current = value; Paint(); } }
    public bool IsFavorite { get => _favorite; set { _favorite = value; Paint(); } }

    private void Paint()
    {
        IBrush ink = _current ? NotaPalette.PickedInk : NotaPalette.TextPrimary;
        Background = _current ? NotaPalette.AccentSoft : IsPointerOver ? NotaPalette.Well : Brushes.Transparent;
        _name.Foreground = ink;
        _from.Foreground = _current ? NotaPalette.PickedInk : NotaPalette.TextTertiary;
        if (_star is null || _glyph is null) return;
        _glyph.Kind = _favorite ? GlyphKind.StarFilled : GlyphKind.Star;
        _glyph.Foreground = _star.IsPointerOver || StarHasKeyboard ? NotaPalette.TextPrimary : _favorite ? NotaPalette.PickedInk
            : _current || IsPointerOver ? NotaPalette.TextTertiary : Brushes.Transparent;
        string tip = _favorite ? Loc.T("browser.remove_from_favorites") : Loc.T("browser.add_to_favorites");
        ToolTip.SetTip(_star, tip);
        AutomationProperties.SetName(_star, tip + ": " + Entry.Name);
    }
}

/// <summary>A category with its number of presets.</summary>
internal sealed class CategoryItem : Border
{
    public CategoryItem(string text, int count, bool picked)
    {
        Height = 24; Padding = new Thickness(7, 0); CornerRadius = NotaRadius.Field;
        IBrush ink = picked ? NotaPalette.PickedInk : count == 0 ? NotaPalette.TextDisabled : NotaPalette.TextSecondary;
        var number = new TextBlock
        {
            Text = count.ToString(), FontSize = NotaType.Caption, VerticalAlignment = VerticalAlignment.Center,
            Foreground = picked || count == 0 ? ink : NotaPalette.TextTertiary,
        };
        DockPanel.SetDock(number, Dock.Right);
        Child = new DockPanel
        {
            Children =
            {
                number,
                new TextBlock { Text = text, FontSize = NotaType.Body, Foreground = ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        void Paint() => Background = picked ? NotaPalette.AccentSoft : IsPointerOver ? NotaPalette.Well : Brushes.Transparent;
        PointerEntered += (_, _) => Paint();
        PointerExited += (_, _) => Paint();
        Paint();
    }
}

/// <summary>A text button in the panel's footer.</summary>
internal sealed class PanelButton : Border
{
    private readonly TextBlock _label = new() { FontSize = NotaType.Body, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    public PanelButton(GlyphKind? icon, string text, Action click)
    {
        Height = 24; Padding = new Thickness(8, 0); CornerRadius = NotaRadius.Field; VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel();
        Glyph? glyph = icon is { } kind ? new Glyph(kind, 12) { Margin = new Thickness(0, 0, 6, 0) } : null;
        if (glyph is not null) { DockPanel.SetDock(glyph, Dock.Left); row.Children.Add(glyph); }
        row.Children.Add(_label);
        Child = row;
        PanelKeys.Bind(this, text, click);
        Text = text;
        void Paint()
        {
            Background = IsPointerOver ? NotaPalette.WellTrack : NotaPalette.Well;
            _label.Foreground = IsPointerOver ? NotaPalette.TextPrimary : NotaPalette.TextSecondary;
            if (glyph is not null) glyph.Foreground = _label.Foreground;
        }
        PointerEntered += (_, _) => Paint();
        PointerExited += (_, _) => Paint();
        Paint();
    }

    public string Text
    {
        get => _label.Text ?? "";
        set { _label.Text = value; AutomationProperties.SetName(this, value); }
    }
}

internal static class PanelKeys
{
    /// <summary>Makes a plain border a button: a click, or Enter and Space while it has the keyboard.</summary>
    public static void Bind(Border button, string name, Action click)
    {
        button.Cursor = new Cursor(StandardCursorType.Hand);
        button.Focusable = button.IsTabStop = true;
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetControlTypeOverride(button, Avalonia.Automation.Peers.AutomationControlType.Button);
        button.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(button).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            click();
        };
        button.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space) || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            click();
        };
    }
}
