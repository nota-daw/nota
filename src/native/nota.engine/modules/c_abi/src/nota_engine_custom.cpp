// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// C ABI for custom devices (specs/127 steps 4–6, contracts/c-abi.md): load and verify a device
// program, hand it to a Custom device, load an instrument's samples, read faults and taps.

#include "nota/nota_engine.h"
#include "nota/customdevice/CustomDeviceApi.h"
#include "nota/engine/Device.h"
#include "nota/engine/DeviceChain.h"
#include "nota/engine/Engine.h"
#include "nota/engine/Track.h"
#include "nota/engine/Rack.h"
#include "nota/engine/RackChain.h"
#include "nota_engine_internal.h"

#include <algorithm>
#include <cstdint>
#include <cstring>
#include <memory>
#include <string>
#include <utility>
#include <vector>

struct NotaCustomProgram {
    nota::customdevice::ProgramPtr program;
};

namespace {

using nota::customdevice::ICustomDevice;

// The default rate a program is made for; the device rebuilds it for its own rate.
constexpr double kLoadRate = 48000.0;

ICustomDevice* customAt(const NotaEngine* e, int32_t trackId, int32_t chain, int32_t deviceIndex) {
    if (e == nullptr) return nullptr;
    // The track's instrument: chain 0, device −1.
    if (chain == 0 && deviceIndex == -1)
        return nota::c_abi::trackHandle(nota::c_abi::ceng(e), trackId).devices().instrument().custom();
    if (deviceIndex < 0) return nullptr;
    // Zero is the track chain, one its MIDI effects. For rack children, chain encodes the rack
    // address + 2 and the high 16 bits of deviceIndex select its chain (low 16 bits the effect).
    if (chain == 1)
        return nota::c_abi::trackHandle(nota::c_abi::ceng(e), trackId).devices().midiEffect(deviceIndex).custom();
    if (chain != 0) {
        if (chain < 0 && chain > nota::engine::kNestedRackBase + 2) return nullptr;
        if (chain < INT32_MIN + 2) return nullptr;
        return nota::c_abi::rackHandle(nota::c_abi::ceng(e), trackId, chain - 2)
            .chain(deviceIndex >> 16)
            .custom(deviceIndex & 0xffff);
    }
    return nota::c_abi::trackHandle(nota::c_abi::ceng(e), trackId).devices().device(deviceIndex).custom();
}

int32_t copyOut(const std::string& s, char* out, int32_t capacity) {
    if (out != nullptr && capacity > 0) {
        const size_t n = std::min(s.size(), static_cast<size_t>(capacity - 1));
        std::memcpy(out, s.data(), n);
        out[n] = '\0';
    }
    return static_cast<int32_t>(s.size());
}

} // namespace

