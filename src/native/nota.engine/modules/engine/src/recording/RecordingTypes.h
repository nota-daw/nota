// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Audio/MIDI recording, loop pass capture, fold state, and test MIDI port types.

#pragma once

#include "io/MidiSurface.h"
#include "model/EngineTypes.h"
#include "nota/dsp/rt/AutomationTypes.h"
#include "nota/dsp/rt/MidiControllerTypes.h"
#include "nota/io/midi/MidiParser.h"
#include "session/SessionPlayer.h"

#include <array>
#include <atomic>
#include <deque>
#include <mutex>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <limits>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::detail {

inline constexpr double kGrowingTakeBeats = 4096.0;
inline constexpr int32_t kMaxTakeBars = 64;
inline constexpr int32_t kMaxMeterBeats = 32;
inline constexpr int32_t kMaxMidiTakeLanes = 16;
inline constexpr int32_t kSkipInputUnavailable = 1;
inline constexpr int32_t kSkipTooMany = 2;
inline constexpr int32_t kSkipSwitchedOff = 3;
inline constexpr int32_t kSkipMixedSources = 4;

inline bool isCaptureMarker(const InputFrame& f) noexcept {
    return std::isnan(f.l) && std::isnan(f.r);
}

struct TakeGeometry;

struct TestMidiPort {
    std::string name;
    int32_t source = 0;
    nota::io::midi::MidiParser parser;
    MidiLoopback sent;
    std::atomic<bool> removed{false}; // unplugged (specs/115): no input, no output
    // Every message delivered to its output with its due time (specs/115). The MIDI out
    // thread and the message thread both deliver; the lock is never taken on the audio thread.
    struct Sent {
        uint64_t dueNs;
        std::vector<uint8_t> bytes;
    };
    std::mutex logMx;
    std::deque<Sent> log;
};

struct TakeNote {
    int32_t pitch;
    double absStart;
    int32_t pass;
};

struct CtlFold {
    std::vector<RecordedCtl> run;
    bool open = false;
    int32_t pass = 0;
    double startAbs = 0.0;
    double lastAbs = 0.0;
    bool hasCommitted = false;
    nota::dsp::AutomationPoint committed{};
    std::shared_ptr<const nota::dsp::ControllerCurve> before;
};

struct TakeCtl {
    int32_t ctl;
    double absBeat;
    int32_t pass;
};

struct MidiTakeLane {
    int32_t trackId = -1;
    int32_t clipIndex = -1;
    int32_t scene = -1;
    bool growing = false;
    double lenBeats = 0.0;
    bool ownLen = false;
    bool fresh = false;
    bool started = false;
    std::shared_ptr<SessionPlayer> player;
    std::vector<TakeNote> takeNotes;
    std::array<CtlFold, nota::dsp::kCtlCount> ctlFold{};
    std::vector<TakeCtl> takeCtls;
};

struct TakeAttempt {
    bool active = false;
    bool session = false;
    bool countedIn = false;
    struct BaseTrack {
        int32_t id;
        std::shared_ptr<Track> track;
        double flatBpm; // what its positions are laid out for (Graph::flatLayoutBpm)
    };
    std::vector<BaseTrack> baseTracks;
    size_t undoBase = 0;
    std::vector<UndoEntry> redoSaved;
    int32_t sessionTrackId = 0;
    int32_t sessionScene = -1;
    std::vector<std::pair<int32_t, int32_t>> sessionSlots;
};

struct LoopPass {
    std::vector<float> buf;
    int32_t channels = 2;
    size_t from = 0;
    size_t to = 0;
};

struct CaptureLane {
    static constexpr size_t kPeakLevels = 3;
    static constexpr size_t kPeakBlockFrames[kPeakLevels] = {256, 4096, 65536};
    int32_t trackId = 0;
    int32_t first = 0;
    int32_t width = 2;
    int32_t channels = 2;
    int32_t scene = -1;
    size_t offset = 0;
    double lenBeats = 0.0;
    bool ownLen = false;
    bool fresh = false;
    double startBeat = std::numeric_limits<double>::quiet_NaN();
    // The count a seek anchored, and the count the last call returned (#1441 review): a seek past
    // the loop end during a looped take re-anchors the playhead without playing, and the elapsed
    // clock would re-map the frames captured before it through the straight map — so the count
    // keeps the beats already counted and adds only what plays on since. NaN until a seek anchors
    // it; beginCaptureLayout clears it with the take.
    mutable double lenFloor = std::numeric_limits<double>::quiet_NaN();
    mutable double lenLast = std::numeric_limits<double>::quiet_NaN();
    std::vector<float> buf;
    std::vector<float> peaks[kPeakLevels];  // interleaved [min, max] pyramid per kPeakBlockFrames[lv] (mix)
    std::vector<float> peaksL[kPeakLevels]; // left channel pyramid (allocated when channels >= 2)
    std::vector<float> peaksR[kPeakLevels]; // right channel pyramid (allocated when channels >= 2)
    std::vector<float> scratch;
    std::vector<LoopPass> passes;
};

} // namespace nota::detail
