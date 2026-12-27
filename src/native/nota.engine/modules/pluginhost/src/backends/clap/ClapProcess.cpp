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

void ClapPluginInstance::addNotes(const dsp::HostedMidiEvent* notes, int32_t count) {
    if (port_ < 0 || !notes) return;
    if (count > 4096) {
        if (plugin_->reset) plugin_->reset(plugin_.get());
        return;
    }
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
            if (m.numBytes < 3 || (status != 0x80 && status != 0x90)) continue;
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
    addNotes(midi, count);
    renderedBlocks_.fetch_add(1, std::memory_order_relaxed);
    const bool wake = wakePending_.exchange(false);
    bool quiet = sleeping_ && !used_ && !wake && !processRequested_.load();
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
