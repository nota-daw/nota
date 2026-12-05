// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SongLfoClock — keeps a device's free-rate LFO on the song while the transport plays (#1187).
//
// A free LFO used to carry its phase over from whatever ran before (earlier plays, the stretches the
// engine skips a quiet track's chain), while an export re-prepared it from phase 0, so the sweep in
// the exported file sat somewhere else than the one heard while playing. A device feeds this clock
// from setTransport() and process(); when the transport starts playing, or a block doesn't start
// where the last one ended (a seek, a loop wrap, a skipped stretch), restart() reports it once and
// the device re-anchors its free LFO with cyclesAt(): the cycles the LFO would have run from the song
// start at its current rate. In between the LFO integrates as before, so rate automation stays
// smooth, and with the transport stopped it free-runs. The song position is `beat · spb` samples —
// exact at a steady tempo, the block's own tempo under a tempo map.
//
// shValue() turns a cycle index into a sample & hold value, so the same cycle holds the same value
// on every play and in every export. Allocation-free, header-only.

#pragma once

#include <cmath>
#include <cstdint>

namespace nota {

class SongLfoClock {
  public:
    // A device's setSampleRate(): forget the transport, so the next playing block re-anchors.
    void reset() {
        playing_ = false;
        restart_ = false;
    }

    // Off for a device a host drives in its own chunks and restarts itself (Twin's effects): its
    // blocks don't line up with the song's, so they would read as jumps. Then restart() never fires.
    void follow(bool on) {
        follow_ = on;
        if (!on) restart_ = false;
    }

    // From setTransport(). A start or a jump arms restart().
    void transport(double beatStart, double spb, bool playing) {
        const bool ok = std::isfinite(beatStart) && spb > 0.0;
        if (follow_ && playing && ok && (!playing_ || !(std::fabs(beatStart - next_) * spb <= kJumpSamples)))
            restart_ = true;
        playing_ = playing && ok;
        if (ok) {
            pos_ = beatStart * spb;
            next_ = beatStart;
            spb_ = spb;
        }
    }

    // From process() / render(), after the frames this transport covered were rendered.
    void advance(int32_t frames) {
        if (spb_ > 0.0) next_ += static_cast<double>(frames) / spb_;
        pos_ += static_cast<double>(frames);
    }

    // True once after a start or a jump while playing: re-anchor the free LFOs now.
    bool restart() {
        const bool r = restart_;
        restart_ = false;
        return r;
    }

    bool playing() const { return playing_; }

    // The song position (samples) where the frames rendered next start.
    double songSamples() const { return pos_; }

    // Cycles an LFO advancing `inc` per sample has run from the song start to the next frame.
    double cyclesAt(double inc) const { return inc * pos_; }

    // Splits cyclesAt() into a cycle index and the phase within it.
    static void anchor(double cycles, int64_t& cycle, double& frac) {
        const double c = std::floor(cycles);
        cycle = static_cast<int64_t>(c);
        frac = cycles - c;
    }

    // A bipolar (−1..1) sample & hold value for a cycle index; `salt` tells LFOs apart.
    static float shValue(int64_t cycle, uint64_t salt = 0) {
        uint64_t z = static_cast<uint64_t>(cycle) * 0x9E3779B97F4A7C15ULL + salt + 0x632BE59BD9B4E019ULL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ULL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBULL;
        z ^= z >> 31;
        return static_cast<float>(static_cast<double>(z >> 40) / 8388608.0 - 1.0); // 24 bits → [−1, 1)
    }

  private:
    static constexpr double kJumpSamples = 2.0; // further than this from where the last block ended
    double pos_ = 0.0, next_ = 0.0, spb_ = 0.0;
    bool playing_ = false, restart_ = false, follow_ = true;
};

} // namespace nota
