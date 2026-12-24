// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a control hands to ValueEntry so its value can be typed (specs/035-typed-value-entry):
// a ValueField per typeable value, and — for controls with several handles (graphs,
// envelopes, matrices) — an IValueEntryHost that says which fields sit under the pointer.

using System;
using System.Collections.Generic;
using Avalonia;

namespace Nota.App;

/// <summary>One typeable value. Positions are normalised 0..1; the owner maps them to the parameter.</summary>
/// <param name="Name">Shown in the menu header ("Cutoff").</param>
/// <param name="Get">The current position.</param>
/// <param name="TextAt">The read-out at a position — pure: it formats, it never writes the engine
/// (unless <see cref="Probes"/> says otherwise).</param>
/// <param name="Set">Writes a position through the same setter a drag uses.</param>
/// <param name="Begin">Opens the gesture (automation write / undo step).</param>
/// <param name="End">Closes it.</param>
/// <param name="Default">The 0..1 position of the default; null = no reset.</param>
internal sealed record ValueField(string Name, Func<double> Get, Func<double, string> TextAt, Action<double> Set,
    Action? Begin = null, Action? End = null, double? Default = null)
{
    /// <summary>Resets by action instead of by position (a slider row's own reset).</summary>
    public Action? Reset { get; init; }
    /// <summary>Removes instead of resetting (a matrix route, a cable): double-click and the menu's Clear.</summary>
    public Action? Clear { get; init; }
    /// <summary>Repaints the owner after a commit or a reset.</summary>
    public Action? After { get; init; }
    /// <summary>Reads the name when the menu opens, for a control whose parameter follows a tab
    /// (Compressor's second fader: Makeup, or SC gain on the Sidechain tab); <see cref="Name"/> without it.</summary>
    public Func<string>? NameNow { get; init; }
    /// <summary><see cref="TextAt"/> reads back through <see cref="Set"/> (legacy rows, plug-in
    /// parameters whose text is only readable at the current value); the position is restored
    /// before the gesture opens.</summary>
    public bool Probes { get; init; }
    /// <summary>False: only the menu's Reset to default resets this value; a double-click on the
    /// handle leaves it (the Stereo Map's volume — a double-click centres the pan).</summary>
    public bool ResetOnDoubleClick { get; init; } = true;

    /// <summary>Reads the default when it is needed, for an owner whose default moves (a knob whose
    /// reset value follows a mode); <see cref="Default"/> is used without it.</summary>
    public Func<double?>? DefaultNow { get; init; }
    /// <summary>The default in effect now.</summary>
    public double? CurrentDefault => DefaultNow is { } now ? now() : Default;

    public Action<string>? CommitPlainText { get; init; }

    /// <summary>Reads the typed text itself, for a value no position can say (several at once, a
    /// "+2" that shifts them). Not called for text left as it was.</summary>
    public Action<string>? CommitTyped { get; init; }

    public bool CanReset => Reset is not null || CurrentDefault is not null;

    /// <summary>⌥-click on the control itself resets instead of typing (the faders whose ⌥-click
    /// reset before typed entry came: Compressor Thresh / Makeup, EQ-3's band faders and Output).
    /// Typing stays on a double-click of the read-out and the right-click menu.</summary>
    public bool AltResets { get; init; }
}

/// <summary>A control with several typeable handles: double-click / ⌥-click / right-click ask it
/// which fields sit under the pointer.</summary>
internal interface IValueEntryHost
{
    /// <summary>The fields of the handle at <paramref name="p"/>, in Tab order; null = not on a
    /// handle, so the event passes through to the control (an empty-space double-click keeps
    /// its meaning).</summary>
    IReadOnlyList<ValueField>? FieldsAt(Point p);

    /// <summary>Where the box sits for <paramref name="field"/>, in the host's coordinates.</summary>
    Rect AnchorOf(ValueField field);

    /// <summary>Every field, in order, for the Tab chain.</summary>
    IReadOnlyList<ValueField> AllFields { get; }
}

/// <summary>A graph with handles that set parameter values: it says which handle is under the
/// pointer and where it sits; the owner, which knows the parameters, supplies the fields
/// (<see cref="ValueEntry.AttachHandles"/>).</summary>
internal interface IValueHandles
{
    /// <summary>The handle at <paramref name="p"/> (an index into the owner's field lists), or −1.</summary>
    int HandleAt(Point p);

    /// <summary>Where handle <paramref name="handle"/> sits, in the control's coordinates.</summary>
    Rect HandleRect(int handle);
}
