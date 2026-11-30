// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Auto Shift implementation. Pitch
// detection, grain scheduling and formant math stay verbatim std:: (no FastMath:
// 1 ulp steering a read head, threshold, grain position or loop diverges to block
// scale); silent stretches auto-sleep via isIdle() under the flight-time rule.

#include "AutoShift.h"
#include <nota/math/Constants.h>

#include "common/DeviceMath.h"
#include <utility>
#include <string>
#include <cstdio>
#include <cstdint>
#include <cstddef>
#include <cmath>
#include <atomic>
#include <array>
#include <algorithm>

namespace nota {

AutoShift::AutoShift() {
    p_[Key].store(0.0f);    // C
    p_[Scale].store(0.25f); // Major (0..4 in .25 steps)
    p_[Amount].store(1.0f); // full correction
    p_[Speed].store(0.15f); // fairly fast retune
    p_[Shift].store(0.5f);  // no manual transpose
    p_[Mix].store(1.0f);
    p_[Range].store(0.3636f);         // ±5 st correction range (1 + v*11)
    p_[Formant].store(0.0f);          // formants move with the pitch (the original shifter)
    p_[KeySource].store(0.5f);        // Manual (0 Auto / 0.5 Manual / 1 MIDI)
    p_[Follow].store(0.0f);           // don't follow a scale device
    p_[Human].store(0.0f);            // hard correction
    p_[Fine].store(0.5f);             // 0 cents
    p_[FormantShift].store(0.5f);     // no formant shift
    p_[DetLow].store(12.0f / 72.0f);  // C2 (24 + 72v)
    p_[DetHigh].store(60.0f / 72.0f); // C6
    p_[DetSens].store(0.7f);          // voicing threshold 0.5 (the original)
    p_[SkipSibilants].store(0.0f);
    p_[CustomScale].store(0.0f);
    for (int i = 0; i < 12; ++i) p_[NoteC + i].store((kScaleMask[1] >> i) & 1 ? 1.0f : 0.0f); // C major
    p_[MidiMode].store(0.0f);                                                                 // Note
    p_[MidiLatch].store(1.0f);
    p_[MidiOctLock].store(0.0f);
    p_[MidiGlide].store(0.49f);           // ~60 ms
    p_[MidiBendRange].store(1.0f / 3.0f); // ±2 st (6v)
    p_[MidiBend].store(1.0f);
    p_[View].store(0.0f); // L
    setSampleRate(44100.0, 0);
}

void AutoShift::setSampleRate(double sr, int32_t /*maxBlock*/) {
    sr_ = sr > 0 ? sr : 44100.0;
    lat_ = std::clamp(static_cast<int>(std::lround(sr_ * 0.016)), 64, kBuf / 4);
    hop_ = sr_ >= 88200.0 ? 512 : 256;
    baseWin_ = sr_ >= 88200.0 ? 2048 : 1024;
    for (int k = 0; k < kFftMax / 2; ++k) {
        twC_[static_cast<size_t>(k)] = static_cast<float>(std::cos(-2.0 * nota::math::pi<double> * k / kFftMax));
        twS_[static_cast<size_t>(k)] = static_cast<float>(std::sin(-2.0 * nota::math::pi<double> * k / kFftMax));
    }
    lvlA_ = 1.0 - std::exp(-1.0 / (0.08 * sr_));
    lvlB_ = 1.0 - std::exp(-1.0 / (0.05 * sr_));
    srA_.store(static_cast<float>(sr_), std::memory_order_relaxed);
    resetState();
}

void AutoShift::setTransportInfo(const TransportInfo& ti) {
    if (ti.bpm > 1.0) bpm_ = ti.bpm;
    if (ti.tsNum > 0) tsNum_ = ti.tsNum;
}

// Instantaneous smoothed detected pitch (MIDI/127), 0 = unvoiced — the original LIVE feed.
float AutoShift::gainReductionDb() const {
    return pitchPub_.load(std::memory_order_relaxed);
}

void AutoShift::deviceAction(int32_t id, int32_t iarg, float) {
    if (id == A_ResetAnalysis) resetReq_.store(true, std::memory_order_relaxed);
    else if (id == A_Learn)
        learnReq_.store(iarg == 1 ? 1 : iarg == 2 ? 3 : 2, std::memory_order_relaxed); // 1 start, 2 commit, 3 cancel
    wake();
}

void AutoShift::wake() {
    idle_ = false;
    quietSamples_ = 0;
    feedPk_ = 0.0f;
}

void AutoShift::process(float* buf, int32_t frames) {
    const auto cpuTimer = blockTimer(frames, sr_);
    if (resetReq_.exchange(false, std::memory_order_relaxed)) resetAnalysis();
    switch (learnReq_.exchange(0, std::memory_order_relaxed)) {
    case 1:
        resetAnalysis();
        learning_ = true;
        break;
    case 2:
        if (learning_) commitLearn();
        learning_ = false;
        break;
    case 3: learning_ = false; break;
    default: break;
    }
    takeMidi();

    const float mix = std::clamp(get(Mix), 0.0f, 1.0f);
    const double tau = expMap(get(Speed), 0.002, 0.30); // retune glide (s)
    const double smooth = 1.0 - std::exp(-1.0 / (tau * sr_));
    const double pres = std::clamp(static_cast<double>(get(Formant)), 0.0, 1.0);
    const double fsh = std::pow(2.0, (static_cast<double>(get(FormantShift)) - 0.5) * 2.0); // ±1 octave

    // Idle skip: silent input on a rung-out shifter. The loop below is shared; while
    // skipping, grain() runs as grainSilent() (accumulator writes elided). Sleep engages
    // only after the flight time plus the hangover (tracked below via feedPk_/
    // quietSamples_), so every elided write added ~dust to acc_ and the ring/analysis
    // buffers hold only silence: detection (shared detect(), FFT-free on silence),
    // scheduler positions, the retune glide, followers, MIDI intake and telemetry all
    // advance exactly, so the wake-up transient matches. A pitch shifter's analysis
    // buffers hold past input — sleeping waits until they have rung out.
    const bool inSilent = simd_audio::isSilent(buf, frames * 2);
    const bool skipping = inSilent && idle_;

    float outPk = 0.0f, wetPk = 0.0f;
    for (int32_t i = 0; i < frames; ++i) {
        const float inL = buf[i * 2], inR = buf[i * 2 + 1];
        const int w = static_cast<int>(n_ & kMask);
        ring_[0][static_cast<size_t>(w)] = inL;
        ring_[1][static_cast<size_t>(w)] = inR;
        det_[static_cast<size_t>(w)] = 0.5f * (inL + inR);
        ++n_;
        if (++hopCnt_ >= hop_) {
            hopCnt_ = 0;
            detect();
        }

        const int64_t to = n_ - 1 - lat_; // the sample leaving now (input time)
        const Rec& rc = recAt(to);
        curSemi_ += (rc.semi - curSemi_) * smooth;

        // Lay out every grain whose first sample is due.
        for (int guard = 0; guard < 8; ++guard) {
            const double r = rc.sib ? 1.0 : std::pow(2.0, curSemi_ / 12.0);
            const double fr = rc.sib ? 1.0 : std::clamp(std::pow(r, 1.0 - pres) * fsh, 0.5, 2.0);
            pg_ = std::clamp(rc.period, pg_ * 0.97, pg_ * 1.03);
            const double halfOut = pg_ / fr;
            if (ns_ < static_cast<double>(to) - halfOut)
                ns_ = static_cast<double>(to) + halfOut * 0.5; // lost sync (start / reset)
            if (ns_ - halfOut > static_cast<double>(to) + 1.0) break;
            if (skipping) grainSilent(ns_, pg_, r, fr, rc.sib);
            else
                grain(ns_, pg_, r, fr, rc.sib, to);
            ns_ += pg_ / r;
        }

        const int o = static_cast<int>(to & kMask);
        float wetL = acc_[0][static_cast<size_t>(o)], wetR = acc_[1][static_cast<size_t>(o)];
        acc_[0][static_cast<size_t>(o)] = 0.0f;
        acc_[1][static_cast<size_t>(o)] = 0.0f;
        const float dryL = to >= 0 ? ring_[0][static_cast<size_t>(o)] : 0.0f,
                    dryR = to >= 0 ? ring_[1][static_cast<size_t>(o)] : 0.0f;
        // Level match: re-spaced grains add up louder or softer than the source depending on
        // the ratio and the waveform, so the shifted path follows the (aligned) dry level —
        // slowly (~80 ms), within ±6 dB, held through silence. At unity it stays at 1.
        eDry_ += (static_cast<double>(dryL) * dryL + static_cast<double>(dryR) * dryR - eDry_) * lvlA_;
        eWet_ += (static_cast<double>(wetL) * wetL + static_cast<double>(wetR) * wetR - eWet_) * lvlA_;
        if (eDry_ > 1e-9) gAuto_ += (std::clamp(std::sqrt(eDry_ / std::max(eWet_, 1e-12)), 0.5, 2.0) - gAuto_) * lvlB_;
        wetL *= static_cast<float>(gAuto_);
        wetR *= static_cast<float>(gAuto_);
        wetPk = std::max(wetPk, std::max(std::fabs(wetL), std::fabs(wetR)));
        buf[i * 2] = dryL * (1.0f - mix) + wetL * mix;
        buf[i * 2 + 1] = dryR * (1.0f - mix) + wetR * mix;
        outPk = std::max(outPk, std::max(std::fabs(buf[i * 2]), std::fabs(buf[i * 2 + 1])));
    }

    // Grain-path peak (decays slowly so ringing grains block accrual); sleep
    // additionally waits out the flight time (laid-ahead grains + analysis window +
    // dry latency) so an in-flight grain is never cut: output silence alone proves
    // nothing while the rings are full.
    feedPk_ = wetPk > feedPk_ ? wetPk : feedPk_ * 0.90f;
    if (inSilent && !skipping && outPk <= 1.0e-5f && feedPk_ <= 1.0e-5f) quietSamples_ += static_cast<uint64_t>(frames);
    else if (!skipping) {
        quietSamples_ = 0;
        idle_ = false;
    }
    if (quietSamples_ > kMaxFlight + kIdleSamples) idle_ = true;

    ratioA_.store(static_cast<float>(std::pow(2.0, curSemi_ / 12.0)), std::memory_order_relaxed);
    midiEvs_ = nullptr;
    midiN_ = 0;
    midiLiveA_.store(midiFed_ ? 1.0f : 0.0f, std::memory_order_relaxed);
    midiFed_ = false;
}

// Telemetry, the pitch-class histogram, then the three histories (oldest first).
int32_t AutoShift::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples <= 0) return 0;
    float t[kTele] = {};
    for (int k = 0; k < kTele; ++k) t[k] = tele_[static_cast<size_t>(k)].load(std::memory_order_relaxed);
    t[S_SampleRate] = srA_.load(std::memory_order_relaxed);
    t[S_Cpu] = readScopeCpuLoad();
    t[S_Latency] = static_cast<float>(lat_);
    t[S_MidiLive] = midiLiveA_.load(std::memory_order_relaxed);
    t[S_Ratio] = ratioA_.load(std::memory_order_relaxed);
    t[S_HistN] = static_cast<float>(kHist);
    t[S_WindowSec] = static_cast<float>(kHist * hop_ / sr_);
    int32_t n = 0;
    for (int k = 0; k < kTele && n < maxSamples; ++k) out[n++] = t[k];
    for (int k = 0; k < 12 && n < maxSamples; ++k)
        out[n++] = pcPub_[static_cast<size_t>(k)].load(std::memory_order_relaxed);
    const int hw = histW_.load(std::memory_order_acquire);
    for (int s = 0; s < 3; ++s)
        for (int k = 0; k < kHist && n < maxSamples; ++k)
            out[n++] = hist_[static_cast<size_t>(s)][static_cast<size_t>((hw + k) % kHist)];
    return n;
}

