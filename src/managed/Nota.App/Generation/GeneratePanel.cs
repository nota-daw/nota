// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation.Generation;

namespace Nota.App.Generation;

/// <summary>The Generate audio panel (specs/152, mockup.html): what to make, the progress and the
/// results, or the models and their terms, over a footer that names the model in use.</summary>
internal sealed class GeneratePanel : UserControl
{
    private readonly GenerateAudioViewModel _model;
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly ContentControl _maker = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _models;
    private readonly GenerateForm _form;
    private readonly GenerateModels _cards;
    private GenerateView? _shown;

    public GeneratePanel(GenerateAudioViewModel model, Action<string> openLink)
    {
        _model = model;
        _form = new GenerateForm(model);
        _cards = new GenerateModels(model);
        _models = GenerateUi.Small(Loc.T("generate.model"), model.ShowModels);
        OpenLink = openLink;
        var foot = new DockPanel { Margin = new Thickness(12, 0, 8, 0), Height = 34 };
        foot.AddDock(_models, Dock.Right);
        foot.Children.Add(_maker);
        var root = new DockPanel();
        root.AddDock(new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 0), Child = foot }, Dock.Bottom);
        root.Children.Add(_scroll);
        Background = NotaPalette.Panel;
        Content = root;
        model.Changed += Draw;
        model.Progressed += _form.ShowProgress;
        Draw();
    }

    private Action<string> OpenLink { get; }
    internal GenerateForm Form => _form;
    internal ScrollViewer Body => _scroll;

    /// <summary>What the project says changes under the panel: called while it is shown.</summary>
    public void Tick() => _form.Tick();

    /// <summary>A download reported progress.</summary>
    public void ShowDownload(StoreProgress progress) => _cards.ShowDownload(progress);

    private void Draw()
    {
        bool same = _shown == _model.View;
        var at = _scroll.Offset;
        _shown = _model.View;
        _scroll.Content = new Border
        {
            Padding = new Thickness(12),
            Child = _model.View is GenerateView.Setup or GenerateView.Models or GenerateView.Terms ? _cards.Build() : _form.Build(),
        };
        if (same) { _scroll.UpdateLayout(); _scroll.Offset = at; } else _scroll.Offset = default;

        // The maker's name stays in view and is a link while its model is in use (FR-032).
        var shown = _model.View is GenerateView.Setup or GenerateView.Terms ? _model.CardModel : _model.Model ?? _model.CardModel;
        _maker.Content = shown.Id == AiModels.Flash ? Maker(OpenLink) : GenerateUi.Text(shown.Name, NotaPalette.TextSecondary);
        _models.IsVisible = _model.View is not (GenerateView.Setup or GenerateView.Models or GenerateView.Terms);
        _models.IsEnabled = _model.View != GenerateView.Generating;
    }

    /// <summary>"ACE Music V1 Flash" with the maker's name as the link its license asks for.</summary>
    internal static Control Maker(Action<string> open, bool model = true)
    {
        var link = new Button
        {
            Classes = { "ghost" }, Padding = new Thickness(0), MinWidth = 0, Height = 20, Cursor = new Cursor(StandardCursorType.Hand),
            Content = new TextBlock { Text = "ACE Music", FontSize = NotaType.Body, Foreground = NotaPalette.TextPrimary, TextDecorations = TextDecorations.Underline },
        };
        ToolTip.SetTip(link, AiModels.AceMusicUrl);
        link.Click += (_, _) => open(AiModels.AceMusicUrl);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { link } };
        if (model) row.Children.Add(GenerateUi.Text("V1 Flash", NotaPalette.TextSecondary));
        return row;
    }
}
