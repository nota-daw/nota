// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// AutomationOps — lane ids and return-bound send lanes (specs/142).

#include "automation/AutomationOps.h"
#include "core/EnginePrelude.h"
#include "core/EngineRuntime.h"
#include "model/Graph.h"
#include "model/Track.h"

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <utility>
#include <vector>

namespace nota::detail {

namespace {

const TrackLane* laneAt(const Track* t, int32_t index) {
    if (!t || index < 0 || index >= static_cast<int32_t>(t->automation.size())) return nullptr;
    return &t->automation[static_cast<size_t>(index)];
}

int32_t highestLaneId(const Track* t) {
    int32_t top = 0;
    if (t)
        for (const auto& l : t->automation) top = std::max(top, l.id);
    return top;
}

bool holdsLaneId(const Track* t, int32_t id) {
    return t &&
           std::any_of(t->automation.begin(), t->automation.end(), [id](const TrackLane& l) { return l.id == id; });
}

} // namespace

int32_t AutomationOps::automationLaneId(int32_t trackId, int32_t laneIndex) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    const TrackLane* l = laneAt(t.get(), laneIndex);
    return l ? l->id : 0;
}

int32_t AutomationOps::automationLaneIndexOf(int32_t trackId, int32_t laneId) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    if (!t || laneId <= 0) return -1;
    for (size_t i = 0; i < t->automation.size(); ++i)
        if (t->automation[i].id == laneId) return static_cast<int32_t>(i);
    return -1;
}

bool AutomationOps::setAutomationLaneId(int32_t trackId, int32_t laneIndex, int32_t laneId) {
    const auto old = rt_.findTrackAuthoring(trackId);
    const TrackLane* l = laneAt(old.get(), laneIndex);
    if (!l || laneId <= 0) return false;
    if (l->id == laneId) return true;
    if (holdsLaneId(rt_.authoring_->masterTrack.get(), laneId)) return false;
    for (const auto& t : rt_.authoring_->tracks)
        if (holdsLaneId(t.get(), laneId)) return false;
    auto nt = rt_.cloneTrack(*old);
    nt->automation.write()[static_cast<size_t>(laneIndex)].id = laneId;
    rt_.republishWithTrackRaw(trackId, std::move(nt));
    rt_.nextLaneId_ = std::max(rt_.nextLaneId_, laneId + 1);
    return true;
}

int32_t AutomationOps::nextAutomationLaneId() const {
    return rt_.nextLaneId_;
}

void AutomationOps::setNextAutomationLaneId(int32_t next) {
    int32_t top = highestLaneId(rt_.authoring_->masterTrack.get());
    for (const auto& t : rt_.authoring_->tracks) top = std::max(top, highestLaneId(t.get()));
    rt_.nextLaneId_ = std::max(next, top + 1);
}

int32_t AutomationOps::addSendAutomationLane(int32_t trackId, int32_t returnTrackId, bool silent) {
    const auto old = rt_.findTrackAuthoring(trackId);
    const auto ret = rt_.findTrackAuthoring(returnTrackId);
    if (!old || trackId == kMasterTrackId || !ret || ret->type() != TrackType::Return) return -1;
    for (size_t i = 0; i < old->automation.size(); ++i) // one lane per return
        if (old->automation[i].target == AutomationTarget::Send && old->automation[i].returnId == returnTrackId) {
            if (silent) overrideAutomationLane(trackId, static_cast<int32_t>(i));
            return static_cast<int32_t>(i);
        }
    if (!silent && sendClosesLoop(trackId, returnTrackId)) return -1;
    auto nt = rt_.cloneTrack(*old);
    TrackLane lane;
    lane.id = rt_.nextLaneId_++;
    lane.target = AutomationTarget::Send;
    lane.returnId = returnTrackId;
    nt->automation.write().push_back(std::move(lane));
    const int32_t index = static_cast<int32_t>(nt->automation.size()) - 1;
    rt_.republishWithTrack(trackId, std::move(nt));
    if (silent) overrideAutomationLane(trackId, index);
    return index;
}

// Whether the return's audio already reaches the track, so that a send to it would feed back.
bool AutomationOps::sendClosesLoop(int32_t trackId, int32_t returnTrackId, const EditedTracks* edited) const {
    const auto current = [&](int32_t id) {
        if (edited)
            if (const auto it = edited->find(id); it != edited->end()) return it->second;
        return rt_.findTrackAuthoring(id);
    };
    std::vector<int32_t> reached{returnTrackId};
    for (size_t at = 0; at < reached.size(); ++at) {
        if (reached[at] == trackId) return true;
        const auto from = current(reached[at]);
        if (!from) continue;
        const auto visit = [&](int32_t id) {
            if (std::find(reached.begin(), reached.end(), id) == reached.end()) reached.push_back(id);
        };
        const int32_t output = from->mainOutput();
        if (output != Track::kMainLegacy) visit(output);
        else if (from->groupId() >= 0)
            visit(from->groupId());
        for (const auto& t : rt_.authoring_->tracks)
            if (sendConnected(*from, *t)) visit(t->id());
    }
    return false;
}

bool AutomationOps::firstPointsCloseLoop(int32_t trackId, const TrackLane& lane) const {
    return lane.target == AutomationTarget::Send && lane.points.empty() && sendClosesLoop(trackId, lane.returnId);
}

int32_t AutomationOps::automationLaneReturn(int32_t trackId, int32_t laneIndex) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    const TrackLane* l = laneAt(t.get(), laneIndex);
    return l && l->target == AutomationTarget::Send ? l->returnId : -1;
}

int32_t AutomationOps::returnOnBus(int32_t bus) const {
    if (bus < 0) return -1;
    for (const auto& t : rt_.authoring_->tracks)
        if (t->type() == TrackType::Return && t->returnIndex() == bus) return t->id();
    return -1;
}

} // namespace nota::detail
