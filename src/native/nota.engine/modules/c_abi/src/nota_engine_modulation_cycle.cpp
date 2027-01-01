// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// C ABI: shapes, curves, wavetables and live values of modulation (specs/170).

#include "nota/engine/MidiRouting.h"
#include "nota/engine/Modulation.h"
#include "nota/engine/ModulationTypes.h"
#include "nota/engine/Track.h"
#include "nota/nota_engine.h"
#include "nota_engine_internal.h"

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <iterator>
#include <span>
#include <string>
#include <utility>

namespace {

using nota::c_abi::ceng;
using nota::c_abi::eng;
using nota::c_abi::trackHandle;

static_assert(NOTA_MOD_POINTS == nota::engine::kModShapePoints && NOTA_MOD_WARPS == nota::engine::kModWarps &&
              NOTA_MOD_STEPS == nota::engine::kModSteps && NOTA_CV_CURVE_POINTS == nota::engine::kCvCurvePoints);

nota::Engine::Modulator modulator(const NotaEngine* e, int32_t track, int32_t id) {
    return trackHandle(ceng(e), track).modulator(id);
}
nota::Engine::Modulator modulator(NotaEngine* e, int32_t track, int32_t id) {
    return trackHandle(eng(e), track).modulator(id);
}

nota::engine::CvRouteSpec target(const NotaCvRoute& r) {
    return {.target_kind = r.target_kind,
        .target_track = r.target_track,
        .target_device = r.target_device,
        .target_chain = r.target_chain,
        .target_slot = r.target_slot,
        .target_param = r.target_param};
}

} // namespace

