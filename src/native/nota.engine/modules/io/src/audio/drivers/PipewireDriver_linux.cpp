// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "audio/drivers/PipewireDriver_linux.h"

#include "audio/drivers/PipewireDriverApi_linux.h"
#include "audio/drivers/PipewireDriverAvailability_linux.h"
#include "audio/drivers/PipewireDriverDevices_linux.h"

#if defined(__linux__)

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstddef>
#include <cstring>
#include <iostream>
#include <memory>
#include <mutex>
#include <string>
#include <utility>
#include <vector>

namespace nota::io::audio {
namespace {

int64_t nowNs() noexcept {
    return std::chrono::duration_cast<std::chrono::nanoseconds>(std::chrono::steady_clock::now().time_since_epoch())
        .count();
}

std::string buildStreamProps(
    const char* category, const char* role, const std::string& targetObject, int32_t bufferFrames, double sampleRate) {
    std::string props = "application.name=Nota media.type=Audio media.category=";
    props += category;
    props += " media.role=";
    props += role;
    if (!targetObject.empty()) {
        props += " target.object=";
        props += targetObject;
    }
    if (bufferFrames > 0 && sampleRate > 0.0) {
        props += " node.latency=";
        props += std::to_string(bufferFrames);
        props += "/";
        props += std::to_string(static_cast<int>(sampleRate));
    }
    return props;
}

// Human-readable name for a negotiated SPA channel position (output channel names, ASIO
// channelInfo parity). Returns nullptr for positions we don't name.
const char* channelPositionText(uint32_t pos) {
    switch (pos) {
    case SPA_AUDIO_CHANNEL_FL: return "Left";
    case SPA_AUDIO_CHANNEL_FR: return "Right";
    case SPA_AUDIO_CHANNEL_FC: return "Center";
    case SPA_AUDIO_CHANNEL_LFE: return "LFE";
    case SPA_AUDIO_CHANNEL_SL: return "Side Left";
    case SPA_AUDIO_CHANNEL_SR: return "Side Right";
    case SPA_AUDIO_CHANNEL_RL: return "Rear Left";
    case SPA_AUDIO_CHANNEL_RR: return "Rear Right";
    case SPA_AUDIO_CHANNEL_MONO: return "Mono";
    default: return nullptr;
    }
}

} // namespace

namespace detail {

PipewireStreamBase::PipewireStreamBase(int32_t initialChannels) : channels_(initialChannels) {}

PipewireStreamBase::~PipewireStreamBase() {
    stopStream();
}

const char* PipewireStreamBase::openStream(const char* loopName, const char* streamName, const std::string& props,
    const pw_stream_events* events, void* callbackData) {
    loop_ = api_->threadLoopNew(loopName, nullptr);
    if (!loop_) return "threadLoopNew";

    // pw_stream_new_simple creates (and owns) its internal context + core connection
    // on the given loop; a second one would just idle.
    pw_properties* p = api_->propertiesNewString(props.c_str());
    stream_ = p ? api_->streamNewSimple(api_->threadLoopGetLoop(loop_), streamName, p, events, callbackData) : nullptr;
    if (!stream_) {
        if (p) api_->propertiesFree(p); // pw_stream_new_simple only consumes p on success
        return "streamNewSimple";
    }
    return nullptr;
}

const char* PipewireStreamBase::buildFormat(const spa_audio_info_raw& raw) {
    podBuilder_ = {};
    podBuilder_.data = podBuffer_;
    podBuilder_.size = static_cast<uint32_t>(sizeof(podBuffer_));
    const spa_pod* param = spa_format_audio_raw_build(&podBuilder_, SPA_PARAM_EnumFormat, &raw);
    if (!param) return "buildEnumFormat";

    // pw_stream_connect keeps the params array by pointer (it is read again during
    // negotiation on the data loop) — it must outlive the caller's start().
    connectParams_[0] = param;
    return nullptr;
}

const char* PipewireStreamBase::connectStream(pw_direction direction) {
    const int r = api_->streamConnect(stream_, direction, PW_ID_ANY,
        static_cast<pw_stream_flags>(
            PW_STREAM_FLAG_AUTOCONNECT | PW_STREAM_FLAG_MAP_BUFFERS | PW_STREAM_FLAG_RT_PROCESS),
        connectParams_, 1);
    if (r != 0) return "streamConnect";
    if (api_->threadLoopStart(loop_) != 0) return "threadLoopStart";
    loopStarted_ = true;
    return nullptr;
}

bool PipewireStreamBase::waitForFormat(std::chrono::steady_clock::time_point deadline) {
    api_->threadLoopLock(loop_);
    while (!formatNegotiated_) {
        const auto now = std::chrono::steady_clock::now();
        if (now >= deadline) break;

        if (api_->threadLoopGetTime && api_->threadLoopTimedWaitFull) {
            timespec wake{};
            const auto remaining = std::chrono::duration_cast<std::chrono::nanoseconds>(deadline - now).count();
            if (api_->threadLoopGetTime(loop_, &wake, std::max<int64_t>(remaining, 1)) < 0) break;
            if (api_->threadLoopTimedWaitFull(loop_, &wake) < 0) break;
        } else {
            // Compatibility path for normal starts on older PipeWire libraries.
            api_->threadLoopTimedWait(loop_, 1);
        }
    }
    api_->threadLoopUnlock(loop_);
    return formatNegotiated_;
}

bool PipewireStreamBase::readFormat(const spa_pod* param, spa_audio_info_raw& raw) {
    if (spa_format_audio_raw_parse(param, &raw) < 0 || raw.channels == 0) return false;
    channels_.store(static_cast<int32_t>(raw.channels), std::memory_order_relaxed);
    negotiatedRate_.store(raw.rate, std::memory_order_relaxed);
    return true;
}

void PipewireStreamBase::completeFormatNegotiation() {
    formatNegotiated_ = true; // under the loop lock (see waitForFormat())
    if (api_ && loop_) api_->threadLoopSignal(loop_, false);
}

void PipewireStreamBase::stopStream() {
    running_ = false;
    if (api_ && loopStarted_) api_->threadLoopStop(loop_);
    loopStarted_ = false;
    if (api_ && stream_) {
        // pw_stream_destroy belongs to the loop thread (or a locked one): the loop is
        // stopped here, lock anyway to keep the invariant explicit (ASIO quiesce() parity).
        api_->threadLoopLock(loop_);
        api_->streamDestroy(stream_);
        api_->threadLoopUnlock(loop_);
        stream_ = nullptr;
    }
    if (api_ && loop_) {
        api_->threadLoopDestroy(loop_);
        loop_ = nullptr;
    }
}

// ---------------------------------------------------------------------------
// Output stream
// ---------------------------------------------------------------------------
PipewireOutputStream::PipewireOutputStream() : PipewireStreamBase(2) {}

PipewireOutputStream::~PipewireOutputStream() {
    stop();
}

bool PipewireOutputStream::start(RenderCallback render, const OutputStreamConfig& cfg) {
    return startImpl(std::move(render), cfg, nullptr);
}

bool PipewireOutputStream::startForAvailability(
    RenderCallback render, const OutputStreamConfig& cfg, std::chrono::steady_clock::time_point deadline) {
    return startImpl(std::move(render), cfg, &deadline);
}

bool PipewireOutputStream::startImpl(
    RenderCallback render, const OutputStreamConfig& cfg, const std::chrono::steady_clock::time_point* probeDeadline) {
    if (running_) return true;
    formatNegotiated_ = false;
    negotiatedFrames_.store(0, std::memory_order_relaxed);
    if (probeDeadline && std::chrono::steady_clock::now() >= *probeDeadline) return fail("formatTimeout");
    const PipewireApi* api = pipewireApi();
    if (!api) return false;
    api_ = api;
    render_ = std::move(render);
    configuredBufferFrames_ = cfg.bufferFrames;
    requestedRate_ = cfg.sampleRate;
    lastError_.clear(); // fresh attempt: the fallback reason describes this run only

    std::string targetUid;
    if (!probeDeadline && cfg.device != 0) {
        PipewireDevices devices;
        enumeratePipewire(api, /*inputScope=*/false, devices);
        targetUid = uidForDeviceIndex(devices, cfg.device);
    }
    // Probe mode keeps the wildcard target: negotiation itself proves a usable sink.
    if (!targetUid.empty()) std::cerr << "pipewire output: targeting device " << targetUid << "\n";

    const std::string props =
        buildStreamProps("Playback", "Music", serialForUid(targetUid), cfg.bufferFrames, cfg.sampleRate);
    if (const char* step = openStream("nota-audio-out", "nota", props, &kStreamEvents, this)) return fail(step);

    spa_audio_info_raw raw{};
    raw.format = SPA_AUDIO_FORMAT_F32;
    raw.rate = cfg.sampleRate > 0.0 ? static_cast<uint32_t>(cfg.sampleRate) : 0;
    raw.channels = 2;
    raw.position[0] = SPA_AUDIO_CHANNEL_FL;
    raw.position[1] = SPA_AUDIO_CHANNEL_FR;
    if (const char* step = buildFormat(raw)) return fail(step);
    if (const char* step = connectStream(PW_DIRECTION_OUTPUT)) return fail(step);

    // Callers (IoOps::start) read sampleRate() immediately after start() and seed the
    // transport with it — a 0 here silences the whole engine. ASIO knows the rate at
    // open time; PipeWire negotiates the Format asynchronously on the loop thread, so
    // block (bounded) until it arrives, like the input stream below.
    const auto deadline = probeDeadline ? *probeDeadline : std::chrono::steady_clock::now() + std::chrono::seconds(3);
    if (!waitForFormat(deadline)) return fail("formatTimeout");
    lastTickNs_.store(nowNs(), std::memory_order_relaxed); // grace starts here (ASIO start() parity)
    running_ = true;
    return true;
}

void PipewireOutputStream::stop() {
    stopStream();
    collectStreamEvents();
    render_ = nullptr;
}

int32_t PipewireOutputStream::bufferFrames() const {
    uint64_t currentQuantum = 0;
    // This getter can run on the engine's audio thread for latency reporting.
    // pw_stream_get_time_n() is explicitly RT-safe, so do not take the loop lock here.
    if (api_ && stream_ && api_->streamGetTimeN) {
        pw_time time{};
        if (api_->streamGetTimeN(stream_, &time, sizeof(time)) >= 0) currentQuantum = time.size;
    }
    return selectPipewireBufferFrames(
        negotiatedFrames_.load(std::memory_order_relaxed), configuredBufferFrames_, currentQuantum);
}

std::string PipewireOutputStream::outputChannelName(int32_t index) const {
    if (index < 0 || index >= outputChannelCount()) return {};
    if (const char* named = channelPositionText(positions_[index].load(std::memory_order_relaxed))) return named;
    return "Channel " + std::to_string(index + 1);
}

int32_t PipewireOutputStream::pollDeviceEvent() {
    collectStreamEvents();
    // ASIO parity (AsioSession::pollEvent): a reset the driver asked for first, then the
    // silence watchdog — a stream stuck unlinked/paused (device gone) must surface as
    // DriverFailed, not linger as a permanent silent render.
    if (resetRequested_.exchange(false, std::memory_order_acq_rel))
        return static_cast<int32_t>(AudioDeviceEvent::ResetRequested);
    if (failed_.exchange(false, std::memory_order_acq_rel)) {
        collectStreamEvents(); // the producer publishes failed_ after the error slot
        return static_cast<int32_t>(AudioDeviceEvent::DriverFailed);
    }
    if (running_ && lastTickNs_.load(std::memory_order_relaxed) != 0) {
        const int64_t silentNs = nowNs() - lastTickNs_.load(std::memory_order_relaxed);
        if (silentNs > kWatchdogNs) {
            failed_.store(true, std::memory_order_relaxed);
            lastError_ = "no audio callback for over 2 s (stream not linked or device gone)";
            return static_cast<int32_t>(AudioDeviceEvent::DriverFailed);
        }
    }
    return static_cast<int32_t>(AudioDeviceEvent::None);
}

void PipewireOutputStream::onProcess(void* data) {
    static_cast<PipewireOutputStream*>(data)->renderInto();
}

void PipewireOutputStream::queueStreamError(const char* error) noexcept {
    uint8_t expected = kErrorSlotFree;
    if (!errorSlotState_.compare_exchange_strong(
            expected, kErrorSlotFilling, std::memory_order_acq_rel, std::memory_order_acquire))
        return; // keep the first pending error until the control thread consumes it

    const char* text = error ? error : "stream error";
    const std::size_t length = std::min(std::strlen(text), errorBuffer_.size() - 1);
    std::memcpy(errorBuffer_.data(), text, length);
    errorBuffer_[length] = '\0';
    errorSlotState_.store(kErrorSlotReady, std::memory_order_release);
}

void PipewireOutputStream::collectStreamEvents() {
    const int state = pendingState_.exchange(kNoPendingState, std::memory_order_acq_rel);
    if (state != kNoPendingState) {
        const char* name =
            api_ && api_->streamStateAsString ? api_->streamStateAsString(static_cast<pw_stream_state>(state)) : "?";
        std::cerr << "pipewire output: state -> " << name << "\n";
    }

    uint8_t expected = kErrorSlotReady;
    if (!errorSlotState_.compare_exchange_strong(
            expected, kErrorSlotReading, std::memory_order_acq_rel, std::memory_order_acquire))
        return;

    lastError_.assign(errorBuffer_.data());
    std::cerr << "pipewire output: stream error: " << lastError_ << "\n";
    errorSlotState_.store(kErrorSlotFree, std::memory_order_release);
}

void PipewireOutputStream::onStateChanged(
    void* data, enum pw_stream_state, enum pw_stream_state state, const char* error) {
    auto* self = static_cast<PipewireOutputStream*>(data);
    self->pendingState_.store(static_cast<int>(state), std::memory_order_relaxed);
    if (state != PW_STREAM_STATE_ERROR) return;

    self->queueStreamError(error);
    self->failed_.store(true, std::memory_order_release);
}

void PipewireOutputStream::onParamChanged(void* data, uint32_t id, const struct spa_pod* param) {
    auto* self = static_cast<PipewireOutputStream*>(data);
    if (!param) return;
    if (id == SPA_PARAM_Format) {
        spa_audio_info_raw raw{};
        if (self->readFormat(param, raw)) {
            for (uint32_t c = 0; c < raw.channels && c < SPA_AUDIO_MAX_CHANNELS; ++c)
                self->positions_[c].store(raw.position[c], std::memory_order_relaxed);
            self->completeFormatNegotiation();
            // The device runs at a rate other than the one asked for: tell the engine
            // once (ASIO kEventResetRequested / driverRate_ parity) so it follows.
            const double requested = self->requestedRate_;
            if (requested > 0.0 && raw.rate > 0 && std::abs(static_cast<double>(raw.rate) - requested) > 0.5) {
                self->driverChangedRate_.store(static_cast<double>(raw.rate), std::memory_order_release);
                self->resetRequested_.store(true, std::memory_order_release);
            }
        }
    } else if (id == SPA_PARAM_Buffers) {
        const auto* obj = reinterpret_cast<const spa_pod_object*>(param);
        const spa_pod_prop* prop = nullptr;
        SPA_POD_OBJECT_FOREACH(obj, prop) {
            if (prop->key == SPA_PARAM_BUFFERS_size) {
                // Buffer size in BYTES; the engine counts frames (ASIO parity).
                int32_t size = 0;
                uint32_t nValues = 0, choice = 0;
                const spa_pod* values = spa_pod_get_values(&prop->value, &nValues, &choice);
                const int32_t ch = self->channels_.load(std::memory_order_relaxed);
                if (values && nValues > 0 && spa_pod_get_int(values, &size) == 0 && size > 0 && ch > 0)
                    self->negotiatedFrames_.store(
                        size / (ch * static_cast<int32_t>(sizeof(float))), std::memory_order_relaxed);
            }
        }
    }
}

const pw_stream_events PipewireOutputStream::kStreamEvents = {
    .version = PW_VERSION_STREAM_EVENTS,
    .destroy = nullptr,
    .state_changed = onStateChanged,
    .control_info = nullptr,
    .io_changed = nullptr,
    .param_changed = onParamChanged,
    .add_buffer = nullptr,
    .remove_buffer = nullptr,
    .process = onProcess,
    .drained = nullptr,
    .command = nullptr,
    .trigger_done = nullptr,
};

void PipewireOutputStream::renderInto() {
    lastTickNs_.store(nowNs(), std::memory_order_relaxed); // watchdog tick (ASIO lastTickNs_ parity)
    pw_buffer* b = api_->streamDequeueBuffer(stream_);
    if (!b) {
        if (xrun_) xrun_();
        return;
    }
    spa_buffer* buf = b->buffer;
    spa_data* d = &buf->datas[0];
    auto* dst = static_cast<float*>(d ? d->data : nullptr);
    const int32_t ch = channels_.load(std::memory_order_relaxed);
    if (!dst || ch <= 0) {
        api_->streamQueueBuffer(stream_, b);
        return;
    }
    const uint32_t stride = static_cast<uint32_t>(sizeof(float)) * static_cast<uint32_t>(ch);
    uint32_t frames = d->maxsize / stride;
    const auto requested = static_cast<uint32_t>(std::min<uint64_t>(b->requested, frames));
    if (requested > 0) frames = requested;
    const int32_t n = static_cast<int32_t>(frames);
    negotiatedFrames_.store(n, std::memory_order_relaxed);
    // ASIO parity (bufferSwitch with live_ == nullptr): once the stream is known dead
    // (state ERROR or watchdog), stop driving the graph — hand back silence until the
    // app's restart tears this stream down.
    if (failed_.load(std::memory_order_relaxed)) {
        std::memset(dst, 0, static_cast<std::size_t>(frames) * stride);
        d->chunk->offset = 0;
        d->chunk->stride = static_cast<int>(stride);
        d->chunk->size = frames * stride;
        api_->streamQueueBuffer(stream_, b);
        return;
    }
    if (render_) stage_.process(render_, dst, ch, n);
    else
        std::memset(dst, 0, static_cast<std::size_t>(frames) * stride);

    d->chunk->offset = 0;
    d->chunk->stride = static_cast<int>(stride);
    d->chunk->size = frames * stride;
    api_->streamQueueBuffer(stream_, b);
}

bool PipewireOutputStream::fail(const char* step) {
    std::cerr << "pipewire output: start failed at " << step << "\n";
    stop();
    return false;
}

// ---------------------------------------------------------------------------
// Input stream
// ---------------------------------------------------------------------------
PipewireInputStream::PipewireInputStream() : PipewireStreamBase(0) {}

PipewireInputStream::~PipewireInputStream() {
    stop();
}

bool PipewireInputStream::start(InputCallback cb, uint32_t device, double preferredRate) {
    return startImpl(std::move(cb), device, preferredRate, nullptr);
}

bool PipewireInputStream::startForAvailability(
    InputCallback cb, double preferredRate, std::chrono::steady_clock::time_point deadline) {
    return startImpl(std::move(cb), 0, preferredRate, &deadline);
}

bool PipewireInputStream::startImpl(InputCallback cb, uint32_t device, double preferredRate,
    const std::chrono::steady_clock::time_point* probeDeadline) {
    if (running_) return true;
    formatNegotiated_ = false;
    if (probeDeadline && std::chrono::steady_clock::now() >= *probeDeadline) return fail("formatTimeout");
    const PipewireApi* api = pipewireApi();
    if (!api) return false;
    api_ = api;
    cb_ = std::move(cb);

    std::string targetSerial;
    uint32_t nativePositions[SPA_AUDIO_MAX_CHANNELS] = {};
    uint32_t nativeChannels = 0;
    if (!probeDeadline) {
        PipewireDevices devices;
        enumeratePipewire(api, /*inputScope=*/true, devices);
        const std::string targetUid = uidForDeviceIndex(devices, device);
        // Device 0 (nothing saved) and an index that no longer resolves both mean "the
        // session default": resolve it here so the capture pins the WirePlumber default
        // source and mirrors its native channel count (a wildcard capture would negotiate
        // the 2-channel session default, hiding a multi-channel interface's inputs).
        const std::string resolvedUid = !targetUid.empty() ? targetUid : defaultDeviceUid(devices);
        targetSerial = serialForUid(resolvedUid);
        if (!resolvedUid.empty()) std::cerr << "pipewire input: targeting device " << resolvedUid << "\n";

        // Mirror the target node's native channel count and positions, otherwise
        // a wildcard capture negotiates the session default (stereo).
        nativeChannels = targetSerial.empty() ? 0 : nodeCaptureFormat(api, targetSerial, nativePositions);
        if (nativeChannels > 0) std::cerr << "pipewire input: native format " << nativeChannels << " channels\n";
    }
    // Probe mode keeps the wildcard capture: negotiation itself proves a usable source.

    const std::string props = buildStreamProps("Capture", "Music", targetSerial, /*bufferFrames=*/0, preferredRate);
    if (const char* step = openStream("nota-audio-in", "nota-capture", props, &kStreamEvents, this)) return fail(step);

    spa_audio_info_raw raw{};
    raw.format = SPA_AUDIO_FORMAT_F32;
    raw.rate = preferredRate > 0.0 ? static_cast<uint32_t>(preferredRate + 0.5) : 0;
    raw.channels = 0; // fallback: accept whatever the source gives
    if (nativeChannels > 0 && nativeChannels <= SPA_AUDIO_MAX_CHANNELS) {
        raw.channels = nativeChannels;
        for (uint32_t c = 0; c < nativeChannels; ++c) raw.position[c] = nativePositions[c];
    }
    if (const char* step = buildFormat(raw)) return fail(step);
    if (const char* step = connectStream(PW_DIRECTION_INPUT)) return fail(step);

    // Probe callers (engine probeAudioInput) read channelCount() immediately
    // after start(); PipeWire negotiates the format asynchronously on the loop
    // thread, so block (bounded) until the Format param arrives.
    const auto deadline = probeDeadline ? *probeDeadline : std::chrono::steady_clock::now() + std::chrono::seconds(3);
    if (!waitForFormat(deadline)) return fail("formatTimeout");
    running_ = true;
    return true;
}

void PipewireInputStream::stop() {
    stopStream();
    if (const uint64_t n = overruns_.load(std::memory_order_relaxed))
        std::cerr << "pipewire input: " << n << " capture overruns this session\n"; // control thread (AR-6)
    cb_ = nullptr;
}

void PipewireInputStream::onProcess(void* data) {
    static_cast<PipewireInputStream*>(data)->captureInto();
}

void PipewireInputStream::onParamChanged(void* data, uint32_t id, const struct spa_pod* param) {
    auto* self = static_cast<PipewireInputStream*>(data);
    if (!param || id != SPA_PARAM_Format) return;
    spa_audio_info_raw raw{};
    if (self->readFormat(param, raw)) self->completeFormatNegotiation();
}

const pw_stream_events PipewireInputStream::kStreamEvents = {
    .version = PW_VERSION_STREAM_EVENTS,
    .destroy = nullptr,
    .state_changed = nullptr,
    .control_info = nullptr,
    .io_changed = nullptr,
    .param_changed = onParamChanged,
    .add_buffer = nullptr,
    .remove_buffer = nullptr,
    .process = onProcess,
    .drained = nullptr,
    .command = nullptr,
    .trigger_done = nullptr,
};

void PipewireInputStream::captureInto() {
    pw_buffer* b = api_->streamDequeueBuffer(stream_);
    if (!b) {
        // No xrun hook on IAudioInputStream (ASIO raises kOverload on its own channel):
        // count overruns here (AR-6: the audio thread does no I/O — the total is logged
        // in stop(), off the real-time path).
        overruns_.fetch_add(1, std::memory_order_relaxed);
        return;
    }
    spa_buffer* buf = b->buffer;
    spa_data* d = &buf->datas[0];
    const auto* src = static_cast<const float*>(d ? d->data : nullptr);
    const int32_t ch = channels_.load(std::memory_order_relaxed);
    if (!src || ch <= 0) {
        api_->streamQueueBuffer(stream_, b);
        return;
    }
    const uint32_t stride = static_cast<uint32_t>(sizeof(float)) * static_cast<uint32_t>(ch);
    uint32_t frames = d->maxsize / stride;
    if (d->chunk && d->chunk->size > 0) frames = static_cast<uint32_t>(d->chunk->size / stride);
    const auto requested = static_cast<uint32_t>(std::min<uint64_t>(b->requested, frames));
    if (requested > 0) frames = requested;
    if (cb_) cb_(src, static_cast<int32_t>(frames), ch);
    api_->streamQueueBuffer(stream_, b);
}

bool PipewireInputStream::fail(const char* step) {
    std::cerr << "pipewire input: start failed at " << step << "\n";
    stop();
    return false;
}

// Coupled input (ASIO full-duplex parity): every PipeWire stream is clocked by the
// graph, so a plain capture stream already runs on the same clock as this output —
// exactly what the coupled-input contract needs (see RecordingOps::openAudioInput).
std::unique_ptr<IAudioInputStream> PipewireOutputStream::createCoupledInputStream() {
    return std::make_unique<PipewireInputStream>();
}

// ---------------------------------------------------------------------------
// Driver
// ---------------------------------------------------------------------------
std::vector<AudioDeviceInfo> PipewireDriver::enumerateDevices(bool inputScope) const {
    // Short-lived cache (ASIO keeps its driver open instead): start()/resolveDeviceId()
    // each enumerate, and a full registry scan + connect per call is wasteful. 500 ms
    // keeps hotplug latency negligible.
    const auto now = std::chrono::steady_clock::now();
    std::lock_guard<std::mutex> lock(cacheMutex_);
    auto& entry = inputScope ? inCache_ : outCache_;
    if (entry.valid && now - entry.at < std::chrono::milliseconds(500)) return entry.infos;
    PipewireDevices devices;
    if (!enumeratePipewire(pipewireApi(), inputScope, devices)) return {};
    entry.infos = std::move(devices.infos);
    entry.at = now;
    entry.valid = true;
    return entry.infos;
}

uint32_t PipewireDriver::resolveDeviceId(std::string_view uid, bool inputScope) const {
    if (uid.empty()) return 0u;
    PipewireDevices devices;
    if (!enumeratePipewire(pipewireApi(), inputScope, devices)) return 0u;
    return findDeviceIndex(devices, uid);
}

std::string PipewireDriver::effectiveDeviceUid(std::string_view uid, bool inputScope) const {
    PipewireDevices devices;
    if (!enumeratePipewire(pipewireApi(), inputScope, devices)) return {};
    if (!uid.empty()) {
        if (const uint32_t index = findDeviceIndex(devices, uid); index > 0) return devices.infos[index - 1].uid;
    }
    // No saved device: the session default (WirePlumber "default" metadata).
    return defaultDeviceUid(devices);
}

std::shared_ptr<const IAudioDriver> createPipewireDriver() {
    return createPipewireDriver(isPipewireAvailable());
}

std::shared_ptr<const IAudioDriver> createPipewireDriver(bool alreadyAvailable) {
    if (!alreadyAvailable) return nullptr;
    return std::make_shared<PipewireDriver>();
}

} // namespace detail
} // namespace nota::io::audio

#else

namespace nota::io::audio::detail {
// Keep a valid translation unit on non-Linux platforms.
struct PipewireDriverUnused {};
} // namespace nota::io::audio::detail

#endif
