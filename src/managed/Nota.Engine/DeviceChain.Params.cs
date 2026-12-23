// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class DeviceChain
{
    public string GetAudioEffectName(int index) =>
        NativeText.PtrToUtf8(NativeMethods.DeviceName(Handle, _track.Id, index)) ?? "";

    public int GetAudioEffectBuiltinKind(int index) =>
        NativeMethods.TrackDeviceBuiltinKind(Handle, _track.Id, index);

    public long GetAudioEffectId(int index) =>
        NativeMethods.TrackDeviceId(Handle, _track.Id, index);

    public string GetAudioEffectPluginId(int index) =>
        NativeText.PtrToUtf8(NativeMethods.TrackDevicePluginId(Handle, _track.Id, index)) ?? "";

    public int GetAudioEffectParameterCount(int index) =>
        NativeMethods.DeviceParamCount(Handle, _track.Id, index);

    public string GetAudioEffectParameterName(int index, int parameterIndex) =>
        NativeText.PtrToUtf8(NativeMethods.DeviceParamName(Handle, _track.Id, index, parameterIndex)) ?? "";

    public float GetAudioEffectParameterMin(int index, int parameterIndex) =>
        NativeMethods.DeviceParamMin(Handle, _track.Id, index, parameterIndex);

    public float GetAudioEffectParameterMax(int index, int parameterIndex) =>
        NativeMethods.DeviceParamMax(Handle, _track.Id, index, parameterIndex);

    public float GetAudioEffectParameter(int index, int parameterIndex) =>
        NativeMethods.DeviceGetParam(Handle, _track.Id, index, parameterIndex);

    public void SetAudioEffectParameter(int index, int parameterIndex, float value) => EngineException.Check(
        NativeMethods.DeviceSetParam(Handle, _track.Id, index, parameterIndex, value), nameof(SetAudioEffectParameter));

    public float GetAudioEffectParameterDefault(int index, int parameterIndex) =>
        NativeMethods.DeviceParamDefault(Handle, _track.Id, index, parameterIndex);

    public uint GetAudioEffectParameterFlags(int index, int parameterIndex) =>
        NativeMethods.DeviceParamFlags(Handle, _track.Id, index, parameterIndex);

    public float GetBuiltinDeviceParameterDefault(int kind, int parameterIndex) =>
        NativeMethods.BuiltinDeviceParamDefault(_engine.Handle, kind, parameterIndex);

    public uint GetBuiltinDeviceParameterFlags(int kind, int parameterIndex) =>
        NativeMethods.BuiltinDeviceParamFlags(_engine.Handle, kind, parameterIndex);

    public float GetAudioEffectGainReduction(int index) =>
        NativeMethods.DeviceGainReduction(Handle, _track.Id, index);

    public int ReadAudioEffectScope(int index, float[] outSamples, int maxSamples) =>
        NativeMethods.DeviceScope(Handle, _track.Id, index, outSamples, maxSamples);

    /// <summary>Reads two cycles of Chorus delay or detune, with three voice slots per frame. Returns the active voice count.</summary>
    public int ReadChorusLfoPreview(int index, bool cents, Span<float> output) =>
        NativeMethods.ReadChorusLfoPreview(Handle, _track.Id, -1, -1, index, false, cents, output);

    /// <summary>Reads two cycles of stereo modulation in the effect's units.</summary>
    public StereoLfoPreview ReadStereoLfoPreview(int index, Span<float> left, Span<float> right) =>
        NativeMethods.ReadStereoLfoPreview(Handle, _track.Id, -1, -1, index, false, left, right);

    public AutoFilterLfoPreview ReadAutoFilterLfoPreview(int index, Span<float> raw, Span<float> left, Span<float> right) =>
        NativeMethods.ReadAutoFilterLfoPreview(Handle, _track.Id, -1, -1, index, false, raw, left, right);

    public void SendAudioEffectAction(int index, int id, int iarg, float farg) =>
        NativeMethods.DeviceAction(Handle, _track.Id, index, id, iarg, farg);

    public int ReadAudioEffectLayerWave(int index, int layer, float[] outSamples, int maxSamples) =>
        NativeMethods.DeviceLayerWave(Handle, _track.Id, index, layer, outSamples, maxSamples);

    public byte[] GetAudioEffectState(int index)
    {
        EngineHandle handle = Handle;
        return ReadBlob((buf, cap) => NativeMethods.DeviceGetState(handle, _track.Id, index, buf, cap));
    }

    public void SetAudioEffectState(int index, byte[] data)
    {
        if (data is { Length: > 0 })
            NativeMethods.DeviceSetState(Handle, _track.Id, index, data, data.Length);
    }

    public bool LoadAudioEffectFile(int index, string path) =>
        NativeMethods.DeviceLoadFile(Handle, _track.Id, index, path) == EngineResult.Ok;

    public string GetAudioEffectText(int index, int id)
    {
        EngineHandle handle = Handle;
        return NativeText.ReadUtf8((b, c) => NativeMethods.DeviceText(handle, _track.Id, index, id, b, c));
    }

    public bool SetEqBandText(int index, int band, string label, string note) =>
        NativeMethods.EqSetBandText(Handle, _track.Id, index, band, label ?? "", note ?? "") != 0;

    public string GetEqBandText(int index, int band, int which)
    {
        EngineHandle handle = Handle;
        return NativeText.ReadUtf8((b, c) => NativeMethods.EqBandText(handle, _track.Id, index, band, which, b, c));
    }

    public bool IsAudioEffectBypassed(int index) =>
        NativeMethods.DeviceBypassed(Handle, _track.Id, index) != 0;

    public void SetAudioEffectBypassed(int index, bool bypassed) => EngineException.Check(
        NativeMethods.SetDeviceBypassed(Handle, _track.Id, index, bypassed ? 1 : 0), nameof(SetAudioEffectBypassed));

    public float GetInstrumentParameterDefault(int parameterIndex) =>
        NativeMethods.InstrumentParamDefault(Handle, _track.Id, parameterIndex);

    public void OpenPluginEditor(int deviceIndex) => EngineException.Check(
        NativeMethods.PluginOpenEditor(Handle, _track.Id, deviceIndex), nameof(OpenPluginEditor));

    public void ClosePluginEditor(int deviceIndex) => EngineException.Check(
        NativeMethods.PluginCloseEditor(Handle, _track.Id, deviceIndex), nameof(ClosePluginEditor));

    public bool IsPluginEditorOpen(int deviceIndex) =>
        NativeMethods.PluginEditorIsOpen(Handle, _track.Id, deviceIndex) != 0;

    public byte[] GetPluginState(int deviceIndex, bool includeEditorPreviews = true)
    {
        EngineHandle handle = Handle;
        return ReadBlob((buf, cap) => includeEditorPreviews
            ? NativeMethods.PluginGetState(handle, _track.Id, deviceIndex, buf, cap)
            : NativeMethods.PluginGetStateWithoutPreviews(handle, _track.Id, deviceIndex, buf, cap));
    }

    public void SetPluginState(int deviceIndex, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EngineException.Check(NativeMethods.PluginSetState(Handle, _track.Id, deviceIndex, data, data.Length),
            nameof(SetPluginState));
    }

    public byte[] GetPluginPreview(int deviceIndex)
    {
        EngineHandle handle = Handle;
        return ReadBlob((buf, cap) => NativeMethods.PluginPreviewGet(handle, _track.Id, deviceIndex, buf, cap),
            requireExactSize: true);
    }

    public bool SetPluginPreview(int deviceIndex, byte[] jpeg)
    {
        ArgumentNullException.ThrowIfNull(jpeg);
        return NativeMethods.PluginPreviewSet(Handle, _track.Id, deviceIndex,
            jpeg.Length > 0 ? jpeg : null, jpeg.Length) == EngineResult.Ok;
    }

    public int GetPluginPreviewSerial(int deviceIndex) =>
        NativeMethods.PluginPreviewSerial(Handle, _track.Id, deviceIndex);

    public int GetPluginSleepMode(int deviceIndex) =>
        NativeMethods.PluginSleepMode(Handle, _track.Id, deviceIndex);

    public void SetPluginSleepMode(int deviceIndex, int mode) => EngineException.Check(
        NativeMethods.PluginSetSleepMode(Handle, _track.Id, deviceIndex, mode), nameof(SetPluginSleepMode));

    public bool IsDeviceFolded(int deviceIndex) =>
        NativeMethods.DeviceFolded(Handle, _track.Id, deviceIndex) != 0;

    public void SetDeviceFolded(int deviceIndex, bool folded) =>
        NativeMethods.SetDeviceFolded(Handle, _track.Id, deviceIndex, folded ? 1 : 0);

    public PluginLoadStatus GetPluginLoadStatus(int deviceIndex)
    {
        EngineHandle handle = Handle;
        var state = (PluginLoadState)NativeMethods.DevicePluginLoadState(handle, _track.Id, deviceIndex);
        int reason = NativeMethods.DevicePluginLoadReasonCode(handle, _track.Id, deviceIndex);
        string? arg = NativeText.PtrToUtf8(NativeMethods.DevicePluginLoadReasonArg(handle, _track.Id, deviceIndex));
        return new PluginLoadStatus(state, reason, arg);
    }

    public bool PerformPluginLoadAction(int deviceIndex, int action) =>
        NativeMethods.DevicePluginLoadAction(Handle, _track.Id, deviceIndex, action) == EngineResult.Ok;

    public int GetPluginParameterCount(int deviceIndex) =>
        NativeMethods.PluginParamCount(Handle, _track.Id, deviceIndex);

    public int GetPluginParameterIndexFromV1(int deviceIndex, int parameterIndex) =>
        NativeMethods.PluginParamIndexFromV1(Handle, _track.Id, deviceIndex, parameterIndex);

    public string GetPluginParameterId(int deviceIndex, int parameterIndex) =>
        NativeText.PtrToUtf8(NativeMethods.PluginParamId(Handle, _track.Id, deviceIndex, parameterIndex)) ?? "";

    public string GetPluginParameterName(int deviceIndex, int parameterIndex) =>
        NativeText.PtrToUtf8(NativeMethods.PluginParamName(Handle, _track.Id, deviceIndex, parameterIndex)) ?? "";

    public string GetPluginParameterText(int deviceIndex, int parameterIndex) =>
        NativeText.PtrToUtf8(NativeMethods.PluginParamText(Handle, _track.Id, deviceIndex, parameterIndex)) ?? "";

    public int GetPluginParameterSteps(int deviceIndex, int parameterIndex) =>
        NativeMethods.PluginParamSteps(Handle, _track.Id, deviceIndex, parameterIndex);

    public string GetPluginParameterStepText(int deviceIndex, int parameterIndex, int step) =>
        NativeText.PtrToUtf8(NativeMethods.PluginParamStepText(Handle, _track.Id, deviceIndex, parameterIndex, step)) ?? "";

    public float GetPluginParameterDefault(int deviceIndex, int parameterIndex) =>
        NativeMethods.PluginParamDefault(Handle, _track.Id, deviceIndex, parameterIndex);

    public float GetPluginParameter(int deviceIndex, int parameterIndex) =>
        NativeMethods.PluginParamGet(Handle, _track.Id, deviceIndex, parameterIndex);

    public void SetPluginParameter(int deviceIndex, int parameterIndex, float normalized) => EngineException.Check(
        NativeMethods.PluginParamSet(Handle, _track.Id, deviceIndex, parameterIndex, normalized), nameof(SetPluginParameter));

    public int GetPluginLastTouchedParameter(int deviceIndex) =>
        NativeMethods.PluginLastTouchedParam(Handle, _track.Id, deviceIndex);

    // --- MIDI effects ---
    public int GetMidiEffectKind(int index) => NativeMethods.MidiEffectKind(Handle, _track.Id, index);
    public int GetMidiEffectLastIn(int index) => NativeMethods.MidiEffectLastIn(Handle, _track.Id, index);
    public int GetMidiEffectLastOut(int index) => NativeMethods.MidiEffectLastOut(Handle, _track.Id, index);
    public int ReadMidiEffectScope(int index, float[] output) =>
        NativeMethods.MidiEffectScope(Handle, _track.Id, index, output, output.Length);
    public void SendMidiEffectCommand(int index, int command) =>
        NativeMethods.MidiEffectCommand(Handle, _track.Id, index, command);

    public byte[] GetMidiEffectState(int index)
    {
        EngineHandle handle = Handle;
        return ReadBlob((buf, cap) => NativeMethods.MidiEffectGetState(handle, _track.Id, index, buf, cap));
    }

    public bool SetMidiEffectState(int index, byte[] data, bool checkpoint) =>
        data is { Length: > 0 } && NativeMethods.MidiEffectSetState(Handle, _track.Id, index, data, data.Length,
            checkpoint ? 1 : 0) == EngineResult.Ok;

    public string GetMidiEffectName(int index) =>
        NativeText.PtrToUtf8(NativeMethods.MidiEffectName(Handle, _track.Id, index)) ?? "";
    public int GetMidiEffectParameterCount(int index) =>
        NativeMethods.MidiEffectParamCount(Handle, _track.Id, index);
    public string GetMidiEffectParameterName(int index, int parameterIndex) =>
        NativeText.PtrToUtf8(NativeMethods.MidiEffectParamName(Handle, _track.Id, index, parameterIndex)) ?? "";
    public float GetMidiEffectParameterMin(int index, int parameterIndex) =>
        NativeMethods.MidiEffectParamMin(Handle, _track.Id, index, parameterIndex);
    public float GetMidiEffectParameterMax(int index, int parameterIndex) =>
        NativeMethods.MidiEffectParamMax(Handle, _track.Id, index, parameterIndex);
    public float GetMidiEffectParameter(int index, int parameterIndex) =>
        NativeMethods.MidiEffectGetParam(Handle, _track.Id, index, parameterIndex);
    public void SetMidiEffectParameter(int index, int parameterIndex, float value) =>
        NativeMethods.MidiEffectSetParam(Handle, _track.Id, index, parameterIndex, value);
    public float GetMidiEffectParameterDefault(int index, int parameterIndex) =>
        NativeMethods.MidiEffectParamDefault(Handle, _track.Id, index, parameterIndex);
    public bool IsMidiEffectBypassed(int index) =>
        NativeMethods.MidiEffectBypassed(Handle, _track.Id, index) != 0;
    public void SetMidiEffectBypassed(int index, bool bypassed) =>
        NativeMethods.MidiEffectSetBypassed(Handle, _track.Id, index, bypassed ? 1 : 0);
    public bool IsMidiEffectFolded(int index) =>
        NativeMethods.MidiEffectFolded(Handle, _track.Id, index) != 0;
    public void SetMidiEffectFolded(int index, bool folded) =>
        NativeMethods.MidiEffectSetFolded(Handle, _track.Id, index, folded ? 1 : 0);
    public void SetMidiEffectCcDestination(int index, int destDevice, int destParam) =>
        NativeMethods.MidiEffectSetCcDest(Handle, _track.Id, index, destDevice, destParam);
    public void SetMidiEffectCcDepth(int index, float depth) =>
        NativeMethods.MidiEffectSetCcDepth(Handle, _track.Id, index, depth);
    public int GetMidiEffectCcDestinationDevice(int index) =>
        NativeMethods.MidiEffectCcDestDevice(Handle, _track.Id, index);
    public int GetMidiEffectCcDestinationParameter(int index) =>
        NativeMethods.MidiEffectCcDestParam(Handle, _track.Id, index);
    public float GetMidiEffectCcDepth(int index) =>
        NativeMethods.MidiEffectCcDepth(Handle, _track.Id, index);

    public (int Chain, int Slot) GetMidiEffectCcDestinationPath(int index) =>
        NativeMethods.MidiEffectCcDestPath(Handle, _track.Id, index, out int chain, out int slot) == 0
            ? (chain, slot) : (-1, -1);

    public bool SetMidiEffectCcDestinationPath(int index, int chain, int slot) =>
        NativeMethods.MidiEffectSetCcDestPath(Handle, _track.Id, index, chain, slot) == 0;

    public static bool RunReverbWrapSelfTest(Engine engine) => NativeMethods.ReverbWrapSelfTest(engine.Handle) != 0;
}
