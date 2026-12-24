// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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

    private static Func<ISavedDevices?>? _saved;
    private static Func<IToolSharing?>? _tools;

    /// <summary>Called by the composition root: where the scripts and the engine's devices come
    /// from, and the saved devices and tool sharing (specs/127 step 8).</summary>
    public static void Use(Func<ICustomDeviceEditing?> editing, Func<Nota.Engine.CustomDevices?> engine,
        Func<ISavedDevices?>? saved = null, Func<IToolSharing?>? tools = null)
    {
        _editing = editing;
        _engine = engine;
        _saved = saved;
        _tools = tools;
    }

    /// <summary>The saved custom devices (the browser's Patch section); null in a headless test.</summary>
    public static ISavedDevices? Saved => _saved?.Invoke();

    /// <summary>Sharing user tools; null in a headless test.</summary>
    public static IToolSharing? Tools => _tools?.Invoke();

    public static ICustomDeviceEditing? Editing => _editing?.Invoke();

    public static Nota.Engine.CustomDevices? Engine => _engine?.Invoke();
}
