// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Preferences;

using Nota.Application;

/// <summary>Only accepted colours reach the live theme. Escape restores the opening accent.</summary>
public sealed class AccentPreview(AccentChoice before, Action<AccentChoice> apply)
{
    private AccentChoice? _accepted;
    public uint? Accepted => _accepted?.Custom;

    public void Accept(AccentChoice choice)
    {
        _accepted = choice;
        apply(choice);
    }

    public void Close(bool cancelled, Action<AccentChoice> save)
    {
        if (cancelled || _accepted is null) { apply(before); return; }
        save(_accepted);
        apply(_accepted);
    }
}
