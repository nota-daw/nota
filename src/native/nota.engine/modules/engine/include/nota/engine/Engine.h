// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/engine/Export.h"
#include "nota/plugins/DefaultPluginHost.h"

#include <cstdint>
#include <memory>

namespace nota {

class Engine;

namespace engine::internal {
struct NOTA_ENGINE_CORE_API EngineDirect {
    static bool undo(Engine& engine);
    static int32_t splitClip(Engine& engine, int32_t trackId, int32_t clipIndex, double atBeat);
};
} // namespace engine::internal

class NOTA_ENGINE_CORE_API Engine {
  public:
    class Transport;
    class Mixer;
    class Track;
    class TrackCollection;
    class Clip;
    class Device;
    class DeviceChain;
    class Parameter;
    class Rack;
    class RackChain;
    class Macro;
    class Session;
    class Scene;
    class Slot;
    class Recorder;
    class AutomationLane;
    class Modulator;
    class CvLink;
    class Preview;
    class AudioIo;
    class MidiIo;
    class MidiRouting;
    class GamepadIo;
    class History;
    class Diagnostics;
    class Ara;

    struct Impl;

    explicit Engine(std::shared_ptr<dsp::IPluginHost> host);

    // Call-site template so MSVC never emits a defaultPluginHost() import inside nota_engine_core.dll.
    template <typename = void> Engine() : Engine(plugins::defaultPluginHost()) {}
    ~Engine();

    Engine(const Engine&) = delete;
    Engine& operator=(const Engine&) = delete;
    Engine(Engine&&) noexcept;
    Engine& operator=(Engine&&) noexcept;

    static const char* version() noexcept;

    void reset();
    [[nodiscard]] bool isValid() const noexcept { return impl_ != nullptr; }
    explicit operator bool() const noexcept { return isValid(); }

    Transport transport();
    const Transport transport() const;

    Mixer mixer();
    const Mixer mixer() const;

    TrackCollection tracks();
    const TrackCollection tracks() const;

    Session session();
    const Session session() const;

    Recorder recorder();
    const Recorder recorder() const;

    Preview preview();
    const Preview preview() const;

    AudioIo audio();
    const AudioIo audio() const;

    MidiIo midi();
    const MidiIo midi() const;

    MidiRouting midiRouting();
    const MidiRouting midiRouting() const;

    GamepadIo gamepad();
    const GamepadIo gamepad() const;

    History history();
    const History history() const;

    Diagnostics diagnostics();
    const Diagnostics diagnostics() const;

    Ara ara();
    const Ara ara() const;

  private:
    friend struct engine::internal::EngineDirect;
    std::shared_ptr<Impl> impl_;
};

} // namespace nota
