// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Segments inside a device: a groove (1 padding, corner 5) holding cells (6 × 1 padding, corner 3,
// 9 in ink 3); the picked cell rises out of the groove in the soft tint with orange text. An inactive
// strip draws every cell in ink 4, never faded; the picked cell still rises in a plain grey
// (SurfaceRaised) with ink-3 text, so the value stays readable. Left button picks; right-click bubbles.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A strip of two to four choices for a device card, one of them picked. Outside a card use
/// <c>Border.segmented</c> with <c>ToggleButton.seg</c>.</summary>
public sealed class Segments : Border
{
    /// <summary>The choices, in order.</summary>
    public static readonly StyledProperty<IEnumerable<string>?> ItemsSourceProperty = AvaloniaProperty.Register<Segments, IEnumerable<string>?>(nameof(ItemsSource));

    /// <summary>Which choice is picked.</summary>
    public static readonly StyledProperty<int> SelectedIndexProperty =
        AvaloniaProperty.Register<Segments, int>(nameof(SelectedIndex), -1, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Drawn as inactive.</summary>
    public static readonly StyledProperty<bool> IsDimProperty = AvaloniaProperty.Register<Segments, bool>(nameof(IsDim));

    private readonly bool _fill;
    private readonly double _minCell, _padX, _fontSize;
    private readonly IBrush _picked, _pickedInk;
    private INotifyCollectionChanged? _followed;
    private bool _attached;
    private readonly List<(Border Cell, TextBlock Text)> _cells = [];

    /// <summary>A strip without choices.</summary>
    public Segments() : this(false) { }

    /// <summary>The cells of a <paramref name="fill"/> strip share the full width; <paramref name="padX"/> narrows each
    /// cell's sides where a strip must fit a tight column.</summary>
    internal Segments(bool fill, double minCell = 0, double padX = 6, double fontSize = NotaType.RowLabel, IBrush? picked = null, IBrush? pickedInk = null)
    {
        (_fill, _minCell, _padX, _fontSize) = (fill, minCell, padX, Math.Max(7, fontSize));
        (_picked, _pickedInk) = (picked ?? NotaPalette.AccentSoft, pickedInk ?? NotaPalette.AccentBright);
        (Background, CornerRadius, Padding) = (NotaPalette.Groove, NotaRadius.Cell, new Thickness(1));
        VerticalAlignment = VerticalAlignment.Center;
        this.BindResource(BoxShadowProperty, "Shadow.Groove");
        if (!fill) HorizontalAlignment = HorizontalAlignment.Left;
    }

    /// <summary>The choices, in order. More than four belong in a dropdown.</summary>
    public IEnumerable<string>? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    /// <summary>Which choice is picked, from 0; −1 for none.</summary>
    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }

    /// <summary>Drawn as inactive while it still takes input, for a part of a device that is switched off.</summary>
    public bool IsDim { get => GetValue(IsDimProperty); set => SetValue(IsDimProperty, value); }

    /// <summary>The user picked another choice; the argument is its index.</summary>
    public event Action<int>? Changed;

    /// <summary>The user is about to pick another choice.</summary>
    public event EventHandler? ChangeStarted;

    /// <summary>The user has picked another choice.</summary>
    public event EventHandler? ChangeCompleted;

    /// <summary>Takes a press in place of the strip, which then changes only when it is told to.</summary>
    internal Action<int>? Pick { get; init; }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsSourceProperty) { Follow(_attached); Build(); }
        else if (change.Property == SelectedIndexProperty || change.Property == IsDimProperty) Paint();
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Follow(true);
        if (_followed is not null) Build();   // it may have changed while the strip was away
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Follow(false);
    }

    // Only while the strip is on screen, so a list that lives longer does not keep it alive.
    private void Follow(bool follow)
    {
        if (_followed is not null) _followed.CollectionChanged -= ChoicesChanged;
        _followed = follow ? ItemsSource as INotifyCollectionChanged : null;
        if (_followed is not null) _followed.CollectionChanged += ChoicesChanged;
    }

    private void ChoicesChanged(object? sender, NotifyCollectionChangedEventArgs e) => Build();

    private void Build()
    {
        _cells.Clear();
        Panel row = _fill ? new Grid() : new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string name in ItemsSource ?? [])
        {
            int index = _cells.Count;
            var text = new TextBlock
            {
                Text = name, FontSize = _fontSize, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var cell = new Border
            {
                CornerRadius = NotaRadius.Switch, Padding = new Thickness(_padX, 1), MinWidth = _minCell,
                Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent, Child = text,
            };
            cell.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) return;
                Pressed(index);
                e.Handled = true;
            };
            if (row is Grid grid)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
                Grid.SetColumn(cell, index);
            }
            _cells.Add((cell, text));
            row.Children.Add(cell);
        }
        Child = row;
        Paint();
    }

    private void Pressed(int index)
    {
        if (Pick is { } pick) { pick(index); return; }
        if (index == SelectedIndex) return;
        ChangeStarted?.Invoke(this, EventArgs.Empty);
        SetCurrentValue(SelectedIndexProperty, index);
        Changed?.Invoke(index);
        ChangeCompleted?.Invoke(this, EventArgs.Empty);
    }

    private void Paint()
    {
        for (int i = 0; i < _cells.Count; i++)
        {
            var (cell, text) = _cells[i];
            bool picked = i == SelectedIndex, on = picked && !IsDim;
            cell.Background = on ? _picked : picked ? NotaPalette.SurfaceRaised : Brushes.Transparent;
            PickedCell.Lift(cell, picked);
            text.Foreground = on ? _pickedInk : picked ? NotaPalette.TextSecondary : IsDim ? NotaPalette.TextDisabled : NotaPalette.TextTertiary;
        }
    }
}
