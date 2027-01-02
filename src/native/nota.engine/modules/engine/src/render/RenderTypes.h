// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Real-time render graph work items, scratch arenas, live MIDI snap/CC lanes,
// resampling, and pool sizing constants shared inside nota::detail.

#pragma once

#include "devices/DeviceTypes.h"
#include "model/EngineTypes.h"
#include "model/Track.h"
#include "nota/dsp/MidiTypes.h"
#include "nota/dsp/rt/MidiControllerTypes.h"
#include "nota/dsp/rt/PlanarStereoBuffer.h"
#include "nota/dsp/rt/RtAttributes.h"
#include "nota/io/midi/IMidiInput.h"

#include <array>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <vector>

namespace nota::detail {

struct Graph;

inline constexpr int32_t kPreviewScope = 4096;
inline constexpr int32_t kMasterTrackId = 1000000;
inline constexpr size_t kLayoutHistory = 16;
inline constexpr int32_t kSincZeros = 20;
inline constexpr int32_t kSincTable = 256;
inline constexpr int32_t kMonitorSrcHalfMax = 160;
inline constexpr int32_t kMonitorSrcFrames = 4096 + 2 * kMonitorSrcHalfMax + 8;
inline constexpr int kMaxLive = 256;
inline constexpr int kMaxLiveExpr = 256;
inline constexpr int32_t kLiveReleaseExpr = -2;
inline constexpr int kMaxLiveRelease = 64;
inline constexpr int kMaxHeldSnap = 256;
inline constexpr int kMaxBlockExpr = 1024;
inline constexpr int kCtlInputs = nota::io::midi::IMidiInput::kMaxSources + 1;
inline constexpr int32_t kMaxBlock = 16384;
inline constexpr double kTailQuietSeconds = 3.0;
inline constexpr double kTailMaxQuietSeconds = 30.0;
inline constexpr float kTailFloor = 1.0e-5f;
inline constexpr double kOverrunShare = 0.05;
inline constexpr double kRtSizeLoad = 0.50;
// parWorkNs_ sums per-leaf durations across concurrent cores (~20-30% contention overhead vs solo),
// so values up to ~1.15 * roomNs can still fit solo during the probe window.
inline constexpr double kRtExitHysteresis = 1.15;
inline constexpr double kRtHoldSeconds = 2.0;
inline constexpr double kRtMaxHoldSeconds = 32.0;
inline constexpr double kRtProbeSeconds = 0.5;
inline constexpr int32_t kMaxGroups = 16;
inline constexpr int32_t kMaxRoutes = kSidechainRoutes;
inline constexpr int32_t kTrackTapRingFrames = 2 * kMaxBlock;
inline constexpr int32_t kMaxSegAnchors = 32;
inline constexpr int kMaxKeyLevels = kSidechainRoutes;

// One per MIDI take lane (specs/086): every armed instrument track records its own notes.
// pending*: live-input note-ons awaiting their note-off. routedNotes: polyphonic pairing of
// routed-in MIDI ("MIDI In"), apart from the live input so the two don't clobber each other.
struct RtMidiLane {
    int32_t trackId = -1;
    bool pendingActive[128] = {};
    double pendingStart[128] = {};
    float pendingVel[128] = {};
    // The inputs holding each pending note, as monitoring keeps them (Track::LiveHeld): two
    // inputs on one key record one note, from the first press to the last input letting go.
    static constexpr int kOwners = 4;
    int8_t ownerSrc[128][kOwners] = {}, ownerCh[128][kOwners] = {};
    uint8_t ownerN[128] = {};
    MidiInputFilter ownersFilter{}; // the lane filter the owners were last checked against
    uint32_t sourceLayoutGen = 0;   // the MIDI input index layout the owners were recorded under
    MidiNoteBook routedNotes;
    bool routedInput = false, routedLive = false;
    double routedEnd = 0;
    // A live note its inputs let go while a routed-in note on the same pitch still sounds: the
    // merged voice monitoring plays goes on, so the recorded note waits for that routed note to
    // end too (specs/115 FR-004: recorded equals monitored).
    std::array<uint64_t, 2> localWaits{};
    // Which of the lane's inputs hold each pedal, as Track::LiveHeld keeps them for monitoring:
    // a pedal let go on one input while another holds it isn't recorded as going up.
    Track::LiveHeld::PedalOwners pedalOwners{};
    bool routedHolds(int p) const {
        for (int i = 0; i < routedNotes.size(); ++i)
            if (routedNotes.at(i).pitch == p) return true;
        return false;
    }
    // The other order: a routed note let go while the player's own key on that pitch is still
    // down. Monitoring holds the merged voice until the last owner lets go, so the routed
    // recording ends with that key (closeRecordedNote), not at its own release.
    static constexpr int kRoutedWaiting = 64;
    std::array<MidiNoteBook::Note, kRoutedWaiting> routedWaiting{};
    int routedWaitingN = 0;
    bool localHolds(int p) const {
        return pendingActive[p] && !((localWaits[static_cast<size_t>(p >> 6)] >> (p & 63)) & 1u);
    }
    int ownerOf(int p, int source, int channel) const {
        for (int o = 0; o < ownerN[p]; ++o)
            if (ownerSrc[p][o] == source && ownerCh[p][o] == channel) return o;
        return -1;
    }
    void addOwner(int p, int source, int channel) {
        if (ownerOf(p, source, channel) >= 0) return;
        if (ownerN[p] == kOwners) dropOwner(p, 0); // the oldest makes room
        ownerSrc[p][ownerN[p]] = static_cast<int8_t>(source);
        ownerCh[p][ownerN[p]] = static_cast<int8_t>(channel);
        ++ownerN[p];
    }
    void dropOwner(int p, int o) {
        for (int m = o + 1; m < ownerN[p]; ++m) {
            ownerSrc[p][m - 1] = ownerSrc[p][m];
            ownerCh[p][m - 1] = ownerCh[p][m];
        }
        --ownerN[p];
    }
    void clear() noexcept {
        for (int i = 0; i < 128; ++i) {
            pendingActive[i] = false;
            ownerN[i] = 0;
        }
        routedNotes.clear();
        routedWaitingN = 0;
        routedLive = false;
        localWaits = {};
        pedalOwners = {};
    }
};

struct HeldSnapSlot {
    std::atomic<int32_t> pitch{0};
    std::atomic<int32_t> source{0};
    std::atomic<double> startBeat{0.0};
    std::atomic<float> velocity{0.0f};
};

struct LiveCtlIn {
    std::atomic<float> value{nota::dsp::kCtlRest};
    std::atomic<int32_t> channel{0};
    std::atomic<uint32_t> stamp{0};
};

enum class LeafPath : uint8_t { Skip, Frozen, Monitor, SessionInst, SessionAudio, Instrument, AudioClips, Tail };

struct NOTA_CACHE_ALIGNED LeafWork {
    Track* t = nullptr;
    bool audible = false;
    bool capturing = false;
    bool feeding = false;
    bool toMix = false;
    bool monitoring = false;
    bool frozenActive = false;
    bool sessionActive = false;
    bool cue = false;
    bool cueOnly = false;
    bool postTapMuted = false;
    bool eligible = false;
    LeafPath path = LeafPath::Skip;
    int wid = -1;
    int64_t workNs = 0;
    float* dest = nullptr;
    int8_t destSlot = -1;
    float* route = nullptr;
    float sends[kMaxReturns] = {};
    std::array<const TrackLane*, kMaxReturns> sendLanes{}; // playing now, by bus (specs/166)
    bool anySend = false;
    bool tapRec = false;
    uint32_t keyNeeds = 0;
    int level = 0;
    bool preRendered = false;
    bool tapsDone = false;
    bool copyPost = true;
    bool drySilent = false;
    bool postSilent = false;
    bool hybridEligible = false;
    bool hybridServed = false;
    bool hybridDropTick = false;
    float vol = 1.0f;
    float pan = 0.0f;
};

struct NOTA_CACHE_ALIGNED BusWork {
    Track* track = nullptr;
    int32_t trackIndex = -1;
    int32_t busIndex = -1;
    int32_t parentGroupSlot = -1;
    bool busActive = false;
    bool mute = false;
    bool feedMute = false;
    bool solo = false;
    bool cue = false;
    bool eligible = false;
    bool parallelRan = false;
    uint32_t keyNeeds = 0;
    int32_t level = 0;
};

struct RenderScratch {
    size_t tracks = 0;
    int32_t frameCapacity = 0;
    size_t workerPlanarCount = 0;
    std::vector<LeafWork> leafWork;
    std::vector<float> leafBuf;
    std::vector<float> groupScratch;
    std::vector<float> returnScratch;
    std::vector<nota::dsp::PlanarStereoBuffer> workerPlanar;
    std::array<BusWork, 16> groupWork{};
    std::vector<std::vector<nota::dsp::MidiEv>> blockMidi;
    std::vector<int> blockMidiN;
    std::vector<nota::dsp::MidiKeyNotes> blockMidiStart;
    std::vector<uint64_t> blockMidiStartSerial; // the LiveHeld::midiKeySerial each start copies; 0 = empty
    std::vector<std::vector<ExprEv>> blockExpr;
    std::vector<int> blockExprN;
    std::vector<float> wheelSamples;
    std::vector<const float*> blockWheel;
    std::vector<int> parIdx;
    std::vector<uint8_t> mainSolo, mainOwnSolo, mainDone, mainCapture;
    std::vector<size_t> mainPending, mainReady, mainDispatch;
    // Pre-resolved route slot per track index, rebuilt only when the immutable routing Graph changes.
    const Graph* cachedRouteGraph = nullptr;
    uint64_t cachedRoutingRevision = 0;
    std::vector<int32_t> trackRouteSlot;
};

struct SegAnchor {
    int32_t off;
    double samples;
    bool rolling;
    bool jump;
};

} // namespace nota::detail
