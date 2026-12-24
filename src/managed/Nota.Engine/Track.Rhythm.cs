// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Nota Rhythm drum machine per-voice effects, kit name, and macro mappings.</summary>
public sealed class RhythmMachine
{
    private readonly Engine _engine;
    private readonly Track _track;

    internal RhythmMachine(Engine engine, Track track)
    {
        _engine = engine;
        _track = track;
    }

    private EngineHandle Handle
    {
        get { _track.EnsureAvailable(); return _engine.Handle; }
    }

    public string KitName
    {
        get => NativeText.PtrToUtf8(NativeMethods.RhythmKitName(Handle, _track.Id)) ?? "";
        set => NativeMethods.RhythmSetKitName(Handle, _track.Id, value ?? "");
    }

    public bool SetVoiceSample(int voice, string path) =>
        NativeMethods.RhythmSetVoiceSample(Handle, _track.Id, voice, path) != 0;

    public bool TryGetVoiceInfo(int voice, out SamplerInfo info)
    {
        bool ok = NativeMethods.RhythmVoiceInfo(Handle, _track.Id, voice, out var native) != 0;
        info = Track.ToSamplerInfo(ok, native);
        return ok;
    }

    public int GetVoiceSource(int voice) => NativeMethods.RhythmVoiceSource(Handle, _track.Id, voice);
    /// <summary>Capture the effect in this voice and slot. Use on the serialized control thread.</summary>
    public DeviceEditTarget? GetVoiceDeviceTarget(int voice, int slot)
    {
        if (voice < 0 || slot < 0 || !_track.IsAvailable) return null;
        ulong ReadIdentity() => NativeMethods.RhythmVoiceDeviceId(_engine.Handle, _track.Id, voice, slot);
        ulong identity = ReadIdentity();
        if (identity == 0) return null;

        return new(_engine, _track, identity, DeviceEditFamily.AudioEffect, GetVoiceDeviceBuiltinKind(voice, slot), ReadIdentity,
            () => GetVoiceDeviceParameterCount(voice, slot),
            p => GetVoiceDeviceParameterName(voice, slot, p),
            p => GetVoiceDeviceParameter(voice, slot, p),
            (p, value) =>
            {
                SetVoiceDeviceParameter(voice, slot, p, value);
                return true;
            },
            p => (GetVoiceDeviceParameterMin(voice, slot, p), GetVoiceDeviceParameterMax(voice, slot, p)),
            () => IsVoiceDeviceBypassed(voice, slot),
            bypassed => SetVoiceDeviceBypassed(voice, slot, bypassed),
            bindAudioEffect: target => new(target, this, _track.Devices, voice, slot));
    }

    public int GetVoiceDeviceCount(int voice) => NativeMethods.RhythmVoiceDeviceCount(Handle, _track.Id, voice);
    internal int ReadChorusLfoPreview(int voice, int slot, bool cents, Span<float> output) =>
        NativeMethods.ReadChorusLfoPreview(Handle, _track.Id, -1, voice, slot, true, cents, output);

    internal StereoLfoPreview ReadStereoLfoPreview(int voice, int slot, Span<float> left, Span<float> right) =>
        NativeMethods.ReadStereoLfoPreview(Handle, _track.Id, -1, voice, slot, true, left, right);

    internal AutoFilterLfoPreview ReadAutoFilterLfoPreview(int voice, int slot, Span<float> raw, Span<float> left, Span<float> right) =>
        NativeMethods.ReadAutoFilterLfoPreview(Handle, _track.Id, -1, voice, slot, true, raw, left, right);
    public int AddVoiceDevice(int voice, int kind) => NativeMethods.RhythmAddVoiceDevice(Handle, _track.Id, voice, kind);
    public bool RemoveVoiceDevice(int voice, int deviceIndex) =>
        NativeMethods.RhythmRemoveVoiceDevice(Handle, _track.Id, voice, deviceIndex) != 0;
    public void MoveVoiceDevice(int voice, int fromIndex, int toIndex) =>
        NativeMethods.RhythmMoveVoiceDevice(Handle, _track.Id, voice, fromIndex, toIndex);
    public string GetVoiceDeviceName(int voice, int deviceIndex) =>
        NativeText.PtrToUtf8(NativeMethods.RhythmVoiceDeviceName(Handle, _track.Id, voice, deviceIndex)) ?? "";
    public int GetVoiceDeviceBuiltinKind(int voice, int deviceIndex) =>
        NativeMethods.RhythmVoiceDeviceBuiltinKind(Handle, _track.Id, voice, deviceIndex);
    public int GetVoiceDeviceParameterCount(int voice, int deviceIndex) =>
        NativeMethods.RhythmVoiceDeviceParamCount(Handle, _track.Id, voice, deviceIndex);
    public string GetVoiceDeviceParameterName(int voice, int deviceIndex, int parameterIndex) =>
        NativeText.PtrToUtf8(NativeMethods.RhythmVoiceDeviceParamName(Handle, _track.Id, voice, deviceIndex, parameterIndex)) ?? "";
    public float GetVoiceDeviceParameterMin(int voice, int deviceIndex, int parameterIndex) =>
        NativeMethods.RhythmVoiceDeviceParamMin(Handle, _track.Id, voice, deviceIndex, parameterIndex);
    public float GetVoiceDeviceParameterMax(int voice, int deviceIndex, int parameterIndex) =>
        NativeMethods.RhythmVoiceDeviceParamMax(Handle, _track.Id, voice, deviceIndex, parameterIndex);
    public float GetVoiceDeviceParameter(int voice, int deviceIndex, int parameterIndex) =>
        NativeMethods.RhythmVoiceDeviceParamGet(Handle, _track.Id, voice, deviceIndex, parameterIndex);
    public void SetVoiceDeviceParameter(int voice, int deviceIndex, int parameterIndex, float value) =>
        NativeMethods.RhythmVoiceDeviceParamSet(Handle, _track.Id, voice, deviceIndex, parameterIndex, value);
    public bool IsVoiceDeviceBypassed(int voice, int deviceIndex) =>
        NativeMethods.RhythmVoiceDeviceBypassed(Handle, _track.Id, voice, deviceIndex) != 0;
    public void SetVoiceDeviceBypassed(int voice, int deviceIndex, bool bypassed) =>
        NativeMethods.RhythmSetVoiceDeviceBypassed(Handle, _track.Id, voice, deviceIndex, bypassed ? 1 : 0);
    public float GetVoiceDeviceGainReduction(int voice, int deviceIndex) =>
        NativeMethods.RhythmVoiceDeviceGainReduction(Handle, _track.Id, voice, deviceIndex);
    public int ReadVoiceDeviceScope(int voice, int deviceIndex, float[] outSamples, int maxSamples) =>
        NativeMethods.RhythmVoiceDeviceScope(Handle, _track.Id, voice, deviceIndex, outSamples, maxSamples);
    public int ReadVoiceDeviceLayerWave(int voice, int deviceIndex, int layer, float[] outSamples, int maxSamples) =>
        NativeMethods.RhythmVoiceDeviceLayerWave(Handle, _track.Id, voice, deviceIndex, layer, outSamples, maxSamples);
    internal byte[] CaptureVoiceDeviceState(int voice, int device)
    {
        EngineHandle handle = Handle;
        return DeviceChain.ReadBlob((output, capacity) =>
            NativeMethods.RhythmVoiceDeviceGetState(handle, _track.Id, voice, device, output, capacity),
            requireExactSize: true);
    }

