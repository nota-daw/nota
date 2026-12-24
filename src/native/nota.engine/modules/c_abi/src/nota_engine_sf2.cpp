// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// C ABI — SoundFont 2 inspection & preset import (single native parser in Sf2Reader.cpp).

#include "nota/nota_engine.h"
#include "nota/soundfont/Sf2Inspect.h"

extern "C" {

int32_t nota_sf2_inspect(const char* path_utf8, char* out, int32_t cap) {
    return nota::soundfont::inspectHeader(path_utf8, out, cap);
}

int32_t nota_sf2_inspect_bytes(const uint8_t* data, int32_t len, char* out, int32_t cap) {
    if (len < 0) return nota::soundfont::inspectHeaderBytes(nullptr, 1, out, cap);
    return nota::soundfont::inspectHeaderBytes(data, static_cast<size_t>(len), out, cap);
}

int32_t nota_sf2_import_preset(
    const char* path_utf8, int32_t bank, int32_t program, int32_t preset_index, char* out, int32_t cap) {
    return nota::soundfont::importPreset(path_utf8, bank, program, preset_index, out, cap);
}

} // extern "C"
