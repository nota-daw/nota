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
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>An on/off switch that flips when pressed. Name it with AutomationProperties.Name, and call
/// <see cref="TakeKeyboard"/> where Tab should reach it.</summary>
public sealed class ToggleSwitch : Control
{
    /// <summary>Whether the switch is on.</summary>
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<ToggleSwitch, bool>(nameof(IsOn), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>The larger size, for a settings page.</summary>
    public static readonly StyledProperty<bool> IsLargeProperty = AvaloniaProperty.Register<ToggleSwitch, bool>(nameof(IsLarge));

    /// <summary>A switch outside a device card: on is light grey, not orange.</summary>
    public static readonly StyledProperty<bool> IsShellProperty = AvaloniaProperty.Register<ToggleSwitch, bool>(nameof(IsShell));

    private readonly SwitchTrack _track;
    private bool _spaceDown;

    /// <summary>The user flipped it; the argument is the new state.</summary>
    public event Action<bool>? Changed;

    /// <summary>The user is about to flip it.</summary>
    public event EventHandler? ChangeStarted;

    /// <summary>The user has flipped it.</summary>
    public event EventHandler? ChangeCompleted;

    /// <summary>A small switch for a device card, off.</summary>
    public ToggleSwitch() : this(false) { }

    internal ToggleSwitch(bool on, bool large = false, bool shell = false)
    {
        _track = new SwitchTrack(large, shell) { IsOn = on };
        if (on) IsOn = true;
        if (large) IsLarge = true;
        if (shell) IsShell = true;
        Width = _track.Width; Height = _track.Height;
        Cursor = new Cursor(StandardCursorType.Hand);
        LogicalChildren.Add(_track); VisualChildren.Add(_track);
    }

    /// <summary>Whether the switch is on. Setting it does not raise <see cref="Changed"/>.</summary>
    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    /// <summary>The larger size, for a settings page.</summary>
    public bool IsLarge { get => GetValue(IsLargeProperty); set => SetValue(IsLargeProperty, value); }

    /// <summary>A switch outside a device card: on is light grey, not orange.</summary>
    public bool IsShell { get => GetValue(IsShellProperty); set => SetValue(IsShellProperty, value); }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (_track is null) return;   // a default set by the base constructor
        if (change.Property == IsOnProperty)
        {
            if (_track.IsOn == IsOn) return;
            _track.IsOn = IsOn;
            (ControlAutomationPeer.FromElement(this) as Peer)?.StateChanged(IsOn);
        }
        else if (change.Property == IsShellProperty) _track.IsShell = IsShell;
        else if (change.Property == IsLargeProperty)
        {
            _track.IsLarge = IsLarge;
            Width = _track.Width; Height = _track.Height;
        }
    }

    /// <summary>Flip it as a click would (fires Changed) — for a row whose label is clickable too.</summary>
    public void Toggle()
    {
        ChangeStarted?.Invoke(this, EventArgs.Empty);
        SetCurrentValue(IsOnProperty, !IsOn);
        Changed?.Invoke(IsOn);
        ChangeCompleted?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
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

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !OwnsKey(e)) return;
        e.Handled = true;
        if (_spaceDown) return;   // held down: one press, one flip
        _spaceDown = true;
        Toggle();
    }

    /// <inheritdoc/>
    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) _spaceDown = false;
    }

    /// <inheritdoc/>
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _spaceDown = false;
    }

    /// <inheritdoc/>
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

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize) { _track.Arrange(new Rect(finalSize)); return finalSize; }
    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize) { _track.Measure(availableSize); return new Size(Width, Height); }
}
