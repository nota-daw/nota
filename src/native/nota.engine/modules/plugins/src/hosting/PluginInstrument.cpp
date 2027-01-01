// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/IPluginLookup.h"
#include "nota/plugins/PluginDescriptor.h"
#include "hosting/PluginInstrument.h"

#include "hosting/PluginCommon.h"
#include "hosting/PluginEditorWindow.h"
#include "hosting/PluginLoader.h"
#include "nota/dsp/EditorPreview.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/MidiTypes.h"
#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/dsp/rt/MidiControllerTypes.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/math/StereoOps.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::plugins::detail {
namespace {

constexpr size_t kMidiReserve = 4096;

} // namespace

PluginInstrument::PluginInstrument(std::unique_ptr<IHostedPluginInstance> p, double sr, int32_t maxBlock,
    std::weak_ptr<const plugins::IPluginLookup> catalog, PluginHostBackendRegistry* registry)
    : PluginInstrument(plugins::PluginDescriptor{}, sr, maxBlock,
          registry != nullptr ? *registry : PluginHostBackendRegistry::instance(), std::move(catalog)) {
    if (p) attach(std::move(p));
}

PluginInstrument::PluginInstrument(const plugins::PluginDescriptor& desc, double sr, int32_t maxBlock,
    PluginHostBackendRegistry& registry, std::weak_ptr<const plugins::IPluginLookup> catalog,
    std::shared_ptr<PluginHostBackendRegistry> registryOwner)
    : desc_(desc), catalog_(std::move(catalog)), registryOwner_(std::move(registryOwner)), registry_(&registry),
      sr_(sr), maxBlock_(std::min(maxBlock, kPluginMaxBlock)) {
    pending_.reserve(kMidiReserve);
    piece_.reserve(kMidiReserve);
    name_ = desc.name;
    editor_.onNoteOn = [this](int32_t pitch, float vel) {
        guiNotes_.push({true, pitch, vel});
        gate_.wake();
    };
    editor_.onNoteOff = [this](int32_t pitch) {
        guiNotes_.push({false, pitch, 0.0f});
        gate_.wake();
    };
    editor_.onPreview = [this](
                            std::vector<uint8_t> jpeg) { editorPreview = dsp::EditorPreview::make(std::move(jpeg)); };
    editor_.onOpenChanged = [this](bool open) { gate_.setHoldAwake(open); };
    if (desc.name.empty() && desc.identifier.empty()) return;
    load_ = PluginLoader::instance().request(desc_, *registry_, [this](std::string& error) {
        if (isMissing(desc_)) { // installed and scanned since?
            const auto catalog = catalog_.lock();
            plugins::PluginDescriptor found;
            if (!catalog || !catalogDescriptionById(catalog, desc_.identifier, true, found)) return false;
            desc_ = std::move(found);
            if (const auto backend = registry_->findForPlugin(desc_)) backend->prepareOnMainThread();
        }
        auto inst = createHostedPluginInstance(*registry_, desc_, sr_, HostedProcessBuffer::framesPerCall, &error);
        return inst != nullptr && attach(std::move(inst));
    });
}

PluginInstrument::~PluginInstrument() {
    if (load_) PluginLoader::instance().cancel(load_);
    if (editor_.independent) editor_.close();
    if (plugin_) plugin_->setListener(nullptr);
}

bool PluginInstrument::attach(std::unique_ptr<IHostedPluginInstance> p) {
    if (!p || plugin_) return false;
    plugin_ = std::move(p);
    name_ = plugin_->name();
    plugin_->setNonRealtime(nonRealtime_.load(std::memory_order_acquire), /*reprepare=*/false);
    prepare(sr_);
    if (!plugin_->ready()) {
        plugin_.reset();
        return false;
    }
    if (!pendingState_.empty()) {
        if (!plugin_->restoreState(pendingState_.data(), static_cast<int32_t>(pendingState_.size()))) {
            plugin_.reset();
            return false;
        }
        std::vector<uint8_t>().swap(pendingState_);
        refreshGateConfig(sr_);
    }
    plugin_->setListener(this);
    parallelRender_.store(plugin_->isParallelRenderSafe(), std::memory_order_relaxed);
    live_.store(true, std::memory_order_release);
    return true;
}

