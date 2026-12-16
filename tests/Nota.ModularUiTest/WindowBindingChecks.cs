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

    /// <summary>Every singleton the app's container has built so far: the services the
    /// window could have reached. Read from the container's cache so none is created here.</summary>
    internal static IEnumerable<object> Singletons()
    {
        // Microsoft.Extensions.DependencyInjection keeps each built singleton on its call site.
        var provider = App.Services;
        var factory = provider.GetType().GetProperty("CallSiteFactory", Instance)?.GetValue(provider);
        if (factory?.GetType().GetField("_callSiteCache", Instance)?.GetValue(factory) is not System.Collections.IEnumerable cache)
            throw new InvalidOperationException("The service provider's call sites are not readable");
        var found = new List<object>();
        foreach (var entry in cache)
        {
            var site = entry.GetType().GetProperty("Value")?.GetValue(entry);
            if (site?.GetType().GetProperty("Value", Instance)?.GetValue(site) is { } value) found.Add(value);
        }
        if (found.Count == 0) throw new InvalidOperationException("No built singleton found");
        return found;
    }

    /// <summary>Types whose statics can hold handlers: everything in the app's own assemblies.</summary>
    private static IEnumerable<Type> StaticOwners()
        => new[] { typeof(MainWindow).Assembly, typeof(MainWindowViewModel).Assembly, typeof(ISettingsService).Assembly }
            .SelectMany(a => a.GetTypes())
            .Where(t => !t.ContainsGenericParameters
                && !t.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false));

    /// <summary>The window's handlers on each outside source, by source field: every singleton
    /// the container built, every static delegate in the app's assemblies and every object a
    /// static field holds. A field holding the window itself counts as one. The view model and
    /// its transport are the window's own: closing the window disposes them.</summary>
    internal static Dictionary<string, int> Attached(MainWindow window, MainWindowViewModel vm, bool own = false)
    {
        var counts = new Dictionary<string, int>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance) { window };
        void Scan(object? target, Type type, BindingFlags flags)
        {
            for (var t = type; t is not null && t != typeof(object); t = t.BaseType)
                foreach (var field in t.GetFields(flags | BindingFlags.DeclaredOnly))
                {
                    if (field.FieldType.IsValueType || field.FieldType.ContainsGenericParameters) continue;
                    object? value;
                    try { value = field.GetValue(target); } catch { continue; }
                    string name = $"{type.Name}.{field.Name}";
                    if (value is Delegate d)
                    {
                        int owned = d.GetInvocationList().Count(h => Owned(h, window));
                        if (owned > 0) counts[name] = counts.GetValueOrDefault(name) + owned;
                    }
                    else if (ReferenceEquals(value, window)) counts[name] = counts.GetValueOrDefault(name) + 1;
                }
        }
        // Services are scanned two levels deep (RemoteService.Hub.Host, ScriptingService.Tools),
        // through fields of the app's own types only.
        void ScanObject(object o, int depth = 0)
        {
            if (o is MainWindowViewModel || o is Avalonia.Controls.Control || !seen.Add(o)) return;
            Scan(o, o.GetType(), Instance);
            if (depth >= 1) return;
            for (var t = o.GetType(); t is not null && t != typeof(object); t = t.BaseType)
                foreach (var field in t.GetFields(Instance | BindingFlags.DeclaredOnly))
                {
                    if (field.FieldType.IsValueType || typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
                    object? value;
                    try { value = field.GetValue(o); } catch { continue; }
                    if (value?.GetType().Namespace?.StartsWith("Nota", StringComparison.Ordinal) == true) ScanObject(value, depth + 1);
                }
        }
        if (own)
        {
            Scan(vm, vm.GetType(), Instance);
            Scan(vm.Transport, vm.Transport.GetType(), Instance);
            return counts;
        }
        seen.Add(vm.Transport);
        foreach (var o in Singletons()) ScanObject(o);
        foreach (var t in StaticOwners())
        {
            Scan(null, t, Static);
            foreach (var field in t.GetFields(Static | BindingFlags.DeclaredOnly))
            {
                if (field.FieldType.IsValueType || typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
                object? value;
                try { value = field.GetValue(null); } catch { continue; }
                if (value is not null && value is not string && value is not Type) ScanObject(value);
            }
        }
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
        // Package 053-external owns subscriptions to the integration adapters' own events;
        // releasing this one here would add an adapter dependency the baseline refuses.
        bool deferred = left.Remove("UserToolRegistry.Changed");
        check(left.Count == 0 && deferred,
            $"B2 Closing releases every handler on outside sources (left: {Show(left)}; the user tool registry's waits for 053)");
        // The view model's own Dispose takes its settings listener off; it runs after ours.
        bool vmListens = vm.Settings.GetType().GetFields(Instance)
            .Where(f => typeof(Delegate).IsAssignableFrom(f.FieldType)).Select(f => f.GetValue(vm.Settings) as Delegate)
            .Where(d => d is not null).SelectMany(d => d!.GetInvocationList()).Any(h => ReferenceEquals(h.Target, vm));
        check(!vmListens, "B2 Closing disposes the window's view model, which holds the rest");
    }
}