const char* AutoShift::paramName(int32_t i) const {
    static const char* nm[kNumParams] = {"Key", "Scale", "Amount", "Speed", "Shift", "Mix", "Range", "Formant",
        "Key Source", "Follow Scale", "Human", "Fine", "Formant Shift", "Det Low", "Det High", "Det Sens",
        "Skip Sibilants", "Custom Scale", "Note C", "Note C#", "Note D", "Note D#", "Note E", "Note F", "Note F#",
        "Note G", "Note G#", "Note A", "Note A#", "Note B", "MIDI Mode", "MIDI Latch", "MIDI Oct Lock", "MIDI Glide",
        "MIDI Bend Range", "MIDI Bend", "View"};
    return (i >= 0 && i < kNumParams) ? nm[i] : "";
}

float AutoShift::getParam(int32_t i) const {
    return (i >= 0 && i < kNumParams) ? p_[i].load(std::memory_order_relaxed) : 0.0f;
}

void AutoShift::setParam(int32_t i, float v) {
    if (i >= 0 && i < kNumParams) p_[i].store(std::clamp(v, 0.0f, 1.0f), std::memory_order_relaxed);
    wake();
}

std::string AutoShift::deviceText(int32_t id) const {
    static const char* keys[12] = {"C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"};
    static const char* scales[5] = {"Chromatic", "Major", "Minor", "Penta Maj", "Penta Min"};
    static const char* srcs[3] = {"auto", "manual", "MIDI"};
    char b[768];
    float t[kTele];
    scopeRead(t, kTele);
    if (id == 0) {
        const int src = keySrc();
        std::string s;
        if (src == 2) {
            std::snprintf(b, sizeof b, "MIDI target - %s%s%s - glide %.0f ms%s",
                get(MidiMode) >= 0.5f ? "scale" : "note", get(MidiLatch) >= 0.5f ? " - latch" : "",
                get(MidiOctLock) >= 0.5f ? " - oct lock" : "", expMap(get(MidiGlide), 5.0, 800.0),
                get(MidiBend) >= 0.5f ? (" - bends within " + stText(get(MidiBendRange) * 6.0)).c_str() : " - steps");
            s = b;
            s += sidechainSourceTrackId() >= 0 ? " - source routed" : " - no MIDI source";
        } else {
            s = std::string(keys[keyIdx()]) + " " + (get(CustomScale) >= 0.5f ? "Custom" : scales[scaleIdx()]) + " - " +
                srcs[src];
        }
        std::snprintf(b, sizeof b, " - amount %.0f %% - speed %.0f ms - range ±%.0f st - human %.0f %%",
            get(Amount) * 100.0f, expMap(get(Speed), 2.0, 300.0), 1.0 + get(Range) * 11.0, get(Human) * 100.0f);
        s += b;
        std::snprintf(b, sizeof b, " - shift %+.0f st %+.0f ct - formant %s, shift %+.0f %% - mix %.0f %%",
            (static_cast<double>(get(Shift)) - 0.5) * 24.0, (static_cast<double>(get(Fine)) - 0.5) * 200.0,
            get(Formant) >= 0.5f ? "preserved" : "moves", (static_cast<double>(get(FormantShift)) - 0.5) * 200.0,
            get(Mix) * 100.0f);
        s += b;
        std::snprintf(b, sizeof b, " - detect %s..%s sens %.0f %%", noteText(detLowMidi()).c_str(),
            noteText(detHighMidi()).c_str(), get(DetSens) * 100.0f);
        s += b;
        if (get(SkipSibilants) >= 0.5f) s += " - skip sibilants";
        if (get(Follow) >= 0.5f) s += " - follows a Nota Scale";
        return s;
    }
    if (id == 1) {
        std::string s;
        if (t[S_Voiced] > 0.5f) {
            std::snprintf(b, sizeof b, "voiced - %s %+.0f ct (%.1f Hz, clarity %.0f %%)",
                noteText(static_cast<int>(std::lround(t[S_DetMidi]))).c_str(),
                (t[S_DetMidi] - std::round(t[S_DetMidi])) * 100.0f, t[S_Hz], t[S_Conf] * 100.0f);
            s = b;
            if (t[S_TargetMidi] > 0.5f) {
                std::snprintf(b, sizeof b, " - target %s - correcting %+.0f ct",
                    noteText(static_cast<int>(std::lround(t[S_TargetMidi]))).c_str(), t[S_CorrCents]);
                s += b;
            } else
                s += " - no target";
        } else
            s = t[S_Sibilant] > 0.5f ? "sibilant" : "unvoiced";
        std::snprintf(b, sizeof b, " - ratio %.3f - in %.1f dB", t[S_Ratio], t[S_InDb]);
        s += b;
        if (t[S_MidiLive] > 0.5f || keySrc() == 2) {
            if (t[S_MidiNote] >= 0.0f)
                std::snprintf(b, sizeof b, " - MIDI %s vel %.0f (%.0f held)",
                    noteText(static_cast<int>(t[S_MidiNote])).c_str(), t[S_MidiVel], t[S_MidiHeld]);
            else
                std::snprintf(b, sizeof b, " - MIDI none held");
            s += b;
        }
        std::snprintf(b, sizeof b, " - %.0f %% in scale over %.1f s", t[S_InScale] * 100.0f, t[S_AnalysisSec]);
        s += b;
        if (t[S_LearnKey] >= 0.0f) {
            std::snprintf(b, sizeof b, " - best %s %s %.0f %%, next %s %s %.0f %%",
                keys[static_cast<int>(t[S_LearnKey]) % 12], t[S_LearnScale] > 1.5f ? "Minor" : "Major",
                t[S_LearnMatch] * 100.0f, keys[static_cast<int>(t[S_Learn2Key]) % 12],
                t[S_Learn2Scale] > 1.5f ? "Minor" : "Major", t[S_Learn2Match] * 100.0f);
            s += b;
        }
        if (t[S_Learning] > 0.5f) s += " - LEARNING";
        std::snprintf(b, sizeof b, " - latency %d smp", lat_);
        s += b;
        return s;
    }
    if (id == 2) {
        return "All params 0..1. Key: round(v*11) = C..B. Scale: 0 Chromatic, .25 Major, .5 Minor, .75 Penta Maj, 1 "
               "Penta Min. "
               "Custom Scale on: the Note C..Note B toggles (absolute pitch classes) are the scale. Amount 0..100 %. "
               "Speed 2*150^v ms retune glide (0 = hard tune). Range: 1 + 11v semitones, the largest correction. "
               "Human: keeps vibrato and drift around the corrected note (0 = flat). Shift: (v-0.5)*24 st. Fine: "
               "(v-0.5)*200 cents. "
               "Formant: how much of the formant envelope is preserved while shifting (1 = natural). Formant Shift: "
               "(v-0.5)*200 %, "
               "±100 % = one octave. Mix 0..100 %. Key Source: 0 Auto (follows the sung key), 0.5 Manual, 1 MIDI (the "
               "notes of "
               "the track routed as the sidechain source are the target). Follow Scale: the card copies a Nota Scale's "
               "key and scale. "
               "Det Low / Det High: detection range, MIDI 24 + 72v (C1..C7). Det Sens: voicing sensitivity. Skip "
               "Sibilants: "
               "unvoiced noisy frames pass unshifted. MIDI Mode: 0 Note (the last held note), 1 Scale (held notes form "
               "the scale). "
               "MIDI Latch: keep the target between notes. MIDI Oct Lock: the note's own octave (off = the octave "
               "nearest the voice). "
               "MIDI Glide: 5*160^v ms. MIDI Bend: moves between notes glide when within MIDI Bend Range (6v st); "
               "wider leaps jump. "
               "Toggles: >= 0.5 = on.";
    }
    return {};
}

