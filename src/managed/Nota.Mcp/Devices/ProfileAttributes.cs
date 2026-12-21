// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Device profiles (specs/143 R1): the unit-bearing readers and setters that used to be one MCP
// tool each keep their bodies and say which device kind they serve. DeviceProfiles finds them
// and the four device tools call them, so a new device kind adds a profile, not tools.

namespace Nota.Mcp.Devices;

/// <summary>The device chain a profile serves, as the engine groups devices on a track.</summary>
public enum ProfileFamily { Audio, Midi, Instrument }

/// <summary>Reads a device's state in units. One per (family, kind); the method takes
/// <c>trackId</c> and, for audio and MIDI effects, <c>deviceIndex</c> / <c>index</c>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ProfileReadAttribute(ProfileFamily family, int kind, string slug) : Attribute
{
    public ProfileFamily Family { get; } = family;
    public int Kind { get; } = kind;
    /// <summary>Stable profile name, also the device skill's id (specs/143 R6).</summary>
    public string Slug { get; } = slug;
    /// <summary>Bump when a value, part, readout or action changes meaning.</summary>
    public int Version { get; init; } = 1;
}

/// <summary>Sets a device's values in units; only the arguments passed change.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ProfileSetAttribute(ProfileFamily family, int kind) : Attribute
{
    public ProfileFamily Family { get; } = family;
    public int Kind { get; } = kind;
}

/// <summary>Sets one indexed part of a device (an EQ band, an Arp step). <paramref name="indexParameter"/>
/// names the method parameter that selects the part, in the method's own numbering.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ProfilePartAttribute(ProfileFamily family, int kind, string name, int count, string indexParameter) : Attribute
{
    public ProfileFamily Family { get; } = family;
    public int Kind { get; } = kind;
    public string Name { get; } = name;
    public int Count { get; } = count;
    public string IndexParameter { get; } = indexParameter;
}

/// <summary>A named device command that is not a parameter edit.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ProfileActionAttribute(ProfileFamily family, int kind, string name) : Attribute
{
    public ProfileFamily Family { get; } = family;
    public int Kind { get; } = kind;
    public string Name { get; } = name;
}

/// <summary>Raw parameter access for a family (or one rack address) — the methods the generic
/// parameter tools used to be. <c>Role</c> is "get", "set", "setById" or "action" (a numbered engine command).</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class RawParametersAttribute(string scope, string role) : Attribute
{
    public string Scope { get; } = scope;
    public string Role { get; } = role;
}
