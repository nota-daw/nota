// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application;

/// <summary>A user tool or script as the sharing side sees it: its id and name.</summary>
public interface ISharedTool
{
    Guid Id { get; }
    string Name { get; }
}

/// <summary>Sharing user tools (specs/127 US9): one tool to one .notatool file and back, and
/// the choice a project's copy offers when the library has other text (FR-031, FR-032).</summary>
public interface IToolSharing
{
    /// <summary>A tool file's extension, with its dot.</summary>
    string ToolFileExtension { get; }

    /// <summary>Write a tool to a tool file; the error, or null.</summary>
    string? ExportTool(Guid id, string path);

    /// <summary>Read a tool file into the library (off until allowed); the tool, or why it is refused.</summary>
    (ISharedTool? Tool, string? Error) ImportTool(string path);

    /// <summary>True when a project tool's library copy has other text.</summary>
    bool LibraryDiffers(Guid id);

    /// <summary>Update library: the project's text replaces the library copy's.</summary>
    void UpdateLibrary(Guid id);

    /// <summary>Update project: the library copy's text replaces the project's.</summary>
    void UpdateProject(Guid id);
}
