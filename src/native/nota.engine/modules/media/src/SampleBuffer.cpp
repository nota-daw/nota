// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstddef>

namespace nota::media {

int64_t SampleBuffer::nextId() {
    static std::atomic<int64_t> counter{1};
    return counter.fetch_add(1, std::memory_order_relaxed);
}

namespace {

float pickChannel(float l, float r, PeakChannel ch) noexcept {
    switch (ch) {
    case PeakChannel::Left: return l;
    case PeakChannel::Right: return r;
    default: return 0.5f * (l + r);
    }
}

} // namespace

void SampleBuffer::computeBlockPeakAndMeanSq(const float* interleaved, int32_t channels, int64_t frameCount,
    float& outMin, float& outMax, float& outMeanSq) noexcept {
    computeBlockChannelLevels(interleaved, channels, frameCount, outMin, outMax, outMeanSq, nullptr, nullptr, nullptr,
        nullptr, nullptr, nullptr);
}

void SampleBuffer::computeBlockChannelLevels(const float* interleaved, int32_t channels, int64_t frameCount,
    float& outMin, float& outMax, float& outMeanSq, float* outMinL, float* outMaxL, float* outMeanSqL, float* outMinR,
    float* outMaxR, float* outMeanSqR) noexcept {
    if (!interleaved || channels <= 0 || frameCount <= 0) {
        outMin = 0.0f;
        outMax = 0.0f;
        outMeanSq = 0.0f;
        if (outMinL) *outMinL = 0.0f;
        if (outMaxL) *outMaxL = 0.0f;
        if (outMeanSqL) *outMeanSqL = 0.0f;
        if (outMinR) *outMinR = 0.0f;
        if (outMaxR) *outMaxR = 0.0f;
        if (outMeanSqR) *outMeanSqR = 0.0f;
        return;
    }
    float mn = 1.0f, mx = -1.0f;
    float mnL = 1.0f, mxL = -1.0f;
    float mnR = 1.0f, mxR = -1.0f;
    double sq = 0.0, sqL = 0.0, sqR = 0.0;
    const bool wantL = outMinL || outMaxL || outMeanSqL;
    const bool wantR = outMinR || outMaxR || outMeanSqR;
    for (int64_t f = 0; f < frameCount; ++f) {
        const float* p = interleaved + static_cast<size_t>(f) * static_cast<size_t>(channels);
        const float l = p[0];
        const float r = channels >= 2 ? p[1] : l;
        const float mid = 0.5f * (l + r);
        mn = std::min(mn, mid);
        mx = std::max(mx, mid);
        const double dmid = 0.5 * (static_cast<double>(l) + static_cast<double>(r));
        sq += dmid * dmid;
        if (wantL) {
            mnL = std::min(mnL, l);
            mxL = std::max(mxL, l);
            const double dl = static_cast<double>(l);
            sqL += dl * dl;
        }
        if (wantR) {
            mnR = std::min(mnR, r);
            mxR = std::max(mxR, r);
            const double dr = static_cast<double>(r);
            sqR += dr * dr;
        }
    }
    const double inv = 1.0 / static_cast<double>(frameCount);
    outMin = mn;
    outMax = mx;
    outMeanSq = static_cast<float>(sq * inv);
    if (outMinL) *outMinL = mnL;
    if (outMaxL) *outMaxL = mxL;
    if (outMeanSqL) *outMeanSqL = static_cast<float>(sqL * inv);
    if (outMinR) *outMinR = mnR;
    if (outMaxR) *outMaxR = mxR;
    if (outMeanSqR) *outMeanSqR = static_cast<float>(sqR * inv);
}

const std::vector<float>& SampleBuffer::peakTableFor(PeakChannel ch) const noexcept {
    if (ch == PeakChannel::Left && hasStereoPeakTables()) return peakTableL;
    if (ch == PeakChannel::Right && hasStereoPeakTables()) return peakTableR;
    return peakTable;
}

const std::vector<float>& SampleBuffer::rmsTableFor(PeakChannel ch) const noexcept {
    if (ch == PeakChannel::Left && hasStereoRmsTables()) return rmsTableL;
    if (ch == PeakChannel::Right && hasStereoRmsTables()) return rmsTableR;
    return rmsTable;
}

int64_t SampleBuffer::readAllInterleaved(float* out, int64_t capFloats) const {
    if (!samples.empty()) {
        const int64_t total = static_cast<int64_t>(samples.size());
        if (out && capFloats > 0) std::copy_n(samples.data(), std::min(total, capFloats), out);
        return total;
    }
    return source ? source->readAllInterleaved(out, capFloats) : 0;
}

int64_t SampleBuffer::readMono(int64_t first, int64_t count, float* out) const {
    if (!out || first < 0 || first >= frames || channels <= 0) return 0;
    const int64_t n = std::min(count, frames - first);
    if (samples.empty()) return source ? source->readMono(first, n, out) : 0;
    const float* p = samples.data() + first * channels;
    for (int64_t i = 0; i < n; ++i, p += channels) {
        float acc = 0.0f;
        for (int32_t ch = 0; ch < channels; ++ch) acc += p[ch];
        out[i] = acc / static_cast<float>(channels);
    }
    return n;
}

void SampleBuffer::buildPeakTable() {
    updatePeakTable(0, frames);
}

void SampleBuffer::updatePeakTable(int64_t f0, int64_t f1) {
    const int64_t nBlocks = peakBlocks();
    const bool stereo = channels >= 2;
    if (!hasPeakTable() || !hasRmsTable() || (stereo && (!hasStereoPeakTables() || !hasStereoRmsTables()))) {
        peakTable.assign(static_cast<size_t>(nBlocks * 2), 0.0f);
        rmsTable.assign(static_cast<size_t>(nBlocks), 0.0f);
        if (stereo) {
            peakTableL.assign(static_cast<size_t>(nBlocks * 2), 0.0f);
            peakTableR.assign(static_cast<size_t>(nBlocks * 2), 0.0f);
            rmsTableL.assign(static_cast<size_t>(nBlocks), 0.0f);
            rmsTableR.assign(static_cast<size_t>(nBlocks), 0.0f);
        } else {
            peakTableL.clear();
            peakTableR.clear();
            rmsTableL.clear();
            rmsTableR.clear();
        }
        fillSentinel(0, nBlocks);
    }
    f0 = std::max<int64_t>(0, f0);
    f1 = std::min(f1, frames);
    if (f1 <= f0) return;
    const bool inMemory = !samples.empty() && channels > 0 &&
                          static_cast<int64_t>(samples.size()) >= frames * static_cast<int64_t>(channels);
    for (int64_t b = f0 / kPeakBlock; b <= (f1 - 1) / kPeakBlock; ++b) {
        const int64_t s0 = b * kPeakBlock;
        const int64_t s1 = std::min(frames, (b + 1) * kPeakBlock);
        const size_t idx = static_cast<size_t>(b);
        if (inMemory) {
            computeBlockChannelLevels(samples.data() + static_cast<size_t>(s0) * static_cast<size_t>(channels),
                channels, s1 - s0, peakTable[idx * 2], peakTable[idx * 2 + 1], rmsTable[idx],
                stereo ? &peakTableL[idx * 2] : nullptr, stereo ? &peakTableL[idx * 2 + 1] : nullptr,
                stereo ? &rmsTableL[idx] : nullptr, stereo ? &peakTableR[idx * 2] : nullptr,
                stereo ? &peakTableR[idx * 2 + 1] : nullptr, stereo ? &rmsTableR[idx] : nullptr);
            continue;
        }
        const double inv = 1.0 / static_cast<double>(s1 - s0);
        float mn = 0.0f, mx = 0.0f;
        scanRange(s0, s1, mn, mx, PeakChannel::Mix);
        peakTable[idx * 2] = mn;
        peakTable[idx * 2 + 1] = mx;
        rmsTable[idx] = static_cast<float>(scanSquares(s0, s1, PeakChannel::Mix) * inv);
        if (stereo) {
            scanRange(s0, s1, mn, mx, PeakChannel::Left);
            peakTableL[idx * 2] = mn;
            peakTableL[idx * 2 + 1] = mx;
            rmsTableL[idx] = static_cast<float>(scanSquares(s0, s1, PeakChannel::Left) * inv);
            scanRange(s0, s1, mn, mx, PeakChannel::Right);
            peakTableR[idx * 2] = mn;
            peakTableR[idx * 2 + 1] = mx;
            rmsTableR[idx] = static_cast<float>(scanSquares(s0, s1, PeakChannel::Right) * inv);
        }
    }
}

void SampleBuffer::fillSentinel(int64_t b0, int64_t b1) {
    const bool stereoPk = hasStereoPeakTables();
    const bool stereoRms = hasStereoRmsTables();
    for (int64_t b = b0; b < b1; ++b) {
        const size_t idx = static_cast<size_t>(b);
        peakTable[idx * 2] = 1.0f;
        peakTable[idx * 2 + 1] = -1.0f;
        if (hasRmsTable()) rmsTable[idx] = 0.0f;
        if (stereoPk) {
            peakTableL[idx * 2] = 1.0f;
            peakTableL[idx * 2 + 1] = -1.0f;
            peakTableR[idx * 2] = 1.0f;
            peakTableR[idx * 2 + 1] = -1.0f;
        }
        if (stereoRms) {
            rmsTableL[idx] = 0.0f;
            rmsTableR[idx] = 0.0f;
        }
    }
}

void SampleBuffer::peakRange(int64_t f0, int64_t f1, float& mn, float& mx, PeakChannel ch) const {
    ch = resolveChannel(ch);
    f0 = std::max<int64_t>(0, f0);
    f1 = std::min(f1, frames);
    mn = 1.0f;
    mx = -1.0f;
    if (f1 <= f0) {
        mn = mx = 0.0f;
        return;
    }
    const bool haveTable = ch == PeakChannel::Mix ? hasPeakTable() : hasStereoPeakTables();
    if (f1 - f0 < 4 * kPeakBlock || !haveTable) {
        scanRange(f0, f1, mn, mx, ch);
        return;
    }
    const auto& pt = peakTableFor(ch);
    const int64_t b0 = (f0 + kPeakBlock - 1) / kPeakBlock;
    const int64_t b1 = f1 / kPeakBlock;
    float a = 0.0f;
    float z = 0.0f;
    scanRange(f0, b0 * kPeakBlock, a, z, ch);
    mn = std::min(mn, a);
    mx = std::max(mx, z);
    for (int64_t b = b0; b < b1; ++b) {
        mn = std::min(mn, pt[static_cast<size_t>(b) * 2]);
        mx = std::max(mx, pt[static_cast<size_t>(b) * 2 + 1]);
    }
    scanRange(b1 * kPeakBlock, f1, a, z, ch);
    mn = std::min(mn, a);
    mx = std::max(mx, z);
    if (mn > mx) mn = mx = 0.0f;
}

float SampleBuffer::rmsRange(int64_t f0, int64_t f1, PeakChannel ch) const {
    ch = resolveChannel(ch);
    f0 = std::max<int64_t>(0, f0);
    f1 = std::min(f1, frames);
    if (f1 <= f0) return 0.0f;
    const bool haveTable = ch == PeakChannel::Mix ? hasRmsTable() : hasStereoRmsTables();
    double sum = 0.0;
    if (f1 - f0 < 4 * kPeakBlock || !haveTable) {
        sum = scanSquares(f0, f1, ch);
    } else {
        const auto& rt = rmsTableFor(ch);
        const int64_t b0 = (f0 + kPeakBlock - 1) / kPeakBlock;
        const int64_t b1 = f1 / kPeakBlock;
        sum = scanSquares(f0, b0 * kPeakBlock, ch) + scanSquares(b1 * kPeakBlock, f1, ch);
        for (int64_t b = b0; b < b1; ++b) sum += static_cast<double>(rt[static_cast<size_t>(b)]) * kPeakBlock;
    }
    return static_cast<float>(std::sqrt(sum / static_cast<double>(f1 - f0)));
}

void SampleBuffer::displayLevels(int64_t f0, int64_t f1, float& mn, float& mx, float* rms, PeakChannel ch) const {
    ch = resolveChannel(ch);
    if (!isStreaming()) {
        peakRange(f0, f1, mn, mx, ch);
        if (rms) *rms = rmsRange(f0, f1, ch);
        return;
    }

    f0 = std::max<int64_t>(0, f0);
    f1 = std::min(frames, f1);
    mn = mx = 0.0f;
    if (rms) *rms = 0.0f;
    if (ch != PeakChannel::Mix && !hasStereoPeakTables()) ch = PeakChannel::Mix;
    if (f1 <= f0 || !hasPeakTable()) return;

    const auto& pt = peakTableFor(ch);
    const auto& rt = rmsTableFor(ch);
    mn = 1.0f;
    mx = -1.0f;
    double sum = 0.0;
    const bool includeRms = rms && (ch == PeakChannel::Mix ? hasRmsTable() : hasStereoRmsTables());
    for (int64_t block = f0 / kPeakBlock; block <= (f1 - 1) / kPeakBlock; ++block) {
        const auto index = static_cast<size_t>(block);
        mn = std::min(mn, pt[index * 2]);
        mx = std::max(mx, pt[index * 2 + 1]);
        if (includeRms) {
            const int64_t begin = std::max(f0, block * kPeakBlock);
            const int64_t end = std::min(f1, (block + 1) * kPeakBlock);
            sum += static_cast<double>(rt[index]) * static_cast<double>(end - begin);
        }
    }
    if (mn > mx) mn = mx = 0.0f;
    if (includeRms) *rms = static_cast<float>(std::sqrt(sum / static_cast<double>(f1 - f0)));
}

double SampleBuffer::scanSquares(int64_t f0, int64_t f1, PeakChannel ch) const {
    double sum = 0.0;
    int32_t hint = -1;
    for (int64_t f = f0; f < f1; ++f) {
        float l = 0.0f;
        float r = 0.0f;
        readStereoFast(f, hint, true, l, r);
        const double v = static_cast<double>(pickChannel(l, r, ch));
        sum += v * v;
    }
    return sum;
}

void SampleBuffer::scanRange(int64_t f0, int64_t f1, float& mn, float& mx, PeakChannel ch) const {
    mn = 1.0f;
    mx = -1.0f;
    int32_t hint = -1;
    for (int64_t f = f0; f < f1; ++f) {
        float l = 0.0f;
        float r = 0.0f;
        readStereoFast(f, hint, true, l, r);
        const float v = pickChannel(l, r, ch);
        mn = std::min(mn, v);
        mx = std::max(mx, v);
    }
}

} // namespace nota::media