uint16_t AutoShift::scaleMask() const {
    if (get(CustomScale) >= 0.5f) {
        uint16_t m = 0;
        for (int i = 0; i < 12; ++i)
            if (get(NoteC + i) >= 0.5f) m |= static_cast<uint16_t>(1u << i);
        return m;
    }
    return rot(kScaleMask[scaleIdx()], keyIdx());
}

std::string AutoShift::noteText(int m) {
    static const char* nn[12] = {"C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"};
    return std::string(nn[((m % 12) + 12) % 12]) + std::to_string(m / 12 - 1);
}

std::string AutoShift::stText(double st) {
    char b[24];
    std::snprintf(b, sizeof b, "%.1f st", st);
    return b;
}

// Nearest note whose pitch class is in `mask` (absolute); ties go to the closer side.
double AutoShift::snapMask(double m, uint16_t mask) {
    if (!mask) return -1.0;
    const int base = static_cast<int>(std::lround(m));
    int best = base;
    double bd = 1e9;
    for (int d = -6; d <= 6; ++d) {
        const int note = base + d;
        if (!(mask & static_cast<uint16_t>(1u << (((note % 12) + 12) % 12)))) continue;
        const double dist = std::fabs(note - m);
        if (dist < bd) {
            bd = dist;
            best = note;
        }
    }
    return bd < 1e8 ? static_cast<double>(best) : -1.0;
}

