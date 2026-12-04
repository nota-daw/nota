// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// How Nota draws (spec 121, #1172): what settings.json's graphics fields mean on this OS, and the
// fallback rule that turns a choice into the ordered list the UI framework walks until one method
// starts. Pure — no UI types — because it runs in Main before the UI framework exists, and so the
// smoke test can walk every value on every OS. Nothing here throws: a bad settings file must never
// stop Nota starting (SC-005), so an empty, unknown or other-OS value reads as Automatic.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Graphics;

public enum RenderingMethod { Automatic, Angle, Wgl, Metal, OpenGl, Egl, Glx, Vulkan, Cpu }

public enum GraphicsCardChoice { Automatic, PowerSaving, HighPerformance }

public enum FramePresentation { Automatic, LowLatency, Compatibility }

public enum GraphicsOs { Windows, MacOs, Linux }

/// <summary>The graphics choice for one run, after <see cref="GraphicsChoice.Resolve"/>.</summary>
public sealed record GraphicsChoice(
    RenderingMethod Rendering, GraphicsCardChoice Card, FramePresentation Presentation, bool SafeMode)
{
    public static readonly GraphicsChoice Automatic =
        new(RenderingMethod.Automatic, GraphicsCardChoice.Automatic, FramePresentation.Automatic, false);

    /// <summary>Nothing chosen: the UI framework's own defaults, untouched (FR-002).</summary>
    public bool IsAllAutomatic => this == Automatic;

    /// <summary>The environment variable that works like <c>--safe-graphics</c>.</summary>
    public const string SafeEnvVar = "NOTA_SAFE_GRAPHICS";

    public const string SafeArg = "--safe-graphics";

    /// <summary>The OS this process runs on.</summary>
    public static GraphicsOs CurrentOs =>
        OperatingSystem.IsWindows() ? GraphicsOs.Windows : OperatingSystem.IsMacOS() ? GraphicsOs.MacOs : GraphicsOs.Linux;

    /// <summary>The Rendering list in the order the page shows it: Automatic, this OS's GPU
    /// methods, then CPU (data-model.md).</summary>
    public static IReadOnlyList<RenderingMethod> Offered(GraphicsOs os) => os switch
    {
        GraphicsOs.Windows => new[] { RenderingMethod.Automatic, RenderingMethod.Angle, RenderingMethod.Wgl, RenderingMethod.Vulkan, RenderingMethod.Cpu },
        GraphicsOs.MacOs => new[] { RenderingMethod.Automatic, RenderingMethod.Metal, RenderingMethod.OpenGl, RenderingMethod.Cpu },
        _ => new[] { RenderingMethod.Automatic, RenderingMethod.Egl, RenderingMethod.Glx, RenderingMethod.Vulkan, RenderingMethod.Cpu },
    };

    /// <summary>Whether the graphics card can be chosen with this rendering method: only the
    /// Direct3D path (ANGLE) lets Nota pick the card (research R4).</summary>
    public static bool CardApplies(RenderingMethod r) => r is RenderingMethod.Automatic or RenderingMethod.Angle;

    /// <summary>What the stored values mean on <paramref name="os"/>. Never throws.</summary>
    public static GraphicsChoice Resolve(string? rendering, string? card, string? presentation, GraphicsOs os, bool safe)
    {
        if (safe) return new(RenderingMethod.Cpu, GraphicsCardChoice.Automatic, FramePresentation.Automatic, true);

        var r = RenderingFromId(rendering) ?? RenderingMethod.Automatic;
        if (!Offered(os).Contains(r)) r = RenderingMethod.Automatic;

        var c = GraphicsCardChoice.Automatic;
        var p = FramePresentation.Automatic;
        if (os == GraphicsOs.Windows)
        {
            if (CardApplies(r)) c = CardFromId(card) ?? GraphicsCardChoice.Automatic;
            p = PresentationFromId(presentation) ?? FramePresentation.Automatic;
        }
        return new(r, c, p, false);
    }

    /// <summary>Whether this start was asked to draw with the CPU whatever is saved (FR-009).</summary>
    public static bool IsSafeSwitch(IEnumerable<string>? args, string? env)
    {
        if (!string.IsNullOrEmpty(env) && env.Trim() != "0") return true;
        return args?.Any(a => string.Equals(a, SafeArg, StringComparison.OrdinalIgnoreCase)) == true;
    }

    /// <summary>The fallback rule (FR-007): the choice first, then the framework's defaults, and
    /// <paramref name="software"/> always last, each once. A choice of software is software alone.</summary>
    public static IReadOnlyList<T> FallbackList<T>(T chosen, IEnumerable<T>? defaults, T software)
    {
        var cmp = EqualityComparer<T>.Default;
        if (cmp.Equals(chosen, software)) return new[] { software };
        var list = new List<T> { chosen };
        foreach (var d in defaults ?? Array.Empty<T>())
            if (!cmp.Equals(d, software) && !list.Contains(d)) list.Add(d);
        list.Add(software);
        return list;
    }

    // --- stable ids, as settings.json stores them ------------------------------------------

    public static string ToId(RenderingMethod r) => r switch
    {
        RenderingMethod.Angle => "angle",
        RenderingMethod.Wgl => "wgl",
        RenderingMethod.Metal => "metal",
        RenderingMethod.OpenGl => "opengl",
        RenderingMethod.Egl => "egl",
        RenderingMethod.Glx => "glx",
        RenderingMethod.Vulkan => "vulkan",
        RenderingMethod.Cpu => "cpu",
        _ => "",
    };

    public static string ToId(GraphicsCardChoice c) => c switch
    {
        GraphicsCardChoice.PowerSaving => "power-saving",
        GraphicsCardChoice.HighPerformance => "high-performance",
        _ => "",
    };

    public static string ToId(FramePresentation p) => p switch
    {
        FramePresentation.LowLatency => "low-latency",
        FramePresentation.Compatibility => "compatibility",
        _ => "",
    };

    public static RenderingMethod? RenderingFromId(string? id) => Norm(id) switch
    {
        "" => RenderingMethod.Automatic,
        "angle" => RenderingMethod.Angle,
        "wgl" => RenderingMethod.Wgl,
        "metal" => RenderingMethod.Metal,
        "opengl" => RenderingMethod.OpenGl,
        "egl" => RenderingMethod.Egl,
        "glx" => RenderingMethod.Glx,
        "vulkan" => RenderingMethod.Vulkan,
        "cpu" => RenderingMethod.Cpu,
        _ => null,
    };

    public static GraphicsCardChoice? CardFromId(string? id) => Norm(id) switch
    {
        "" => GraphicsCardChoice.Automatic,
        "power-saving" => GraphicsCardChoice.PowerSaving,
        "high-performance" => GraphicsCardChoice.HighPerformance,
        _ => null,
    };

    public static FramePresentation? PresentationFromId(string? id) => Norm(id) switch
    {
        "" => FramePresentation.Automatic,
        "low-latency" => FramePresentation.LowLatency,
        "compatibility" => FramePresentation.Compatibility,
        _ => null,
    };

    private static string Norm(string? id) => (id ?? "").Trim().ToLowerInvariant();
}
