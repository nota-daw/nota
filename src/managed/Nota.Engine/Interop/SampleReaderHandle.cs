// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal sealed class SampleReaderHandle : SafeHandle
{
    public SampleReaderHandle() : base(IntPtr.Zero, true) { }
    public override bool IsInvalid => handle == IntPtr.Zero;
    protected override bool ReleaseHandle()
    {
        NativeMethods.CloseSampleReader(handle);
        return true;
    }
}
