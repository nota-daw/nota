// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// How this run draws (spec 121, #1172). The graphics method is fixed when the UI framework starts,
// so Main reads the choice before anything else runs: straight from settings.json (no settings
// service, no UI types), plus the --safe-graphics switch and the failed-start marker. Apply then
// turns the choice into the framework's per-platform fallback lists. Automatic keeps the default
// rendering options (FR-002). Other choices keep CPU drawing last (FR-007).
// A start that never drew its first frame leaves the marker behind,
// and the next one falls back to Automatic (FR-015, research R8).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia;
using Nota.Application;
using Nota.Application.Graphics;
using Nota.Infrastructure;

namespace Nota.App;

internal sealed class GraphicsStartup
{
    // Keep in sync with the desktop entry in scripts/package-linux.sh.
    private const string LinuxAppId = "io.github.nota_daw.Nota";

    /// <summary>This run's choice; null until <see cref="Read"/> ran (the designer, tests).</summary>
    public static GraphicsStartup? Current { get; private set; }

    public required GraphicsChoice Choice { get; init; }

    /// <summary>The stored values this run started with (what Preferences compares against to
    /// show "applies after restart").</summary>
    public required GraphicsValues StartedWith { get; init; }

    /// <summary>The values of a previous start that never drew a frame, when this start fell back
    /// to Automatic because of it; null otherwise.</summary>
    public GraphicsValues? FellBackFrom { get; init; }

    /// <summary>Whether the stored graphics values still have to be reset to Automatic (done once
    /// the settings service is up).</summary>
    public bool ResetPending { get; set; }

    /// <summary>Works out this run's choice. Never throws.</summary>
    public static GraphicsStartup Read(string[] args) => Read(args, NotaPaths.DataDir);

    internal static GraphicsStartup Read(string[] args, string dataDir)
    {
        var safe = GraphicsChoice.IsSafeSwitch(args, Environment.GetEnvironmentVariable(GraphicsChoice.SafeEnvVar));
        var stored = ReadStored(Path.Combine(dataDir, "settings.json"));
        GraphicsStartup result;
        if (safe)
        {
            // Safe mode neither reads, leaves nor clears the marker: it is the way out, not a trial,
            // so a failed start's marker survives it and the next normal start still falls back.
            result = new GraphicsStartup
            {
                Choice = GraphicsChoice.Resolve(null, null, null, GraphicsChoice.CurrentOs, true),
                StartedWith = stored,
            };
        }
        else if (GraphicsStartMarker.TryTake(dataDir, out var failed))
        {
            result = new GraphicsStartup
            {
                Choice = GraphicsChoice.Automatic,
                StartedWith = new GraphicsValues("", "", ""),
                FellBackFrom = failed,
                ResetPending = true,
            };
        }
        else
        {
            var choice = GraphicsChoice.Resolve(stored.Rendering, stored.Card, stored.Presentation, GraphicsChoice.CurrentOs, false);
            if (!choice.IsAllAutomatic) GraphicsStartMarker.Write(dataDir, stored);
            result = new GraphicsStartup { Choice = choice, StartedWith = stored };
        }
        Current = result;
        return result;
    }

    /// <summary>Only the three graphics fields; a missing or corrupt file reads as all empty.</summary>
    private static GraphicsValues ReadStored(string path)
    {
        try
        {
            if (!File.Exists(path)) return new GraphicsValues("", "", "");
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            string Field(string name) =>
                doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                    ? v.GetString() ?? "" : "";
            return new GraphicsValues(
                Field(nameof(Settings.GraphicsRendering)),
                Field(nameof(Settings.GraphicsCard)),
                Field(nameof(Settings.GraphicsPresentation)));
        }
        catch
        {
            return new GraphicsValues("", "", "");
        }
    }

    /// <summary>The splash drew a frame: the method works, so the next start needs no recovery.
    /// Clears only this run's own marker: a safe-mode run (which writes none) or a second copy of
    /// Nota leaves another start's marker for the recovery it stands for.</summary>
    public static void FirstFrameDrawn() => GraphicsStartMarker.ClearIfOwnedBy(NotaPaths.DataDir, GraphicsMarkerOwner.Self());

    /// <summary>Puts the stored graphics values back to Automatic after a failed start (FR-015).</summary>
    public void ApplyReset(Settings settings, Action save)
    {
        if (!ResetPending) return;
        ResetPending = false;
        settings.GraphicsRendering = "";
        settings.GraphicsCard = "";
        settings.GraphicsPresentation = "";
        save();
    }