void AutoShift::resetAnalysis() {
    pcw_.fill(0.0);
    totalW_ = 0.0;
    hopsSinceKey_ = 0;
    for (auto& h : hist_) h.fill(0.0f);
    for (auto& p : pcPub_) p.store(0.0f, std::memory_order_relaxed);
    tele_[S_LearnKey].store(-1.0f, std::memory_order_relaxed);
    tele_[S_Learn2Key].store(-1.0f, std::memory_order_relaxed);
    tele_[S_AnalysisSec].store(0.0f, std::memory_order_relaxed);
}

void AutoShift::resetState() {
    for (auto& r : ring_) r.fill(0.0f);
    for (auto& a : acc_) a.fill(0.0f);
    det_.fill(0.0f);
    n_ = 0;
    hopCnt_ = 0;
    const double pu = sr_ * 0.005;
    for (auto& r : rec_) r = Rec{0, 0.0, pu, false};
    recW_ = 0;
    pg_ = pu;
    ns_ = 0.0;
    la_ = 0.0;
    lastP_ = 0.0;
    curSemi_ = 0.0;
    eDry_ = eWet_ = 0.0;
    gAuto_ = 1.0;
    sm_ = center_ = 60.0;
    have_ = false;
    midiT_ = -1.0;
    held_.fill(0);
    order_.fill(-1);
    orderN_ = 0;
    lastNote_ = -1;
    lastVel_ = 0;
    latchMask_ = 0;
    histW_.store(0, std::memory_order_relaxed);
    for (auto& t : tele_) t.store(0.0f, std::memory_order_relaxed);
    tele_[S_MidiNote].store(-1.0f, std::memory_order_relaxed);
    tele_[S_InDb].store(-120.0f, std::memory_order_relaxed);
    tele_[S_Bars].store(16.0f, std::memory_order_relaxed);
    resetAnalysis();
    learning_ = false;
    pitchPub_.store(0.0f, std::memory_order_relaxed);
    quietSamples_ = 0;
    idle_ = false;
    feedPk_ = 0.0f;
}

