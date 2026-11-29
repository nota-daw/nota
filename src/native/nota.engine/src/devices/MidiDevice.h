// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MIDI effect interface. A MidiDevice transforms the note-event stream *before*
// the instrument (unlike Device, which processes the audio buffer after it). Like
// Instrument/Device it is a stable, audio-thread-owned object shared across graph
// snapshots — its live state (an arpeggiator's held chord, step phase, pending
// note-offs) must survive structural edits. The engine builds the block's sorted
// note events, runs them through each track's midiEffects chain, then re-sorts and
// drives the instrument (see Engine::renderInstrumentRaw). JUCE-free.

#pragma once

#include "RoutingInputActivity.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota {

// A note event with a sample offset within the block. Same layout as the local
// event struct the render paths already sort and feed to the instrument, so a
// MidiDevice's output drives that segment loop with no conversion.
struct MidiEv {
    int32_t off;      // sample offset within the block
    bool on;          // true = note-on, false = note-off
    int32_t pitch;    // 0..127
    float vel;        // 0..1 (note-on)
    float dur = 0.0f; // note-on from a clip: its length in beats (0 = unknown, e.g. played live).
                      // Lets a device that needs the length up front (Nota Length's Gate %) use it.
};

// Held notes immediately before a block's events. Repeated pitches and notes
// in multiple octaves can overlap, so a pitch class stays set until its last off.
struct MidiKeyNotes {
    int mask = 0;
    std::array<uint16_t, 128> held{};

    void apply(const MidiEv& event) {
        if (event.pitch < 0 || event.pitch >= int(held.size())) return;
        auto& count = held[event.pitch];
        const int pitchClass = event.pitch % 12;
        if (event.on && event.vel > 0) {
            if (count < UINT16_MAX) ++count;
            mask |= 1 << pitchClass;
        } else if (count && --count == 0) {
            for (int pitch = pitchClass; pitch < int(held.size()); pitch += 12)
                if (held[pitch]) return;
            mask &= ~(1 << pitchClass);
        }
    }
};

class RackCore;

// A new MIDI device's MidiDevice::lineage().
inline uint64_t nextMidiDeviceLineage() {
    static std::atomic<uint64_t> next{0};
    return next.fetch_add(1, std::memory_order_relaxed) + 1;
}

class MidiDevice {
  public:
    RoutingInputActivity outputActivity;
    // The rack behind this device, if it is one (specs/044): a virtual call where the audio
    // thread walks rack chains every block, instead of a dynamic_cast per device.
    virtual const RackCore* asRack() const { return nullptr; }
    virtual ~MidiDevice() = default;

    // Which device this is, across the copies an edit swaps into its slot (a rack fork, a
    // loaded state): a new object gets a new id, a copy is given its source's. Take retry
    // finds a device's automation by it. Message thread only.
    uint64_t lineage() const { return lineage_; }
    void inheritLineage(uint64_t id) { lineage_ = id; }

    virtual void setSampleRate(double sr, int32_t /*maxBlock*/) {}

    // Transform `in` (nIn sorted events) into `out` (writing at most maxOut events,
    // set nOut). beatStart is the block's start position in beats (transport when
    // playing, an internal accumulator when stopped-but-live, or the slot clock in
    // Session); spb = samples per beat; playing distinguishes those clock domains.
    virtual void process(const MidiEv* in, int nIn, MidiEv* out, int& nOut, int maxOut, int32_t frames,
        double beatStart, double spb, bool playing) = 0;

    // Flush all live state (held notes, pending offs, phase) WITHOUT touching params.
    // Called at transport stop / seek / session slot switch, alongside the
    // instrument's allNotesOff, to avoid ghost/stuck notes across clock changes.
    virtual void reset() {}

    // The transport loop wrapped: beatStart jumps by deltaBeats (−loop length) while time
    // runs on. A device keeping state in transport beats (pending offs, pattern phase) shifts
    // it by deltaBeats so it carries on across the seam — held keys and all (#29).
    virtual void timeJump(double /*deltaBeats*/) {}

    // True when this MIDI device holds no active notes or scheduled delayed events across silence.
    virtual bool isIdle() const { return true; }

