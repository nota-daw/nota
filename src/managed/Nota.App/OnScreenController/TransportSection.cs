// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App.OnScreenController;

/// <summary>What a key of the controller shows: nothing, a choice that is on, or something running.</summary>
internal enum KeyLight { Off, On, Live }

/// <summary>A key: raised out of its section, or flat in the header.</summary>
internal sealed class ControllerKey : Button
{
    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>A raised key at rest: lighter than the section under it in every theme.</summary>
    public static readonly SolidColorBrush Rest = NotaPalette.Derived(() =>
        NotaPalette.SurfaceHover.Color.G > NotaPalette.DeviceSection.Color.G ? NotaPalette.SurfaceHover.Color : NotaPalette.SurfaceRaised.Color);

    private readonly Border _face;
    private readonly bool _flat, _record;
    private readonly Control _mark;
    private KeyLight _light;

    /// <param name="mark">Its icon or word.</param>
    /// <param name="record">Record's red, at rest and live.</param>
    public ControllerKey(Control mark, string name, Action click, bool flat = false, bool record = false)
    {
        (_mark, _flat, _record) = (mark, flat, record);
        Classes.Add("ghost");
        Padding = default;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        if (flat) Width = Height = NotaSize.Icon;
        else (Height, MinHeight) = (double.NaN, 0);   // it fills the place it is given
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.VerticalAlignment = VerticalAlignment.Center;
        _face = new Border { CornerRadius = flat ? NotaRadius.Group : NotaRadius.Cell, Child = mark };
        CornerRadius = _face.CornerRadius;
        if (!flat) _face.BindResource(Border.BoxShadowProperty, "Shadow.Lifted");
        Content = _face;
        AutomationProperties.SetName(this, name);
        Click += (_, _) => click();
        Paint();
    }

    public KeyLight Light
    {
        get => _light;
        set
        {
            if (_light == value) return;
            _light = value;
            AutomationProperties.SetHelpText(this, value == KeyLight.Off ? "" : Loc.T("controller.is_on"));
            Paint();
        }
    }

    private void Paint()
    {
        var live = _record ? NotaPalette.Record : NotaPalette.Accent;
        _face.Background = _light switch
        {
            KeyLight.Live => live,
            KeyLight.On => NotaPalette.AccentSoft,
            _ => _flat ? Brushes.Transparent : IsPointerOver ? NotaPalette.KnobCap : Rest,
        };
        IBrush ink = _light switch
        {
            KeyLight.Live => NotaPalette.InkOn(live),
            KeyLight.On => NotaPalette.AccentBright,
            _ when !IsEffectivelyEnabled => NotaPalette.TextDisabled,
            _ => _record ? NotaPalette.Record : _flat ? NotaPalette.TextSecondary : NotaPalette.TextStrong,
        };
        if (_mark is Glyph glyph) glyph.Foreground = ink;
        else if (_mark is TextBlock text) text.Foreground = ink;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if ((change.Property == IsPointerOverProperty || change.Property == IsEffectivelyEnabledProperty) && _face is not null) Paint();
    }
}

/// <summary>The controller's transport keys (specs/151 R14). Each does what the main window's
/// control does and shows the same state; there is no second transport.</summary>
internal sealed class ControllerTransport(TransportViewModel transport, Action<string> run)
{
    public TransportViewModel Model => transport;

    public ControllerKey Stop(bool flat = false) => Key(GlyphKind.Stop, 10, Loc.T("common.stop"), "transport.stop", () => transport.StopCommand.Execute(null), flat);
    public ControllerKey Play(bool flat = false) => Key(GlyphKind.Play, 12, Loc.T("controller.play"), "transport.playStop", () => transport.PlayCommand.Execute(null), flat);
    public ControllerKey Record(bool flat = false) => Key(GlyphKind.Record, 11, Loc.T("common.record"), "transport.record", () => transport.RecordOn = !transport.RecordOn, flat, record: true);
    public ControllerKey Loop() => Key(GlyphKind.Loop, 16, Loc.T("common.loop"), "transport.loop", () => transport.LoopOn = !transport.LoopOn);
    public ControllerKey Metronome() => Key(GlyphKind.Metronome, 16, Loc.T("common.metronome"), "transport.metronome", () => transport.MetronomeOn = !transport.MetronomeOn);
    public ControllerKey Undo() => Key(GlyphKind.Undo, 16, Loc.T("common.undo"), "edit.undo", () => run("edit.undo"));
    public ControllerKey Redo() => Key(GlyphKind.Redo, 16, Loc.T("commands.redo"), "edit.redo", () => run("edit.redo"));