int32_t PluginInstrument::pluginLoadState() const {
    if (live_.load(std::memory_order_acquire) && !plugin_->ready()) return static_cast<int32_t>(LoadState::Failed);
    if (!load_) return 0;
    if (!resident_ && load_->state() != LoadState::Failed) return static_cast<int32_t>(LoadState::Unloaded);
    return static_cast<int32_t>(load_->state());
}

// Only one loaded from the catalog can come back, so one handed a ready instance keeps it.
dsp::PluginResidency PluginInstrument::setPluginResident(bool resident) {
    if (!load_) return dsp::PluginResidency::Settled;
    // Detach only after the last render that could have seen the failed instance.
    if (retryPending_) {
        resident_ = resident;
        return dsp::PluginResidency::ReleaseDue;
    }
    if (resident != resident_) {
        resident_ = resident;
        if (!resident) {
            live_.store(false, std::memory_order_release);
            editor_.close();
            if (!plugin_) PluginLoader::instance().hold(load_);
        } else if (plugin_) {
            live_.store(true, std::memory_order_release);
            gate_.wake();
            return dsp::PluginResidency::Restored;
        } else {
            PluginLoader::instance().resume(load_);
        }
    }
    return !resident_ && plugin_ ? dsp::PluginResidency::ReleaseDue : dsp::PluginResidency::Settled;
}

bool PluginInstrument::releasePlugin() {
    if ((resident_ && !retryPending_) || !plugin_) return false;
    if (!tryGetState(pendingState_)) {
        retryPending_ = false;
        live_.store(resident_, std::memory_order_release);
        return false;
    }
    plugin_->setListener(nullptr);
    plugin_.reset();
    auto& loader = PluginLoader::instance();
    loader.hold(load_);
    retryPending_ = false;
    if (resident_) loader.resume(load_);
    return true;
}

int32_t PluginInstrument::pluginLoadReasonCode() const {
    return load_ ? static_cast<int32_t>(load_->reason()) : 0;
}

std::string PluginInstrument::pluginLoadReasonArg() const {
    return load_ ? load_->reasonArg() : std::string{};
}

void PluginInstrument::pluginLoadAction(int32_t action) {
    if (!load_) return;
    if (static_cast<LoadAction>(action) == LoadAction::TryAgain && plugin_ && !plugin_->ready()) {
        live_.store(false, std::memory_order_release);
        editor_.close();
        retryPending_ = true;
        return;
    }
    PluginLoader::instance().act(load_, static_cast<LoadAction>(action));
}

void PluginInstrument::setSampleRate(double sr) {
    sr_ = sr;
    if (plugin_) prepare(sr);
}

void PluginInstrument::setNonRealtime(bool nonRealtime, bool reprepare) {
    nonRealtime_.store(nonRealtime, std::memory_order_release);
    if (!live_.load(std::memory_order_acquire) || !plugin_) return;
    plugin_->setNonRealtime(nonRealtime, reprepare);
    if (reprepare) {
        processBuffer_.prepare(plugin_->paramCount());
        refreshGateConfig(sr_);
        gate_.wake();
    }
}

void PluginInstrument::pushMidiEvent(
    uint8_t status, uint8_t data1, uint8_t data2, uint8_t numBytes, int32_t offset) noexcept {
    appendMidiPreservingReleases(
        pending_, dsp::HostedMidiEvent{std::max(0, offset), numBytes, {status, data1, data2, 0}});
}

void PluginInstrument::trackNoteOn(uint8_t ch, int32_t pitch, float velocity) noexcept {
    if (velocity <= 0.0f) {
        trackNoteOff(ch, pitch);
        return;
    }
    if (ch >= 16 || pitch < 0 || pitch >= 128) return;
    if (chanNoteCounts_[ch][pitch] < 255) ++chanNoteCounts_[ch][pitch];
    if (noteCounts_[pitch] < 255 && noteCounts_[pitch]++ == 0) ++heldNotesCount_;
}