    // Built-in identity (0 = Arpeggiator), or -1 for a future hosted MIDI plugin.
    virtual int32_t midiKind() const { return -1; }
    virtual const char* displayName() const { return "MidiDevice"; }

    // Generic float parameter interface (same shape as Device): plain floats in
    // [min,max], atomic + lock-free get/set (UI thread <-> audio thread).
    virtual int32_t paramCount() const { return 0; }
    virtual const char* paramName(int32_t index) const {
        (void)index;
        return "";
    }
    virtual float paramMin(int32_t index) const {
        (void)index;
        return 0.0f;
    }
    virtual float paramMax(int32_t index) const {
        (void)index;
        return 1.0f;
    }
    virtual float getParam(int32_t index) const {
        (void)index;
        return 0.0f;
    }
    virtual void setParam(int32_t index, float value) {
        (void)index;
        (void)value;
    }

    // Live telemetry for editors: the last note-on this device remapped, input and output
    // value (Nota Scale IN→OUT pitch, Nota Velocity IN→OUT velocity). -1 = none / not
    // exposed. Message-thread read of an audio-thread snapshot.
    virtual int32_t midiLastIn() const { return -1; }
    virtual int32_t midiLastOut() const { return -1; }

    // A float scope buffer for the editor (e.g. Nota Velocity's recent in/out pairs). Writes
    // up to maxN floats into out, returns the count. 0 = no scope. Message-thread read.
    virtual int32_t midiScope(float* /*out*/, int32_t /*maxN*/) const { return 0; }

    // An editor command (e.g. Nota Arp: 1 = restart the pattern). Message thread; the
    // device hands it to the audio thread itself (an atomic flag). Unknown = ignored.
    virtual void midiCommand(int32_t /*cmd*/) {}

    // Deep copy for track duplication (rebuilt by midiKind() + copied params by the
    // engine; live state starts fresh). Returns nullptr if the engine should handle it.
    virtual std::shared_ptr<MidiDevice> clone() const { return nullptr; }

    // Opaque state for project save/restore (default: params-only via the engine).
    virtual std::vector<uint8_t> getState() const { return {}; }
    virtual void setState(const uint8_t* data, int32_t size) {
        (void)data;
        (void)size;
    }

    // Bypass: when true, process() passes input through unchanged.
    bool bypassed() const { return bypassed_.load(std::memory_order_relaxed); }
    void setBypassed(bool b) { bypassed_.store(b, std::memory_order_relaxed); }

    // Fold (specs/022): drawn as a narrow strip in the Devices panel. Message thread only.
    bool folded() const { return folded_; }
    void setFolded(bool f) { folded_ = f; }

    // The preset this device was loaded from (specs/048): an engine preset tag index, 0 = none.
    int32_t presetTag() const { return presetTag_; }
    void setPresetTag(int32_t t) { presetTag_ = t; }

    // Map/CC routing: a device (the arpeggiator) can drive a target audio-device param
    // on the same track from its per-step CC lane. destDevice = the track's audio-device
    // chain index (-2 = no routing), destParam = that device's param index, depth 0..1
    // scales the modulation; ccValue() is the current normalized CC value (0..1). The
    // engine reads these each block after the MIDI chain and writes the target param.
    virtual int32_t ccDestDevice() const { return -2; }
    virtual int32_t ccDestParam() const { return -1; }
    virtual float ccDepth() const { return 0.0f; }
    virtual float ccValue() const { return 0.0f; }
    virtual void setCcDest(int32_t /*destDevice*/, int32_t /*destParam*/) {}
    // A target grouped into a rack (specs/044): destDevice is then the rack's index in the
    // chain and (chainUid, slot) its child, as a nested automation lane. setCcDest resets these.
    virtual uint64_t ccDestChainUid() const { return 0; }
    virtual int32_t ccDestSlot() const { return -1; }
    virtual void setCcDestNested(uint64_t /*chainUid*/, int32_t /*slot*/) {}
    virtual void setCcDepth(float /*depth*/) {}

  private:
    std::atomic<bool> bypassed_{false};
    bool folded_ = false;
    int32_t presetTag_ = 0;
    uint64_t lineage_ = nextMidiDeviceLineage();
};


} // namespace nota
