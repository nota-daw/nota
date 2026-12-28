// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A self-toggling pill switch, first drawn for the Auto Filter card (mockup 2b).

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Nota.App;

// An on/off switch that owns its state and fires Changed — the same switch as SwitchTrack,
// for call sites that want a self-toggling control.
internal sealed class ToggleSwitch : Control
{
    private readonly SwitchTrack _track;
    private bool _spaceDown;
    public event Action<bool>? Changed;
    public ToggleSwitch(bool on, bool large = false, bool shell = false)
    {
        _track = new SwitchTrack(large, shell) { IsOn = on };
        Width = _track.Width; Height = _track.Height;
        Cursor = new Cursor(StandardCursorType.Hand);
        LogicalChildren.Add(_track); VisualChildren.Add(_track);
    }
    public bool IsOn
    {
        get => _track.IsOn;
        set
        {
            if (_track.IsOn == value) return;
            _track.IsOn = value;
            (ControlAutomationPeer.FromElement(this) as Peer)?.StateChanged(value);
        }
    }
    /// <summary>Flip it as a click would (fires Changed) — for a row whose label is clickable too.</summary>
    public void Toggle() { IsOn = !IsOn; Changed?.Invoke(IsOn); }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        // Left button only — right-click bubbles to the CV-modulate / MIDI Learn menu.
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Toggle(); e.Handled = true;
    }

    // ---- the keyboard, where a call site asks for it ----------------------------------------

    /// <summary>Let Tab reach the switch and Space flip it, with a ring while Tab has it.</summary>
    public void TakeKeyboard()
    {
        Focusable = true;
        FocusAdorner = new FuncTemplate<Control>(() => new Border
        {
            BorderBrush = NotaPalette.TextPrimary, BorderThickness = new Thickness(1.5), CornerRadius = NotaRadius.Field, Margin = new Thickness(-3),
        });
    }

    /// <summary>Space on a switch that Tab reached is the switch's; the window would play with it. One
    /// that was only clicked leaves Space as Play.</summary>
    internal static bool OwnsKey(KeyEventArgs e)
        => e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None && e.Source is ToggleSwitch s && s.Classes.Contains(":focus-visible");

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !OwnsKey(e)) return;
        e.Handled = true;
        if (_spaceDown) return;   // held down: one press, one flip
        _spaceDown = true;
        Toggle();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) _spaceDown = false;
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _spaceDown = false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    // What a screen reader is told: a switch, its name (AutomationProperties.Name) and its state.
    private sealed class Peer(ToggleSwitch owner) : ControlAutomationPeer(owner), IToggleProvider
    {
        public ToggleState ToggleState => State(owner.IsOn);
        public void Toggle() => owner.Toggle();
        public void StateChanged(bool on) => RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, State(!on), State(on));
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.CheckBox;
        private static ToggleState State(bool on) => on ? ToggleState.On : ToggleState.Off;
    }

    protected override Size ArrangeOverride(Size finalSize) { _track.Arrange(new Rect(finalSize)); return finalSize; }
    protected override Size MeasureOverride(Size availableSize) { _track.Measure(availableSize); return new Size(Width, Height); }
}