void PluginInstrument::trackNoteOff(uint8_t ch, int32_t pitch) noexcept {
    if (ch >= 16 || pitch < 0 || pitch >= 128) return;
    if (chanNoteCounts_[ch][pitch] > 0) --chanNoteCounts_[ch][pitch];
    if (noteCounts_[pitch] > 0 && --noteCounts_[pitch] == 0) --heldNotesCount_;
}

// Zero-based channels. An MPE voice owns a lower-zone member until release.
// Note-off addresses one output key. A pitch effect can map the original
// note to several different output keys, all sharing its expression.
int32_t PluginInstrument::routedChannel(int32_t pitch) const noexcept {
    if (!eventRoute.valid()) return -1;
    for (int32_t i = 0; i < 16; ++i) {
        const auto& v = voices_[static_cast<size_t>(i)];
        if (!v.sustained && v.pitch == pitch && v.route.noteId == eventRoute.noteId) return i;
    }
    return -1;
}

void PluginInstrument::sendBend(int32_t channel, dsp::NoteRoute route, float value) {
    const int32_t saved = eventChannel;
    eventChannel = channel + 1;
    const float wheel = std::clamp(value / static_cast<float>(route.range()), -1.0f, 1.0f);
    const int32_t cc = route.controller();
    if (cc < 0) controller(dsp::kCtlPitchWheel, wheel);
    else if (!dsp::ctlIsReserved(cc) && !dsp::ctlIsSwitch(cc))
        controller(cc, (wheel + 1.0f) * 0.5f);
    eventChannel = saved;
}

void PluginInstrument::releaseRoute(int32_t channel) {
    auto& voice = voices_[static_cast<size_t>(channel)];
    if (voice.pitch < 0) return;
    sendBend(channel, voice.route, 0.0f);
    const auto ch = static_cast<uint8_t>(channel);
    if (voice.pressure) pushMidiEvent(static_cast<uint8_t>(0xD0u | ch), 0, 0, 2, eventOffset);
    if (voice.slide) pushMidiEvent(static_cast<uint8_t>(0xB0u | ch), 74, 64, 3, eventOffset);
    voice = {};
}

void PluginInstrument::noteOn(int32_t pitch, float velocity) {
    uint8_t ch = static_cast<uint8_t>(chan() - 1);
    if (eventRoute.valid() && velocity > 0.0f) {
        int32_t member = eventRoute.channel() - 1;
        if (member < 0) {
            for (int32_t i = 1; i < 16; ++i)
                if (voices_[static_cast<size_t>(i)].pitch < 0) {
                    member = i;
                    break;
                }
        } else {
            // A conventional channel shares one pitch target. At the next attack
            // clear the previous key's expression without lifting its pedal.
            // A sustained MPE member stays reserved until pedal-up.
            const auto& previous = voices_[static_cast<size_t>(member)];
            if (previous.sustained && previous.route.channel() == eventRoute.channel()) releaseRoute(member);
        }
        // At capacity play straight on the master rather than stealing another note's bend.
        if (member >= 0 && voices_[static_cast<size_t>(member)].pitch < 0) {
            ch = static_cast<uint8_t>(member);
            usedChannels_ |= static_cast<uint16_t>(1u << ch);
            voices_[ch] = {eventRoute, pitch, false, false};
        }
    }
    const uint8_t note = static_cast<uint8_t>(std::clamp(pitch, 0, 127));
    pushMidiEvent(static_cast<uint8_t>(0x90u | ch), note, u7(velocity), 3, eventOffset);
    trackNoteOn(ch, pitch, velocity);
    gate_.wake();
}

