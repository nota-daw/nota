// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Settings → General → Graphics (spec 121, #1172, contracts/preferences-page.md). How Nota draws is
// fixed when the app starts, so this page saves each choice at once and, like the Language page,
// says it applies after a restart, with a Restart button where Nota can start itself again. One
// Rendering list (Automatic, this OS's GPU methods, CPU); on Windows also the graphics card and how
// frames reach the screen. The "In use" line says what this run really draws with, which may differ
// from the choice when a method could not start, in safe graphics mode, or after a failed start.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Graphics;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private Control GraphicsPane()
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        var os = GraphicsChoice.CurrentOs;
        var started = GraphicsStartup.Current;

        // Restart note: shown once the stored values differ from what this run started with.
        var canRelaunch = AppRestart.CanRelaunch;
        var pending = new TextBlock
        {
            Text = canRelaunch ? Loc.T("preferences.graphics.applies_after_restart") : Loc.T("preferences.graphics.applies_next_start"),
            FontSize = 11, Foreground = Brass, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        };
        var restart = SmallBtn(Loc.T("preferences.language.restart"));
        restart.Click += (_, _) =>
        {
            // The usual close: it asks about unsaved changes, and cancelling that cancels the restart.
            var main = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (main is null) return;
            AppRestart.Request();
            main.Close();
        };
        var note = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        note.Children.Add(pending);
        if (canRelaunch) note.Children.Add(restart);
        var noteRow = Row("", note);

        GraphicsValues Stored() => new(settings.Current.GraphicsRendering ?? "", settings.Current.GraphicsCard ?? "", settings.Current.GraphicsPresentation ?? "");
        void Refresh()
        {
            var startedWith = started?.StartedWith ?? new GraphicsValues("", "", "");
            noteRow.IsVisible = !SameMeaning(Stored(), startedWith, os);
        }

        // Rendering: the one list (FR-003, FR-004).
        var methods = GraphicsChoice.Offered(os);
        var rendering = Combo(200);
        foreach (var m in methods) rendering.Items.Add(RenderingLabel(m));
        var storedChoice = GraphicsChoice.Resolve(settings.Current.GraphicsRendering, settings.Current.GraphicsCard,
            settings.Current.GraphicsPresentation, os, false);
        rendering.SelectedIndex = Math.Max(0, methods.ToList().IndexOf(storedChoice.Rendering));

        var rows = new List<Control>
        {
            Row(Loc.T("preferences.graphics.rendering"), rendering),
            Row("", Caption(Loc.T("preferences.graphics.rendering_hint"), muted: true)),
        };

        // Windows: the graphics card and frame presentation (FR-005, FR-006).
        ComboBox? card = null;
        Control? cardHint = null;   // the whole row, so a hidden hint leaves no gap
        if (os == GraphicsOs.Windows)
        {
            var cards = new[] { GraphicsCardChoice.Automatic, GraphicsCardChoice.PowerSaving, GraphicsCardChoice.HighPerformance };
            card = Combo(200);
            foreach (var c in cards) card.Items.Add(CardLabel(c));
            card.SelectedIndex = Array.IndexOf(cards, GraphicsChoice.CardFromId(settings.Current.GraphicsCard) ?? GraphicsCardChoice.Automatic);
            card.SelectionChanged += (_, _) =>
            {
                if (card.SelectedIndex < 0) return;
                settings.Current.GraphicsCard = GraphicsChoice.ToId(cards[card.SelectedIndex]);
                settings.Save();
                Refresh();
            };
            cardHint = Row("", Caption(Loc.T("preferences.graphics.card_needs_direct3d"), muted: true));

            var presentations = new[] { FramePresentation.Automatic, FramePresentation.LowLatency, FramePresentation.Compatibility };
            var presentation = Combo(200);
            foreach (var p in presentations) presentation.Items.Add(PresentationLabel(p));
            presentation.SelectedIndex = Array.IndexOf(presentations, GraphicsChoice.PresentationFromId(settings.Current.GraphicsPresentation) ?? FramePresentation.Automatic);
            presentation.SelectionChanged += (_, _) =>
            {
                if (presentation.SelectedIndex < 0) return;
                settings.Current.GraphicsPresentation = GraphicsChoice.ToId(presentations[presentation.SelectedIndex]);
                settings.Save();
                Refresh();
            };

            rows.Add(Row(Loc.T("preferences.graphics.card"), card));
            rows.Add(cardHint);
            rows.Add(Row(Loc.T("preferences.graphics.presentation"), presentation));
            rows.Add(Row("", Caption(Loc.T("preferences.graphics.presentation_hint"), muted: true)));
        }

        // The card can only be picked on the Direct3D path (FR-011): disabled, not hidden.
        void SyncCard()
        {
            if (card is null || cardHint is null) return;
            var r = rendering.SelectedIndex >= 0 ? methods[rendering.SelectedIndex] : RenderingMethod.Automatic;
            card.IsEnabled = GraphicsChoice.CardApplies(r);
            cardHint.IsVisible = !card.IsEnabled;
        }

        rendering.SelectionChanged += (_, _) =>
        {
            if (rendering.SelectedIndex < 0) return;
            settings.Current.GraphicsRendering = GraphicsChoice.ToId(methods[rendering.SelectedIndex]);
            settings.Save();
            SyncCard();
            Refresh();
        };
        SyncCard();

        rows.Add(noteRow);
        Refresh();

        // In use (FR-012).
        var inUse = new TextBlock { FontSize = 11, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var reason = Caption("", muted: true);
        var reasonRow = Row("", reason);   // hidden whole, so no reason leaves no gap
        reasonRow.IsVisible = false;
        if (started?.Choice.SafeMode == true) { reason.Text = Loc.T("preferences.graphics.safe_mode_active"); reasonRow.IsVisible = true; }
        else if (started?.FellBackFrom is not null) { reason.Text = Loc.T("preferences.graphics.fell_back"); reasonRow.IsVisible = true; }
        inUse.Text = "…";
        var owner = _main is null ? null : (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        async void Probe()
        {
            var info = owner is null ? null : await GraphicsInUse.ProbeAsync(owner);
            inUse.Text = info is null ? Loc.T("preferences.graphics.in_use_unknown") : InUseLabel(info);
            // The method this run started with could not start, and the next one drew instead
            // (FR-007, FR-012). Only the cases the probe can tell for certain.
            if (info is not null && started is { } s && !s.Choice.SafeMode && s.FellBackFrom is null
                && DidNotStart(s.Choice.Rendering, info.Api))
            {
                reason.Text = Loc.F("preferences.graphics.choice_did_not_start", RenderingLabel(s.Choice.Rendering));
                reasonRow.IsVisible = true;
            }
        }
        Probe();

        return Sections(
            Section(Loc.T("preferences.graphics"), 8, rows.ToArray()),
            Section(Loc.T("preferences.graphics.in_use"), 8,
                Row(Loc.T("preferences.graphics.drawing_with"), inUse),
                reasonRow));
    }

    /// <summary>The chosen GPU method certainly did not start: CPU drawing instead, or another
    /// API than the one chosen where the probe can tell them apart.</summary>
    private static bool DidNotStart(RenderingMethod chosen, DrawingApi api) => chosen switch
    {
        RenderingMethod.Automatic or RenderingMethod.Cpu => false,
        _ when api == DrawingApi.Cpu => true,
        RenderingMethod.Vulkan => api == DrawingApi.Direct3D,
        RenderingMethod.Angle => api == DrawingApi.Vulkan,
        _ => false,
    };

    /// <summary>Two sets of stored values that start Nota the same way on this OS.</summary>
    private static bool SameMeaning(GraphicsValues a, GraphicsValues b, GraphicsOs os) =>
        GraphicsChoice.Resolve(a.Rendering, a.Card, a.Presentation, os, false)
        == GraphicsChoice.Resolve(b.Rendering, b.Card, b.Presentation, os, false);

    internal static string RenderingLabel(RenderingMethod m) => m switch
    {
        RenderingMethod.Angle => Loc.T("preferences.graphics.method_angle"),
        RenderingMethod.Wgl or RenderingMethod.OpenGl => "OpenGL",
        RenderingMethod.Metal => "Metal",
        RenderingMethod.Egl => "EGL",
        RenderingMethod.Glx => "GLX",
        RenderingMethod.Vulkan => Loc.T("preferences.graphics.method_vulkan"),
        RenderingMethod.Cpu => Loc.T("preferences.graphics.method_cpu"),
        _ => Loc.T("preferences.graphics.automatic"),
    };

    private static string CardLabel(GraphicsCardChoice c) => c switch
    {
        GraphicsCardChoice.PowerSaving => Loc.T("preferences.graphics.card_power_saving"),
        GraphicsCardChoice.HighPerformance => Loc.T("preferences.graphics.card_high_performance"),
        _ => Loc.T("preferences.graphics.automatic"),
    };

    private static string PresentationLabel(FramePresentation p) => p switch
    {
        FramePresentation.LowLatency => Loc.T("preferences.graphics.presentation_low_latency"),
        FramePresentation.Compatibility => Loc.T("preferences.graphics.presentation_compatibility"),
        _ => Loc.T("preferences.graphics.automatic"),
    };

    private static string InUseLabel(GraphicsInUseInfo info)
    {
        var api = info.Api switch
        {
            DrawingApi.Cpu => Loc.T("preferences.graphics.method_cpu"),
            DrawingApi.Direct3D => Loc.T("preferences.graphics.method_angle"),
            DrawingApi.Vulkan => "Vulkan",
            _ => Loc.T("preferences.graphics.gpu"),
        };
        return info.CardName is { Length: > 0 } name ? $"{api} · {name}" : api;
    }

    /// <summary>The stored values a failed start tried, in words, for the fallback notice.</summary>
    internal static string GraphicsChoiceLabel(GraphicsValues v)
    {
        var parts = new List<string>();
        if (GraphicsChoice.RenderingFromId(v.Rendering) is { } r and not RenderingMethod.Automatic) parts.Add(RenderingLabel(r));
        if (GraphicsChoice.CardFromId(v.Card) is { } c and not GraphicsCardChoice.Automatic) parts.Add(CardLabel(c));
        if (GraphicsChoice.PresentationFromId(v.Presentation) is { } p and not FramePresentation.Automatic) parts.Add(PresentationLabel(p));
        return parts.Count > 0 ? string.Join(" · ", parts) : Loc.T("preferences.graphics.custom_settings");
    }
}
