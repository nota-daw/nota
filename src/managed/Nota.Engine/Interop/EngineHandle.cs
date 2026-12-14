// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

// LibraryImport holds a reference for each native call. Disposal drains those calls
// before destroying the engine on the caller's authoring thread for plugin teardown.
internal sealed class EngineHandle : SafeHandle
{
    private readonly TaskCompletionSource _callsDrained = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal EngineHandle(IntPtr value) : base(IntPtr.Zero, ownsHandle: true)
    {
        SetHandle(value);
        // Native destruction has affinity. Engine.Dispose must perform it explicitly.
        GC.SuppressFinalize(this);
    }

    public override bool IsInvalid => handle == IntPtr.Zero;

    internal void CloseAndDestroy()
    {
        IntPtr address = handle;
        Dispose();
        _callsDrained.Task.GetAwaiter().GetResult();
        NativeMethods.Destroy(address);
    }

    protected override bool ReleaseHandle() => _callsDrained.TrySetResult();
}
