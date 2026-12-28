// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Localization;
using Nota.Presentation.Generation;
using static Nota.App.Generation.GenerateUi;

namespace Nota.App.Generation;

/// <summary>The panel's models: the first set-up, the choice between them, and the terms that come
/// before a download.</summary>
internal sealed class GenerateModels(GenerateAudioViewModel model)
{
    private Button? _use;

    public Control Build() => model.View == GenerateView.Terms ? Terms() : Choice();

    public void ShowDownload(StoreProgress p)
    {
        if (_use is null || model.Downloading is null) return;
        _use.Content = p.Fraction < 0 ? p.Message : Loc.F("generate.model.downloading", (p.Fraction * 100).ToString("0", CultureInfo.CurrentCulture));
    }

    private Control Choice()
    {
        var part = Stack(12);
        if (model.First) part.Children.Add(Text(Loc.T("generate.setup.intro")));
        else part.Children.Add(Head(Loc.T("generate.model"), Small(Loc.T("generate.back"), model.Back)));
        part.Children.Add(Stack(6, model.Models.Select(Card)));
        if (model.Computer is { } computer)
        {
            var row = new DockPanel();
            row.AddDock(Text(computer, weight: FontWeight.Medium), Dock.Right);
            row.Children.Add(Text(Loc.T("generate.model.this_computer"), NotaPalette.TextMuted));
            part.Children.Add(row);
        }

        var card = model.CardModel;
        if (model.IsInstalled(card.Id))
        {
            if (card != model.Model) part.Children.Add(_use = Primary(Loc.T("generate.model.use"), model.UseCard));
            part.Children.Add(Note(Loc.T("generate.model.settings_stay")));
            return part;
        }
        if (card.TermsVersion is not null) part.Children.Add(Before());
        part.Children.Add(DownloadButton(card));
        part.Children.Add(Note(!model.IsAvailable(card.Id) ? Loc.T("generate.not_available")
            : model.First ? Loc.T("generate.setup.change_later") : Loc.F("generate.model.stays_until", model.Model!.Name)));
        return part;
    }

    private Control Card(GeneratorModel m)
    {
        string state = m == model.Model ? Loc.T("generate.model.in_use") : model.IsInstalled(m.Id) ? Loc.T("generate.model.installed")
            : model.IsAvailable(m.Id) ? Loc.F("generate.model.to_download", Gigabytes(model.DownloadSize(m.Id))) : Loc.T("generate.model.no_build");
        string license = m.TermsVersion is null ? Loc.T("generate.model.license_mit") : Loc.T("generate.model.license_own");
        var card = new RadioButton
        {
            Classes = { "choice-card" }, GroupName = "generate-model", IsChecked = m.Id == model.Card, Padding = new Thickness(10, 8),
            Content = Stack(2, Text(m.Name, weight: FontWeight.SemiBold), Text(m.About, NotaPalette.TextSecondary),
                Text(Loc.F("generate.model.needs", m.Needs), NotaPalette.TextSecondary), Text(state + ", " + license, NotaPalette.TextSecondary)),
        };
        Avalonia.Automation.AutomationProperties.SetName(card, m.Name);
        card.Click += (_, _) => model.PickCard(m.Id);
        return card;
    }

    private Control Before()
    {
        var read = Small(Loc.T("generate.terms.read"), model.ShowTerms);
        read.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        return new Border
        {
            Background = NotaPalette.SurfaceDeep, CornerRadius = NotaRadius.Field, Padding = new Thickness(10),
            Child = Stack(8, Text(Loc.T("generate.terms.before"), weight: FontWeight.SemiBold), ModelTermsWindow.Points(), read),
        };
    }

    private Button DownloadButton(GeneratorModel card)
    {
        bool busy = model.Downloading is not null;
        return _use = Primary(busy ? Loc.T("generate.model.starting_download") : card.TermsVersion is null ? Loc.T("common.download") : Loc.T("generate.terms.accept"),
            model.UseCard, !busy && model.IsAvailable(card.Id));
    }

    private Control Terms()
    {
        var card = model.CardModel;
        var part = Stack(12, Head(Loc.F("generate.terms.title", card.Name), Small(Loc.T("generate.back"), model.Back)),
            ModelTermsWindow.FullText(model.Terms, 480));
        if (model.IsInstalled(card.Id))
        {
            if (model.Accepted is { } at) part.Children.Add(Note(Loc.F("generate.terms.accepted", at.LocalDateTime.ToString("d MMM yyyy", NotaNum.Culture))));
        }
        else part.Children.Add(DownloadButton(card));
        return part;
    }
}
