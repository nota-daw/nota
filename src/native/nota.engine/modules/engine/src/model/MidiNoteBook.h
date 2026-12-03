// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
#pragma once
#include <array>
#include <cstdint>

namespace nota::detail {
// Bounded polyphonic capture ledger. Every onset has its own identity, start
// and velocity; note-offs pair oldest-first, without allocation on the RT path.
class MidiNoteBook {
  public:
    static constexpr int capacity = 1024;
    struct Origin {
        uint64_t track;
        uint64_t epoch;
        bool operator==(const Origin&) const = default;
    };
    struct Note {
        int pitch;
        double start;
        float velocity;
        uint64_t token;
        Origin origin;
    };
    int size() const { return size_; }
    void clear() { size_ = 0; }
    Note& at(int i) { return notes_[i]; }
    const Note& at(int i) const { return notes_[i]; }
    uint64_t add(int pitch, double start, float velocity, uint64_t token = 0, Origin origin = {}) {
        if (size_ == capacity) return 0;
        if (!token) token = ++serial_;
        notes_[size_++] = {pitch, start, velocity, token, origin};
        return token;
    }
    const Note* latest(int pitch, Origin origin) const {
        const Note* best = nullptr;
        for (int i = 0; i < size_; ++i)
            if (notes_[i].pitch == pitch && notes_[i].origin == origin && (!best || notes_[i].token > best->token))
                best = &notes_[i];
        return best;
    }
    bool contains(uint64_t token) const {
        for (int i = 0; i < size_; ++i)
            if (notes_[i].token == token) return true;
        return false;
    }
    bool remove(uint64_t token, Note& result) {
        for (int i = 0; i < size_; ++i)
            if (notes_[i].token == token) {
                result = notes_[i];
                notes_[i] = notes_[--size_];
                return true;
            }
        return false;
    }
    bool release(int pitch, Note& result) {
        int best = -1;
        for (int i = 0; i < size_; ++i)
            if (notes_[i].pitch == pitch && (best < 0 || notes_[i].token < notes_[best].token)) best = i;
        return best >= 0 && remove(notes_[best].token, result);
    }

  private:
    std::array<Note, capacity> notes_;
    int size_ = 0;
    uint64_t serial_ = 0;
};
} // namespace nota::detail