void PluginInstrument::noteOff(int32_t pitch) {
    int32_t member = routedChannel(pitch);
    // A graph replacement or a removed MIDI source can synthesize a bare release.
    // Only fall back to the held route when there is no ordinary key of that pitch.
    if (member < 0 && eventChannel == 0 && pitch >= 0 && pitch < 128 && noteCounts_[pitch] > 0) {
        int32_t remaining = noteCounts_[pitch];
        for (int32_t i = 0; i < 16; ++i) {
            const auto& v = voices_[static_cast<size_t>(i)];
            if (!v.sustained && v.pitch == pitch && --remaining == 0) {
                member = i;
                break;
            }
        }
    }
    const uint8_t ch = static_cast<uint8_t>(member >= 0 ? member : chan() - 1);
    const uint8_t note = static_cast<uint8_t>(std::clamp(pitch, 0, 127));
    const auto bit = static_cast<uint16_t>(1u << ch);
    const bool sustained = (pedalChannels_ & (1u | bit)) != 0;
    if (member >= 0 && sustained) {
        auto& voice = voices_[ch];
        voice.sustained = true;
        // MPE receives the pedal on its master. A conventional receiver may
        // listen only on the selected channel, so send it before key-up.
        if (ch != 0 && voice.route.channel() && (pedalChannels_ & 1u)) {
            if (!((pedalChannels_ | mirroredPedals_) & bit))
                pushMidiEvent(static_cast<uint8_t>(0xB0u | ch), 64, 127, 3, eventOffset);
            mirroredPedals_ |= bit;
        }
    }
    pushMidiEvent(static_cast<uint8_t>(0x80u | ch), note, 0, 3, eventOffset);
    if (member >= 0 && !sustained) releaseRoute(member);
    trackNoteOff(ch, pitch);
    gate_.wake();
}

void PluginInstrument::allNotesOff() {
    const auto saved = eventChannel;
    for (int32_t i = 0; i < 16; ++i) {
        if (!(pedalChannels_ & (1u << i))) continue;
        eventChannel = i + 1;
        controller(dsp::kCtlSustain, 0.0f);
    }
    eventChannel = saved;
    for (uint8_t ch = 0; ch < 16; ++ch) {
        if (((usedChannels_ >> ch) & 1u) == 0u) continue;
        for (int32_t pitch = 0; pitch < 128; ++pitch) {
            for (uint8_t count = chanNoteCounts_[ch][pitch]; count > 0; --count) {
                pushMidiEvent(static_cast<uint8_t>(0x80u | ch), static_cast<uint8_t>(pitch), 0, 3, eventOffset);
            }
        }
        pushMidiEvent(static_cast<uint8_t>(0xB0u | ch), 123, 0, 3, eventOffset);
    }
    for (int32_t i = 0; i < 16; ++i) releaseRoute(i);
    heldNotesCount_ = 0;
    std::memset(noteCounts_, 0, sizeof(noteCounts_));
    std::memset(chanNoteCounts_, 0, sizeof(chanNoteCounts_));
    gate_.wake();
}

void PluginInstrument::noteExpression(int32_t pitch, int32_t dim, float value) {
    if (eventRoute.valid()) {
        for (int32_t member = 0; member < 16; ++member) {
            const auto ch = static_cast<uint8_t>(member);
            auto& voice = voices_[ch];
            if (voice.pitch < 0 || voice.sustained || voice.route.noteId != eventRoute.noteId) continue;
            if (!eventRoute.noteId && voice.pitch != pitch) continue;
            // Keep the sounding member until key-up, but apply live range and CC edits immediately.
            if (voice.route.controller() != eventRoute.controller()) sendBend(member, voice.route, 0.0f);
            voice.route.packed = (eventRoute.packed & ~31) | voice.route.channel();
            if (dim == dsp::ExprBend) sendBend(member, voice.route, value);
            else if (dim == dsp::ExprPressure) {
                voice.pressure = true;
                pushMidiEvent(static_cast<uint8_t>(0xD0u | ch), u7(value), 0, 2, eventOffset);
            } else if (dim == dsp::ExprSlide && eventRoute.controller() != 74) {
                voice.slide = true;
                pushMidiEvent(static_cast<uint8_t>(0xB0u | ch), 74, u7(value), 3, eventOffset);
            }
        }
    } else if (pitch >= 0 && dim == dsp::ExprPressure) {
        const uint8_t ch = static_cast<uint8_t>(chan() - 1);
        const uint8_t note = static_cast<uint8_t>(std::clamp(pitch, 0, 127));
        pushMidiEvent(static_cast<uint8_t>(0xA0u | ch), note, u7(value), 3, eventOffset);
    }
    gate_.wake();
}

