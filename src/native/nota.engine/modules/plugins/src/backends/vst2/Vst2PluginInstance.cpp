// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/PluginDescriptor.h"
#include "backends/vst2/Vst2PluginInstance.h"

#include "backends/vst2/Vst2AbiCompat.h"
#include "backends/vst2/Vst2StateCodec.h"
#include "nota/core/DynamicModule.h"
#include "nota/core/Utf8Path.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include <cstdint>

#if !defined(_WIN32) && !defined(__clang__) && !defined(__cdecl)
#define __cdecl
#endif
#include <vst.h>

#include <algorithm>
#include <atomic>
#include <cctype>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <memory>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace nota::plugins::detail::vst2 {
namespace {

using Vst2EntryPoint = vst_effect_t*(VST_FUNCTION_INTERFACE*)(vst_host_callback_t);

thread_local int32_t g_pendingShellUniqueId = 0;

struct ScopedShellUniqueId {
    explicit ScopedShellUniqueId(int32_t uid) noexcept : prev_(g_pendingShellUniqueId) { g_pendingShellUniqueId = uid; }
    ~ScopedShellUniqueId() { g_pendingShellUniqueId = prev_; }
    ScopedShellUniqueId(const ScopedShellUniqueId&) = delete;
    ScopedShellUniqueId& operator=(const ScopedShellUniqueId&) = delete;

  private:
    int32_t prev_ = 0;
};

std::string trimCString(const char* buf, size_t maxLen) {
    if (buf == nullptr) return {};
    size_t len = 0;
    while (len < maxLen && buf[len] != '\0') ++len;
    std::string out(buf, len);
    while (!out.empty() && std::isspace(static_cast<unsigned char>(out.front())) != 0) out.erase(out.begin());
    while (!out.empty() && std::isspace(static_cast<unsigned char>(out.back())) != 0) out.pop_back();
    return out;
}

bool hostSupportsFeature(std::string_view feat) noexcept {
    return feat == "sendVstEvents" || feat == "sendVstMidiEvent" || feat == "sendVstMidiEventFlagIsRealtime" ||
           feat == "sendVstTimeInfo" || feat == "sizeWindow" || feat == "supplyIdle" || feat == "startStopProcess" ||
           feat == "shellCategory" || feat == "receiveVstEvents" || feat == "receiveVstMidiEvent";
}

bool endsWithInsensitive(const std::string& haystack, const std::string& needle) {
    if (needle.size() > haystack.size()) return false;
    const size_t offset = haystack.size() - needle.size();
    for (size_t i = 0; i < needle.size(); ++i) {
        if (std::tolower(static_cast<unsigned char>(haystack[offset + i])) !=
            std::tolower(static_cast<unsigned char>(needle[i]))) {
            return false;
        }
    }
    return true;
}

class Vst2PluginInstance final : public IHostedPluginInstance {
  public:
    Vst2PluginInstance() {
        midiAbi_.resize(static_cast<size_t>(kMaxMidiEventsPerBlock));
        for (size_t i = 0; i < midiAbi_.size(); ++i) eventsAbi_.events[i] = &midiAbi_[i];
    }

    ~Vst2PluginInstance() override {
        detachNativeEditor();
        release();
        if (effect_ != nullptr) {
            // effClose destroys the plug-in's vst_effect_t allocation; never dereference effect_ afterwards.
            dispatch(VST_EFFECT_OPCODE_DESTROY, 0, 0, nullptr, 0.0f);
            effect_ = nullptr;
        }
        module_.close();
    }

