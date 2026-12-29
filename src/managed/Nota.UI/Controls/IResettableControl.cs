// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A control that can go back to its default value the way a double-click does (specs/138):
// lets one shared right-click menu offer "Reset to default" for every knob, slider and fader.

namespace Nota.UI;

internal interface IResettableControl
{
    /// <summary>Whether the control has a default to go back to now.</summary>
    bool CanReset { get; }

    /// <summary>Set the default through the control's own gesture path (one undo step).</summary>
    void ResetToDefault();
}