void PluginInstrument::programChange(int32_t program) {
    if (program >= 0 && program < 128) {
        const uint8_t ch = static_cast<uint8_t>(chan() - 1);
        pushMidiEvent(static_cast<uint8_t>(0xC0u | ch), static_cast<uint8_t>(program), 0, 2, eventOffset);
    }
    gate_.wake();
}

void PluginInstrument::controller(int32_t ctl, float value) {
    const uint8_t ch = static_cast<uint8_t>(chan() - 1);
    if (ctl == dsp::kCtlSustain) {
        const auto bit = static_cast<uint16_t>(1u << ch);
        if (value >= 0.5f) pedalChannels_ |= bit;
        else {
            pedalChannels_ &= static_cast<uint16_t>(~bit);
            if (mirroredPedals_ & bit) return;
        }
    }
    if (ctl == dsp::kCtlPitchWheel) {
        const int32_t v = std::clamp(static_cast<int32_t>(std::lround((value + 1.0f) * 8191.5f)), 0, 16383);
        pushMidiEvent(static_cast<uint8_t>(0xE0u | ch), static_cast<uint8_t>(v & 0x7F),
            static_cast<uint8_t>((v >> 7) & 0x7F), 3, eventOffset);
    } else if (ctl == dsp::kCtlChannelPressure) {
        pushMidiEvent(static_cast<uint8_t>(0xD0u | ch), u7(value), 0, 2, eventOffset);
    } else if (ctl >= 0 && ctl < 128) {
        pushMidiEvent(static_cast<uint8_t>(0xB0u | ch), static_cast<uint8_t>(ctl), u7(value), 3, eventOffset);
    }
    if (ctl == dsp::kCtlSustain && value < 0.5f) {
        for (uint8_t i = 0; i < 16; ++i) {
            if (pedalChannels_ & (1u << i)) continue;
            if (ch == 0 && (mirroredPedals_ & (1u << i)))
                pushMidiEvent(static_cast<uint8_t>(0xB0u | i), 64, 0, 3, eventOffset);
            if (voices_[i].sustained && !(pedalChannels_ & 1u)) releaseRoute(i);
        }
        if (ch == 0) mirroredPedals_ = 0;
    }
    gate_.wake();
}

void PluginInstrument::render(float* out, int32_t frames) {
    if (!live_.load(std::memory_order_acquire)) {
        for (GuiNote g; guiNotes_.pop(g);) {}
        pending_.clear();
        return;
    }
    if (frames <= 0) return;

    for (GuiNote g; guiNotes_.pop(g);) {
        const uint8_t note = static_cast<uint8_t>(std::clamp(g.pitch, 0, 127));
        if (g.on) {
            pushMidiEvent(0x90u, note, u7(g.velocity), 3, 0);
            trackNoteOn(0, g.pitch, g.velocity);
        } else {
            pushMidiEvent(0x80u, note, 0, 3, 0);
            trackNoteOff(0, g.pitch);
        }
    }

    bool skip = false;
    const uint32_t gateEpoch = gate_.beginBlock(&skip);
    if (skip && pending_.empty()) return;

    bool allPiecesSilent = true;
    if (frames <= maxBlock_) {
        allPiecesSilent = renderPiece(out, frames, pending_);
    } else {
        const double sr = plugin_->sampleRate();
        for (int32_t off = 0; off < frames; off += maxBlock_) {
            const int32_t n = std::min(frames - off, maxBlock_);
            const bool last = off + n >= frames;
            piece_.clear();
            for (const auto& m : pending_) {
                const int32_t pos = std::max(0, m.samplePosition);
                if (pos >= off && (pos < off + n || last)) {
                    dsp::HostedMidiEvent sliced = m;
                    sliced.samplePosition = std::min(pos - off, n - 1);
                    appendMidiPreservingReleases(piece_, sliced);
                }
            }
            if (!renderPiece(out + static_cast<size_t>(off) * 2u, n, piece_)) allPiecesSilent = false;
            advanceTransport(transport_, n, sr);
        }
    }
    pending_.clear();
    gate_.observe(heldNotesCount_ > 0 || pedalChannels_ != 0 || !allPiecesSilent, frames, gateEpoch);
}

