// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// External MIDI (specs/115): the engine's instrument calls back into MIDI bytes. Every call
// below runs on the audio thread except allNotesOff (any thread: it only raises a flag) and the
// state / clone calls (message thread). Nothing here allocates or locks while rendering (AR-6).
// Fix (dropped releases): a release the ring cannot take — a Note Off, a pedal-up CC
// (64/66/67 under 64) or an all-notes CC 120/123 — is no longer dropped: it is parked and
// retried ahead of any newer message, and the MPE channel book is only released once the
// release is queued or parked, so a full ring cannot leave a hanging note or pedal on the synth.
// Everything else (Note On, bend, pressure, other CCs) stays droppable: the next message of
// its stream corrects it, so a drop is only ever a transient glitch. The MPE setup is marked
// sent only once fully queued (retried otherwise), and a flush's pedal-lift is undone for
// pedals the player still holds (a deferred re-press, never past a stop's deliberate lift).

#include "nota/devices/ExternalMidi.h"

#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/dsp/rt/MidiControllerTypes.h"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace nota::devices {

using namespace nota::dsp;

std::atomic<int32_t> ExternalMidi::sLive{0};

namespace {
uint8_t u7(float v) {
    return static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(v * 127.0f)), 0, 127));
}
// A message whose loss would leave the synth hanging: Note Off, pedal-up (CC 64/66/67 under
// 64) or an all-notes/all-sound reset (CC 120/123). Everything else may drop transiently.
bool isRelease(uint8_t s, uint8_t d1, uint8_t d2) {
    const uint8_t type = static_cast<uint8_t>(s & 0xF0);
    if (type == 0x80) return true;
    if (type != 0xB0) return false;
    if (d1 == 120 || d1 == 123) return true;
    return (d1 == 64 || d1 == 66 || d1 == 67) && d2 < 64;
}

// −1..+1 → a 14-bit pitch-bend value.
int bend14(float v) {
    return std::clamp(static_cast<int>(std::lround((v + 1.0f) * 8191.5f)), 0, 16383);
}

// The three pedals tracked per channel: bit 0 CC64 (sustain), 1 CC66 (sostenuto), 2 CC67
// (una corda) — in pedalsHeld_ and in the pedal-up restores (a flush's aftermath, an unmute).
constexpr uint8_t kPedalCc[3] = {64, 66, 67};
} // namespace

ExternalMidi::ExternalMidi(std::string outputUid, int32_t channel, std::string outputName, std::string roleId)
    : uid_(std::move(outputUid)), name_(std::move(outputName)), role_(std::move(roleId)) {
    sLive.fetch_add(1, std::memory_order_relaxed);
    channel_ = channel >= 0 && channel <= 16 ? channel : 1;
    for (uint8_t i = 0; i < 15; ++i) lru_[i] = static_cast<uint8_t>(i + 1); // member channels 2..16 (0-based 1..15)
}

// ---- timing --------------------------------------------------------------------------------

// When an event at eventOffset is due: the block's start, plus the frames rendered so far this
// block, plus the offset. A new block (the clock's serial moved on) starts counting again.
uint64_t ExternalMidi::dueNow() {
    const MidiRenderClock* c = clock_.load(std::memory_order_acquire);
    if (!c) return 0;
    const uint32_t s = c->serial.load(std::memory_order_acquire);
    if (s != serialSeen_) {
        serialSeen_ = s;
        framesIntoBlock_ = 0;
    }
    const double sr = c->sampleRate.load(std::memory_order_relaxed);
    const double frames = static_cast<double>(framesIntoBlock_ + std::max(0, eventOffset));
    return c->blockNs.load(std::memory_order_relaxed) + static_cast<uint64_t>(frames * 1e9 / (sr > 0.0 ? sr : sr_));
}

