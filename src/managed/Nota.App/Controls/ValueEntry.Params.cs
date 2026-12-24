// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Fields over engine parameters for the graph controls of device cards (specs/035): the
// owner knows the parameter and its read-out, the graph knows where its handles are.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

namespace Nota.App;

internal static partial class ValueEntry
{
    /// <summary>An instrument parameter (index <paramref name="pi"/>, id <paramref name="id"/>).</summary>
    public static ValueField InstrumentParam(InstrumentCardEditing edit, int pi, string id, string name, Func<double, string> text, Action? after = null)
        => new(name, () => edit.Get(pi), text, v => edit.Set(pi, (float)Math.Clamp(v, 0, 1)),
            () => edit.Begin(id),
            () => edit.End(id),
            edit.Default(pi)) { After = after };

    /// <summary>A graph that is one handle all over (a drag anywhere moves it): ⌥-click anywhere
    /// types <paramref name="fields"/>, in order; the box sits at the top middle.</summary>
    public static void AttachAll(Control view, params ValueField[] fields)
        => AttachHost(view, new Whole(view, fields));

    private sealed class Whole(Control view, IReadOnlyList<ValueField> fields) : IValueEntryHost
    {
        public IReadOnlyList<ValueField>? FieldsAt(Point p) => fields;
        public Rect AnchorOf(ValueField field) => Near(new Point(view.Bounds.Width / 2, 0), view.Bounds.Size);
        public IReadOnlyList<ValueField> AllFields => fields;
    }
}