    bool open(const plugins::PluginDescriptor& plugin, double sampleRate, int32_t maxBlockSize, std::string* error) {
        desc_ = plugin;
        if (plugin.fileOrIdentifier.empty()) {
            if (error != nullptr) *error = "VST2 descriptor missing file path";
            return false;
        }

        std::string err;
        if (!module_.open(plugin.fileOrIdentifier, core::isDirectoryUtf8(plugin.fileOrIdentifier), err)) {
            if (error != nullptr) *error = err.empty() ? "failed to open VST2 binary" : err;
            return false;
        }

        void* sym = module_.symbol("VSTPluginMain");
        if (sym == nullptr) sym = module_.symbol("main_macho");
        if (sym == nullptr) sym = module_.symbol("MAIN");
        if (sym == nullptr) sym = module_.symbol("main");
        if (sym == nullptr) {
            if (error != nullptr) *error = "VST2 entry point not found (VSTPluginMain / main)";
            return false;
        }

        Vst2EntryPoint entry = nullptr;
        std::memcpy(&entry, &sym, sizeof(entry));
        if (entry == nullptr) {
            if (error != nullptr) *error = "invalid VST2 entry point";
            return false;
        }

        uniqueId_ = plugin.uniqueId;
        {
            const ScopedShellUniqueId guard(uniqueId_);
            effect_ = entry(&Vst2PluginInstance::hostCallback);
        }
        if (effect_ == nullptr || effect_->magic_number != kVst2MagicNumber || effect_->control == nullptr) {
            if (error != nullptr) *error = "VST2 entry point did not return a valid effect struct";
            effect_ = nullptr;
            return false;
        }
        if (effect_->process_float == nullptr && effect_->process == nullptr) {
            if (error != nullptr) *error = "VST2 plug-in provides no process callback";
            dispatch(VST_EFFECT_OPCODE_DESTROY, 0, 0, nullptr, 0.0f);
            effect_ = nullptr;
            return false;
        }

        effect_->host_internal = this;
        if (uniqueId_ == 0) uniqueId_ = effect_->unique_id;
        {
            const std::filesystem::path filePath = core::utf8ToPath(plugin.fileOrIdentifier);
            parentDir_ = core::pathToUtf8(filePath.parent_path());
        }

        dispatch(VST_EFFECT_OPCODE_INITIALIZE, 0, 0, nullptr, 0.0f);
        dispatch(Vst2EffectExtOpcode::SetProcessPrecision, 0, 0, nullptr, 0.0f); // 32-bit float

        char nameBuf[128]{};
        dispatch(VST_EFFECT_OPCODE_NAME, 0, 0, nameBuf, 0.0f);
        std::string resolved = trimCString(nameBuf, sizeof(nameBuf));
        if (resolved.empty()) {
            std::memset(nameBuf, 0, sizeof(nameBuf));
            dispatch(VST_EFFECT_OPCODE_PRODUCT_NAME, 0, 0, nameBuf, 0.0f);
            resolved = trimCString(nameBuf, sizeof(nameBuf));
        }
        name_ = !resolved.empty() ? std::move(resolved) : plugin.name;
        if (desc_.name.empty()) desc_.name = name_;
        if (desc_.formatName.empty()) desc_.formatName = "VST2";
        desc_.format = plugins::PluginFormatKind::Vst2;

        configureBuses(false);
        prepare(sampleRate, maxBlockSize);
        return true;
    }

    std::string name() const override { return name_; }
    std::string formatId() const override { return "VST2"; }
    std::string identifier() const override { return desc_.identifier; }
    plugins::PluginDescriptor descriptor() const override { return desc_; }

    bool isParallelRenderSafe() const override {
        static const bool serial = [] {
            const char* v = std::getenv("NOTA_SERIAL_VST2");
            return v != nullptr && v[0] == '1';
        }();
        return !serial;
    }

    int32_t minProcessChannels(int32_t) const override { return 0; }

    bool configureBuses(bool wantSidechain) override {
        if (effect_ == nullptr) return false;
        ioConfigured_ = false;
        totalInputs_ = std::max<int32_t>(0, effect_->num_inputs);
        totalOutputs_ = std::max<int32_t>(0, effect_->num_outputs);
        mainInputs_ = std::min<int32_t>(2, totalInputs_);
        mainOutputs_ = std::min<int32_t>(2, totalOutputs_);
        hasSidechain_ = wantSidechain && totalInputs_ > 2;
        scOffset_ = hasSidechain_ ? 2 : -1;
        scCount_ = hasSidechain_ ? std::min<int32_t>(totalInputs_ - 2, 2) : 0;
        return true;
    }

