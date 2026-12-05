// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Assistant panel's body (specs/098, extended by specs/124 contracts/ui.md § Conversation):
// the conversation, the input and the Show me bar. A request runs as a turn of an
// IAssistantResponder off the UI thread; what the turn writes arrives through an ITurnSink —
// streamed text (drawn with a caret, at most once per frame), finished replies, tool steps,
// summaries. While a turn runs, Stop replaces Send and keeps what was written so far. Typing here
// never reaches the app's shortcuts or the computer-keyboard notes (MainWindow.Input skips text
// boxes), and Escape hands focus back to the main view.

using System;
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
    private CancellationTokenSource? _turn;

    /// <summary>A link was clicked: nota-manual: and web links (open them), nota:showme/n.</summary>
    public event Action<ChatMessage, string>? LinkClicked;

    /// <summary>Escape in an empty input: give the keyboard back to the main view.</summary>
    public event Action? FocusOut;

    /// <summary>The shown chat changed (a message added, replaced or inserted) — time to save it.</summary>
    public event Action<Conversation>? ConversationChanged;

    public Conversation Conversation => _conversation;

    /// <summary>Whether a turn is running.</summary>
    public bool IsBusy => _turn is not null;

    /// <summary>The Show me bar's host, above the input (ShowMeController fills it).</summary>
    public Border WalkthroughBar => _walkBar;

    public AssistantView(IAssistantResponder responder)
    {
        _responder = responder;

        _input = new TextBox
        {
            Classes = { "field" },
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 120,
            MinHeight = 30,
            PlaceholderText = Loc.T("assistant.placeholder"),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        Avalonia.Automation.AutomationProperties.SetName(_input, Loc.T("assistant.placeholder"));
        _input.AddHandler(KeyDownEvent, OnInputKey, RoutingStrategies.Tunnel);

        _send = new Button
        {
            Classes = { "primary" },
            Height = 30,
            Padding = new Thickness(12, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(6, 0, 0, 0),
        };
        _send.Click += (_, _) => { if (IsBusy) StopTurn(); else Send(); };
        ShowRunning(false);

        var inputRow = new DockPanel { Margin = new Thickness(10, 8, 10, 10) };
        DockPanel.SetDock(_send, Dock.Right);
        inputRow.Children.Add(_send);
        inputRow.Children.Add(_input);
        var bottom = new Border
        {
            BorderBrush = NotaPalette.Seam,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Background = NotaPalette.Panel,
            Child = inputRow,
        };
        DockPanel.SetDock(bottom, Dock.Bottom);
        Children.Add(bottom);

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
        Rebuild();
    }

    public void FocusInput() => Dispatcher.UIThread.Post(() => _input.Focus(), DispatcherPriority.Input);

    /// <summary>Starts over with an empty chat (098's Clear; specs/124's New chat).</summary>
    public void Clear() => Show(new Conversation());

    /// <summary>Shows another chat; a running turn stops first (it finishes into its own chat).</summary>
    public void Show(Conversation conversation)
    {
        StopTurn();
        _conversation.Changed -= OnConversationChanged;
        _conversation = conversation;
        _conversation.Changed += OnConversationChanged;
        // A chat saved by a newer Nota is shown, not continued (data-model.md § ChatSession).
        _input.IsEnabled = _send.IsEnabled = !conversation.ReadOnly;
        _input.PlaceholderText = conversation.ReadOnly ? Loc.T("assistant.chats.read_only") : Loc.T("assistant.placeholder");
        _shown = -1;
        Rebuild();
    }

    /// <summary>Stops the running turn, if any. The reply keeps what was written so far.</summary>
    public void StopTurn()
    {
        if (_turn is null) return;
        _turn.Cancel();
        _turn = null;
        ShowRunning(false);
    }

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
        if (q.Length == 0 || IsBusy) return;
        if (q.Length > 2000) q = q[..2000];   // pasted text: search on its start
        _input.Text = "";
        var conv = _conversation;
        var history = conv.Messages.ToList();
        var cts = _turn = new CancellationTokenSource();
        conv.Add(ChatMessage.FromUser(q));
        ShowRunning(true);
        var sink = new UiSink(this, conv);
        try
        {
            await Task.Run(() => _responder.RunTurnAsync(history, q, conv.Mode, sink, cts.Token), cts.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[assistant] turn failed: " + ex.Message);
            sink.Add(AssistantReply.Unavailable());
        }
        // After everything the sink posted (same priority, so in order).
        Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(_turn, cts)) { _turn = null; ShowRunning(false); }
            if (ReferenceEquals(conv, _conversation)) ClearLive();
        });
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
            if (reply) lock (_text) _text.Clear();
            Dispatcher.UIThread.Post(() =>
            {
                if (reply && Current) view.ClearLive();
                conv.Add(message);
            }, DispatcherPriority.Normal);
        }

        public void Replace(ChatMessage old, ChatMessage now) =>
            Dispatcher.UIThread.Post(() => conv.Replace(old, now), DispatcherPriority.Normal);

        public void Insert(int index, ChatMessage message) =>
            Dispatcher.UIThread.Post(() => conv.Insert(index, message), DispatcherPriority.Normal);

        // The confirmation card comes with the tools (specs/124 US3); until then nothing destructive is offered.
        public Task<ConfirmationAnswer> AskConfirmationAsync(ToolStep step, string what, CancellationToken ct) =>
            Task.FromResult(ConfirmationAnswer.Deny);
    }

    // ---- drawing ---------------------------------------------------------------------------

    private TextBlock? _pendingLabel;
    private MarkdownView? _live;

    private void ShowRunning(bool on)
    {
        string label = on ? Loc.T("assistant.model.stop") : Loc.T("assistant.send");
        _send.Content = label;
        Avalonia.Automation.AutomationProperties.SetName(_send, label);
        _send.Classes.Set("primary", !on);
        if (on)
        {
            _pendingLabel ??= new TextBlock
            {
                Text = Loc.T("assistant.searching"),
                Foreground = NotaPalette.TextTertiary,
                FontFamily = NotaFonts.UiFamily,
                FontSize = 12,
            };
            if (!_messages.Children.Contains(_pendingLabel)) _messages.Children.Add(_pendingLabel);
            ScrollToEnd();
        }
        else if (_pendingLabel is not null) _messages.Children.Remove(_pendingLabel);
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

    private void Rebuild()
    {
        var msgs = _conversation.Messages;
        if (_shown < 0 || msgs.Count < _shown || _revision != _conversation.Revision)
        {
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
                ChatRole.Tool => ToolRow(m),
                ChatRole.Summary => SummaryMarker(),
                _ => ReplyBlock(m),
            });
        }
        if (_live is not null) _messages.Children.Add(_live);
        else if (_turn is not null && _pendingLabel is not null && msgs.Count > 0 && msgs[^1].Role == ChatRole.User)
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

    // One tool call, collapsed to a line (the full step view comes with the tools, specs/124 US3).
    private static Control ToolRow(ChatMessage m)
    {
        var s = m.Step!;
        var brush = s.Error is null ? NotaPalette.TextTertiary : NotaPalette.Warning;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new Glyph(s.Error is null ? GlyphKind.Check : GlyphKind.Cross) { Foreground = brush, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock
                {
                    Text = s.Tool + " · " + Loc.F("assistant.model.step_ms", s.DurationMs),
                    FontFamily = NotaFonts.ValuesFamily,
                    FontSize = 11,
                    Foreground = brush,
                },
            },
        };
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
