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

#include "nota/media/SampleBuffer.h"

#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::mosaic {

// One buffer per entry of `indices`, null where that sample can't be read (no such sample,
// a ROM or compressed sample, frames outside the data, an unreadable file). `cancel`, when
// given, stops between samples.
std::vector<std::shared_ptr<media::SampleBuffer>> readSf2Samples(
    const std::string& path, const std::vector<int32_t>& indices, const std::atomic<bool>* cancel = nullptr);

} // namespace nota::mosaic
