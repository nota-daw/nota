// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// RenderRoutingPlan — precompiled per-Graph routing, bus ancestry, and compiled param targets.
// Built once on graph publish (publishRaw) so audio callbacks replace O(T^2) track searches
// and repeated nested-rack tree walks with O(1)/O(log T) lock-free reads (AR-6).

#pragma once

#include "core/EnginePrelude.h"

#include "automation/Modulation.h"
#include "model/Track.h"
#include "nota/dsp/MidiDevice.h"

#include <array>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <vector>

namespace nota::detail {

struct Graph;
class LfoRateCurve;
class TempoMap;
class Track;

struct MasterMidiSlice {
    MidiKeyNotes start;
    const float* wheel = nullptr;
    uint32_t eventOffset = 0;
    uint16_t count = 0;
    int16_t endMask = 0;
    bool playable = false;
};

class RenderRoutingPlan {
  public:
    static constexpr int32_t kMaxGroups = 16;
    // At most one segment per sample. Prepared on the authoring thread.
    struct MasterTimeline {
        struct Segment {
            int32_t off;
            double samples;
            bool rolling, jump;
        };
        std::vector<Segment> segments;
        std::vector<float> cv, audioKeys;
        std::vector<MasterMidiSlice> midi;
        std::vector<MidiEv> midiEvents;
        std::vector<float> wheelSamples;
        // An entire source segment can contribute at most 1024 events. Reserve additional
        // room for event bursts over split callbacks, without multiplying that ceiling
        // by the worst-case number of one-sample segments.
        static size_t eventCapacity(size_t frames, size_t midiKeys) { return (1024 + 4 * frames) * midiKeys; }
        void prepare(size_t frames, size_t writes, size_t keys, size_t midiKeys) {
            segments.resize(frames);
            cv.resize(frames * writes);
            audioKeys.resize(frames * keys * 2);
            midi.resize(frames * midiKeys);
            wheelSamples.resize(frames * midiKeys);
            midiEvents.resize(eventCapacity(frames, midiKeys));
        }
    };

    struct TrackIdSlot {
        int32_t trackId = -1;
        int32_t trackIndex = -1;
    };

    struct CompiledGroupSlot {
        Track* track = nullptr;
        int32_t trackIndex = -1;
        int32_t trackId = -1;
        int32_t parentGroupSlot = -1;
        int32_t depth = 1;
        // Ancestors from self up to root (up to kMaxGroups) for O(depth) mute/solo folding.
        std::array<int8_t, kMaxGroups> ancestors{};
        int8_t ancestorCount = 0;
    };

    struct CompiledLeafRoute {
        int8_t parentGroupSlot = -1;
        int32_t expectedMidiFromId = -1;
        int32_t midiFromTrackIndex = -1;
        bool hasPotentialSidechainConsumer = false;
    };

    struct CompiledParamEndpoint {
        enum class Kind : uint8_t {
            Invalid = 0,
            Volume,
            Pan,
            Send, // paramIndex = the bus of the lane's return
            DeviceGeneric,
            MidiDeviceGeneric,
            InstrumentPlugin,
            DevicePlugin,
            NestedRackDeviceGeneric,
            NestedRackMidiGeneric,
            NestedRackDevicePlugin,
            NestedRackInstrumentPlugin,
            InstrumentController, // a MIDI controller lane (specs/020): paramIndex = the controller
            ModulatorField        // a CV node (specs/164): paramIndex = the ModField
        };

        Kind kind = Kind::Invalid;
        Track* track = nullptr;
        Device* device = nullptr;
        MidiDevice* midi = nullptr;
        Instrument* instrument = nullptr;
        const Modulator* modulator = nullptr;
        const RackCore* rack = nullptr;
        uint64_t expectedRackGen = 0;
        uint64_t chainUid = 0;
        int32_t host = -1;
        int32_t slot = -1;
        int32_t paramIndex = -1;
        float minVal = 0.0f;
        float spanVal = 1.0f;
        bool nested = false;
    };

    struct CompiledAutomationTrack {
        Track* track = nullptr;
        int32_t trackIndex = -1;
        std::vector<CompiledParamEndpoint> laneTargets;
        std::array<const TrackLane*, kMaxReturns> sendLanes{}; // by bus: the ones that play (specs/166)
        bool hasAnyPluginStepLane = false;
    };

    struct CompiledCvLinkEntry {
        Track* ownerTrack = nullptr;
        int32_t linkIndex = -1;
        bool sourceIsParam = false;
        const Modulator* sourceMod = nullptr;
        CompiledParamEndpoint sourceParam;
        CompiledParamEndpoint destParam;
        int32_t targetKind = 0;
        int32_t targetDevice = -1;
        int32_t targetParam = -1;
        uint64_t targetChainUid = 0;
        int32_t targetSlot = -1;
        Track* targetTrack = nullptr;
        int32_t masterWrite = -1;
    };
    // The cables of one target, next to each other in cvLinks(). Inner targets are a modulator's
    // field or a cable's depth (specs/170).
    struct CompiledCvTarget {
        size_t first = 0, count = 0;
        const Modulator* mod = nullptr;
        const CvLink* cable = nullptr;
        int32_t param = -1;
    };

