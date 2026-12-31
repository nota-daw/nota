// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The presets of one device as its header field and the preset panel see them (specs/159). A device
// in a track's chain is DevicePresets, one in a rack chain is ChainPresets.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Presets;

namespace Nota.App.Presets;

internal interface IPresetSource
{
    /// <summary>Names the device's place, so a rebuilt header is known as the same field.</summary>
    string Slot { get; }

    /// <summary>False once another device, or none, sits there.</summary>
    bool IsAvailable { get; }

    /// <summary>The loaded preset's name; "" is Init.</summary>
    string Title { get; }

    /// <summary>Tells one loaded preset from another. An open panel asks again and again: no reading of files.</summary>
    string Holds => Title;

    /// <summary>The sound has changed since the preset was loaded.</summary>
    bool IsModified { get; }

    /// <summary>Whether <see cref="IsModified"/> can tell. A device in a rack chain does not know.</summary>
    bool TracksChanges => true;

    /// <summary>The device's own presets, Init included: what the ‹ › arrows walk.</summary>
    IReadOnlyList<PresetEntry> Listed { get; }

    /// <summary>The presets the user saved for this device.</summary>
    IReadOnlyList<PresetEntry> Saved();

    /// <summary>The user's favorites; null where there is no library (previews).</summary>
    UserPresets? User { get; }

    /// <summary>Opens the save dialog; null when this device can't be saved as a preset.</summary>
    Action? Save { get; }

    /// <summary>Reads again what the device holds, after an undo or an edit elsewhere.</summary>
    void Refresh();

    /// <summary>The loaded preset among these, or null.</summary>
    PresetEntry? Current(IReadOnlyList<PresetEntry> entries);

    /// <summary>Loads a preset. False, with the sound as it was, when it can't be.</summary>
    bool Apply(PresetEntry entry);

    /// <summary>The sound as it is now; null when it could not be brought back in full.</summary>
    IDeviceSnapshot? Snapshot();
    void Restore(IDeviceSnapshot sound);

    /// <summary>‹ ›: the next or previous of the device's own presets, round the ends. A sound that
    /// is none of them counts as Init.</summary>
    void Step(int direction)
    {
        var from = Current(Listed) ?? Listed.FirstOrDefault(e => e.Id.Length == 0);
        if (PresetList.Next(Listed, from, direction) is { } next) Apply(next);
    }
}
