// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Immutable audio-graph snapshot (AR-5). The message thread builds a new Graph
// on every structural edit (add track / add clip) and publishes it atomically;
// the audio thread reads the current snapshot pointer once per block. Tracks are
// shared by pointer across snapshots so their atomic mix params stay stable.
//
// M1 simplification: retired snapshots are kept alive until stop() rather than
// reclaimed via hazard pointers. Edits are infrequent and small, so the bounded
// retention is acceptable; hardening to true lock-free reclamation is a later task.

#pragma once

#include "core/EnginePrelude.h"

#include "model/Track.h"
#include "core/TempoMap.h"
#include "model/MainAudioPlan.h"
#include "model/SidechainRouting.h"
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <type_traits>
#include <vector>

namespace nota::detail {

class RenderRoutingPlan;
class MeterMap;

// How a track's / return's pan is applied to a stereo signal (specs/006). Balance drops
// the far channel as the pan moves; Stereo folds it into the near side. Identical for
// mono material and at centre. Groups, clip pan envelopes and rack chains ignore it.
enum class PanLaw : int32_t { Balance = 0, Stereo = 1 };

// A named span of arrangement time — Intro / Verse / Drop (specs/016). Project-level
// authoring data: the audio thread never reads it.
struct Section {
    double startBeat = 0.0;   // >= 0
    double lengthBeats = 0.0; // > 0
    std::string name;
    bool operator==(const Section&) const = default;
};

// A project MIDI output role (specs/115 US4): a stable id, its name, and the output it is bound
// to ("" = unbound) with that output's name when it was bound. Authoring data: the audio thread
// never reads it.
struct MidiOutputRole {
    std::string id;
    std::string name;
    std::string outputUid;
    std::string outputName;
    bool operator==(const MidiOutputRole&) const = default;
};

// One span of a whole-arrangement time remap (specs/073): what lies in [start,end) moves by
// `offset` beats, or is removed when `drop`. The spans of one remap tile a window exactly.
struct TimeRegion {
    double start = 0.0;
    double end = 0.0; // may be +infinity (to the end of the song)
    double offset = 0.0;
    bool drop = false;
};

// A graph's publication stamp. Undo and redo stamp a restored snapshot again without copying
// it, while a render may still be reading the stamp it had: hence relaxed atomic, and copyable.
class PublicationStamp {
  public:
    PublicationStamp() = default;
    PublicationStamp(const PublicationStamp& other) : value_(other.load()) {}
    PublicationStamp& operator=(const PublicationStamp& other) {
        store(other.load());
        return *this;
    }
    uint64_t load() const { return value_.load(std::memory_order_relaxed); }
    void store(uint64_t value) { value_.store(value, std::memory_order_relaxed); }

  private:
    std::atomic<uint64_t> value_{0};
};

struct Graph {
    PublicationStamp routingRevision; // unique publication stamp, never serialized
    std::shared_ptr<const TempoMap> tempoMap;
    // specs/146: a hand leads the tempo although the master Tempo lane exists (an override, or a
    // tempo write being recorded). `tempoMap` is then null, and the map the lane last gave waits
    // here, so handing the tempo back reuses it with the stretches built for it.
    bool tempoHeld = false;
    std::shared_ptr<const TempoMap> heldTempoMap;
    // specs/147: the flat BPM the positions here are written for. While no Tempo lane leads or is
    // held, the audio thread plays at it, so a block never mixes one tempo with another's positions.
    double flatBpm = 120.0;
    // The same for tracks kept outside the graph: 0 when a Tempo lane leads or is held.
    double flatLayoutBpm() const { return tempoMap || tempoHeld ? 0.0 : flatBpm; }
    std::shared_ptr<const MeterMap> meterMap;
    std::shared_ptr<const nota::media::SampleBuffer> normalClick, strongClick;
    std::vector<std::shared_ptr<Track>> tracks;
    int32_t sceneCount = 8; // Session view rows (M5)
    // Scene names / colours / tempo / follow (Session P0). May be shorter than sceneCount
    // (missing rows read as defaults). Carried forward wherever sceneCount is.
    std::vector<SceneInfo> scenes;
    // Changes with every row inserted, removed or moved, so a step in the history that renumbers
    // the rows can be told apart from one that does not (#1024). Never serialized.
    uint32_t sceneLayout = 0;
    // Master-volume automation (M9 follow-up): a graph-level lane (not tied to a
    // track), applied to the master gain in applyAutomation. Undo-free via the
    // snapshot, like track lanes.
    AutomationLane masterVolume;
    // Master effect chain: a dedicated track (id kMasterTrackId) that isn't in `tracks`,
    // so it stays out of the arrangement/mixer track lists. The render runs the full mix
    // through its device chain before the master fader.
    std::shared_ptr<Track> masterTrack;
    // Modulation can be owned by or target the Master, which deliberately stays out
    // of the arrangement's track list. Traverse both without temporary storage on RT.
    template <bool Const> struct AllTracks {
        using G = std::conditional_t<Const, const Graph, Graph>;
        G& graph;
        struct Iterator {
            G* graph;
            size_t index;
            decltype(auto) operator*() const {
                return index < graph->tracks.size() ? (graph->tracks[index]) : (graph->masterTrack);
            }
            Iterator& operator++() {
                ++index;
                return *this;
            }
            bool operator==(const Iterator&) const = default;
        };
        Iterator begin() const { return {&graph, 0}; }
        Iterator end() const { return {&graph, graph.tracks.size() + (graph.masterTrack ? 1 : 0)}; }
    };
    AllTracks<false> allTracks() { return {*this}; }
    AllTracks<true> allTracks() const { return {*this}; }
    // Project pan law (specs/006). In the snapshot so undo/redo restore it; Balance is the
    // engine default (and every project before format v21).
    PanLaw panLaw = PanLaw::Balance;
    // Arrangement sections (specs/016), sorted by start. In the snapshot so undo/redo
    // restore them and the project saves them.
    std::vector<Section> sections;
    // Project MIDI output roles (specs/115 US4): a named destination, such as "Stage Synth", bound
    // to one output. External MIDI instruments that follow a role carry its id; rebinding it
    // republishes them with the new output in the same graph — one undo step.
    // Shared and immutable: copying the graph for an edit copies a pointer (null while there are none).
    std::shared_ptr<const std::vector<MidiOutputRole>> midiRoles;
    // Null retains the established flat/group render fast path. A custom main destination
    // uses this prepared DAG; changing a canvas position never changes it.
    std::shared_ptr<MainAudioPlan> mainAudio;
    std::shared_ptr<const SidechainOverrides> sidechainOverrides;
    SidechainSlots sidechainSlots;
    // Precompiled routing, bus ancestry, and compiled param endpoints built in publishRaw().
    std::shared_ptr<const RenderRoutingPlan> routingPlan;
    // Precomputed presence flags set in EngineRuntime::publishRaw() to skip empty passes cleanly.
    bool hasAutomation = false;
    bool hasModulators = false;
    bool hasCvLinks = false;
    bool hasMidiCaptureMerge = false; // includes prepared receivers whose routes were removed
};

// Graph-level fields (everything except `tracks`). A fresh graph built from scratch must
// carry them forward or the edit silently resets them — so every such build calls this,
// and a new graph-level field is added here.
void inheritGraphLevel(Graph& dst, const Graph& src);

} // namespace nota::detail
