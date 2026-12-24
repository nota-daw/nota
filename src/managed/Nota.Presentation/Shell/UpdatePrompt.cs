// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Shell;

/// <summary>What Help ▸ Check for updates… tells the user once the check is back.</summary>
public enum UpdatePrompt
{
    /// <summary>GitHub couldn't be reached.</summary>
    CouldNotCheck,
    /// <summary>This is the latest release.</summary>
    UpToDate,
    /// <summary>A newer release is downloading: its progress is in the status bar already.</summary>
    Downloading,
    /// <summary>A newer release is downloaded: restart now or later.</summary>
    ReadyToInstall,
    /// <summary>A newer release is out: update (or download) now or later.</summary>
    Available,
}

/// <summary>What the user's answer to an update prompt does.</summary>
public enum UpdateAnswer
{
    /// <summary>Nothing: the window and its project stay as they are.</summary>
    Nothing,
    /// <summary>Quit through the usual close, which asks about unsaved changes, and start the new version.</summary>
    Restart,
    /// <summary>Download the release (or open its page where Nota can't replace itself).</summary>
    Download,
}

/// <summary>The update decisions behind the check's dialogs, apart from showing them.</summary>
public static class UpdatePrompts
{
    /// <summary>The prompt for a check that returned <paramref name="found"/> (null when it
    /// failed), given whether a release is known and whether it is downloading or downloaded.</summary>
    public static UpdatePrompt After(bool? found, bool hasRelease, bool downloading, bool ready) =>
        found is null ? UpdatePrompt.CouldNotCheck
        : found == false || !hasRelease ? UpdatePrompt.UpToDate
        : downloading ? UpdatePrompt.Downloading
        : ready ? UpdatePrompt.ReadyToInstall
        : UpdatePrompt.Available;

    /// <summary>What answering <paramref name="prompt"/> does. Only accepting acts: "Later", or
    /// closing the dialog, leaves the window and project open.</summary>
    public static UpdateAnswer Answer(UpdatePrompt prompt, bool accepted) => !accepted ? UpdateAnswer.Nothing : prompt switch
    {
        UpdatePrompt.ReadyToInstall => UpdateAnswer.Restart,
        UpdatePrompt.Available => UpdateAnswer.Download,
        _ => UpdateAnswer.Nothing,
    };
}
