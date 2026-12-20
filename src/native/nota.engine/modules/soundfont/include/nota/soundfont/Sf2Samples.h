// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Sf2Samples — reads single samples out of a SoundFont 2 file for Nota Mosaic (specs/138).
// A Mosaic program names an SF2 sample as "file <path> sf2=<index>" (MosaicProgram.h); the
// loader hands every index it needs from one file to readSf2Samples, which parses the file's
// headers once and reads just those samples' frames (16-bit, plus the sm24 low byte when the
// file has it) into mono float buffers at the sample's own rate.
//
// Loader threads only — it does file I/O and allocates.

#pragma once

#include "nota/soundfont/Export.h"
#include "nota/media/SampleBuffer.h"

#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::soundfont {

// A sample to read: its index, and how many frames before its start (pre) and after its end
// (post) the buffer also takes (a zone's offsets may reach into the neighbouring data).
struct Sf2SampleRef {
    int32_t index = -1;
    int64_t pre = 0, post = 0;
};

// One buffer per entry of `samples`, null where that sample can't be read (no such sample,
// a ROM or compressed sample, frames outside the data, an unreadable file). `cancel`, when
// given, stops between samples.
NOTA_SOUNDFONT_API std::vector<std::shared_ptr<media::SampleBuffer>> readSf2Samples(
    const std::string& path, const std::vector<Sf2SampleRef>& samples, const std::atomic<bool>* cancel = nullptr);

} // namespace nota::soundfont