    // On the press, as in the main window: a release lags the beat.
    public ControllerKey Tap()
    {
        var key = new ControllerKey(new TextBlock { Text = Loc.T("main.tap"), FontSize = NotaType.Body }, Loc.T("commands.tap_tempo"), () => run("transport.tapTempo")) { ClickMode = ClickMode.Press };
        Input.Keys.SetTip(key, Loc.T("main.tap_the_beat_to_set"), "transport.tapTempo");
        return key;
    }

    public KeyLight Playing => transport.IsPlaying ? KeyLight.Live : KeyLight.Off;
    public KeyLight Recording => transport.RecordOn ? KeyLight.Live : KeyLight.Off;
    public KeyLight Looping => transport.LoopOn ? KeyLight.On : KeyLight.Off;
    public KeyLight Clicking => transport.MetronomeOn ? KeyLight.On : KeyLight.Off;

    private static ControllerKey Key(GlyphKind kind, double size, string name, string action, Action click, bool flat = false, bool record = false)
    {
        var key = new ControllerKey(new Glyph { Kind = kind, Size = size }, name, click, flat, record);
        Input.Keys.SetTip(key, name, action);
        return key;
    }
}

/// <summary>Stop, play and record, wherever they stand: in the header or beside the display.</summary>
internal sealed class TransportTrio(ControllerTransport transport, bool flat)
{
    public ControllerKey Stop { get; } = transport.Stop(flat);
    public ControllerKey Play { get; } = transport.Play(flat);
    public ControllerKey Record { get; } = transport.Record(flat);
    public Control[] All => [Stop, Play, Record];

    public void Sync()
    {
        Play.Light = transport.Playing;
        Record.Light = transport.Recording;
    }
}

/// <summary>The transport section: position and tempo over eight keys.</summary>
internal sealed class TransportSection : Border
{
    private const double RowBelow = 130, RowFrom = 380;

    private readonly ControllerTransport _transport;
    private readonly TransportTrio _trio;
    private readonly ControllerKey _loop, _metronome;
    private readonly TextBlock _position, _unit;
    private readonly UniformGrid _keys = new() { ColumnSpacing = 5, RowSpacing = 5 };

    public TransportSection(ControllerTransport transport)
    {
        _transport = transport;
        _trio = new(transport, flat: false);
        _position = new TextBlock { Classes = { "Readout" }, FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
        _unit = Unit("");
        AutomationProperties.SetName(_position, Loc.T("controller.position"));
        var tempo = TempoField.Create(transport.Model, 15);
        tempo.Width = 54;
        AutomationProperties.SetName(tempo, Loc.T("controller.tempo"));
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, HorizontalAlignment = HorizontalAlignment.Right, Children = { tempo, Unit("BPM") } };
        ToolTip.SetTip(right, Loc.T("main.set_the_tempo_drag_or"));
        var header = new Panel
        {
            Height = 24, Margin = new Thickness(4, 0),
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _position, _unit } }, right },
        };
        DockPanel.SetDock(header, Dock.Top);
        _loop = transport.Loop();
        _metronome = transport.Metronome();
        _keys.Children.AddRange([.. _trio.All, _loop, _metronome, transport.Tap(), transport.Undo(), transport.Redo()]);
        Child = new DockPanel { VerticalSpacing = 5, Children = { header, _keys } };

        static TextBlock Unit(string text) => new() { Text = text, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
    }

    public void Fit(double width, double height)
    {
        bool row = height < RowBelow && width >= RowFrom;
        _keys.Columns = row ? 8 : 4;
        _keys.Rows = row ? 1 : 2;
    }

    public void Sync()
    {
        _position.Text = _transport.Model.PositionText;
        _unit.Text = _transport.Model.PositionUnitText;
        _trio.Sync();
        _loop.Light = _transport.Looping;
        _metronome.Light = _transport.Clicking;
    }
}