// The decision in force for input time `t`: the latest record stamped at or before it.
const AutoShift::Rec& AutoShift::recAt(int64_t t) const {
    for (int k = 0; k < kRec; ++k) {
        const Rec& r = rec_[static_cast<size_t>((recW_ - 1 - k + kRec) % kRec)];
        if (r.at <= t) return r;
    }
    return rec_[static_cast<size_t>(recW_ % kRec)];
}

// --- MIDI target ------------------------------------------------------------
void AutoShift::takeMidi() {
    if (!midiEvs_) return;
    for (int32_t k = 0; k < midiN_; ++k) {
        const MidiEv& e = midiEvs_[k];
        if (e.pitch < 0 || e.pitch > 127) continue;
        if (e.on && e.vel > 0.0f) {
            held_[static_cast<size_t>(e.pitch)] =
                static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(e.vel * 127.0f)), 1, 127));
            dropOrder(e.pitch);
            if (orderN_ < static_cast<int>(order_.size())) order_[static_cast<size_t>(orderN_++)] = e.pitch;
            lastNote_ = e.pitch;
            lastVel_ = held_[static_cast<size_t>(e.pitch)];
        } else {
            held_[static_cast<size_t>(e.pitch)] = 0;
            dropOrder(e.pitch);
        }
    }
    uint16_t m = 0;
    for (int k = 0; k < orderN_; ++k) m |= static_cast<uint16_t>(1u << (order_[static_cast<size_t>(k)] % 12));
    if (m) latchMask_ = m;
}

void AutoShift::dropOrder(int p) {
    int w = 0;
    for (int k = 0; k < orderN_; ++k)
        if (order_[static_cast<size_t>(k)] != p) order_[static_cast<size_t>(w++)] = order_[static_cast<size_t>(k)];
    orderN_ = w;
}

// --- FFT (radix-2, in place) ----------------------------------------------------
void AutoShift::fft(int n, bool inverse) {
    for (int i = 1, j = 0; i < n; ++i) {
        int bit = n >> 1;
        for (; j & bit; bit >>= 1) j ^= bit;
        j ^= bit;
        if (i < j) {
            std::swap(re_[static_cast<size_t>(i)], re_[static_cast<size_t>(j)]);
            std::swap(im_[static_cast<size_t>(i)], im_[static_cast<size_t>(j)]);
        }
    }
    for (int len = 2; len <= n; len <<= 1) {
        const int step = kFftMax / len;
        for (int i = 0; i < n; i += len)
            for (int k = 0; k < len / 2; ++k) {
                const float wr = twC_[static_cast<size_t>(k * step)],
                            wi = inverse ? -twS_[static_cast<size_t>(k * step)] : twS_[static_cast<size_t>(k * step)];
                const size_t a = static_cast<size_t>(i + k), b2 = static_cast<size_t>(i + k + len / 2);
                const float xr = re_[b2] * wr - im_[b2] * wi, xi = re_[b2] * wi + im_[b2] * wr;
                re_[b2] = re_[a] - xr;
                im_[b2] = im_[a] - xi;
                re_[a] += xr;
                im_[a] += xi;
            }
    }
}