extern "C" {

int32_t nota_track_modulator_shape(const NotaEngine* e, int32_t track_id, int32_t mod_id, NotaModulatorShape* out) {
    nota::engine::ModulatorShape s;
    if (!e || !out || !modulator(e, track_id, mod_id).shape(s)) return 0;
    out->point_count = s.pointCount;
    out->warp_count = s.warpCount;
    std::copy(s.x.begin(), s.x.end(), out->x);
    std::copy(s.y.begin(), s.y.end(), out->y);
    std::copy(s.warps.begin(), s.warps.end(), out->warps);
    std::copy(s.amounts.begin(), s.amounts.end(), out->amounts);
    std::copy(s.steps.begin(), s.steps.end(), out->steps);
    return 1;
}

int32_t nota_track_modulator_set_shape(
    NotaEngine* e, int32_t track_id, int32_t mod_id, const NotaModulatorShape* shape, const int32_t* warps_from) {
    if (!e || !shape || shape->warp_count < 0 || shape->warp_count > NOTA_MOD_WARPS) return 0;
    nota::engine::ModulatorShape s;
    s.pointCount = shape->point_count;
    s.warpCount = shape->warp_count;
    std::copy(std::begin(shape->x), std::end(shape->x), s.x.begin());
    std::copy(std::begin(shape->y), std::end(shape->y), s.y.begin());
    std::copy(std::begin(shape->warps), std::end(shape->warps), s.warps.begin());
    std::copy(std::begin(shape->amounts), std::end(shape->amounts), s.amounts.begin());
    std::copy(std::begin(shape->steps), std::end(shape->steps), s.steps.begin());
    const std::span<const int32_t> from{warps_from, warps_from ? static_cast<size_t>(shape->warp_count) : size_t{0}};
    return modulator(e, track_id, mod_id).setShape(s, from) ? 1 : 0;
}

int32_t nota_track_replace_modulator(NotaEngine* e, int32_t track_id, int32_t mod_id, int32_t kind) {
    return e ? modulator(e, track_id, mod_id).replace(kind) : -1;
}

int32_t nota_track_modulator_preview(
    const NotaEngine* e, int32_t track_id, int32_t mod_id, int32_t warps, float* out, int32_t cap) {
    return e && out && cap > 0 ? modulator(e, track_id, mod_id).preview(warps, {out, static_cast<size_t>(cap)}) : 0;
}

double nota_track_modulator_cycle(const NotaEngine* e, int32_t track_id, int32_t mod_id) {
    return e ? modulator(e, track_id, mod_id).place() : 0.0;
}

float nota_track_modulator_live(const NotaEngine* e, int32_t track_id, int32_t mod_id, int32_t field) {
    return e ? modulator(e, track_id, mod_id).live(field) : 0.0f;
}

int32_t nota_routing_restore_numbered_cv(
    NotaEngine* e, int32_t owner, const NotaCvRoute* r, float base, int32_t number) {
    if (!e || !r) return 0;
    nota::engine::CvRouteSpec route = target(*r);
    route.source_kind = r->source_kind;
    route.source_mod = r->source_mod;
    route.source_device = r->source_device;
    route.source_chain = r->source_chain;
    route.source_slot = r->source_slot;
    route.source_param = r->source_param;
    route.depth = r->depth;
    route.mode = r->mode;
    return eng(e).midiRouting().restoreCv(owner, route, base, number) ? 1 : 0;
}

int32_t nota_routing_cv_curve(const NotaEngine* e, int32_t owner, uint64_t id, NotaCvCurve* out) {
    nota::engine::CvCurve c;
    if (!e || !out || !ceng(e).midiRouting().cvCurve(owner, id, c)) return 0;
    out->kind = c.kind;
    out->point_count = c.pointCount;
    std::copy(c.x.begin(), c.x.end(), out->x);
    std::copy(c.y.begin(), c.y.end(), out->y);
    return 1;
}

int32_t nota_routing_set_cv_curve(NotaEngine* e, int32_t owner, uint64_t id, const NotaCvCurve* curve) {
    if (!e || !curve) return 0;
    nota::engine::CvCurve c{.kind = curve->kind, .pointCount = curve->point_count};
    std::copy(std::begin(curve->x), std::end(curve->x), c.x.begin());
    std::copy(std::begin(curve->y), std::end(curve->y), c.y.begin());
    return eng(e).midiRouting().setCvCurve(owner, id, c) ? 1 : 0;
}

int32_t nota_routing_cv_live(const NotaEngine* e, int32_t owner, uint64_t id, NotaCvLive* out) {
    nota::engine::CvLive live;
    if (!e || !out || !ceng(e).midiRouting().cvLive(owner, id, live)) return 0;
    *out = {live.depth, live.source, live.low, live.high};
    return 1;
}

int32_t nota_routing_cv_target(const NotaEngine* e, int32_t owner, const NotaCvRoute* route, NotaCvTargetState* out) {
    nota::engine::CvTargetState s;
    if (!e || !route || !out || !ceng(e).midiRouting().cvTarget(owner, target(*route), s)) return 0;
    *out = {s.base, s.low, s.high, s.live, s.sources};
    return 1;
}

int32_t nota_routing_clear_cv_target(NotaEngine* e, int32_t owner, const NotaCvRoute* route) {
    return e && route ? eng(e).midiRouting().clearCvTarget(owner, target(*route)) : 0;
}

int32_t nota_track_modulator_set_table(NotaEngine* e, int32_t track_id, int32_t mod_id, const NotaAuroraTable* table,
    int32_t bank, const char* missing_name) {
    if (!e) return 0;
    nota::engine::ModulatorTable t{table ? table->table : nullptr, bank, missing_name ? missing_name : ""};
    return modulator(e, track_id, mod_id).setTable(std::move(t)) ? 1 : 0;
}

int32_t nota_track_modulator_table_info(
    const NotaEngine* e, int32_t track_id, int32_t mod_id, NotaAuroraTableInfo* out) {
    if (out) *out = {};
    nota::engine::ModulatorTable t;
    if (!e || !out || !modulator(e, track_id, mod_id).table(t)) return -1;
    nota::c_abi::fillAuroraInfo(t.table.get(), out);
    out->use_custom = t.table && t.bank < 0 ? 1 : 0;
    if (!t.table && !t.missing.empty()) {
        out->missing = 1;
        const size_t n = std::min(t.missing.size(), sizeof(out->name) - 1);
        std::memcpy(out->name, t.missing.data(), n);
        out->name[n] = '\0';
    }
    return t.bank;
}

int64_t nota_track_modulator_table_read(
    const NotaEngine* e, int32_t track_id, int32_t mod_id, float* out, int64_t cap) {
    nota::engine::ModulatorTable t;
    if (!e || !modulator(e, track_id, mod_id).table(t) || !t.table) return 0;
    const auto& frames = t.table->level[0];
    const auto n = static_cast<int64_t>(frames.size());
    if (!out) return n;
    const int64_t count = std::clamp<int64_t>(cap, 0, n);
    std::copy_n(frames.begin(), count, out);
    return count;
}

} // extern "C"
