// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What this run actually draws with (spec 121, FR-012, research R9), for the Preferences "In use"
// line. The saved choice is only a wish: a method that can't start falls through to the next, so
// the answer comes from the window's compositor. No GPU interop means CPU drawing; otherwise the
// kinds of image handle the GPU device shares tell Direct3D, Vulkan and the rest apart, and its
// LUID names the card on Windows. Where that can't be told, the line just says GPU.

using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Rendering.Composition;

namespace Nota.App;

internal enum DrawingApi { Cpu, Direct3D, Vulkan, Gpu }

internal sealed record GraphicsInUseInfo(DrawingApi Api, string? CardName);

internal static class GraphicsInUse
{
    private static GraphicsInUseInfo? _cached;

    /// <summary>What <paramref name="visual"/>'s window draws with; cached for the run.</summary>
    public static async Task<GraphicsInUseInfo?> ProbeAsync(Visual visual)
    {
        if (_cached is not null) return _cached;
        try
        {
            var compositor = ElementComposition.GetElementVisual(visual)?.Compositor;
            if (compositor is null) return null;
            var interop = await compositor.TryGetCompositionGpuInterop();
            if (interop is null) return _cached = new GraphicsInUseInfo(DrawingApi.Cpu, null);

            var types = interop.SupportedImageHandleTypes ?? Array.Empty<string>();
            var api = types.Any(t => t.StartsWith("Vulkan", StringComparison.OrdinalIgnoreCase)) ? DrawingApi.Vulkan
                : types.Any(t => t.StartsWith("D3D", StringComparison.OrdinalIgnoreCase)) ? DrawingApi.Direct3D
                : DrawingApi.Gpu;
            return _cached = new GraphicsInUseInfo(api, GraphicsAdapters.NameForLuid(interop.DeviceLuid));
        }
        catch
        {
            return null;
        }
    }
}
