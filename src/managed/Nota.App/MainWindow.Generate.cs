// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using Nota.App.Generation;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Generation;
using Nota.Application.Localization;
using Nota.Presentation.Generation;

namespace Nota.App;

/// <summary>What Generate audio works with; the composition root hands it to the main window.</summary>
public sealed record GenerateServices(IAudioGenerator Generator, GeneratorChoice Choice, IModelStore Store, PromptIdeas Ideas,
    GeneratedClips Clips, IAuditionCopies Audition, ISettingsService Settings, ILogSink Log);

public partial class MainWindow
{
    /// <summary>Null in a window made without it: its button is hidden then.</summary>
    public GenerateServices? Generation { get; init; }

    private GenerateHost? _generate;
    private GenerateHost Generate => _generate ??= new(this);

    /// <summary>The Generate audio panel in this window (specs/152): the pane on the right, the
    /// placeholder and the clip in the Arrangement, the player, and drops of generated files.</summary>
    private sealed class GenerateHost(MainWindow window) : IGenerateHost
    {
        private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(150) };
        private GenerateAudioViewModel? _model;
        private GeneratePanel? _panel;
        private GeneratedClips.Target? _target;
        private GeneratedClips.Placed? _placed;
        private ArrangementView.PendingImport? _pending;
        private Task _run = Task.CompletedTask;
        private int _play;       // counts the plays and stops, so a copy that is ready late doesn't start
        private bool _copying;   // the last play still waits for its copy

        public bool Shown => window.GenerateSide.IsVisible;
        internal GenerateAudioViewModel? Model => _model;

        public void Restore()
        {
            window.GenerateToggle.IsVisible = window.Generation is not null;
            window.GenerateToggle.Click += (_, _) => { window._commands.Run("view.generateAudio"); SyncToggle(); };
            window.GenerateClose.Click += (_, _) => Show(false);
            _tick.Tick += (_, _) => Tick();
            if (window.Generation?.Settings.Current.GenerateShown == true) Show(true);
            SyncToggle();
        }

        public void Toggle() => Show(!Shown);

        public void Show(bool shown)
        {
            if (window.Generation is not { } services) return;
            if (shown) Build(services);
            else { _model?.StopPlaying(); window.Timeline.Focus(); }
            window.GenerateSide.IsVisible = shown;
            _tick.IsEnabled = shown;
            window.Side.Apply();
            SyncToggle();
            if (services.Settings.Current.GenerateShown == shown) return;
            services.Settings.Current.GenerateShown = shown;
            services.Settings.Save();
        }

        private void SyncToggle() => window.GenerateToggle.IsChecked = Shown;

        private void Build(GenerateServices s)
        {
            if (_panel is not null) return;
            _model = new GenerateAudioViewModel(s.Generator, s.Choice, s.Store, s.Ideas, this, s.Log);
            _panel = new GeneratePanel(_model, url => _ = window.Launcher.LaunchUriAsync(new Uri(url)));
            window.GeneratePaneHost.Content = _panel;
            var jobs = DownloadJobs.Shared;
            window._bindings.Listen(() => _model.ModelsChanged(jobs.BusyId), h => jobs.Changed += h, h => jobs.Changed -= h);
            window._bindings.Listen(_model.ChoiceChanged, h => s.Choice.Changed += h, h => s.Choice.Changed -= h);
            window._bindings.Listen(() => _panel.ShowDownload(jobs.Progress), h => jobs.ProgressChanged += h, h => jobs.ProgressChanged -= h);
        }

        private void Tick()
        {
            _panel!.Tick();
            // The browser's player and this one share the engine's voice: whoever starts last has it.
            if (_model!.PlayingIndex >= 0 && !_copying && (!window.Engine.Preview.IsPlaying || window.Browser.Preview.IsPlaying))
                _model.PlayingEnded();
        }

        // ---- the place -------------------------------------------------------------------------

        public GenerateSpot Spot(bool selection)
        {
            var timeline = window.Timeline;
            bool marked = timeline.HasTimeSelection;
            double at = marked && selection ? timeline._timeSelStart : timeline.PlayheadBeats, length = marked ? timeline._timeSelEnd - timeline._timeSelStart : 0;
            var grid = timeline.ProjectMeterGrid ?? new MeterGrid([timeline.MeterAtPlayhead()]);
            int bar = grid.BarAtBeat(at);
            if (!(marked && selection)) at = grid.BeatAtBar(bar);
            var region = grid.AtBeat(at);
            return new GenerateSpot(at, length, region.BarLength,
                GenerationRequest.MetreOf(region.Marker.Numerator, region.Marker.Denominator), bar + 1, window.Engine.Transport.TempoAt(at), window._vm?.Transport.Key, timeline.SelectedTrackId);
        }

        // ---- the placeholder and the clip ------------------------------------------------------

        private GeneratedClips Clips => window.Generation!.Clips;

        public void Begin(GenerateSpot spot, double lengthBeats)
        {
            var target = _target = Clips.Begin(window.Engine.Tracks.FindById(spot.TrackId), spot.StartBeat, lengthBeats);
            _pending = new ArrangementView.PendingImport
            {
                TrackId = target.Track.Id, StartBeat = spot.StartBeat, LengthBeats = lengthBeats,
                Label = Loc.F("generate.placeholder", 0), Progress = 0,
            };
            window.Timeline.AddPendingImport(_pending);
            window._session?.Refresh();
        }

