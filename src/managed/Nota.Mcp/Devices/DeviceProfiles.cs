// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The registry of device profiles (specs/143 R1–R2). Built once by reflection over the MCP tool
// classes: a profile's values come from its setter's parameters, its readouts from its reader's
// record, so the code and its description cannot drift apart.

using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace Nota.Mcp.Devices;

public sealed record ValueSpec(string Name, string Type, string? Description, bool Required);
/// <summary>An indexed part; Guide is its setter's own help (valid index names, units, what each value does).</summary>
public sealed record PartSpec(string Name, int Count, string IndexType, string? IndexDescription, string? Guide, ValueSpec[] Values);
public sealed record ReadoutSpec(string Name, string Type);
public sealed record ActionSpec(string Name, string? Description);

/// <summary>One device kind's profile: what it reads, sets and runs, and the methods that do it.</summary>
public sealed class DeviceProfile
{
    internal DeviceProfile(ProfileFamily family, int kind, string slug, int version, MethodInfo read)
    {
        Family = family; Kind = kind; Slug = slug; Version = version; ReadMethod = read;
        Guide = read.GetCustomAttribute<DescriptionAttribute>()?.Description;
        Readouts = ReadoutsOf(UnwrapTask(read.ReturnType));
    }

    public ProfileFamily Family { get; }
    public int Kind { get; }
    public string Slug { get; }
    public int Version { get; }
    /// <summary>The reader's description: what the device is and what each reading means.</summary>
    public string? Guide { get; }
    public ReadoutSpec[] Readouts { get; }
    public ValueSpec[] Values => SetMethod is null ? [] : DeviceProfiles.ValuesOf(SetMethod, null);
    /// <summary>Optional arguments of the reader (Mosaic includeZones, Twin part): get_device_state options.</summary>
    public ValueSpec[] ReadOptions => DeviceProfiles.ValuesOf(ReadMethod, null);
    public string? SetGuide => SetMethod?.GetCustomAttribute<DescriptionAttribute>()?.Description;
    public IReadOnlyList<(ProfilePartAttribute Part, MethodInfo Method)> Parts => _parts;
    public IReadOnlyList<(ProfileActionAttribute Action, MethodInfo Method)> Actions => _actions;

    internal MethodInfo ReadMethod { get; }
    internal MethodInfo? SetMethod { get; set; }
    internal readonly List<(ProfilePartAttribute Part, MethodInfo Method)> _parts = [];
    internal readonly List<(ProfileActionAttribute Action, MethodInfo Method)> _actions = [];

    public PartSpec[] PartSpecs => [.. _parts.Select(p =>
    {
        var index = p.Method.GetParameters().First(x => x.Name == p.Part.IndexParameter);
        return new PartSpec(p.Part.Name, p.Part.Count, DeviceProfiles.JsonType(index.ParameterType),
            index.GetCustomAttribute<DescriptionAttribute>()?.Description, p.Method.GetCustomAttribute<DescriptionAttribute>()?.Description,
            DeviceProfiles.ValuesOf(p.Method, p.Part.IndexParameter));
    })];

    public ActionSpec[] ActionSpecs => [.. _actions.Select(a =>
        new ActionSpec(a.Action.Name, a.Method.GetCustomAttribute<DescriptionAttribute>()?.Description))];

    private static ReadoutSpec[] ReadoutsOf(Type t) =>
        t == typeof(void) || t == typeof(string) || t.IsPrimitive ? [] :
        [.. (Nullable.GetUnderlyingType(t) ?? t).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0)
            .Select(p => new ReadoutSpec(JsonNamingPolicy.CamelCase.ConvertName(p.Name), DeviceProfiles.JsonType(p.PropertyType)))];

    internal static Type UnwrapTask(Type t) =>
        t == typeof(Task) ? typeof(void) : t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Task<>) ? t.GetGenericArguments()[0] : t;
}

/// <summary>A raw-parameter access method for one scope ("audio", "plugin", "midirack.midi"…).</summary>
internal sealed record RawAccess(MethodInfo? Get, MethodInfo? Set, MethodInfo? SetById, MethodInfo? Action);

public static class DeviceProfiles
{
    // Parameters a profile method takes from the device address, never from the caller's values.
    internal static readonly HashSet<string> AddressParameters = new(StringComparer.Ordinal)
        { "trackId", "deviceIndex", "index", "midiIndex", "chain", "device" };

    private static readonly Lazy<(Dictionary<(ProfileFamily, int), DeviceProfile> Profiles, Dictionary<string, RawAccess> Raw)> Built =
        new(Build);

    public static IReadOnlyCollection<DeviceProfile> All => Built.Value.Profiles.Values;

    public static DeviceProfile? Find(ProfileFamily family, int kind) =>
        Built.Value.Profiles.GetValueOrDefault((family, kind));

    internal static RawAccess? Raw(string scope) => Built.Value.Raw.GetValueOrDefault(scope);

