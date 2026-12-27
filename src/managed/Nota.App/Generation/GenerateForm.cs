// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Generation;
using Nota.Application.Localization;
using Nota.Presentation.Generation;
using static Nota.App.Generation.GenerateUi;

namespace Nota.App.Generation;

/// <summary>What to make: the kind, the description with its suggestions, lyrics, length, tempo and
/// key; then the button, the progress or the error, and the results.</summary>
internal sealed class GenerateForm(GenerateAudioViewModel model)
{
    private readonly GenerateResults _results = new(model);
    // What follows the project or the typing without the form being built again.
    private readonly List<Action> _live = [];
    private GenerateSpot _spot;
    private TextBox? _description;
    private bool _writing;   // the description is being set from a suggestion
    private Border? _bar;
    private StackPanel? _steps;

    internal TextBox? Description => _description;
    internal Button? Go { get; private set; }

    public Control Build()
    {
        _live.Clear();
        _spot = model.Spot;
        bool vocal = model.Kind == GenerationKind.Vocal;
        var parts = Stack(12,
            Segments([Loc.T("generate.kind.loop"), Loc.T("generate.kind.melody"), Loc.T("generate.kind.vocal")], (int)model.Kind, i => model.SetKind((GenerationKind)i)),
            DescriptionPart());
        if (vocal) parts.Children.Add(VocalPart());
        parts.Children.Add(SettingsPart());
        parts.Children.Add(ActionPart());
        if (model.View == GenerateView.Error) parts.Children.Add(ErrorPart());
        if (model.View == GenerateView.Results)
        {
            parts.Children.Add(Line());
            parts.Children.Add(_results.Build());
        }
        RefreshLive();
        return parts;
    }

    public void Tick()
    {
        var now = model.Spot;
        if (now == _spot) return;
        _spot = now;
        RefreshLive();
    }

    private void RefreshLive()
    {
        foreach (var update in _live) update();
    }

    private static Border Segments(IReadOnlyList<string> labels, int selected, Action<int> pick) => SessionView.Segmented(labels, selected, pick);

    // ---- the description and its suggestions ---------------------------------------------------

    private Control DescriptionPart()
    {
        var field = _description = Field(model.Input.Description, Loc.T("generate.description"), 3, Loc.T("generate.description.placeholder"));
        field.TextChanged += (_, _) =>
        {
            if (_writing) return;
            model.Input.Description = field.Text ?? "";
            RefreshLive();
        };
        var part = Stack(0, Head(Loc.T("generate.description"), Chip(Loc.T("generate.suggestions"), model.SuggestionsShown, model.ToggleSuggestions, 20)), field);
        if (model.SuggestionsShown) part.Children.Add(Suggestions());
        return part;
    }

    private Control Suggestions()
    {
        var groups = model.Ideas.Groups(model.Kind);
        var hint = Note(Loc.T("generate.hint.short"));
        _live.Add(() => hint.IsVisible = model.IsLongPrompt);
        var part = Stack(8, Segments([.. groups.Select(g => GroupName(g.Name))], Math.Clamp(model.Input.Group, 0, groups.Count - 1), model.SetGroup));
        part.Margin = new Thickness(0, 8, 0, 0);
        if (model.Group.IsGenres) part.Children.AddRange(Genres());
        else
        {
            var chips = new WrapPanel();
            IReadOnlyList<string>? shown = null;
            _live.Add(() =>
            {
                // A loop's details follow its genre, a melody's playing its instrument.
                var words = model.Ideas.WordsOf(model.Kind, model.Group, model.Input.Description);
                if (shown is null || !shown.SequenceEqual(words)) Fill(chips, words);
                else Mark(chips);
                shown = words;
            });
            part.Children.Add(chips);
        }
        part.Children.Add(hint);
        return part;
    }

    private IEnumerable<Control> Genres()
    {
        var search = Field(model.GenreSearch, Loc.T("generate.genres.search_name"), 1, Loc.F("generate.genres.search", model.Ideas.Genres.Count));
        var list = new StackPanel();
        void List()
        {
            list.Children.Clear();
            foreach (var family in model.Ideas.Find(model.GenreSearch))
            {
                var title = Note(family.Key);
                title.Margin = new Thickness(0, list.Children.Count == 0 ? 0 : 6, 0, 4);
                var chips = new WrapPanel();
                Fill(chips, [.. family.Select(g => g.Name)]);
                list.Children.Add(title);
                list.Children.Add(chips);
            }
            if (list.Children.Count > 0) return;
            var none = Note(Loc.T("generate.genres.none"));
            none.TextAlignment = TextAlignment.Center;
            none.Margin = new Thickness(0, 56, 0, 0);
            list.Children.Add(none);
        }
        List();
        search.TextChanged += (_, _) => { model.GenreSearch = search.Text ?? ""; List(); };
        _live.Add(() => { foreach (var chips in list.Children.OfType<WrapPanel>()) Mark(chips); });
        return
        [
            search,
            new ScrollViewer
            {
                Height = model.Kind == GenerationKind.Vocal ? 106 : 176, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = list,
            },
        ];
    }

