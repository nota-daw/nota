// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>A native engine operation failed.</summary>
public sealed class EngineException : Exception
{
    internal EngineException(string operation, EngineResult result) : base($"{operation} failed ({result}).")
    {
        Operation = operation;
        Result = result;
    }

    public string Operation { get; }
    public string ErrorName => Result.ToString();
    public int ErrorCode => (int)Result;
    internal EngineResult Result { get; }

    internal static void Check(EngineResult result, string operation)
    {
        if (result != EngineResult.Ok)
            throw new EngineException(operation, result);
    }
}
