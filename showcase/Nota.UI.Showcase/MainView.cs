// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Nota.UI.Showcase;

/// <summary>The gallery's shell: the page list, search, text size and theme, and the open page. Narrower
/// than <see cref="NarrowBelow"/> it is one column and a button opens the page list.</summary>
public sealed class MainView : UserControl
{
    /// <summary>The width under which the phone layout is used.</summary>
    public const double NarrowBelow = 640;

    private static readonly string[] TextSizes = ["Smaller", "Default", "Larger", "Largest"];

    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("216,*") };
    private readonly ListBox _list = new() { Margin = new Thickness(6, 8), Background = Brushes.Transparent, BorderThickness = default };
    private readonly TextBlock _nothing;
    private readonly Border _nav;
    private readonly ScrollViewer _page = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly TextBlock _name = Kit.Text("", "TextPrimary", 12, FontWeight.SemiBold);
    private readonly Button _burger = new Button { Content = new Glyph(GlyphKind.Menu, 16) }.Class("tp-icon");
    private readonly SearchField _search = new("Search controls") { Width = 236 };
    private readonly StackPanel _sizeGroup;
    private readonly Control _foot;
    private readonly Border _toast;
    private readonly TextBlock _toastText = new();
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(1.4) };
    private bool _filling;
    private TopLevel? _top;
    private (Control Part, double Down)? _place;   // what is at the top of the page, and how far down in it

    public MainView()
    {
        this.Res(BackgroundProperty, "Brush.BgApp");

        AutomationProperties.SetName(_burger, "Pages");
        _burger.Click += (_, _) => _nav!.IsVisible = !_nav.IsVisible;
        AutomationProperties.SetName(_search.Input, "Search controls");
        _search.PropertyChanged += (_, e) => { if (e.Property == SearchField.TextProperty) FillList(); };

        TextSize = new ComboBox { ItemsSource = TextSizes, SelectedIndex = App.Look.TextSize + 1, MinWidth = 96, VerticalAlignment = VerticalAlignment.Center };
        TextSize.SelectionChanged += (_, _) => { if (TextSize.SelectedIndex >= 0) App.Look.TextSize = TextSize.SelectedIndex - 1; };
        AutomationProperties.SetName(TextSize, "Text size");
        Theme = new ComboBox { ItemsSource = NotaThemes.BuiltIn.Select(t => t.Name).ToArray(), MinWidth = 126, VerticalAlignment = VerticalAlignment.Center };
        Theme.SelectionChanged += (_, _) => { if (Theme.SelectedIndex >= 0) App.Look.Theme = NotaThemes.BuiltIn[Theme.SelectedIndex].Id; };
        AutomationProperties.SetName(Theme, "Theme");
        _sizeGroup = Kit.Row(8, Kit.Text("Text size", "TextTertiary", 10), TextSize, Kit.Text("Theme", "TextTertiary", 10));

        var bar = new DockPanel { LastChildFill = false, HorizontalSpacing = 8, Margin = new Thickness(10, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(Theme, Dock.Right);
        DockPanel.SetDock(_sizeGroup, Dock.Right);
        bar.Children.AddRange([_burger, _name, _search, Theme, _sizeGroup]);
        var top = Edge(bar, new Thickness(0, 0, 0, 1), "SurfaceDeep");
        top.Height = 45;

        _nothing = Kit.Text("", "TextTertiary");
        _nothing.Margin = new Thickness(8, 24);
        _nothing.TextAlignment = TextAlignment.Center;
        _nothing.TextWrapping = TextWrapping.Wrap;
        _nothing.VerticalAlignment = VerticalAlignment.Top;
        _nav = Edge(new Panel { Children = { _list, _nothing } }, new Thickness(0, 0, 1, 0), "Panel");
        _nav.ZIndex = 1;
        AutomationProperties.SetName(_list, "Pages");
        _list.SelectionChanged += (_, _) =>
        {
            if (!_filling && _list.SelectedItem is ListBoxItem { Tag: Page page }) Open(page);
        };
        _list.AddHandler(PointerReleasedEvent, (_, _) => { if (IsNarrow) _nav.IsVisible = false; }, RoutingStrategies.Bubble, true);
        Grid.SetColumn(_page, 1);
        _body.Children.Add(_nav);
        _body.Children.Add(_page);

        var version = typeof(NotaTheme).Assembly.GetName().Version!.ToString(3);
        var licence = Kit.Text("AGPL-3.0-only", "TextTertiary", 10);
        DockPanel.SetDock(licence, Dock.Right);
        var foot = new DockPanel { LastChildFill = false, HorizontalSpacing = 14, Margin = new Thickness(10, 0) };
        foot.Children.AddRange([Kit.Text("Nota.UI " + version, "TextTertiary", 10),
            Kit.Text("Avalonia " + typeof(Application).Assembly.GetName().Version!.ToString(3), "TextTertiary", 10), licence]);
        var footEdge = Edge(foot, new Thickness(0, 1, 0, 0), "SurfaceDeep");
        footEdge.Height = 26;
        _foot = footEdge;

        _toastText.Res(TextBlock.ForegroundProperty, "Brush.TextPrimary");
        _toast = new Border
        {
            Child = _toastText, Padding = new Thickness(8, 4), Margin = new Thickness(0, 0, 0, 38), IsVisible = false, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
        }.Res(Border.BackgroundProperty, "Brush.SurfaceRaised").Res(Border.CornerRadiusProperty, "Radius.Cell").Res(Border.BoxShadowProperty, "Shadow.Popover");
        AutomationProperties.SetLiveSetting(_toastText, AutomationLiveSetting.Polite);
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toast.IsVisible = false; };

        var shell = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_foot, Dock.Bottom);
        shell.Children.AddRange([top, _foot, _body]);
        Content = new Panel { Children = { shell, _toast } };

        _page.ScrollChanged += (_, e) => { if (e.OffsetDelta.Y != 0 && e.ExtentDelta.Y == 0 && e.ViewportDelta.Y == 0) KeepPlace(); };
        SizeChanged += (_, _) => Arrange();
        Arrange();
        Open(Page.All[0]);
    }

    /// <summary>The page that is open.</summary>
    public Page Current { get; private set; } = Page.All[0];

    /// <summary>Raised when a page has opened.</summary>
    public event Action<Page>? Opened;

    /// <summary>Whether the phone layout is used.</summary>
    public bool IsNarrow { get; private set; }

    /// <summary>The theme picker.</summary>
    public new ComboBox Theme { get; }

    /// <summary>The text size picker.</summary>
    public ComboBox TextSize { get; }

    /// <summary>The scrolling page.</summary>
    public ScrollViewer Scroller => _page;

    /// <summary>The names the page list shows now, and the line in its place when there are none.</summary>
    public IReadOnlyList<string> Listed => _list.Items.OfType<ListBoxItem>().Select(i => i.Tag).OfType<Page>().Select(p => p.Name).ToList();

    /// <summary>What the page list says when nothing matches the search.</summary>
    public string? NothingFound => _nothing.IsVisible ? _nothing.Text : null;

    /// <summary>What is in the search field.</summary>
    public string Query { get => _search.Text ?? ""; set => _search.Text = value; }

    /// <summary>The short message on screen, or null.</summary>
    public string? Message => _toast.IsVisible ? _toastText.Text : null;

    /// <summary>Open or close the page list in the phone layout.</summary>
    public bool PagesOpen { get => _nav.IsVisible; set => _nav.IsVisible = value; }

    /// <summary>Show <paramref name="page"/> from its top.</summary>
    public void Open(Page page)
    {
        Current = page;
        _name.Text = page.Name;
        var column = new StackPanel { MaxWidth = 920, Spacing = 14, Margin = IsNarrow ? new Thickness(14, 16, 14, 40) : new Thickness(24, 20, 24, 48) };
        var lead = Kit.Text(page.Lead, "TextSecondary");
        lead.TextWrapping = TextWrapping.Wrap;
        column.Children.Add(Kit.Column(4, Kit.Text(page.Name == "Overview" ? "Nota.UI" : page.Name, "TextHeading", 16, FontWeight.SemiBold), lead));
        column.Children.AddRange(page.Build());
        column.SizeChanged += (_, e) => { if (e.PreviousSize.Width > 0 && e.WidthChanged) BackToPlace(); };
        _page.Content = column;
        _page.Offset = default;
        _place = null;
        Mark();
        Opened?.Invoke(page);
    }

    /// <summary>Copy <paramref name="key"/> and say so, or say that nothing was copied.</summary>
    public async Task Copy(string key)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) { Say($"Couldn’t copy {key}"); return; }
            await clipboard.SetTextAsync(key);
            Say($"Copied {key}");
        }
        catch (Exception) { Say($"Couldn’t copy {key}"); }   // a browser may refuse
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        App.Look.Worn += OnWorn;
        _top = TopLevel.GetTopLevel(this);
        if (_top is not null) _top.BackRequested += OnBack;
        OnWorn(null, EventArgs.Empty);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        App.Look.Worn -= OnWorn;
        if (_top is not null) _top.BackRequested -= OnBack;
        _toastTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    // The back button of a phone closes the page list before it leaves the app.
    private void OnBack(object? sender, RoutedEventArgs e)
    {
        if (!IsNarrow || !PagesOpen) return;
        PagesOpen = false;
        e.Handled = true;
    }

    // A turned phone or a resized window wraps the page anew; what was at the top stays there.
    private void KeepPlace()
    {
        if (_page.Content is not StackPanel column) return;
        double y = _page.Offset.Y - column.Margin.Top;
        _place = column.Children.LastOrDefault(c => c.Bounds.Height > 0 && c.Bounds.Y <= y) is { } part
            ? (part, (y - part.Bounds.Y) / part.Bounds.Height) : null;
    }

    private void BackToPlace()
    {
        if (_place is not { } place || _page.Content is not StackPanel column) return;
        _page.Offset = new Vector(0, column.Margin.Top + place.Part.Bounds.Y + place.Down * place.Part.Bounds.Height);
    }

    // A theme card changes the theme too; the picker follows.
    private void OnWorn(object? sender, EventArgs e) =>
        Theme.SelectedIndex = NotaThemes.BuiltIn.TakeWhile(t => t.Id != App.Look.Theme).Count();

    private void Say(string message)
    {
        _toastText.Text = message;
        _toast.IsVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void FillList()
    {
        _filling = true;
        var found = Page.All.Where(p => p.Matches(Query)).ToList();
        _list.Items.Clear();
        foreach (var group in found.GroupBy(p => p.Group))
        {
            _list.Items.Add(new ListBoxItem
            {
                Content = Kit.Text(group.Key, "TextSecondary", 11, FontWeight.SemiBold), IsEnabled = false, Focusable = false,
                Padding = new Thickness(8, _list.Items.Count == 0 ? 2 : 10, 8, 4), MinHeight = 0,
            });
            foreach (var page in group) _list.Items.Add(Item(page));
        }
        _nothing.IsVisible = found.Count == 0;
        _nothing.Text = $"Nothing matches “{Query.Trim()}”";
        _filling = false;
        Mark();
    }

    // Select the open page's row and give it the tick. The rows stay: a list must not be rebuilt while it selects.
    private void Mark()
    {
        _filling = true;
        foreach (var item in _list.Items.OfType<ListBoxItem>())
        {
            if (item.Content is not Panel { Children: [Border tick, StackPanel { Children: [Glyph icon, TextBlock name] }, ..] }) continue;
            bool open = ReferenceEquals(item.Tag, Current);
            tick.IsVisible = open;
            icon.Res(Glyph.ForegroundProperty, open ? "Brush.TextPrimary" : "Brush.TextSecondary");
            name.Res(TextBlock.ForegroundProperty, open ? "Brush.TextPrimary" : "Brush.TextSecondary");
        }
        var row = _list.Items.OfType<ListBoxItem>().FirstOrDefault(i => ReferenceEquals(i.Tag, Current));
        if (!ReferenceEquals(_list.SelectedItem, row)) _list.SelectedItem = row;
        _filling = false;
    }

    private ListBoxItem Item(Page page)
    {
        var tick = new Border { Width = 2, Height = 14, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(1) }
            .Res(Border.BackgroundProperty, "Brush.Accent");
        var row = Kit.Row(8, new Glyph(page.Icon, 16), Kit.Text(page.Name));
        row.Margin = new Thickness(8, 0);
        var body = new Panel { Children = { tick, row } };
        if (page.Count > 0)
        {
            var count = Kit.Text(page.Count.ToString(), "TextTertiary", 10);
            count.HorizontalAlignment = HorizontalAlignment.Right;
            count.Margin = new Thickness(8, 0);
            body.Children.Add(count);
        }
        var item = new ListBoxItem { Tag = page, Padding = default, MinHeight = 0, Height = IsNarrow ? 44 : 30, Content = body };
        AutomationProperties.SetName(item, page.Name);
        return item;
    }

    private void Arrange()
    {
        bool narrow = Bounds.Width > 0 && Bounds.Width < NarrowBelow;
        bool changed = narrow != IsNarrow;
        IsNarrow = narrow;
        _burger.IsVisible = _name.IsVisible = narrow;
        _search.IsVisible = _sizeGroup.IsVisible = _foot.IsVisible = !narrow;
        if (!changed && Bounds.Width > 0) return;
        _nav.IsVisible = !narrow;
        _body.ColumnDefinitions = new ColumnDefinitions(narrow ? "0,*" : "216,*");
        Grid.SetColumnSpan(_nav, narrow ? 2 : 1);
        if (_page.Content is StackPanel column) column.Margin = narrow ? new Thickness(14, 16, 14, 40) : new Thickness(24, 20, 24, 48);
        FillList();
    }

    private static Border Edge(Control child, Thickness edge, string ground) =>
        new Border { Child = child, BorderThickness = edge }.Res(Border.BackgroundProperty, "Brush." + ground).Res(Border.BorderBrushProperty, "Brush.Seam");
}
