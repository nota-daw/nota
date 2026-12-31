// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/PluginDescriptor.h"
#include "backends/clap/ClapModule.h"
#include "backends/clap/ClapPluginInstance.h"

#include <clap/clap.h>

#include <algorithm>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <string_view>
#include <thread>
#include <utility>

namespace nota::plugins::detail::clap {

using Host = const clap_host_t*;

ClapPluginInstance::ClapPluginInstance(plugins::PluginDescriptor descriptor) : desc_(std::move(descriptor)) {
    host_ = {CLAP_VERSION, this, "Nota", "Nota", "https://github.com/nota-daw/nota", NOTA_VERSION_STRING, hostExtension,
        [](Host h) { from(h).restartRequested_ = true; }, [](Host h) { from(h).processRequested_ = true; },
        [](Host h) { from(h).callbackRequested_ = true; }};
    incoming_ = {this,
        [](const clap_input_events_t* list) { return static_cast<ClapPluginInstance*>(list->ctx)->used_; },
        [](const clap_input_events_t* list, uint32_t i) -> const clap_event_header_t* {
            auto& s = *static_cast<ClapPluginInstance*>(list->ctx);
            return i < s.used_ ? reinterpret_cast<const clap_event_header_t*>(&s.events_[i]) : nullptr;
        }};
    outgoing_ = {this, [](const clap_output_events_t* list, const clap_event_header_t* e) {
                     return static_cast<ClapPluginInstance*>(list->ctx)->receive(e);
                 }};
}

ClapPluginInstance::~ClapPluginInstance() {
    registration_->target = nullptr;
    editor_.close();
    release();
    plugin_.reset();
}

bool ClapPluginInstance::init(std::shared_ptr<ClapModule> module, std::string& error) {
    if (!module) return false;
    module_ = std::move(module);
    auto* factory = module_->factory;
    const char* id = desc_.identifier.c_str() + plugins::kClapIdentifierPrefix.size();
    plugin_.reset(factory->create_plugin(factory, &host_, id));
    const auto* p = plugin_.get();
    if (!p || !validDescriptor(p->desc) || std::string_view(p->desc->id) != id || !p->init || !p->destroy ||
        !p->activate || !p->deactivate || !p->start_processing || !p->stop_processing || !p->process ||
        !p->get_extension || !p->init(p)) {
        error = "Failed to initialize " + desc_.identifier;
        return false;
    }
    if (!inputs_.read(p, true) || !outputs_.read(p, false) || (!desc_.isInstrument && !inputs_.main)) {
        error = "Unsupported CLAP audio layout";
        return false;
    }
    controls_ = extension<clap_plugin_params_t>(CLAP_EXT_PARAMS);
    scanParams();
    events_.resize(noteCapacity + params_.size());
    editor_.init(p);
    registration_->target = this;
    return true;
}

void ClapPluginInstance::readTiming() {
    auto* p = plugin_.get();
    auto* latency = extension<clap_plugin_latency_t>(CLAP_EXT_LATENCY);
    latency_ = latency && latency->get ? static_cast<int32_t>(std::min(latency->get(p), 0x3fffffffu)) : 0;
    auto* tail = extension<clap_plugin_tail_t>(CLAP_EXT_TAIL);
    const auto frames = tail && tail->get ? tail->get(p) : 0;
    tail_ = frames >= 0x7fffffffu ? 1.0e12 : static_cast<double>(frames) / rate_;
}

bool ClapPluginInstance::activate() {
    auto* p = plugin_.get();
    port_ = -1;
    if (const auto* ext = extension<clap_plugin_note_ports_t>(CLAP_EXT_NOTE_PORTS); ext && ext->count && ext->get) {
        const uint32_t count = std::min(ext->count(p, true), 32768u);
        for (uint32_t i = 0; i < count; ++i) {
            clap_note_port_info_t info{};
            if (!ext->get(p, i, true, &info)) continue;
            const bool useMidi = (info.supported_dialects & CLAP_NOTE_DIALECT_MIDI) != 0;
            if (!useMidi && !(info.supported_dialects & CLAP_NOTE_DIALECT_CLAP)) continue;
            midi_ = useMidi;
            port_ = static_cast<int16_t>(i);
            break;
        }
    }
    if (desc_.isInstrument && port_ < 0) return false;
    if (const auto* render = extension<clap_plugin_render_t>(CLAP_EXT_RENDER); render && render->set) {
        const bool hard = render->has_hard_realtime_requirement && render->has_hard_realtime_requirement(p);
        render->set(p, offline_.load(std::memory_order_acquire) && !hard ? CLAP_RENDER_OFFLINE : CLAP_RENDER_REALTIME);
    }
    in_.allocate(inputs_, maxFrames_);
    out_.allocate(outputs_, maxFrames_);
    events_.resize(noteCapacity + params_.size());
    sleeping_ = false;
    if (!p->activate(p, rate_, 1, static_cast<uint32_t>(maxFrames_))) return false;
    readTiming();
    active_ = true;
    return true;
}

void ClapPluginInstance::deactivate() {
    if (started_) {
        const AudioThreadScope audio(this);
        plugin_->stop_processing(plugin_.get());
        started_ = false;
    }
    if (active_.exchange(false)) plugin_->deactivate(plugin_.get());
}

bool ClapPluginInstance::prepare(double rate, int32_t frames) {
    if (!(rate > 0) || frames <= 0 || frames > 65536) return false;
    const ControlScope guard(*this);
    deactivate();
    rate_ = rate;
    maxFrames_ = frames;
    return activate();
}

void ClapPluginInstance::release() {
    const ControlScope guard(*this);
    deactivate();
}

void ClapPluginInstance::setNonRealtime(bool mode, bool reprepare) {
    if (offline_.exchange(mode, std::memory_order_acq_rel) == mode) return;
    if (!active_ || !reprepare) return;
    if (std::this_thread::get_id() == registration_->owner) prepare(rate_, maxFrames_);
    else
        restartRequested_ = true;
}

bool ClapPluginInstance::service() {
    const auto prior = latencySamples();
    const auto priorTail = tailSeconds();
    const auto priorParams = paramCount();
    if (callbackRequested_.exchange(false) && plugin_->on_main_thread) plugin_->on_main_thread(plugin_.get());
    if (failed_.exchange(false)) {
        release();
        latency_ = 0;
    }
    if (restartRequested_.exchange(false) && active_) {
        const ControlScope guard(*this);
        deactivate();
        latency_ = 0;
        ClapPorts in, out;
        if (in.read(plugin_.get(), true) && out.read(plugin_.get(), false) && in.main == inputs_.main &&
            out.main == outputs_.main) {
            inputs_ = in;
            outputs_ = out;
            scanParams();
            if (activate()) processRequested_ = true;
        }
    }
    if (timingChanged_.exchange(false) && active_) readTiming();
    if (listener_ && paramCount() > priorParams) listener_->onParametersChanged(paramCount());
    if (listener_ && tailSeconds() != priorTail) listener_->onTimingChanged();
    if (rescanRequested_.exchange(false)) refreshValues();

    // During playback the next process call delivers edits at its own boundary.
    // Only borrow the audio role for a flush when the renderer has gone idle.
    const auto rendered = renderedBlocks_.load(std::memory_order_relaxed);
    const bool idle = rendered == servicedBlocks_;
    servicedBlocks_ = rendered;
    if (idle && (flushRequested_.load() || dirty_.load()) && !busy_.test_and_set()) {
        flushParams();
        busy_.clear();
    }
    if (processRequested_.exchange(false)) {
        wakePending_ = true;
        if (listener_) listener_->onProcessRequested();
    }

    ParameterEdit e{};
    while (edits_.pop(e)) {
        if (listener_) {
            if (e.type == CLAP_EVENT_PARAM_GESTURE_BEGIN) listener_->onGestureBegin(e.index);
            else if (e.type == CLAP_EVENT_PARAM_GESTURE_END)
                listener_->onGestureEnd(e.index);
            else
                listener_->onParameterChanged(e.index, e.value);
        }
    }
    if (listener_ && editor_.showRequested.exchange(false)) listener_->onEditorRequested();
    editor_.tick();
    return prior != latencySamples();
}

} // namespace nota::plugins::detail::clap
