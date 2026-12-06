// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application.Assistant;
using Nota.Application.Localization;

internal static class AssistantUiChecks
{
    public static int Run(Action<bool, string> check)
    {
        int failures = 0;
        void Expect(bool condition, string label)
        {
            check(condition, label);
            if (!condition) failures++;
        }

        var responder = new StoppingResponder();
        var view = new AssistantView(responder);
        var window = new Window { Content = view, Width = 380, Height = 540 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Button Mode(string key) =>
            view.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Loc.T(key)));

        var ask = Mode("assistant.tools.ask");
        Expect(ask.IsTabStop && ask.Focus(NavigationMethod.Tab) && ask.IsKeyboardFocusWithin, "Ask receives keyboard focus");
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Expect(view.Conversation.Mode == ChatMode.Ask, "Space selects Ask");

        var original = view.Conversation;
        int saved = 0;
        view.ConversationChanged += chat =>
        {
            if (ReferenceEquals(chat, original)) saved = chat.Messages.Count;
        };

        view.Ask("test");
        Expect(responder.Started.Task.Wait(TimeSpan.FromSeconds(3)), "the turn starts");
        Expect(!ask.IsEffectivelyEnabled, "the mode switch is disabled during a turn");

        view.StopTurn();
        var finished = view.StopTurnAsync();
        var switched = view.ClearAsync();
        Expect(view.IsBusy && !finished.IsCompleted && !switched.IsCompleted, "Stop waits for the turn before Undo or a chat switch");
        Expect(ReferenceEquals(view.Conversation, original), "the old chat stays open until final updates are saved");

        responder.Finish.TrySetResult();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        _ = switched.ContinueWith(_ => timeout.Cancel(), TaskScheduler.Default);
        Dispatcher.UIThread.MainLoop(timeout.Token);
        Expect(finished.IsCompletedSuccessfully && switched.IsCompletedSuccessfully && !view.IsBusy,
            "Undo and the chat switch can proceed when the turn finishes");
        Expect(!ReferenceEquals(view.Conversation, original) && saved == 2 && responder.Cancelled,
            "the cancelled turn saves its final message to the original chat");

        window.Close();
        return failures == 0 ? 0 : 1;
    }

    private sealed class StoppingResponder : IAssistantResponder
    {
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Cancelled;

        public Task<ChatMessage> ReplyAsync(string question, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public async Task RunTurnAsync(IReadOnlyList<ChatMessage> history, string request, ChatMode mode, ITurnSink sink, CancellationToken ct)
        {
            Started.TrySetResult();
            await Finish.Task.ConfigureAwait(false);
            Cancelled = ct.IsCancellationRequested;
            sink.Add(new ChatMessage(ChatRole.Assistant, "Partial reply", [], [], DateTime.UtcNow));
        }
    }
}
