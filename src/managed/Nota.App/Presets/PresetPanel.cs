// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The panel a device's preset field opens (specs/159). It belongs to the view that holds the device
// and not to the field: loading a preset rebuilds the header, and the panel has to stay where it is
// for the next one. The view calls Sync after each rebuild.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace Nota.App.Presets;

internal sealed class PresetPanel
{
    private const double Gap = 4;
    private const int FollowEvery = 6;   // ticks of a window: five times a second, like the field's own star

    private readonly Control _host;
    private Popup? _popup;
    private IPresetSource? _source;
    private (string Slot, Action<bool> Paint)? _field;
    private (string Holds, bool Modified) _shown;
    private int _tick;

    /// <param name="host">The view that stays while its headers are rebuilt.</param>
    public PresetPanel(Control host)
    {
        _host = host;
        host.DetachedFromVisualTree += (_, _) => Close();
    }

    public bool IsOpen => _popup?.IsOpen == true;
    internal PresetPanelView? View => _popup?.Child as PresetPanelView;

    /// <summary>A header's preset field was built. <paramref name="paint"/> shows it open or closed;
    /// the panel follows the field of its device from one build to the next.</summary>
    public void Attach(string slot, Action<bool> paint)
    {
        if (!IsOpen || _source?.Slot != slot) return;
        _field = (slot, paint);
        paint(true);
    }

    public void Open(Control field, IPresetSource source, Action<bool> paint)
    {
        Close();
        if (!source.IsAvailable || field.TranslatePoint(default, _host) is not { } at) return;
        _source = source;
        _field = (source.Slot, paint);
        var view = new PresetPanelView(source, Close, key => _host.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Source = _host, Key = key.Key, PhysicalKey = key.PhysicalKey, KeySymbol = key.KeySymbol, KeyModifiers = key.KeyModifiers,
        }));
        _popup = new Popup
        {
            Child = view, PlacementTarget = _host, PlacementRect = new Rect(at, field.Bounds.Size),
            Placement = PlacementMode.TopEdgeAlignedLeft, VerticalOffset = -Gap, IsLightDismissEnabled = true,
            PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipY | PopupPositionerConstraintAdjustment.SlideX | PopupPositionerConstraintAdjustment.SlideY,
        };
        _popup.Closed += OnClosed;
        ((ISetLogicalParent)_popup).SetParent(_host);
        _popup.Open();
        paint(true);
        view.Start();
    }

    /// <summary>After the view rebuilt: show what the device holds now, or close when it is gone.</summary>
    public void Sync()
    {
        if (!IsOpen || _source is not { } source) return;
        if (!source.IsAvailable) { Close(); return; }
        source.Refresh();
        _shown = (source.Holds, source.IsModified);
        View?.Sync();
    }

    /// <summary>On each tick of a window that is not rebuilt after an undo: <see cref="Sync"/> once the preset is another.</summary>
    public void Follow()
    {
        if (!IsOpen || _source is not { } source || ++_tick % FollowEvery != 0) return;
        source.Refresh();
        if (!source.IsAvailable || _shown != (source.Holds, source.IsModified)) Sync();
    }

    public void Close() => _popup?.Close();

    private void OnClosed(object? sender, EventArgs e)
    {
        if (sender is not Popup popup) return;
        popup.Closed -= OnClosed;
        ((ISetLogicalParent)popup).SetParent(null);
        if (!ReferenceEquals(popup, _popup)) return;
        _field?.Paint(false);
        (_popup, _source, _field) = (null, null, null);
    }

    /// <summary>Enter closes the panel and works its buttons, and Space works the button in focus:
    /// neither reaches Stop and Play. Space elsewhere in the panel still plays.</summary>
    internal static bool OwnsKey(KeyEventArgs e) => e.Source is Visual source
        && source.FindAncestorOfType<PresetPanelView>(includeSelf: true) is { } view
        && (e.Key == Key.Enter || e.Key == Key.Space && !ReferenceEquals(source, view));
}
