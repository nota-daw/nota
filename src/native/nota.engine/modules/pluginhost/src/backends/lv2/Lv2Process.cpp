// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/lv2/Lv2PluginInstance.h"

#include <lv2/atom/forge.h>
#include <lv2/atom/util.h>

#include <algorithm>
#include <cmath>
#include <cstring>

namespace nota::pluginhost::detail::lv2 {

void Lv2PluginInstance::writeInputs(
    int32_t frames, const dsp::HostedMidiEvent* midi, int32_t count, const dsp::TransportInfo* time) {
    bool sendPosition = false;
    if (time) {
        const auto& last = lastTransport_;
        sendPosition = !sentTransport_ || time->isPlaying != last.isPlaying || time->bpm != last.bpm ||
                       time->tsNum != last.tsNum || time->tsDenom != last.tsDenom ||
                       time->timeInSamples != expectedFrame_;
        lastTransport_ = *time;
        sentTransport_ = true;
        expectedFrame_ = time->timeInSamples + (time->isPlaying ? frames : 0);
    }

    // An editor may write to its ports in any order, so take everything before the ports are filled.
    size_t editorEvents = 0;
    while (editorEvents < fromEditor_.size() && editor_.toPlugin().pop(fromEditor_[editorEvents])) ++editorEvents;

    for (uint32_t port = 0; port < ports_.list.size(); ++port) {
        const auto kind = ports_.list[port].kind;
        if (kind == lv2model::PortKind::AtomOut) {
            auto* out = reinterpret_cast<LV2_Atom*>(atoms_[port].data());
            out->type = urid_.atomChunk;
            out->size = static_cast<uint32_t>(atoms_[port].size() * sizeof(uint64_t) - sizeof(LV2_Atom));
        }
        if (kind != lv2model::PortKind::AtomIn) continue;

        lv2_atom_forge_set_buffer(
            &forge_, reinterpret_cast<uint8_t*>(atoms_[port].data()), atoms_[port].size() * sizeof(uint64_t));
        LV2_Atom_Forge_Frame sequence;
        lv2_atom_forge_sequence_head(&forge_, &sequence, 0);

        if (sendPosition && static_cast<int32_t>(port) == positionPort_) {
            const double beatsPerBar = std::max(1, time->tsNum);
            const double beat = time->ppqPosition * std::max(1, time->tsDenom) / 4.0;
            const double bar = std::floor(beat / beatsPerBar);
            LV2_Atom_Forge_Frame object;
            lv2_atom_forge_frame_time(&forge_, 0);
            lv2_atom_forge_object(&forge_, &object, 0, urid_.position);
            lv2_atom_forge_key(&forge_, urid_.frame);
            lv2_atom_forge_long(&forge_, time->timeInSamples);
            lv2_atom_forge_key(&forge_, urid_.speed);
            lv2_atom_forge_float(&forge_, time->isPlaying ? 1.0f : 0.0f);
            lv2_atom_forge_key(&forge_, urid_.bar);
            lv2_atom_forge_long(&forge_, static_cast<int64_t>(bar));
            lv2_atom_forge_key(&forge_, urid_.barBeat);
            lv2_atom_forge_float(&forge_, static_cast<float>(beat - bar * beatsPerBar));
            lv2_atom_forge_key(&forge_, urid_.beatUnit);
            lv2_atom_forge_int(&forge_, time->tsDenom);
            lv2_atom_forge_key(&forge_, urid_.beatsPerBar);
            lv2_atom_forge_float(&forge_, static_cast<float>(beatsPerBar));
            // In the beats beatUnit names, as barBeat is; the host counts quarter notes.
            lv2_atom_forge_key(&forge_, urid_.beatsPerMinute);
            lv2_atom_forge_float(&forge_, static_cast<float>(time->bpm * std::max(1, time->tsDenom) / 4.0));
            lv2_atom_forge_pop(&forge_, &object);
        }

        for (size_t i = 0; i < editorEvents; ++i) {
            const Message& fromEditor = fromEditor_[i];
            if (fromEditor.port == port && fromEditor.size >= sizeof(LV2_Atom)) {
                const auto* atom = reinterpret_cast<const LV2_Atom*>(fromEditor.data.data());
                const uint32_t total = lv2_atom_total_size(atom);
                if (total <= fromEditor.size && forge_.offset + total + 16 <= forge_.size) {
                    lv2_atom_forge_frame_time(&forge_, 0);
                    lv2_atom_forge_write(&forge_, atom, total);
                }
            }
        }

        if (static_cast<int32_t>(port) == midiPort_) {
            const auto event = [this](int64_t at, const uint8_t* bytes, uint32_t size) {
                if (forge_.offset + sizeof(LV2_Atom_Event) + 8 > forge_.size) {
                    notesLost_ = true; // a release may be among them, so the next block releases everything
                    return;
                }
                lv2_atom_forge_frame_time(&forge_, at);
                lv2_atom_forge_atom(&forge_, size, urid_.midiEvent);
                lv2_atom_forge_write(&forge_, bytes, size);
            };
            if (notesLost_) {
                // Events were dropped, while control held the instance or for want of room: release the
                // sustain pedal and every note.
                notesLost_ = false;
                for (uint8_t channel = 0; channel < 16; ++channel) {
                    for (const uint8_t controller : {uint8_t{64}, uint8_t{123}}) {
                        const uint8_t off[3] = {static_cast<uint8_t>(0xb0 | channel), controller, 0};
                        event(0, off, 3);
                    }
                }
            }
            int64_t last = 0;
            for (int32_t i = 0; midi && i < count; ++i) {
                const auto& m = midi[i];
                if (!m.numBytes || m.numBytes > 3) continue;
                last = std::clamp<int64_t>(m.samplePosition, last, frames - 1);
                event(last, m.data, m.numBytes);
            }
        }
        lv2_atom_forge_pop(&forge_, &sequence);
    }
}

void Lv2PluginInstance::process(float* const* channels, int32_t num, int32_t frames, const dsp::HostedMidiEvent* midi,
    int32_t count, const dsp::TransportInfo* time) {
    if (frames <= 0 || num <= 0 || !channels) return;
    // Effects keep their dry input when they cannot run; instruments have none.
    const auto fallback = [&] {
        if (desc_.isInstrument)
            for (int32_t c = 0; c < num; ++c) std::fill_n(channels[c], frames, 0.0f);
    };
    if (busy_.test_and_set()) {
        if (midi && count > 0) notesLost_ = true;
        fallback();
        return;
    }
    struct Unlock {
        std::atomic_flag& flag;
        ~Unlock() { flag.clear(); }
    } unlock{busy_};
    if (!instance_ || !active_ || frames > maxFrames_) {
        fallback();
        return;
    }

    for (const auto& p : params_) controls_[p->port] = p->plain();
    if (freeWheelPort_ >= 0) controls_[size_t(freeWheelPort_)] = offline_ ? 1.0f : 0.0f;
    if (enabledPort_ >= 0) controls_[size_t(enabledPort_)] = 1.0f;

    int32_t input = 0;
    for (uint32_t i = 0; i < ports_.list.size(); ++i) {
        if (ports_.list[i].kind != lv2model::PortKind::AudioIn) continue;
        if (input < std::min(2, static_cast<int32_t>(ports_.audioIns)))
            std::copy_n(channels[std::min(input, num - 1)], frames, audio_[i].data());
        else
            std::fill_n(audio_[i].data(), frames, 0.0f);
        ++input;
    }
    writeInputs(frames, midi, count, time);
    lilv_instance_run(instance_, static_cast<uint32_t>(frames));
    for (uint32_t i = 0; i < ports_.list.size(); ++i)
        if (ports_.list[i].kind == lv2model::PortKind::ControlOut)
            outputs_[i].store(controls_[i], std::memory_order_relaxed);

    if (worker_) {
        Message response;
        while (responses_.pop(response))
            if (worker_->work_response)
                worker_->work_response(lilv_instance_get_handle(instance_), response.size, response.data.data());
        if (worker_->end_run) worker_->end_run(lilv_instance_get_handle(instance_));
    }

    const int32_t outputs = mainOutputChannelCount();
    int32_t output = 0;
    float* mains[2] = {nullptr, nullptr};
    for (uint32_t i = 0; i < ports_.list.size() && output < outputs; ++i)
        if (ports_.list[i].kind == lv2model::PortKind::AudioOut) mains[output++] = audio_[i].data();
    for (int32_t c = 0; c < std::min(num, 2); ++c) std::copy_n(mains[std::min(c, outputs - 1)], frames, channels[c]);

    if (latencyPort_ >= 0) {
        const float value = controls_[size_t(latencyPort_)];
        latency_.store(std::isfinite(value) ? static_cast<int32_t>(std::clamp(value, 0.0f, 1.0e7f)) : 0);
    }

    if (!editor_.isOpen()) return;
    for (uint32_t port = 0; port < ports_.list.size(); ++port) {
        if (ports_.list[port].kind != lv2model::PortKind::AtomOut) continue;
        const auto* sequence = reinterpret_cast<const LV2_Atom_Sequence*>(atoms_[port].data());
        if (sequence->atom.type != urid_.atomSequence) continue;
        LV2_ATOM_SEQUENCE_FOREACH(sequence, ev) {
            Message message;
            if (message.assign(port, &ev->body, lv2_atom_total_size(&ev->body))) editor_.toEditor().push(message);
        }
    }
}

} // namespace nota::pluginhost::detail::lv2