    bool prepare(double sampleRate, int32_t maxBlockSize) override {
        if (effect_ == nullptr) return false;
        if (active_) release();

        sampleRate_ = sampleRate > 0.0 ? sampleRate : 44100.0;
        blockSize_ = std::clamp(maxBlockSize, 1, 8192);
        dispatch(VST_EFFECT_OPCODE_SET_SAMPLE_RATE, 0, 0, nullptr, static_cast<float>(sampleRate_));
        dispatch(VST_EFFECT_OPCODE_SET_BLOCK_SIZE, 0, static_cast<intptr_t>(blockSize_), nullptr, 0.0f);
        dispatch(VST_EFFECT_OPCODE_PAUSE_UNPAUSE, 0, VST_STATUS_TRUE, nullptr, 0.0f);
        dispatch(VST_EFFECT_OPCODE_PROCESS_BEGIN, 0, 0, nullptr, 0.0f);
        active_ = true;

        const size_t inChans = static_cast<size_t>(std::max<int32_t>(2, totalInputs_));
        const size_t outChans = static_cast<size_t>(std::max<int32_t>(2, totalOutputs_));
        const size_t frames = static_cast<size_t>(blockSize_);
        inStorage_.resize(inChans);
        inPtrs_.resize(inChans);
        for (size_t c = 0; c < inChans; ++c) {
            inStorage_[c].assign(frames, 0.0f);
            inPtrs_[c] = inStorage_[c].data();
        }
        outStorage_.resize(outChans);
        outPtrs_.resize(outChans);
        for (size_t c = 0; c < outChans; ++c) {
            outStorage_[c].assign(frames, 0.0f);
            outPtrs_[c] = outStorage_[c].data();
        }
        ioConfigured_ = true;
        return true;
    }

    void release() override {
        if (effect_ != nullptr && active_) {
            dispatch(VST_EFFECT_OPCODE_PROCESS_END, 0, 0, nullptr, 0.0f);
            dispatch(VST_EFFECT_OPCODE_PAUSE_UNPAUSE, 0, VST_STATUS_FALSE, nullptr, 0.0f);
            active_ = false;
        }
    }

    void setNonRealtime(bool nonRealtime, bool reprepare = true) override {
        if (nonRealtime_.load(std::memory_order_relaxed) == nonRealtime) return;
        nonRealtime_.store(nonRealtime, std::memory_order_release);
        if (reprepare && effect_ != nullptr && active_) prepare(sampleRate_, blockSize_);
    }

    bool isNonRealtime() const noexcept override { return nonRealtime_.load(std::memory_order_acquire); }

    double sampleRate() const noexcept override { return sampleRate_; }
    int32_t latencySamples() const override { return effect_ != nullptr ? std::max<int32_t>(0, effect_->delay) : 0; }

    double tailSeconds() const override {
        if (effect_ == nullptr || (effect_->flags & VST_EFFECT_FLAG_SILENT_TAIL) != 0) return 0.0;
        const intptr_t tail = dispatch(VST_EFFECT_OPCODE_TAIL_SAMPLES, 0, 0, nullptr, 0.0f);
        if (tail <= 1 || sampleRate_ <= 0.0) return 0.0;
        return static_cast<double>(tail) / sampleRate_;
    }

    int32_t mainInputChannelCount() const override { return mainInputs_; }
    int32_t mainOutputChannelCount() const override { return mainOutputs_; }
    int32_t totalInputChannelCount() const override { return totalInputs_; }
    int32_t totalOutputChannelCount() const override { return totalOutputs_; }
    bool hasSidechain() const override { return hasSidechain_; }
    int32_t sidechainChannelOffset() const override { return scOffset_; }
    int32_t sidechainChannelCount() const override { return scCount_; }

