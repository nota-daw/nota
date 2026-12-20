// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Sf2Inspect — single native entry point for inspecting SF2 headers/presets and flattening a
// preset into Nota Mosaic zones + report data. Backed by Sf2Reader.cpp so there is only one
// RIFF/sfbk parser in the entire repository.

#pragma once

#include "nota/soundfont/Export.h"

#include <cstddef>
#include <cstdint>

namespace nota::soundfont {

// Writes a UTF-8 header summary (status, bank name, presets sorted by bank/program with original
// phdr indices) into `out` (at most `cap` bytes, NUL-terminated when cap > 0). Returns the full
// byte length excluding the NUL terminator (so callers can retry with a larger buffer).
NOTA_SOUNDFONT_API int32_t inspectHeader(const char* pathUtf8, char* out, int32_t cap);
NOTA_SOUNDFONT_API int32_t inspectHeaderBytes(const uint8_t* data, size_t size, char* out, int32_t cap);

// Flattens one preset of `pathUtf8` into UTF-8 TSV lines (meta, env, ignored, group, file, zone)
// or `error <kind>\t<message>`. Pass presetIndex >= 0 to pick an exact phdr slot (disambiguating
// duplicate bank:program entries); otherwise bank < 0 selects the lowest (bank, program) preset.
NOTA_SOUNDFONT_API int32_t importPreset(
    const char* pathUtf8, int32_t bank, int32_t program, int32_t presetIndex, char* out, int32_t cap);

} // namespace nota::soundfont