// --- detection + target (every hop) -----------------------------------------------
void AutoShift::detect() {
    const double hopSec = hop_ / sr_;
    const int lo = std::min(detLowMidi(), detHighMidi() - 1), hi = std::max(detHighMidi(), lo + 1);
    const double fLo = 440.0 * std::pow(2.0, (lo - 69) / 12.0), fHi = 440.0 * std::pow(2.0, (hi - 69) / 12.0);
    const int maxLag = std::clamp(static_cast<int>(std::ceil(sr_ / fLo)) + 1, 8, kWinMax / 2 - 2);
    const int minLag = std::clamp(static_cast<int>(std::floor(sr_ / fHi)) - 1, 2, maxLag - 4);
    int win = baseWin_;
    while (win < 2 * maxLag && win < kWinMax) win <<= 1;
    const int nfft = 2 * win;

    double e = 0.0;
    int zc = 0;
    float prev = 0.0f;
    for (int i = 0; i < win; ++i) {
        const float x = det_[static_cast<size_t>((n_ - win + i) & kMask)];
        re_[static_cast<size_t>(i)] = x;
        im_[static_cast<size_t>(i)] = 0.0f;
        e += static_cast<double>(x) * x;
        if (i > 0 && ((x >= 0.0f) != (prev >= 0.0f))) ++zc;
        prev = x;
    }
    for (int i = win; i < nfft; ++i) {
        re_[static_cast<size_t>(i)] = 0.0f;
        im_[static_cast<size_t>(i)] = 0.0f;
    }
    const double rms = std::sqrt(e / win);
    const float inDb = rms > 1e-6 ? static_cast<float>(20.0 * std::log10(rms)) : -120.0f;
    const double zcrHz = zc * 0.5 * sr_ / win;
    const bool loud = inDb > -60.0f;

    double globalMax = 0.0;
    int bestLag = 0;
    double clarity = 0.0;
    if (loud) {
        fft(nfft, false);
        for (int i = 0; i < nfft; ++i) {
            re_[static_cast<size_t>(i)] = re_[static_cast<size_t>(i)] * re_[static_cast<size_t>(i)] +
                                          im_[static_cast<size_t>(i)] * im_[static_cast<size_t>(i)];
            im_[static_cast<size_t>(i)] = 0.0f;
        }
        fft(nfft, true);
        // prefix energy for the NSDF normaliser
        pe_[0] = 0.0;
        for (int i = 0; i < win; ++i) {
            const double x = det_[static_cast<size_t>((n_ - win + i) & kMask)];
            pe_[static_cast<size_t>(i) + 1] = pe_[static_cast<size_t>(i)] + x * x;
        }
        for (int lag = std::max(1, minLag - 1); lag <= maxLag + 1 && lag < win; ++lag) {
            const double r = re_[static_cast<size_t>(lag)] / static_cast<float>(nfft);
            const double m =
                pe_[static_cast<size_t>(win - lag)] + (pe_[static_cast<size_t>(win)] - pe_[static_cast<size_t>(lag)]);
            const double v = m > 1e-9 ? 2.0 * r / m : 0.0;
            nsdf_[static_cast<size_t>(lag)] = static_cast<float>(v);
            if (lag >= minLag && lag <= maxLag && v > globalMax) globalMax = v;
        }
        if (globalMax > 0.0) {
            const double thr = 0.90 * globalMax;
            for (int lag = minLag; lag <= maxLag; ++lag)
                if (nsdf_[static_cast<size_t>(lag)] > thr &&
                    nsdf_[static_cast<size_t>(lag)] >= nsdf_[static_cast<size_t>(lag) - 1] &&
                    nsdf_[static_cast<size_t>(lag)] >= nsdf_[static_cast<size_t>(lag) + 1]) {
                    bestLag = lag;
                    break;
                }
        }
        clarity = bestLag > 0 ? nsdf_[static_cast<size_t>(bestLag)] : 0.0;
    }
    const double vThr = std::clamp(0.95 - 0.64 * static_cast<double>(get(DetSens)), 0.3, 0.95);
    const bool voiced = loud && bestLag > 0 && globalMax > vThr;
    const bool sib = loud && !voiced && zcrHz > 2500.0;

    // Target.
    const int src = keySrc();
    uint16_t mask = scaleMask();
    double tgt = -1.0, detMidi = 0.0, hz = 0.0, period = sr_ * 0.005;
    const double shiftSt =
        (static_cast<double>(get(Shift)) - 0.5) * 24.0 + (static_cast<double>(get(Fine)) - 0.5) * 2.0;
    double semi = shiftSt, corrApplied = 0.0;
    int midiNote = -1;
    if (src == 2) {
        const bool latch = get(MidiLatch) >= 0.5f;
        midiNote = orderN_ > 0 ? order_[static_cast<size_t>(orderN_) - 1] : latch ? lastNote_ : -1;
        mask = orderN_ > 0 ? heldMask() : latch ? latchMask_ : 0;
    }
    if (voiced) {
        double lagF = bestLag;
        const double nm1 = nsdf_[static_cast<size_t>(bestLag) - 1], n0 = nsdf_[static_cast<size_t>(bestLag)],
                     np1 = nsdf_[static_cast<size_t>(bestLag) + 1];
        const double den = nm1 - 2 * n0 + np1;
        if (std::fabs(den) > 1e-9) lagF += 0.5 * (nm1 - np1) / den;
        hz = sr_ / std::max(1.0, lagF);
        period = std::clamp(lagF, 16.0, static_cast<double>(kBuf) / 8.0);
        detMidi = std::clamp(69.0 + 12.0 * std::log2(hz / 440.0), 12.0, 120.0);
        const double kc = 1.0 - std::exp(-hopSec / 0.12);
        if (!have_) {
            sm_ = center_ = detMidi;
            have_ = true;
        } else {
            sm_ += (detMidi - sm_) * 0.5;
            center_ += (sm_ - center_) * kc;
        }
        const double h = std::clamp(static_cast<double>(get(Human)), 0.0, 1.0);
        const double ref = sm_ * (1.0 - h) + center_ * h; // Human: correct the note centre, keep the wobble

        if (src == 2) {
            double t = -1.0;
            if (get(MidiMode) >= 0.5f) t = snapMask(ref, mask);
            else if (midiNote >= 0)
                t = get(MidiOctLock) >= 0.5f ? midiNote : midiNote + 12.0 * std::round((ref - midiNote) / 12.0);
            if (t < 0.0) midiT_ = -1.0;
            else {
                const bool bend = get(MidiBend) >= 0.5f;
                const double br = get(MidiBendRange) * 6.0 + 0.01;
                if (midiT_ < 0.0 || !bend || std::fabs(t - midiT_) > br) midiT_ = t;
                else
                    midiT_ += (t - midiT_) * (1.0 - std::exp(-hopSec / (expMap(get(MidiGlide), 5.0, 800.0) * 0.001)));
            }
            tgt = midiT_;
        } else
            tgt = snapMask(ref, mask);

        if (tgt >= 0.0) {
            const double rangeSt = 1.0 + static_cast<double>(std::clamp(get(Range), 0.0f, 1.0f)) * 11.0;
            corrApplied = std::clamp(static_cast<double>(get(Amount)) * (tgt - ref), -rangeSt, rangeSt);
        }
        semi = corrApplied + shiftSt;

        // Key analysis: duration-weighted pitch classes, decaying over ~16 bars of singing.
        const double barSec = 60.0 / std::max(20.0, bpm_) * std::max(1, tsNum_);
        const double decay = std::exp(-hopSec / (16.0 * barSec));
        for (auto& w : pcw_) w *= decay;
        totalW_ = totalW_ * decay + hopSec * clarity;
        pcw_[static_cast<size_t>((static_cast<int>(std::lround(sm_)) % 12 + 12) % 12)] += hopSec * clarity;
    } else {
        have_ = false;
        if (src == 2 && get(MidiLatch) < 0.5f && orderN_ == 0) midiT_ = -1.0;
        if (sib && get(SkipSibilants) >= 0.5f) semi = 0.0;
    }
    const bool sibSkip = sib && get(SkipSibilants) >= 0.5f;

    // Timestamp the decision at the window's centre: the shifter applies it to that audio.
    Rec& r = rec_[static_cast<size_t>(recW_ % kRec)];
    r.at = n_ - win / 2;
    r.semi = semi;
    r.period = period;
    r.sib = sibSkip;
    ++recW_;

    // Key analysis → Learn / Auto.
    if (++hopsSinceKey_ >= 8) {
        hopsSinceKey_ = 0;
        analyseKey(src);
    }

    // Telemetry + history.
    const double outMidi = voiced ? sm_ + 12.0 * std::log2(std::max(1e-6, std::pow(2.0, curSemi_ / 12.0))) : 0.0;
    tele_[S_DetMidi].store(voiced ? static_cast<float>(sm_) : 0.0f, std::memory_order_relaxed);
    tele_[S_TargetMidi].store(voiced && tgt >= 0.0 ? static_cast<float>(tgt) : 0.0f, std::memory_order_relaxed);
    tele_[S_OutMidi].store(static_cast<float>(outMidi), std::memory_order_relaxed);
    tele_[S_CorrCents].store(static_cast<float>(corrApplied * 100.0), std::memory_order_relaxed);
    tele_[S_Conf].store(static_cast<float>(clarity), std::memory_order_relaxed);
    tele_[S_Hz].store(static_cast<float>(hz), std::memory_order_relaxed);
    tele_[S_Voiced].store(voiced ? 1.0f : 0.0f, std::memory_order_relaxed);
    tele_[S_Sibilant].store(sib ? 1.0f : 0.0f, std::memory_order_relaxed);
    tele_[S_MidiNote].store(static_cast<float>(midiNote), std::memory_order_relaxed);
    tele_[S_MidiVel].store(
        midiNote >= 0
            ? static_cast<float>(held_[static_cast<size_t>(midiNote)] ? held_[static_cast<size_t>(midiNote)] : lastVel_)
            : 0.0f,
        std::memory_order_relaxed);
    tele_[S_MidiHeld].store(static_cast<float>(orderN_), std::memory_order_relaxed);
    tele_[S_MidiMask].store(static_cast<float>(orderN_ > 0 ? heldMask() : latchMask_), std::memory_order_relaxed);
    tele_[S_Learning].store(learning_ ? 1.0f : 0.0f, std::memory_order_relaxed);
    tele_[S_Mask].store(static_cast<float>(mask), std::memory_order_relaxed);
    tele_[S_Key].store(static_cast<float>(keyIdx()), std::memory_order_relaxed);
    tele_[S_InDb].store(inDb, std::memory_order_relaxed);
    pitchPub_.store(voiced ? static_cast<float>(sm_ / 127.0) : 0.0f, std::memory_order_relaxed);
    const int hw = histW_.load(std::memory_order_relaxed);
    hist_[0][static_cast<size_t>(hw)] = voiced ? static_cast<float>(sm_) : 0.0f;
    hist_[1][static_cast<size_t>(hw)] = static_cast<float>(outMidi);
    hist_[2][static_cast<size_t>(hw)] = src == 2 && midiT_ >= 0.0 ? static_cast<float>(midiT_) : 0.0f;
    histW_.store((hw + 1) % kHist, std::memory_order_release);
}

