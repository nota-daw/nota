// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Graphics rendering preferences (spec 121, #1172), checked as data: what settings.json's graphics
// values mean on each OS (bad or other-OS values read as Automatic, never throw), the safe switch,
// the fallback rule that keeps CPU drawing last, and the failed-start marker's life cycle.

using System.Text.Json;
using Nota.Application;
using Nota.Application.Graphics;

namespace Nota.SmokeTest;

internal static class GraphicsChoiceCheck
{
    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        var oses = new[] { GraphicsOs.Windows, GraphicsOs.MacOs, GraphicsOs.Linux };

        // Empty and garbage values: Automatic everywhere (FR-008, SC-005).
        foreach (var os in oses)
        {
            yield return (GraphicsChoice.Resolve(null, null, null, os, false).IsAllAutomatic, $"graphics: null settings read as Automatic on {os}");
            yield return (GraphicsChoice.Resolve("", "", "", os, false).IsAllAutomatic, $"graphics: empty settings read as Automatic on {os}");
            yield return (GraphicsChoice.Resolve("banana", "x", "{", os, false).IsAllAutomatic, $"graphics: unknown values read as Automatic on {os}");
        }

        // Every offered method round-trips; a method from another OS reads as Automatic.
        var all = Enum.GetValues<RenderingMethod>();
        foreach (var os in oses)
        {
            var offered = GraphicsChoice.Offered(os);
            yield return (offered[0] == RenderingMethod.Automatic && offered[^1] == RenderingMethod.Cpu,
                $"graphics: {os} list starts with Automatic and ends with CPU");
            foreach (var m in all)
            {
                var got = GraphicsChoice.Resolve(GraphicsChoice.ToId(m), "", "", os, false).Rendering;
                var want = offered.Contains(m) ? m : RenderingMethod.Automatic;
                yield return (got == want, $"graphics: '{GraphicsChoice.ToId(m)}' on {os} reads as {want}");
            }
        }
        yield return (GraphicsChoice.Resolve(" ANGLE ", "", "", GraphicsOs.Windows, false).Rendering == RenderingMethod.Angle,
            "graphics: ids are trimmed and case-insensitive");
        yield return (!GraphicsChoice.Offered(GraphicsOs.MacOs).Contains(RenderingMethod.Vulkan),
            "graphics: macOS offers no Vulkan");

        // Card and presentation: Windows only; the card only with Automatic or ANGLE (research R4).
        var w = GraphicsChoice.Resolve("", "high-performance", "low-latency", GraphicsOs.Windows, false);
        yield return (w.Card == GraphicsCardChoice.HighPerformance && w.Presentation == FramePresentation.LowLatency,
            "graphics: Windows card and presentation are read");
        yield return (GraphicsChoice.Resolve("angle", "power-saving", "", GraphicsOs.Windows, false).Card == GraphicsCardChoice.PowerSaving,
            "graphics: card applies under ANGLE");
        foreach (var r in new[] { "wgl", "vulkan", "cpu" })
            yield return (GraphicsChoice.Resolve(r, "high-performance", "", GraphicsOs.Windows, false).Card == GraphicsCardChoice.Automatic,
                $"graphics: card ignored under {r}");
        foreach (var os in new[] { GraphicsOs.MacOs, GraphicsOs.Linux })
        {
            var o = GraphicsChoice.Resolve("", "high-performance", "compatibility", os, false);
            yield return (o.Card == GraphicsCardChoice.Automatic && o.Presentation == FramePresentation.Automatic,
                $"graphics: card and presentation ignored on {os}");
        }

        // Safe mode: CPU whatever is saved (FR-009).
        var safe = GraphicsChoice.Resolve("angle", "high-performance", "low-latency", GraphicsOs.Windows, true);
        yield return (safe.SafeMode && safe.Rendering == RenderingMethod.Cpu && safe.Card == GraphicsCardChoice.Automatic
            && safe.Presentation == FramePresentation.Automatic && !safe.IsAllAutomatic, "graphics: safe mode draws with the CPU");
        yield return (GraphicsChoice.IsSafeSwitch(new[] { "a.nota", "--SAFE-GRAPHICS" }, null), "graphics: --safe-graphics switch, any case");
        yield return (GraphicsChoice.IsSafeSwitch(Array.Empty<string>(), "1"), "graphics: NOTA_SAFE_GRAPHICS=1 switches");
        yield return (!GraphicsChoice.IsSafeSwitch(Array.Empty<string>(), "0"), "graphics: NOTA_SAFE_GRAPHICS=0 does not switch");
        yield return (!GraphicsChoice.IsSafeSwitch(new[] { "--safe" }, ""), "graphics: no switch, no safe mode");