    private void Fill(WrapPanel chips, IReadOnlyList<string> words)
    {
        chips.Children.Clear();
        foreach (var word in words)
        {
            var chip = Chip(word, PromptIdeas.IsPicked(model.Input.Description, word), () => Pick(word));
            chip.Margin = new Thickness(0, 0, 5, 5);
            chip.Tag = word;
            chips.Children.Add(chip);
        }
    }

    private void Mark(WrapPanel chips)
    {
        foreach (var chip in chips.Children.OfType<ToggleButton>())
            chip.IsChecked = PromptIdeas.IsPicked(model.Input.Description, (string)chip.Tag!);
    }

    private void Pick(string word)
    {
        model.ToggleIdea(word);
        _writing = true;
        _description!.Text = model.Input.Description;
        _writing = false;
        RefreshLive();
    }

    private static string GroupName(string name) => name switch
    {
        "genre" => Loc.T("generate.group.genre"),
        "sound" => Loc.T("generate.group.sound"),
        "details" => Loc.T("generate.group.details"),
        "instrument" => Loc.T("generate.group.instrument"),
        "character" => Loc.T("generate.group.character"),
        "playing" => Loc.T("generate.group.playing"),
        "voice" => Loc.T("generate.group.voice"),
        "delivery" => Loc.T("generate.group.delivery"),
        _ => name,
    };

    // ---- vocals --------------------------------------------------------------------------------

    private Control VocalPart()
    {
        var lyrics = Field(model.Lyrics, Loc.T("generate.lyrics"), 5, Loc.T("generate.lyrics.placeholder"));
        var tooLong = Note(Loc.T("generate.lyrics.too_long"));
        tooLong.Margin = new Thickness(0, 4, 0, 0);
        lyrics.TextChanged += (_, _) => { model.Lyrics = lyrics.Text ?? ""; RefreshLive(); };
        _live.Add(() => tooLong.IsVisible = model.LyricsTooLong(_spot));

        var codes = model.Languages.OrderBy(LanguageName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var language = new ComboBox
        {
            ItemsSource = codes.Select(LanguageName).ToArray(), SelectedIndex = Array.IndexOf(codes, model.Language),
            PlaceholderText = Loc.T("generate.language.pick"), HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        language.SelectionChanged += (_, _) => { if (language.SelectedIndex >= 0) model.SetLanguage(codes[language.SelectedIndex]); };

        var only = new Button { Classes = { "ghost" }, Content = new SwitchTrack(large: true, shell: true) { IsOn = model.VoiceOnly }, Padding = new Thickness(0), MinWidth = 0 };
        only.Click += (_, _) => model.SetVoiceOnly(!model.VoiceOnly);
        Avalonia.Automation.AutomationProperties.SetName(only, Loc.T("generate.voice_only"));
        var value = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { only, Text(model.VoiceOnly ? Loc.T("generate.voice_only.on") : Loc.T("generate.voice_only.off"), NotaPalette.TextTertiary) },
        };
        return Stack(8, Stack(0, Head(Loc.T("generate.lyrics")), lyrics, tooLong),
            Stack(4, Row(Loc.T("generate.language"), language), Row(Loc.T("generate.voice_only"), value)));
    }

    /// <summary>A language by its own name ("Deutsch"); the code when this computer doesn't know it.</summary>
    internal static string LanguageName(string code)
    {
        try
        {
            string name = CultureInfo.GetCultureInfo(code).NativeName;
            return name.Length > 0 && !name.StartsWith("Unknown", StringComparison.Ordinal) ? char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..] : code;
        }
        catch (CultureNotFoundException) { return code; }
    }

    // ---- length, tempo, key, variations --------------------------------------------------------

