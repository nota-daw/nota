// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Localization;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The on-screen controller (specs/151): its header over the parts that
/// <see cref="ControllerLayout"/> places. One instance, wherever it is shown.</summary>
internal sealed class ControllerView : DockPanel
{
    private const double NameFrom = 860;   // a narrower header has no room for the title

    private readonly ControllerSession _session;
    private readonly Control _name;
    private readonly Stepper _track;
    private readonly KeyboardStrip _strip;
    private readonly KeyboardSurface _surface;
    private readonly DispatcherTimer _tick;

    public ControllerSession Session => _session;

    /// <summary>The header's close button.</summary>
    public event Action? CloseRequested;

    public ControllerView(ControllerSession session)
    {
        _session = session;
        Background = NotaPalette.SurfaceCard;
        ClipToBounds = true;

        _name = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Glyph { Kind = GlyphKind.Keyboard, Size = 16, Foreground = NotaPalette.TextSecondary },
                new TextBlock { Text = Loc.T("controller.title"), Classes = { "Title" }, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        _track = new Stepper(Loc.T("controller.previous_track"), Loc.T("controller.next_track"), session.Focus.StepTrack) { Width = 160 };
        AutomationProperties.SetName(_track, Loc.T("controller.track"));
        var close = Stepper.Arrow(GlyphKind.Close, Loc.T("controller.hide"), () => CloseRequested?.Invoke());
        Grid.SetColumn(_track, 2);
        Grid.SetColumn(close, 3);
        var header = new Border
        {
            Height = ControllerLayout.HeaderHeight, Background = NotaPalette.Panel, BorderBrush = NotaPalette.Seam, BorderThickness = new(0, 0, 0, 1),
            Child = new Grid { Margin = new(12, 0, 6, 0), ColumnSpacing = 6, ColumnDefinitions = new("Auto,*,Auto,Auto"), Children = { _name, _track, close } },
        };
        SetDock(header, Dock.Top);

        _surface = new KeyboardSurface(session);
        _strip = new KeyboardStrip(session, Sync);
        SetDock(_strip, Dock.Top);
        var keys = new Border
        {
            Margin = new(12, 6, 12, 12), Padding = new(6, 5, 6, 6), CornerRadius = NotaRadius.Group, Background = NotaPalette.DeviceSection,
            Child = new DockPanel { VerticalSpacing = 5, Children = { _strip, _surface } },
        };
        keys.BindResource(Border.BoxShadowProperty, "Shadow.Section");
        Children.Add(header);
        Children.Add(keys);

        _tick = new(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => { if (IsEffectivelyVisible) { session.Refresh(); Sync(); } }) { IsEnabled = false };
        SizeChanged += (_, e) => Arrange(e.NewSize);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _session.Changed += Sync;
        _tick.Start();
        Sync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _tick.Stop();
        _session.Changed -= Sync;
        base.OnDetachedFromVisualTree(e);
    }

    private void Arrange(Size size)
    {
        var plan = ControllerLayout.Plan(size.Width, size.Height, ControllerTab.Keys, hasPages: false, performAndPads: false);
        _name.IsVisible = size.Width >= NameFrom;
        _track.Width = size.Width < 480 ? 118 : 160;
        _strip.Fit(plan.Strip);
    }

    private void Sync()
    {
        _strip.Sync();
        var focus = _session.Focus;
        bool none = _session.Track is null;
        _track.Show(none ? Loc.T("controller.no_track") : _session.TrackName,
            none ? null : ArrangementView.TrackBrush(_session.ColourIndex), focus.CanStepTrack(-1), focus.CanStepTrack(+1));
        _surface.InvalidateVisual();
    }
}