extern "C" {

int32_t nota_engine_custom_intrinsics_json(NotaEngine* /*engine*/, int32_t kind, char* out, int32_t capacity) {
    return copyOut(nota::customdevice::intrinsicsJson(kind), out, capacity);
}

NotaCustomProgram* nota_engine_custom_program_load(
    NotaEngine* /*engine*/, const uint8_t* bytes, int32_t length, NotaCustomError* error) {
    nota::customdevice::LoadError err;
    auto program = nota::customdevice::loadProgram(bytes, length, kLoadRate, err);
    if (error != nullptr) {
        error->code = static_cast<int32_t>(err.code);
        error->code_offset = err.codeOffset;
        copyOut(err.message, error->message, static_cast<int32_t>(sizeof error->message));
    }
    if (!program) return nullptr;
    auto handle = std::make_unique<NotaCustomProgram>();
    handle->program = std::move(program);
    return handle.release();
}

void nota_engine_custom_program_free(NotaCustomProgram* program) {
    std::unique_ptr<NotaCustomProgram> owned(program);
}

NotaResult nota_engine_custom_set(NotaEngine* e, int32_t track_id, int32_t chain, int32_t device_index,
    NotaCustomProgram* program, int32_t checkpoint) {
    std::unique_ptr<NotaCustomProgram> owned(program);
    ICustomDevice* device = customAt(e, track_id, chain, device_index);
    if (device == nullptr || !owned || !owned->program) return NOTA_ERR_INVALID_ARG;
    if (chain > 1 && checkpoint != 0) return NOTA_ERR_INVALID_ARG;
    auto track = nota::c_abi::trackHandle(nota::c_abi::eng(e), track_id);
    const auto oldLatency = track.latencySamples();
    if (device_index == -1) { // the instrument: undo swaps its whole state
        auto inst = track.devices().instrument();
        std::vector<uint8_t> before;
        if (checkpoint != 0) {
            before.resize(static_cast<size_t>(std::max(0, inst.getState(nullptr, 0))));
            inst.getState(before.data(), static_cast<int32_t>(before.size()));
        }
        if (!device->setProgram(std::move(owned->program))) return NOTA_ERR_INVALID_ARG;
        if (checkpoint != 0) inst.recordInstrumentState(-1, before.data(), static_cast<int32_t>(before.size()));
        return NOTA_OK;
    }
    auto handle = chain == 0   ? track.devices().device(device_index)
                  : chain == 1 ? track.devices().midiEffect(device_index)
                               : nota::Engine::Device{};
    std::vector<uint8_t> before;
    if (checkpoint != 0 && chain == 1) before = handle.midiGetState(); // a MIDI effect's state blob
    else if (checkpoint != 0) {
        before.resize(static_cast<size_t>(std::max(0, handle.getState(nullptr, 0))));
        handle.getState(before.data(), static_cast<int32_t>(before.size()));
    }
    if (!device->setProgram(std::move(owned->program))) return NOTA_ERR_INVALID_ARG;
    if (track.latencySamples() != oldLatency) track.refreshDelayCompensation();
    if (checkpoint != 0) handle.recordStateStep(before.data(), static_cast<int32_t>(before.size()));
    return NOTA_OK;
}

NotaResult nota_engine_custom_buffer_set(NotaEngine* e, int32_t track_id, int32_t chain, int32_t device_index,
    int32_t buffer_id, const float* interleaved, int32_t frames, int32_t channels, double sample_rate,
    const uint8_t* fingerprint32) {
    ICustomDevice* device = customAt(e, track_id, chain, device_index);
    if (device == nullptr) return NOTA_ERR_INVALID_ARG;
    return device->setSample(buffer_id, interleaved, frames, channels, sample_rate, fingerprint32)
               ? NOTA_OK
               : NOTA_ERR_INVALID_ARG;
}

int32_t nota_engine_custom_buffer_fingerprint(const NotaEngine* e, int32_t track_id, int32_t chain,
    int32_t device_index, int32_t buffer_id, int32_t which, uint8_t* out32) {
    const ICustomDevice* device = customAt(e, track_id, chain, device_index);
    return device != nullptr && device->sampleFingerprint(buffer_id, which, out32) ? 1 : 0;
}

int32_t nota_engine_custom_fault(const NotaEngine* e, int32_t track_id, int32_t chain, int32_t device_index,
    double* at_beat, float* overrun_ms, int32_t* code_offset) {
    const ICustomDevice* device = customAt(e, track_id, chain, device_index);
    return device != nullptr ? static_cast<int32_t>(device->fault(at_beat, overrun_ms, code_offset)) : -1;
}

void nota_engine_custom_clear_fault(NotaEngine* e, int32_t track_id, int32_t chain, int32_t device_index) {
    if (ICustomDevice* device = customAt(e, track_id, chain, device_index)) device->clearFault();
}

void nota_engine_custom_set_trusted(
    NotaEngine* e, int32_t track_id, int32_t chain, int32_t device_index, int32_t trusted) {
    if (ICustomDevice* device = customAt(e, track_id, chain, device_index)) device->setTrusted(trusted != 0);
}

int32_t nota_engine_custom_tap_read(const NotaEngine* e, int32_t track_id, int32_t chain, int32_t device_index,
    int32_t tap_id, float* out, int32_t max_n) {
    const ICustomDevice* device = customAt(e, track_id, chain, device_index);
    return device != nullptr ? device->tapRead(tap_id, out, max_n) : 0;
}

float nota_engine_custom_load(const NotaEngine* e, int32_t track_id, int32_t chain, int32_t device_index) {
    const ICustomDevice* device = customAt(e, track_id, chain, device_index);
    return device != nullptr ? device->load() : -1.0f;
}

int32_t nota_engine_custom_fingerprint(
    const NotaEngine* e, int32_t track_id, int32_t chain, int32_t device_index, int32_t which, uint8_t* out32) {
    const ICustomDevice* device = customAt(e, track_id, chain, device_index);
    if (device == nullptr || out32 == nullptr) return 0;
    if (which == 1) device->runningFingerprint(out32);
    else
        device->fingerprint(out32);
    return 1;
}

int32_t nota_engine_custom_param_display(
    const NotaEngine* e, int32_t track_id, int32_t chain, int32_t device_index, int32_t slot, double* value) {
    const ICustomDevice* device = customAt(e, track_id, chain, device_index);
    if (device == nullptr || value == nullptr) return 0;
    device->paramDisplay(slot, value);
    return 1;
}

int32_t nota_engine_custom_self_test(char* out, int32_t capacity) {
    std::string report;
    const int32_t failures = nota::customdevice::runSelfTests(report);
    copyOut(report, out, capacity);
    return failures;
}

} // extern "C"
