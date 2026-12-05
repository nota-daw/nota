// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// One tool call in the Assistant's chat (specs/124 contracts/ui.md § Tool step). Collapsed it is
// one quiet line — how it went (a turning ring while it runs, a green tick, a cross), what the
// tool does to the project (eye: reads, pencil: changes, bin: removes), the call in words ("Add
// MIDI clip · Drums") and its time. Clicked, it opens to the tool's API name, the call's
// arguments and its result as formatted JSON, which can be copied.
//
// The view stays while the call runs and finishes: Update swaps the ring for the tick with a
// short colour change, and a step that arrives during a request slides in.

using System;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Nota.Application.Assistant;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class ToolStepView : StackPanel
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private static readonly TimeSpan Appear = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(160);

    private ToolStep _step;
    private readonly Glyph _caret = new(GlyphKind.CaretRight) { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center };
    private readonly Glyph _state = new(GlyphKind.Spinner) { Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Glyph _safety = new(GlyphKind.Eye) { Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title = new() { FontFamily = NotaFonts.UiFamily, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new()
    {
        FontFamily = NotaFonts.UiFamily,
        FontSize = 11,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Button _header;
    private readonly Turning _turning = new() { Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center };
    private Control? _details;
    private CancellationTokenSource? _spin;
    private bool _slideIn;

    public string CallId => _step.CallId;

    /// <param name="slideIn">The step arrived during a request (not a chat being opened): it slides in.</param>
    public ToolStepView(ToolStep step, bool slideIn = false)
    {
        _step = step;
        Spacing = 4;
        _caret.Foreground = NotaPalette.TextTertiary;
        _safety.Foreground = NotaPalette.TextTertiary;
        _title.Foreground = NotaPalette.TextSecondary;
        _turning.Child = _state;
        _state.Transitions = [new BrushTransition { Property = Glyph.ForegroundProperty, Duration = Settle, Easing = new CubicEaseOut() }];
        _status.Transitions = [new BrushTransition { Property = TextBlock.ForegroundProperty, Duration = Settle, Easing = new CubicEaseOut() }];

        _header = new Button
        {
            Classes = { "ghost" },
            Padding = new Thickness(2, 1),
            Height = double.NaN,
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { _caret, _turning, _safety, _title, _status },
            },
        };
        _header.Click += (_, _) => Toggle();
        Children.Add(_header);
        Show(step, animate: false);

        _slideIn = slideIn;
    }

    /// <summary>The same call, further on (its result or error arrived).</summary>
    public void Update(ToolStep step)
    {
        bool wasRunning = Running(_step);
        _step = step;
        Show(step, animate: wasRunning && !Running(step));
        if (_details is not null)
        {
            // The details follow the step.
            bool open = _details.IsVisible;
            Children.Remove(_details);
            _details = null;
            if (open) Toggle();
            else _caret.Kind = GlyphKind.CaretRight;
        }
    }

    private static bool Running(ToolStep s) => s.ResultJson is null && s.Error is null;

    private void Show(ToolStep step, bool animate)
    {
        bool running = Running(step);
        bool failed = step.Error is not null;
        _safety.Kind = SafetyGlyph(step.Safety);
        _title.Text = step.Subject is { Length: > 0 } subject ? ToolStep.Title(step.Tool) + " · " + subject : ToolStep.Title(step.Tool);
        _status.Text = running ? Loc.T("assistant.tools.running") : failed ? Problem(step) : Loc.F("assistant.model.step_ms", step.DurationMs);

        _state.Kind = running ? GlyphKind.Spinner : failed ? GlyphKind.Cross : GlyphKind.Check;
        _state.Foreground = running ? NotaPalette.TextTertiary : failed ? NotaPalette.Warning : NotaPalette.Success;
        _status.Foreground = failed ? NotaPalette.Warning : NotaPalette.TextTertiary;
        if (running) Spin(); else StopSpin();
        if (animate) Pop();

        ToolTip.SetTip(_header, SafetyTip(step.Safety));
        Avalonia.Automation.AutomationProperties.SetName(_header, _title.Text + " — " + _status.Text);
    }

    // ---- motion ----------------------------------------------------------------------------
    // The fade and the turning ring are key-frame animations of a control's own property; the
    // rise and the tick's growth are transitions on a transform. A motion that can't run is
    // skipped: it never stops the chat.

    private readonly TranslateTransform _shift = new();
    private readonly ScaleTransform _grow = new();

    private static void Run(Animation anim, Visual target, CancellationToken ct = default)
    {
        try { _ = anim.RunAsync(target, ct).ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted); }
        catch (Exception e) { Console.Error.WriteLine("[assistant] animation skipped: " + e.Message); }
    }

    private static Animation Tween(TimeSpan duration, Easing easing, AvaloniaProperty property, double from, double to) => new()
    {
        Duration = duration,
        Easing = easing,
        FillMode = FillMode.Forward,
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(property, from) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(property, to) } },
        },
    };

    // A step that arrives during a request fades in and rises 6 px into place.
    private void SlideIn()
    {
        _shift.Transitions = [new DoubleTransition { Property = TranslateTransform.YProperty, Duration = Appear, Easing = new CubicEaseOut() }];
        _shift.Y = 6;
        RenderTransform = _shift;
        Run(Tween(Appear, new CubicEaseOut(), OpacityProperty, 0, 1), this);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _shift.Y = 0, Avalonia.Threading.DispatcherPriority.Render);
    }

    // The ring turns while the call runs.
    private void Spin()
    {
        if (_spin is not null || VisualRoot is null) return;
        _spin = new CancellationTokenSource();
        var anim = Tween(TimeSpan.FromMilliseconds(900), new LinearEasing(), Turning.AngleProperty, 0, 360);
        anim.IterationCount = IterationCount.Infinite;
        anim.FillMode = FillMode.None;
        Run(anim, _turning, _spin.Token);
    }

    private void StopSpin()
    {
        _spin?.Cancel();
        _spin = null;
        _turning.Angle = 0;
    }

    // The tick (or cross) grows into place as its colour settles.
    private void Pop()
    {
        _grow.Transitions = null;
        _grow.ScaleX = _grow.ScaleY = 0.4;
        _grow.Transitions =
        [
            new DoubleTransition { Property = ScaleTransform.ScaleXProperty, Duration = Settle, Easing = new BackEaseOut() },
            new DoubleTransition { Property = ScaleTransform.ScaleYProperty, Duration = Settle, Easing = new BackEaseOut() },
        ];
        _state.RenderTransformOrigin = RelativePoint.Center;
        _state.RenderTransform = _grow;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _grow.ScaleX = _grow.ScaleY = 1, Avalonia.Threading.DispatcherPriority.Render);
    }

    /// <summary>Holds the state glyph and turns it by <see cref="Angle"/> degrees.</summary>
    private sealed class Turning : Decorator
    {
        public static readonly StyledProperty<double> AngleProperty = AvaloniaProperty.Register<Turning, double>(nameof(Angle));
        private readonly RotateTransform _rotate = new();

        public double Angle { get => GetValue(AngleProperty); set => SetValue(AngleProperty, value); }

        public Turning()
        {
            RenderTransformOrigin = RelativePoint.Center;
            RenderTransform = _rotate;
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == AngleProperty) _rotate.Angle = Angle;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_slideIn) { _slideIn = false; SlideIn(); }
        if (Running(_step)) Spin();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        StopSpin();
    }

    // ---- details ---------------------------------------------------------------------------

    private void Toggle()
    {
        if (_details is null)
        {
            _details = Details();
            Children.Add(_details);
        }
        else _details.IsVisible = !_details.IsVisible;
        _caret.Kind = _details.IsVisible ? GlyphKind.CaretDown : GlyphKind.CaretRight;
    }

    private Control Details()
    {
        string md = "`" + _step.Tool + "`\n\n**" + Loc.T("assistant.tools.arguments") + "**\n\n```json\n" + Pretty(_step.ArgumentsJson) + "\n```\n\n";
        if (_step.Error is { } error) md += "**" + Loc.T("assistant.tools.error") + "**\n\n```\n" + error + "\n```";
        else if (_step.ResultJson is { } result) md += "**" + Loc.T("assistant.tools.result") + "**\n\n```json\n" + Pretty(result) + "\n```";
        var view = new MarkdownView { Markdown = md };
        var copy = new Button
        {
            Classes = { "ghost" },
            Height = 22,
            Padding = new Thickness(6, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = NotaPalette.TextTertiary,
            Content = new Glyph(GlyphKind.Copy),
        };
        ToolTip.SetTip(copy, Loc.T("assistant.copy"));
        Avalonia.Automation.AutomationProperties.SetName(copy, Loc.T("assistant.copy"));
        copy.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb) await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(cb, md);
        };
        return new Border
        {
            Margin = new Thickness(18, 0, 0, 0),
            Padding = new Thickness(8, 6),
            CornerRadius = NotaRadius.Group,
            Background = NotaPalette.SurfaceInset,
            // A long result (a project's overview) scrolls inside the step, not the chat.
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new ScrollViewer { Content = view, MaxHeight = 260, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
                    copy,
                },
            },
        };
    }

    // Why it failed, in the user's words where Nota knows them; a tool's own message otherwise.
    private static string Problem(ToolStep s) => s.Confirmation switch
    {
        Confirmation.Denied => Loc.T("assistant.tools.denied"),
        Confirmation.Cancelled => Loc.T("assistant.tools.stopped"),
        _ => s.Error!.Length > 80 ? s.Error[..80] + "…" : s.Error!,
    };

    private static GlyphKind SafetyGlyph(Safety s) => s switch
    {
        Safety.Read => GlyphKind.Eye,
        Safety.Change => GlyphKind.Edit,
        _ => GlyphKind.Trash,
    };

    private static string SafetyTip(Safety s) => s switch
    {
        Safety.Read => Loc.T("assistant.tools.safety_read"),
        Safety.Change => Loc.T("assistant.tools.safety_change"),
        _ => Loc.T("assistant.tools.safety_destroy"),
    };

    private static string Pretty(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "{}";
        try { return JsonSerializer.Serialize(JsonDocument.Parse(json).RootElement, Indented); }
        catch (JsonException) { return json; }
    }
}