bool ExternalMidi::queueBytes(uint8_t s, uint8_t d1, uint8_t d2, uint8_t len) {
    OutMidiEv e;
    e.dueNs = dueNow();
    const MidiRenderClock* c = clock_.load(std::memory_order_relaxed);
    e.realtime = c && c->realtime.load(std::memory_order_relaxed) ? 1 : 0;
    e.len = len;
    e.b[0] = s;
    e.b[1] = d1;
    e.b[2] = d2;
    return ring_.push(e);
}

bool ExternalMidi::parkRelease(uint8_t s, uint8_t d1, uint8_t d2, uint8_t len) {
    if (pendingReleaseN_ == kMaxPendingOffs) {
        dropped.fetch_add(1, std::memory_order_relaxed);
        // The parking list is saturated while the ring stays full, so the releases queued
        // behind it cannot drain for now. The release this list cannot take is still owed
        // at the synth: request a flush — the MIDI out thread then releases everything the
        // route holds, covering what this list could not (the notes are booked there).
        pendingFlush_.store(true, std::memory_order_release);
        // That flush also lifts the pedals at the synth while the player may still hold
        // them: the restore is deferred (repressPedalsPending_), retried until every held
        // pedal is really queued again.
        repressPedalsPending_ = true;
        return false;
    }
    pendingReleases_[pendingReleaseN_++] = {s, d1, d2, len};
    return true;
}

// The overflow flush lifted the pedals at the synth; one the player still holds goes down
// again before any new note, or what they play next would not sustain. Runs only once the
// flush is queued and the parked releases drained — a pedal-down must never overtake a
// parked note-off (the synth would capture the note). The ring's FIFO ordering then puts
// the re-press after the flush's pedal-ups. Returns true when every held pedal is queued.
bool ExternalMidi::repressHeldPedals() {
    if (!repressPedalsPending_ || silenced_ || pendingFlush_.load(std::memory_order_acquire) || pendingReleaseN_ != 0)
        return false;
    for (uint8_t ch = 0; ch < 16; ++ch)
        for (int p = 0; p < 3; ++p)
            if ((pedalsHeld_[ch] >> p) & 1u)
                // A ring still short of room leaves the flag up: retried at the next
                // audio-thread entry, ahead of any newer message (a duplicate press of a
                // pedal already re-queued is harmless — same value).
                if (!queueBytes(static_cast<uint8_t>(0xB0 | ch), kPedalCc[p], 127, 3)) return false;
    repressPedalsPending_ = false;
    return true;
}

void ExternalMidi::retryReleases() {
    if (silenced_ || pendingFlush_.load(std::memory_order_acquire)) return;
    while (pendingReleaseN_ > 0u) {
        const PendingRelease p = pendingReleases_[0];
        if (!queueBytes(p.status, p.d1, p.d2, p.len)) return;
        for (uint8_t i = 1; i < pendingReleaseN_; ++i) pendingReleases_[i - 1] = pendingReleases_[i];
        --pendingReleaseN_;
    }
}

bool ExternalMidi::push(uint8_t s, uint8_t d1, uint8_t d2, uint8_t len) {
    takePendingFlush();
    retryReleases();
    repressHeldPedals();
    if (silenced_) return false; // a track that can't be heard sends the synth nothing
    const bool release = isRelease(s, d1, d2);
    const bool flushPending = pendingFlush_.load(std::memory_order_acquire);
    // Nothing overtakes a pending release, a parked one or the pedals' restore — but a
    // release itself goes through: at the synth the pedal is up until the re-press lands,
    // so a Note Off sent now releases exactly as it should.
    if (!release && (flushPending || pendingReleaseN_ > 0 || repressPedalsPending_)) {
        dropped.fetch_add(1, std::memory_order_relaxed);
        return false;
    }
    if (channel_ == kKeepChannels && !mpeConfigured_ && !mpeConfiguring_) sendMpeConfig();
    if (!flushPending && queueBytes(s, d1, d2, len)) return true;
    if (!release) {
        dropped.fetch_add(1, std::memory_order_relaxed);
        return false;
    }
    return parkRelease(s, d1, d2, len);
}

