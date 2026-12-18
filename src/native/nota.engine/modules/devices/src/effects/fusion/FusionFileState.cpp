// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "FusionFileSource.h"

#include <algorithm>
#include <cmath>
#include <cctype>
#include <cstring>
#include <nota/media/AudioFile.h>
#include <nota/media/TempoDetect.h>

namespace nota::devices::fusion {

namespace {
constexpr uint32_t kStateMagic = 0x4E535546u; // "FUSN"
constexpr double kMaxDurationSec = 600.0;

float parseBpmFromPath(const std::string& path) {
    std::string base = path;
    if (const auto sl = base.find_last_of("/\\"); sl != std::string::npos) base = base.substr(sl + 1);
    for (size_t i = 0; i < base.size(); ++i) {
        if (!std::isdigit(static_cast<unsigned char>(base[i]))) continue;
        int val = 0;
        size_t j = i;
        while (j < base.size() && std::isdigit(static_cast<unsigned char>(base[j])) && val < 1000) {
            val = val * 10 + (base[j] - '0');
            ++j;
        }
        std::string tail;
        for (size_t k = j; k < std::min(base.size(), j + 4); ++k)
            tail.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(base[k]))));
        if (tail.rfind("bpm", 0) == 0 && val >= 50 && val <= 240) return static_cast<float>(val);
        i = j;
    }
    return 0.0f;
}

} // namespace

void FusionFileSource::publishPreparedUser(std::shared_ptr<const PreparedFileModel> model) {
    const int32_t pub = publishedSlot_.load();
    const int32_t pin = pinnedSlot_.load();
    int32_t chosen = 0;
    for (int32_t s = 0; s < kSlotCount; ++s) {
        if (s != pub && s != pin) {
            chosen = s;
            break;
        }
    }
    userSlots_[static_cast<size_t>(chosen)] = std::move(model);
    publishedSlot_.store(chosen);
    // Keep the published and currently pinned models alive. Retire all other
    // models on the control thread, where freeing long PCM buffers is safe.
    const int32_t currentPin = pinnedSlot_.load();
    for (int32_t s = 0; s < kSlotCount; ++s) {
        if (s != chosen && s != pin && s != currentPin) userSlots_[static_cast<size_t>(s)].reset();
    }
}

void FusionFileSource::encodeStateBlob(RawUserAudio& raw) {
    std::vector<uint8_t> b;
    auto putU32 = [&](uint32_t v) {
        for (int i = 0; i < 4; ++i) b.push_back(static_cast<uint8_t>((v >> (i * 8)) & 0xFFu));
    };
    auto putF32 = [&](float f) {
        uint32_t u = 0;
        std::memcpy(&u, &f, 4);
        putU32(u);
    };
    putU32(kStateMagic);
    putU32(1u);
    putU32(1u); // flags: bit 0 = hasPcm
    putU32(static_cast<uint32_t>(raw.name.size()));
    b.insert(b.end(), raw.name.begin(), raw.name.end());
    putU32(static_cast<uint32_t>(raw.originPath.size()));
    b.insert(b.end(), raw.originPath.begin(), raw.originPath.end());
    putF32(raw.metadataBpm);
    putF32(static_cast<float>(raw.sampleRate));
    putU32(static_cast<uint32_t>(raw.channels));
    putU32(static_cast<uint32_t>(raw.frames));
    b.reserve(b.size() + raw.samples.size() * 4);
    for (float v : raw.samples) putF32(v);
    raw.cachedStateBlob = std::move(b);
}

