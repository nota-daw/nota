// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;

/// <summary>One real device card in a window of its own, with a hand on it and the clock in the test's control.</summary>
internal sealed class CardStage : IDisposable
{
    public readonly Window Window = new() { Width = 780, Height = 300 };
    public readonly Track Track;
    public Control Body = null!;
    private readonly Engine _engine;
    private readonly Action _pump;
    private readonly Func<DeviceCardContext, Control> _build;
    private readonly Func<EffectRack?>? _nested;
    private readonly List<Action> _ticks = [];
    private bool _again;
    private Point _pressed;

    /// <summary>--pixels: compare whole pictures too. It is slow, so neither the build scripts nor CI ask for it;
    /// run it by hand, on one suite, when its drawing is in doubt.</summary>
    public static readonly bool Pixels = Environment.GetCommandLineArgs().Contains("--pixels");

    // Without a desktop a tooltip lies in the window itself, over the card, and takes the next press.
    private const string NoTips = "no tips";
    static CardStage() => ToolTip.ToolTipOpeningEvent.AddClassHandler<Control>((c, e) => e.Cancel |= TopLevel.GetTopLevel(c) is Window { Tag: NoTips });

    /// <summary>Show a window that is pressed more than once, without tooltips in the way.</summary>
    public static void ShowWithoutTips(Window window) { window.Tag = NoTips; window.Show(); }

    public CardStage(Engine engine, Track track, Action pump, Func<DeviceCardContext, Control> build, Func<EffectRack?>? nested = null)
    {
        (_engine, Track, _pump, _build, _nested) = (engine, track, pump, build, nested);
        Build();
        ShowWithoutTips(Window);
        pump();
        Tick();
        Window.AddHandler(InputElement.PointerPressedEvent, (_, e) => Heard = $"click {e.ClickCount} on {e.Source?.GetType().Name}, taken {e.Handled}, held by {e.Pointer.Captured?.GetType().Name}",
            Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>How the last press arrived.</summary>
    public string Heard { get; private set; } = "";

    public void Build()
    {
        _again = false;
        _ticks.Clear();
        Body = _build(new DeviceCardContext(Track.Id, _ticks.Add, () => { }, (_, _, _, _) => { }, _ => { }, _ => { }, () => 0, _ => { },
            _ticks.Add, () => { }, () => _again = true, _ => { }, () => { }, targetTrack: Track, nestedDrumRack: _nested?.Invoke(), tracks: _engine.Tracks, midi: _engine.Midi,
            transport: _engine.Transport, audio: _engine.Audio, mixer: _engine.Mixer, history: _engine.History));
        Window.Content = new Border { Width = 700, Height = 240, Margin = new Thickness(20), Child = Body };
    }

    public void Tick()
    {
        foreach (var tick in _ticks.ToArray()) tick();
        _pump();
        if (!_again) return;
        Build();
        _pump();
    }

    public T Find<T>(Func<T, bool>? which = null) where T : Control =>
        Body.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && (which is null || which(c)));

    public string[] Dirtied()
    {
        using (Window.CaptureRenderedFrame()) { }
        var renderer = typeof(TopLevel).GetProperty("Renderer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Window)!;
        var dirty = (System.Collections.IEnumerable)renderer.GetType().GetField("_dirty", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(renderer)!;
        foreach (var tick in _ticks.ToArray()) tick();
        var found = dirty.Cast<Visual>().Select(v => v.GetType().Name).ToArray();
        _pump();
        return found;
    }

    public Point At(Control c, double x, double y) => c.TranslatePoint(new Point(c.Bounds.Width * x, c.Bounds.Height * y), Window)!.Value;
    public void Press(Point at)
    {
        // Two presses close together would be a double click.
        if (Math.Abs(at.X - _pressed.X) < 8 && Math.Abs(at.Y - _pressed.Y) < 8) Thread.Sleep(550);
        _pressed = at;
        Window.MouseDown(at, MouseButton.Left);
        _pump();
    }
    public void Move(Point at) { Window.MouseMove(at, RawInputModifiers.LeftMouseButton); _pump(); }
    public void Release(Point at) { Window.MouseUp(at, MouseButton.Left); _pump(); Tick(); }
    public void Esc() { Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None); _pump(); }
    public void Click(string text)
    {
        // A tab or a button, not a caption of the same name.
        var title = Body.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == text && t.IsEffectivelyVisible)
            .OrderBy(t => t.GetVisualAncestors().OfType<Border>().FirstOrDefault()?.Cursor is null).First();
        var at = At(title, 0.5, 0.5);
        Window.MouseDown(at, MouseButton.Left); Window.MouseUp(at, MouseButton.Left);
        Window.MouseMove(new Point(2, 2), RawInputModifiers.None);
        _pump();
        Tick();
    }
    public void Dispose() { Window.Close(); _pump(); }

    // An edge drawn in two parts may be a shade off; what is stale is off by far more.
    public static string? Differs(byte[] a, byte[] b, int width)
    {
        const int Shade = 40;   // and more than a corner's pixels
        int count = 0, x0 = int.MaxValue, y0 = int.MaxValue, x1 = 0, y1 = 0;
        for (int i = 0; i < a.Length; i++)
        {
            if (Math.Abs(a[i] - b[i]) <= Shade) continue;
            int x = i / 4 % width, y = i / 4 / width;
            (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
            count++;
        }
        return count > 20 ? $"{x0},{y0}-{x1},{y1} ({count})" : null;
    }

    /// <summary>Where the window shows something else than a full redraw would.</summary>
    public static string? Stale(Window window, Action pump)
    {
        byte[] shown = Frame(window);
        foreach (var v in window.GetVisualDescendants()) v.InvalidateVisual();
        pump();
        return Differs(shown, Frame(window), (int)window.Width);
    }

    public static byte[] Frame(Window window)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var bytes = new byte[pixels.RowBytes * pixels.Size.Height];
        System.Runtime.InteropServices.Marshal.Copy(pixels.Address, bytes, 0, bytes.Length);
        return bytes;
    }
}
