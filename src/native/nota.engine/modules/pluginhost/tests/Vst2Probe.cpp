// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Deterministic clean-room VST2 test plug-in built strictly on Xaymar/vst2sdk v0.4.0 (zero JUCE).

#include "backends/vst2/Vst2AbiCompat.h"
#include <nota/math/Constants.h>

#if !defined(_WIN32) && !defined(__clang__) && !defined(__cdecl)
#define __cdecl
#endif
#include <vst.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <new>

#if defined(_WIN32)
#define NOTA_VST2_EXPORT extern "C" __declspec(dllexport)
#else
#define NOTA_VST2_EXPORT extern "C" __attribute__((visibility("default")))
#endif

namespace {

using namespace nota::pluginhost::detail::vst2;

struct ProgramParams {
    float workNorm = 0.0f;
    float gain = 0.5f;
};

struct ProbeState {
    vst_host_callback_t host = nullptr;
    vst_effect_t effect{};
    double sampleRate = 44100.0;
    double phase = 0.0;
    double oscState = 0.1;
    std::array<bool, 128> notes{};
    int32_t pitch = 69;
    int32_t currentProgram = 0;
    std::array<ProgramParams, 2> programs{};
    std::array<uint8_t, 12> progChunk{};
    std::array<uint8_t, 24> bankChunk{};
    double lastTempo = 120.0;
    int32_t lastProcessLevel = 0;
    vst_rect_t editorRect{0, 0, 160, 240};
    int32_t editorOpenCount = 0;
    int32_t editorCloseCount = 0;
    int32_t editorIdleCount = 0;
    bool editorOpen = false;
    std::atomic_flag processing = ATOMIC_FLAG_INIT;

