// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Presentation;
using Nota.Application.Localization;

namespace Nota.App;

public partial class MainWindow
{
    private async void OnImportClicked(object? sender, RoutedEventArgs e) => await DoImportAsync();

    private async Task DoImportAsync()
    {
        if (_vm is null) return;
        // Bring the app to the front first: if it isn't the active application when the
        // native file panel opens (common under `dotnet run` / launched from an IDE), the
        // panel can appear unfocused and refuse clicks. Activating makes the window key.
        Activate();
        var files = await this.PickFilesAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("main.files.import_audio"),
            AllowMultiple = false,
            SuggestedStartLocation = await FolderAsync(_importFolder ?? _vm.Settings.ResolvedSamplesFolder()),
            FileTypeFilter = new[]
            {
                new FilePickerFileType(Loc.T("common.audio")) { Patterns = new[] { "*.wav", "*.flac", "*.mp3" } }
            }
        });

        if (files.Count == 0) return;
        var path = files[0].TryGetLocalPath();
        if (path is null) { _vm.StatusText = Loc.T("main.files.unsupported_file_location"); return; }
        _importFolder = System.IO.Path.GetDirectoryName(path);

        await ImportAudioInBackgroundAsync(path, -1, 0.0);
    }

    // --- Export master to WAV (M6-4) ---------------------------------------

    private async Task DoExportAsync()
    {
        if (_vm is null) return;
        _editorRoll?.SettlePlacement();   // render what the user sees once the notes are let go

        double endBeats = ProjectEndBeats();
        if (endBeats <= 0.0)
        {
            _vm.StatusText = Loc.T("main.files.nothing_to_export_the_arrangement");
            return;
        }

        double bpm = (double)_vm.Transport.Bpm;
        // The transport's loop region; with none set yet, the first four bars (as Loop on uses).
        double loopStart = Engine.LoopStart, loopEnd = Engine.LoopEnd;
        if (loopEnd <= loopStart) (loopStart, loopEnd) = (0, 4 * 4);
        var opts = await new ExportWindow(endBeats, loopStart, loopEnd, bpm).ShowDialog<ExportOptions?>(this);
        if (opts is null) return;

        Activate(); // keep the native panel focused (see DoImportAsync)
        // Stems bounce one file per track into a folder; the master bounce writes
        // one file. The picker follows the chosen format.
        string ext = opts.Format switch { ExportFormat.Flac => "flac", ExportFormat.Mp3 => "mp3", _ => "wav" };
        string? path;
        if (opts.Stems)
        {
            var folders = await this.PickFoldersAsync(new FolderPickerOpenOptions
            {
                Title = Loc.T("main.files.export_stems_to_folder"), AllowMultiple = false,
            });
            path = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        }
        else
        {
            var file = await this.PickSaveFileAsync(new FilePickerSaveOptions
            {
                Title = Loc.F("main.files.export_master_to", ext.ToUpperInvariant()),
                DefaultExtension = ext,
                SuggestedFileName = $"Nota Export.{ext}",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType(Loc.F("main.files.audio", ext.ToUpperInvariant())) { Patterns = new[] { $"*.{ext}" } }
                },
            });
            path = file?.TryGetLocalPath();
        }
        if (path is null) return;

        // Stop the audio backend and suspend the UI clock so the render thread
        // has exclusive engine access (see MainWindowViewModel.SuspendEnginePolling).
        // A modal progress dialog blocks the UI for the bounce and shows its progress.
        string noun = opts.Stems ? "stems" : "master";
        if (!await _vm.TryBeginRenderAsync()) return;   // another render holds the engine; this one settles plug-in loads first (specs/113)
        try
        {
            var request = new ExportRequest(
                path, opts.RangeBeats + opts.TailBeats, bpm, opts.SampleRate, opts.Depth,
                RestoreLoop: _vm.Transport.LoopOn, RestoreMetronome: _vm.Transport.MetronomeOn,
                Normalize: opts.Normalize, Dither: opts.Dither,
                Format: opts.Format, Mp3BitrateKbps: opts.BitrateKbps, StartBeats: opts.StartBeats);
            await RunBlockingAsync(Loc.T("main.files.export"), opts.Stems ? Loc.T("main.files.exporting_stems") : Loc.T("main.files.exporting"), async prog =>
            {
                var frac = new Progress<double>(f =>
                    prog.Report(ProgressReport.At(f, Loc.F("main.files.exporting_n", noun, f * 100))));
                if (opts.Stems)
                {
                    int count = await Task.Run(() => _exporter.ExportStems(Engine, request, frac));
                    _vm.StatusText = Loc.F("common.pattern_n", Loc.Plural("main.files.exported_stems", count), System.IO.Path.GetFileName(path));
                }
                else
                {
                    await Task.Run(() => _exporter.ExportMaster(Engine, request, frac));
                    _vm.StatusText = Loc.F("main.files.exported", System.IO.Path.GetFileName(path));
                }
            });
        }
        catch (Exception ex)
        {
            _vm.StatusText = Loc.F("main.files.export_failed", ex.Message);
        }
        finally
        {
            _vm.EndRender();
        }
    }

    /// <summary>Last clip end across all tracks, in beats (0 if the arrangement is empty).</summary>
    private double ProjectEndBeats()
    {
        double end = 0.0;
        int tracks = Engine.TrackCount;
        for (int i = 0; i < tracks; i++)
        {
            if (!Engine.TryGetTrackInfo(i, out var t)) continue;
            for (int c = 0; c < t.ClipCount; c++)
                if (Engine.TryGetClipInfo(t.Id, c, out var clip))
                    end = Math.Max(end, clip.StartBeat + clip.LengthBeats);
        }
        return end;
    }

    // --- project save / open (M7-6a) ---------------------------------------

    // Folder holding the currently-open `.nota` bundle (null = never saved).
    private string? _projectPath;

    /// <summary>Reflect the open project in the window + title-bar caption
    /// ("Nota — Untitled" until the bundle is named).</summary>
    private void UpdateWindowTitle()
    {
        string title = Loc.F("main.files.nota", ProjectDisplayName());
        Title = title;
        // macOS: the frameless header's caption is the project's name; the OS window title keeps
        // the app too, for the Dock and window switcher. Windows: the caption is the window title
        // itself, "Nota — My song" — with the menu row gone it is where the app is named (#518).
        // (Linux shows the native frame, whose title is Title.)
        DocTitleText.Text = OperatingSystem.IsWindows() ? title : ProjectDisplayName();
    }

    /// <summary>A crash-recovery snapshot to offer on open (set by App at launch). M7-7.</summary>
    public RecoveryInfo? PendingRecovery { get; init; }

    private void OnMenuNew(object? sender, EventArgs e) => _ = DoNewAsync();

    private async Task DoNewAsync()
    {
        if (_vm is null) return;
        if (!await ConfirmLeaveChangesAsync(Loc.T("common.new_project"),
                Loc.T("main.files.save_your_changes_before_starting"))) return;
        await StopAssistantEditsAsync();
        StartUntitledProject(name: null, bpm: 120, keyCode: -1);
        Nota.Infrastructure.ProjectTemplate.ApplyDefault(Engine);   // instrument, audio, Reverb + Delay returns
        ShowStartedProject();
        _vm.StatusText = Loc.T("main.files.new_project");
    }

    private void OnMenuOpenDemo(object? sender, EventArgs e) => _ = DoOpenDemoAsync();

    /// <summary>Help → Open demo project and the start window (#124): the demo song, built from
    /// Nota's own instruments and kits, opens as an untitled project named after the song —
    /// unmodified, nothing to undo, and saving it asks where.</summary>
    private async Task DoOpenDemoAsync()
    {
        if (_vm is null) return;
        if (!await ConfirmLeaveChangesAsync(Loc.T("common.open_demo_project"),
                Loc.T("main.files.save_your_changes_before_opening"))) return;
        await StopAssistantEditsAsync();
        var demo = Nota.Infrastructure.DemoProject.Name;
        StartUntitledProject(demo, (decimal)Nota.Infrastructure.DemoProject.Bpm, Nota.Infrastructure.DemoProject.KeyCode);
        string warning = Nota.Infrastructure.DemoProject.Apply(Engine, _factory, _kits);
        ShowStartedProject();
        _vm.StatusText = warning.Length == 0
            ? Loc.F("main.files.opened_demo", demo)
            : Loc.F("main.files.opened_demo_with_warning", demo, warning);
    }

    // What the window title calls an untitled project until it is saved (the demo song's
    // name); null = "Untitled". Saving names the project after its bundle instead.
    private string? _untitledName;

    /// <summary>A fresh engine and transport for File → New or the demo song: an empty,
    /// untitled project at <paramref name="bpm"/> in 4/4, before its content is built.</summary>
    private void StartUntitledProject(string? name, decimal bpm, int keyCode)
    {
        _links.Clear();    // no live-freeze links (cleared first: stale ids must not hit the new graph)
        Engine.Reset();
        // Reset transport to defaults (these setters drive the engine + UI).
        _vm!.Transport.Bpm = bpm;
        _vm.Transport.MasterVolume = 1.0;
        _vm.Transport.MetronomeOn = false;
        _vm.Transport.LoopOn = false;
        Engine.SetLoop(false, 0, 0);   // nor the old project's loop region
        _vm.Transport.SyncLoop();
        _vm.Transport.TimeSigNumerator = 4;
        _vm.Transport.TimeSigDenominator = 4;
        _vm.Transport.KeyCode = keyCode;
        _panLawLegacy = false;     // new projects use the Stereo pan law (set by the template)
        _projectPath = null;
        _untitledName = name;
        _projects.ForgetProject();   // no uid until its first save (specs/124 R8)
        _vm.Browser.OpenProjectPath = null;
        _learn?.Clear();   // start with a clean MIDI-map for the new project
        _devicePages?.LoadProject(null);   // a new project has no pages of its own
        _controllers?.Overrides?.LoadProject(null, _controllers.TrackIdAt);   // …nor rebinds (Story 7)
        Timeline.ResetTrackView();  // …at the default track sizes
        _patternRows.Reset();       // …with no Pattern rows remembered
    }

    // The content is built: show it as an unmodified project with no history yet.
    private void ShowStartedProject()
    {
        RefreshAfterLoad();
        UpdateWindowTitle();
        MarkProjectClean();
        AssistantProjectChanged();   // a new project: its own chats
        HistoryChanged?.Invoke();   // a new project has no history yet
    }

    // The file panels start where their files live (#309): projects in the Projects folder from
    // Preferences, audio in the folder last imported from (the Samples folder at first). Left
    // alone, macOS opens every panel in the folder any of them used last.
    private string? _importFolder;

    private async Task<IStorageFolder?> FolderAsync(string dir)
    {
        try { return System.IO.Directory.Exists(dir) ? await StorageProvider.TryGetFolderFromPathAsync(dir) : null; }
        catch { return null; }   // a provider without paths (or a stale folder): the OS default
    }

    private void OnMenuOpen(object? sender, EventArgs e) => _ = DoOpenAsync();
    private void OnMenuSave(object? sender, EventArgs e) => _ = DoSaveAsync(saveAs: false);
    private void OnMenuSaveAs(object? sender, EventArgs e) => _ = DoSaveAsync(saveAs: true);
    private void OnMenuSaveVersion(object? sender, EventArgs e) => _ = SaveVersionWithNoteAsync();

    private async Task DoOpenAsync()
    {
        if (_vm is null) return;
        Activate(); // keep the native panel focused (see DoImportAsync)
        var folders = await this.PickFoldersAsync(new FolderPickerOpenOptions
        {
            Title = Loc.T("main.files.open_nota_project_nota_folder"),
            AllowMultiple = false,
            SuggestedStartLocation = await FolderAsync(_vm.Settings.ResolvedProjectsFolder()),   // #309
        });
        if (folders.Count == 0) return;
        var dir = folders[0].TryGetLocalPath();
        if (dir is null) { _vm.StatusText = Loc.T("main.files.unsupported_project_location"); return; }
        if (!await ConfirmLeaveChangesAsync(Loc.T("main.files.open_project"),
                Loc.T("main.files.save_your_changes_before_opening"))) return;
        await OpenProjectAsync(dir);
    }

    // Open another project from the browser, after the unsaved-changes prompt.
    private async Task OpenProjectConfirmedAsync(string dir)
    {
        if (!await ConfirmLeaveChangesAsync(Loc.T("main.files.open_project"),
                Loc.T("main.files.save_your_changes_before_opening"))) return;
        await OpenProjectAsync(dir);
    }

    // Bumped on every load so a warp-cache build from a previous open bows out if the user
    // opens another project before it finished (both loops run on the UI thread).
    private int _warpBuildGen;

    // The open project predates the pan law (specs/006): only drives the Mixer's OLDER PROJECT
    // badge and is saved back as is.
    private bool _panLawLegacy;

    /// <summary>Loads a .nota bundle and applies it to the engine (menu + browser). M7-4b.</summary>
    private async Task<bool> OpenProjectAsync(string dir)
    {
        if (_vm is null) return false;
        await StopAssistantEditsAsync();
        _warpBuildGen++;
        Engine.StopPreview();
        try
        {
            // Defer the (heavy) warp-clip stretching so applying the project is fast — the
            // arrangement appears at once and the caches then fill in the background below.
            Engine.SetDeferWarpBuild(true);
            ProjectLoadResult result;
            try { result = _projects.Load(Engine, dir); }
            finally { Engine.SetDeferWarpBuild(false); }
            _links.Clear();   // the old project's live-freeze ids mean nothing in the loaded graph
            // Load resets the engine but leaves transport; restore it via the VM.
            _vm.Transport.RestoreBpm(result.Transport.Bpm);
            _vm.Transport.MasterVolume = result.Transport.MasterVolume;
            _vm.Transport.MetronomeOn = result.Transport.MetronomeOn;
            _vm.Transport.SyncLoop();   // the loop (on/off and its region) came with the project (#455)
            if (result.Transport.LoopOn && !Engine.LoopEnabled)
                _vm.Transport.LoopOn = true;   // an older file saved no region: Loop on picks its default
            _vm.Transport.TimeSigNumerator = result.Transport.TimeSigNumerator;
            _vm.Transport.TimeSigDenominator = result.Transport.TimeSigDenominator;
            _vm.Transport.KeyCode = result.Transport.Key;
            _panLawLegacy = result.Transport.PanLawLegacy;
            _projectPath = dir;
            _untitledName = null;
            _learn?.LoadMappings(dir);   // MIDI-learn mappings ride in the bundle sidecar
            _devicePages?.LoadProject(dir);   // the project's copy of edited controller pages (specs/051)
            _controllers?.Overrides?.LoadProject(dir, _controllers.TrackIdAt);   // its controller rebinds (Story 7)
            _modular?.LoadLayout(dir);   // modular-editor node/island positions (sidecar)
            Timeline.LoadTrackView(dir); // track heights + track-list width (sidecar)
            _patternRows.Load(dir, TrackIdAt);   // Pattern rows, names and resolutions (sidecar, specs/123)
            LoadFreezeLinks(dir);        // live-freeze links (v1.1) — re-sleep linked sources
            RecordRecentProject(dir);    // surface it on the welcome screen next launch
            RefreshAfterLoad();
            UpdateWindowTitle();
            MarkProjectClean();
            HistoryChanged?.Invoke();    // the History tab shows this project's versions
            AssistantProjectChanged();   // the project's chats (specs/124)
            var warnings = result.Warnings;
            App.Services.GetRequiredService<ILogSink>()
                .Info($"Opened project '{System.IO.Path.GetFileName(dir)}' · {warnings.Count} warning(s)");
            _vm.StatusText = warnings.Count == 0
                ? Loc.F("main.files.opened", System.IO.Path.GetFileName(dir))
                : Loc.F("main.files.opened_item_s_downgraded", System.IO.Path.GetFileName(dir), warnings.Count, warnings[0]);
            if (result.TempoClamped) _vm.StatusText = Loc.T("project.tempo_clamped");   // specs/099, once: saving drops it
            _ = BuildWarpCachesAsync();   // fill the deferred warp caches in the background
            _ = OfferMissingPluginsAsync(dir, result.MissingPlugins);
            return true;
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogSink>().Error("Open project failed", ex);
            _vm.StatusText = Loc.F("main.files.open_failed", ex.Message);
            return false;
        }
    }

    // Fill the warp-clip caches deferred during load, on the engine's worker thread, so the
    // status-bar strip advances and the app stays responsive. Warped clips are silent until
    // their cache lands (a few seconds for a big project); everything else plays immediately.
    private async Task BuildWarpCachesAsync()
    {
        if (_vm is null) return;
        int gen = _warpBuildGen;
        long total = Engine.WarpBuildRemaining;
        if (total <= 0) return;
        await RunBackgroundAsync(Loc.T("main.files.preparing_warped_clips"), async prog =>
        {
            // The stretch runs on the engine's worker thread; the UI only polls + installs.
            await PollWarpBuildAsync(() => gen == _warpBuildGen, remaining =>   // bail if another project opened
            {
                double frac = Math.Clamp(1.0 - (double)remaining / total, 0.0, 1.0);
                prog.Report(ProgressReport.At(frac, Loc.F("main.files.preparing_warped_clips_n", frac * 100)));
            });
        });
    }

    /// <summary>Saves the project (prompting for a location when unnamed or Save As) and
    /// records a version in its history, with <paramref name="note"/> if given.
    /// Returns true only if the bundle was actually written.</summary>
    private async Task<bool> DoSaveAsync(bool saveAs, string? note = null)
    {
        if (_vm is null) return false;
        // Notes still being placed in the piano roll overwrite what they cover now, so a saved
        // project never keeps them stacked (specs/007-midi-note-editing).
        _editorRoll?.SettlePlacement();

        string? dir = _projectPath;
        if (saveAs || dir is null)
        {
            // An untitled project that has a name (the demo song) suggests it as the file name.
            dir = await PickProjectPathAsync(Loc.T("main.files.save_nota_project"),
                _untitledName is { } named ? named + ".nota" : "Untitled.nota");
            if (dir is null) return false;
        }

        string? previousPath = _projectPath;
        try
        {
            // Save As over another project replaces it — its history goes with it.
            if (previousPath is null || !SamePath(previousPath, dir)) DropReplacedHistory(dir);
            var warnings = _projects.Save(Engine, TransportSnapshot(), dir);
            _learn?.SaveMappings(dir);   // MIDI-learn mappings ride in the bundle sidecar
            _devicePages?.SaveProject(dir, Nota.Application.Controllers.FocusedDevice.TypeKeysIn(Engine));   // FR-018a
            _controllers?.Overrides?.SaveProject(dir, _controllers.TrackIndexOf);   // FR-034
            _modular?.SaveLayout(dir);   // modular-editor node/island positions (sidecar)
            Timeline.SaveTrackView(dir); // track heights + track-list width (sidecar)
            _patternRows.Save(dir, TrackIndexOf);   // Pattern rows, names and resolutions (sidecar, specs/123)
            SaveFreezeLinks(dir);        // live-freeze links (v1.1) ride in the bundle sidecar
            _analysis.AdoptInto(dir);    // analysis cached while unsaved moves into the bundle
            // The bundle is written, so it's the open project now: set the path before the
            // version is recorded, since the History tab refreshes against it (#317).
            _projectPath = dir;
            _untitledName = null;   // named after its bundle from now on
            AssistantProjectSaved();     // chats of a never-saved project move to its new uid
            string? historyNote = RecordVersion(dir, previousPath, note);   // after every sidecar is written
            RecordRecentProject(dir);    // surface it on the welcome screen next launch
            UpdateWindowTitle();
            MarkProjectClean();
            App.Services.GetRequiredService<ILogSink>()
                .Info($"Saved project '{System.IO.Path.GetFileName(dir)}' · {warnings.Count} warning(s)");
            _vm.StatusText = (warnings.Count == 0
                ? Loc.F("main.files.saved", System.IO.Path.GetFileName(dir))
                : Loc.F("main.files.saved_unsupported_item_s_skipped", System.IO.Path.GetFileName(dir), warnings.Count, warnings[0]))
                + historyNote;
            return true;
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogSink>().Error("Save project failed", ex);
            _vm.StatusText = Loc.F("main.files.save_failed", ex.Message);
            return false;
        }
    }

    /// <summary>Asks where to put a new <c>.nota</c> bundle. Null if the panel was dismissed.</summary>
    private async Task<string?> PickProjectPathAsync(string title, string suggestedName)
    {
        Activate();
        var file = await this.PickSaveFileAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedStartLocation = _vm is null ? null : await FolderAsync(_vm.Settings.ResolvedProjectsFolder()),   // #309
            DefaultExtension = "nota",
            SuggestedFileName = suggestedName,
            FileTypeChoices = new[]
            {
                new FilePickerFileType(Loc.T("main.files.nota_project")) { Patterns = new[] { "*.nota" } }
            },
        });
        var chosen = file?.TryGetLocalPath();
        if (chosen is null) return null;
        if (!chosen.EndsWith(".nota", StringComparison.OrdinalIgnoreCase)) chosen += ".nota";
        // The save panel may drop an empty placeholder file at the path; the
        // bundle is a folder, so clear it before writing.
        if (System.IO.File.Exists(chosen)) System.IO.File.Delete(chosen);
        return chosen;
    }

    // --- unsaved-changes tracking ------------------------------------------

    // Manifest fingerprint as of the last New / Open / Save (null = never clean, e.g. a
    // recovered session). The project is dirty when the current fingerprint differs.
    private string? _cleanFingerprint;

    private string? CurrentFingerprint()
    {
        if (_vm is null) return null;
        // The Pattern rows live in a sidecar, outside the engine: fold them in (specs/123).
        try { return _projects.Fingerprint(Engine, TransportSnapshot()) + "|pattern:" + _patternRows.Fingerprint(); }
        catch { return null; }
    }

    // When the project first differed from its clean state, as seen by the 30 s autosave
    // tick (NoteDirtySince) — so the quit prompt can say how long changes have waited.
    private DateTime? _dirtySince;

    /// <summary>Record the current state as saved (after New / Open / Save).</summary>
    private void MarkProjectClean()
    {
        _cleanFingerprint = CurrentFingerprint();
        _dirtySince = null;
    }

    private void NoteDirtySince()
    {
        if (_dirtySince is null && HasUnsavedChanges()) _dirtySince = DateTime.Now;
    }

    /// <summary>The open project's name ("Untitled", or the demo song's name, until the bundle is named).</summary>
    private string ProjectDisplayName()
        => _projectPath is { Length: > 0 } p
            ? System.IO.Path.GetFileNameWithoutExtension(p.TrimEnd('/', '\\'))
            : _untitledName ?? Loc.T("main.files.untitled");

    /// <summary>True if the project changed since it was last created, opened or saved.</summary>
    private bool HasUnsavedChanges()
    {
        if (_vm is null) return false;
        var now = CurrentFingerprint();
        return now is null || now != _cleanFingerprint;
    }

    // A load/new swaps the whole graph and invalidates old track ids, so clear
    // per-clip editor state and rebuild every view (cf. RefreshAfterUndoRedo).
    private void RefreshAfterLoad()
    {
        _controllers?.ResetSessionState();   // first bank / page again (specs/051)
        _importEpoch++;                  // imports still running belong to the old graph
        Timeline.ClearPendingImports();
        Timeline.ForgetAutoTargets();    // lane targets are per-project track/device indices
        ResetClipEditor();               // every clip editor points into the old graph
        _blockMoves.Clear();             // ...and the clip moves it remembers are the old project's
        _blockMovesDone = 0;
        CloseDetail();                   // collapse the docked row too, not just hide the panel
        _deviceChain?.ForgetCardState();   // per-track preset labels belong to the old project, and so do device windows
        _showMe?.Stop();                   // a Show me walkthrough points at the old project's controls (specs/098)
        _modular?.ForgetScopes();          // so do frozen Scope traces and Scope windows
        TrackArming.ForgetSelection();     // the arm-on-select memory too
        PianoRollView.ForgetBendPicks();   // and the Bend lane ranges picked per clip
        Timeline.Refresh();
        _session?.Refresh();
        // Popped out, the window stays up: show the new project's chain, not the old one's.
        if (DetailFloating) ShowDevices(Timeline.SelectedTrackId > 0 ? Timeline.SelectedTrackId : TrackIdAt(0));
    }
}
