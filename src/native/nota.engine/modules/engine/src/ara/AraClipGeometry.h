// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

// What an ARA plug-in is told about a clip (specs/155): the recording as the clip reads it, and
// where each part of it plays. Message thread.

#include "nota/dsp/AraContracts.h"

#include <cstdint>
#include <functional>
#include <memory>
#include <vector>

namespace nota::media {
struct SampleBuffer;
}

namespace nota::detail {

struct AudioClip;

/// A recording in the direction and at the speed a clip reads it: ARA has neither of its own, so
/// a reversed or transposed clip is another recording to the plug-in.
std::shared_ptr<const dsp::AraAudio> makeAraAudio(const AudioClip& clip);
/// Same recording, direction and speed.
bool araAudioFits(const dsp::AraAudio& audio, const AudioClip& clip);

struct AraSpan {
    double begin = 0.0, end = 0.0; // source frames, in the recording's own direction
};
/// The part of the recording a clip can play.
AraSpan araSourceSpan(const AudioClip& clip);

/// False for a loop that repeats too often to give every repetition a region: it plays as recorded.
bool araCanPlay(const AudioClip& clip) noexcept;

using BeatClock = std::function<double(double)>; // project beat -> song seconds

/// Appends the regions `clip` plays. `tempoBeats` are the beats the tempo changes at, ascending.
void appendAraRegions(const AudioClip& clip, const std::shared_ptr<dsp::AraVersion>& version, bool canStretch,
    const BeatClock& secondsAt, const std::vector<double>& tempoBeats, std::vector<dsp::AraRegion>& out);

} // namespace nota::detail
