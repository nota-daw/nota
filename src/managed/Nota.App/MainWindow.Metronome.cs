// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Nota.Application;
using MeterMarker = Nota.Engine.MeterMarker;
using Nota.Application.Localization;
using Nota.Presentation;
using Nota.Infrastructure;

namespace Nota.App;

// The metronome popover (right-click the metronome): a title with the meter region it edits,
// the Click pattern · Sounds · Options tabs, and under them one small form per tab — labels in
// a column on the left, Nota's own fields (DESIGN.md § Fields, § Menus, popovers, dialogs).
public partial class MainWindow
{
    private const double MetronomePopoverW = 368;

    private void ShowMetronomeEditor()
    {
        if (_vm is not { } vm) return;
        var panel = new StackPanel { Spacing = 12, Width = MetronomePopoverW };
        var flyout = new Flyout { Content = panel, ShowMode = FlyoutShowMode.Transient };
        flyout.FlyoutPresenterClasses.Add("form");
        panel.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Source is Button && e.Key is Key.Enter or Key.Space) return;
            HandleTransportKeyTunnel(e);
        }, RoutingStrategies.Tunnel);
        var body = new ContentControl();
        var marker = Timeline.MeterAtPlayhead();
        var sounds = new MetronomeSoundsPanel(this, vm);
        var transport = vm.Engine.Transport;
        var pattern = new ClickPatternEditor(marker, vm.Settings, Timeline.SetClickPattern,
            clickSounds => _ = sounds.LoadAsync(clickSounds), play => transport.SetClickPreview(play ? marker.Bar : null));
        var options = MetronomeOptions.Build(vm, marker, Timeline.SetGridAccents);

        var title = new TextBlock { Text = Loc.T("metronome.title"), Classes = { "Title" }, VerticalAlignment = VerticalAlignment.Center };
        var region = new TextBlock
        {
            Text = Loc.F("metronome.region", marker.Bar + 1, marker.Numerator, marker.Denominator),
            Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center,
        };
        var close = new Button
        {
            Content = new Glyph(GlyphKind.Close, 14), Classes = { "ghost" }, Width = 24, Height = 24,
            Padding = new Thickness(0), Focusable = true, IsTabStop = true,
        };
        close.Click += (_, _) => flyout.Hide();
        ToolTip.SetTip(close, Loc.T("common.close"));
        Avalonia.Automation.AutomationProperties.SetName(close, Loc.T("common.close"));
        Grid.SetColumn(title, 1);
        Grid.SetColumn(region, 2);
        Grid.SetColumn(close, 3);
        panel.Children.Add(new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 8,
            Children = { new Glyph(GlyphKind.Metronome, 18), title, region, close },
        });
        panel.Children.Add(ClipEditorKit.Segments(
            [Loc.T("metronome.pattern"), Loc.T("metronome.sounds"), Loc.T("metronome.options")], 0,
            index =>
            {
                if (index != 0) transport.SetClickPreview(null);
                body.Content = index switch { 0 => pattern, 1 => sounds, _ => options };
            }, out _, fill: true));
        body.Content = pattern;
        panel.Children.Add(body);
        var pulseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        void UpdatePulse()
        {
            if (vm.Engine.IsDisposed || !ReferenceEquals(body.Content, pattern)) return;
            bool available = vm.Engine.Audio.IsRunning && !transport.IsPlaying && transport.CountInBeats == 0 &&
                !vm.Engine.Recorder.IsRecording;
            int step = transport.ClickPreviewStep;
            if (!available && step >= 0)
            {
                transport.SetClickPreview(null);
                step = -1;
            }
            pattern.UpdatePreview(available, step, transport.Bpm);
            if (step >= 0) return;
            var grid = Timeline.ProjectMeterGrid;
            double beat = Timeline.PlayheadBeats;
            var at = grid?.AtBeat(beat);
            if (!transport.IsPlaying || (at?.Marker.Bar ?? 0) != pattern.RegionBar)
            {
                pattern.ClearPlayhead();
                return;
            }
            pattern.ShowPlayhead(beat - (at?.StartBeat ?? 0));
        }
        UpdatePulse();
        pulseTimer.Tick += (_, _) => UpdatePulse();
        flyout.Opened += (_, _) => pulseTimer.Start();
        flyout.Closed += (_, _) =>
        {
            pulseTimer.Stop();
            if (!vm.Engine.IsDisposed) transport.SetClickPreview(null);
        };
        flyout.ShowAt(MetronomeBtn);
    }

    // ---- Sounds: one row per click kind -------------------------------------------------

    private sealed class MetronomeSoundsPanel : StackPanel
    {
        private readonly MainWindowViewModel _vm;
        private readonly TextBlock _normalName = SoundName();
        private readonly TextBlock _strongName = SoundName();
        private readonly Button _normalReset = ResetButton();
        private readonly Button _strongReset = ResetButton();
        private readonly TextBlock _error = MetronomeOptions.MetronomeAlert(Loc.T("metronome.sound_load_failed"));

        public MetronomeSoundsPanel(MainWindow owner, MainWindowViewModel vm)
        {
            _vm = vm;
            Spacing = NotaSpace.Tile;
            Children.Add(BuildSoundRow(owner, true, _strongName, _strongReset));
            Children.Add(BuildSoundRow(owner, false, _normalName, _normalReset));
            Children.Add(new TextBlock { Text = Loc.T("metronome.sounds_hint"), Classes = { "CellLabel" }, TextWrapping = TextWrapping.Wrap });
            Children.Add(_error);
            RefreshNames();
        }

        private static TextBlock SoundName() => new()
        {
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            FontSize = 11.5,
        };

        private static Button ResetButton()
        {
            var reset = new Button
            {
                Content = new Glyph(GlyphKind.Close, 14), Classes = { "ghost" }, Padding = new Thickness(6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            ToolTip.SetTip(reset, Loc.T("metronome.use_built_in"));
            Avalonia.Automation.AutomationProperties.SetName(reset, Loc.T("metronome.use_built_in"));
            return reset;
        }

        private Control BuildSoundRow(MainWindow owner, bool strong, TextBlock name, Button reset)
        {
            var choose = new Button { Content = Loc.T("metronome.choose"), VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(choose, Loc.T("metronome.choose_sound"));
            var well = new Border
            {
                Height = ClipEditorKit.FieldH, CornerRadius = NotaRadius.Field, Padding = new Thickness(9, 0),
                Child = name,
            };
            well.BindResource(Border.BackgroundProperty, "Brush.Well");
            var label = new TextBlock
            {
                Text = strong ? Loc.T("metronome.strong") : Loc.T("metronome.normal"),
                Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center,
            };
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions($"{MetronomeOptions.MetronomeLabelW.ToString(NotaNum.Culture)},*,Auto,Auto"),
                ColumnSpacing = 6, Children = { label, well, choose, reset },
            };
            Grid.SetColumn(well, 1);
            Grid.SetColumn(choose, 2);
            Grid.SetColumn(reset, 3);
            choose.Click += async (_, _) =>
            {
                string? copied = null;
                IsEnabled = false;
                try
                {
                    var title = Loc.T("metronome.choose_sound");
                    var files = await owner.PickFilesAsync(new FilePickerOpenOptions
                    {
                        Title = title, AllowMultiple = false,
                        FileTypeFilter = [new FilePickerFileType(title) { Patterns = ["*.wav", "*.aif", "*.aiff", "*.flac", "*.mp3", "*.ogg"] }],
                    });
                    if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
                    var directory = Path.Combine(NotaPaths.DataDir, "metronome", Guid.NewGuid().ToString("N"));
                    copied = Path.Combine(directory, Path.GetFileName(path));
                    string destination = copied;
                    bool imported = await Task.Run(() =>
                    {
                        // Bound the copy as well as the native decoded duration.
                        if (new FileInfo(path).Length > 32 * 1024 * 1024) return false;
                        Directory.CreateDirectory(directory);
                        File.Copy(path, destination);
                        return true;
                    });
                    if (!imported) _error.IsVisible = true;
                    else if (await SetSound(strong, copied)) copied = null;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    _error.IsVisible = true;
                }
                finally
                {
                    IsEnabled = true;
                    if (copied is not null)
                    {
                        try { File.Delete(copied); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            };
            reset.Click += async (_, _) => await SetSound(strong, null);
            return row;
        }

        public async Task LoadAsync(ClickSounds sounds)
        {
            var result = await Task.WhenAll(SetSound(false, sounds.Normal), SetSound(true, sounds.Strong));
            _error.IsVisible = !result[0] || !result[1];
        }

        private async Task<bool> SetSound(bool strong, string? path)
        {
            _error.IsVisible = !await _vm.Engine.Transport.SetClickSoundAsync(strong, path);
            if (_error.IsVisible) return false;
            var sounds = _vm.Settings.Current.MetronomeSounds;
            _vm.Settings.Current.MetronomeSounds = strong ? sounds with { Strong = path } : sounds with { Normal = path };
            _vm.Settings.Save();
            RefreshNames();
            return true;
        }

        private void RefreshNames()
        {
            var sounds = _vm.Settings.Current.MetronomeSounds;
            Show(_normalName, _normalReset, sounds.Normal);
            Show(_strongName, _strongReset, sounds.Strong);
        }

        // A chosen file shows its name in ink 1 and a reset key; the built-in click is named in
        // ink 3 and has nothing to reset.
        private static void Show(TextBlock name, Button reset, string? path)
        {
            name.Text = Path.GetFileName(path) ?? Loc.T("metronome.built_in_sound");
            name.BindResource(TextBlock.ForegroundProperty, path is null ? "Brush.TextTertiary" : "Brush.TextPrimary");
            ToolTip.SetTip(name, path);
            reset.IsVisible = path is not null;
        }
    }
}
