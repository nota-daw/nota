// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "FusionFileSource.h"

#include <algorithm>
#include <bit>
#include <cmath>
#include <numeric>

namespace nota::devices::fusion {

namespace {
constexpr std::array<double, 5> sliceSeconds{0.025, 0.060, 0.140, 0.320, 0.800};
constexpr int32_t syncedSliceSize = static_cast<int32_t>(sliceSeconds.size());

using PeakTable = std::vector<std::vector<float>>;

// A range peak is the maximum of two overlapping power-of-two intervals. Build
// the interval tables once so long files don't need to be rescanned for each cut.
PeakTable buildPeakTable(const std::vector<float>& chunkPeaks) {
    PeakTable table{chunkPeaks};
    for (size_t span = 2; span <= chunkPeaks.size(); span *= 2) {
        const auto& half = table.back();
        std::vector<float> peaks(chunkPeaks.size() - span + 1);
        for (size_t i = 0; i < peaks.size(); ++i) peaks[i] = std::max(half[i], half[i + span / 2]);
        table.push_back(std::move(peaks));
    }
    return table;
}

float rangePeak(const PeakTable& table, size_t first, size_t end) {
    const size_t level = static_cast<size_t>(std::bit_width(end - first) - 1);
    return std::max(table[level][first], table[level][end - (size_t{1} << level)]);
}

FileSlice analyzeSlice(const PreparedFileModel& model, const PeakTable& peaks, int32_t first, int32_t length) {
    const auto from = static_cast<size_t>(std::clamp(first / model.chunkFrames, 0, model.chunkCount - 1));
    const auto to =
        static_cast<size_t>(std::min(model.chunkCount, (first + length + model.chunkFrames - 1) / model.chunkFrames));
    FileSlice slice{};
    slice.start = first;
    slice.length = length;
    const double mean = (model.prefixSq[to] - model.prefixSq[from]) / static_cast<double>(length);
    slice.feature[0] = static_cast<float>(std::sqrt(std::max(0.0, mean)));
    slice.feature[1] = rangePeak(peaks, from, to);
    slice.silent = slice.feature[1] < 0.001f;
    BrightnessFrame brightness;
    for (size_t i = 0; i < 3; ++i) {
        brightness.magnitude[i] = model.prefixMagnitude[i][to] - model.prefixMagnitude[i][from];
        brightness.moment[i] = model.prefixMoment[i][to] - model.prefixMoment[i][from];
        slice.feature[2 + i] = brightness.value(i);
    }
    return slice;
}

FileSliceTable sliceTableFor(const PreparedFileModel& model, const PeakTable& peaks, int32_t count) {
    FileSliceTable table;
    table.slices.reserve(static_cast<size_t>(count));
    std::array<float, 5> maxima{};
    maxima.fill(1e-6f);
    for (int32_t i = 0; i < count; ++i) {
        const auto first = static_cast<int32_t>(static_cast<int64_t>(i) * model.frames / count);
        const auto end = static_cast<int32_t>(static_cast<int64_t>(i + 1) * model.frames / count);
        auto& slice = table.slices.emplace_back(analyzeSlice(model, peaks, first, end - first));
        for (size_t f = 0; f < maxima.size(); ++f) maxima[f] = std::max(maxima[f], slice.feature[f]);
    }
    for (size_t f = 0; f < maxima.size(); ++f) {
        if (f < 2)
            for (auto& slice : table.slices) slice.feature[f] /= maxima[f];
        auto& order = table.sorted[f];
        order.resize(table.slices.size());
        std::iota(order.begin(), order.end(), 0);
        std::sort(order.begin(), order.end(), [&](int32_t lhs, int32_t rhs) {
            const float a = table.slices[static_cast<size_t>(lhs)].feature[f];
            const float b = table.slices[static_cast<size_t>(rhs)].feature[f];
            return a == b ? lhs < rhs : a < b;
        });
    }
    return table;
}
} // namespace

int32_t FusionFileSource::sliceCountFor(const PreparedFileModel& model, int32_t size, double bpm) noexcept {
    const double seconds = size == syncedSliceSize
                               ? 15.0 / std::clamp(bpm, 40.0, 240.0)
                               : sliceSeconds[static_cast<size_t>(std::clamp(size, 0, syncedSliceSize - 1))];
    const int32_t length = std::max(model.chunkFrames, static_cast<int32_t>(std::lround(seconds * model.sampleRate)));
    return 1 + (model.frames - 1) / length;
}

void FusionFileSource::prepareSliceTables(PreparedFileModel& model) {
    const auto peaks = buildPeakTable(model.chunkPeak);
    model.sliceTables.resize(static_cast<size_t>(sliceCountFor(model, 0, 120)) + 1);
    const auto prepare = [&](int32_t count) {
        auto& table = model.sliceTables[static_cast<size_t>(count)];
        if (table.slices.empty()) table = sliceTableFor(model, peaks, count);
    };
    for (int32_t size = 0; size < syncedSliceSize; ++size) prepare(sliceCountFor(model, size, 120));
    // The editor offers whole BPM. Also keep the exact tagged tempo. Building
    // every possible slice count would need quadratic storage for long files.
    prepare(sliceCountFor(model, syncedSliceSize, model.autoBpm));
    for (int32_t bpm = 40; bpm <= 240; ++bpm) prepare(sliceCountFor(model, syncedSliceSize, bpm));
}

} // namespace nota::devices::fusion
