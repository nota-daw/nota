// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What the custom device cards and editor work with (specs/127): the scripts, through the
// application's port, and the engine's custom devices. The composition root hands them in once
// the services exist; until then (a headless test) a card shows no parameters.

using System;
using Nota.Application;

namespace Nota.App.CustomDevices;

internal static class CustomDeviceUi
{
    private static Func<ICustomDeviceEditing?>? _editing;
    private static Func<Nota.Engine.CustomDevices?>? _engine;

    /// <summary>Called by the composition root: where the scripts and the engine's devices come from.</summary>
    public static void Use(Func<ICustomDeviceEditing?> editing, Func<Nota.Engine.CustomDevices?> engine)
    {
        _editing = editing;
        _engine = engine;
    }

    public static ICustomDeviceEditing? Editing => _editing?.Invoke();

    public static Nota.Engine.CustomDevices? Engine => _engine?.Invoke();
}
