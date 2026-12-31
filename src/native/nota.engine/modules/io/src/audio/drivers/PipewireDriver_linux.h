// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <nota/io/audio/AudioIoTypes.h>
#include <nota/io/audio/IAudioDriver.h>
#include <nota/io/audio/IAudioInputStream.h>
#include <nota/io/audio/IAudioOutputStream.h>
#include <nota/io/audio/OutputRouter.h>

#if defined(__linux__)

#pragma GCC diagnostic push // C99 extensions / C idioms used by the PipeWire & SPA headers
#pragma GCC diagnostic ignored "-Wpedantic"
#pragma GCC diagnostic ignored "-Wold-style-cast"
#include <spa/param/audio/format-utils.h>
#include <spa/param/buffers.h>
#include <spa/pod/iter.h>
#include <pipewire/pipewire.h>
#pragma GCC diagnostic pop

#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace nota::io::audio::detail {

static_assert(std::atomic<bool>::is_always_lock_free);
static_assert(std::atomic<int>::is_always_lock_free);
static_assert(std::atomic<int32_t>::is_always_lock_free);
static_assert(std::atomic<int64_t>::is_always_lock_free);
static_assert(std::atomic<uint8_t>::is_always_lock_free);
static_assert(std::atomic<uint32_t>::is_always_lock_free);
static_assert(std::atomic<uint64_t>::is_always_lock_free);
static_assert(std::atomic<double>::is_always_lock_free);

struct PipewireApi;

class PipewireStreamBase {
  protected:
    explicit PipewireStreamBase(int32_t initialChannels);
    ~PipewireStreamBase();

    const char* openStream(const char* loopName, const char* streamName, const std::string& props,
        const pw_stream_events* events, void* callbackData);
    const char* buildFormat(const spa_audio_info_raw& raw);
    const char* connectStream(pw_direction direction);
    bool waitForFormat(std::chrono::steady_clock::time_point deadline);
    bool readFormat(const spa_pod* param, spa_audio_info_raw& raw);
    void completeFormatNegotiation();
    void stopStream();

    const PipewireApi* api_ = nullptr;
    pw_thread_loop* loop_ = nullptr;
    pw_stream* stream_ = nullptr;
    bool loopStarted_ = false;

    // SPA pods require 8-byte alignment; a plain uint8_t array may land on any
    // offset inside the object and spa_pod_prop iteration would then silently
    // reject the built format ("no format given").
    alignas(8) uint8_t podBuffer_[1024];
    spa_pod_builder podBuilder_{};
    const spa_pod* connectParams_[1] = {nullptr};

    std::atomic<int32_t> channels_;
    std::atomic<uint32_t> negotiatedRate_{0};
    bool formatNegotiated_ = false;
    bool running_ = false;
};

class PipewireOutputStream final : public IAudioOutputStream, private PipewireStreamBase {
  public:
    PipewireOutputStream();
    ~PipewireOutputStream() override;

    bool start(RenderCallback render, const OutputStreamConfig& cfg) override;
    bool startForAvailability(
        RenderCallback render, const OutputStreamConfig& cfg, std::chrono::steady_clock::time_point deadline);
    void stop() override;
    double sampleRate() const override {
        const uint32_t negotiated = negotiatedRate_.load(std::memory_order_relaxed);
        return negotiated > 0 ? static_cast<double>(negotiated) : requestedRate_;
    }
    int32_t bufferFrames() const override;
    bool isRunning() const override { return running_; }
    bool silentFallback() const override { return false; }
    // ASIO parity (AsioSession::failureDetail_ via fallbackReason()): the PipeWire error
    // text ("no node available", stream error, watchdog silence) for the engine's fallback
    // reason. Empty while healthy.
    const char* fallbackReason() const override { return lastError_.c_str(); }
    int32_t outputChannelCount() const override {
        return running_ ? std::min<int32_t>(channels_.load(std::memory_order_relaxed), kMaxOutputChannels) : 0;
    }
    std::string outputChannelName(int32_t index) const override;
    std::unique_ptr<IAudioInputStream> createCoupledInputStream() override;
    int32_t outputLatencyFrames() const override { return bufferFrames(); }
    void setOutputRouting(const OutputRouting& r) override { stage_.setRouting(r); }
    void setXrunCallback(XrunCallback cb) override { xrun_ = std::move(cb); }
    int32_t pollDeviceEvent() override;
    double deviceChangedRate() const override { return driverChangedRate_.load(std::memory_order_relaxed); }