    void process(float* const* channels, int32_t numChannels, int32_t frames, const dsp::HostedMidiEvent* midiEvents,
        int32_t numMidiEvents, const dsp::TransportInfo* transport) override {
        if (effect_ == nullptr || channels == nullptr || frames <= 0) return;
        const int32_t n = std::min(frames, blockSize_);

        if (effect_->num_inputs < 0 || effect_->num_outputs < 0 || effect_->num_inputs > totalInputs_ ||
            effect_->num_outputs > totalOutputs_ || static_cast<size_t>(effect_->num_inputs) > inPtrs_.size() ||
            static_cast<size_t>(effect_->num_outputs) > outPtrs_.size()) {
            const int32_t outClear = std::min(totalOutputs_, numChannels);
            for (int32_t c = 0; c < outClear; ++c) {
                if (channels[c] != nullptr) std::fill_n(channels[c], n, 0.0f);
            }
            return;
        }

        updateTimeInfo(transport);

        if (midiEvents != nullptr && numMidiEvents > 0) {
            for (int32_t offset = 0; offset < numMidiEvents; offset += kMaxMidiEventsPerBlock) {
                const int32_t evCount = std::min(numMidiEvents - offset, kMaxMidiEventsPerBlock);
                for (int32_t i = 0; i < evCount; ++i) {
                    const auto& src = midiEvents[offset + i];
                    auto& dst = midiAbi_[static_cast<size_t>(i)];
                    dst = Vst2MidiEventAbi{};
                    dst.deltaFrames = std::clamp(src.samplePosition, 0, std::max(0, n - 1));
                    dst.midiData[0] = src.data[0];
                    dst.midiData[1] = src.data[1];
                    dst.midiData[2] = src.data[2];
                    dst.midiData[3] = 0;
                }
                eventsAbi_.numEvents = evCount;
                eventsAbi_.reserved = 0;
                dispatch(VST_EFFECT_OPCODE_EVENT, 0, 0, &eventsAbi_, 0.0f);
            }
        }

        const int32_t inCopy = std::min(totalInputs_, numChannels);
        for (int32_t c = 0; c < inCopy; ++c) {
            const float* src = channels[c];
            if (src != nullptr) std::copy_n(src, n, inStorage_[static_cast<size_t>(c)].data());
            else
                std::fill_n(inStorage_[static_cast<size_t>(c)].data(), n, 0.0f);
        }
        for (size_t c = static_cast<size_t>(std::max<int32_t>(0, inCopy)); c < inStorage_.size(); ++c) {
            std::fill_n(inStorage_[c].data(), n, 0.0f);
        }
        for (auto& outCh : outStorage_) std::fill_n(outCh.data(), n, 0.0f);

        inAudioProcess_ = true;
        if (effect_->process_float != nullptr) {
            effect_->process_float(effect_, inPtrs_.data(), outPtrs_.data(), n);
        } else if (effect_->process != nullptr) {
            effect_->process(effect_, inPtrs_.data(), outPtrs_.data(), n);
        }
        inAudioProcess_ = false;

        const int32_t outCopy = std::min(totalOutputs_, numChannels);
        for (int32_t c = 0; c < outCopy; ++c) {
            if (channels[c] != nullptr) std::copy_n(outStorage_[static_cast<size_t>(c)].data(), n, channels[c]);
        }
    }

    int32_t paramCount() const override { return effect_ != nullptr ? std::max<int32_t>(0, effect_->num_params) : 0; }

    std::string paramId(int32_t index) const override {
        if (effect_ == nullptr || index < 0 || index >= effect_->num_params) return {};
        return "vst2-p" + std::to_string(index);
    }