uint16_t AutoShift::heldMask() const {
    uint16_t m = 0;
    for (int k = 0; k < orderN_; ++k) m |= static_cast<uint16_t>(1u << (order_[static_cast<size_t>(k)] % 12));
    return m;
}

double AutoShift::profileCorr(const std::array<double, 12>& h, const double* prof, int key) {
    double mh = 0, mp = 0;
    for (int i = 0; i < 12; ++i) {
        mh += h[static_cast<size_t>(i)];
        mp += prof[i];
    }
    mh /= 12;
    mp /= 12;
    double num = 0, dh = 0, dp = 0;
    for (int pc = 0; pc < 12; ++pc) {
        const double a = h[static_cast<size_t>(pc)] - mh, b = prof[((pc - key) % 12 + 12) % 12] - mp;
        num += a * b;
        dh += a * a;
        dp += b * b;
    }
    return dh > 1e-12 && dp > 1e-12 ? num / std::sqrt(dh * dp) : 0.0;
}

void AutoShift::analyseKey(int src) {
    double mx = 0.0;
    for (double w : pcw_) mx = std::max(mx, w);
    for (int i = 0; i < 12; ++i)
        pcPub_[static_cast<size_t>(i)].store(
            mx > 0 ? static_cast<float>(pcw_[static_cast<size_t>(i)] / mx) : 0.0f, std::memory_order_relaxed);
    tele_[S_AnalysisSec].store(static_cast<float>(totalW_), std::memory_order_relaxed);
    const uint16_t mask = scaleMask();
    double in = 0.0, all = 0.0;
    for (int i = 0; i < 12; ++i) {
        all += pcw_[static_cast<size_t>(i)];
        if (mask & (1u << i)) in += pcw_[static_cast<size_t>(i)];
    }
    tele_[S_InScale].store(all > 0 ? static_cast<float>(in / all) : 0.0f, std::memory_order_relaxed);
    if (totalW_ < 0.4 || mx <= 0.0) {
        tele_[S_LearnKey].store(-1.0f, std::memory_order_relaxed);
        tele_[S_Learn2Key].store(-1.0f, std::memory_order_relaxed);
        return;
    }
    int bk = 0, bs = 1, k2 = 0, s2 = 2;
    double bc = -2, c2 = -2;
    for (int s = 1; s <= 2; ++s)
        for (int k = 0; k < 12; ++k) {
            const double c = profileCorr(pcw_, s == 1 ? kMajProf : kMinProf, k);
            if (c > bc) {
                c2 = bc;
                k2 = bk;
                s2 = bs;
                bc = c;
                bk = k;
                bs = s;
            } else if (c > c2) {
                c2 = c;
                k2 = k;
                s2 = s;
            }
        }
    best_ = {bk, bs, bc};
    tele_[S_LearnKey].store(static_cast<float>(bk), std::memory_order_relaxed);
    tele_[S_LearnScale].store(static_cast<float>(bs), std::memory_order_relaxed);
    tele_[S_LearnMatch].store(static_cast<float>(std::max(0.0, bc)), std::memory_order_relaxed);
    tele_[S_Learn2Key].store(static_cast<float>(k2), std::memory_order_relaxed);
    tele_[S_Learn2Scale].store(static_cast<float>(s2), std::memory_order_relaxed);
    tele_[S_Learn2Match].store(static_cast<float>(std::max(0.0, c2)), std::memory_order_relaxed);

    // Auto: follow the sung key once there's enough of it (hysteresis against flapping).
    if (src != 0 || learning_ || get(CustomScale) >= 0.5f || totalW_ < 3.0) return;
    const int sc = scaleIdx();
    if (sc == 1 || sc == 2) {
        const double cur = profileCorr(pcw_, sc == 1 ? kMajProf : kMinProf, keyIdx());
        if ((bk != keyIdx() || bs != sc) && bc > cur + 0.03) {
            p_[Key].store(static_cast<float>(bk) / 11.0f, std::memory_order_relaxed);
            p_[Scale].store(bs == 1 ? 0.25f : 0.5f, std::memory_order_relaxed);
        }
    } else if (sc != 0) {
        int best = keyIdx();
        double be = -1;
        for (int k = 0; k < 12; ++k) {
            const uint16_t m = rot(kScaleMask[sc], k);
            double e = 0;
            for (int i = 0; i < 12; ++i)
                if (m & (1u << i)) e += pcw_[static_cast<size_t>(i)];
            if (e > be + 1e-9) {
                be = e;
                best = k;
            }
        }
        if (best != keyIdx()) p_[Key].store(static_cast<float>(best) / 11.0f, std::memory_order_relaxed);
    }
}

