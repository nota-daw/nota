// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Random implementation.

#include "MidiRandom.h"
#include <nota/math/Constants.h>
#include <memory>
#include <cstring>
#include <cstdint>
#include <cmath>
#include <atomic>
#include <algorithm>
#include "common/DeviceMath.h"

namespace nota {

MidiRandom::MidiRandom() {
    p_[PChance].store(0.5f);
    p_[PNoteRange].store(7.0f);
    p_[PVelAmt].store(0.0f);
    p_[PTimeAmt].store(0.0f);
    p_[PSkip].store(0.0f);
    p_[POctAmt].store(0.0f);
    p_[PDist].store(0.0f);
    p_[PRate].store(0.0f);
    p_[PStayInScale].store(0.0f);
    p_[PLocked].store(0.0f);
    p_[PSeed].store(1.0f);
    p_[PView].store(0.0f);
    p_[PLockBar].store(0.0f);
}

const char* MidiRandom::paramName(int32_t i) const {
    switch (i) {
    case PChance: return "Chance";
    case PNoteRange: return "Note Range";
    case PVelAmt: return "Vel Amt";
    case PTimeAmt: return "Time Amt";
    case PSkip: return "Skip";
    case POctAmt: return "Oct Amt";
    case PDist: return "Dist";
    case PRate: return "Rate";
    case PStayInScale: return "Stay In Scale";
    case PLocked: return "Locked";
    case PSeed: return "Seed";
    case PView: return "View";
    case PLockBar: return "Lock Bar";
    default: return "";
    }
}

float MidiRandom::paramMax(int32_t i) const {
    switch (i) {
    case PNoteRange: return 12.0f;
    case PDist: return 2.0f;
    case PSeed: return 999.0f;
    case PLockBar: return 9999.0f;
    default: return 1.0f;
    }
}

void MidiRandom::reset() {
    std::memset(offset_, 0, sizeof(offset_));
    std::memset(skipped_, 0, sizeof(skipped_));
    std::memset(delay_, 0, sizeof(delay_));
    nQueue_ = 0;
    lastRollKey_ = UINT64_MAX;
    intBeat_ = 0.0;
    pass_.fetch_add(1, std::memory_order_relaxed);
}

int32_t MidiRandom::midiScope(float* out, int32_t maxN) const {
    const auto before = revision_.load(std::memory_order_acquire);
    const float v[10] = {static_cast<float>(bar_.load(std::memory_order_relaxed)),
        static_cast<float>(notesIn_.load(std::memory_order_relaxed)),
        static_cast<float>(changed_.load(std::memory_order_relaxed)),
        static_cast<float>(skippedN_.load(std::memory_order_relaxed)),
        static_cast<float>(lastIn_.load(std::memory_order_relaxed)),
        static_cast<float>(lastOut_.load(std::memory_order_relaxed)), lastInVel_.load(std::memory_order_relaxed),
        lastOutVel_.load(std::memory_order_relaxed), lastDelayMs_.load(std::memory_order_relaxed),
        static_cast<float>(queued_.load(std::memory_order_relaxed))};
    const int n = std::min<int32_t>(maxN, 10);
    for (int i = 0; i < n; ++i) out[i] = v[i];
    if (maxN < 13 || (before & 1u)) return n;
    const int count = count_.load(std::memory_order_relaxed);
    out[10] = static_cast<float>(count);
    out[11] = static_cast<float>(changes_.load(std::memory_order_relaxed));
    out[12] = static_cast<float>(drops_.load(std::memory_order_relaxed));
    const int rows = std::min({count, kRows, (maxN - 13) / kFields});
    for (int i = 0; i < rows; ++i)
        for (int j = 0; j < kFields; ++j) out[13 + i * kFields + j] = history_[i][j].load(std::memory_order_relaxed);
    // Discard a torn snapshot. The editor keeps its previous frame until the next refresh.
    std::atomic_thread_fence(std::memory_order_acquire);
    return revision_.load(std::memory_order_relaxed) == before ? 13 + rows * kFields : n;
}

std::shared_ptr<MidiDevice> MidiRandom::clone() const {
    auto c = std::make_shared<MidiRandom>();
    for (int i = 0; i < kNumParams; ++i) c->p_[i].store(p_[i].load(std::memory_order_relaxed));
    c->sr_ = sr_;
    c->setBypassed(bypassed());
    return c;
}

float MidiRandom::draw(int dist, uint32_t& s, float& walk) {
    if (dist == 1) return u01(s) * 2.0f - 1.0f;
    if (dist == 2) {
        walk += (u01(s) * 2.0f - 1.0f) * 0.45f;
        if (walk > 1.0f) walk = 2.0f - walk;
        if (walk < -1.0f) walk = -2.0f - walk;
        return walk;
    }
    const float a = std::max(u01(s), 1e-9f), b = u01(s);
    const float g = std::sqrt(-2.0f * std::log(a)) * std::cos(nota::math::tau<float> * b);
    return std::clamp(g / 2.6f, -1.0f, 1.0f);
}

void MidiRandom::process(const MidiEv* in, int nIn, MidiEv* out, int& nOut, int maxOut, int32_t frames,
    double beatStart, double spb, bool playing) {
    nOut = 0;
    const double b0 = playing ? beatStart : intBeat_;
    const int64_t blockStart = clock_;
    const bool by = bypassed();
    const float chance = std::clamp(p_[PChance].load(std::memory_order_relaxed), 0.0f, 1.0f);
    const int nr = std::clamp(static_cast<int>(std::lround(p_[PNoteRange].load(std::memory_order_relaxed))), 0, 12);
    const float velAmt = std::clamp(p_[PVelAmt].load(std::memory_order_relaxed), 0.0f, 1.0f);
    const float timeAmt = std::clamp(p_[PTimeAmt].load(std::memory_order_relaxed), 0.0f, 1.0f);
    const float skipAmt = std::clamp(p_[PSkip].load(std::memory_order_relaxed), 0.0f, 1.0f);
    const float octAmt = std::clamp(p_[POctAmt].load(std::memory_order_relaxed), 0.0f, 1.0f);
    const int dist = std::clamp(static_cast<int>(std::lround(p_[PDist].load(std::memory_order_relaxed))), 0, 2);
    const bool perBar = p_[PRate].load(std::memory_order_relaxed) >= 0.5f;
    const bool stay = p_[PStayInScale].load(std::memory_order_relaxed) >= 0.5f;
    const bool locked = p_[PLocked].load(std::memory_order_relaxed) >= 0.5f;
    const uint32_t seed = static_cast<uint32_t>(std::lround(std::max(0.0f, p_[PSeed].load(std::memory_order_relaxed))));
    const uint32_t lockBar =
        static_cast<uint32_t>(std::lround(std::max(0.0f, p_[PLockBar].load(std::memory_order_relaxed))));
    const uint32_t pass = locked ? 0u : pass_.load(std::memory_order_relaxed);

    for (int i = 0; i < nIn; ++i) {
        const MidiEv& e = in[i];
        if (e.pitch < 0 || e.pitch > 127) {
            push(out, nOut, maxOut, e);
            continue;
        }
        if (!e.on) {
            const int p = e.pitch;
            if (skipped_[p]) {
                skipped_[p] = 0;
                continue;
            } // the off of a skipped note
            MidiEv off{e.off, false, std::clamp(p + offset_[p], 0, 127), e.vel, 0.0f, e.route};
            if (delay_[p] > 0) enqueue(blockStart + e.off + delay_[p], off);
            else
                push(out, nOut, maxOut, off);
            offset_[p] = 0;
            delay_[p] = 0;
            continue;
        }
        if (by) {
            offset_[e.pitch] = 0;
            delay_[e.pitch] = 0;
            skipped_[e.pitch] = 0;
            push(out, nOut, maxOut, e);
            continue;
        }

        const double noteBeat = std::max(0.0, b0 + static_cast<double>(e.off) / spb);
        const int64_t bar = static_cast<int64_t>(std::floor(noteBeat / kBarBeats + 1e-9));
        const uint32_t barKey = locked ? lockBar : static_cast<uint32_t>(bar);
        const uint32_t roll = rollKey(seed, barKey) ^ (pass * 0x85ebca6bu);
        const uint64_t rk = (static_cast<uint64_t>(barKey) << 32) ^ static_cast<uint64_t>(static_cast<uint32_t>(bar)) ^
                            (static_cast<uint64_t>(pass) << 20);
        const bool newBar = rk != lastRollKey_ || noteBeat < previousBeat_;
        previousBeat_ = noteBeat;
        if (newBar || seed != previousSeed_ || dist != previousDist_) {
            previousSeed_ = seed;
            previousDist_ = dist;
            lastRollKey_ = rk;
            walk_[0] = walk_[1] = walk_[2] = walk_[3] = 0.0f;
            uint32_t bs = hash(roll, 0xB0B5EEDu);
            float w[4] = {0, 0, 0, 0};
            for (int d = 0; d < 4; ++d) barD_[d] = draw(dist, bs, w[d]);
        }
        const int tick = static_cast<int>(std::lround((noteBeat - static_cast<double>(bar) * kBarBeats) * 480.0));
        const uint32_t nk = noteKey(roll, tick, e.pitch);
        uint32_t hs = hash(nk, 0xA5A5A5A5u);
        const bool hit = u01(hs) < chance;
        const bool skip = u01(hs) < skipAmt;
        float D[4] = {0, 0, 0, 0};
        if (perBar) {
            for (int d = 0; d < 4; ++d) D[d] = barD_[d];
        } else {
            uint32_t ds = hash(nk, 0x3c6ef35fu);
            for (int d = 0; d < 4; ++d) D[d] = draw(dist, ds, walk_[d]);
        }

        int outPitch = e.pitch;
        float outVel = e.vel;
        int32_t delay = 0;
        if (hit) {
            outPitch = e.pitch + static_cast<int>(std::lround(D[0] * static_cast<float>(nr))) +
                       12 * static_cast<int>(std::lround(D[3] * octAmt * 2.0f));
            if (stay) outPitch = snapToCMajor(outPitch);
            outPitch = std::clamp(outPitch, 0, 127);
            outVel = std::clamp(e.vel + D[1] * velAmt * 64.0f / 127.0f, 1.0f / 127.0f, 1.0f);
            delay = static_cast<int32_t>(std::lround(std::fabs(D[2]) * timeAmt * kMaxDelayMs * 0.001 * sr_));
        }
        const bool changed = !skip && (outPitch != e.pitch || std::fabs(outVel - e.vel) > 0.5f / 127.0f || delay > 0);
        revision_.fetch_add(1, std::memory_order_acq_rel);
        if (newBar) {
            count_.store(0, std::memory_order_relaxed);
            changes_.store(0, std::memory_order_relaxed);
            drops_.store(0, std::memory_order_relaxed);
        }
        const int row = count_.fetch_add(1, std::memory_order_relaxed);
        if (changed) changes_.fetch_add(1, std::memory_order_relaxed);
        if (skip) drops_.fetch_add(1, std::memory_order_relaxed);
        if (row < kRows) {
            const float fields[kFields] = {static_cast<float>(noteBeat - static_cast<double>(bar) * kBarBeats), e.dur,
                static_cast<float>(e.pitch), static_cast<float>(skip ? -1 : outPitch), e.vel, outVel,
                static_cast<float>(delay / spb), hit ? 1.f : 0.f};
            for (int j = 0; j < kFields; ++j) history_[row][j].store(fields[j], std::memory_order_relaxed);
        }
        bar_.store(static_cast<int32_t>(bar), std::memory_order_relaxed);
        revision_.fetch_add(1, std::memory_order_release);
        notesIn_.fetch_add(1, std::memory_order_relaxed);
        lastIn_.store(e.pitch, std::memory_order_relaxed);
        lastInVel_.store(e.vel, std::memory_order_relaxed);
        if (skip) {
            skipped_[e.pitch] = 1;
            offset_[e.pitch] = 0;
            delay_[e.pitch] = 0;
            skippedN_.fetch_add(1, std::memory_order_relaxed);
            lastOut_.store(-1, std::memory_order_relaxed);
            lastOutVel_.store(0.0f, std::memory_order_relaxed);
            lastDelayMs_.store(0.0f, std::memory_order_relaxed);
            continue;
        }
        if (changed) changed_.fetch_add(1, std::memory_order_relaxed);
        lastOut_.store(outPitch, std::memory_order_relaxed);
        lastOutVel_.store(outVel, std::memory_order_relaxed);
        lastDelayMs_.store(static_cast<float>(delay * 1000.0 / sr_), std::memory_order_relaxed);
        skipped_[e.pitch] = 0;
        offset_[e.pitch] = static_cast<int8_t>(std::clamp(outPitch - e.pitch, -120, 120));
        delay_[e.pitch] = delay;
        MidiEv on{e.off, true, outPitch, outVel, e.dur, e.route};
        if (delay > 0) enqueue(blockStart + e.off + delay, on);
        else
            push(out, nOut, maxOut, on);
    }

    // Delayed events falling due in this block.
    for (int k = 0; k < nQueue_;) {
        if (queue_[k].due < blockStart + frames) {
            MidiEv ev = queue_[k].ev;
            ev.off = static_cast<int32_t>(std::clamp<int64_t>(queue_[k].due - blockStart, 0, frames - 1));
            push(out, nOut, maxOut, ev);
            queue_[k] = queue_[--nQueue_];
        } else
            ++k;
    }
    queued_.store(nQueue_, std::memory_order_relaxed);
    // Keep the block sorted by offset (stable; offs before ons at the same sample).
    for (int a = 1; a < nOut; ++a) {
        MidiEv v = out[a];
        int b = a - 1;
        while (b >= 0 && (out[b].off > v.off || (out[b].off == v.off && out[b].on && !v.on))) {
            out[b + 1] = out[b];
            --b;
        }
        out[b + 1] = v;
    }
    clock_ += frames;
    intBeat_ = b0 + frames / spb;
}

} // namespace nota