bool FusionFileSource::loadUserFile(const std::string& path) {
    if (path.empty()) return false;
    media::AudioStreamInfo info;
    if (media::probeAudioFile(path, info) && info.valid() &&
        static_cast<double>(info.totalFrames) / info.sampleRate > kMaxDurationSec) {
        userStatus_.store(4, std::memory_order_release);
        return false;
    }
    const auto sb = media::decodeAudioFile(path, {media::SampleLoadPolicy::MemoryOnly});
    if (!sb || sb->empty()) {
        std::string nm = path;
        if (const auto sl = nm.find_last_of("/\\"); sl != std::string::npos) nm = nm.substr(sl + 1);
        markMissing(nm, path);
        return false;
    }
    const double srcSr = sb->sourceSampleRate > 1000.0 ? sb->sourceSampleRate : 44100.0;
    const double sec = static_cast<double>(sb->frames) / srcSr;
    if (sec > kMaxDurationSec) {
        userStatus_.store(4, std::memory_order_release);
        return false;
    }

    auto raw = std::make_shared<RawUserAudio>();
    raw->originPath = path;
    std::string nm = path;
    if (const auto sl = nm.find_last_of("/\\"); sl != std::string::npos) nm = nm.substr(sl + 1);
    if (const auto dot = nm.find_last_of('.'); dot != std::string::npos && dot > 0) nm = nm.substr(0, dot);
    raw->name = nm;
    raw->sampleRate = srcSr;
    raw->channels = sb->channels >= 2 ? 2 : 1;
    raw->frames = static_cast<int32_t>(sb->frames);
    const float tagged = info.codecId == "wav" ? media::waveLoopTempo(path) : 0.0f;
    raw->metadataBpm = tagged >= 40 && tagged <= 240 ? tagged : parseBpmFromPath(path);
    raw->samples.resize(static_cast<size_t>(raw->frames * raw->channels));
    for (int32_t i = 0; i < raw->frames; ++i) {
        for (int32_t c = 0; c < raw->channels; ++c) {
            raw->samples[static_cast<size_t>(i * raw->channels + c)] = sb->at(i, c);
        }
    }
    encodeStateBlob(*raw);

    auto model = buildPreparedModel(*raw, sr_, nextModelId_.fetch_add(1, std::memory_order_relaxed));
    {
        std::lock_guard<std::mutex> lk(userMu_);
        rawUser_ = std::move(raw);
        missingName_.clear();
        missingPath_.clear();
        publishPreparedUser(std::move(model));
        userStatus_.store(2, std::memory_order_release);
    }
    return true;
}

void FusionFileSource::clearUserFile() {
    std::lock_guard<std::mutex> lk(userMu_);
    rawUser_.reset();
    missingName_.clear();
    missingPath_.clear();
    publishedSlot_.store(-1);
    userStatus_.store(0, std::memory_order_release);
}

void FusionFileSource::markMissing(const std::string& name, const std::string& path) {
    std::lock_guard<std::mutex> lk(userMu_);
    rawUser_.reset();
    missingName_ = name.empty() ? "Audio file" : name;
    missingPath_ = path;
    publishedSlot_.store(-1);
    userStatus_.store(3, std::memory_order_release);
}

std::vector<uint8_t> FusionFileSource::serializeState() const {
    std::lock_guard<std::mutex> lk(userMu_);
    if (rawUser_ && !rawUser_->cachedStateBlob.empty()) return rawUser_->cachedStateBlob;
    if (userStatus_.load(std::memory_order_acquire) == 3) {
        std::vector<uint8_t> b;
        auto putU32 = [&](uint32_t v) {
            for (int i = 0; i < 4; ++i) b.push_back(static_cast<uint8_t>((v >> (i * 8)) & 0xFFu));
        };
        putU32(kStateMagic);
        putU32(1u);
        putU32(2u); // bit 1 = missing
        putU32(static_cast<uint32_t>(missingName_.size()));
        b.insert(b.end(), missingName_.begin(), missingName_.end());
        putU32(static_cast<uint32_t>(missingPath_.size()));
        b.insert(b.end(), missingPath_.begin(), missingPath_.end());
        putU32(0u);
        return b;
    }
    return {};
}