bool PluginInstrument::renderPiece(float* out, int32_t frames, const std::vector<dsp::HostedMidiEvent>& midi) {
    for (int32_t c = 0; c < activeStorageChans_; ++c) {
        std::fill_n(storage_[static_cast<size_t>(c)].data(), frames, 0.0f);
    }
    float* ptrs[kMaxChans];
    const int32_t totalChans = pluginChannelPtrs(plugin_->totalInputChannelCount(), plugin_->totalOutputChannelCount(),
        storagePtrs_.data(), activeStorageChans_, spare_.data(), frames, chanFloor_, ptrs);
    processBuffer_.process(
        *plugin_, ptrs, totalChans, frames, midi.data(), static_cast<int32_t>(midi.size()), transport_);
    const float* l = totalChans > 0 ? ptrs[0] : spare_.data();
    const float* r = (stereoOut_ && totalChans > 1) ? ptrs[1] : l;
    const bool silent =
        dsp::SilenceGate::isBufferSilent(l, frames, dsp::SilenceGate::kDefaultReleaseThreshold) &&
        (!stereoOut_ || dsp::SilenceGate::isBufferSilent(r, frames, dsp::SilenceGate::kDefaultReleaseThreshold));
    math::interleaveAdd(out, l, r, frames);
    return silent;
}

void PluginInstrument::openEditor() {
    if (plugin_) editor_.open(*plugin_);
}

void PluginInstrument::closeEditor() {
    editor_.close();
}

std::vector<uint8_t> PluginInstrument::getState() const {
    std::vector<uint8_t> out;
    (void)tryGetState(out);
    return out;
}

bool PluginInstrument::tryGetState(std::vector<uint8_t>& out, bool) const {
    if (!plugin_) {
        out = pendingState_;
        return true;
    }
    return plugin_->tryGetState(out);
}

void PluginInstrument::setState(const uint8_t* data, int32_t size) {
    if (plugin_) {
        plugin_->setState(data, size);
        const double sr = plugin_->sampleRate() > 0.0 ? plugin_->sampleRate() : sr_;
        refreshGateConfig(sr);
    } else if (data != nullptr && size > 0) {
        pendingState_.assign(data, data + size);
    }
}

std::string PluginInstrument::pluginIdentifier() const {
    if (plugin_) return plugin_->identifier();
    return desc_.identifier;
}

int32_t PluginInstrument::latencySamples() const {
    return live_.load(std::memory_order_acquire) ? plugin_->latencySamples() + HostedProcessBuffer::framesPerCall : 0;
}

int32_t PluginInstrument::pluginParamCount() const {
    return live_.load(std::memory_order_acquire) ? plugin_->paramCount() : 0;
}
std::string PluginInstrument::pluginParamId(int32_t i) const {
    return plugin_ ? plugin_->paramId(i) : std::string{};
}
std::string PluginInstrument::pluginParamName(int32_t i) const {
    return plugin_ ? plugin_->paramName(i) : std::string{};
}
std::string PluginInstrument::pluginParamText(int32_t i) const {
    return plugin_ ? plugin_->paramText(i) : std::string{};
}
float PluginInstrument::pluginParamDefault(int32_t i) const {
    return plugin_ ? plugin_->paramDefault(i) : 0.0f;
}
float PluginInstrument::pluginParamGet(int32_t i) const {
    return live_.load(std::memory_order_acquire) ? plugin_->paramGet(i) : 0.0f;
}
void PluginInstrument::setRenderPluginParam(int32_t i, float v) {
    if (live_.load(std::memory_order_acquire)) {
        processBuffer_.setRenderParameter(i, v);
        gate_.wake();
    }
}

