// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Connected gamepads and their live input. The device list is empty on platforms without gamepad support.</summary>
public sealed class GamepadInput
{
    private readonly Engine _engine;

    internal GamepadInput(Engine engine) => _engine = engine;

    public void Start() => NativeMethods.GamepadStart(_engine.Handle);
    public void Stop() => NativeMethods.GamepadStop(_engine.Handle);
    public int Count => NativeMethods.GamepadCount(_engine.Handle);

    public IReadOnlyList<ConnectedDevice> GetDevices()
    {
        EngineHandle handle = _engine.Handle;
        var devices = new ConnectedDevice[NativeMethods.GamepadCount(handle)];
        for (int i = 0; i < devices.Length; i++)
        {
            string uid = NativeText.PtrToUtf8(NativeMethods.GamepadUid(handle, i)) ?? "";
            string name = NativeText.PtrToUtf8(NativeMethods.GamepadName(handle, i)) ?? "";
            devices[i] = new ConnectedDevice(uid, name);
        }
        return devices;
    }

    /// <summary>Drain queued button edges. Each event's pad index refers to a slot in the device list.</summary>
    public unsafe int ReadButtonEvents(Span<GamepadButtonEdge> buffer)
    {
        EngineHandle handle = _engine.Handle;
        if (buffer.IsEmpty)
            return 0;
        Span<NativeGamepadButtonEvent> native = buffer.Length <= 64
            ? stackalloc NativeGamepadButtonEvent[buffer.Length]
            : new NativeGamepadButtonEvent[buffer.Length];
        int count;
        fixed (NativeGamepadButtonEvent* pointer = native)
            count = NativeMethods.GamepadPollEvents(handle, pointer, native.Length);
        for (int i = 0; i < count; i++)
            buffer[i] = new GamepadButtonEdge(native[i].Pressed != 0, native[i].ButtonId, native[i].Pad);
        return count;
    }

    /// <summary>Read the current left stick X/Y, right stick X/Y and left/right trigger values, in that order.</summary>
    public int ReadAxisValues(int pad, int[]? buffer)
    {
        EngineHandle handle = _engine.Handle;
        return buffer is { Length: > 0 } ? NativeMethods.GamepadAxisValues(handle, pad, buffer, buffer.Length) : 0;
    }
}

public readonly record struct GamepadButtonEdge(bool Pressed, int ButtonId, int Pad);