    // Every LFO, with the cycles of its rate lanes: the one in Hz and the one in beats (specs/164).
    // Which is in force follows its Sync switch, which moves without a new plan.
    struct CompiledLfoRate {
        const Modulator* modulator = nullptr;
        std::shared_ptr<const LfoRateCurve> free, synced;
    };

    struct CompiledCcRouteEntry {
        const MidiDevice* arp = nullptr;
        CompiledParamEndpoint target;
    };

    static std::shared_ptr<const RenderRoutingPlan> build(
        const Graph& graph, const RenderRoutingPlan* previous, size_t maxFrames);

    int32_t trackCount() const noexcept { return trackCount_; }
    int32_t returnCount() const noexcept { return returnCount_; }
    int32_t groupCount() const noexcept { return groupCount_; }
    int32_t maxGroupDepth() const noexcept { return maxGroupDepth_; }

    const CompiledGroupSlot& groupSlot(int32_t gi) const noexcept { return groups_[static_cast<size_t>(gi)]; }

    int32_t findTrackIndex(int32_t trackId) const noexcept;
    Track* findTrack(const Graph& graph, int32_t trackId) const noexcept;

    int32_t groupSlotOfId(int32_t groupId) const noexcept;
    int8_t leafParentGroupSlot(size_t trackIndex) const noexcept {
        return trackIndex < leafRoutes_.size() ? leafRoutes_[trackIndex].parentGroupSlot : -1;
    }

    int32_t resolveMidiSourceIndex(size_t trackIndex, int32_t liveMidiFromId) const noexcept {
        if (trackIndex < leafRoutes_.size()) {
            const CompiledLeafRoute& r = leafRoutes_[trackIndex];
            if (liveMidiFromId == r.expectedMidiFromId) return r.midiFromTrackIndex;
        }
        return findTrackIndex(liveMidiFromId);
    }

    const std::vector<int32_t>& audioTrackIndices() const noexcept { return audioTrackIndices_; }
    const std::vector<int32_t>& sidechainConsumerLeaves() const noexcept { return sidechainConsumerLeaves_; }
    const std::vector<CompiledAutomationTrack>& automatedTracks() const noexcept { return automatedTracks_; }
    const std::vector<CompiledParamEndpoint>& masterLaneTargets() const noexcept { return masterLaneTargets_; }
    const TrackLane* masterPanLane() const noexcept { return masterPanLane_; }
    const std::vector<int32_t>& modulatorTrackIndices() const noexcept { return modulatorTrackIndices_; }
    const std::vector<CompiledLfoRate>& lfoRates() const noexcept { return lfoRates_; }
    const std::vector<CompiledCvLinkEntry>& cvLinks() const noexcept { return cvLinks_; }
    const std::vector<CompiledCvTarget>& cvTargets() const noexcept { return cvTargets_; }
    const std::vector<CompiledCvTarget>& innerCvTargets() const noexcept { return innerCvTargets_; }
    const std::vector<size_t>& masterCvLinks() const noexcept { return masterCvLinks_; }
    MasterTimeline* masterTimeline() const noexcept { return masterTimeline_.get(); }

    const std::vector<CompiledCcRouteEntry>* ccRoutesForTrack(size_t trackIndex) const noexcept {
        return trackIndex < trackCcRoutes_.size() ? trackCcRoutes_[trackIndex].get() : nullptr;
    }

  private:
    static CompiledParamEndpoint compileAutomationTarget(Track& t, const TrackLane& lane);
    void compileLfoRates(Track& track, const TempoMap* tempo);
    static CompiledParamEndpoint compileCvSourceParam(Track& t, const CvLink& link);
    static CompiledParamEndpoint compileCvTargetParam(Track& tgt, const CvLink& link);
    void groupCvLinks(const Graph& graph);

    int32_t trackCount_ = 0;
    int32_t returnCount_ = 0;
    int32_t groupCount_ = 0;
    int32_t maxGroupDepth_ = 0;

    std::vector<TrackIdSlot> tracksById_;
    std::array<CompiledGroupSlot, kMaxGroups> groups_{};
    std::vector<CompiledLeafRoute> leafRoutes_;
    std::vector<int32_t> audioTrackIndices_;
    std::vector<int32_t> sidechainConsumerLeaves_;
    std::vector<CompiledAutomationTrack> automatedTracks_;
    std::vector<CompiledParamEndpoint> masterLaneTargets_;
    const TrackLane* masterPanLane_ = nullptr;
    std::vector<int32_t> modulatorTrackIndices_;
    std::vector<CompiledLfoRate> lfoRates_;
    std::vector<CompiledCvLinkEntry> cvLinks_;
    std::vector<CompiledCvTarget> cvTargets_, innerCvTargets_;
    std::vector<size_t> masterCvLinks_;              // the first cable of each Master target
    std::shared_ptr<MasterTimeline> masterTimeline_; // reused across plans; only render writes samples
    std::vector<std::unique_ptr<std::vector<CompiledCcRouteEntry>>> trackCcRoutes_;
};

} // namespace nota::detail