    ProgramParams& activeProgram() noexcept { return programs[static_cast<size_t>(std::clamp(currentProgram, 0, 1))]; }
    const ProgramParams& activeProgram() const noexcept {
        return programs[static_cast<size_t>(std::clamp(currentProgram, 0, 1))];
    }
};

double midiNoteHz(int32_t note) noexcept {
    return 440.0 * std::pow(2.0, (static_cast<double>(note) - 69.0) / 12.0);
}

intptr_t VST_FUNCTION_INTERFACE probeControl(
    vst_effect_t* self, int32_t opcode, int32_t pInt1, intptr_t pInt2, void* pPtr, float pFloat) {
    auto* st = (self != nullptr) ? static_cast<ProbeState*>(self->effect_internal) : nullptr;
    if (st == nullptr) return 0;

    switch (opcode) {
    case VST_EFFECT_OPCODE_INITIALIZE: return 0;
    case VST_EFFECT_OPCODE_DESTROY: delete st; return 0;
    case VST_EFFECT_OPCODE_SET_SAMPLE_RATE:
        st->sampleRate = pFloat > 0.0f ? static_cast<double>(pFloat) : 44100.0;
        return 0;
    case VST_EFFECT_OPCODE_PAUSE_UNPAUSE:
        if (pInt2 == 0) st->notes.fill(false);
        return 0;
    case VST_EFFECT_OPCODE_NAME:
    case VST_EFFECT_OPCODE_PRODUCT_NAME:
        if (pPtr != nullptr) std::snprintf(static_cast<char*>(pPtr), 32, "%s", "Nota VST2 Probe");
        return VST_STATUS_TRUE;
    case VST_EFFECT_OPCODE_VENDOR_NAME:
        if (pPtr != nullptr) std::snprintf(static_cast<char*>(pPtr), 64, "%s", "Nota");
        return VST_STATUS_TRUE;
    case VST_EFFECT_OPCODE_VENDOR_VERSION: return 1000;
    case VST_EFFECT_OPCODE_VST_VERSION: return VST_VERSION_2_4_0_0;
    case VST_EFFECT_OPCODE_CATEGORY: return VST_EFFECT_CATEGORY_INSTRUMENT;
    case VST_EFFECT_OPCODE_GET_PROGRAM: return static_cast<intptr_t>(st->currentProgram);
    case VST_EFFECT_OPCODE_SET_PROGRAM:
        st->currentProgram = std::clamp<int32_t>(static_cast<int32_t>(pInt2), 0, 1);
        return 0;
    case VST_EFFECT_OPCODE_PARAM_NAME:
        if (pPtr != nullptr) std::snprintf(static_cast<char*>(pPtr), 16, "%s", pInt1 == 0 ? "Work" : "Gain");
        return 0;
    case VST_EFFECT_OPCODE_PARAM_VALUE:
        if (pPtr != nullptr) {
            const auto& prog = st->activeProgram();
            if (pInt1 == 0)
                std::snprintf(
                    static_cast<char*>(pPtr), 16, "%d", static_cast<int>(std::lround(prog.workNorm * 4096.0f)));
            else
                std::snprintf(static_cast<char*>(pPtr), 16, "%.2f", static_cast<double>(prog.gain));
        }
        return 0;
    case VST_EFFECT_OPCODE_PARAM_IS_AUTOMATABLE: return VST_STATUS_TRUE;
    case VST_EFFECT_OPCODE_SUPPORTS:
        if (pPtr != nullptr && (std::strcmp(static_cast<const char*>(pPtr), "receiveVstEvents") == 0 ||
                                   std::strcmp(static_cast<const char*>(pPtr), "receiveVstMidiEvent") == 0)) {
            return VST_STATUS_YES;
        }
        return VST_STATUS_NO;
    case VST_EFFECT_OPCODE_EVENT: {
        const auto* evs = static_cast<const Vst2EventsAbi*>(pPtr);
        if (evs == nullptr) return 0;
        const int32_t cnt = std::min<int32_t>(evs->numEvents, kMaxMidiEventsPerBlock);
        for (int32_t i = 0; i < cnt; ++i) {
            const auto* m = static_cast<const Vst2MidiEventAbi*>(evs->events[i]);
            if (m == nullptr || m->type != VST_EVENT_TYPE_MIDI) continue;
            const uint8_t status = static_cast<uint8_t>(m->midiData[0] & 0xF0u);
            const int32_t note = std::clamp<int32_t>(m->midiData[1] & 0x7Fu, 0, 127);
            const uint8_t vel = m->midiData[2] & 0x7Fu;
            if (status == 0x90u && vel > 0u) {
                st->notes[static_cast<size_t>(note)] = true;
                st->pitch = note;
            } else if (status == 0x80u || (status == 0x90u && vel == 0u)) {
                st->notes[static_cast<size_t>(note)] = false;
            } else if (status == 0xB0u && note == 123) {
                st->notes.fill(false);
            } else if (status == 0xC0u) {
                st->currentProgram = std::clamp<int32_t>(note, 0, 1);
            }
        }
        return 1;
    }
    case VST_EFFECT_OPCODE_GET_CHUNK_DATA:
        if (pPtr != nullptr) {
            if (pInt1 == 0) {
                constexpr uint32_t bankMagic = 0x4232564Eu; // "NV2B"
                std::memcpy(st->bankChunk.data(), &bankMagic, 4);
                std::memcpy(st->bankChunk.data() + 4, &st->currentProgram, 4);
                std::memcpy(st->bankChunk.data() + 8, &st->programs[0].workNorm, 4);
                std::memcpy(st->bankChunk.data() + 12, &st->programs[0].gain, 4);
                std::memcpy(st->bankChunk.data() + 16, &st->programs[1].workNorm, 4);
                std::memcpy(st->bankChunk.data() + 20, &st->programs[1].gain, 4);
                *static_cast<void**>(pPtr) = st->bankChunk.data();
                return static_cast<intptr_t>(st->bankChunk.size());
            }
            constexpr uint32_t progMagic = 0x5032564Eu; // "NV2P"
            const auto& prog = st->activeProgram();
            std::memcpy(st->progChunk.data(), &progMagic, 4);
            std::memcpy(st->progChunk.data() + 4, &prog.workNorm, 4);
            std::memcpy(st->progChunk.data() + 8, &prog.gain, 4);
            *static_cast<void**>(pPtr) = st->progChunk.data();
            return static_cast<intptr_t>(st->progChunk.size());
        }
        return 0;
    case VST_EFFECT_OPCODE_SET_CHUNK_DATA:
        if (pPtr != nullptr) {
            const auto* bytes = static_cast<const uint8_t*>(pPtr);
            if (pInt1 == 0 && pInt2 == static_cast<intptr_t>(st->bankChunk.size())) {
                uint32_t bankMagic = 0;
                std::memcpy(&bankMagic, bytes, 4);
                if (bankMagic == 0x4232564Eu) {
                    int32_t savedProg = 0;
                    std::memcpy(&savedProg, bytes + 4, 4);
                    st->currentProgram = std::clamp<int32_t>(savedProg, 0, 1);
                    std::memcpy(&st->programs[0].workNorm, bytes + 8, 4);
                    std::memcpy(&st->programs[0].gain, bytes + 12, 4);
                    std::memcpy(&st->programs[1].workNorm, bytes + 16, 4);
                    std::memcpy(&st->programs[1].gain, bytes + 20, 4);
                }
            } else if (pInt1 == 1 && pInt2 == static_cast<intptr_t>(st->progChunk.size())) {
                uint32_t progMagic = 0;
                std::memcpy(&progMagic, bytes, 4);
                if (progMagic == 0x5032564Eu) {
                    auto& prog = st->activeProgram();
                    std::memcpy(&prog.workNorm, bytes + 4, 4);
                    std::memcpy(&prog.gain, bytes + 8, 4);
                }
            } else if (pInt2 == 16 && bytes[0] == 'N' && bytes[1] == 'V' && bytes[2] == '2' && bytes[3] == 'I') {
                // Test-only IO_MODIFIED payload ("NV2I", newIn, newOut, tagDelay) to verify host rejection and OOB safety.
                int32_t newIn = 2;
                int32_t newOut = 2;
                int32_t tagDelay = 0;
                std::memcpy(&newIn, bytes + 4, 4);
                std::memcpy(&newOut, bytes + 8, 4);
                std::memcpy(&tagDelay, bytes + 12, 4);
                self->num_inputs = newIn;
                self->num_outputs = newOut;
                const intptr_t accepted =
                    st->host != nullptr ? st->host(self, VST_HOST_OPCODE_IO_MODIFIED, 0, 0, nullptr, 0.0f) : 0;
                const intptr_t canDoIo =
                    st->host != nullptr ? st->host(self, VST_HOST_OPCODE_SUPPORTS, 0, 0, "acceptIOChanges", 0.0f) : 0;
                if (canDoIo != 0) self->delay = 9999;
                else if (accepted != 0)
                    self->delay = tagDelay;
                else
                    self->delay = 123;
            } else if (pInt2 == 4 && bytes[0] == 'N' && bytes[1] == 'V' && bytes[2] == '2' && bytes[3] == 'O') {
                // Test-only payload ("NV2O") exposing the last audioMasterGetCurrentProcessLevel observed in process.
                self->delay = st->lastProcessLevel;
            }
        }
        return 1;
    case VST_EFFECT_OPCODE_EDITOR_GET_RECT:
        if (pPtr != nullptr) {
            *static_cast<vst_rect_t**>(pPtr) = &st->editorRect;
            return 1;
        }
        return 0;
    case VST_EFFECT_OPCODE_EDITOR_OPEN:
        if (pPtr == nullptr) return 0;
        st->editorOpen = true;
        st->editorOpenCount += 1;
        // Adjust bounds after open to exercise post-effEditOpen size sync.
        st->editorRect = vst_rect_t{0, 0, 200, 320};
        return 1;
    case VST_EFFECT_OPCODE_EDITOR_CLOSE:
        st->editorOpen = false;
        st->editorCloseCount += 1;
        return 1;
    case VST_EFFECT_OPCODE_EDITOR_KEEP_ALIVE:
    case VST_EFFECT_OPCODE_IDLE:
        if (st->editorOpen) st->editorIdleCount += 1;
        return 1;
    default: return 0;
    }
}

void VST_FUNCTION_INTERFACE probeSetParam(vst_effect_t* self, uint32_t index, float value) {
    auto* st = (self != nullptr) ? static_cast<ProbeState*>(self->effect_internal) : nullptr;
    if (st == nullptr) return;
    const float clamped = std::clamp(value, 0.0f, 1.0f);
    auto& prog = st->activeProgram();
    if (index == 0) prog.workNorm = clamped;
    else if (index == 1)
        prog.gain = clamped;
}

float VST_FUNCTION_INTERFACE probeGetParam(vst_effect_t* self, uint32_t index) {
    const auto* st = (self != nullptr) ? static_cast<const ProbeState*>(self->effect_internal) : nullptr;
    if (st == nullptr) return 0.0f;
    const auto& prog = st->activeProgram();
    if (index == 0) return prog.workNorm;
    if (index == 1) return prog.gain;
    return 0.0f;
}

void VST_FUNCTION_INTERFACE probeProcess(
    vst_effect_t* self, const float* const* inputs, float** outputs, int32_t samples) {
    auto* st = (self != nullptr) ? static_cast<ProbeState*>(self->effect_internal) : nullptr;
    if (st == nullptr || outputs == nullptr || samples <= 0) return;

    if (st->processing.test_and_set(std::memory_order_acquire)) {
        for (int32_t c = 0; c < 2; ++c) {
            if (outputs[c] != nullptr) std::fill_n(outputs[c], samples, 0.0f);
        }
        return;
    }

    if (st->host != nullptr) {
        st->lastProcessLevel =
            static_cast<int32_t>(st->host(self, VST_HOST_OPCODE_GET_ACTIVE_THREAD, 0, 0, nullptr, 0.0f));
        const auto tiPtr = st->host(self, Vst2HostExtOpcode::GetTime, 0, Vst2TimeInfoFlag::TempoValid, nullptr, 0.0f);
        if (tiPtr != 0) {
            const auto* ti = reinterpret_cast<const Vst2TimeInfo*>(tiPtr);
            if (ti->tempo > 0.0) st->lastTempo = ti->tempo;
        }
    }

    const auto& prog = st->activeProgram();
    const int32_t work = static_cast<int32_t>(std::lround(prog.workNorm * 4096.0f));
    const float gain = prog.gain;
    const double hz = midiNoteHz(st->pitch);
    const double inc = nota::math::tau<double> * hz / (st->sampleRate > 0.0 ? st->sampleRate : 44100.0);

    for (int32_t i = 0; i < samples; ++i) {
        for (int32_t k = 0; k < work; ++k) st->oscState = std::sin(st->oscState + 0.01);
        const bool sounding = std::any_of(st->notes.begin(), st->notes.end(), [](bool on) { return on; });
        const float tone = sounding ? static_cast<float>(0.05 * std::sin(st->phase)) : 0.0f;
        st->phase += inc;
        if (st->phase >= nota::math::tau<double>) st->phase -= nota::math::tau<double>;

        const int32_t outCh = std::max<int32_t>(0, self->num_outputs);
        const int32_t inCh = std::max<int32_t>(0, self->num_inputs);
        for (int32_t c = 0; c < outCh; ++c) {
            const float inSample = (c < inCh && inputs != nullptr && inputs[c] != nullptr) ? inputs[c][i] : 0.0f;
            if (outputs[c] != nullptr) {
                outputs[c][i] = inSample * gain + tone * gain + static_cast<float>(st->oscState * 1e-9);
            }
        }
    }
    st->processing.clear(std::memory_order_release);
}

} // namespace

