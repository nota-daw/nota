// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Lv2Model.h"
#include "backends/lv2/Lv2Messages.h"
#include "nota/plugins/PluginDescriptor.h"
#include "backends/lv2/Lv2PluginInstance.h"

#include "backends/lv2/Lv2Urids.h"

#include <vector>
#include <thread>
#include <string>
#include <mutex>
#include <memory>
#include <cstdint>
#include <atomic>
#include <lv2/atom/atom.h>
#include <lv2/buf-size/buf-size.h>
#include <lv2/parameters/parameters.h>
#include <lv2/port-props/port-props.h>

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <utility>

namespace nota::plugins::detail::lv2 {
namespace {

constexpr int32_t kAtomBytes = 131072; // room for the 4096 MIDI events a block can carry
constexpr const char* kStateUri = "urn:nota:state";

} // namespace

float Lv2Parameter::settle(float v) const {
    v = std::clamp(v, low, high);
    if (!choices.empty()) {
        const auto above = std::lower_bound(choices.begin(), choices.end(), v);
        if (above == choices.begin()) return choices.front();
        if (above == choices.end()) return choices.back();
        return v - *(above - 1) < *above - v ? *(above - 1) : *above;
    }
    if (!stepped) return v;
    const float unit = scale.load(std::memory_order_relaxed);
    return std::clamp(std::round(v * unit) / unit, low, high);
}

float Lv2Parameter::fromNormalized(float v) const {
    v = std::clamp(v, 0.0f, 1.0f);
    return settle(logarithmic ? low * std::pow(high / low, v) : low + v * (high - low));
}

float Lv2Parameter::normalized(float v) const {
    if (!(high > low)) return 0.0f;
    v = std::clamp(v, low, high);
    const float out = logarithmic ? std::log(v / low) / std::log(high / low) : (v - low) / (high - low);
    return std::clamp(out, 0.0f, 1.0f);
}

Lv2PluginInstance::Lv2PluginInstance(plugins::PluginDescriptor descriptor) : desc_(std::move(descriptor)) {
    auto& u = Urids::instance();
    lv2_atom_forge_init(&forge_, &u.mapFeature);
    urid_ = {u.map(LV2_ATOM__Chunk), u.map(LV2_ATOM__Sequence), u.map(LV2_ATOM__Float), u.map(LV2_ATOM__Int),
        u.map(LV2_ATOM__eventTransfer), u.map(LV2_MIDI__MidiEvent), u.map(LV2_TIME__Position), u.map(LV2_TIME__frame),
        u.map(LV2_TIME__speed), u.map(LV2_TIME__bar), u.map(LV2_TIME__barBeat), u.map(LV2_TIME__beatUnit),
        u.map(LV2_TIME__beatsPerBar), u.map(LV2_TIME__beatsPerMinute), u.map(LV2_BUF_SIZE__minBlockLength),
        u.map(LV2_BUF_SIZE__maxBlockLength), u.map(LV2_BUF_SIZE__nominalBlockLength), u.map(LV2_BUF_SIZE__sequenceSize),
        u.map(LV2_PARAMETERS__sampleRate)};
}

Lv2PluginInstance::~Lv2PluginInstance() {
    registration_->target = nullptr;
    editor_.close();
    destroyInstance();
}

bool Lv2PluginInstance::init(double sampleRate, int32_t maxBlockSize, std::string& error) {
    world_ = lv2model::loadBundle(desc_.fileOrIdentifier);
    if (!world_ || !desc_.identifier.starts_with(lv2model::kIdentifierPrefix)) {
        error = "Cannot read LV2 bundle " + desc_.fileOrIdentifier;
        return false;
    }
    const auto id = lv2model::uri(world_.get(), desc_.identifier.c_str() + lv2model::kIdentifierPrefix.size());
    plugin_ = id ? lilv_plugins_get_by_uri(lilv_world_get_all_plugins(world_.get()), id.get()) : nullptr;
    bool instrument = false;
    if (!plugin_ || !lv2model::hostable(world_.get(), plugin_, ports_, instrument)) {
        error = "Unsupported or missing LV2 plug-in " + desc_.identifier;
        return false;
    }
    rate_ = sampleRate > 0 ? sampleRate : 44100;
    buildParameters();
    editor_.discover(world_.get(), plugin_);
    maxFrames_ = std::clamp(maxBlockSize, 1, 65536);
    if (!instantiate(error)) return false;
    registration_->target = this;
    return true;
}

void Lv2PluginInstance::buildParameters() {
    LilvWorld* w = world_.get();
    const auto node = [w](const char* text) { return lv2model::uri(w, text); };
    const auto integer = node(LV2_CORE__integer);
    const auto toggled = node(LV2_CORE__toggled);
    const auto enumeration = node(LV2_CORE__enumeration);
    const auto logarithmic = node(LV2_PORT_PROPS__logarithmic);
    const auto sampleRate = node(LV2_CORE__sampleRate);
    const auto reportsLatency = node(LV2_CORE__reportsLatency);
    const auto designation = node(LV2_CORE__designation);
    const auto latency = node(LV2_CORE__latency);
    const auto freeWheeling = node(LV2_CORE__freeWheeling);
    const auto enabled = node(LV2_CORE__enabled);

    const auto count = static_cast<uint32_t>(ports_.list.size());
    symbols_.resize(count);
    paramByPort_.assign(count, -1);
    controls_.assign(count, 0.0f);
    outputs_ = std::make_unique<std::atomic<float>[]>(count);
    for (uint32_t i = 0; i < count; ++i) {
        const LilvPort* port = lilv_plugin_get_port_by_index(plugin_, i);
        symbols_[i] = lilv_node_as_string(lilv_port_get_symbol(plugin_, port));
        const auto& info = ports_.list[i];
        if (info.kind == lv2model::PortKind::AtomIn) {
            if (info.midi && midiPort_ < 0) midiPort_ = static_cast<int32_t>(i);
            if (info.position && positionPort_ < 0) positionPort_ = static_cast<int32_t>(i);
        }
        const bool input = info.kind == lv2model::PortKind::ControlIn;
        if (!input && info.kind != lv2model::PortKind::ControlOut) continue;

        const lv2model::Node role(lilv_port_get(plugin_, port, designation.get()));
        const auto is = [&](const lv2model::Node& wanted) {
            return role && lilv_node_equals(role.get(), wanted.get());
        };
        if (!input) {
            if (lilv_port_has_property(plugin_, port, reportsLatency.get()) || is(latency))
                latencyPort_ = static_cast<int32_t>(i);
            continue;
        }

        LilvNode* rawDefault = nullptr;
        LilvNode* rawLow = nullptr;
        LilvNode* rawHigh = nullptr;
        lilv_port_get_range(plugin_, port, &rawDefault, &rawLow, &rawHigh);
        const lv2model::Node def(rawDefault), low(rawLow), high(rawHigh);
        const auto number = [](const lv2model::Node& n, float fallback) {
            const float v = n ? lilv_node_as_float(n.get()) : fallback;
            return std::isfinite(v) ? v : fallback;
        };
        auto p = std::make_unique<Lv2Parameter>();
        p->port = i;
        p->symbol = symbols_[i];
        const lv2model::Node label(lilv_port_get_name(plugin_, port));
        p->name = label ? lilv_node_as_string(label.get()) : p->symbol;
        p->low = number(low, 0.0f);
        p->high = number(high, 1.0f);
        const bool enumerated = lilv_port_has_property(plugin_, port, enumeration.get());
        if (enumerated) {
            if (LilvScalePoints* points = lilv_port_get_scale_points(plugin_, port)) {
                LILV_FOREACH(scale_points, it, points) {
                    const LilvNode* value = lilv_scale_point_get_value(lilv_scale_points_get(points, it));
                    const float v = value ? lilv_node_as_float(value) : NAN;
                    if (std::isfinite(v)) p->choices.push_back(v);
                }
                lilv_scale_points_free(points);
            }
            std::sort(p->choices.begin(), p->choices.end());
            p->choices.erase(std::unique(p->choices.begin(), p->choices.end()), p->choices.end());
            if (!p->choices.empty()) {
                // The choices are the range, whatever bounds the port declares.
                p->low = p->choices.front();
                p->high = p->choices.back();
            }
        }
        if (p->high < p->low) std::swap(p->low, p->high);
        p->initial = p->settle(number(def, p->low));
        controls_[i] = p->initial;
        if (is(freeWheeling)) {
            freeWheelPort_ = static_cast<int32_t>(i);
            continue;
        }
        if (is(enabled)) {
            enabledPort_ = static_cast<int32_t>(i);
            controls_[i] = 1.0f;
            continue;
        }
        p->stepped = lilv_port_has_property(plugin_, port, integer.get()) ||
                     lilv_port_has_property(plugin_, port, toggled.get()) || enumerated;
        // Bounds and value are fractions of the sample rate, so automation keeps its place at any rate.
        p->ofSampleRate = lilv_port_has_property(plugin_, port, sampleRate.get());
        if (p->ofSampleRate) p->scale.store(static_cast<float>(rate_));
        p->initial = p->settle(p->initial);
        p->logarithmic = lilv_port_has_property(plugin_, port, logarithmic.get()) && p->low > 0.0f && p->high > p->low;
        p->value.store(p->initial);
        controls_[i] = p->plain();
        paramByPort_[i] = static_cast<int32_t>(params_.size());
        params_.push_back(std::move(p));
    }
}

void Lv2PluginInstance::applySampleRate() {
    for (const auto& p : params_) {
        if (p->ofSampleRate) p->scale.store(static_cast<float>(rate_));
        controls_[p->port] = p->plain();
    }
}

bool Lv2PluginInstance::instantiate(std::string& error) {
    applySampleRate();
    auto& u = Urids::instance();
    optionMaxBlock_ = maxFrames_;
    optionSequence_ = kAtomBytes;
    optionRate_ = static_cast<float>(rate_);
    const auto option = [](LV2_URID key, LV2_URID type, const void* value) {
        return LV2_Options_Option{LV2_OPTIONS_INSTANCE, 0, key, sizeof(int32_t), type, value};
    };
    options_ = {option(urid_.minBlock, urid_.atomInt, &optionMinBlock_),
        option(urid_.maxBlock, urid_.atomInt, &optionMaxBlock_),
        option(urid_.nominalBlock, urid_.atomInt, &optionMaxBlock_),
        option(urid_.sequenceSize, urid_.atomInt, &optionSequence_),
        option(urid_.sampleRate, urid_.atomFloat, &optionRate_), LV2_Options_Option{}};
    scheduleFeature_ = {this, [](LV2_Worker_Schedule_Handle h, uint32_t size, const void* data) {
                            return static_cast<Lv2PluginInstance*>(h)->schedule(size, data);
                        }};
    features_ = {LV2_Feature{LV2_URID__map, &u.mapFeature}, LV2_Feature{LV2_URID__unmap, &u.unmapFeature},
        LV2_Feature{LV2_OPTIONS__options, options_.data()}, LV2_Feature{LV2_BUF_SIZE__boundedBlockLength, nullptr},
        LV2_Feature{LV2_WORKER__schedule, &scheduleFeature_}, LV2_Feature{LV2_STATE__loadDefaultState, nullptr}};
    for (size_t i = 0; i < features_.size(); ++i) featureList_[i] = &features_[i];
    featureList_[features_.size()] = nullptr;

    instance_ = lilv_plugin_instantiate(plugin_, rate_, featureList_.data());
    if (!instance_) {
        error = "Failed to instantiate " + desc_.identifier;
        return false;
    }
    worker_ =
        static_cast<const LV2_Worker_Interface*>(lilv_instance_get_extension_data(instance_, LV2_WORKER__interface));
    if (worker_) startWorker();

    const auto count = static_cast<uint32_t>(ports_.list.size());
    audio_.assign(count, {});
    atoms_.assign(count, {});
    for (uint32_t i = 0; i < count; ++i) {
        using lv2model::PortKind;
        void* buffer = nullptr;
        switch (ports_.list[i].kind) {
        case PortKind::AudioIn:
        case PortKind::AudioOut:
        case PortKind::Cv:
            audio_[i].assign(static_cast<size_t>(maxFrames_), 0.0f);
            buffer = audio_[i].data();
            break;
        case PortKind::ControlIn:
        case PortKind::ControlOut: buffer = &controls_[i]; break;
        case PortKind::AtomIn:
        case PortKind::AtomOut:
            atoms_[i].assign(kAtomBytes / sizeof(uint64_t), 0);
            buffer = atoms_[i].data();
            break;
        case PortKind::Unused: break;
        }
        lilv_instance_connect_port(instance_, i, buffer);
    }

    // Every plug-in is offered loadDefaultState, so one that bundles a default state expects it before the
    // first run, whether it requires the feature or not.
    const auto defaultState = lv2model::uri(world_.get(), LV2_STATE__state);
    if (lilv_world_ask(world_.get(), lilv_plugin_get_uri(plugin_), defaultState.get(), nullptr)) {
        if (LilvState* state = lilv_state_new_from_world(world_.get(), &u.mapFeature, lilv_plugin_get_uri(plugin_))) {
            lilv_state_restore(state, instance_, nullptr, nullptr, 0, featureList_.data());
            if (!startedFromBundle_) restorePorts(state, /*bundled=*/true);
            lilv_state_free(state);
        }
    }
    startedFromBundle_ = true;
    applySampleRate(); // the connected ports follow the parameters
    lilv_instance_activate(instance_);
    active_ = true;
    return true;
}

void Lv2PluginInstance::destroyInstance() {
    stopWorker();
    if (!instance_) return;
    if (active_.exchange(false)) lilv_instance_deactivate(instance_);
    lilv_instance_free(instance_);
    instance_ = nullptr;
    worker_ = nullptr;
}

bool Lv2PluginInstance::prepare(double sampleRate, int32_t maxBlockSize) {
    if (!(sampleRate > 0) || maxBlockSize <= 0 || maxBlockSize > 65536) return false;
    const ControlScope guard(*this);
    if (instance_ && sampleRate == rate_ && maxBlockSize == maxFrames_) {
        if (!active_.exchange(true)) lilv_instance_activate(instance_);
        return true;
    }
    // LV2 fixes rate and block length at instantiation, so rebuild and carry the state across.
    std::vector<uint8_t> state;
    const bool saved = instance_ && captureState(state);
    // An editor may hold a pointer into the old instance, so it goes first and returns after.
    const bool reopen = editor_.suspend();
    destroyInstance();
    rate_ = sampleRate;
    maxFrames_ = maxBlockSize;
    std::string error;
    if (!instantiate(error)) return false;
    sentTransport_ = false;
    if (saved && !state.empty()) {
        const std::string text(state.begin(), state.end());
        if (LilvState* restored =
                lilv_state_new_from_string(world_.get(), &Urids::instance().mapFeature, text.c_str())) {
            lilv_state_restore(restored, instance_, nullptr, nullptr, 0, featureList_.data());
            lilv_state_free(restored);
        }
    }
    if (reopen) editor_.resume();
    return true;
}

void Lv2PluginInstance::release() {
    const ControlScope guard(*this);
    if (instance_ && active_.exchange(false)) lilv_instance_deactivate(instance_);
}

void Lv2PluginInstance::startWorker() {
    quit_ = false;
    thread_ = std::thread([this] {
        Message request;
        for (;;) {
            wake_.acquire();
            if (quit_) return;
            while (requests_.pop(request)) doWork(request);
        }
    });
}

void Lv2PluginInstance::stopWorker() {
    if (thread_.joinable()) {
        quit_ = true;
        wake_.release();
        thread_.join();
    }
    Message discard;
    while (requests_.pop(discard)) {}
    while (responses_.pop(discard)) {}
}

void Lv2PluginInstance::doWork(const Message& request) {
    const std::lock_guard<std::recursive_mutex> lock(workMutex_);
    if (!instance_ || !worker_ || !worker_->work) return;
    worker_->work(
        lilv_instance_get_handle(instance_),
        [](LV2_Worker_Respond_Handle h, uint32_t size, const void* data) {
            Message response;
            if (!response.assign(0, data, size) || !static_cast<Lv2PluginInstance*>(h)->responses_.push(response))
                return LV2_WORKER_ERR_NO_SPACE;
            return LV2_WORKER_SUCCESS;
        },
        this, request.size, request.data.data());
}

LV2_Worker_Status Lv2PluginInstance::schedule(uint32_t size, const void* data) {
    Message request;
    if (!request.assign(0, data, size)) return LV2_WORKER_ERR_NO_SPACE;
    // Offline renders must not depend on how fast another thread runs.
    if (offline_) {
        doWork(request);
        return LV2_WORKER_SUCCESS;
    }
    if (!requests_.push(request)) return LV2_WORKER_ERR_NO_SPACE;
    wake_.release();
    return LV2_WORKER_SUCCESS;
}

std::string Lv2PluginInstance::paramId(int32_t i) const {
    return i >= 0 && i < paramCount() ? params_[size_t(i)]->symbol : std::string();
}

std::string Lv2PluginInstance::paramName(int32_t i) const {
    return i >= 0 && i < paramCount() ? params_[size_t(i)]->name : std::string();
}

std::string Lv2PluginInstance::paramText(int32_t i) const {
    if (i < 0 || i >= paramCount()) return {};
    const auto& p = *params_[size_t(i)];
    char text[32];
    std::snprintf(text, sizeof text, p.stepped && p.choices.empty() ? "%.0f" : "%.3g", static_cast<double>(p.plain()));
    return text;
}

float Lv2PluginInstance::paramDefault(int32_t i) const {
    return i >= 0 && i < paramCount() ? params_[size_t(i)]->normalized(params_[size_t(i)]->initial) : 0.0f;
}

float Lv2PluginInstance::paramGet(int32_t i) const {
    return i >= 0 && i < paramCount() ? params_[size_t(i)]->normalized(params_[size_t(i)]->value.load()) : 0.0f;
}

void Lv2PluginInstance::paramSet(int32_t i, float v) {
    if (i < 0 || i >= paramCount() || !std::isfinite(v)) return;
    auto& p = *params_[size_t(i)];
    p.value.store(p.fromNormalized(v));
}

int32_t Lv2PluginInstance::paramIndexOfId(const std::string& id) const {
    for (size_t i = 0; i < params_.size(); ++i)
        if (params_[i]->symbol == id) return static_cast<int32_t>(i);
    return -1;
}

int32_t Lv2PluginInstance::paramOfPort(uint32_t port) const {
    return port < paramByPort_.size() ? paramByPort_[port] : -1;
}

int32_t Lv2PluginInstance::portIndex(const char* symbol) const {
    for (size_t i = 0; i < symbols_.size(); ++i)
        if (symbols_[i] == symbol) return static_cast<int32_t>(i);
    return -1;
}

bool Lv2PluginInstance::controlValue(uint32_t port, float& out) const {
    if (port >= ports_.list.size()) return false;
    if (const auto index = paramOfPort(port); index >= 0) out = params_[size_t(index)]->plain();
    else if (ports_.list[port].kind == lv2model::PortKind::ControlOut)
        out = outputs_[port].load(std::memory_order_relaxed);
    else
        return false;
    return true;
}

bool Lv2PluginInstance::captureState(std::vector<uint8_t>& out) const {
    out.clear();
    if (!instance_) return false;
    auto& u = Urids::instance();
    struct Values {
        const Lv2PluginInstance* self;
        float value = 0.0f;
        LV2_URID type;
    } values{this, 0.0f, urid_.atomFloat};
    const auto portValue = [](const char* symbol, void* user, uint32_t* size, uint32_t* type) -> const void* {
        auto& v = *static_cast<Values*>(user);
        const auto port = v.self->portIndex(symbol);
        if (port < 0 || v.self->paramOfPort(static_cast<uint32_t>(port)) < 0 ||
            !v.self->controlValue(static_cast<uint32_t>(port), v.value)) {
            *size = *type = 0;
            return nullptr;
        }
        *size = sizeof(float);
        *type = v.type;
        return &v.value;
    };
    LilvState* state = lilv_state_new_from_instance(plugin_, instance_, &u.mapFeature, nullptr, nullptr, nullptr,
        nullptr, portValue, &values, LV2_STATE_IS_POD | LV2_STATE_IS_PORTABLE, featureList_.data());
    if (!state) return false;
    char* text = lilv_state_to_string(world_.get(), &u.mapFeature, &u.unmapFeature, state, kStateUri, nullptr);
    lilv_state_free(state);
    if (!text) return false;
    out.assign(text, text + std::strlen(text));
    lilv_free(text);
    return true;
}

bool Lv2PluginInstance::tryGetState(std::vector<uint8_t>& out) const {
    return captureState(out);
}

std::vector<uint8_t> Lv2PluginInstance::getState() const {
    std::vector<uint8_t> out;
    (void)captureState(out);
    return out;
}

void Lv2PluginInstance::restorePorts(const LilvState* state, bool bundled) {
    struct Target {
        Lv2PluginInstance* self;
        bool bundled;
    } target{this, bundled};
    const auto setPort = [](const char* symbol, void* user, const void* value, uint32_t bytes, uint32_t type) {
        auto& [self, fromBundle] = *static_cast<Target*>(user);
        const auto index = self->paramIndexOfId(symbol);
        if (index < 0 || !value) return;
        float plain = 0.0f;
        if (type == self->urid_.atomFloat && bytes == sizeof(float)) plain = *static_cast<const float*>(value);
        else if (type == self->urid_.atomInt && bytes == sizeof(int32_t))
            plain = static_cast<float>(*static_cast<const int32_t*>(value));
        else
            return;
        auto& p = *self->params_[size_t(index)];
        // lilv gives a port without a value its lv2:default, which for a sample-rate port is a fraction.
        if (fromBundle && p.settle(plain) == p.initial) return;
        if (std::isfinite(plain)) p.value.store(p.fromPlain(plain));
    };
    lilv_state_emit_port_values(state, setPort, &target);
}

bool Lv2PluginInstance::restoreState(const uint8_t* data, int32_t size) {
    if (!instance_ || !data || size <= 0) return false;
    const std::string text(reinterpret_cast<const char*>(data), static_cast<size_t>(size));
    LilvState* state = lilv_state_new_from_string(world_.get(), &Urids::instance().mapFeature, text.c_str());
    if (!state) return false;
    const LilvNode* owner = lilv_state_get_plugin_uri(state);
    const bool ours = owner && lilv_node_equals(owner, lilv_plugin_get_uri(plugin_));
    if (ours) {
        const ControlScope guard(*this);
        const std::lock_guard<std::recursive_mutex> lock(workMutex_);
        lilv_state_restore(state, instance_, nullptr, nullptr, 0, featureList_.data());
        restorePorts(state, /*bundled=*/false);
    }
    lilv_state_free(state);
    return ours;
}

bool Lv2PluginInstance::service() {
    const int32_t latency = latency_.load();
    const bool changed = latency != reportedLatency_;
    reportedLatency_ = latency;
    return changed;
}

} // namespace nota::plugins::detail::lv2