bool ExternalMidi::pushFlush() {
    OutMidiEv e;
    e.dueNs = dueNow();
    const MidiRenderClock* c = clock_.load(std::memory_order_relaxed);
    e.realtime = c && c->realtime.load(std::memory_order_relaxed) ? 1 : 0;
    e.len = 0;
    if (!ring_.push(e)) {
        // A full ring must not lose the release of notes already queued: it stays pending,
        // retried each block before any new message, and the channel books stay as they are.
        pendingFlush_.store(true, std::memory_order_release);
        return false;
    }
    // The MIDI out thread releases what was sent; parked note-offs are covered by that release.
    mpeChan_.fill(0);
    mpeCount_.fill(0);
    chanUse_.fill(0);
    pendingReleaseN_ = 0;
    return true;
}

void ExternalMidi::takePendingFlush() {
    if (pendingFlush_.exchange(false, std::memory_order_acq_rel)) pushFlush();
}

void ExternalMidi::flushFromAudio() {
    pendingFlush_.store(false, std::memory_order_relaxed);
    pushFlush();
}

void ExternalMidi::setSilenced(bool silenced) {
    if (silenced && !silenced_) {
        repressPedalsPending_ = false; // the unmute path restores the pedals itself
        flushFromAudio();
    }
    const bool unmuted = !silenced && silenced_;
    silenced_ = silenced;
    if (!unmuted) return;
    // Going silent released the pedals at the synth; one the player still holds goes down again
    // before any new note, or what they play next would not sustain.
    for (uint8_t ch = 0; ch < 16; ++ch)
        for (int p = 0; p < 3; ++p)
            if ((pedalsHeld_[ch] >> p) & 1u) push(static_cast<uint8_t>(0xB0 | ch), kPedalCc[p], 127, 3);
}

void ExternalMidi::allNotesOff() {
    // A stop's flush lifts the pedals on purpose (Sustain off, specs/115): a pedal restore
    // left pending by an earlier overflow must not fire after it and sustain past the stop.
    repressPedalsPending_ = false;
    pendingFlush_.store(true, std::memory_order_release);
}

void ExternalMidi::render(float* out, int32_t frames) {
    takePendingFlush();
    retryReleases();
    repressHeldPedals(); // no new message needed: the retry also runs once per block
    if (out && frames > 0) std::memset(out, 0, sizeof(float) * static_cast<size_t>(frames) * 2);
    (void)dueNow(); // syncs the block counter before advancing it
    framesIntoBlock_ += std::max(0, frames);
}

// ---- channels ------------------------------------------------------------------------------

uint8_t ExternalMidi::master() const {
    if (eventChannel >= 1 && eventChannel <= 16)
        return static_cast<uint8_t>(eventChannel - 1); // an articulation's channel
    return channel_ == kKeepChannels ? 0 : static_cast<uint8_t>(channel_ - 1);
}

int32_t ExternalMidi::controllerChannel(int32_t channel) const {
    if (channel >= 1 && channel <= 16) return channel; // an addressed or articulation channel
    return channel_ == kKeepChannels ? 1 : channel_;   // master(): MPE's master is channel 1
}

uint8_t ExternalMidi::chanFor(int32_t pitch) const {
    if (channel_ != kKeepChannels || eventChannel != 0) return master();
    const uint8_t c = pitch >= 0 && pitch < 128 ? mpeChan_[static_cast<size_t>(pitch)] : 0;
    return c; // 0 = not sounding: the master channel
}

// The MPE Configuration Message (RPN 6) on channel 1: a lower zone of 15 member channels.
// The flag is set only once every message is really queued: under the gates (a pending flush,
// parked releases, a pending pedal restore) a config message would be dropped, and a setup
// marked sent but never delivered would leave the synth's MPE zone misconfigured until the
// device (re)appears. The retry happens on the next push — with a re-entry guard, since our
// own pushes would otherwise recurse back into this function while the flag is still unset.
void ExternalMidi::sendMpeConfig() {
    mpeConfiguring_ = true;
    for (const auto& m : kMpeConfig)
        if (!push(m[0], m[1], m[2], 3)) {
            mpeConfiguring_ = false;
            return; // retry from the start on the next push (a partial sequence re-sent is harmless)
        }
    mpeConfiguring_ = false;
    mpeConfigured_ = true; // ends in RPN null: later data entry goes nowhere
}

