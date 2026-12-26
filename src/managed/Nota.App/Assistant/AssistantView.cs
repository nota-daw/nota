// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Assistant panel's body (specs/098, extended by specs/124 contracts/ui.md § Conversation):
// the conversation, the input and the Show me bar. A request runs as a turn of an
// IAssistantResponder off the UI thread; what the turn writes arrives through an ITurnSink —
// streamed text (drawn with a caret, at most once per frame), finished replies, tool steps,
// summaries. While a turn runs, Stop replaces Send and keeps what was written so far. Typing here
// never reaches the app's shortcuts or the computer-keyboard notes (MainWindow.Input skips text
// boxes), and Escape hands focus back to the main view.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Assistant;
using Nota.Application.Localization;
using Nota.Presentation.Assistant;

namespace Nota.App;

internal sealed class AssistantView : DockPanel
{
    private Conversation _conversation = new();
    private readonly IAssistantResponder _responder;
    private readonly StackPanel _messages = new() { Spacing = 14, Margin = new Thickness(12, 12, 12, 16) };
    private readonly ScrollViewer _scroll;
    private readonly TextBox _input;
    private readonly Button _send;
    private readonly Border _walkBar;
    private readonly Border _workingBar;
    private readonly Border _modeSwitch;
    private readonly Button _askCell, _actCell;
    private readonly Border _composer;
    private readonly AssistantRequest _request = new();
    private ConfirmationCard? _card;
    private readonly HeldReturn _return;
    private bool _recording;

    /// <summary>A link was clicked: nota-manual: and web links (open them), nota:showme/n.</summary>
    public event Action<ChatMessage, string>? LinkClicked;

    /// <summary>Escape in an empty input: give the keyboard back to the main view.</summary>
    public event Action? FocusOut;

    /// <summary>Another chat is shown.</summary>
    public event Action? ChatShown;

    /// <summary>The shown chat changed (a message added, replaced or inserted) — time to save it.</summary>
    public event Action<Conversation>? ConversationChanged;

    public Conversation Conversation => _conversation;

    /// <summary>Whether a turn is running.</summary>
    public bool IsBusy => _request.IsBusy;

    /// <summary>The Show me bar's host, above the input (ShowMeController fills it).</summary>
    public Border WalkthroughBar => _walkBar;

    public AssistantView(IAssistantResponder responder)
    {
        _responder = responder;
        _request.WaitingChanged += ShowWaiting;
        _return = new HeldReturn(this);

        // The composer: the chat's mode above a field as wide as the panel, with Send inside it,
        // shown once there is something to send (Stop while a request runs). No band of its own:
        // it sits on the chat's background.
        _input = new TextBox
        {
            Classes = { "search" },
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            MinHeight = 20,
            MaxHeight = 140,
            PlaceholderText = Loc.T("assistant.placeholder"),
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Avalonia.Automation.AutomationProperties.SetName(_input, Loc.T("assistant.placeholder"));
        _input.AddHandler(KeyDownEvent, OnInputKey, RoutingStrategies.Tunnel);
        _input.TextChanged += (_, _) => ShowSend();

        _send = new Button
        {
            Classes = { "primary" },
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            CornerRadius = NotaRadius.Group,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(6, 0, 0, 0),
        };
        _send.Click += (_, _) => { if (IsBusy) StopTurn(); else Send(); };

        var box = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        box.Children.Add(_input);
        Grid.SetColumn(_send, 1);
        box.Children.Add(_send);
        _composer = new Border
        {
            Background = NotaPalette.Well,
            CornerRadius = NotaRadius.Card,
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            Padding = new Thickness(10, 5, 5, 5),
            MinHeight = 38,
            Child = box,
            Cursor = new Cursor(StandardCursorType.Ibeam),
            Transitions = [new Avalonia.Animation.BrushTransition { Property = Border.BorderBrushProperty, Duration = TimeSpan.FromMilliseconds(120), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }],
        };
        // A click anywhere in the box types into the field; focus is the orange outline.
        _composer.PointerPressed += (_, _) => _input.Focus();
        _input.GotFocus += (_, _) => _composer.BorderBrush = NotaPalette.Accent;
        _input.LostFocus += (_, _) => _composer.BorderBrush = Brushes.Transparent;
        ShowRunning(false);

        // Ask / Act, per chat (FR-016a): Ask lets the model only read the project.
        _askCell = ModeCell(Loc.T("assistant.tools.ask"), ChatMode.Ask);
        _actCell = ModeCell(Loc.T("assistant.tools.act"), ChatMode.Act);
        _modeSwitch = new Border
        {
            Background = NotaPalette.Well,
            CornerRadius = NotaRadius.Group,
            Padding = new Thickness(2),
            Height = 24,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _askCell, _actCell } },
        };
        ToolTip.SetTip(_modeSwitch, Loc.T("assistant.tools.mode_tip"));