void AutoShift::commitLearn() {
    analyseKey(-1);
    if (totalW_ < 0.4 || best_.key < 0) return;
    p_[Key].store(static_cast<float>(best_.key) / 11.0f, std::memory_order_relaxed);
    p_[Scale].store(best_.scale == 1 ? 0.25f : 0.5f, std::memory_order_relaxed);
    p_[CustomScale].store(0.0f, std::memory_order_relaxed);
    if (keySrc() == 0) p_[KeySource].store(0.5f, std::memory_order_relaxed);
}

// --- TD-PSOLA grain ------------------------------------------------------------------
// Synthesis mark s (input time), period P, pitch ratio r, formant factor fr. The analysis
// mark is the one a whole number of periods from the last, nearest s, whose grain is
// fully written; `snap` takes it at s (sibilants).
void AutoShift::grain(double s, double P, double r, double fr, bool snap, int64_t to) {
    (void)r;
    const double halfIn = P, halfOut = P / fr;
    // A whole number of periods (the last grain's, so a gliding period stays exact at unity)
    // on from the last mark. Near unity a leftover offset from an earlier shift relaxes by
    // ≤ 0.3 % of a period per grain (a few cents at most), so an in-tune voice ends up
    // taken exactly where it lands. Sibilants have no period to keep: take them in place.
    const double step = lastP_ > 0.0 ? lastP_ : P;
    double m = std::round((s - la_) / step);
    if (m < 0.0 || m > 64.0) {
        la_ = s;
        m = 0.0;
    }
    double A = la_ + m * step;
    if (snap) A = s;
    else if (std::fabs(r - 1.0) < 0.003)
        A += std::clamp(s - A, -0.003 * P, 0.003 * P);
    const double newest = static_cast<double>(n_ - 2);
    for (int g = 0; g < 16 && A + halfIn > newest; ++g) A -= step;
    const double oldest = static_cast<double>(n_ - kBuf + 4);
    if (A - halfIn < oldest) A = oldest + halfIn;
    la_ = A;
    lastP_ = P;
    int64_t k0 = static_cast<int64_t>(std::ceil(s - halfOut)), k1 = static_cast<int64_t>(std::floor(s + halfOut));
    if (k0 < to) k0 = to;
    if (k1 > to + kBuf / 2) k1 = to + kBuf / 2;
    const double invH = 1.0 / halfOut;
    for (int64_t k = k0; k <= k1; ++k) {
        const double u = static_cast<double>(k) - s;
        const float w = static_cast<float>(0.5 + 0.5 * std::cos(nota::math::pi<double> * u * invH));
        const double x = A + u * fr;
        const int64_t xi = static_cast<int64_t>(std::floor(x));
        const float fx = static_cast<float>(x - static_cast<double>(xi));
        const size_t i0 = static_cast<size_t>(xi & kMask), i1 = static_cast<size_t>((xi + 1) & kMask),
                     o = static_cast<size_t>(k & kMask);
        acc_[0][o] += w * (ring_[0][i0] + (ring_[0][i1] - ring_[0][i0]) * fx);
        acc_[1][o] += w * (ring_[1][i0] + (ring_[1][i1] - ring_[1][i0]) * fx);
    }
}

void AutoShift::grainSilent(double s, double P, double r, double fr, bool snap) {
    (void)r;
    const double halfIn = P;
    // Same mark bookkeeping as grain(): the idle skip elides only the accumulator
    // writes (exact +0.0 no-ops while the rings hold silence), so la_/lastP_ track
    // the full path and the wake-up attack transient matches.
    const double step = lastP_ > 0.0 ? lastP_ : P;
    double m = std::round((s - la_) / step);
    if (m < 0.0 || m > 64.0) {
        la_ = s;
        m = 0.0;
    }
    double A = la_ + m * step;
    if (snap) A = s;
    else if (std::fabs(r - 1.0) < 0.003)
        A += std::clamp(s - A, -0.003 * P, 0.003 * P);
    const double newest = static_cast<double>(n_ - 2);
    for (int g = 0; g < 16 && A + halfIn > newest; ++g) A -= step;
    const double oldest = static_cast<double>(n_ - kBuf + 4);
    if (A - halfIn < oldest) A = oldest + halfIn;
    la_ = A;
    lastP_ = P;
    (void)fr;
}

} // namespace nota