    private Control SettingsPart()
    {
        var bars = model.BarChoices;
        int at = model.Input.Bars == 0 ? bars.Count : bars.ToList().IndexOf(model.Input.Bars);
        var length = Segments([.. bars.Select(b => b.ToString(CultureInfo.CurrentCulture)), Loc.T("generate.length.selection")], at,
            i => model.SetBars(i == bars.Count ? 0 : bars[i]));
        // The selection cell is a word among digits, so it takes the width of two.
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", bars.Select(_ => "*").Append("2*"))) };
        var cells = ((UniformGrid)length.Child!).Children.ToArray();
        ((UniformGrid)length.Child).Children.Clear();
        for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); grid.Children.Add(cells[i]); }
        length.Child = grid;

        var note = Note("");
        _live.Add(() => note.Text = model.LengthNote(_spot));
        return Stack(4, Row(Loc.T("generate.length"), length), Row("", note), Row(Loc.T("generate.tempo"), Tempo()), Row(Loc.T("generate.key"), Key()),
            Row(Loc.T("generate.variations"), Segments(["1", "2", "4"], model.Variations switch { 1 => 0, 2 => 1, _ => 2 }, i => model.SetVariations(1 << i))));
    }

    private Control Tempo()
    {
        var row = new DockPanel();
        row.AddDock(Chip(Loc.T("generate.project"), model.OwnBpm is null, () => model.SetOwnBpm(model.OwnBpm is null ? Math.Round(_spot.Bpm, 2) : null), 22), Dock.Right);
        Control value;
        if (model.OwnBpm is { } own)
        {
            var number = new DragNumber(own, 40, 240, 0.5, "0.00", NotaType.Heading) { Width = 52 };
            number.ValueChanged += model.DragOwnBpm;
            value = number;
        }
        else
        {
            var number = Text("", size: NotaType.Heading, weight: FontWeight.Medium);
            _live.Add(() => number.Text = _spot.Bpm.ToString("0.00", CultureInfo.CurrentCulture));
            value = number;
        }
        row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { value, Text(Loc.T("generate.bpm"), NotaPalette.TextTertiary) } });
        return row;
    }

    private Control Key()
    {
        var row = new DockPanel();
        if (model.Kind == GenerationKind.Loop)
        {
            row.AddDock(Chip(Loc.T("generate.project"), model.LoopUsesKey, () => model.SetLoopUsesKey(!model.LoopUsesKey), 22), Dock.Right);
            var text = Text("", NotaPalette.TextTertiary);
            _live.Add(() => text.Text = model.LoopUsesKey ? _spot.Key?.Long ?? Loc.T("generate.key.project_has_none") : Loc.T("generate.key.none_for_drums"));
            row.Children.Add(text);
            return row;
        }
        row.AddDock(Chip(Loc.T("generate.project"), model.UseProjectKey, () => model.SetKey(!model.UseProjectKey, _spot.Key), 22), Dock.Right);
        var key = Small("", () => { });
        key.HorizontalAlignment = HorizontalAlignment.Left;
        _live.Add(() => key.Content = model.Key(_spot)?.Long ?? (model.UseProjectKey ? Loc.T("generate.key.project_has_none") : Loc.T("generate.key.any")));
        key.Click += (_, _) => KeyPicker.Show(key, model.Key(_spot), Loc.T("generate.key.any"), k => model.SetKey(false, k));
        row.Children.Add(key);
        return row;
    }

    // ---- the button, progress and errors -------------------------------------------------------

    private Control ActionPart()
    {
        if (model.View != GenerateView.Generating)
        {
            string text = model.View == GenerateView.Results ? Loc.T("generate.again") : Loc.T("generate.generate");
            var go = Go = Primary(text, () => _ = model.GenerateAsync());
            _live.Add(() => go.IsEnabled = model.CanGenerate);
            var part = Stack(6, go);
            if (model.StandsInFor is { } gone) part.Children.Add(Note(Loc.F("generate.model.stands_in", model.Model!.Name, gone)));
            return part;
        }
        Go = Primary(model.Cancelling ? Loc.T("generate.cancelling") : Loc.T("common.cancel"), model.Cancel, !model.Cancelling);
        _bar = new Border { Background = NotaPalette.Accent, CornerRadius = NotaRadius.Fine, HorizontalAlignment = HorizontalAlignment.Left };
        var track = new Border { Height = 4, Background = NotaPalette.WellTrack, CornerRadius = NotaRadius.Fine, Child = _bar };
        track.SizeChanged += (_, _) => ShowProgress();
        _steps = new StackPanel { Spacing = 4 };
        ShowProgress();
        return Stack(8, Go, track, _steps);
    }

    /// <summary>The bar and the steps alone, so that a report doesn't disturb the form.</summary>
    public void ShowProgress()
    {
        if (_bar is null || _steps is null || model.View != GenerateView.Generating) return;
        var p = model.Progress;
        _bar.Width = Math.Clamp(p.Fraction, 0, 1) * ((_bar.Parent as Control)?.Bounds.Width ?? 0);
        int now = model.Steps.ToList().IndexOf(p.Step);
        _steps.Children.Clear();
        for (int i = 0; i < model.Steps.Count; i++)
        {
            string state = i < now ? Loc.T("generate.step.done") : i == now && p is { Piece: > 0, Count: > 1 } ? Loc.F("generate.step.of", p.Piece, p.Count) : "";
            var ink = i == now ? NotaPalette.TextPrimary : i < now ? NotaPalette.TextSecondary : NotaPalette.TextTertiary;
            var line = new DockPanel();
            line.AddDock(Text(state, ink), Dock.Right);
            line.Children.Add(Text(StepName(model.Steps[i]), ink));
            _steps.Children.Add(line);
        }
    }

    private static string StepName(GenerationStep step) => step switch
    {
        GenerationStep.Loading => Loc.T("generate.step.loading"),
        GenerationStep.Composing => Loc.T("generate.step.composing"),
        GenerationStep.Making => Loc.T("generate.step.making"),
        GenerationStep.Separating => Loc.T("generate.step.separating"),
        _ => Loc.T("generate.step.fitting"),
    };

    private Control ErrorPart()
    {
        var change = Small(Loc.T("generate.model.change"), model.ShowModels);
        change.HorizontalAlignment = HorizontalAlignment.Left;
        return Stack(8, Text(model.Error, NotaPalette.DangerBright), change);
    }
}
