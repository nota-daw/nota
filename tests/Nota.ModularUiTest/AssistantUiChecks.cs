// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application.Assistant;
using Nota.Application.Localization;

internal static class AssistantUiChecks
{
    public static int Run(Action<bool, string> check, string? shots = null)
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
        Confirmations(Expect);
        Highlights(Expect, shots);
        InMainWindow(Expect, shots);
        return failures == 0 ? 0 : 1;
    }

    // Two destructive calls in one request, as ModelResponder runs them: one after the other.
    private static void Confirmations(Action<bool, string> check)
    {
        foreach (var (name, answer, want) in new (string, Action<Window>, string)[]
        {
            ("Return on the card", w => Tap(w, PhysicalKey.Enter), "Allow"),
            ("Escape on the card", w => Tap(w, PhysicalKey.Escape), "Deny"),
            ("Return on Deny", w => { Pick(w, "assistant.tools.deny").Focus(NavigationMethod.Tab); Tap(w, PhysicalKey.Enter); }, "Deny"),
            ("Space on Deny", w => { Pick(w, "assistant.tools.deny").Focus(NavigationMethod.Tab); Tap(w, PhysicalKey.Space); }, "Deny"),
            ("Return on Allow for this request", w => { Pick(w, "assistant.tools.allow_request").Focus(NavigationMethod.Tab); Tap(w, PhysicalKey.Enter); }, "AllowForRequest"),
        })
        {
            using var r = new Asking();
            check(r.Cards == 1, $"{name}: a call that needs an answer shows one card ({r.Cards})");
            answer(r.Window);
            r.Until(() => r.Answers.Count == 1);
            check(string.Join(",", r.Answers) == want, $"{name} answers {want}, once ({string.Join(",", r.Answers)})");
        }

        using (var r = new Asking())
        {
            r.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            r.Until(() => r.Answers.Count == 1 && r.Cards == 1);
            for (int i = 0; i < 3; i++) r.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            r.Settle();
            check(r.Answers.Count == 1 && r.Cards == 1, $"a held Return does not answer the next card ({r.Answers.Count} answered, {r.Cards} shown)");
            r.Window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Tap(r.Window, PhysicalKey.Enter);
            r.Until(() => r.Answers.Count == 2);
            check(r.Answers.Count == 2, $"pressed again, it does ({r.Answers.Count})");
        }
        using (var r = new Asking())
        {
            r.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            r.Until(() => r.Answers.Count == 1 && r.Cards == 1);
            ((Action?)r.Window.PlatformImpl!.GetType().GetProperty("Deactivated")!.GetValue(r.Window.PlatformImpl))?.Invoke();
            Tap(r.Window, PhysicalKey.Enter);
            r.Until(() => r.Answers.Count == 2);
            check(r.Answers.Count == 2, $"a release that went to another app does not block the next Return ({r.Answers.Count})");
        }
        using (var r = new Asking())
        {
            var allow = Pick(r.Window, "assistant.tools.allow");
            r.View.StopTurn();
            r.Settle();
            check(r.Cards == 0 && r.Cancelled, $"Stop closes the card and cancels the call ({r.Cards}, {r.Cancelled})");
            allow.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            r.Until(() => !r.View.IsBusy);
            check(r.Answers.Count == 0 && !r.View.IsBusy, $"a late Allow on it does nothing ({r.Answers.Count})");
        }
    }

    // The Assistant in the real window: who has the keyboard when a card comes, and what ends Show me.
    private static void InMainWindow(Action<bool, string> check, string? shots)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var vm = App.Services.GetRequiredService<Nota.Presentation.MainWindowViewModel>();
        vm.Engine.Audio.Stop();
        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, flags)!.GetValue(window)!;
        window.ShowAssistant();
        Dispatcher.UIThread.RunJobs();
        var showMe = Field<ShowMeController>("_showMe");
        var view = Field<AssistantView>("_assistant");
        var walk = new Walkthrough(null!, [new AnchoredStep("ui:session", "Pick a clip here."), new AnchoredStep("ui:arrangement", "Then arrange it.")]);

        showMe.Start(walk);
        Dispatcher.UIThread.RunJobs();
        check(showMe.Running && HighlightAdorner.Current is SessionView, $"Show me outlines its control ({HighlightAdorner.Current})");
        void Shot(string name)
        {
            Dispatcher.UIThread.RunJobs();
            if (shots is not null) window.CaptureRenderedFrame()?.Save(Path.Combine(shots, name + ".png"));
        }
        Shot("showme");
        typeof(MainWindow).GetMethod("SetView", flags)!.Invoke(window, [Enum.Parse(typeof(MainWindow).GetNestedType("MainView", flags)!, "Arrangement")]);
        Shot("showme-other-view");
        var ring = Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer(Field<SessionView>("_session"))!.Children;
        check(!ring.Any(c => c.IsVisible), $"in another view the outline is not drawn ({ring.Count(c => c.IsVisible)})");
        Tap(window, PhysicalKey.Enter);
        check(HighlightAdorner.Current is ArrangementView && !vm.Engine.Transport.IsPlaying, $"Return on Next goes to the next step ({HighlightAdorner.Current})");
        view.Show(new Conversation());
        Dispatcher.UIThread.RunJobs();
        check(!showMe.Running && HighlightAdorner.Current is null && !view.WalkthroughBar.IsVisible, "another chat ends the walkthrough of the one before");
        window.HideAssistant();
        window.Close();
        Dispatcher.UIThread.RunJobs();

        // The card takes the keyboard only from an empty input.
        foreach (var (name, prepare, want) in new (string, Action<TextBox, TextBox>, bool)[]
        {
            ("from the empty input", (input, _) => input.Focus(), true),
            ("not from words being typed", (input, _) => { input.Focus(); input.Text = "and then"; }, false),
            ("not from Show me's buttons", (input, _) =>
            {
                var bar = input.GetVisualAncestors().OfType<AssistantView>().First().WalkthroughBar;
                var next = new Button { Content = "Next", Focusable = true };
                bar.Child = next;
                bar.IsVisible = true;
                next.Focus();   // before anything queued runs: the card must find it there
            }, false),
            ("not from another part of Nota", (_, other) => other.Focus(), false),
        })
        {
            using var r = new Asking(prepare);
            bool has = r.View.GetVisualDescendants().OfType<ConfirmationCard>().Single().IsKeyboardFocusWithin;
            check(has == want, $"the card takes the keyboard {name} ({has})");
            Tap(r.Window, PhysicalKey.Enter);
            if (want) r.Until(() => r.Answers.Count > 0);   // the answer comes from another thread
            r.Settle();
            check(r.Answers.Count == (want ? 1 : 0), $"  so Return there {(want ? "allows" : "allows nothing")} ({r.Answers.Count})");
        }
    }

    // Show me's outline goes with the control it names, and with the chat it came from.
    private static void Highlights(Action<bool, string> check, string? shots)
    {
        var target = new Button { Content = "Target", Width = 90, Height = 30, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var host = new StackPanel { Margin = new Avalonia.Thickness(20), Children = { target, new TextBlock { Text = "Below" } } };
        var window = new Window { Content = host, Width = 200, Height = 120 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var layer = Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer(target)!;
        int Rings() => layer.Children.Count(c => c.IsVisible);
        void Shot(string name)
        {
            Dispatcher.UIThread.RunJobs();
            if (shots is null) return;
            Directory.CreateDirectory(shots);
            window.CaptureRenderedFrame()?.Save(Path.Combine(shots, name + ".png"));
        }

        HighlightAdorner.Show(target);
        Dispatcher.UIThread.RunJobs();
        check(Rings() == 1, $"the control is outlined ({Rings()})");
        Shot("ring");
        target.IsVisible = false;
        Shot("hidden");
        check(Rings() == 0, $"hidden, it is not ({Rings()})");
        target.IsVisible = true;
        Shot("shown");
        check(Rings() == 1, $"shown again, it is ({Rings()})");
        host.Children.Remove(target);
        Shot("removed");
        check(Rings() == 0 && HighlightAdorner.Current is null, $"removed, the outline goes with it ({Rings()})");
        HighlightAdorner.Hide();
        check(layer.Children.Count == 0, $"and nothing is left behind ({layer.Children.Count})");
        layer.Children.Clear();
        window.Close();
    }

    private static Button Pick(Window w, string key) => w.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, Loc.T(key)));

    private static void Tap(Window w, PhysicalKey key)
    {
        w.KeyPressQwerty(key, RawInputModifiers.None);
        w.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class Asking : IAssistantResponder, IDisposable
    {
        public readonly List<ConfirmationAnswer> Answers = [];
        public readonly AssistantView View;
        public readonly Window Window;
        public bool Cancelled;

        public Asking(Action<TextBox, TextBox>? prepare = null)
        {
            View = new AssistantView(this);
            var other = new TextBox();
            DockPanel.SetDock(other, Dock.Top);
            Window = new Window { Content = new DockPanel { Children = { other, View } }, Width = 380, Height = 540 };
            Window.Show();
            Dispatcher.UIThread.RunJobs();
            View.Ask("delete two tracks");
            prepare?.Invoke(View.GetVisualDescendants().OfType<TextBox>().Single(), other);
            Until(() => Cards == 1);
        }

        public int Cards => View.GetVisualDescendants().OfType<ConfirmationCard>().Count();

        public Task<ChatMessage> ReplyAsync(string question, CancellationToken ct = default) => throw new NotSupportedException();

        public async Task RunTurnAsync(IReadOnlyList<ChatMessage> history, string request, ChatMode mode, ITurnSink sink, CancellationToken ct)
        {
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    var step = new ToolStep("c" + i, "delete_track", "{}", null, null, Safety.Destroy, Confirmation.NotNeeded, 0);
                    var answer = await sink.AskConfirmationAsync(step, $"Delete track {i + 1}", ct).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    lock (Answers) Answers.Add(answer);
                }
            }
            catch (OperationCanceledException) { Cancelled = true; throw; }
        }

        public void Until(Func<bool> done)
        {
            for (int i = 0; i < 150 && !done(); i++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
            Dispatcher.UIThread.RunJobs();
        }

        public void Settle() { for (int i = 0; i < 10; i++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); } }

        public void Dispose()
        {
            View.StopTurn();
            Until(() => !View.IsBusy);
            Window.Close();
        }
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
