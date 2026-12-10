// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_encoder_open_flac", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr EncoderOpenFlac(string path, int sampleRate, int bitsPerSample, int dither);

    [LibraryImport(Library, EntryPoint = "nota_encoder_open_mp3", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr EncoderOpenMp3(string path, int sampleRate, int bitrateKbps);

    [LibraryImport(Library, EntryPoint = "nota_encoder_write")]
    internal static unsafe partial EngineResult EncoderWrite(EncoderHandle encoder, float* samples, int frames);

    [LibraryImport(Library, EntryPoint = "nota_encoder_close")]
    internal static partial EngineResult EncoderClose(IntPtr encoder);

    [LibraryImport(Library, EntryPoint = "nota_encoder_discard")]
    internal static partial void EncoderDiscard(IntPtr encoder);
}