    std::string paramName(int32_t index) const override {
        if (effect_ == nullptr || index < 0 || index >= effect_->num_params) return {};
        char buf[64]{};
        dispatch(VST_EFFECT_OPCODE_PARAM_NAME, index, 0, buf, 0.0f);
        std::string s = trimCString(buf, sizeof(buf));
        return s.empty() ? ("Param " + std::to_string(index + 1)) : s;
    }

    std::string paramText(int32_t index) const override {
        if (effect_ == nullptr || index < 0 || index >= effect_->num_params) return {};
        char valBuf[64]{};
        char lblBuf[64]{};
        dispatch(VST_EFFECT_OPCODE_PARAM_VALUE, index, 0, valBuf, 0.0f);
        dispatch(VST_EFFECT_OPCODE_PARAM_LABEL, index, 0, lblBuf, 0.0f);
        std::string text = trimCString(valBuf, sizeof(valBuf));
        const std::string unit = trimCString(lblBuf, sizeof(lblBuf));
        if (!text.empty() && !unit.empty() && !endsWithInsensitive(text, unit)) text += " " + unit;
        return text;
    }

    float paramDefault(int32_t) const override { return 0.5f; }

    float paramGet(int32_t index) const override {
        if (effect_ == nullptr || effect_->get_parameter == nullptr || index < 0 || index >= effect_->num_params) {
            return 0.0f;
        }
        return effect_->get_parameter(effect_, static_cast<uint32_t>(index));
    }

    void paramSet(int32_t index, float normalizedValue) override {
        if (effect_ == nullptr || effect_->set_parameter == nullptr || index < 0 || index >= effect_->num_params) {
            return;
        }
        effect_->set_parameter(effect_, static_cast<uint32_t>(index), std::clamp(normalizedValue, 0.0f, 1.0f));
    }

    int32_t paramIndexOfId(const std::string& id) const override {
        if (effect_ == nullptr || id.rfind("vst2-p", 0) != 0) return -1;
        const std::string suffix = id.substr(6);
        if (suffix.empty()) return -1;
        for (char c : suffix) {
            if (std::isdigit(static_cast<unsigned char>(c)) == 0) return -1;
        }
        const int32_t idx = std::atoi(suffix.c_str());
        return idx >= 0 && idx < effect_->num_params ? idx : -1;
    }

    void setListener(IHostedPluginListener* listener) override { listener_.store(listener, std::memory_order_release); }
    IHostedPluginListener* listener() const noexcept override { return listener_.load(std::memory_order_acquire); }

    std::vector<uint8_t> getState() const override {
        if (effect_ == nullptr) return {};
        return encodeVst2State(makeStateAccess());
    }

    void setState(const uint8_t* data, int32_t size) override {
        if (effect_ != nullptr) decodeVst2State(makeStateAccess(), data, size);
    }

    bool hasEditor() const override { return effect_ != nullptr && (effect_->flags & VST_EFFECT_FLAG_EDITOR) != 0; }

    bool preferredEditorSize(int32_t& width, int32_t& height) override {
        if (effect_ == nullptr) return false;
        vst_rect_t* rect = nullptr;
        dispatch(VST_EFFECT_OPCODE_EDITOR_GET_RECT, 0, 0, &rect, 0.0f);
        if (rect == nullptr || rect->right <= rect->left || rect->bottom <= rect->top) return false;
        width = static_cast<int32_t>(rect->right - rect->left);
        height = static_cast<int32_t>(rect->bottom - rect->top);
        return true;
    }

    bool attachNativeEditor(void* nativeParentHandle, EditorResizeCallback onResize) override {
        if (effect_ == nullptr || !hasEditor() || nativeParentHandle == nullptr) return false;
        if (editorOpen_) detachNativeEditor();
        onResize_ = std::move(onResize);
        // Query rect before and after effEditOpen + sync current program (standard VST2 host sequence).
        vst_rect_t* rect = nullptr;
        dispatch(VST_EFFECT_OPCODE_EDITOR_GET_RECT, 0, 0, &rect, 0.0f);
        dispatch(VST_EFFECT_OPCODE_EDITOR_OPEN, 0, 0, nativeParentHandle, 0.0f);
        dispatch(VST_EFFECT_OPCODE_EDITOR_GET_RECT, 0, 0, &rect, 0.0f);
        dispatch(VST_EFFECT_OPCODE_GET_PROGRAM, 0, 0, nullptr, 0.0f);
        editorOpen_ = true;
        return true;
    }