        var bottom = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(10, 6, 10, 10),
            Children = { _modeSwitch, _composer },
        };
        DockPanel.SetDock(bottom, Dock.Bottom);
        Children.Add(bottom);

        // While a request edits the project, Undo stops it first (R6) — say so.
        _workingBar = new Border
        {
            IsVisible = false,
            Background = NotaPalette.AccentSoft,
            Padding = new Thickness(12, 4),
            Child = new TextBlock
            {
                Text = Loc.T("assistant.tools.working"),
                FontFamily = NotaFonts.UiFamily,
                FontSize = 11,
                Foreground = NotaPalette.TextPrimary,
            },
        };
        DockPanel.SetDock(_workingBar, Dock.Bottom);
        Children.Add(_workingBar);

        _walkBar = new Border { IsVisible = false, Background = NotaPalette.Panel, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 0) };
        DockPanel.SetDock(_walkBar, Dock.Bottom);
        Children.Add(_walkBar);

        _scroll = new ScrollViewer
        {
            Content = _messages,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        Children.Add(_scroll);

        _conversation.Changed += OnConversationChanged;
        PaintMode();
        Rebuild();
    }

    public void FocusInput() => Dispatcher.UIThread.Post(() => _input.Focus(), DispatcherPriority.Input);

    /// <summary>Starts over with an empty chat (098's Clear; specs/124's New chat).</summary>
    public Task ClearAsync() => ShowAsync(new Conversation());

    /// <summary>Finish saving the current chat before detaching it.</summary>
    public async Task ShowAsync(Conversation conversation)
    {
        await StopTurnAsync();
        Show(conversation);
    }

    public void Show(Conversation conversation)
    {
        _conversation.Changed -= OnConversationChanged;
        _conversation = conversation;
        _conversation.Changed += OnConversationChanged;
        // A chat saved by a newer Nota is shown, not continued (data-model.md § ChatSession).
        _input.IsEnabled = _send.IsEnabled = !conversation.ReadOnly;
        _input.PlaceholderText = conversation.ReadOnly ? Loc.T("assistant.chats.read_only") : Loc.T("assistant.placeholder");
        _shown = -1;
        PaintMode();
        Rebuild();
        ChatShown?.Invoke();
    }

    /// <summary>Stops the running turn, if any. The reply keeps what was written so far.</summary>
    public void StopTurn()
    {
        if (_request.Stop()) _send.IsEnabled = false;
    }

    /// <summary>Stops the running turn and waits until it has ended — its edits closed into one
    /// Undo step (R6). Undo / Redo call this before acting.</summary>
    public Task StopTurnAsync()
    {
        var done = _request.Ended;
        StopTurn();
        return done;
    }

    /// <summary>Recording: requests answer from the manual only, so Ask is shown and the switch
    /// is off until it stops (FR-018).</summary>
    public void SetRecording(bool on)
    {
        if (_recording == on) return;
        _recording = on;
        PaintMode();
    }

    // ---- Ask / Act ---------------------------------------------------------------------------

    private Button ModeCell(string label, ChatMode mode)
    {
        var cell = new Button
        {
            Classes = { "ghost" },
            Focusable = true,
            IsTabStop = true,
            CornerRadius = NotaRadius.Cell,
            Padding = new Thickness(8, 0),
            FontFamily = NotaFonts.UiFamily,
            FontSize = 11,
            MinHeight = 0,
            Height = double.NaN,
            VerticalAlignment = VerticalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = label,
        };
        cell.Click += (_, _) =>
        {
            if (IsBusy || _recording || _conversation.ReadOnly || _conversation.Mode == mode) return;
            _conversation.Mode = mode;
            PaintMode();
            if (_conversation.Messages.Count > 0) ConversationChanged?.Invoke(_conversation);
        };
        return cell;
    }

    private void PaintMode()
    {
        var shown = _recording ? ChatMode.Ask : _conversation.Mode;
        foreach (var (text, mode) in new[] { (_askCell, ChatMode.Ask), (_actCell, ChatMode.Act) })
        {
            bool on = mode == shown;
            text.Background = on ? NotaPalette.AccentSoft : Brushes.Transparent;
            text.Foreground = _recording ? NotaPalette.TextDisabled : on ? NotaPalette.TextPrimary : NotaPalette.TextSecondary;
            text.FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal;
        }
        _modeSwitch.IsEnabled = !IsBusy && !_recording && !_conversation.ReadOnly;
        ToolTip.SetTip(_modeSwitch, _recording ? Loc.T("assistant.tools.mode_recording") : Loc.T("assistant.tools.mode_tip"));
    }

    // ---- the confirmation card -------------------------------------------------------------

    private void ShowWaiting()
    {
        if (_card is { } old)
        {
            bool focused = old.IsKeyboardFocusWithin;
            _messages.Children.Remove(old);
            _card = null;
            if (focused) FocusInput();
        }
        if (_request.Waiting is not { } asked) return;
        if (_pendingLabel is not null) _messages.Children.Remove(_pendingLabel);   // waiting on the user now
        _card = new ConfirmationCard(asked.What, a => _request.Answer(asked, a), _return);
        _messages.Children.Add(_card);
        ScrollToEnd();
        // Return allows, so the card takes the keyboard only from an empty input: not from words being
        // typed there, nor from a button of the panel (Show me's Next) or another part of Nota.
        if (string.IsNullOrEmpty(_input.Text) && (_input.IsKeyboardFocusWithin || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null))
            _card.TakeFocus();
    }

    private void ShowEditing(bool on) => _workingBar.IsVisible = on;

    // Send appears once there is something to send; Stop stays while a request runs.
    private void ShowSend() =>
        _send.IsVisible = IsBusy || !string.IsNullOrWhiteSpace(_input.Text);

    /// <summary>Ask a question as if typed (the example chips, tests).</summary>
    public void Ask(string question)
    {
        _input.Text = question;
        Send();
    }

    private void OnInputKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            if (!IsBusy) Send();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && string.IsNullOrEmpty(_input.Text))
        {
            FocusOut?.Invoke();
            e.Handled = true;
        }
    }

    private async void Send()
    {
        string q = (_input.Text ?? "").Trim();
        if (q.Length == 0 || IsBusy || _conversation.ReadOnly) return;
        if (q.Length > 2000) q = q[..2000];   // pasted text: search on its start
        _input.Text = "";
        var conv = _conversation;
        var history = conv.Messages.ToList();
        var stop = _request.Begin();
        conv.Add(ChatMessage.FromUser(q));
        ShowRunning(true);
        PaintMode();
        var sink = new UiSink(this, conv);
        var mode = _recording ? ChatMode.Ask : conv.Mode;
        try
        {
            await Task.Run(() => _responder.RunTurnAsync(history, q, mode, sink, stop), stop);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            // Something the responder didn't expect: say so in the chat, never close Nota.
            Console.Error.WriteLine("[assistant] turn failed: " + ex);
            sink.DiscardText();
            sink.Add(new ChatMessage(ChatRole.Assistant, Loc.F("assistant.turn_failed", ex.Message), [], [], DateTime.Now));
        }
        // After everything the sink posted (same priority, so in order).
        Dispatcher.UIThread.Post(() => _request.End(() =>
        {
            _send.IsEnabled = !_conversation.ReadOnly;
            ShowRunning(false);
            PaintMode();
            ClearLive();
            ShowEditing(false);
        }));
    }

    private void OnConversationChanged()
    {
        Rebuild();
        ConversationChanged?.Invoke(_conversation);
    }

    // ---- the turn's sink: everything to the UI thread, text at most once per frame -------------

    private sealed class UiSink(AssistantView view, Conversation conv) : ITurnSink
    {
        private readonly StringBuilder _text = new();
        private bool _flushQueued;

        private bool Current => ReferenceEquals(view._conversation, conv);

        public void AppendText(string delta)
        {
            lock (_text)
            {
                _text.Append(delta);
                if (_flushQueued) return;
                _flushQueued = true;
            }
            Dispatcher.UIThread.Post(() =>
            {
                string text;
                lock (_text) { text = _text.ToString(); _flushQueued = false; }
                if (Current) view.ShowLive(text);
            }, DispatcherPriority.Normal);
        }

        public void DiscardText()
        {
            lock (_text) _text.Clear();
            Dispatcher.UIThread.Post(() => { if (Current) view.ShowLive(""); }, DispatcherPriority.Normal);
        }

        public void Add(ChatMessage message)
        {
            bool reply = message.Role == ChatRole.Assistant;
            bool edits = message.Step is { Safety: not Safety.Read };
            if (reply) lock (_text) _text.Clear();
            Dispatcher.UIThread.Post(() =>
            {
                if (reply && Current) view.ClearLive();
                if (edits && Current && view.IsBusy) view.ShowEditing(true);
                conv.Add(message);
            }, DispatcherPriority.Normal);
        }

        public void Replace(ChatMessage old, ChatMessage now) =>
            Dispatcher.UIThread.Post(() => conv.Replace(old, now), DispatcherPriority.Normal);

        public void Insert(int index, ChatMessage message) =>
            Dispatcher.UIThread.Post(() => conv.Insert(index, message), DispatcherPriority.Normal);

        public void Status(TurnStatus status, string? model = null) =>
            Dispatcher.UIThread.Post(() => { if (Current) view.ShowStatus(status, model); }, DispatcherPriority.Normal);

        // FR-016: the card at the end of the chat; the request waits for the answer (Stop cancels).
        // Queued behind the step it is about.
        public Task<ConfirmationAnswer> AskConfirmationAsync(ToolStep step, string what, CancellationToken ct) =>
            Dispatcher.UIThread.InvokeAsync(
                () => Current ? view._request.AskAsync(what) : Task.FromCanceled<ConfirmationAnswer>(new CancellationToken(true)),
                DispatcherPriority.Normal);
    }

    // ---- drawing ---------------------------------------------------------------------------

    private TextBlock? _pendingLabel;
    private MarkdownView? _live;
    // What the running turn waits for, and since when: the label counts the seconds, so a model
    // that takes minutes to load or read the request is visibly still working.
    private string _statusText = "";
    private DateTime _statusSince;
    private DispatcherTimer? _statusTimer;

    private void ShowRunning(bool on)
    {
        string label = on ? Loc.T("assistant.model.stop") : Loc.T("assistant.send");
        _send.Content = new Glyph(on ? GlyphKind.Stop : GlyphKind.Send, on ? 10 : 14);
        Avalonia.Automation.AutomationProperties.SetName(_send, label);
        ToolTip.SetTip(_send, label);
        _send.Classes.Set("primary", !on);
        ShowSend();
        if (on)
        {
            _pendingLabel ??= new TextBlock
            {
                Foreground = NotaPalette.TextTertiary,
                FontFamily = NotaFonts.UiFamily,
                FontSize = 12,
            };
            _statusTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => PaintStatus());
            ShowStatus(TurnStatus.Searching, null);
            _statusTimer.Start();
        }
        else
        {
            _statusTimer?.Stop();
            if (_pendingLabel is not null) _messages.Children.Remove(_pendingLabel);
        }
    }

    // The label below the chat while a turn waits for the model (it goes when text arrives).
    private void ShowStatus(TurnStatus status, string? model)
    {
        if (_pendingLabel is null || !IsBusy) return;
        _statusText = status switch
        {
            TurnStatus.Loading => Loc.F("assistant.status_loading", model ?? ""),
            TurnStatus.Thinking => Loc.F("assistant.status_thinking", model ?? ""),
            _ => Loc.T("assistant.searching"),
        };
        _statusSince = DateTime.UtcNow;
        PaintStatus();
        if (_live is null && _card is null && !_messages.Children.Contains(_pendingLabel))
        {
            _messages.Children.Add(_pendingLabel);
            ScrollToEnd();
        }
    }

    private void PaintStatus()
    {
        if (_pendingLabel is null) return;
        int s = (int)(DateTime.UtcNow - _statusSince).TotalSeconds;
        _pendingLabel.Text = s < 3 ? _statusText : Loc.F("assistant.status_elapsed", _statusText, s);
    }

    // The reply being written: its Markdown so far with a caret, below the messages.
    private void ShowLive(string text)
    {
        if (text.Length == 0) { ClearLive(); return; }
        if (_pendingLabel is not null) _messages.Children.Remove(_pendingLabel);
        if (_live is null)
        {
            _live = new MarkdownView();
            _messages.Children.Add(_live);
        }
        _live.Markdown = text + " ▍";
        ScrollToEnd();
    }

    private void ClearLive()
    {
        if (_live is null) return;
        _messages.Children.Remove(_live);
        _live = null;
    }

    // Controls for the messages shown so far; a new message is appended, not the whole list
    // rebuilt (a long conversation stays quick). A replaced or inserted message, another chat or
    // a cleared one redraws everything.
    private int _shown = -1;
    private int _revision;

    // The tool steps shown, by message index, and the chat they belong to.
    private readonly Dictionary<int, ToolStepView> _stepViews = new();
    private Conversation? _stepsOf;

    private ToolStepView StepView(int index, ToolStep step, Dictionary<int, ToolStepView> kept)
    {
        if (kept.TryGetValue(index, out var view)) view.Update(step);
        else view = new ToolStepView(step, slideIn: IsBusy);
        _stepViews[index] = view;
        _stepsOf = _conversation;
        return view;
    }

    private void Rebuild()
    {
        var msgs = _conversation.Messages;
        // A step whose result arrived keeps its view (it changes state in place, animated).
        var steps = new Dictionary<int, ToolStepView>();
        if (_shown < 0 || msgs.Count < _shown || _revision != _conversation.Revision)
        {
            if (ReferenceEquals(_stepsOf, _conversation))
                foreach (var (i, v) in _stepViews)
                    if (i < msgs.Count && msgs[i].Step is { } s && s.CallId == v.CallId) steps[i] = v;
            _stepViews.Clear();
            _messages.Children.Clear();
            _live = null;
            _shown = 0;
            _revision = _conversation.Revision;
            if (msgs.Count == 0) { _messages.Children.Add(EmptyState()); return; }
        }
        if (_shown == 0) _messages.Children.Clear();   // the empty state goes with the first message
        if (_pendingLabel is not null) _messages.Children.Remove(_pendingLabel);
        if (_live is not null) _messages.Children.Remove(_live);
        for (; _shown < msgs.Count; _shown++)
        {
            var m = msgs[_shown];
            _messages.Children.Add(m.Role switch
            {
                ChatRole.User => UserBubble(m),
                ChatRole.Tool => StepView(_shown, m.Step!, steps),
                ChatRole.Summary => SummaryMarker(),
                _ => ReplyBlock(m),
            });
        }
        if (_card is not null) { _messages.Children.Remove(_card); _messages.Children.Add(_card); }
        if (_live is not null) _messages.Children.Add(_live);
        else if (IsBusy && _pendingLabel is not null && _card is null && msgs.Count > 0 && msgs[^1].Role is ChatRole.User or ChatRole.Tool)
            _messages.Children.Add(_pendingLabel);
        ScrollToEnd();
    }

    private void ScrollToEnd() => Dispatcher.UIThread.Post(() => _scroll.ScrollToEnd(), DispatcherPriority.Background);

    private Control EmptyState()
    {
        var stack = new StackPanel { Spacing = 10 };
        var intro = new MarkdownView { Markdown = Loc.T("assistant.intro") };
        stack.Children.Add(intro);
        foreach (var q in new[] { Loc.T("assistant.example_1"), Loc.T("assistant.example_2"), Loc.T("assistant.example_3") })
        {
            var chip = new Button
            {
                Classes = { "chip" },
                Content = new TextBlock { Text = q, TextWrapping = TextWrapping.Wrap },
                HorizontalAlignment = HorizontalAlignment.Left,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 6),
                Height = double.NaN,
            };
            chip.Click += (_, _) => Ask(q);
            stack.Children.Add(chip);
        }
        return stack;
    }

    private static Control UserBubble(ChatMessage m) => new Border
    {
        HorizontalAlignment = HorizontalAlignment.Right,
        MaxWidth = 300,
        Background = NotaPalette.SurfaceRaised,
        CornerRadius = NotaRadius.Group,
        Padding = new Thickness(10, 7),
        Child = new SelectableTextBlock
        {
            Text = m.Markdown,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = NotaFonts.UiFamily,
            FontSize = 12,
            Foreground = NotaPalette.TextPrimary,
            SelectionBrush = NotaPalette.AccentSoft,
        },
    };

    private Control ReplyBlock(ChatMessage m)
    {
        var md = new MarkdownView { Markdown = m.Markdown };
        md.LinkClicked += url => LinkClicked?.Invoke(m, url);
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
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb) await cb.SetTextAsync(m.Markdown);
        };
        var stack = new StackPanel { Spacing = 2 };
        // FR-011: the model didn't answer — say so above what the manual says.
        if (m.FallbackReason is { Length: > 0 } reason)
            stack.Children.Add(new TextBlock
            {
                Text = reason,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = NotaFonts.UiFamily,
                FontSize = 11,
                Foreground = NotaPalette.TextTertiary,
                Margin = new Thickness(0, 0, 0, 6),
            });
        stack.Children.Add(md);
        stack.Children.Add(copy);
        return stack;
    }

    // FR-027: earlier messages stay for the user; the model sees their summary from here on.
    private static Control SummaryMarker()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), Margin = new Thickness(0, 2) };
        Border Line() => new() { Height = 1, Background = NotaPalette.Seam, VerticalAlignment = VerticalAlignment.Center };
        var left = Line();
        var right = Line();
        Grid.SetColumn(right, 2);
        var text = new TextBlock
        {
            Text = Loc.T("assistant.model.compacted"),
            FontFamily = NotaFonts.UiFamily,
            FontSize = 10,
            Foreground = NotaPalette.TextTertiary,
            Margin = new Thickness(8, 0),
        };
        Grid.SetColumn(text, 1);
        grid.Children.Add(left);
        grid.Children.Add(text);
        grid.Children.Add(right);
        return grid;
    }
}
