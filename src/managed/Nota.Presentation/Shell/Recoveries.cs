// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation.Shell;

/// <summary>Where a launch offers back the work of a session that didn't end cleanly.</summary>
public enum RecoveryOffer
{
    /// <summary>Nothing is offered: there is no snapshot, and the launcher is off.</summary>
    None,
    /// <summary>The welcome launcher opens and carries the offer as a banner, when there is one.</summary>
    Welcome,
    /// <summary>The launcher is off, so a modal Recover / Discard dialog asks instead.</summary>
    Dialog,
}

/// <summary>Crash-recovery decisions, apart from the windows that show them (#1247, 016).</summary>
public static class Recoveries
{
    /// <summary>The welcome launcher is the single entry point on startup and carries the offer.
    /// With the launcher switched off, a pending snapshot still gets its own dialog.</summary>
    public static RecoveryOffer AtLaunch(bool welcomeOnStartup, bool pending)
        => welcomeOnStartup ? RecoveryOffer.Welcome
            : pending ? RecoveryOffer.Dialog
            : RecoveryOffer.None;
}