    void detachNativeEditor() override {
        if (effect_ != nullptr && editorOpen_) {
            dispatch(VST_EFFECT_OPCODE_EDITOR_CLOSE, 0, 0, nullptr, 0.0f);
            editorOpen_ = false;
        }
        onResize_ = nullptr;
    }

    void idleEditor() override {
        if (effect_ == nullptr || inEditorIdle_) return;
        inEditorIdle_ = true;
        if (editorOpen_) dispatch(VST_EFFECT_OPCODE_EDITOR_KEEP_ALIVE, 0, 0, nullptr, 0.0f);
        if (wantsPluginIdle_) {
            if (dispatch(VST_EFFECT_OPCODE_IDLE, 0, 0, nullptr, 0.0f) == 0) wantsPluginIdle_ = false;
        }
        inEditorIdle_ = false;
    }

  private:
    intptr_t dispatch(int32_t opcode, int32_t pInt1, intptr_t pInt2, void* pPtr, float pFloat) const {
        if (effect_ == nullptr || effect_->control == nullptr) return 0;
        return effect_->control(effect_, opcode, pInt1, pInt2, pPtr, pFloat);
    }

    Vst2StateAccess makeStateAccess() const {
        Vst2StateAccess acc;
        acc.uniqueId = uniqueId_;
        acc.supportsChunks = effect_ != nullptr && (effect_->flags & VST_EFFECT_FLAG_CHUNKS) != 0;
        acc.numParams = paramCount();
        acc.getProgram = [this]() -> int32_t {
            return static_cast<int32_t>(dispatch(VST_EFFECT_OPCODE_GET_PROGRAM, 0, 0, nullptr, 0.0f));
        };
        acc.setProgram = [this](int32_t prog) {
            dispatch(VST_EFFECT_OPCODE_PROGRAM_SET_BEGIN, 0, 0, nullptr, 0.0f);
            dispatch(VST_EFFECT_OPCODE_SET_PROGRAM, 0, static_cast<intptr_t>(prog), nullptr, 0.0f);
            dispatch(VST_EFFECT_OPCODE_PROGRAM_SET_END, 0, 0, nullptr, 0.0f);
        };
        acc.getParameter = [this](int32_t i) -> float { return paramGet(i); };
        acc.setParameter = [this](int32_t i, float v) {
            if (effect_ != nullptr && effect_->set_parameter != nullptr && i >= 0 && i < effect_->num_params) {
                effect_->set_parameter(effect_, static_cast<uint32_t>(i), std::clamp(v, 0.0f, 1.0f));
            }
        };
        acc.getChunk = [this](bool isBank, const void*& outPtr) -> int32_t {
            void* chunkPtr = nullptr;
            const intptr_t bytes = dispatch(VST_EFFECT_OPCODE_GET_CHUNK_DATA, isBank ? 0 : 1, 0, &chunkPtr, 0.0f);
            outPtr = chunkPtr;
            return bytes > 0 ? static_cast<int32_t>(bytes) : 0;
        };
        acc.setChunk = [this](bool isBank, const void* data, int32_t size) -> bool {
            if (data == nullptr || size <= 0) return false;
            dispatch(VST_EFFECT_OPCODE_SET_CHUNK_DATA, isBank ? 0 : 1, static_cast<intptr_t>(size),
                const_cast<void*>(data), 0.0f);
            return true;
        };
        return acc;
    }

