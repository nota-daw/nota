// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "ara/AraClipGeometry.h"

#include "core/TempoMap.h"
#include "model/Track.h"
#include "nota/dsp/AraContracts.h"
#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <bit>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::detail {
namespace {

// The same audio gives the same text in every session. Spread samples are enough to tell two
// recordings apart, and a streamed file is not read to the end for it.
std::string fingerprint(const SampleBuffer& s) {
    uint64_t h = 1469598103934665603ull;
    const auto add = [&h](uint64_t v) {
        for (int i = 0; i < 8; ++i) h = (h ^ ((v >> (8 * i)) & 0xffu)) * 1099511628211ull;
    };
    add(static_cast<uint64_t>(s.frames));
    add(static_cast<uint64_t>(s.channels));
    add(std::bit_cast<uint64_t>(s.sourceSampleRate));
    constexpr int64_t kSpots = 64, kRun = 64;
    int32_t hint = -1;
    for (int64_t spot = 0; spot < kSpots; ++spot) {
        const int64_t at = std::max<int64_t>(0, s.frames - kRun) * spot / (kSpots - 1);
        for (int64_t i = 0; i < kRun; ++i) {
            float l = 0.0f, r = 0.0f;
            s.readStereoFast(at + i, hint, true, l, r);
            add((static_cast<uint64_t>(std::bit_cast<uint32_t>(l)) << 32) | std::bit_cast<uint32_t>(r));
        }
    }
    char text[24];
    std::snprintf(text, sizeof text, "%016llx", static_cast<unsigned long long>(h));
    return text;
}

class ClipAudio final : public dsp::AraAudio {
  public:
    ClipAudio(
        std::shared_ptr<const SampleBuffer> sample, bool reversed, float semitones, double rate, std::string clipName)
        : sample_(std::move(sample)), reversed_(reversed), semitones_(semitones), rate_(rate),
          name_(std::move(clipName)), id_("nota-audio-" + fingerprint(*sample_)) {
        if (reversed_) id_ += "-r";
        if (semitones_ != 0.0f) id_ += "-t" + std::to_string(std::lround(semitones_ * 100.0f));
    }
    const std::string& id() const override { return id_; }
    const std::string& name() const override { return name_; }
    int32_t channels() const noexcept override { return std::min(sample_->channels, 2); }
    int64_t frames() const noexcept override { return sample_->frames; }
    double sampleRate() const noexcept override { return rate_; }
    bool read(int64_t start, int64_t count, float* const* out, int32_t channels) const noexcept override {
        int32_t hint = -1;
        for (int64_t i = 0; i < count; ++i) {
            const int64_t at = start + i;
            float l = 0.0f, r = 0.0f;
            sample_->readStereoFast(reversed_ ? sample_->frames - 1 - at : at, hint, true, l, r);
            if (channels > 0) out[0][i] = l;
            if (channels > 1) out[1][i] = r;
        }
        return true;
    }
    bool fits(const AudioClip& c) const {
        return sample_ == c.sample && reversed_ == c.reversed && semitones_ == c.pitchSemitones;
    }

  private:
    const std::shared_ptr<const SampleBuffer> sample_;
    const bool reversed_;
    const float semitones_;
    const double rate_;
    const std::string name_;
    std::string id_;
};

double frameAtWarpBeat(const std::vector<WarpMarker>& m, double beat) {
    size_t i = 1;
    while (i + 1 < m.size() && m[i].beat <= beat) ++i;
    const auto &a = m[i - 1], &b = m[i];
    return b.beat > a.beat ? a.srcFrame + (beat - a.beat) * (b.srcFrame - a.srcFrame) / (b.beat - a.beat) : a.srcFrame;
}

struct Parts {
    const AudioClip& clip;
    const std::shared_ptr<dsp::AraVersion>& version;
    std::vector<dsp::AraRegion>& out;
    double rate, total;

    // [from, to) in source frames, in the direction of the file.
    void add(double from, double to, double songStart, double songLength) {
        from = std::max(from, 0.0);
        to = std::min(to, total);
        if (to - from < 1.0 || songLength <= 0.0) return;
        const double start = clip.reversed ? total - to : from;
        out.push_back({version, clip.name.empty() ? version->audio->name() : clip.name, start / rate,
            (to - from) / rate, songStart, songLength});
    }
};

} // namespace

std::shared_ptr<const dsp::AraAudio> makeAraAudio(const AudioClip& clip) {
    if (!clip.sample || clip.sample->empty() || clip.sample->sourceSampleRate <= 0.0) return nullptr;
    return std::make_shared<ClipAudio>(clip.sample, clip.reversed, clip.pitchSemitones,
        clip.sample->sourceSampleRate * clip.pitchRatio(), clip.name.empty() ? "Clip" : clip.name);
}

bool araAudioFits(const dsp::AraAudio& audio, const AudioClip& clip) {
    const auto* own = dynamic_cast<const ClipAudio*>(&audio);
    return own != nullptr && own->fits(clip);
}