    private static (Dictionary<(ProfileFamily, int), DeviceProfile>, Dictionary<string, RawAccess>) Build()
    {
        var methods = typeof(DeviceProfiles).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .ToArray();
        var profiles = new Dictionary<(ProfileFamily, int), DeviceProfile>();
        foreach (var m in methods)
        {
            if (m.GetCustomAttribute<ProfileReadAttribute>() is not { } r) continue;
            if (!profiles.TryAdd((r.Family, r.Kind), new DeviceProfile(r.Family, r.Kind, r.Slug, r.Version, m)))
                throw new InvalidOperationException($"Two device profiles read {r.Family} kind {r.Kind}.");
        }
        DeviceProfile Owner(ProfileFamily f, int k, MethodInfo m) => profiles.GetValueOrDefault((f, k))
            ?? throw new InvalidOperationException($"{m.DeclaringType!.Name}.{m.Name} has no [ProfileRead] for {f} kind {k}.");
        foreach (var m in methods)
        {
            if (m.GetCustomAttribute<ProfileSetAttribute>() is { } s)
            {
                var p = Owner(s.Family, s.Kind, m);
                if (p.SetMethod is not null) throw new InvalidOperationException($"Two setters for {s.Family} kind {s.Kind}.");
                p.SetMethod = m;
            }
            if (m.GetCustomAttribute<ProfilePartAttribute>() is { } part)
            {
                if (m.GetParameters().All(x => x.Name != part.IndexParameter))
                    throw new InvalidOperationException($"{m.Name} has no parameter {part.IndexParameter}.");
                Owner(part.Family, part.Kind, m)._parts.Add((part, m));
            }
            if (m.GetCustomAttribute<ProfileActionAttribute>() is { } action)
                Owner(action.Family, action.Kind, m)._actions.Add((action, m));
        }
        var raw = new Dictionary<string, RawAccess>(StringComparer.Ordinal);
        foreach (var m in methods)
            foreach (var a in m.GetCustomAttributes<RawParametersAttribute>())
            {
                var cur = raw.GetValueOrDefault(a.Scope) ?? new RawAccess(null, null, null, null);
                raw[a.Scope] = a.Role switch
                {
                    "get" => cur with { Get = m },
                    "set" => cur with { Set = m },
                    "setById" => cur with { SetById = m },
                    "action" => cur with { Action = m },
                    _ => throw new InvalidOperationException($"Unknown raw role {a.Role}."),
                };
            }
        return (profiles, raw);
    }

    internal static ValueSpec[] ValuesOf(MethodInfo m, string? partIndex) =>
        [.. m.GetParameters().Where(p => p.Name is { } n && !AddressParameters.Contains(n) && n != partIndex)
            .Select(p => new ValueSpec(p.Name!, JsonType(p.ParameterType),
                p.GetCustomAttribute<DescriptionAttribute>()?.Description, !p.HasDefaultValue))];

    internal static string JsonType(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t == typeof(bool)) return "boolean";
        if (t == typeof(string)) return "string";
        if (t == typeof(int) || t == typeof(long) || t == typeof(short)) return "integer";
        if (t == typeof(float) || t == typeof(double) || t == typeof(decimal)) return "number";
        if (t.IsEnum) return "string";
        if (t.IsArray) return JsonType(t.GetElementType()!) + "[]";
        return "object";
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Invokes a profile or raw method on its tool class, binding the address and the caller's values by
    /// name. Every unknown name and every value of the wrong type is reported together, before the call.</summary>
    internal static async Task<object?> InvokeAsync(IServiceProvider services, MethodInfo method,
        IReadOnlyDictionary<string, object?> address, IReadOnlyDictionary<string, JsonElement>? values, string? partIndexName = null)
    {
        var parameters = method.GetParameters();
        var args = new object?[parameters.Length];
        var errors = new List<string>();
        if (values is not null)
            foreach (var name in values.Keys)
                if (parameters.All(p => p.Name != name) || AddressParameters.Contains(name))
                    errors.Add($"{name}: not a value of this device (see describe_device)");
        for (int i = 0; i < parameters.Length; i++)
        {
            var p = parameters[i];
            if (p.Name is { } n && address.TryGetValue(n, out var a)) args[i] = Convert(a, p.ParameterType);
            else if (p.Name is { } v && values is not null && values.TryGetValue(v, out var json))
            {
                try { args[i] = json.Deserialize(p.ParameterType, Json); }
                catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
                { errors.Add($"{v}: expected {JsonType(p.ParameterType)}"); }
            }
            else if (p.HasDefaultValue) args[i] = p.DefaultValue;
            else if (p.ParameterType == typeof(CancellationToken)) args[i] = CancellationToken.None;
            else errors.Add($"{p.Name}: required");
        }
        if (errors.Count > 0) throw new ArgumentException("Nothing changed. " + string.Join("; ", errors));
        var instance = ActivatorUtilities.CreateInstance(services, method.DeclaringType!);
        object? result;
        try { result = method.Invoke(instance, args); }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); throw; }
        if (result is Task task)
        {
            await task.ConfigureAwait(false);
            var type = task.GetType();
            return type.IsGenericType && type.GetProperty("Result") is { } r && r.PropertyType.Name != "VoidTaskResult" ? r.GetValue(task) : null;
        }
        return result;
    }

    private static object? Convert(object? value, Type target)
    {
        if (value is null) return null;
        var t = Nullable.GetUnderlyingType(target) ?? target;
        return t.IsInstanceOfType(value) ? value : System.Convert.ChangeType(value, t, System.Globalization.CultureInfo.InvariantCulture);
    }
}