void FusionFileSource::deserializeState(const uint8_t* data, int32_t size) {
    if (!data || size < 12) {
        clearUserFile();
        return;
    }
    size_t off = 0;
    const size_t n = static_cast<size_t>(size);
    auto getU32 = [&](uint32_t& v) -> bool {
        if (off + 4 > n) return false;
        v = 0;
        for (int i = 0; i < 4; ++i) v |= static_cast<uint32_t>(data[off++]) << (i * 8);
        return true;
    };
    auto getF32 = [&](float& f) -> bool {
        uint32_t u = 0;
        if (!getU32(u)) return false;
        std::memcpy(&f, &u, 4);
        return true;
    };

    uint32_t magic = 0, ver = 0, flags = 0, nameLen = 0, pathLen = 0;
    if (!getU32(magic) || magic != kStateMagic || !getU32(ver) || ver != 1u || !getU32(flags)) return;
    if (!getU32(nameLen) || off + nameLen > n) return;
    const std::string name(reinterpret_cast<const char*>(data + off), nameLen);
    off += nameLen;
    if (!getU32(pathLen) || off + pathLen > n) return;
    const std::string path(reinterpret_cast<const char*>(data + off), pathLen);
    off += pathLen;
    float metaBpm = 0.0f;
    if (!getF32(metaBpm)) return;

    if ((flags & 2u) != 0u) {
        if (!path.empty() && loadUserFile(path)) return;
        markMissing(name, path);
        return;
    }
    if ((flags & 1u) == 0u) {
        if (!path.empty()) loadUserFile(path);
        else
            clearUserFile();
        return;
    }

    float sr = 44100.0f;
    uint32_t ch = 0, frames = 0;
    if (!getF32(sr) || !getU32(ch) || !getU32(frames)) return;
    if (ch < 1 || ch > 2 || !std::isfinite(sr) || sr <= 1000.0f || frames == 0 ||
        static_cast<double>(frames) / static_cast<double>(sr) > kMaxDurationSec + 1.0 ||
        off + static_cast<size_t>(frames) * ch * 4 > n)
        return;

    auto raw = std::make_shared<RawUserAudio>();
    raw->name = name;
    raw->originPath = path;
    raw->metadataBpm = std::isfinite(metaBpm) ? metaBpm : 0.0f;
    raw->sampleRate = sr;
    raw->channels = static_cast<int32_t>(ch);
    raw->frames = static_cast<int32_t>(frames);
    raw->samples.resize(static_cast<size_t>(frames) * ch);
    for (float& v : raw->samples) {
        getF32(v);
        v = std::isfinite(v) ? v : 0.0f;
    }
    raw->cachedStateBlob.assign(data, data + n);

    auto model = buildPreparedModel(*raw, sr_, nextModelId_.fetch_add(1, std::memory_order_relaxed));
    {
        std::lock_guard<std::mutex> lk(userMu_);
        rawUser_ = std::move(raw);
        missingName_.clear();
        missingPath_.clear();
        publishPreparedUser(std::move(model));
        userStatus_.store(2, std::memory_order_release);
    }
}

void FusionFileSource::copyUserStateFrom(const FusionFileSource& other) {
    std::shared_ptr<const PreparedFileModel> model;
    std::shared_ptr<RawUserAudio> raw;
    {
        std::lock_guard<std::mutex> lock(other.userMu_);
        const int32_t slot = other.publishedSlot_.load();
        if (slot >= 0) model = other.userSlots_[static_cast<size_t>(slot)];
        raw = other.rawUser_;
        missingName_ = other.missingName_;
        missingPath_ = other.missingPath_;
        userStatus_.store(other.userStatus_.load(std::memory_order_acquire), std::memory_order_release);
    }
    rawUser_ = std::move(raw);
    if (!rawUser_) return;
    if (!model || model->sampleRate != sr_) {
        model = buildPreparedModel(*rawUser_, sr_, nextModelId_.fetch_add(1, std::memory_order_relaxed));
    } else {
        nextModelId_.store(model->id + 1, std::memory_order_relaxed);
    }
    publishPreparedUser(std::move(model));
}

} // namespace nota::devices::fusion
