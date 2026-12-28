// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// ARA2 in the UI (specs/155), with the ARA probe VST3 from the native build.
//   --ara [capture dir]         headless: the sizes, the clip menu, the clip marks, the Warp note,
//                               the card of a plug-in that isn't installed
//   --ara-window [capture dir]  Windows, with real windows: the plug-in's editor inside the card, or
//                               in the panel when NOTA_ARA_PROBE_EDITOR (e.g. 900x600) makes it tall

using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;
using Nota.Infrastructure;

internal static class AraChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private const string Probe = "Nota ARA Probe";

    private static T Field<T>(object o, string name) => (T)o.GetType().GetField(name, Any)!.GetValue(o)!;

    private static int Scan(Action<bool, string> check, string scratch)
    {
        string? native = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && native is null; dir = dir.Parent)
            if (Path.Combine(dir.FullName, "src", "native", "nota.engine", "build") is var at && Directory.Exists(at)) native = at;
        string fixture = Path.Combine(native ?? "", "nota-ara-probe_artefacts", "Release", "VST3");
        check(Directory.Exists(fixture), "the ARA probe is built (nota-ara-probe_VST3)");
        if (!Directory.Exists(fixture)) return -1;
        Engine.SetDataDirectory(scratch);
        PluginHost.Scan(Path.Combine(native!, OperatingSystem.IsWindows() ? "nota-scanworker.exe" : "nota-scanworker"), fixture, true);
        return Enumerable.Range(0, PluginHost.Count).FirstOrDefault(i => PluginHost.GetEntry(i) is { Name: Probe, HasAra: true }, -1);
    }

    private static string Wav(string path, double seconds)
    {
        const int rate = 48000;
        int frames = (int)(rate * seconds);
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + frames * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(frames * 2);
        for (int i = 0; i < frames; i++) w.Write((short)(9000 * Math.Sin(i * 0.03) * Math.Abs(Math.Sin(i * 0.00007))));
        return path;
    }

    private static void Settle(Engine e, Action pump)
    {
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 6 || (e.Tracks.PendingAraClips > 0 && clock.ElapsedMilliseconds < 5000); i++) { e.ServicePluginLoads(); pump(); }
    }

    private static DeviceChainView Chain(Engine e) => new(e.Tracks, new FactoryPresetCatalog(), e.Audio,
        midi: e.Midi, transport: e.Transport, mixer: e.Mixer, history: e.History, servicePluginLoads: () => e.ServicePluginLoads());

    private static List<string> Texts(Visual root) => [.. root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "")];

    private static List<string> Headers(IEnumerable<object?> items) => [.. items.OfType<MenuItem>().Select(m => m.Header?.ToString() ?? "")];

    internal static void Run(Action<bool, string> check, Action pump, string? captures)
    {
        string scratch = Directory.CreateTempSubdirectory("nota-ara-ui-").FullName;
        if (captures is not null) Directory.CreateDirectory(captures);
        try
        {
            int probe = Scan(check, scratch);
            check(probe >= 0, "the scan finds the probe and its ARA support");
            if (probe < 0) return;
            using var e = new Engine();
            e.RenderOffline(new float[256], 128, 48000);
            var track = e.Tracks.AddAudio();
            track.Name = "Vocals";
            string wav = Wav(Path.Combine(scratch, "Verse.wav"), 8);
            track.Clips.AddAudio(wav, 0);
            track.Clips.Split(0, 8);

            var lanes = new ArrangementView(e);
            var chain = Chain(e);
            var window = new Window { Width = 1500, Height = 760, Content = new Grid { RowDefinitions = new("*,300"), Children = { lanes, chain } } };
            Grid.SetRow(chain, 1);
            window.Show();
            lanes.Refresh();
            chain.Show(track.Id);
            pump();
            void Shot(string name) { if (captures is not null) { pump(); using var frame = window.CaptureRenderedFrame(); frame?.Save(Path.Combine(captures, name + ".png")); } }

            // The menu.
            var asked = new List<(int, int)>();
            lanes.Ara.EditInItems = (t, c) => { asked.Add((t, c)); return [MenuKit.Item(Probe)]; };
            lanes.Ara.PluginNotesItem = (t, c) => track.GetAraClipInfo(c).Plays ? MenuKit.Item(Probe + " notes") : null;
            MenuFlyout Menu(int clip)
            {
                object view = Field<object>(lanes, "_lanes");
                var rows = (System.Collections.IEnumerable)Field<object>(lanes, "_tracks");
                object clips = rows.Cast<object>().First().GetType().GetField("Clips", Any)?.GetValue(rows.Cast<object>().First())
                    ?? rows.Cast<object>().First().GetType().GetProperty("Clips", Any)!.GetValue(rows.Cast<object>().First())!;
                object vm = ((System.Collections.IEnumerable)clips).Cast<object>().ElementAt(clip);
                return (MenuFlyout)view.GetType().GetMethod("BuildClipMenu", Any)!.Invoke(view, [track.Id, vm, 1.0])!;
            }
            var menu = Menu(1);
            var editIn = menu.Items.OfType<MenuItem>().FirstOrDefault(m => m.Header?.ToString() == "Edit in");
            var convert = menu.Items.OfType<MenuItem>().First(m => m.Header?.ToString() == "Convert");
            check(editIn is not null && Headers(editIn.Items).SequenceEqual([Probe]) && asked.Contains((track.Id, 1)),
                $"an audio clip's menu lists the ARA plug-ins under Edit in ({string.Join(", ", Headers(menu.Items))})");
            check(ClipMarks.Title(new AraClipInfo(1, AraClipState.Unreadable, 1, false, true)) == GlyphKind.Cross
                && ClipMarks.Title(new AraClipInfo(1, AraClipState.Analysing, 0.5f, false, true)) is null, "a clip the plug-in couldn't read is marked");
            if (captures is not null)
            {
                menu.ShowAt(lanes);
                pump();
                editIn!.Open();
                pump();
                using var list = TopLevel.GetTopLevel(editIn)?.CaptureRenderedFrame();
                list?.Save(Path.Combine(captures, "clip-menu.png"));
                menu.Hide();
                pump();
            }
            check(!Headers(convert.Items).Contains(Probe + " notes"), "and no notes of a plug-in before one has the clip");

            // Adding the plug-in opens it in ARA2.
            int d = track.Devices.AddAudioPluginIndex(probe);
            bool opened = chain.Ara.Open(track.Id, d);
            chain.Ara.FollowClip(track.Id, 1);
            Settle(e, pump);
            chain.Refresh();
            lanes.Refresh();
            pump();
            var texts = Texts(chain);
            check(opened && track.GetAraInfo(d) is { HasClips: true, PlaysClips: true, Clips: 2 }, "the plug-in gets both clips");
            check(texts.Contains("S") && texts.Contains("L") && texts.Contains("ARA2") && !texts.Contains("XL"), "its card has the sizes S, L and ARA2");
            check(texts.Contains("2 clips") && texts.Contains("Vocals") && chain.Ara.Slot is not null, $"and it opens in ARA2, with the clip's name ({string.Join(" | ", texts)})");
            var clipVm = Menu(1);
            convert = clipVm.Items.OfType<MenuItem>().First(m => m.Header?.ToString() == "Convert");
            check(Headers(convert.Items).FirstOrDefault() == Probe + " notes", "Convert starts with the plug-in's notes");
            lanes.UpdateMeters();
            Shot("arrangement-ara2");
            if (captures is not null)
            {
                int hold = Enumerable.Range(0, track.Devices.GetPluginParameterCount(d)).First(i => track.Devices.GetPluginParameterName(d, i) == "Hold");
                void Hold(float on)
                {
                    track.Devices.SetPluginParameter(d, hold, on);
                    e.Transport.Play();
                    e.RenderOffline(new float[1024], 512, 48000);
                    e.Transport.Stop();
                }
                Hold(1);
                track.Clips.AddAudio(Wav(Path.Combine(scratch, "Chorus.wav"), 6), 18);
                Settle(e, pump);
                chain.Refresh();
                lanes.Refresh();
                lanes.UpdateMeters();
                Shot("analysing");
                Hold(0);
                track.Clips.Delete(2);
                Settle(e, pump);
                chain.Refresh();
                lanes.Refresh();
            }

            var editor = new AudioClipEditorView(e, track, 0, NotaPalette.Accent, () => { });
            var editorWindow = new Window { Width = 1300, Height = 700, Content = editor };
            editorWindow.Show();
            pump();
            bool Warped() => Texts(editor).Any(t => t.Contains(Probe));
            check(!Warped(), "an unwarped clip has no note about the plug-in");
            editor.GetType().GetMethod("ToggleWarp", Any)!.Invoke(editor, null);
            Settle(e, pump);
            editor.OnPlayhead(0, false);
            pump();
            check(Warped() && !((Control)Field<object>(Field<object>(editor, "_araNote"), "_modes")).IsVisible, "a warped one says the plug-in stretches it, without Nota's mode");
            if (captures is not null) using (var frame = editorWindow.CaptureRenderedFrame()) frame?.Save(Path.Combine(captures, "warp-note.png"));
            editorWindow.Close();

            // S and L.
            var state = track.Devices;
            chain.Ara.CloseEditor();
            Extra(chain, d, ara: false, mini: true);
            chain.Refresh();
            Shot("card-s");
            check(chain.Ara.Slot is null && Texts(chain).Contains("Clips"), "in S the card says how many clips it has");
            Extra(chain, d, ara: false, mini: false);
            chain.Refresh();
            Shot("card-l");

            // A second one works on the sound.
            int second = state.AddAudioPluginIndex(probe);
            Settle(e, pump);
            chain.Refresh();
            pump();
            check(!chain.Ara.Open(track.Id, second) && Texts(chain).Any(t => t.StartsWith("Another plug-in", StringComparison.Ordinal)),
                "a second plug-in on the track is an ordinary effect and says why");
            Shot("second-plug-in");
            window.Close();

            // Not installed here.
            using var other = new Engine();
            other.RenderOffline(new float[256], 128, 48000);
            var lost = other.Tracks.AddAudio();
            lost.Clips.AddAudio(wav, 0);
            lost.RestoreClipAraVersion(0, 7);
            lost.Devices.AddMissingAudioPluginIndex("VST3-Some-Tuner-1a2b-3c4d");
            var there = Chain(other);
            var second_ = new Window { Width = 700, Height = 320, Content = there };
            second_.Show();
            there.Show(lost.Id);
            pump();
            texts = Texts(there);
            check(texts.Contains("Some-Tuner") && texts.Contains("Not installed") && texts.Any(t => t.StartsWith("The clip plays as recorded", StringComparison.Ordinal)),
                $"a plug-in that isn't installed keeps its place and says the edits are kept ({string.Join(" | ", texts)})");
            if (captures is not null) using (var frame = second_.CaptureRenderedFrame()) frame?.Save(Path.Combine(captures, "not-installed.png"));
            second_.Close();
        }
        finally { Clean(scratch); }
    }

    private static void Extra(DeviceChainView chain, int device, bool ara, bool mini)
    {
        var kind = typeof(DeviceChainView).Assembly.GetType("Nota.App.ChainKind") ?? typeof(DeviceChainView).GetNestedType("ChainKind", Any | BindingFlags.Static)!;
        object extra = typeof(DeviceChainView).GetMethod("Extra", Any)!.Invoke(chain, [Enum.Parse(kind, "Effect"), device])!;
        object plugin = extra.GetType().GetProperty("Plugin", Any)?.GetValue(extra) ?? extra.GetType().GetField("Plugin", Any)!.GetValue(extra)!;
        plugin.GetType().GetField("Ara", Any)!.SetValue(plugin, ara);
        plugin.GetType().GetField("Mini", Any)!.SetValue(plugin, mini);
    }

    private static void Clean(string scratch)
    {
        Engine.SetDataDirectory("");
        try { Directory.Delete(scratch, true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }

    // ---- real windows -------------------------------------------------------------------------

    internal static void RunWindow(Action<bool, string> check, string? captures)
    {
        bool tall = Environment.GetEnvironmentVariable("NOTA_ARA_PROBE_EDITOR") is { Length: > 0 };
        string scratch = Directory.CreateTempSubdirectory("nota-ara-window-").FullName;
        if (captures is not null) Directory.CreateDirectory(captures);
        try
        {
            int probe = Scan(check, scratch);
            if (probe < 0) return;
            using var e = new Engine();
            e.RenderOffline(new float[256], 128, 48000);
            var track = e.Tracks.AddAudio();
            track.Name = "Vocals";
            track.Clips.AddAudio(Wav(Path.Combine(scratch, "Verse.wav"), 8), 0);
            track.Clips.Split(0, 8);
            var other = e.Tracks.AddAudio();
            var chain = Chain(e);
            var notice = new Border { Width = 300, Height = 120, Background = Brushes.Gray, IsVisible = false };
            var window = new Window { Width = 1300, Height = 780, Content = new Panel { Children = { chain, notice } }, Position = new PixelPoint(40, 40), Topmost = true };
            window.Show();
            chain.Show(track.Id);
            Wait(300);
            // The window's own message loop, with the app's tick.
            void Wait(int ms)
            {
                var frame = new DispatcherFrame();
                var clock = Stopwatch.StartNew();
                using var tick = DispatcherTimer.Run(() =>
                {
                    e.ServicePluginLoads();
                    chain.RefreshSynthLive();
                    if (clock.ElapsedMilliseconds >= ms) frame.Continue = false;
                    return true;
                }, TimeSpan.FromMilliseconds(16));
                Dispatcher.UIThread.PushFrame(frame);
            }
            void Shot(string name)
            {
                if (captures is null) return;
                Wait(300);
                // The window draws itself, so nothing else on the screen gets into the picture.
                string file = Path.Combine(Path.GetFullPath(captures), name + ".png");
                nint hwnd = window.TryGetPlatformHandle()!.Handle;
                string script = "Add-Type -AssemblyName System.Drawing; Add-Type -Namespace W -Name U -MemberDefinition '"
                    + "[DllImport(\"user32.dll\")] public static extern bool PrintWindow(IntPtr w, IntPtr dc, uint flags);"
                    + "[DllImport(\"user32.dll\")] public static extern bool GetClientRect(IntPtr w, int[] r);'; $r=New-Object int[] 4; [void][W.U]::GetClientRect(" + hwnd
                    + ",$r); $b=New-Object Drawing.Bitmap $r[2],$r[3]; $g=[Drawing.Graphics]::FromImage($b); $dc=$g.GetHdc(); [void][W.U]::PrintWindow(" + hwnd
                    + ",$dc,3); $g.ReleaseHdc($dc); $b.Save('" + file + "')";
                using var shell = Process.Start(new ProcessStartInfo("powershell.exe") { ArgumentList = { "-NoProfile", "-EncodedCommand", Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)) }, CreateNoWindow = true });
                // It asks this thread to draw, so the messages go on.
                for (int i = 0; i < 150 && shell is { HasExited: false }; i++) Wait(100);
            }

            int d = track.Devices.AddAudioPluginIndex(probe);
            check(chain.Ara.Open(track.Id, d), "the plug-in is to open in ARA2");
            Wait(1500);
            chain.Refresh();
            Wait(700);
            var slot = chain.Ara.Slot;
            bool panel = chain.Ara.InPanel;
            check(slot is { IsOpen: true } && slot.EditorSize.Width > 0, $"its editor is open inside Nota's window ({slot?.EditorSize})");
            if (slot is null) return;
            check(panel == tall, tall ? "one that doesn't fit the card is in the panel above the chain" : "one that fits is in the card");
            var native = Child(window);
            check(native != 0 && IsWindowVisible(native), "as a window of the plug-in's inside Nota's");
            Shot(tall ? "panel" : "card");

            double height = slot.EditorSize.Height;
            check(tall || height <= DeviceChainView.AraDeck.Room.Height + 0.5, $"it is no higher than the card has room for ({height} of {DeviceChainView.AraDeck.Room.Height})");
            bool Cut()
            {
                nint outer = native;
                for (nint up = GetParent(outer); up != 0 && (GetWindowLongW(up, -16) & 0x40000000) != 0; up = GetParent(up)) outer = up;
                var area = new int[4];
                int kind = GetWindowRgnBox(outer, area);
                return kind > 1 && area[3] - area[1] <= Math.Round(slot.Bounds.Height * window.RenderScaling) + 1;
            }
            check(Cut(), "none of it reaches outside its place");

            chain.Refresh();
            Wait(200);
            check(Cut() && chain.Ara.Slot == slot && slot.IsOpen && Child(window) == native && IsWindowVisible(native), "it stays open when the cards are rebuilt");

            notice.IsVisible = true;
            Wait(300);
            check(!IsWindowVisible(native), "it is hidden while something in Nota's window lies over it");
            notice.IsVisible = false;
            Wait(300);
            check(IsWindowVisible(native), "and shown again after that");

            // Its own window and back.
            typeof(DeviceChainView.AraDeck).GetMethod("OpenWindow", Any)!.Invoke(chain.Ara, [d]);
            Wait(500);
            check(chain.Ara.Slot is null && track.Devices.IsPluginEditorOpen(d) && Child(window) == 0, "it moves to its own window");
            Shot("own-window");
            track.Devices.ClosePluginEditor(d);
            Wait(1200);
            check(chain.Ara.Slot is { IsOpen: true }, "and comes back when that is closed");

            // Keys: Nota's go to Nota, but not while a text field of the plug-in has the focus.
            void Set(string name, bool on)
            {
                int at = Enumerable.Range(0, track.Devices.GetPluginParameterCount(d)).First(i => track.Devices.GetPluginParameterName(d, i) == name);
                track.Devices.SetPluginParameter(d, at, on ? 1 : 0);
                e.Transport.Play();
                e.RenderOffline(new float[1024], 512, 48000);
                e.Transport.Stop();
            }
            int Typed()
            {
                nint editor = Child(window, innermost: true);
                SetFocus(editor);
                Wait(200);
                PluginHost.DrainEditorKeys(new int[16], new byte[16]);
                PostMessageW(editor, 0x0100, 'A', 0x001E0001);
                PostMessageW(editor, 0x0101, 'A', unchecked((nint)0xC01E0001));
                Wait(200);
                return PluginHost.DrainEditorKeys(new int[16], new byte[16]);
            }
            PluginHost.SetEditorTypingKeys(['a']);
            int keys = Typed();
            check(keys == 2, $"a key of Nota's goes to Nota while the editor has the focus ({keys} events)");
            Set("Text field", true);
            chain.Show(other.Id);
            Wait(200);
            chain.Show(track.Id);
            Wait(700);
            keys = Typed();
            check(keys == 0, $"and to the plug-in while its text field has it ({keys} events)");
            Set("Text field", false);
            PluginHost.SetEditorTypingKeys([]);

            // To another track and back by undo: its editor closes, and opens again there.
            int moved = track.Devices.TransferDevice(0, d, other, -1, false, out _);
            bool left = moved >= 0 && !other.Devices.IsPluginEditorOpen(moved) && Child(window) == 0;
            chain.Refresh();
            Wait(300);
            check(left && chain.Ara.Slot is null, "moving the plug-in to another track closes its editor");
            chain.Show(other.Id);
            chain.Ara.Open(other.Id, moved);
            Wait(800);
            check(chain.Ara.Slot is { IsOpen: true }, "and it opens on that one");
            e.History.Undo();
            left = !track.Devices.IsPluginEditorOpen(d) && Child(window) == 0;
            chain.Show(track.Id);
            chain.Refresh();
            chain.Ara.Open(track.Id, d);
            Wait(1000);
            check(left && chain.Ara.Slot is { IsOpen: true }, "undoing the move does the same");

            // Removing and undoing, switching tracks, closing.
            track.Devices.RemoveAudioEffect(d);
            chain.Refresh();
            Wait(300);
            check(chain.Ara.Slot is null && Child(window) == 0, "removing the plug-in closes its editor");
            e.History.Undo();
            chain.Refresh();
            Wait(800);
            check(track.GetAraInfo(d).HasClips, "undo brings the plug-in back with the clips");
            chain.Ara.Open(track.Id, d);
            Wait(800);
            check(chain.Ara.Slot is { IsOpen: true }, "and it opens again");
            e.History.Redo();
            Wait(300);
            chain.Refresh();
            Wait(300);
            check(chain.Ara.Slot is null && Child(window) == 0, "redoing the removal closes it");
            e.History.Undo();
            bool again = chain.Ara.Open(track.Id, d);
            Wait(1000);
            check(again && chain.Ara.Slot is { IsOpen: true }, "undoing it once more brings it back");
            chain.Show(other.Id);
            Wait(300);
            check(chain.Ara.Slot is null && Child(window) == 0, "another track closes it");
            chain.Show(track.Id);
            Wait(500);
            check(chain.Ara.Slot is { IsOpen: true }, "and coming back opens it");

            // SC-006: it opens and closes twenty times, half of them in the middle of an analysis.
            int hold = Enumerable.Range(0, track.Devices.GetPluginParameterCount(d)).First(i => track.Devices.GetPluginParameterName(d, i) == "Hold");
            int opened = 0, busy = 0;
            for (int i = 0; i < 20; i++)
            {
                track.Devices.SetPluginParameter(d, hold, i % 2);
                e.Transport.Play();
                e.RenderOffline(new float[1024], 512, 48000);
                e.Transport.Stop();
                if (i % 2 == 1) track.Clips.AddAudio(Wav(Path.Combine(scratch, $"Take {i}.wav"), 1 + 0.1 * i), 8 + 4 * i);
                chain.Show(track.Id);
                Wait(120);
                if (chain.Ara.Slot is { IsOpen: true }) opened++;
                if (e.Tracks.PendingAraClips > 0) busy++;
                chain.Show(other.Id);
                Wait(30);
            }
            check(opened == 20 && busy >= 10 && Child(window) == 0, $"it opens and closes twenty times, also during an analysis ({opened} opened, {busy} while analysing)");
            chain.Show(track.Id);
            Wait(500);

            // A system that can't cut the editor to its place: hidden while part of it is scrolled away,
            // in its own window when its place is too small for it.
            slot = chain.Ara.Slot!;
            slot.CanCut = false;
            double width = window.Width;
            window.Width = slot.EditorSize.Width - 100;
            Wait(1500);
            check(chain.Ara.Slot is null && track.Devices.IsPluginEditorOpen(d) && Child(window) == 0, "an editor too large for its place that can't be cut opens in its own window");
            window.Width = width;
            track.Devices.ClosePluginEditor(d);
            Wait(1200);
            check(chain.Ara.Slot is null && !track.Devices.IsPluginEditorOpen(d), "and doesn't open again when that is closed");
            chain.Ara.CloseEditor();
            var clock = Stopwatch.StartNew();
            e.Reset();
            window.Close();
            Wait(200);
            check(clock.ElapsedMilliseconds < 3000, $"and the project closes without waiting for the analysis ({clock.ElapsedMilliseconds} ms)");
        }
        finally { Clean(scratch); }
    }

    /// <summary>Ends the process without the exit handlers of its DLLs: JUCE lets go of Direct3D in them,
    /// which crashes on Windows' software renderer (a computer without a GPU, a remote desktop).</summary>
    internal static int Leave(int code)
    {
        Console.Out.Flush();
        TerminateProcess(-1, (uint)code);
        return code;
    }

    // A plug-in's window: JUCE names its classes JUCE_….
    private static nint Child(Window window, bool innermost = false)
    {
        nint found = 0;
        var name = new char[64];
        EnumChildWindows(window.TryGetPlatformHandle()!.Handle, (h, _) =>
        {
            int n = GetClassNameW(h, name, name.Length);
            if (new string(name, 0, n).StartsWith("JUCE", StringComparison.Ordinal)) found = h;
            return innermost || found == 0;
        }, 0);
        return found;
    }

    private delegate bool EnumProc(nint hwnd, nint data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, EnumProc proc, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd, [Out] char[] name, int max);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(nint process, uint code);
    [DllImport("user32.dll")] private static extern nint GetParent(nint hwnd);
    [DllImport("user32.dll")] private static extern nint SetFocus(nint hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint hwnd, uint message, nint wide, nint data);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int GetWindowRgnBox(nint hwnd, [Out] int[] rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
}
