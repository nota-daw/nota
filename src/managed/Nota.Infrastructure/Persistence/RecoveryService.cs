// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// M7-7: crash recovery. A session marker is written at launch and cleared on a
// clean quit; if it survives to the next launch the previous session crashed.
// Meanwhile the app periodically autosaves a recovery snapshot (a full .nota
// bundle) here, but only when the project actually changed (manifest diff), so
// idle sessions cost no disk churn. On a detected crash the app offers to
// restore the snapshot. Reuses ProjectService for all serialization; no engine
// changes. Lives in Nota.Interop so it is unit-testable without the UI.

using System;
using System.IO;
using System.Text.Json;
using Nota.Engine;

namespace Nota.Infrastructure;

public sealed class RecoveryService : IRecoveryStore
{
    private sealed class Meta
    {
        public string? OriginalPath { get; set; }
        public string SavedAt { get; set; } = "";
    }

    private static readonly JsonSerializerOptions MetaOpts = new() { WriteIndented = true };

    private readonly ProjectStore? _project;
    private readonly AudioIo? _audio;
    private readonly string _dir;      // recovery folder
    private readonly string _bundle;   // recovery/project.nota
    private readonly string _meta;     // recovery/meta.json
    private readonly string _marker;   // recovery/session.active

    private string? _lastManifest;     // last autosaved manifest JSON (in-memory diff)
    private string? _lastOrigin;       // the bundle path written with it

    /// <summary>Uses the default app-support recovery folder, or an override (tests).</summary>
    public RecoveryService(ProjectStore project, AudioIo audio) : this()
    {
        _project = project;
        _audio = audio;
    }

    public RecoveryService(string? recoveryDir = null)
    {
        _dir = recoveryDir ?? NotaPaths.SubDir("recovery");
        _bundle = Path.Combine(_dir, "project.nota");
        _meta = Path.Combine(_dir, "meta.json");
        _marker = Path.Combine(_dir, "session.active");
    }

    /// <summary>True if the previous session left a marker behind (i.e. did not exit
    /// cleanly). Call BEFORE <see cref="BeginSession"/>.</summary>
    public bool CrashDetected() => File.Exists(_marker);

    /// <summary>The recoverable snapshot if a crash was detected and a snapshot exists.</summary>
    public RecoveryInfo? PendingRecovery()
    {
        if (!CrashDetected()) return null;
        if (!File.Exists(Path.Combine(_bundle, ProjectService.ManifestName))) return null;
        Meta? meta = null;
        try { if (File.Exists(_meta)) meta = JsonSerializer.Deserialize<Meta>(File.ReadAllText(_meta)); }
        catch { /* missing/corrupt meta -> treat as unknown origin */ }
        return new RecoveryInfo(_bundle, meta?.OriginalPath, meta?.SavedAt ?? "");
    }

    /// <summary>Marks this session as running. Call once at launch after the crash check.</summary>
    public void BeginSession()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(_marker, DateTime.Now.ToString("o"));
    }

    /// <summary>Clears the marker on a clean shutdown so the next launch offers nothing.</summary>
    public void EndSessionClean()
    {
        try { if (File.Exists(_marker)) File.Delete(_marker); } catch { /* best-effort */ }
    }

    /// <summary>Removes the recovery snapshot (after the user restores or discards it).</summary>
    public void ClearRecovery()
    {
        try { if (Directory.Exists(_bundle)) Directory.Delete(_bundle, true); } catch { }
        try { if (File.Exists(_meta)) File.Delete(_meta); } catch { }
        _lastManifest = null;
        _lastOrigin = null;
    }

    /// <summary>Autosaves the snapshot if the project changed since the last autosave. A Save As
    /// alone rewrites only where the snapshot came from, so a restore saves there (#1036).
    /// Returns true if a write happened. <paramref name="originalPath"/> is the real
    /// bundle path (null if the session was never saved).</summary>
    public bool Autosave(ProjectDocument doc, AudioIo audio, string? originalPath)
    {
        string manifest = ProjectService.SerializeManifest(doc);
        bool changed = manifest != _lastManifest;
        if (!changed && originalPath == _lastOrigin) return false; // unchanged since last snapshot
        if (changed) ProjectService.Save(doc, _bundle, audio);
        var meta = new Meta { OriginalPath = originalPath, SavedAt = DateTime.Now.ToString("o") };
        File.WriteAllText(_meta, JsonSerializer.Serialize(meta, MetaOpts));
        _lastManifest = manifest;
        _lastOrigin = originalPath;
        return true;
    }

    void IRecoveryStore.Autosave(TransportState transport, string? originalPath)
    {
        if (_project is null || _audio is null) throw new InvalidOperationException("Recovery is not bound to a project.");
        Autosave(_project.CaptureRecovery(transport), _audio, originalPath);
    }
}