NOTA_VST2_EXPORT vst_effect_t* VST_FUNCTION_INTERFACE VSTPluginMain(vst_host_callback_t callback) {
    auto* st = new (std::nothrow) ProbeState{};
    if (st == nullptr) return nullptr;
    st->host = callback;

    auto& fx = st->effect;
    fx.magic_number = kVst2MagicNumber;
    fx.control = &probeControl;
    fx.process = &probeProcess;
    fx.process_float = &probeProcess;
    fx.set_parameter = &probeSetParam;
    fx.get_parameter = &probeGetParam;
    fx.num_programs = 2;
    fx.num_params = 2;
    fx.num_inputs = 2;
    fx.num_outputs = 2;
    fx.flags =
        VST_EFFECT_FLAG_SUPPORTS_FLOAT | VST_EFFECT_FLAG_INSTRUMENT | VST_EFFECT_FLAG_CHUNKS | VST_EFFECT_FLAG_EDITOR;
    fx.input_output_ratio = 1.0f;
    fx.effect_internal = st;
    fx.unique_id = 0x4E563250; // 'NV2P'
    fx.version = 1000;
    return &fx;
}

#if defined(__APPLE__)
NOTA_VST2_EXPORT vst_effect_t* VST_FUNCTION_INTERFACE main_macho(vst_host_callback_t callback) {
    return VSTPluginMain(callback);
}
#endif
#if defined(_WIN32)
NOTA_VST2_EXPORT vst_effect_t* VST_FUNCTION_INTERFACE MAIN(vst_host_callback_t callback) {
    return VSTPluginMain(callback);
}
#endif
