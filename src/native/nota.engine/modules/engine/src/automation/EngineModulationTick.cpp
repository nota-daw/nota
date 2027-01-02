// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// AutomationOps: one control step of the modulation system, and how a target adds its cables up (specs/170).
//
// A step first works out every modulated field and cable depth from what the sources gave in the step
// before, then runs every modulator. So a loop is one step late and nothing has to be sorted.

#include "automation/AutomationOps.h"
#include "automation/CvSum.h"
#include "automation/ModCycle.h"
#include "automation/Modulation.h"
#include "automation/ModulationInternal.h"
#include "core/EngineRuntime.h"
#include "model/Graph.h"
#include "model/ParamResolve.h"
#include "render/RenderRoutingPlan.h"

#include <algorithm>
#include <atomic>
#include <bit>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <map>

namespace nota::detail {
namespace {

constexpr auto kOrder = std::memory_order_relaxed;
constexpr int32_t kSettlingSteps = 7; // after the first: a chain of eight is right from the first sample

const CvLink& linkOf(const RenderRoutingPlan::CompiledCvLinkEntry& e) {
    return e.ownerTrack->cvLinks[static_cast<size_t>(e.linkIndex)];
}

bool readParameter(const RenderRoutingPlan::CompiledCvLinkEntry& e, const CvLink& link, float& value) {
    const auto& src = e.sourceParam;
    Device* device = src.device;
    const int32_t param = link.sourceParam;
    float min = src.minVal, span = src.spanVal;
    if (link.sourceOuterUid || (src.nested && (!src.rack || src.rack->liveGeneration() != src.expectedRackGen))) {
        device = cvNested(*e.ownerTrack, link.sourceDevice, link.sourceChainUid, link.sourceSlot, link.sourceOuterUid)
                     .device;
        if (!device || param < 0 || param >= device->paramCount()) return false;
        min = device->paramMin(param);
        span = device->paramMax(param) - min;
    }
    if (!device || param < 0 || param >= device->paramCount()) return false;
    value = span > 1e-9f ? (device->getParam(param) - min) / span : 0.0f;
    return true;
}

// Whether any cable of the target can move it. One whose depth is only passing through zero counts.
bool isPushed(const RenderRoutingPlan& plan, const RenderRoutingPlan::CompiledCvTarget& target) {
    for (size_t i = target.first; i < target.first + target.count; ++i) {
        const auto& e = plan.cvLinks()[i];
        const CvLink& link = linkOf(e);
        if (!e.ownerTrack->off &&
            (link.depth.load(kOrder) != 0.0f || (link.state->moved.load(kOrder) && link.state->pushed.load(kOrder))))
            return true;
    }
    return false;
}

void moveInnerTargets(const RenderRoutingPlan& plan, double beatsPerSecond) {
    for (const auto& target : plan.innerCvTargets()) {
        const InnerTarget inner{target.mod, target.cable,
            target.cable ? ModulationRange{-1.0f, 1.0f}
                         : modulationRange(*target.mod, target.param).value_or(ModulationRange{})};
        float value;
        if (!sumCables(plan, target, inner.own(target.param, beatsPerSecond), inner.range.min,
                inner.range.max - inner.range.min, value))
            continue;
        if (target.cable) {
            target.cable->state->next = value;
            target.cable->state->nextMoved = true;
            target.cable->state->pushed.store(isPushed(plan, target), kOrder);
        } else {
            target.mod->state->next[static_cast<size_t>(target.param)] = value;
            target.mod->state->nextMoved |= uint64_t{1} << target.param;
            if (target.param == static_cast<int32_t>(ModField::RateHz))
                target.mod->state->ratePushed = isPushed(plan, target);
        }
    }
    // Only now, so no target has read another's new value.
    for (const auto& e : plan.cvLinks()) {
        CableState& s = *linkOf(e).state;
        if (s.nextMoved) s.depth.store(s.next, kOrder);
        s.moved.store(s.nextMoved, kOrder);
        s.nextMoved = false;
    }
}

void takeMovedFields(const Modulator& m) {
    ModulatorState& s = *m.state;
    for (uint64_t bits = s.nextMoved; bits; bits &= bits - 1) {
        const auto field = static_cast<size_t>(std::countr_zero(bits));
        s.live[field].store(s.next[field], kOrder);
    }
    s.moved.store(s.nextMoved, kOrder);
    s.nextMoved = 0;
}

float inputOf(const Track& t, int32_t modId) {
    if (modId >= 0)
        for (const auto& m : t.modulators)
            if (m.id == modId) return m.output();
    return 0.0f;
}

void stepTrack(const Track& t, CycleStep step) {
    if (t.off) return;
    step.notes = t.noteOns();
    if (!step.settling)
        for (const auto& m : t.modulators) {
            if (m.kind == ModulatorKind::EnvFollower) {
                m.updateEnv(0.5f * (t.meterRmsL() + t.meterRmsR()), step.seconds); // own post-fader level (last block)
            } else if (m.kind == ModulatorKind::MidiToCv) {
                const int32_t sel = m.waveform.load(kOrder); // 0 vel, 1 gate, 2 note
                m.updateEnv(sel == 1   ? (t.midiGate() ? 1.0f : 0.0f)
                            : sel == 2 ? t.midiNoteNorm()
                                       : t.midiVelocity(),
                    step.seconds);
            } else if (m.kind == ModulatorKind::Adsr) {
                m.updateAdsr(t.midiGate(), step.seconds); // gated by held MIDI notes
            }
        }
    for (const auto& m : t.modulators)
        if (m.cycles()) runCycle(m, step);
    // Math / Scope read the outputs above; another Math or Scope further down is one step late.
    for (const auto& m : t.modulators) {
        if (m.kind == ModulatorKind::Math) {
            m.outValue.store(m.mathEval(inputOf(t, m.inputA.load(kOrder)), inputOf(t, m.inputB.load(kOrder))), kOrder);
        } else if (m.kind == ModulatorKind::Scope) {
            const float v = inputOf(t, m.inputA.load(kOrder));
            m.outValue.store(v, kOrder); // pass-through
            if (!step.settling) m.pushScope(v, static_cast<float>(step.seconds));
        }
    }
}

template <typename F> void eachModulatedTrack(const Graph& g, const RenderRoutingPlan& plan, F&& visit) {
    for (const int32_t i : plan.modulatorTrackIndices())
        if (i >= 0 && static_cast<size_t>(i) < g.tracks.size() && g.tracks[static_cast<size_t>(i)])
            visit(*g.tracks[static_cast<size_t>(i)]);
    if (g.masterTrack && !g.masterTrack->modulators.empty()) visit(*g.masterTrack);
}

} // namespace

bool readCableSource(
    const RenderRoutingPlan::CompiledCvLinkEntry& e, const CvLink& link, float& value, float& low, float& high) {
    if (e.sourceIsParam) {
        low = 0.0f;
        high = 1.0f;
        return readParameter(e, link, value);
    }
    if (!e.sourceMod) return false;
    value = e.sourceMod->output();
    if (link.curve) e.sourceMod->outputRange(low, high);
    return true;
}

bool sumCables(const RenderRoutingPlan& plan, const RenderRoutingPlan::CompiledCvTarget& target, float base, float min,
    float span, float& value) {
    double change = 0.0;
    float last = base;
    int32_t moving = 0;
    bool read = false;
    for (size_t i = target.first; i < target.first + target.count; ++i) {
        const auto& e = plan.cvLinks()[i];
        const CvLink& link = linkOf(e);
        float source = 0.0f, low = 0.0f, high = 0.0f;
        if (!readCableSource(e, link, source, low, high)) continue;
        read = true;
        const float depth = link.liveDepth();
        link.state->source.store(source, kOrder);
        // An owner that is off modulates nothing (specs/153): its targets sit at their own value.
        if (depth == 0.0f || e.ownerTrack->off) continue;
        source = shapeSource(link.curve.get(), source, low, high);
        last = combineCable(link.mode.load(kOrder), base, depth, source, min, span);
        change += static_cast<double>(last) - static_cast<double>(base);
        ++moving;
    }
    value = std::clamp(moving == 1 ? last : static_cast<float>(static_cast<double>(base) + change), min, min + span);
    return read;
}

void AutomationOps::renderModulation(Graph* g, double beat, double sample, int32_t frames, double rate) {
    CycleStep step{.beat = beat, .time = sample / rate, .seconds = frames / rate};
    if (g->hasCvLinks) {
        step.beat = rt_.transport_.beatAtSamples(rt_.cvControlSample_);
        step.time = rt_.cvControlSample_ / rate;
        step.seconds = EngineRuntime::kCvControlFrames / rate;
    }
    // A parameter can drive a cable's depth with no modulator in the project.
    const bool inner = g->hasCvLinks && g->routingPlan && !g->routingPlan->innerCvTargets().empty();
    if ((g->hasModulators || inner) && (!g->hasCvLinks || rt_.cvFramesRemaining_ == EngineRuntime::kCvControlFrames)) {
        const double spb = rt_.transport_.samplesPerBeat();
        step.beatsPerSecond = spb > 0.0 ? rate / spb : 2.0;
        step.jumped = rt_.chaseNotes_;
        step.started = rt_.chaseNotes_ && !rt_.seamOffs_;
        step.offline = !rt_.deviceBlock_;
        updateModulators(g, step);
    }
    // Again for every segment: after arrangement automation, and to capture the held value for deferred
    // Master processing.
    if (g->hasCvLinks) applyModulation(g);
}

void AutomationOps::updateModulators(Graph* g, const CycleStep& step) {
    const RenderRoutingPlan* plan = g ? g->routingPlan.get() : nullptr;
    if (!plan) return;
    if (step.started)
        eachModulatedTrack(*g, *plan, [](const Track& t) {
            for (const auto& m : t.modulators) {
                m.state->out.store(0.0f, kOrder);
                m.state->moved.store(0, kOrder);
                if (m.kind == ModulatorKind::Math || m.kind == ModulatorKind::Scope) m.outValue.store(0.0f, kOrder);
            }
        });
    applyLfoRates(*g, step.beat, step.time);
    const auto run = [&](const CycleStep& at) {
        moveInnerTargets(*plan, at.beatsPerSecond);
        eachModulatedTrack(*g, *plan, [&](const Track& t) {
            for (const auto& m : t.modulators) takeMovedFields(m);
            stepTrack(t, at);
        });
    };
    run(step);
    if (!step.jumped || plan->innerCvTargets().empty()) return;
    CycleStep again = step;
    again.settling = true;
    for (int32_t i = 0; i < kSettlingSteps; ++i) run(again);
}

// ---- upkeep (message thread) -----------------------------------------------

void AutomationOps::pruneInnerCables(Graph& g) const {
    const auto trackOf = [&g](int32_t id) -> const Track* {
        for (const auto& t : g.allTracks())
            if (t && t->id() == id) return t.get();
        return nullptr;
    };
    // Dropping a cable can strand the cables into it, so until nothing changes.
    for (bool changed = true; changed;) {
        changed = false;
        for (auto& t : g.allTracks()) {
            if (!t || t->cvLinks.empty()) continue;
            const auto stranded = [&](const CvLink& l) {
                if (!isInnerTarget(l.targetKind)) return false;
                const Track* target = l.targetTrack < 0 ? t.get() : trackOf(l.targetTrack);
                return !target || !innerTarget(*target, l.targetKind, l.targetDevice, l.targetParam);
            };
            if (std::none_of(t->cvLinks.begin(), t->cvLinks.end(), stranded)) continue;
            auto fresh = rt_.cloneTrack(*t);
            std::erase_if(fresh->cvLinks.write(), stranded);
            t = std::move(fresh);
            changed = true;
        }
    }
}

void AutomationOps::dropCopiedCables(Track& copy, const std::map<int32_t, int32_t>& tracks) {
    if (copy.cvLinks.empty()) return;
    std::erase_if(copy.cvLinks.write(), [&](CvLink& l) {
        if (l.targetTrack < 0) return false;
        const auto it = tracks.find(l.targetTrack);
        if (it == tracks.end()) return true; // a copy moves its own track, not one more time another's
        l.targetTrack = it->second;
        return false;
    });
}

bool AutomationOps::innerValue(int32_t trackId, bool cable, int32_t id, int32_t field, float& out) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return false;
    if (cable) {
        for (const auto& l : t->cvLinks)
            if (l.number == id) {
                out = l.depth.load(kOrder);
                return true;
            }
        return false;
    }
    const auto* m = modulatorPtr(*t, id);
    if (!m || modulatorInput(*m, field)) return false; // an input is a connection, with its own undo step
    out = m->get(static_cast<ModField>(field));
    return true;
}

bool AutomationOps::setInnerValue(int32_t trackId, bool cable, int32_t id, int32_t field, float value) {
    const auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return false;
    if (cable) {
        for (const auto& l : t->cvLinks)
            if (l.number == id) {
                l.depth.store(value, kOrder);
                return true;
            }
        return false;
    }
    const auto* m = modulatorPtr(*t, id);
    if (!m) return false;
    m->set(static_cast<ModField>(field), value);
    return true;
}

} // namespace nota::detail