AraSpan araSourceSpan(const AudioClip& clip) {
    if (clip.warpEnabled && clip.warpMarkers.size() >= 2)
        return {frameAtWarpBeat(clip.warpMarkers, clip.warpPlayStart),
            frameAtWarpBeat(clip.warpMarkers, clip.warpPlayEndEff())};
    return {clip.sourceOffsetFrames, clip.sourceOffsetFrames + static_cast<double>(clip.effectiveLength())};
}

void appendAraRegions(const AudioClip& clip, const std::shared_ptr<dsp::AraVersion>& version, bool canStretch,
    const BeatClock& secondsAt, const std::vector<double>& tempoBeats, std::vector<dsp::AraRegion>& out) {
    Parts parts{clip, version, out, version->audio->sampleRate(), static_cast<double>(version->audio->frames())};
    const auto* kept = clip.retainedTiming.get();
    // Seconds from the clip's start to a beat inside it, in the time the clip itself keeps.
    const auto inClip = [&](double beat) {
        if (kept && kept->map) return kept->map->secondsAt(kept->originalStartBeat + beat) - kept->startSeconds;
        if (kept) return beat * 60.0 / kept->flatBpm;
        return secondsAt(clip.loopAnchor() + beat) - secondsAt(clip.loopAnchor());
    };
    const AraSpan whole = araSourceSpan(clip);
    const bool warped = clip.warpEnabled && clip.warpMarkers.size() >= 2;
    const double window = clip.warpPlayLen();

    // Plays the clip from `phase` (beats into its material, seconds at `from`) for `length` seconds.
    const auto play = [&](double phase, double phaseEnd, double from, double length) {
        const double into = inClip(phase);
        if (!warped || !canStretch) {
            // As fast as it was recorded: a warped clip a plug-in can't stretch starts in time and
            // runs at its own tempo.
            double begin = into * parts.rate;
            if (warped) {
                const double at = clip.reversed ? clip.warpPlayEndEff() - phase : clip.warpPlayStart + phase;
                const double frame = frameAtWarpBeat(clip.warpMarkers, at);
                begin = clip.reversed ? whole.end - frame : frame - whole.begin;
            }
            const double frames = std::min(length * parts.rate, whole.end - whole.begin - begin);
            if (clip.reversed) parts.add(whole.end - begin - frames, whole.end - begin, from, frames / parts.rate);
            else
                parts.add(whole.begin + begin, whole.begin + begin + frames, from, frames / parts.rate);
            return;
        }
        // One region for every stretch of constant speed: between markers and tempo changes.
        std::vector<double> cuts{phase, std::min(phaseEnd, window)};
        const auto cut = [&](double at) {
            if (at > cuts[0] + 1e-9 && at < cuts[1] - 1e-9) cuts.push_back(at);
        };
        const size_t markers = clip.warpMarkers.size();
        for (size_t i = 1; i + 1 < markers; ++i)
            cut(clip.reversed ? clip.warpPlayEndEff() - clip.warpMarkers[i].beat
                              : clip.warpMarkers[i].beat - clip.warpPlayStart);
        if (!kept)
            for (const double b : tempoBeats) cut(b - clip.loopAnchor());
        else if (kept->map)
            for (const auto& p : kept->map->points) cut(p.beat - kept->originalStartBeat);
        std::sort(cuts.begin(), cuts.end());
        for (size_t i = 0; i + 1 < cuts.size(); ++i) {
            const double a = cuts[i], b = cuts[i + 1];
            const double start = from + inClip(a) - into;
            const double at = clip.reversed ? clip.warpPlayEndEff() - b : clip.warpPlayStart + a;
            parts.add(frameAtWarpBeat(clip.warpMarkers, at), frameAtWarpBeat(clip.warpMarkers, at + b - a), start,
                inClip(b) - inClip(a));
        }
    };

    if (clip.loop) {
        constexpr int kMostRounds = 4096;
        const double duration = clip.loop->duration;
        double at = 0.0;
        for (int i = 0; i < kMostRounds && at < duration; ++i) {
            const auto round = clip.loop->region.occurrence(duration, at);
            if (!round) break;
            const double from = secondsAt(clip.startBeat + round->instanceBegin);
            const double length = secondsAt(clip.startBeat + round->instanceEnd) - from;
            play(round->sourceBegin, round->sourceBegin + round->instanceEnd - round->instanceBegin, from, length);
            at = round->instanceEnd;
        }
        return;
    }
    const double from = kept ? kept->startSeconds : secondsAt(clip.startBeat);
    if (warped) {
        const double to = kept ? kept->endSeconds : secondsAt(clip.startBeat + window);
        play(0.0, window, from, to - from);
    } else {
        parts.add(whole.begin, whole.end, from, (whole.end - whole.begin) / parts.rate);
    }
}

} // namespace nota::detail