        public void ShowProgress(double fraction)
        {
            if (_pending is null) return;
            _pending.Progress = fraction;
            _pending.Label = Loc.F("generate.placeholder", (int)(fraction * 100));
            window.Timeline.RepaintLanes();
        }

        public void End(GeneratedAudio? result)
        {
            if (_pending is not null) window.Timeline.RemovePendingImport(_pending);
            _pending = null;
            if (_target is not { } target) return;   // another project is open: nothing of it is here
            _target = null;
            if (result is null) Clips.Abandon(target);
            else Land(() => Clips.Finish(target, result));
            Refresh();
        }

        public void Replace(GeneratedAudio result)
        {
            if (_placed is { } old) Land(() => Clips.Replace(old, result, old.StartBeat));
            Refresh();
        }

        // The stretch is worked out in the background, as an import's is.
        private void Land(Func<GeneratedClips.Placed> place)
        {
            var tracks = window.Engine.Tracks;
            tracks.SetDeferWarpBuild(true);
            try { _placed = place(); }
            finally { tracks.SetDeferWarpBuild(false); }
            _ = ShowStretchedAsync();
        }

        // Until its stretch is ready a new clip has no waveform to read.
        private async Task ShowStretchedAsync()
        {
            await window.PollWarpBuildAsync();
            window.Timeline.Refresh();
            window._session?.Refresh();
        }

        private void Refresh()
        {
            window.Timeline.Refresh();
            window._session?.Refresh();
            if (_placed is { } p && Clips.IndexOf(p) is >= 0 and var clip) window.Timeline.Select(p.Track.Id, clip);
        }

        // ---- models ----------------------------------------------------------------------------

        public Task<bool> EnsureVoiceModelAsync() => window.EnsureModelAsync(AiModels.Stems, Loc.T("generate.voice_only"));

        public bool Download(string model, string name, long size)
        {
            if (DownloadJobs.Shared.Busy)
            {
                if (window._vm is { } vm) vm.StatusText = Loc.T("generate.model.other_download");
                return false;
            }
            DownloadJobs.Shared.Install("model:" + model, 2, name, size, new StoreProgress(0, Loc.F("preferences.downloading", name)),
                (progress, ct) => window.Generation!.Store.InstallAsync(model, progress, ct),
                () => Task.FromResult(Loc.F("generate.model.is_installed", name)));
            return true;
        }

        // ---- the player ------------------------------------------------------------------------

        public async Task PlayAsync(GeneratedAudio audio)
        {
            int turn = ++_play;
            _copying = true;
            double start = _placed?.StartBeat ?? 0;
            string path = await window.Generation!.Audition.CopyAsync(audio, window.Engine.Transport.TempoAt(start));
            if (turn != _play || _model!.PlayingIndex < 0) return;
            window.Browser.Preview.StopPlayback();
            var transport = window.Engine.Transport;
            double from = 0;
            if (transport.IsPlaying)
            {
                // In step with the project: from the same beat of the piece.
                double beat = window.Timeline.PlayheadBeats - start;
                from = (beat % audio.LengthBeats + audio.LengthBeats) % audio.LengthBeats * 60 / transport.TempoAt(start);
            }
            window.Engine.Preview.SetLoop(true);
            window.Engine.Preview.PlayFile(path, from);
            _copying = false;
        }

        public void StopPlaying()
        {
            _play++;
            _copying = false;
            window.Engine.Preview.Stop();
        }

        // ---- dropped files ---------------------------------------------------------------------

        /// <summary>A generated file keeps its fit wherever it is dropped; false for any other file.</summary>
        public bool Drop(string path, int trackId, double beat)
        {
            if (window.Generation is null || GeneratedAudio.Load(path) is not { } audio) return false;
            GeneratedClips.Placed? placed = null;
            var tracks = window.Engine.Tracks;
            tracks.SetDeferWarpBuild(true);
            try { placed = Clips.Place(audio, tracks.FindById(trackId), beat); }
            finally { tracks.SetDeferWarpBuild(false); }
            _ = window.PollWarpBuildAsync();
            window.Timeline.Refresh();
            window.Timeline.Select(placed.Track.Id, Clips.IndexOf(placed));
            return true;
        }

        public void FitSlot(Nota.Engine.Track track, int scene, string path)
        {
            if (GeneratedAudio.Load(path) is not { } audio) return;
            int clip = Nota.Engine.Session.AudioClipIndex(scene);
            GeneratedClips.Shape(track.Clips, clip, audio);
        }

        // ---- leaving the project ---------------------------------------------------------------

        /// <summary>Before the project closes: asks whether to cancel a running generation. False to stay.</summary>
        public async Task<bool> LeaveAsync()
        {
            if (_model is not { Busy: true }) return true;
            if (!await new ConfirmWindow(Loc.T("generate.title"), Loc.T("generate.leave.message"), Loc.T("generate.leave.cancel"), Loc.T("generate.leave.stay"))
                    .ShowDialog<bool>(window)) return false;
            _model.Cancel();
            for (int i = 0; _model.Busy && i < 200; i++) await Task.Delay(25);
            return true;
        }

        /// <summary>Another project is open: the placeholder and the placed clip were the old one's.</summary>
        public void ProjectChanged()
        {
            (_target, _pending, _placed) = (null, null, null);
            _model?.Cancel();
            _model?.ProjectChanged();
        }
    }
}