    void updateTimeInfo(const dsp::TransportInfo* t) noexcept {
        timeInfo_.sampleRate = sampleRate_;
        int32_t flags = Vst2TimeInfoFlag::TempoValid | Vst2TimeInfoFlag::TimeSigValid | Vst2TimeInfoFlag::PpqPosValid |
                        Vst2TimeInfoFlag::BarsValid | Vst2TimeInfoFlag::CyclePosValid;
        if (t != nullptr) {
            const int32_t tsNum = t->tsNum > 0 ? t->tsNum : 4;
            const int32_t tsDenom = t->tsDenom > 0 ? t->tsDenom : 4;
            const double barBeats = static_cast<double>(tsNum) * (4.0 / static_cast<double>(tsDenom));
            timeInfo_.samplePos = static_cast<double>(t->timeInSamples);
            timeInfo_.ppqPos = t->ppqPosition;
            timeInfo_.tempo = t->bpm > 0.0 ? t->bpm : 120.0;
            timeInfo_.barStartPos = barBeats > 0.0 ? std::floor(t->ppqPosition / barBeats) * barBeats : 0.0;
            timeInfo_.cycleStartPos = t->ppqLoopStart;
            timeInfo_.cycleEndPos = t->ppqLoopEnd;
            timeInfo_.timeSigNumerator = tsNum;
            timeInfo_.timeSigDenominator = tsDenom;
            if (t->isPlaying) flags |= Vst2TimeInfoFlag::TransportPlaying;
            if (t->isLooping) flags |= Vst2TimeInfoFlag::TransportCycleActive;
        }
        timeInfo_.flags = flags;
    }

    static intptr_t VST_FUNCTION_INTERFACE hostCallback(
        vst_effect_t* effect, int32_t opcode, int32_t pInt1, int64_t pInt2, const char* pStr, float pFloat) {
        auto* self = (effect != nullptr) ? static_cast<Vst2PluginInstance*>(effect->host_internal) : nullptr;
        switch (opcode) {
        case VST_HOST_OPCODE_AUTOMATE:
            if (self != nullptr) {
                if (auto* l = self->listener_.load(std::memory_order_acquire)) l->onParameterChanged(pInt1, pFloat);
            }
            return 0;
        case VST_HOST_OPCODE_VST_VERSION: return VST_VERSION_2_4_0_0;
        case VST_HOST_OPCODE_CURRENT_EFFECT_ID:
            return static_cast<intptr_t>(self != nullptr ? self->uniqueId_ : g_pendingShellUniqueId);
        case VST_HOST_OPCODE_KEEPALIVE_OR_IDLE: return VST_STATUS_TRUE;
        case Vst2HostExtOpcode::GetTime: return self != nullptr ? reinterpret_cast<intptr_t>(&self->timeInfo_) : 0;
        case Vst2HostExtOpcode::TempoAt:
            return self != nullptr ? static_cast<intptr_t>(std::lround(self->timeInfo_.tempo * 10000.0)) : 1200000;
        case VST_HOST_OPCODE_IO_MODIFIED:
            if (self == nullptr || self->effect_ == nullptr) return VST_STATUS_FALSE;
            if (!self->ioConfigured_) return VST_STATUS_TRUE;
            // Reject runtime input/output channel-count changes because caller and RT buffers are fixed in prepare().
            return (effect->num_inputs == self->totalInputs_ && effect->num_outputs == self->totalOutputs_)
                       ? VST_STATUS_TRUE
                       : VST_STATUS_FALSE;
        case Vst2HostExtOpcode::NeedIdle:
            if (self != nullptr) self->wantsPluginIdle_ = true;
            return VST_STATUS_TRUE;
        case VST_HOST_OPCODE_EDITOR_RESIZE:
            if (self != nullptr && self->onResize_) self->onResize_(pInt1, static_cast<int32_t>(pInt2));
            return VST_STATUS_TRUE;
        case VST_HOST_OPCODE_GET_EFFECT_DIRECTORY:
#if !defined(__APPLE__)
            if (self != nullptr && !self->parentDir_.empty()) {
                return reinterpret_cast<intptr_t>(self->parentDir_.c_str());
            }
#endif
            return 0;
        case VST_HOST_OPCODE_EDITOR_UPDATE: return VST_STATUS_TRUE;
        case VST_HOST_OPCODE_GET_SAMPLE_RATE:
            return self != nullptr ? static_cast<intptr_t>(std::lround(self->sampleRate_)) : 44100;
        case VST_HOST_OPCODE_GET_BLOCK_SIZE: return self != nullptr ? static_cast<intptr_t>(self->blockSize_) : 512;
        case VST_HOST_OPCODE_GET_ACTIVE_THREAD:
            if (self != nullptr && self->nonRealtime_.load(std::memory_order_acquire)) return kVst2ProcessLevelOffline;
            return (self != nullptr && self->inAudioProcess_) ? VST_HOST_ACTIVE_THREAD_AUDIO
                                                              : VST_HOST_ACTIVE_THREAD_INTERFACE;
        case VST_HOST_OPCODE_VENDOR_NAME:
        case VST_HOST_OPCODE_PRODUCT_NAME:
            if (pStr != nullptr) {
                std::snprintf(const_cast<char*>(pStr), 32, "%s", "Nota");
                return VST_STATUS_TRUE;
            }
            return VST_STATUS_FALSE;
        case VST_HOST_OPCODE_VENDOR_VERSION: return VST_VERSION_2_4_0_0;
        case VST_HOST_OPCODE_SUPPORTS:
            return (pStr != nullptr && hostSupportsFeature(pStr)) ? VST_STATUS_TRUE : VST_STATUS_FALSE;
        case VST_HOST_OPCODE_LANGUAGE: return 1; // English
        case VST_HOST_OPCODE_PARAM_START_EDIT:
            if (self != nullptr) {
                if (auto* l = self->listener_.load(std::memory_order_acquire)) l->onGestureBegin(pInt1);
            }
            return 0;
        case VST_HOST_OPCODE_PARAM_STOP_EDIT:
            if (self != nullptr) {
                if (auto* l = self->listener_.load(std::memory_order_acquire)) l->onGestureEnd(pInt1);
            }
            return 0;
        default: return 0;
        }
    }

