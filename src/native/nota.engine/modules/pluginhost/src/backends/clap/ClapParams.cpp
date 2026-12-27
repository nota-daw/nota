// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapPluginInstance.h"

#include <clap/clap.h>

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::pluginhost::detail::clap {

double ClapParameter::plain(float v) const {
    const double scaled = low + std::clamp(v, 0.f, 1.f) * (high - low);
    return stepped ? std::clamp(std::round(scaled), low, high) : scaled;
}

float ClapParameter::normalized(double v) const {
    return high > low && std::isfinite(v) ? static_cast<float>(std::clamp((v - low) / (high - low), 0., 1.)) : 0.f;
}

void ClapPluginInstance::scanParams() {
    if (!controls_ || !controls_->count || !controls_->get_info || !controls_->get_value || !controls_->flush) {
        controls_ = nullptr;
        return;
    }
    const uint32_t count = std::min(controls_->count(plugin_.get()), 65536u);
    // Keep a slot for a vanished ID so a live lane can never target its replacement.
    for (auto& slot : params_) slot->enabled = false;
    for (uint32_t i = 0; i < count; ++i) {
        clap_param_info_t info{};
        if (!controls_->get_info(plugin_.get(), i, &info) || info.id == CLAP_INVALID_ID ||
            (info.flags & (CLAP_PARAM_IS_HIDDEN | CLAP_PARAM_IS_READONLY)) ||
            !(info.flags & CLAP_PARAM_IS_AUTOMATABLE) || !(info.min_value < info.max_value) ||
            !std::isfinite(info.max_value - info.min_value) || !std::isfinite(info.default_value))
            continue;
        const auto it = std::lower_bound(byId_.begin(), byId_.end(), std::pair{info.id, -1});
        ClapParameter* item = nullptr;
        if (it != byId_.end() && it->first == info.id) item = params_[static_cast<size_t>(it->second)].get();
        else {
            if (params_.size() >= 65536) continue;
            byId_.insert(it, {info.id, static_cast<int32_t>(params_.size())});
            item = params_.emplace_back(std::make_unique<ClapParameter>()).get();
        }
        item->id = info.id;
        item->enabled = true;
        info.name[sizeof(info.name) - 1] = 0;
        item->name = info.name;
        item->low = info.min_value;
        item->high = info.max_value;
        item->initial = info.default_value;
        item->stepped = (info.flags & CLAP_PARAM_IS_STEPPED) != 0;
    }
    parameterCount_.store(static_cast<int32_t>(params_.size()), std::memory_order_release);
    refreshValues();
}

void ClapPluginInstance::refreshValues() {
    for (auto& p : params_) {
        if (!p->enabled || p->pending.load()) continue;
        double value = p->initial;
        if (!controls_->get_value(plugin_.get(), p->id, &value)) value = p->initial;
        p->value.store(p->normalized(value));
    }
}

std::string ClapPluginInstance::paramId(int32_t i) const {
    auto* p = param(i);
    return p && p->enabled ? std::to_string(p->id) : "";
}

std::string ClapPluginInstance::paramName(int32_t i) const {
    auto* p = param(i);
    return p && p->enabled ? p->name : "";
}

float ClapPluginInstance::paramDefault(int32_t i) const {
    auto* p = param(i);
    return p && p->enabled ? p->normalized(p->initial) : 0;
}

int32_t ClapPluginInstance::paramIndexOfId(const std::string& id) const {
    if (id.empty()) return -1;
    for (int32_t i = 0; i < paramCount(); ++i) {
        if (paramId(i) == id) return i;
    }
    return -1;
}

std::string ClapPluginInstance::paramText(int32_t i) const {
    auto* p = param(i);
    if (!p || !p->enabled) return {};
    const double v = p->plain(p->value.load());
    char text[256]{};
    if (controls_->value_to_text && controls_->value_to_text(plugin_.get(), p->id, v, text, sizeof(text) - 1))
        return text;
    return std::to_string(v);
}

float ClapPluginInstance::paramGet(int32_t i) const {
    const ParameterAccess access(*this);
    if (suspended_.load()) return 0.0f;
    auto* p = param(i);
    return p && p->enabled ? p->value.load() : 0;
}

void ClapPluginInstance::paramSet(int32_t i, float value) {
    const ParameterAccess access(*this);
    if (suspended_.load()) return;
    auto* p = param(i);
    if (!p || !p->enabled || !std::isfinite(value)) return;
    p->value = p->normalized(p->plain(value));
    p->pending = true;
    dirty_ = true;
}

void ClapPluginInstance::beginEvents() {
    used_ = 0;
    flushRequested_ = false;
    if (!dirty_.exchange(false)) return;
    for (auto& p : params_) {
        if (!p->pending.load(std::memory_order_relaxed) || !p->pending.exchange(false) || !p->enabled) continue;
        auto& e = events_[used_++].param;
        e = {{sizeof e, 0, CLAP_CORE_EVENT_SPACE_ID, CLAP_EVENT_PARAM_VALUE, 0}, p->id, nullptr, -1, -1, -1, -1,
            p->plain(p->value.load())};
    }
}

void ClapPluginInstance::flushParams() {
    const AudioThreadScope audio(active_ ? this : nullptr);
    frames_ = 1;
    beginEvents();
    // Preserve a wake request when delivering host edits through an idle flush.
    if (used_ > 0) wakePending_ = true;
    if (controls_) controls_->flush(plugin_.get(), &incoming_, &outgoing_);
}

bool ClapPluginInstance::receive(const clap_event_header_t* e) {
    if (!e || e->size < sizeof(*e) || e->space_id != CLAP_CORE_EVENT_SPACE_ID || e->time >= frames_) return false;
    clap_id id;
    const clap_event_param_value_t* value = nullptr;
    if (e->type == CLAP_EVENT_PARAM_VALUE && e->size >= sizeof(clap_event_param_value_t)) {
        value = reinterpret_cast<const clap_event_param_value_t*>(e);
        if (value->note_id != -1 || value->channel != -1 || value->key != -1 || !std::isfinite(value->value))
            return false;
        id = value->param_id;
    } else if ((e->type == CLAP_EVENT_PARAM_GESTURE_BEGIN || e->type == CLAP_EVENT_PARAM_GESTURE_END) &&
               e->size >= sizeof(clap_event_param_gesture_t)) {
        id = reinterpret_cast<const clap_event_param_gesture_t*>(e)->param_id;
    } else
        return e->type == CLAP_EVENT_NOTE_END;
    const auto it = std::lower_bound(byId_.begin(), byId_.end(), std::pair{id, -1});
    if (it == byId_.end() || it->first != id) return false;
    auto* p = param(it->second);
    if (!p || !p->enabled) return false;
    float normalized = p->value.load();
    if (value) {
        normalized = p->normalized(value->value);
        if (normalized == p->value.load()) return true;
    }
    if (!(e->flags & CLAP_EVENT_DONT_RECORD) && !edits_.push({it->second, normalized, e->type})) return false;
    if (value) p->value.store(normalized);
    return true;
}

} // namespace nota::pluginhost::detail::clap