    /// <summary>Writes a one-line account of this run's choice to the log.</summary>
    public void Log(ILogSink log)
    {
        if (Choice.SafeMode) log.Info("Graphics · CPU drawing (safe graphics mode)");
        else if (FellBackFrom is { } f)
            log.Info($"Graphics · Automatic: the previous start with rendering '{f.Rendering}', card '{f.Card}', presentation '{f.Presentation}' never drew a frame");
        else if (Choice.IsAllAutomatic) log.Info("Graphics · Automatic");
        else log.Info($"Graphics · rendering {Choice.Rendering}, card {Choice.Card}, presentation {Choice.Presentation}");
    }

    // Wayland uses EGL. Keep X11 for GLX, Vulkan and forced software (including safe mode).
    internal static bool CanUseWayland(RenderingMethod method)
        => method is RenderingMethod.Automatic or RenderingMethod.Egl;

    /// <summary>Apply platform options after the default desktop backend is registered.</summary>
    public AppBuilder Apply(AppBuilder builder)
    {
        bool isLinux = OperatingSystem.IsLinux();
        if (isLinux && CanUseWayland(Choice.Rendering))
            builder.UseWaylandWithFallback().With(new WaylandPlatformOptions { AppId = LinuxAppId });

        if (Choice.IsAllAutomatic && !isLinux) return builder;
        if (OperatingSystem.IsWindows()) return ApplyWindows(builder);
        if (OperatingSystem.IsMacOS()) return ApplyMac(builder);
        return ApplyLinux(builder);
    }

    private AppBuilder ApplyWindows(AppBuilder builder)
    {
        var options = new Win32PlatformOptions();
        if (Choice.Rendering != RenderingMethod.Automatic)
        {
            var mode = Choice.Rendering switch
            {
                RenderingMethod.Angle => Win32RenderingMode.AngleEgl,
                RenderingMethod.Wgl => Win32RenderingMode.Wgl,
                RenderingMethod.Vulkan => Win32RenderingMode.Vulkan,
                _ => Win32RenderingMode.Software,
            };
            options.RenderingMode = GraphicsChoice.FallbackList(mode, options.RenderingMode, Win32RenderingMode.Software);
        }
        if (Choice.Presentation != FramePresentation.Automatic)
        {
            // The composition modes are a fallback list too: a mode this setup can't use falls
            // through to the defaults. The classic redirection surface works everywhere, so it ends it.
            var mode = Choice.Presentation == FramePresentation.LowLatency
                ? Win32CompositionMode.LowLatencyDxgiSwapChain
                : Win32CompositionMode.RedirectionSurface;
            options.CompositionMode = GraphicsChoice.FallbackList(mode, options.CompositionMode, Win32CompositionMode.RedirectionSurface);
        }
        if (Choice.Card != GraphicsCardChoice.Automatic)
        {
            var highPerformance = Choice.Card == GraphicsCardChoice.HighPerformance;
            options.GraphicsAdapterSelectionCallback = adapters => GraphicsAdapters.Pick(adapters, highPerformance);
        }
        return builder.With(options);
    }

    private AppBuilder ApplyMac(AppBuilder builder)
    {
        var options = new AvaloniaNativePlatformOptions();
        var mode = Choice.Rendering switch
        {
            RenderingMethod.Metal => AvaloniaNativeRenderingMode.Metal,
            RenderingMethod.OpenGl => AvaloniaNativeRenderingMode.OpenGl,
            _ => AvaloniaNativeRenderingMode.Software,
        };
        options.RenderingMode = GraphicsChoice.FallbackList(mode, options.RenderingMode, AvaloniaNativeRenderingMode.Software);
        return builder.With(options);
    }

    private AppBuilder ApplyLinux(AppBuilder builder)
    {
        var options = new X11PlatformOptions { WmClass = LinuxAppId };
        if (Choice.IsAllAutomatic) return builder.With(options);

        var mode = Choice.Rendering switch
        {
            RenderingMethod.Egl => X11RenderingMode.Egl,
            RenderingMethod.Glx => X11RenderingMode.Glx,
            RenderingMethod.Vulkan => X11RenderingMode.Vulkan,
            _ => X11RenderingMode.Software,
        };
        options.RenderingMode = GraphicsChoice.FallbackList(mode, options.RenderingMode, X11RenderingMode.Software);
        return builder.With(options);
    }
}
