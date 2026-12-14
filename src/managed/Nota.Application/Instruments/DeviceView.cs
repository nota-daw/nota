// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The card size of a built-in audio effect that comes in more than one size (Nota Auto Filter,
// #531). The size is the device's own "View" param (0 = L, 1 = S, and 2 = XL for the devices
// whose View goes up to 2: Nota EQ-8 and Dynamic EQ-8, #540), so it saves with the
// project and follows a duplicated device; old projects open in L. It is editor state, not
// sound: presets neither save nor apply it (the engine skips "View" by name), A/B leaves it
// alone and it is not offered for automation.

namespace Nota.Application;

[Flags]
public enum DeviceParamFlags : uint
{
    Sound = 0,
    EditorView = 1u << 0,
    DisplayState = 1u << 1,
    Config = 1u << 2,
    NoPreset = 1u << 3,
}

public static class DeviceView
{
    public const string ParamName = "View";

    /// <summary>True for the param name that holds the card size.</summary>
    public static bool IsViewParam(string name) => name == ParamName;

    public static DeviceParamFlags Flags(Nota.Engine.DeviceChain devices, int deviceIndex, int paramIndex)
        => (DeviceParamFlags)devices.GetAudioEffectParameterFlags(deviceIndex, paramIndex);

    public static DeviceParamFlags BuiltinFlags(Nota.Engine.DeviceChain devices, int builtinKind, int paramIndex)
        => builtinKind >= 0 ? (DeviceParamFlags)devices.GetBuiltinDeviceParameterFlags(builtinKind, paramIndex) : DeviceParamFlags.Sound;

    public static bool IsPresetParam(Nota.Engine.DeviceChain devices, int deviceIndex, int paramIndex)
        => (Flags(devices, deviceIndex, paramIndex) & (DeviceParamFlags.EditorView | DeviceParamFlags.NoPreset)) == 0;

    public static bool IsBuiltinSoundParam(Nota.Engine.DeviceChain devices, int builtinKind, int paramIndex)
        => (BuiltinFlags(devices, builtinKind, paramIndex) & (DeviceParamFlags.EditorView | DeviceParamFlags.Config)) == 0;

    /// <summary>Parameters belonging to editor view, visualiser/audition display, or runtime config rather than an A/B sound snapshot.</summary>
    public static bool IsSnapshotExcludedParam(Nota.Engine.DeviceChain devices, int deviceIndex, int paramIndex)
        => (Flags(devices, deviceIndex, paramIndex) &
            (DeviceParamFlags.EditorView | DeviceParamFlags.DisplayState | DeviceParamFlags.NoPreset)) != 0;

    /// <summary>Parameters that configure structural audio state and are excluded from automation, MIDI Learn, and pickers.</summary>
    public static bool IsConfigurationParam(Nota.Engine.DeviceChain devices, int deviceIndex, int paramIndex)
        => (Flags(devices, deviceIndex, paramIndex) & DeviceParamFlags.Config) != 0;

    /// <summary>True for a controllable sound parameter (excludes editor view, retired empty slots, and configuration switches).</summary>
    public static bool IsSoundParam(Nota.Engine.DeviceChain devices, int deviceIndex, int paramIndex)
        => (Flags(devices, deviceIndex, paramIndex) & (DeviceParamFlags.EditorView | DeviceParamFlags.Config)) == 0;

    /// <summary>The index of the device's View param, or -1 when it has only one size.</summary>
    public static int Index(Nota.Engine.DeviceChain devices, int deviceIndex)
    {
        int pc = devices.GetAudioEffectParameterCount(deviceIndex);
        for (int i = pc - 1; i >= 0; i--)
            if (devices.GetAudioEffectParameterName(deviceIndex, i) == ParamName) return i;
        return -1;
    }

    /// <summary>The card size as it is set now; L for a device with one size.</summary>
    public static CardSize Size(Nota.Engine.DeviceChain devices, int deviceIndex)
    {
        int i = Index(devices, deviceIndex);
        if (i < 0) return CardSize.L;
        int v = (int)MathF.Round(devices.GetAudioEffectParameter(deviceIndex, i));
        return v switch { 1 => CardSize.S, 2 => CardSize.XL, _ => CardSize.L };
    }

    /// <summary>Sets the card size. XL is written only for a device whose View goes up to 2.</summary>
    public static void SetSize(Nota.Engine.DeviceChain devices, int deviceIndex, CardSize size)
    {
        int i = Index(devices, deviceIndex);
        if (i < 0 || (size == CardSize.XL && !SupportsXlParam(devices, deviceIndex))) return;
        devices.SetAudioEffectParameter(deviceIndex, i, (float)size);
    }

    /// <summary>True when the device's View param can hold XL (its max is 2).</summary>
    public static bool SupportsXlParam(Nota.Engine.DeviceChain devices, int deviceIndex)
        => Index(devices, deviceIndex) is var i and >= 0 && devices.GetAudioEffectParameterMax(deviceIndex, i) >= 1.5f;

    /// <summary>True when the device's card is set to the mini (S) size.</summary>
    public static bool IsMini(Nota.Engine.DeviceChain devices, int deviceIndex) => Size(devices, deviceIndex) == CardSize.S;

    public static void SetMini(Nota.Engine.DeviceChain devices, int deviceIndex, bool mini)
        => SetSize(devices, deviceIndex, mini ? CardSize.S : CardSize.L);
}

/// <summary>A device card's size: L (the full card), S (260 wide), XL (the panel above the chain, #540).</summary>
public enum CardSize { L = 0, S = 1, XL = 2 }