    public void SendVoiceDeviceAction(int voice, int deviceIndex, int id, int intArg, float floatArg) =>
        NativeMethods.RhythmVoiceDeviceAction(Handle, _track.Id, voice, deviceIndex, id, intArg, floatArg);

    internal bool SetVoiceDeviceState(int voice, int device, byte[] data) =>
        NativeMethods.RhythmVoiceDeviceSetState(Handle, _track.Id, voice, device, data, data.Length) == 0;

    public bool LoadVoiceDeviceFile(int voice, int deviceIndex, string path) =>
        !string.IsNullOrEmpty(path) &&
        NativeMethods.RhythmVoiceDeviceLoadFile(Handle, _track.Id, voice, deviceIndex, path) == 0;

    public string GetVoiceDeviceText(int voice, int deviceIndex, int id)
    {
        EngineHandle handle = Handle;
        int count = NativeMethods.RhythmVoiceDeviceText(handle, _track.Id, voice, deviceIndex, id, null, 0);
        if (count <= 0)
            return "";
        var buffer = new byte[count + 1];
        NativeMethods.RhythmVoiceDeviceText(handle, _track.Id, voice, deviceIndex, id, buffer, buffer.Length);
        return Encoding.UTF8.GetString(buffer, 0, count);
    }

    public string GetMacroName(int macro) =>
        NativeText.PtrToUtf8(NativeMethods.RhythmMacroName(Handle, _track.Id, macro)) ?? "";
    public void SetMacroName(int macro, string name) =>
        NativeMethods.RhythmSetMacroName(Handle, _track.Id, macro, name ?? "");
    public int AddMacroMapping(int macro, int voice, int device, int parameter, float lo, float hi) =>
        NativeMethods.RhythmAddMacroMapping(Handle, _track.Id, macro, voice, device, parameter, lo, hi);
    public int MacroMappingCount => NativeMethods.RhythmMacroMappingCount(Handle, _track.Id);

    public bool TryGetMacroMapping(int index, out RackMapping mapping, out int curve)
    {
        bool ok = NativeMethods.RhythmMacroMappingInfo(Handle, _track.Id, index, out int m, out int v,
            out int d, out int p, out float lo, out float hi, out curve) != 0;
        mapping = ok ? new RackMapping(m, v, d, p, lo, hi) : default;
        return ok;
    }

    public bool RemoveMacroMapping(int index) =>
        NativeMethods.RhythmRemoveMacroMapping(Handle, _track.Id, index) != 0;
    public bool SetMacroMappingRange(int index, float lo, float hi) =>
        NativeMethods.RhythmSetMacroMappingRange(Handle, _track.Id, index, lo, hi) != 0;
    public bool SetMacroMappingCurve(int index, int curve) =>
        NativeMethods.RhythmSetMacroMappingCurve(Handle, _track.Id, index, curve) != 0;
    public void ClearMacros() =>
        NativeMethods.RhythmClearMacros(Handle, _track.Id);
}

public readonly record struct RackMapping(int Macro, int Chain, int Device, int Parameter, float RangeMin, float RangeMax)
{
    /// <summary>Device of a mapping onto the chain's own controls (RackCore::kPadControls).</summary>
    public const int PadControls = -2;
    /// <summary>Device of a mapping onto a rack-level control (NOTA_RACK_CONTROL); Parameter 0 = the selector.</summary>
    public const int RackControl = -3;
    /// <summary>Device of a chain's MIDI effect j is MidiDeviceBase − j (NOTA_RACK_MIDI_DEVICE_BASE).</summary>
    public const int MidiDeviceBase = -1000;
    public static int MidiDeviceAddress(int index) => MidiDeviceBase - index;

    public static int MidiDeviceIndex(int address) => MidiDeviceBase - address;

    public const int PadVolume = 0, PadPan = 1, PadTune = 2, PadDecay = 3;
}