    core::DynamicModule module_;
    vst_effect_t* effect_ = nullptr;
    plugins::PluginDescriptor desc_;
    std::string name_;
    std::string parentDir_;
    int32_t uniqueId_ = 0;
    double sampleRate_ = 44100.0;
    int32_t blockSize_ = 512;
    int32_t mainInputs_ = 0;
    int32_t mainOutputs_ = 0;
    int32_t totalInputs_ = 0;
    int32_t totalOutputs_ = 0;
    bool hasSidechain_ = false;
    int32_t scOffset_ = -1;
    int32_t scCount_ = 0;
    bool ioConfigured_ = false;
    bool active_ = false;
    bool editorOpen_ = false;
    bool wantsPluginIdle_ = false;
    bool inEditorIdle_ = false;
    bool inAudioProcess_ = false;
    std::atomic<bool> nonRealtime_{false};
    EditorResizeCallback onResize_;
    std::vector<std::vector<float>> inStorage_;
    std::vector<std::vector<float>> outStorage_;
    std::vector<const float*> inPtrs_;
    std::vector<float*> outPtrs_;
    std::vector<Vst2MidiEventAbi> midiAbi_;
    Vst2EventsAbi eventsAbi_;
    Vst2TimeInfo timeInfo_{};
    std::atomic<IHostedPluginListener*> listener_{nullptr};
};

} // namespace

std::unique_ptr<IHostedPluginInstance> createVst2PluginInstance(
    const plugins::PluginDescriptor& plugin, double sampleRate, int32_t maxBlockSize, std::string* error) {
    auto inst = std::make_unique<Vst2PluginInstance>();
    if (!inst->open(plugin, sampleRate, maxBlockSize, error)) return nullptr;
    return inst;
}

} // namespace nota::plugins::detail::vst2