        // Fallback rule: choice first, defaults after, software last, each once (FR-007).
        var l = GraphicsChoice.FallbackList("wgl", new[] { "angle", "software" }, "software");
        yield return (l.SequenceEqual(new[] { "wgl", "angle", "software" }), "graphics: fallback = choice, defaults, software");
        var d = GraphicsChoice.FallbackList("angle", new[] { "angle", "software" }, "software");
        yield return (d.SequenceEqual(new[] { "angle", "software" }), "graphics: fallback has no duplicates");
        var s = GraphicsChoice.FallbackList("software", new[] { "angle", "software" }, "software");
        yield return (s.SequenceEqual(new[] { "software" }), "graphics: a software choice is software alone");
        var n = GraphicsChoice.FallbackList("egl", null, "software");
        yield return (n.SequenceEqual(new[] { "egl", "software" }), "graphics: no defaults still ends with software");

        // The failed-start marker (FR-015, research R8).
        var dir = Path.Combine(Path.GetTempPath(), "nota-gfx-" + Guid.NewGuid().ToString("N"));
        yield return (!GraphicsStartMarker.TryTake(dir, out _), "graphics: no marker in a missing folder");
        GraphicsStartMarker.Write(dir, new GraphicsValues("wgl", "", "low-latency"));
        var took = GraphicsStartMarker.TryTake(dir, out var v, _ => false);   // as the next start sees it: the writer is gone
        yield return (took && v == new GraphicsValues("wgl", "", "low-latency"), "graphics: marker round-trips its values");
        yield return (!GraphicsStartMarker.TryTake(dir, out _), "graphics: a taken marker is gone");
        File.WriteAllText(Path.Combine(dir, GraphicsStartMarker.FileName), "not json");
        took = GraphicsStartMarker.TryTake(dir, out v);
        yield return (took && v == new GraphicsValues("", "", ""), "graphics: an unreadable marker still counts, with empty values");
        yield return (!File.Exists(Path.Combine(dir, GraphicsStartMarker.FileName)), "graphics: an unreadable marker is removed");
        // Ownership (PR review): only the start that wrote a marker clears it; a safe-mode run or
        // another copy of Nota leaves it; a marker whose process still runs is not a failure.
        var me = GraphicsMarkerOwner.Self();
        var other = new GraphicsMarkerOwner(me.Pid + 1, me.StartTicks);
        GraphicsStartMarker.Write(dir, new GraphicsValues("cpu", "", ""), me);
        GraphicsStartMarker.ClearIfOwnedBy(dir, other);
        yield return (File.Exists(Path.Combine(dir, GraphicsStartMarker.FileName)), "graphics: another process's first frame leaves the marker");
        GraphicsStartMarker.ClearIfOwnedBy(dir, me);
        yield return (!File.Exists(Path.Combine(dir, GraphicsStartMarker.FileName)), "graphics: the owner's first frame clears its marker");
        GraphicsStartMarker.Write(dir, new GraphicsValues("vulkan", "", ""), other);
        yield return (!GraphicsStartMarker.TryTake(dir, out _, _ => true), "graphics: a marker whose process still runs is not a failed start");
        yield return (File.Exists(Path.Combine(dir, GraphicsStartMarker.FileName)), "graphics: a running process's marker is left in place");
        took = GraphicsStartMarker.TryTake(dir, out v, _ => false);
        yield return (took && v.Rendering == "vulkan", "graphics: a marker whose process is gone is a failed start");
        yield return (me.IsRunning(), "graphics: this process counts as running");
        yield return (!new GraphicsMarkerOwner(0, 0).IsRunning(), "graphics: an ownerless (older) marker counts as gone");
        File.WriteAllText(Path.Combine(dir, GraphicsStartMarker.FileName), "{\"Rendering\":\"wgl\",\"Card\":\"\",\"Presentation\":\"\"}");
        took = GraphicsStartMarker.TryTake(dir, out v);
        yield return (took && v.Rendering == "wgl", "graphics: an older marker without an owner still counts as failed");
        try { Directory.Delete(dir, true); } catch { }

        // A hand-edited settings.json with a non-string graphics value (PR review): the graphics
        // fields read as Automatic and the rest of the file still loads.
        Settings? loaded = null;
        try
        {
            loaded = JsonSerializer.Deserialize<Settings>(
                "{\"Language\":\"fr\",\"GraphicsRendering\":123,\"GraphicsCard\":{\"a\":[1,2]},\"GraphicsPresentation\":null,\"SplitFades\":false}");
        }
        catch { }
        yield return (loaded is { Language: "fr", SplitFades: false, GraphicsRendering: "", GraphicsCard: "", GraphicsPresentation: "" },
            "graphics: non-string graphics values read as Automatic without losing other settings");
        if (loaded is not null) loaded.GraphicsRendering = "angle";
        var round = loaded is null ? null : JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(loaded));
        yield return (round is { GraphicsRendering: "angle", Language: "fr" }, "graphics: settings with graphics values round-trip");
    }
}
