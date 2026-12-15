// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// B1–B2 (#1247, 012): what the main window leaves attached to services and static events
// that outlive it. A handler counts as the window's when its method belongs to MainWindow or
// to a closure MainWindow declared.

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.App.Controllers;
using Nota.Application;
using Nota.Presentation;

internal static class WindowBindingChecks
{
    private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;

    private static bool Owned(Delegate handler, MainWindow window)
    {
        if (ReferenceEquals(handler.Target, window)) return true;
        for (var type = handler.Method.DeclaringType; type is not null; type = type.DeclaringType)
            if (type == typeof(MainWindow)) return true;
        return false;
    }

    private static IEnumerable<(string Name, Delegate Value)> Delegates(object? target, Type type, BindingFlags flags)
    {
        for (var t = type; t is not null && t != typeof(object); t = t.BaseType)
            foreach (var field in t.GetFields(flags | BindingFlags.DeclaredOnly))
                if (typeof(Delegate).IsAssignableFrom(field.FieldType) && field.GetValue(target) is Delegate d)
                    yield return ($"{type.Name}.{field.Name}", d);
    }

    /// <summary>The window's handlers on each outside source, by source field. The view
    /// model and its transport are the window's own: closing the window disposes them.</summary>
    internal static Dictionary<string, int> Attached(MainWindow window, MainWindowViewModel vm, bool own = false)
    {
        var instances = own ? new object[] { vm, vm.Transport } : new object[]
        {
            vm.Settings,
            App.Services.GetRequiredService<ControlApplier>(),
            App.Services.GetRequiredService<ControllerService>(),
            App.Services.GetRequiredService<MidiLearnService>(),
            App.Services.GetRequiredService<ArrangementRefresh>(),
            App.Services.GetRequiredService<ProjectVersionsBridge>(),
        };
        var statics = new[]
        {
            typeof(PianoRollView), typeof(TrackArming), typeof(InputSetups), typeof(OutputSetups),
            typeof(ClipPanelPrefs), typeof(ClipToolPrefs), typeof(NotaThemeService),
        };
        var counts = new Dictionary<string, int>();
        void Count(IEnumerable<(string Name, Delegate Value)> found)
        {
            foreach (var (name, d) in found)
            {
                int owned = d.GetInvocationList().Count(h => Owned(h, window));
                if (owned > 0) counts[name] = counts.GetValueOrDefault(name) + owned;
            }
        }
        foreach (var o in instances) Count(Delegates(o, o.GetType(), Instance));
        if (own) return counts;
        foreach (var t in statics) Count(Delegates(null, t, Static));
        // A plain reference back to the window (MCP version tools) counts as one too.
        if (ReferenceEquals(App.Services.GetRequiredService<ProjectVersionsBridge>().GetType()
                .GetProperty("Target", Instance)?.GetValue(App.Services.GetRequiredService<ProjectVersionsBridge>()), window))
            counts["ProjectVersionsBridge.Target"] = 1;
        return counts;
    }

    internal static string Show(Dictionary<string, int> counts)
        => counts.Count == 0 ? "none" : string.Join(", ", counts.OrderBy(p => p.Key).Select(p => $"{p.Key}×{p.Value}"));

    /// <summary>B1: binding the same view model again adds nothing. B2: closing leaves no
    /// handler of the window on any outside source. Closes the window.</summary>
    internal static void Run(Action<bool, string> check, MainWindow window, MainWindowViewModel vm)
    {
        var bound = Attached(window, vm);
        var own = Attached(window, vm, own: true);
        check(bound.Count > 0 && own.Count > 0,
            $"B1 The bound window listens to outside sources ({bound.Values.Sum()} handlers on {bound.Count}) and its view model ({own.Values.Sum()} on {own.Count})");
        window.DataContext = null;
        window.DataContext = vm;
        var again = Attached(window, vm);
        var ownAgain = Attached(window, vm, own: true);
        check(Show(again) == Show(bound) && Show(ownAgain) == Show(own), $"B1 Binding the view model again adds no handler ({Show(again)})");
        typeof(MainWindow).GetField("_closeConfirmed", Instance)!.SetValue(window, true);
        window.Close();
        var left = Attached(window, vm);
        check(left.Count == 0, $"B2 Closing releases every handler on outside sources (left: {Show(left)})");
        // The view model's own Dispose takes its settings listener off; it runs after ours.
        bool vmListens = Delegates(vm.Settings, vm.Settings.GetType(), Instance)
            .SelectMany(d => d.Value.GetInvocationList()).Any(h => ReferenceEquals(h.Target, vm));
        check(!vmListens, "B2 Closing disposes the window's view model, which holds the rest");
    }
}
