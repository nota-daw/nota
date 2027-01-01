// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia;
using Avalonia.Input;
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
        first.Name = "Keys";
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
        DeletedTrack(check, vm, engine, timeline, () => Field<DeviceChainView>("_deviceChain"), () => Tab("Devices"));
        session.IsVisible = true;
        timeline.Select(first.Id, -1);
        Tab("Devices");
        session.SelectSlot(first.Id, 1);
        window.UpdateLayout();
        var devices = window.FindControl<ToggleButton>("DetailDevicesBtn")!;
        if (Environment.GetEnvironmentVariable("NOTA_WORKSPACE_SHOTS") is { } output)
        {
            Directory.CreateDirectory(output);
            using var frame = window.CaptureRenderedFrame()!;
            frame.Save(Path.Combine(output, "devices.png"), new PngBitmapEncoderOptions());
        }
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
        var tabs = new[] { devices, window.FindControl<ToggleButton>("DetailClipBtn")!,
            window.FindControl<ToggleButton>("DetailPatternBtn")! };
        check(tabs.All(t => t.Content is Glyph), "All detail tabs default to icons");
        vm.Settings.Current.DetailTabText = true;
        vm.Settings.Save();
        check(tabs.All(t => t.Content is string), "MIDI toolbar follows Text immediately");
        Tab("Devices");
        check(tabs.All(t => t.Content is string), "Devices keeps text labels");
        vm.Settings.Current.DetailTabText = false;
        vm.Settings.Save();
        check(tabs.All(t => t.Content is Glyph), "Devices follows Icons immediately");
        Tab("Clip");
        window.UpdateLayout();
        var row = Field<RowDefinition>("_detailRow");
        check(row.Height.Value == 380 && vm.Settings.Current.ClipDockHeight == 0, "Clip opens taller without saving a size");
        var splitter = window.FindControl<GridSplitter>("DetailSplitter")!;
        Point Grip() => splitter.TranslatePoint(new Point(120, 1), window)!.Value;
        var start = Grip();
        var end = start + new Vector(0, 45);
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end);
        window.UpdateLayout();
        window.MouseUp(end, MouseButton.Left);
        double resized = row.Height.Value;
        Tab("Devices");
        Tab("Clip");
        check(resized is > 300 and < 380 && row.Height.Value == resized && new SettingsService().Current.ClipDockHeight == resized,
            "Manual height survives Devices and settings reload");
        window.UpdateLayout();
        var reset = Grip();
        window.MouseMove(reset);
        using (ClickClock.Hold(window))
            for (int press = 0; press < 2; press++)
            {
                window.MouseDown(reset, MouseButton.Left);
                window.MouseUp(reset, MouseButton.Left);
            }
        check(row.Height.Value == 380 && new SettingsService().Current.ClipDockHeight == 0,
            "Reset restores the Clip default and clears the saved size");
        var roll = Field<PianoRollView>("_editorRoll");
        roll.Commit!([new Nota.Engine.MidiNote(64, 0, 1, 0.75f)]);
        check(engine.Session.GetNotes(first, 0).Single().Pitch == 64 && first.Clips.GetNotes(a).Length == 0,
            "D1 Edit reaches the session slot only");
        check(engine.History.Undo() && engine.Session.GetNotes(first, 0).Length == 0, "D1 Undo restores the slot");
        SessionClipLengthChecks.Run(check, window, session, engine, first, 0);
        engine.History.Clear();
        session.SelectSlot(first.Id, 1);
        check(body.Content is Border && Field<object?>("_clipEditor") == null &&
            window.FindControl<ToggleButton>("DetailPatternBtn")!.IsEnabled == false, "D2 Empty slot clears clip and pattern");
        session.SelectSlot(first.Id, 0);
        Tab("Pattern");
        check(body.Content is Nota.App.Pattern.PatternView, "Pattern opens on the filled slot");
        engine.Session.ClearSlot(first, 0);
        Call("DropDeadEditors");
        check(Field<object?>("_patternView") == null && !window.FindControl<Control>("DetailPanel")!.IsVisible, "A cleared slot closes its step grid");
        engine.History.Undo();
        engine.History.Clear();
        session.SelectSlot(first.Id, 1);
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
        // The step grid of a clip that is gone leaves the floating window, and does not come back.
        int gone = first.Clips.AddMidi(20, 4);
        timeline.Refresh();
        timeline.Select(first.Id, gone);
        Tab("Pattern");
        Call("OnToggleDetailWindow", window, new RoutedEventArgs());
        floating = Field<DetailWindow>("_detailWindow");
        check(floating.ClipHost.Content is Nota.App.Pattern.PatternView, "Undock transfers the step grid");
        first.Clips.Remove(gone);
        Call("DropDeadEditors");
        check(floating.ClipHost.Content is Border, "A removed clip takes its step grid out of the floating window");
        floating.Close();
        Call("OnToggleDetailWindow", window, new RoutedEventArgs());
        floating = Field<DetailWindow>("_detailWindow");
        check(floating.ClipHost.Content is not Nota.App.Pattern.PatternView, "The next floating window does not show it either");
        floating.Close();
        engine.History.Clear();
        timeline.Refresh();
        vm.Settings.Current.ClipEditorTrackMode = true;
        timeline.Select(first.Id, a);
        Tab("Clip");
        timeline.Select(next.Id, -1);
        check(body.Content is ClipEditorView && Field<int>("_editorTrackId") == next.Id &&
            Field<int>("_editorClipIndex") == b, "D6 Track mode opens the first MIDI clip");
        timeline.Select(-1, -1);
        check(timeline.SelectedTrackId < 0 && timeline.SelectedClipIndex < 0, "Clear arrangement selection");
        check(!engine.History.CanUndo, "Following selection creates no undo entry");
        var dock = window.FindControl<Control>("DetailPanel")!;
        void CheckHeader(Control header, string view)
        {
            dock.IsVisible = false;
            window.UpdateLayout();
            var point = header.TranslatePoint(new Point(header.Bounds.Width * 0.55, 8), window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            check(!dock.IsVisible, view + " single press only selects");
            int rebuilds = 0;
            void Rebuilt(int track, Nota.Application.Controllers.DeviceAddress? device) => rebuilds++;
            var shown = Field<DeviceChainView>("_deviceChain");
            shown.ControllerFocusChanged += Rebuilt;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            check(dock.IsVisible && body.Content is DeviceChainView chain && chain.TrackId == first.Id,
                view + " blank header double-click opens the track's devices");
            shown.ControllerFocusChanged -= Rebuilt;
            check(rebuilds == 0, view + " second press keeps the cards the first one built");
            dock.IsVisible = false;
        }
        vm.Settings.Current.OpenDetailOnSelect = false;
        window.UpdateLayout();
        var cards = (Canvas)typeof(ArrangementView).GetField("_headers", flags)!.GetValue(timeline)!;
        Control FirstHeader() => cards.Children.First(c => c.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == first.Name));
        // One count for both: the repeat is the third and fourth press of a run, a pair of its own (#1358).
        using (ClickClock.Hold(window))
        {
            CheckHeader(FirstHeader(), "Arrangement");
            CheckHeader(FirstHeader(), "Arrangement immediate repeat");
        }
        session.IsVisible = true;
        timeline.IsVisible = false;
        window.UpdateLayout();
        using (ClickClock.Hold(window))
            CheckHeader(session.GetVisualDescendants().OfType<Border>().First(c => c.GetType().Name == "ColumnHeader" &&
                c.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == first.Name)), "Session");
        session.IsVisible = false;
        timeline.IsVisible = true;
        WindowBindingChecks.Run(check, window, vm);   // closes the window, which disposes the view model
    }

    // H1–H2 (#1247, 011): the clip editor moves to the detached Devices/Clip window and back
    // as the same instance with the same target, and closing that window releases what it
    // attached. The D1–D6 checks after this run on a main window that has done this twice.
    // A track with a Sends card goes while Devices shows it, past the Arrangement's own delete (the
    // Session menu, MCP): the next tick empties the panel instead of failing on every one (#1410).
    private static void DeletedTrack(Action<bool, string> check, MainWindowViewModel vm, Nota.Engine.Engine engine,
        ArrangementView timeline, Func<DeviceChainView> chain, Action showDevices)
    {
        var bus = engine.Tracks.AddReturn();
        var gone = engine.Tracks.AddInstrument();
        timeline.Refresh();
        timeline.Select(gone.Id, -1);
        showDevices();
        check(chain().TrackId == gone.Id && chain().IsEffectivelyVisible, "Devices shows the track about to go");
        engine.Tracks.Remove([gone.Id]);
        var tick = typeof(MainWindowViewModel).GetMethod("OnTick", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Exception? failure = null;
        try { tick.Invoke(vm, null); tick.Invoke(vm, null); }
        catch (TargetInvocationException ex) { failure = ex.InnerException; }
        check(failure is null, $"A tick survives the shown track's removal ({failure?.Message ?? "ok"})");
        check(chain().TrackId <= 0, "Devices empties once its track is gone");
        engine.Tracks.Remove([bus.Id]);
        engine.History.Clear();
        timeline.Refresh();
    }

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
