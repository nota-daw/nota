// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.ComponentModel;
using Nota.Application;
using Nota.Presentation.Preferences;
using Xunit;

namespace Nota.UnitTests.Preferences;

public class AppearanceTests
{
    // Save() is a write; Changed follows it, as in the real service.
    private sealed class CountingSettings : ISettingsService
    {
        public Settings Current { get; } = new();
        public int Writes { get; private set; }
        public int Listeners { get; private set; }
        private Action? _changed;
        public event Action? Changed
        {
            add { _changed += value; Listeners++; }
            remove { _changed -= value; Listeners--; }
        }
        public void Save() { Writes++; _changed?.Invoke(); }
        public void External(Action<Settings> edit) { edit(Current); Save(); }
        public string ResolvedSamplesFolder() => "";
        public string ResolvedProjectsFolder() => "";
        public string PresetsFolder() => "";
    }

    private static int Count(INotifyPropertyChanged model, string property, Action act)
    {
        int n = 0;
        void On(object? _, PropertyChangedEventArgs e) { if (e.PropertyName == property) n++; }
        model.PropertyChanged += On;
        act();
        model.PropertyChanged -= On;
        return n;
    }

    public static TheoryData<string> Choices => new() { "headers", "menu" };

    private static void Choose(AppearanceViewModel model, string choice, bool value)
    {
        if (choice == "headers") model.ChooseHeadersRight(value);
        else model.ChooseMenuBar(value);
    }

    private static bool Shown(AppearanceViewModel model, string choice) =>
        choice == "headers" ? model.HeadersRight : model.MenuBarShown;

    private static bool Saved(Settings s, string choice) =>
        choice == "headers" ? s.ArrangementHeadersRight : s.ShowMenuBar;

    [Theory]
    [MemberData(nameof(Choices))]
    public void A1_WritesOnlyAChangedChoice(string choice)
    {
        var settings = new CountingSettings();
        settings.Current.ArrangementHeadersRight = false;
        settings.Current.ShowMenuBar = true;
        bool initial = Saved(settings.Current, choice);
        var writes = new List<int>();

        var open = new AppearanceViewModel(settings);
        open.Attach();
        writes.Add(settings.Writes);
        Choose(open, choice, initial);
        writes.Add(settings.Writes);
        Choose(open, choice, !initial);
        writes.Add(settings.Writes);
        open.Detach();
        writes.Add(settings.Writes);
        var reopened = new AppearanceViewModel(settings);
        reopened.Attach();
        writes.Add(settings.Writes);

        // Open, repeat, change, close, reopen.
        Assert.Equal([0, 0, 1, 0, 0], writes.Select((w, i) => w - (i == 0 ? 0 : writes[i - 1])));
        Assert.Equal(!initial, Saved(settings.Current, choice));
        Assert.Equal(!initial, Shown(reopened, choice));
    }

    [Theory]
    [MemberData(nameof(Choices))]
    public void A2_ExternalChangeUpdatesOnceWithoutWriting(string choice)
    {
        var settings = new CountingSettings();
        var model = new AppearanceViewModel(settings);
        model.Attach();
        bool before = Shown(model, choice);
        string property = choice == "headers" ? nameof(AppearanceViewModel.HeadersRight) : nameof(AppearanceViewModel.MenuBarShown);

        int updates = Count(model, property, () => settings.External(s =>
        {
            if (choice == "headers") s.ArrangementHeadersRight = !before;
            else s.ShowMenuBar = !before;
        }));

        Assert.Equal(1, updates);
        Assert.Equal(1, settings.Writes);   // the external save only
        Assert.Equal(!before, Shown(model, choice));
        Assert.Equal(0, Count(model, property, () => settings.External(_ => { })));
        Assert.Equal(2, settings.Writes);
    }

    [Fact]
    public void A2_RepeatedAttachKeepsOneSubscription()
    {
        var settings = new CountingSettings();
        var model = new AppearanceViewModel(settings);
        model.Attach();
        model.Attach();
        Assert.Equal(1, settings.Listeners);
        Assert.Equal(1, Count(model, nameof(AppearanceViewModel.HeadersRight),
            () => settings.External(s => s.ArrangementHeadersRight = !s.ArrangementHeadersRight)));
        model.Detach();
        model.Detach();
        Assert.Equal(0, settings.Listeners);
    }

    [Fact]
    public void A2_ReattachReadsChangesMadeWhileDetached()
    {
        var settings = new CountingSettings();
        var model = new AppearanceViewModel(settings);
        model.Attach();
        model.Detach();
        Assert.Equal(0, Count(model, nameof(AppearanceViewModel.MenuBarShown),
            () => settings.External(s => s.ShowMenuBar = !s.ShowMenuBar)));
        Assert.NotEqual(settings.Current.ShowMenuBar, model.MenuBarShown);
        model.Attach();
        Assert.Equal(settings.Current.ShowMenuBar, model.MenuBarShown);
        Assert.Equal(1, settings.Writes);
    }

    [Fact]
    public void A1_ChoiceNotifiesOnceAndFollowsTheSave()
    {
        var settings = new CountingSettings();
        var model = new AppearanceViewModel(settings);
        model.Attach();
        Assert.Equal(1, Count(model, nameof(AppearanceViewModel.HeadersRight), () => model.ChooseHeadersRight(true)));
        Assert.True(model.HeadersRight);
        Assert.Equal(1, settings.Writes);
    }
}