// A member channel handed to a new note starts from neutral: bend centred, no pressure, slide at
// its middle. Only a channel an earlier note moved needs it.
void ExternalMidi::neutralExpression(uint8_t ch) {
    if (ch >= exprDirty_.size() || !exprDirty_[ch]) return;
    exprDirty_[ch] = 0;
    push(static_cast<uint8_t>(0xE0 | ch), 0x00, 0x40, 3);
    push(static_cast<uint8_t>(0xD0 | ch), 0, 0, 2);
    push(static_cast<uint8_t>(0xB0 | ch), 74, 64, 3);
}

// ---- events --------------------------------------------------------------------------------

void ExternalMidi::noteOn(int32_t pitch, float velocity) {
    if (pitch < 0 || pitch > 127) return;
    takePendingFlush();
    if (silenced_) return; // nothing sent, nothing to book
    if (channel_ == kKeepChannels && eventChannel == 0) {
        const auto p = static_cast<size_t>(pitch);
        if (mpeCount_[p] < 255) ++mpeCount_[p];
        if (mpeChan_[p] == 0) {
            // The member channel freed longest ago that no note uses; all busy: share the oldest.
            size_t pick = 0;
            for (size_t i = 0; i < lru_.size(); ++i)
                if (chanUse_[lru_[i]] == 0) {
                    pick = i;
                    break;
                }
            const uint8_t ch = lru_[pick];
            std::rotate(lru_.begin() + static_cast<std::ptrdiff_t>(pick),
                lru_.begin() + static_cast<std::ptrdiff_t>(pick) + 1, lru_.end());
            mpeChan_[p] = ch;
            if (chanUse_[ch]++ == 0) neutralExpression(ch); // a shared channel keeps its sounding note's expression
        }
    }
    const uint8_t v = static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(velocity * 127.0f)), 1, 127));
    push(static_cast<uint8_t>(0x90 | chanFor(pitch)), static_cast<uint8_t>(pitch), v, 3);
}

void ExternalMidi::noteOffVelocity(int32_t pitch, float velocity) {
    if (pitch < 0 || pitch > 127) return;
    if (!push(static_cast<uint8_t>(0x80 | chanFor(pitch)), static_cast<uint8_t>(pitch), u7(velocity), 3)) return;
    if (channel_ == kKeepChannels && eventChannel == 0) {
        // Several sources can hold one pitch (MIDI fan-in): each note-on is owed its note-off on
        // the same member channel, so the channel is freed only with the last of them.
        const auto p = static_cast<size_t>(pitch);
        if (mpeCount_[p] > 0 && --mpeCount_[p] > 0) return;
        if (const uint8_t ch = mpeChan_[p]; ch != 0) {
            mpeChan_[p] = 0;
            if (chanUse_[ch] > 0) --chanUse_[ch];
        }
    }
}

void ExternalMidi::noteExpression(int32_t pitch, int32_t dim, float value) {
    if (pitch < 0) { // instrument-wide: the wheel (−1..+1), channel pressure, slide
        if (dim == ExprBend) controller(kCtlPitchWheel, value);
        else if (dim == ExprPressure)
            controller(kCtlChannelPressure, value);
        else if (dim == ExprSlide)
            controller(74, value);
        return;
    }
    if (pitch > 127) return;
    const bool member = channel_ == kKeepChannels && eventChannel == 0 && mpeChan_[static_cast<size_t>(pitch)] != 0;
    const uint8_t ch = chanFor(pitch);
    if (member) { // the note's own channel carries its expression (MPE)
        exprDirty_[ch] = 1;
        if (dim == ExprBend) {
            const int b = bend14(std::clamp(value / kMpeBendRange, -1.0f, 1.0f));
            push(static_cast<uint8_t>(0xE0 | ch), static_cast<uint8_t>(b & 0x7F), static_cast<uint8_t>(b >> 7), 3);
        } else if (dim == ExprPressure) {
            push(static_cast<uint8_t>(0xD0 | ch), u7(value), 0, 2);
        } else if (dim == ExprSlide) {
            push(static_cast<uint8_t>(0xB0 | ch), 74, u7(value), 3);
        }
        return;
    }
    // One channel for every note: only pressure has a per-note message (poly aftertouch).
    if (dim == ExprPressure) push(static_cast<uint8_t>(0xA0 | ch), static_cast<uint8_t>(pitch), u7(value), 3);
}

