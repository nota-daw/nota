// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "ara/AraArchive.h"

#include <algorithm>
#include <array>
#include <bit>
#include <cstddef>
#include <cstdint>
#include <string>
#include <utility>
#include <vector>

namespace nota::pluginhost::detail {
namespace {

constexpr std::array<uint8_t, 8> kMagic{'N', 'O', 'T', 'A', 'A', 'R', 'A', '1'};

class Writer {
  public:
    explicit Writer(std::vector<uint8_t>& out) : out_(out) {}
    void u64(uint64_t v) {
        for (int i = 0; i < 8; ++i) out_.push_back(static_cast<uint8_t>(v >> (8 * i)));
    }
    void blob(const uint8_t* data, size_t size) {
        u64(size);
        if (size > 0) out_.insert(out_.end(), data, data + size);
    }
    void text(const std::string& s) { blob(reinterpret_cast<const uint8_t*>(s.data()), s.size()); }

  private:
    std::vector<uint8_t>& out_;
};

class Reader {
  public:
    Reader(const uint8_t* data, uint64_t size) : data_(data), left_(size) {}
    bool ok() const noexcept { return ok_; }
    uint64_t left() const noexcept { return left_; }
    uint64_t u64() {
        if (left_ < 8) {
            ok_ = false;
            return 0;
        }
        uint64_t v = 0;
        for (int i = 0; i < 8; ++i) v |= static_cast<uint64_t>(data_[i]) << (8 * i);
        data_ += 8;
        left_ -= 8;
        return v;
    }
    std::vector<uint8_t> blob() {
        const uint64_t size = u64();
        if (!ok_ || size > left_) {
            ok_ = false;
            return {};
        }
        std::vector<uint8_t> out(data_, data_ + size);
        data_ += size;
        left_ -= size;
        return out;
    }
    std::string text() {
        const auto bytes = blob();
        return {bytes.begin(), bytes.end()};
    }

  private:
    const uint8_t* data_;
    uint64_t left_;
    bool ok_ = true;
};

} // namespace

std::string araVersionPersistentId(int32_t versionId, const std::string& audioId) {
    return "nota-version-" + std::to_string(versionId) + "-" + audioId;
}

bool isAraState(const uint8_t* data, int64_t size) noexcept {
    return data != nullptr && size >= static_cast<int64_t>(kMagic.size()) &&
           std::equal(kMagic.begin(), kMagic.end(), data);
}

std::vector<uint8_t> packAraState(const AraState& state) {
    std::vector<uint8_t> out(kMagic.begin(), kMagic.end());
    Writer w(out);
    w.blob(state.plugin.data(), state.plugin.size());
    w.u64(state.archives.size());
    for (const auto& a : state.archives) {
        w.text(a.formatId);
        w.u64(a.entries.size());
        for (const auto& e : a.entries) {
            w.u64(static_cast<uint64_t>(e.versionId));
            w.text(e.key);
            w.text(e.audioId);
            w.u64(static_cast<uint64_t>(e.frames));
            w.u64(std::bit_cast<uint64_t>(e.sampleRate));
            w.u64(static_cast<uint64_t>(e.channels));
        }
        w.blob(a.bytes.data(), a.bytes.size());
    }
    return out;
}

bool unpackAraState(const uint8_t* data, int64_t size, AraState& out) {
    if (!isAraState(data, size)) return false;
    Reader r(data + kMagic.size(), static_cast<uint64_t>(size) - kMagic.size());
    AraState state;
    state.plugin = r.blob();
    const uint64_t archives = r.u64();
    for (uint64_t i = 0; i < archives && r.ok(); ++i) {
        AraArchive a;
        a.formatId = r.text();
        const uint64_t entries = r.u64();
        for (uint64_t k = 0; k < entries && r.ok(); ++k) {
            AraArchive::Entry e;
            e.versionId = static_cast<int32_t>(r.u64());
            e.key = r.text();
            e.audioId = r.text();
            e.frames = static_cast<int64_t>(r.u64());
            e.sampleRate = std::bit_cast<double>(r.u64());
            e.channels = static_cast<int32_t>(r.u64());
            a.entries.push_back(std::move(e));
        }
        a.bytes = r.blob();
        state.archives.push_back(std::move(a));
    }
    if (!r.ok()) return false;
    out = std::move(state);
    return true;
}

} // namespace nota::pluginhost::detail
