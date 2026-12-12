// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Text;
using Nota.Application;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- custom devices (specs/127 step 4) ---

    private const int AudioChain = 0;

    public string CustomIntrinsicsJson(int kind)
    {
        ThrowIfDisposed();
        int n = NativeMethods.CustomIntrinsicsJson(_handle, kind, null, 0);
        if (n <= 0) return "[]";
        var buf = new byte[n + 1];
        NativeMethods.CustomIntrinsicsJson(_handle, kind, buf, buf.Length);
        return Encoding.UTF8.GetString(buf, 0, n);
    }

    private unsafe IntPtr LoadCustom(byte[] program, out CustomProgramError? error)
    {
        var e = new NativeMethods.NotaCustomError();
        IntPtr handle = NativeMethods.CustomProgramLoad(_handle, program, program.Length, &e);
        error = null;
        if (handle == IntPtr.Zero)
        {
            int len = 0;
            while (len < 256 && e.Message[len] != 0) len++;
            error = new CustomProgramError(e.Code, e.CodeOffset, Encoding.UTF8.GetString(e.Message, len));
        }
        return handle;
    }

    public CustomProgramError? CustomCheckProgram(byte[] program)
    {
        ThrowIfDisposed();
        IntPtr handle = LoadCustom(program, out var error);
        if (handle != IntPtr.Zero) NativeMethods.CustomProgramFree(handle);
        return error;
    }

    public CustomProgramError? CustomSetProgram(int trackId, int deviceIndex, byte[] program, bool checkpoint = false, int chain = 0)
    {
        ThrowIfDisposed();
        IntPtr handle = LoadCustom(program, out var error);
        if (handle == IntPtr.Zero) return error;
        // The engine takes the program in every case.
        return NativeMethods.CustomSet(_handle, trackId, chain, deviceIndex, handle, checkpoint ? 1 : 0) == NativeMethods.NotaResult.Ok
            ? null
            : new CustomProgramError(-1, -1, "That device is not a custom device.");
    }

    public CustomFault CustomFault(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        int state = NativeMethods.CustomFault(_handle, trackId, AudioChain, deviceIndex, out double beat, out float overrun, out int offset);
        return new CustomFault((CustomFaultState)state, beat, overrun, offset);
    }

    public void CustomClearFault(int trackId, int deviceIndex)
    { ThrowIfDisposed(); NativeMethods.CustomClearFault(_handle, trackId, AudioChain, deviceIndex); }

    public void CustomSetTrusted(int trackId, int deviceIndex, bool trusted, int chain = 0)
    { ThrowIfDisposed(); NativeMethods.CustomSetTrusted(_handle, trackId, chain, deviceIndex, trusted ? 1 : 0); }

    public float CustomLoad(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return NativeMethods.CustomLoad(_handle, trackId, AudioChain, deviceIndex); }

    public int CustomTapRead(int trackId, int deviceIndex, int tap, float[] into)
    {
        ThrowIfDisposed();
        return NativeMethods.CustomTapRead(_handle, trackId, AudioChain, deviceIndex, tap, into, into.Length);
    }

    public string CustomFingerprint(int trackId, int deviceIndex, bool running = false, int chain = 0)
    {
        ThrowIfDisposed();
        var buf = new byte[32];
        return NativeMethods.CustomFingerprint(_handle, trackId, chain, deviceIndex, running ? 1 : 0, buf) != 0
            ? Convert.ToHexStringLower(buf)
            : "";
    }

    public double CustomParamDisplay(int trackId, int deviceIndex, int slot)
    {
        ThrowIfDisposed();
        return NativeMethods.CustomParamDisplay(_handle, trackId, AudioChain, deviceIndex, slot, out double v) != 0 ? v : 0;
    }

    public (int Failures, string Report) CustomSelfTest()
    {
        var buf = new byte[64 * 1024];
        int failures = NativeMethods.CustomSelfTest(buf, buf.Length);
        int len = Array.IndexOf(buf, (byte)0);
        return (failures, Encoding.UTF8.GetString(buf, 0, len < 0 ? buf.Length : len));
    }
}
