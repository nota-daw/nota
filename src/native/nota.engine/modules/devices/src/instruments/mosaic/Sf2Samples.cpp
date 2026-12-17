// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// readSf2Samples: the headers come from readSf2 (headers only, which validates every count),
// then each wanted sample's frame range is read with one seek. Little-endian hosts only.

#include "instruments/mosaic/Sf2Samples.h"

#include "instruments/mosaic/Sf2Reader.h"
#include "nota/core/Utf8Path.h"

#include <cstddef>
#include <fstream>

namespace nota::mosaic {

namespace {

constexpr uint16_t kRomSample = 0x8000u, kCompressed = 0x10u;

bool readAt(std::ifstream& in, int64_t at, void* out, size_t n) {
    in.clear();
    in.seekg(static_cast<std::streamoff>(at));
    in.read(static_cast<char*>(out), static_cast<std::streamsize>(n));
    return static_cast<size_t>(in.gcount()) == n;
}

std::shared_ptr<media::SampleBuffer> readOne(std::ifstream& in, const soundfont::Sf2File& f, int32_t index) {
    // The last header is the terminal "EOS" record, not a sample.
    if (index < 0 || static_cast<size_t>(index) + 1 >= f.samples.size()) return nullptr;
    const auto& h = f.samples[static_cast<size_t>(index)];
    if ((h.sampleType & (kRomSample | kCompressed)) != 0 || h.sampleRate == 0) return nullptr;
    if (h.end <= h.start || static_cast<int64_t>(h.end) > f.sampleFrames) return nullptr;
    const int64_t frames = static_cast<int64_t>(h.end - h.start);
    std::vector<int16_t> hi(static_cast<size_t>(frames));
    if (!readAt(in, f.smplOffset + static_cast<int64_t>(h.start) * 2, hi.data(), hi.size() * 2)) return nullptr;
    std::vector<uint8_t> lo;
    if (f.sm24Offset >= 0) {
        lo.resize(static_cast<size_t>(frames));
        if (!readAt(in, f.sm24Offset + static_cast<int64_t>(h.start), lo.data(), lo.size())) lo.clear();
    }
    auto b = std::make_shared<media::SampleBuffer>();
    b->channels = 1;
    b->frames = frames;
    b->sourceSampleRate = static_cast<double>(h.sampleRate);
    b->samples.resize(static_cast<size_t>(frames));
    for (size_t i = 0; i < hi.size(); ++i) {
        const int32_t v = lo.empty() ? static_cast<int32_t>(hi[i]) * 256 : static_cast<int32_t>(hi[i]) * 256 + lo[i];
        b->samples[i] = static_cast<float>(v) / 8388608.0f;
    }
    return b;
}

} // namespace

std::vector<std::shared_ptr<media::SampleBuffer>> readSf2Samples(
    const std::string& path, const std::vector<int32_t>& indices, const std::atomic<bool>* cancel) {
    std::vector<std::shared_ptr<media::SampleBuffer>> out(indices.size());
    const auto head = soundfont::readSf2(path, true);
    if (head.error != soundfont::Sf2Error::None || head.file.smplOffset < 0) return out;
    std::ifstream in(core::utf8ToPath(path), std::ios::binary);
    if (!in) return out;
    for (size_t i = 0; i < indices.size(); ++i) {
        if (cancel && cancel->load(std::memory_order_relaxed)) break;
        out[i] = readOne(in, head.file, indices[i]);
    }
    return out;
}

} // namespace nota::mosaic
