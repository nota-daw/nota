// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Infrastructure;
using Nota.Presentation;

internal static class DetailSelectionChecks
{
    internal static void Run(Action<bool, string> check, string scratch)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var first = engine.Tracks.AddInstrument();
        var next = engine.Tracks.AddInstrument();
        var audio = engine.Tracks.AddAudio();
        int a = first.Clips.AddMidi(0, 4);
        int b = next.Clips.AddMidi(0, 4);
        while (engine.Session.SceneCount < 2) engine.Session.AddScene();
        engine.Session.AddMidiClip(first, 0);
        Directory.CreateDirectory(scratch);
        string path = Path.Combine(scratch, "detail.wav");
        using (var writer = new WavWriter(path, 48000, 1, WavBitDepth.Float32))
            writer.WriteFrames(new float[48000], 48000);
        int wave = audio.Clips.AddAudio(path, 0);
        engine.History.Clear();

        var window = new MainWindow { DataContext = vm };
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, flags)!.GetValue(window)!;
        void Call(string name, params object[] args) => typeof(MainWindow).GetMethod(name, flags)!.Invoke(window, args);
        void Tab(string name) => Call("OnDetail" + name, window, new RoutedEventArgs());
        var timeline = window.FindControl<ArrangementView>("Timeline")!;
        var body = window.FindControl<ContentControl>("DetailBody")!;
        var toolbar = window.FindControl<Border>("DetailToolbar")!;
        var session = Field<SessionView>("_session");
        window.Show();
        var record = window.FindControl<ToggleButton>("RecordBtn")!;
        var mode = window.FindControl<Button>("LoopRecordCell")!;
        check(mode.Parent == record.Parent && mode.Bounds.X >= record.Bounds.Right,
            "Record mode has its own target after Record");
        var meter = window.FindControl<Button>("CpuMeter")!;
        meter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        meter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var monitor = window.OwnedWindows.OfType<DspMonitor>().Single();
        check(monitor.IsVisible && !vm.Transport.RecordOn, "DSP button opens a single floating monitor");
        monitor.Close();
        var shed = typeof(MainWindow).GetField("_shedSteps", flags)!;
        int current = Field<int>("_shedSteps");
        shed.SetValue(window, ToolbarOverflow.ShedOrder.Count);
        var items = (IEnumerable<Control>)typeof(MainWindow).GetMethod("ShedEntries", flags)!.Invoke(window, [vm])!;
        var entry = items.OfType<MenuItem>().Single(item => MenuKit.GetTrailing(item) as string ==
            Nota.Application.Localization.Loc.T("monitor.title"));
        entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check(window.OwnedWindows.OfType<DspMonitor>().Single().IsVisible, "Overflow opens the same DSP monitor");
        window.OwnedWindows.OfType<DspMonitor>().Single().Close();
        shed.SetValue(window, current);
        timeline.Refresh();
        session.Refresh();
        EditorHost(check, window, vm, timeline, body, first.Id, a, next.Id);
        session.IsVisible = true;
        timeline.Select(first.Id, -1);
        Tab("Devices");
        session.SelectSlot(first.Id, 1);
        window.UpdateLayout();
        var devices = window.FindControl<ToggleButton>("DetailDevicesBtn")!;
        var focused = window.GetVisualDescendants().OfType<Control>().First(c =>
            c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.Focus());
        check(devices.IsChecked == true, "D1 Starts on Devices");
        session.SelectSlot(first.Id, 0);
        check(focused.IsFocused, "D1 Passive selection preserves keyboard focus");
        check(body.Content is DeviceChainView && Field<int>("_sessionSlotScene") == 0, "D1 Devices keeps a hidden session clip");
        Tab("Clip");
        check(body.Content is ClipEditorView && Field<int>("_sessionSlotTrack") == first.Id, "D1 Clip opens the selected slot");
        check(!toolbar.IsVisible && body.Content is ClipEditorView midi &&
              midi.Toolbar.GetVisualDescendants().Contains(window.FindControl<Button>("DetailPopOut")),
            "MIDI borrows dock commands and suppresses the second header");
        if (Environment.GetEnvironmentVariable("NOTA_WORKSPACE_SHOTS") is { } folder)
        {
            Directory.CreateDirectory(folder);
            window.UpdateLayout();
            using var image = window.CaptureRenderedFrame()!;
            image.Save(Path.Combine(folder, "dock.png"), new PngBitmapEncoderOptions());
        }
        var roll = Field<PianoRollView>("_editorRoll");
        roll.Commit!([new Nota.Engine.MidiNote(64, 0, 1, 0.75f)]);
        check(engine.Session.GetNotes(first, 0).Single().Pitch == 64 && first.Clips.GetNotes(a).Length == 0,
            "D1 Edit reaches the session slot only");
        check(engine.History.Undo() && engine.Session.GetNotes(first, 0).Length == 0, "D1 Undo restores the slot");
        session.SelectSlot(first.Id, 1);
        check(body.Content is Border && Field<object?>("_clipEditor") == null &&
            window.FindControl<ToggleButton>("DetailPatternBtn")!.IsEnabled == false, "D2 Empty slot clears clip and pattern");
        session.IsVisible = false;
        foreach (bool trackMode in new[] { false, true })
        {
            vm.Settings.Current.ClipEditorTrackMode = trackMode;
            Tab("Devices");
            timeline.Select(first.Id, a);
            Tab("Pattern");
            check(body.Content is Nota.App.Pattern.PatternView && Field<int>("_editorTrackId") != first.Id,
                $"Pattern opens directly from Devices (Track mode {trackMode})");
            timeline.Select(first.Id, -1);
            check(trackMode
                ? body.Content is ClipEditorView && Field<int>("_editorTrackId") == first.Id &&
                    Field<int>("_editorClipIndex") == a
                : body.Content is Border && Field<object?>("_patternView") == null,
                $"Track header replaces a reset Pattern (Track mode {trackMode})");
        }
        vm.Settings.Current.ClipEditorTrackMode = false;
        timeline.Select(first.Id, a);
        Tab("Pattern");
        check(body.Content is Nota.App.Pattern.PatternView, "D3 MIDI opens Pattern");
        timeline.Select(audio.Id, wave);
        check(body.Content is AudioClipEditorView && Field<int>("_audioEditorTrackId") == audio.Id, "D3 Audio replaces Pattern");
        check(toolbar.IsVisible && toolbar.GetVisualDescendants().Contains(window.FindControl<Button>("FreezeBtn")),
            "Audio restores the dock header and Freeze cluster");
        timeline.Select(first.Id, a);
        Tab("Clip");
        window.UpdateLayout();
        timeline.ToggleSelect(next.Id, b);
        check(window.EditSelectedClips(), "D4 Open multi-clip editor");
        window.UpdateLayout();
        var editor = body.Content;
        TrackArming.ArmOnSelect = true;
        Call("OnTrackSelected", next.Id);
        check(next.TryGetSnapshot(out var info) && info.IsArmed && timeline.SelectedMidiClips().Count == 2 &&
            ReferenceEquals(editor, body.Content), "D4 Arm while retaining multiple MIDI selection");
        timeline.Select(first.Id, a);
        Tab("Clip");
        Call("OnToggleDetailWindow", window, new RoutedEventArgs());
        var floating = Field<DetailWindow>("_detailWindow");
        check(floating.ClipHost.Content is ClipEditorView, "Undock transfers the visible editor");
        timeline.Select(next.Id, -1);
        check(floating.ClipHost.Content is Border && floating.ChainHost.Content is DeviceChainView chain &&
            chain.TrackId == next.Id, "D5 Floating panes follow the new track");
        floating.Close();
        check(body.Content is DeviceChainView, "Dock restores Devices");
        vm.Settings.Current.ClipEditorTrackMode = true;
        timeline.Select(first.Id, a);
        Tab("Clip");
        timeline.Select(next.Id, -1);
        check(body.Content is ClipEditorView && Field<int>("_editorTrackId") == next.Id &&
            Field<int>("_editorClipIndex") == b, "D6 Track mode opens the first MIDI clip");
        timeline.Select(-1, -1);
        check(timeline.SelectedTrackId < 0 && timeline.SelectedClipIndex < 0, "Clear arrangement selection");
        check(!engine.History.CanUndo, "Following selection creates no undo entry");
        WindowBindingChecks.Run(check, window, vm);   // closes the window, which disposes the view model
    }

    // H1–H2 (#1247, 011): the clip editor moves to the detached Devices/Clip window and back
    // as the same instance with the same target, and closing that window releases what it
    // attached. The D1–D6 checks after this run on a main window that has done this twice.
    private static void EditorHost(Action<bool, string> check, MainWindow window, MainWindowViewModel vm,
        ArrangementView timeline, ContentControl body, int track, int clip, int other)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, flags)!.GetValue(window)!;
        void Call(string name, params object[] args) => typeof(MainWindow).GetMethod(name, flags)!.Invoke(window, args);
        void Tab(string name) => Call("OnDetail" + name, window, new RoutedEventArgs());
        void Toggle() => Call("OnToggleDetailWindow", window, new RoutedEventArgs());
        int Listeners() => (typeof(SettingsService).GetField("Changed", flags)!.GetValue(vm.Settings) as Delegate)?
            .GetInvocationList().Length ?? 0;
        var panel = window.FindControl<Control>("DetailPanel")!;

        timeline.Select(track, clip);
        Tab("Clip");
        var editor = body.Content as ClipEditorView;
        var roll = Field<PianoRollView>("_editorRoll");
        int listeners = Listeners();
        for (int round = 1; round <= 2; round++)
        {
            Toggle();
            var floating = Field<DetailWindow?>("_detailWindow");
            check(floating is not null && editor is not null && ReferenceEquals(floating.ClipHost.Content, editor) &&
                floating.ChainHost.Content is DeviceChainView { TrackId: var t } && t == track && !panel.IsVisible,
                $"H1 Undock moves the same clip editor and the track's devices ({round})");
            check(Listeners() == listeners + 1, $"H2 The detached host listens to settings once ({round})");
            floating!.Close();
            check(Field<DetailWindow?>("_detailWindow") is null && floating.ClipHost.Content is null &&
                floating.ChainHost.Content is null && panel.IsVisible && body.Content is DeviceChainView,
                $"H2 Closing the host empties it and re-docks on Devices ({round})");
            check(Listeners() == listeners, $"H2 Closing the host releases its settings listener ({round})");
            Tab("Clip");
            check(ReferenceEquals(body.Content, editor) && Field<int>("_editorTrackId") == track &&
                Field<int>("_editorClipIndex") == clip && ReferenceEquals(Field<PianoRollView>("_editorRoll"), roll),
                $"H1 Docking retains the editor and its clip ({round})");
        }
        var engine = vm.Engine;
        var notes = engine.Tracks.FindById(track)!.Clips;
        roll.CommitClips!([new Nota.Application.Editing.ClipNotes(track, clip, [new Nota.Engine.MidiNote(67, 0, 1, 0.75f)])], null);
        check(notes.GetNotes(clip).Single().Pitch == 67, "H1 An edit after docking reaches the same clip");
        check(engine.History.Undo() && notes.GetNotes(clip).Length == 0 && !engine.History.CanUndo,
            "H1 One undo restores it");
        Tab("Devices");
        timeline.Select(other, -1);
        check(body.Content is DeviceChainView { TrackId: var o } && o == other,
            "H2 Selection still drives the docked panel after the host closed");
    }
}