void ExternalMidi::controller(int32_t ctl, float value) {
    const uint8_t ch = master();
    if (ctl == kCtlPitchWheel) {
        const int b = bend14(std::clamp(value, -1.0f, 1.0f));
        push(static_cast<uint8_t>(0xE0 | ch), static_cast<uint8_t>(b & 0x7F), static_cast<uint8_t>(b >> 7), 3);
    } else if (ctl == kCtlChannelPressure) {
        push(static_cast<uint8_t>(0xD0 | ch), u7(value), 0, 2);
    } else if (ctl >= 0 && ctl < 128) {
        const int pedal = ctl == 64 ? 0 : ctl == 66 ? 1 : ctl == 67 ? 2 : -1;
        if (pedal >= 0) { // tracked while silenced too: an unmute restores it (setSilenced)
            const auto bit = static_cast<uint8_t>(1u << pedal);
            pedalsHeld_[ch] = static_cast<uint8_t>(value >= 0.5f ? pedalsHeld_[ch] | bit : pedalsHeld_[ch] & ~bit);
        }
        push(static_cast<uint8_t>(0xB0 | ch), static_cast<uint8_t>(ctl), u7(value), 3);
    }
}

void ExternalMidi::programChange(int32_t program) {
    if (program >= 0 && program < 128) push(static_cast<uint8_t>(0xC0 | master()), static_cast<uint8_t>(program), 0, 2);
}

// ---- state ---------------------------------------------------------------------------------

// Version 1: [1][channel] then the output uid, its name and the role id, each as a little-endian
// u16 length and its bytes. A newer version's blob keeps what this one knows.
std::vector<uint8_t> ExternalMidi::getState() const {
    std::vector<uint8_t> s;
    s.reserve(8 + uid_.size() + name_.size() + role_.size());
    s.push_back(1);
    s.push_back(static_cast<uint8_t>(channel_));
    for (const std::string* str : {&uid_, &name_, &role_}) {
        const auto n = static_cast<uint16_t>(std::min<size_t>(str->size(), 0xFFFF));
        s.push_back(static_cast<uint8_t>(n & 0xFF));
        s.push_back(static_cast<uint8_t>(n >> 8));
        s.insert(s.end(), str->begin(), str->begin() + n);
    }
    return s;
}

void ExternalMidi::setState(const uint8_t* data, int32_t size) {
    if (!data || size < 2 || data[0] < 1) return;
    channel_ = data[1] <= 16 ? data[1] : 1;
    int32_t at = 2;
    for (std::string* str : {&uid_, &name_, &role_}) {
        str->clear();
        if (at + 2 > size) continue;
        const int32_t n = data[at] | (data[at + 1] << 8);
        at += 2;
        if (at + n > size) return;
        str->assign(reinterpret_cast<const char*>(data + at), static_cast<size_t>(n));
        at += n;
    }
}

std::shared_ptr<Instrument> ExternalMidi::clone() const {
    auto c = std::make_shared<ExternalMidi>(uid_, channel_, name_, role_);
    c->setSampleRate(sr_);
    c->folded = folded;
    c->presetTag = presetTag;
    c->setBypassed(bypassed());
    return c;
}

} // namespace nota::devices