  private:
    static void onProcess(void* data);
    static void onStateChanged(
        void* data, enum pw_stream_state oldState, enum pw_stream_state state, const char* error);
    static void onParamChanged(void* data, uint32_t id, const struct spa_pod* param);

    static const pw_stream_events kStreamEvents;

    bool startImpl(RenderCallback render, const OutputStreamConfig& cfg,
        const std::chrono::steady_clock::time_point* probeDeadline);
    void renderInto();
    bool fail(const char* step);
    void queueStreamError(const char* error) noexcept;
    void collectStreamEvents();

    RenderCallback render_;
    OutputStage stage_;
    XrunCallback xrun_;
    int32_t configuredBufferFrames_ = 0;
    double requestedRate_ = 0.0;
    std::atomic<uint32_t> positions_[64] = {};
    std::atomic<int32_t> negotiatedFrames_{0};
    std::atomic<bool> failed_{false};
    std::atomic<bool> resetRequested_{false};
    std::atomic<double> driverChangedRate_{0.0};
    std::atomic<int64_t> lastTickNs_{0};
    static constexpr int64_t kWatchdogNs = 2000 * 1000 * 1000; // ASIO watchdog_{2000ms} parity

    // PipeWire's loop thread produces these events; Nota's control thread consumes
    // them in pollDeviceEvent() or stop(). The atomic slot transfers ownership of
    // errorBuffer_ without allocation or I/O in the PipeWire callback.
    enum : uint8_t { kErrorSlotFree, kErrorSlotFilling, kErrorSlotReady, kErrorSlotReading };
    static constexpr int kNoPendingState = -2;       // PW_STREAM_STATE_ERROR is -1
    std::atomic<int> pendingState_{kNoPendingState}; // newer states may coalesce
    std::atomic<uint8_t> errorSlotState_{kErrorSlotFree};
    std::array<char, 256> errorBuffer_{};

    std::string lastError_;
};

class PipewireInputStream final : public IAudioInputStream, private PipewireStreamBase {
  public:
    PipewireInputStream();
    ~PipewireInputStream() override;

    bool start(InputCallback cb, uint32_t device, double preferredRate) override;
    bool startForAvailability(InputCallback cb, double preferredRate, std::chrono::steady_clock::time_point deadline);
    void stop() override;
    bool isRunning() const override { return running_; }
    double sampleRate() const override { return static_cast<double>(negotiatedRate_.load(std::memory_order_relaxed)); }
    int32_t channelCount() const override {
        return running_ ? std::min<int32_t>(channels_.load(std::memory_order_relaxed), kMaxInputChannels) : 0;
    }
    std::string channelName(int32_t) const override { return {}; }

  private:
    static void onProcess(void* data);
    static void onParamChanged(void* data, uint32_t id, const struct spa_pod* param);

    static const pw_stream_events kStreamEvents;

    bool startImpl(InputCallback cb, uint32_t device, double preferredRate,
        const std::chrono::steady_clock::time_point* probeDeadline);
    void captureInto();
    bool fail(const char* step);

    InputCallback cb_;
    std::atomic<uint64_t> overruns_{0};
};

class PipewireDriver final : public IAudioDriver {
  public:
    std::string_view id() const noexcept override { return "pipewire"; }
    std::string_view displayName() const noexcept override { return "PipeWire"; }
    DriverCapabilities capabilities() const noexcept override {
        // One graph clock: capture and playback streams are driven by the same PipeWire
        // graph clock, so a coupled input shares the output's clock (ASIO full-duplex parity).
        return DriverCapabilities{true, true, true, false, false};
    }
    std::vector<AudioDeviceInfo> enumerateDevices(bool inputScope) const override;
    uint32_t resolveDeviceId(std::string_view uid, bool inputScope) const override;
    std::string effectiveDeviceUid(std::string_view uid, bool inputScope) const override;
    std::unique_ptr<IAudioOutputStream> createOutputStream() const override {
        return std::make_unique<PipewireOutputStream>();
    }
    std::unique_ptr<IAudioInputStream> createInputStream() const override {
        return std::make_unique<PipewireInputStream>();
    }

  private:
    struct DeviceCache {
        bool valid = false;
        std::chrono::steady_clock::time_point at{};
        std::vector<AudioDeviceInfo> infos;
    };

    mutable std::mutex cacheMutex_;
    mutable DeviceCache inCache_;
    mutable DeviceCache outCache_;
};

std::shared_ptr<const IAudioDriver> createPipewireDriver();
// Consumes an already-computed availability result; never runs another probe.
std::shared_ptr<const IAudioDriver> createPipewireDriver(bool alreadyAvailable);

} // namespace nota::io::audio::detail

#endif
