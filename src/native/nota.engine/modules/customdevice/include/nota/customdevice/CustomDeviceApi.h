// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CustomDeviceApi — the custom device module's public surface (specs/127 step 4): load and
// verify a device program (contracts/device-program.md), the intrinsic catalogue the
// managed compiler reads, the Custom audio effect, MIDI effect and instrument hosts, and the
// module's self-tests. The program's memory is allocated on the message thread at load; the
// audio thread only runs it.

#pragma once

#include "nota/customdevice/Export.h"

#include <cstdint>
#include <memory>
#include <string>

namespace nota::dsp {
class Device;
class Instrument;
class MidiDevice;
} // namespace nota::dsp

namespace nota::customdevice {

/// Why a program was refused (NotaCustomError in the C ABI).
enum class ErrorCode : int32_t {
    None = 0,
    BadHeader = 1,    // magic or format version unknown
    BadSection = 2,   // a section missing, overrunning or malformed
    BadOpcode = 3,    // an opcode unknown, or not allowed for the kind
    BadIndex = 4,     // a register, constant, state, buffer, parameter or site out of range
    BadJump = 5,      // a jump backward or out of its entry or loop body
    BadLoop = 6,      // a loop over 256 iterations or nested deeper than 4
    BadIntrinsic = 7, // an intrinsic id unknown, or its arity or state size differs
    BadEntry = 8,     // an entry point that does not fit the kind
    OverCost = 9,     // an entry over its static cost bound
    OverMemory = 10,  // state and buffers over 1 MiB for one instance
};

struct LoadError {
    ErrorCode code = ErrorCode::None;
    int32_t codeOffset = -1; // the instruction it is about, when there is one
    std::string message;
};

/// A verified program with one instance's memory, ready to hand to a custom device.
class LoadedProgram;

struct LoadedProgramDeleter {
    NOTA_CUSTOMDEVICE_API void operator()(LoadedProgram* p) const noexcept;
};
using ProgramPtr = std::unique_ptr<LoadedProgram, LoadedProgramDeleter>;

/// Verify `bytes` and allocate one instance for `sampleRate`. Message thread; allocates.
NOTA_CUSTOMDEVICE_API ProgramPtr loadProgram(const uint8_t* bytes, int32_t length, double sampleRate, LoadError& error);

/// The intrinsic catalogue for a kind (0 audio, 1 MIDI, 2 instrument) as UTF-8 JSON.
NOTA_CUSTOMDEVICE_API std::string intrinsicsJson(int32_t kind);

/// Fault states a custom device reports (contracts/c-abi.md).
enum class Fault : int32_t {
    Running = 0,
    NonFinite = 1,
    Dropout = 2,
    Untrusted = 3,
    NoProgram = 4,
    Overrun = 5,
};

/// What the C ABI drives on a Custom device. Every call is message-thread only and none
/// blocks the audio thread; reads are lock-free.
class NOTA_CUSTOMDEVICE_API ICustomDevice {
  public:
    virtual ~ICustomDevice();

    /// Take ownership of `program`; it replaces the current one on the audio thread with a
    /// 10 ms cross-fade. Parameter values carry over by parameter id. False, and nothing
    /// changes, when the program is for another kind of device (programKind()).
    virtual bool setProgram(ProgramPtr program) = 0;
    /// The kind of program this device runs: 0 audio effect, 1 MIDI effect, 2 instrument.
    virtual int32_t programKind() const noexcept = 0;
    virtual Fault fault(double* atBeat, float* overrunMs, int32_t* codeOffset) const = 0;
    virtual void clearFault() = 0;
    virtual void setTrusted(bool trusted) = 0;
    virtual int32_t tapRead(int32_t tapId, float* out, int32_t maxN) const = 0;
    /// The share of a block's duration its program takes, smoothed over the last live blocks
    /// (0 when it does not run; above 1 the audio drops out). Measured in real time only.
    virtual float load() const = 0;
    /// The fingerprint (SHA-256) of the program the device should run: the last one set, or
    /// the one restored state names (undo, a project opening). All zero when none.
    virtual void fingerprint(uint8_t out[32]) const = 0;
    /// The fingerprint of the program it runs now; differs from fingerprint() until the
    /// program restored state names is set.
    virtual void runningFingerprint(uint8_t out[32]) const = 0;
    /// A parameter slot's default, normalised (a fresh device of this kind cannot know it).
    virtual float paramDefault(int32_t slot) const = 0;
    /// A parameter slot's value in its display unit (Hz, dB, ms…).
    virtual void paramDisplay(int32_t slot, double* value) const = 0;
    /// Load audio into sample slot 0..7 (instruments; copies it, the audio thread takes it at
    /// its next block). `frames` 0 empties the slot. `fingerprint32` (may be null) names the
    /// audio in the device's saved state, as a program's fingerprint names its program. False
    /// when the device has no slots or the arguments are out of range.
    virtual bool setSample(int32_t /*slot*/, const float* /*interleaved*/, int32_t /*frames*/, int32_t /*channels*/,
        double /*rate*/, const uint8_t* /*fingerprint32*/) {
        return false;
    }
    /// A sample slot's fingerprint: `which` 0 the audio the state names (the last set, or the one
    /// restored state names after undo or a project opening), 1 the audio loaded now. False when
    /// the device has no sample slots.
    virtual bool sampleFingerprint(int32_t /*slot*/, int32_t /*which*/, uint8_t* /*out32*/) const { return false; }
};

/// The ICustomDevice of a device, or null when it is not a custom device.
NOTA_CUSTOMDEVICE_API ICustomDevice* asCustomDevice(dsp::Device* device) noexcept;
NOTA_CUSTOMDEVICE_API ICustomDevice* asCustomDevice(dsp::MidiDevice* device) noexcept;
NOTA_CUSTOMDEVICE_API ICustomDevice* asCustomDevice(dsp::Instrument* device) noexcept;

/// A new Custom audio effect: pass-through until a program is set.
NOTA_CUSTOMDEVICE_API std::shared_ptr<dsp::Device> makeCustomAudioEffect();

/// A new Custom MIDI effect (specs/127 step 5): passes notes through until a program is set.
NOTA_CUSTOMDEVICE_API std::shared_ptr<dsp::MidiDevice> makeCustomMidiEffect();

/// A new Custom instrument (specs/127 step 6): silent until a program is set.
NOTA_CUSTOMDEVICE_API std::shared_ptr<dsp::Instrument> makeCustomInstrument();

/// While at least one guard lives, renders are offline (export, tests): a dropout never
/// blames a custom device then (FR-026). Any thread.
class NOTA_CUSTOMDEVICE_API OfflineRenderGuard {
  public:
    OfflineRenderGuard() noexcept;
    ~OfflineRenderGuard();
    OfflineRenderGuard(const OfflineRenderGuard&) = delete;
    OfflineRenderGuard& operator=(const OfflineRenderGuard&) = delete;
};

/// The module's self-tests (T079): returns the number of failures, a line per check in `report`.
NOTA_CUSTOMDEVICE_API int32_t runSelfTests(std::string& report);

} // namespace nota::customdevice
