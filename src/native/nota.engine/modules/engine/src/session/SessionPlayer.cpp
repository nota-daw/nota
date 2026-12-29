// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "session/SessionPlayer.h"

#include <algorithm>
#include <cstdint>
#include <cmath>
#include <atomic>
#include <optional>

namespace nota::detail {

void SessionPlayer::requestLaunch(
    int32_t slot, double quant, bool legato, float g, int32_t gen, double startBeat, double loopBeats) {
    pendingQuant.store(quant, std::memory_order_relaxed);
    pendingLegato.store(legato, std::memory_order_relaxed);
    pendingGain.store(g, std::memory_order_relaxed);
    const uint64_t r = fresh(slot, gen);
    startRequest.store(kIdle); // nobody's while they change
    if (!std::isnan(startBeat)) {
        pendingStartBeat.store(startBeat);
        pendingLoopBeats.store(loopBeats);
        startRequest.store(r & kId);
    }
    request.store(r);
}

double SessionPlayer::takeStartOffset(uint64_t r, double beat) {
    uint64_t owner = r & kId;
    if (startRequest.load() != owner) return 0.0;
    const double start = pendingStartBeat.load(), loop = pendingLoopBeats.load();
    // Used up — unless a newer launch took the fields over while they were read: then they are its.
    if (!startRequest.compare_exchange_strong(owner, kIdle)) return 0.0;
    double late = beat - start;
    if (late < 0.0 && loop > 0.0) late += loop; // the transport loop wrapped since the start
    // Only a poll's worth of catching up is expected. Anything else is a seek in between: start over.
    constexpr double kMaxLateBeats = 4.0;
    const double most = loop > 0.0 ? std::min(kMaxLateBeats, loop * 0.5) : kMaxLateBeats;
    return late > 0.0 && late < most ? late : 0.0;
}

SessionPlayer::GenView SessionPlayer::viewGen(int32_t gen) const {
    const uint32_t s1 = applySeq.load();
    const uint64_t r = request.load();
    const bool applied = appliedGen.load() == gen;
    const uint32_t s2 = applySeq.load();
    const bool busy = (s1 & 1u) != 0 || s1 != s2;
    const int32_t p = slotOf(r);
    return {applied, !applied && genOf(r) == gen && p != kNone && p != kStopNow, busy};
}

// A retry can leave the discarded take playing in the very same slot until the
// boundary. If a launch overlaps this read, let the next poll see the reset clock.
std::optional<double> SessionPlayer::recordedBeats(int32_t scene) const {
    const uint32_t seq = applySeq.load();
    if ((seq & 1u) || pendingSlot() == scene || playing.load(std::memory_order_relaxed) != scene) return std::nullopt;
    const double beats = playedBeats.load(std::memory_order_relaxed);
    if (seq != applySeq.load()) return std::nullopt;
    return beats;
}

bool SessionPlayer::maybeApply(double blockStartBeats, double blockBeats, double globalQuant, bool loopSeam) {
    uint64_t r = request.load(std::memory_order_relaxed);
    const int32_t p = slotOf(r);
    if (p == kNone) return false;

    const double pq = pendingQuant.load(std::memory_order_relaxed);
    // A stop carries its quantum too (requestStop sets it; < 0 = the global one, #481).
    const double quant = (p == kStopNow || pq < 0.0) ? globalQuant : pq;
    bool boundary;
    const bool immediate = p == kStopNow || quant <= 0.0 || loopSeam;
    if (immediate) {
        boundary = true;
    } else {
        const double b1 = blockStartBeats + blockBeats;
        boundary = blockStartBeats <= 1e-9 || std::floor(blockStartBeats / quant) != std::floor(b1 / quant);
    }
    if (!boundary) return false;

    // A launch may have replaced the request since we read it; only consume it if not. The
    // generation is the consumed request's own, recorded inside the seqlock (viewGen).
    applySeq.fetch_add(1);
    const bool consumed = request.compare_exchange_strong(r, kIdle);
    if (consumed && genOf(r) != 0) appliedGen.store(genOf(r)); // only scene requests: see appliedGen
    if (!consumed) {
        applySeq.fetch_add(1);
        return false;
    }
    // The caller flushes instrument voices when a launch/stop applies. Discard releases from
    // the outgoing slot so they cannot cut a newly launched slot's switch on the same key.
    articulationReleases.count = 0;
    appliedBeat = immediate || blockStartBeats <= 1e-9
                      ? blockStartBeats
                      : std::min(std::ceil(blockStartBeats / quant - 1e-9) * quant, blockStartBeats + blockBeats);
    ++applyCount;
    const double startOffset = takeStartOffset(r, appliedBeat);
    if (p == kStop || p == kStopNow) {
        playing.store(-1, std::memory_order_relaxed);
    } else {
        const bool legato =
            pendingLegato.load(std::memory_order_relaxed) && playing.load(std::memory_order_relaxed) >= 0;
        playing.store(p, std::memory_order_relaxed);
        appliedSlot = p;
        if (!legato) localBeats = startOffset;
        appliedPos = localBeats;
        gain = pendingGain.load(std::memory_order_relaxed);
        resetFollowCount();
    }
    applySeq.fetch_add(1); // publish the consumed launch and its new clock together
    return true;
}

void SessionPlayer::publish(double blockBeats) {
    playedBeats.store(playedBeats.load(std::memory_order_relaxed) + blockBeats, std::memory_order_relaxed);
    uiLocalBeats.store(localBeats, std::memory_order_relaxed);
}

} // namespace nota::detail
