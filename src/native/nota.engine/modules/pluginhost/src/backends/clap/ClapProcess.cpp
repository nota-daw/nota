// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapModule.h"
#include "backends/clap/ClapPluginInstance.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"

#include <clap/clap.h>

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::pluginhost::detail::clap {
namespace {

clap_event_transport_t timeEvent(const dsp::TransportInfo& t) {
    clap_event_transport_t e{};
    e.header = {sizeof e, 0, CLAP_CORE_EVENT_SPACE_ID, CLAP_EVENT_TRANSPORT, 0};
    e.flags =
        CLAP_TRANSPORT_HAS_BEATS_TIMELINE | CLAP_TRANSPORT_HAS_SECONDS_TIMELINE | CLAP_TRANSPORT_HAS_TIME_SIGNATURE;
    if (t.bpm > 0) e.flags |= CLAP_TRANSPORT_HAS_TEMPO;
    if (t.isPlaying) e.flags |= CLAP_TRANSPORT_IS_PLAYING;
    if (t.isLooping) e.flags |= CLAP_TRANSPORT_IS_LOOP_ACTIVE;
    e.tempo = t.bpm;
    e.song_pos_beats = std::llround(t.ppqPosition * CLAP_BEATTIME_FACTOR);
    e.song_pos_seconds = std::llround(t.timeInSeconds * CLAP_SECTIME_FACTOR);
    e.tsig_num = static_cast<uint16_t>(std::clamp(t.tsNum, 1, 65535));
    e.tsig_denom = static_cast<uint16_t>(std::clamp(t.tsDenom, 1, 65535));
    const double bar = 4.0 * e.tsig_num / e.tsig_denom;
    e.bar_number = static_cast<int32_t>(std::floor(t.ppqPosition / bar));
    e.bar_start = std::llround(e.bar_number * bar * CLAP_BEATTIME_FACTOR);
    e.loop_start_beats = std::llround(t.ppqLoopStart * CLAP_BEATTIME_FACTOR);
    e.loop_end_beats = std::llround(t.ppqLoopEnd * CLAP_BEATTIME_FACTOR);
    if (t.bpm > 0) {
        e.loop_start_seconds =
            std::llround((t.timeInSeconds + (t.ppqLoopStart - t.ppqPosition) * 60 / t.bpm) * CLAP_SECTIME_FACTOR);
        e.loop_end_seconds =
            std::llround((t.timeInSeconds + (t.ppqLoopEnd - t.ppqPosition) * 60 / t.bpm) * CLAP_SECTIME_FACTOR);
    }
    return e;
}

} // namespace

void ClapPluginInstance::PortBuffers::allocate(const ClapPorts& ports, int32_t frames) {
    data.assign(static_cast<size_t>(frames) * ports.channels, 0.0f);
    uint32_t offset = 0;
    for (uint32_t i = 0; i < ports.count; i++) {
        buses[i] = {ptrs.data() + offset, nullptr, ports.sizes[i], 0, 0};
        for (uint32_t j = 0; j < ports.sizes[i]; j++, offset++)
            ptrs[offset] = data.data() + static_cast<size_t>(offset) * static_cast<size_t>(frames);
    }
}

void ClapPluginInstance::releasePedal(int16_t channel, uint32_t offset) {
    auto& keys = held_[static_cast<size_t>(channel)];
    for (size_t key = 0; key < keys.size(); ++key) {
        while (keys[key]) {
            auto& e = events_[used_++].note;
            e = {{sizeof e, offset, CLAP_CORE_EVENT_SPACE_ID, CLAP_EVENT_NOTE_OFF, 0}, -1, port_, channel,
                static_cast<int16_t>(key), 0.0};
            --keys[key];
            --heldCount_;
        }
    }
}

void ClapPluginInstance::addNotes(const dsp::HostedMidiEvent* notes, int32_t count) {
    if (port_ < 0 || !notes) return;
    uint32_t last = 0;
    for (int32_t i = 0; i < count; ++i) {
        const auto& m = notes[i];
        if (!m.numBytes || m.numBytes > 3) continue;
        last = std::clamp(static_cast<uint32_t>(std::max(0, m.samplePosition)), last, frames_ - 1);
        if (midi_) {
            auto& e = events_[used_++].midi;
            e = {{sizeof e, last, CLAP_CORE_EVENT_SPACE_ID, CLAP_EVENT_MIDI, 0}, static_cast<uint16_t>(port_), {}};
            std::copy_n(m.data, m.numBytes, e.data);
        } else {
            const int status = m.data[0] & 0xf0;
            if (m.numBytes < 3) continue;
            const auto channel = static_cast<uint8_t>(m.data[0] & 15);
            const auto key = m.data[1] & 127u;
            if (status == 0xb0 && key == 64) {
                sustain_[channel] = m.data[2] >= 64;
                if (!sustain_[channel]) releasePedal(channel, last);
                continue;
            }
            if (status != 0x80 && status != 0x90) continue;
            if (sustain_[channel] && (status == 0x80 || !m.data[2]) && held_[channel][key] < 255 &&
                heldCount_ < maxNotes) {
                ++held_[channel][key];
                ++heldCount_;
                continue;
            }
            auto& e = events_[used_++].note;
            const uint16_t type = status == 0x90 && m.data[2] ? CLAP_EVENT_NOTE_ON : CLAP_EVENT_NOTE_OFF;
            e = {{sizeof e, last, CLAP_CORE_EVENT_SPACE_ID, type, 0}, -1, port_, static_cast<int16_t>(m.data[0] & 15),
                static_cast<int16_t>(m.data[1] & 127), static_cast<double>(m.data[2] & 127) / 127.0};
        }
    }
}

void ClapPluginInstance::process(float* const* channels, int32_t num, int32_t frames, const dsp::HostedMidiEvent* midi,
    int32_t count, const dsp::TransportInfo* time) {
    if (frames <= 0 || num <= 0 || !channels) return;
    // On failure the input remains untouched for effects. Instruments have no dry path.
    auto fallback = [&] {
        if (desc_.isInstrument)
            for (int32_t i = 0; i < num; i++) std::fill_n(channels[i], frames, 0.0f);
    };
    if (suspended_.load() || busy_.test_and_set()) {
        // Preserve order across a restart. An overflow forces a reset on the next active block.
        if (midi && count > 0) {
            if (count > maxNotes - deferredCount_) {
                deferredCount_ = maxNotes + 1;
            } else {
                for (int32_t i = 0; i < count; ++i) {
                    auto& event = deferred_[static_cast<size_t>(deferredCount_++)];
                    event = midi[i];
                    event.samplePosition = 0;
                }
            }
        }
        fallback();
        return;
    }
    struct Unlock {
        std::atomic_flag& flag;
        ~Unlock() { flag.clear(); }
    } unlock{busy_};
    if (!active_ || frames > maxFrames_ || failed_) {
        fallback();
        return;
    }
    const AudioThreadScope audio(this);
    auto* p = plugin_.get();
    if (!started_) {
        started_ = p->start_processing(p);
        if (!started_) {
            failed_ = true;
            fallback();
            return;
        }
    }
    frames_ = static_cast<uint32_t>(frames);
    beginEvents();
    if (deferredCount_ > maxNotes || count > maxNotes - deferredCount_) {
        if (p->reset) p->reset(p);
        sleeping_ = false;
        sustain_ = {};
        held_ = {};
        heldCount_ = 0;
    } else {
        addNotes(deferred_.data(), deferredCount_);
        addNotes(midi, count);
    }
    deferredCount_ = 0;
    renderedBlocks_.fetch_add(1, std::memory_order_relaxed);
    const bool wake = wakePending_.exchange(false);
    const auto& prev = lastTransport_;
    const bool transportChanged =
        hadTransport_ != (time != nullptr) ||
        (time &&
            (time->isPlaying != prev.isPlaying || time->isLooping != prev.isLooping || time->bpm != prev.bpm ||
                time->tsNum != prev.tsNum || time->tsDenom != prev.tsDenom || time->ppqLoopStart != prev.ppqLoopStart ||
                time->ppqLoopEnd != prev.ppqLoopEnd || time->timeInSamples != prev.timeInSamples ||
                time->ppqPosition != prev.ppqPosition || time->timeInSeconds != prev.timeInSeconds));
    hadTransport_ = time != nullptr;
    if (time) lastTransport_ = *time;
    bool quiet = sleeping_ && !transportChanged && !used_ && !wake && !processRequested_.load();
    const auto available = static_cast<uint32_t>(num);
    for (uint32_t c = 0; c < inputs_.main; c++) {
        auto* src = channels[std::min(c, available - 1)];
        std::copy_n(src, frames, in_.ptrs[c]);
        if (quiet) quiet = std::all_of(src, src + frames, [](float s) { return s == 0; });
    }
    steady_ += frames;
    if (quiet) {
        fallback();
        return;
    }
    for (uint32_t i = 0; i < outputs_.count; ++i) out_.buses[i].constant_mask = 0;
    for (uint32_t i = 0; i < outputs_.channels; ++i) std::fill_n(out_.ptrs[i], frames, 0.0f);
    clap_event_transport_t transport{};
    if (time) transport = timeEvent(*time);
    const clap_process_t block{steady_ - frames, frames_, time ? &transport : nullptr, in_.buses.data(),
        out_.buses.data(), inputs_.count, outputs_.count, &incoming_, &outgoing_};
    const auto result = p->process(p, &block);
    if (result == CLAP_PROCESS_ERROR) {
        failed_ = true;
        fallback();
        return;
    }
    sleeping_ = result == CLAP_PROCESS_SLEEP;
    for (uint32_t c = 0; c < std::min(available, 2u); c++) {
        const auto idx = std::min(c, outputs_.main - 1);
        if (out_.buses[0].constant_mask & (uint64_t{1} << idx)) std::fill_n(channels[c], frames, out_.ptrs[idx][0]);
        else
            std::copy_n(out_.ptrs[idx], frames, channels[c]);
    }
}

} // namespace nota::pluginhost::detail::clap
