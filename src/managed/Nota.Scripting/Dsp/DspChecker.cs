// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// DspChecker — what the editor and the Assistant ask as the user types (specs/127 FR-036):
// is this DSP script inside the subset, and if not, where and why. It runs the compiler's
// front end, so a script the checker passes is one the compiler can build.

namespace Nota.Scripting.Dsp;

public static class DspChecker
{
    public static IReadOnlyList<DspDiagnostic> Check(string source, DspIntrinsics lib) =>
        DspCompiler.Compile(source, lib).Errors;

    /// <summary>The device state a script keeps (top-level let, names assigned in init).</summary>
    public static IReadOnlyList<string> StateNames(string source, DspIntrinsics lib) =>
        DspCompiler.Compile(source, lib).Program?.StateNames ?? (IReadOnlyList<string>)Array.Empty<string>();
}