void PluginInstrument::pluginParamSet(int32_t i, float v) {
    if (live_.load(std::memory_order_acquire)) {
        plugin_->paramSet(i, v);
        gate_.wake();
    }
}
int32_t PluginInstrument::pluginParamIndexOfId(const std::string& id) const {
    return plugin_ ? plugin_->paramIndexOfId(id) : -1;
}
int32_t PluginInstrument::lastTouchedPluginParam() {
    return lastTouched_.exchange(-1, std::memory_order_relaxed);
}
int32_t PluginInstrument::takePluginGestureBegin() {
    return gestureBegin_.exchange(-1, std::memory_order_relaxed);
}
int32_t PluginInstrument::takePluginGestureEnd() {
    return gestureEnd_.exchange(-1, std::memory_order_relaxed);
}

std::shared_ptr<dsp::Instrument> PluginInstrument::clone() const {
    plugins::PluginDescriptor desc = desc_;
    if (desc.name.empty() || desc.identifier.empty()) {
        if (!plugin_) return nullptr;
        desc = catalogDescriptionOf(catalog_.lock(), *plugin_);
    }
    std::vector<uint8_t> st;
    if (!tryGetState(st)) return nullptr;
    auto& reg = registry_ != nullptr ? *registry_ : PluginHostBackendRegistry::instance();
    auto c = std::make_shared<PluginInstrument>(desc, sr_, maxBlock_, reg, catalog_, registryOwner_);
    if (!st.empty()) c->setState(st.data(), static_cast<int32_t>(st.size()));
    c->setSleepMode(sleepMode());
    if (!resident_) c->setPluginResident(false); // a copy of one that is off doesn't load either
    return c;
}

void PluginInstrument::onParameterChanged(int32_t index, float) {
    lastTouched_.store(index, std::memory_order_relaxed);
    gate_.wake();
}

void PluginInstrument::onGestureBegin(int32_t index) {
    gestureBegin_.store(index, std::memory_order_relaxed);
}

void PluginInstrument::onGestureEnd(int32_t index) {
    gestureEnd_.store(index, std::memory_order_relaxed);
}

void PluginInstrument::prepare(double sr) {
    plugin_->configureBuses(false);
    processBuffer_.prepare(plugin_->paramCount());
    plugin_->prepare(sr, HostedProcessBuffer::framesPerCall);
    activeStorageChans_ =
        std::clamp(std::max({2, plugin_->totalInputChannelCount(), plugin_->totalOutputChannelCount()}), 2, kMaxChans);
    for (int32_t c = 0; c < activeStorageChans_; ++c) {
        storage_[static_cast<size_t>(c)].assign(static_cast<size_t>(maxBlock_), 0.0f);
        storagePtrs_[static_cast<size_t>(c)] = storage_[static_cast<size_t>(c)].data();
    }
    stereoOut_ = plugin_->mainOutputChannelCount() > 1;
    spare_.assign(static_cast<size_t>(maxBlock_), 0.0f);
    chanFloor_ = plugin_->minProcessChannels(kNoAllocChans);
    refreshGateConfig(sr);
}

void PluginInstrument::refreshGateConfig(double sr) noexcept {
    const double tailSec = plugin_ ? plugin_->tailSeconds() : 0.0;
    hasTail_.store(plugin_ != nullptr && tailSec > 0.0, std::memory_order_relaxed);
    gate_.prepare(sr);
    gate_.setPluginTailSeconds(tailSec);
}

} // namespace nota::plugins::detail
