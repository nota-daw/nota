// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// RecordingOps — capture abort/stop/finish, lane materialisation, loop takes, peaks, and recording self-tests.

#include "clips/ClipOps.h"
#include <nota/math/Constants.h>
#include "core/EnginePrelude.h"
#include "core/EngineRuntime.h"
#include "tracks/TrackOps.h"
#include "model/EngineTypes.h"
#include "model/MidiClip.h"
#include "model/Track.h"
#include "nota/io/audio/AudioDriverRegistry.h"
#include "recording/CaptureRing.h"
#include "recording/RecordingOps.h"
#include "session/SessionOps.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <bit>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <limits>
#include <memory>
#include <mutex>
#include <string>
#include <utility>
#include <vector>

namespace nota::detail {

// whatever the input or mix thread already queued is drained and dropped with the rest.
void RecordingOps::abortAudioRecording() {
    if (!rt_.audioRecording_) return;
    rt_.audioRecording_ = false;
    rt_.internalRecordSource_.store(0, std::memory_order_relaxed);
    rt_.hwRecordTap_.store(false, std::memory_order_relaxed);
    releaseAudioInputIfIdle();
    drainInputQueue();
    rt_.captureLanes_.clear();
    updateCaptureLayout(); // the take's picks may no longer be needed
    captureWritePos_ = 0;
    captureLoop_ = false;
    captureWrapped_ = false;
    audioRecordTrackId_ = 0;
    rt_.retryStartBeat_ = std::numeric_limits<double>::quiet_NaN();
}

// Where the take's loop / linear capture stood when it stopped (shared by every lane).
struct TakeGeometry {
    bool loop = false, wrapped = false;
    size_t origin = 0, reached = 0, loopFrames = 0;
    double loopStartBeat = 0.0;
};

void RecordingOps::landCaptureSoFar() {
    TakeGeometry g;
    g.loop = captureLoop_;
    g.wrapped = captureWrapped_;
    g.origin = captureOrigin_;
    g.reached = captureWritePos_;
    g.loopFrames = captureLoopFrames_;
    g.loopStartBeat = captureLoopStartBeat_;
    if (g.loop) finishLoopPass(g.reached);
    rt_.beginUndoGroup();
    for (auto& l : rt_.captureLanes_) {
        CaptureLane landed;
        std::swap(landed, l);                  // the lane's frames and passes land; its set-up records on
        l.scratch = std::move(landed.scratch); // this drain's frames not yet written stay with it
        l.trackId = landed.trackId;
        l.first = landed.first;
        l.width = landed.width;
        l.channels = landed.channels;
        l.scene = landed.scene;
        l.lenBeats = landed.lenBeats;
        l.ownLen = landed.ownLen;
        l.fresh = landed.fresh;
        materialiseCaptureLane(landed, g);
    }
    rt_.endUndoGroup();
    captureLoop_ = false;
    captureWrapped_ = false;
    captureWritePos_ = 0;
    captureOrigin_ = 0;
    capturePassFrom_ = 0;
}

void RecordingOps::stopAudioRecording() {
    if (!rt_.audioRecording_) return;
    rt_.audioRecording_ = false;
    rt_.internalRecordSource_.store(0, std::memory_order_relaxed); // stop the mixGraph tap
    rt_.hwRecordTap_.store(false, std::memory_order_relaxed);      // stop the capture tap
    releaseAudioInputIfIdle();                                     // keep it open if monitoring
    drainInputQueue(); // pull whatever the input (or mix) thread pushed before it stopped

    TakeGeometry g;
    g.loop = captureLoop_;
    g.wrapped = captureWrapped_;
    g.origin = captureOrigin_;
    g.reached = captureWritePos_;
    g.loopFrames = captureLoopFrames_;
    g.loopStartBeat = captureLoopStartBeat_;
    if (g.loop) finishLoopPass(g.reached); // the open pass of every lane, up to where recording stopped

    std::vector<CaptureLane> lanes = std::move(rt_.captureLanes_);
    rt_.captureLanes_.clear();
    audioRecordTrackId_ = 0;
    captureWritePos_ = 0;
    captureLoop_ = false;
    updateCaptureLayout(); // the take's picks may no longer be needed

    // Every lane lands in one undo step (specs/086).
    rt_.beginUndoGroup();
    for (auto& l : lanes) materialiseCaptureLane(l, g);
    rt_.endUndoGroup();
    captureTempoMap_.reset();
    rt_.retryStartBeat_ = std::numeric_limits<double>::quiet_NaN();
    retryKeepFrom_ = -1;
}

// A track disarmed mid-take: drain, then land its lane alone (as a stop would) and drop it.
void RecordingOps::finishCaptureLane(int32_t trackId) {
    drainInputQueue();
    for (size_t k = 0; k < rt_.captureLanes_.size(); ++k) {
        if (rt_.captureLanes_[k].trackId != trackId) continue;
        CaptureLane lane = std::move(rt_.captureLanes_[k]);
        rt_.captureLanes_.erase(rt_.captureLanes_.begin() + static_cast<std::ptrdiff_t>(k));
        if (k == 0 && !rt_.captureLanes_.empty()) { // the take goes on carried by the next lane
            audioRecordTrackId_ = rt_.captureLanes_[0].trackId;
            if (rt_.recordSessionAudio_) {
                rt_.recordSessionTrackId_ = rt_.captureLanes_[0].trackId;
                rt_.recordSessionScene_ = rt_.captureLanes_[0].scene;
                rt_.takeAttempt_.sessionTrackId = rt_.recordSessionTrackId_;
                rt_.takeAttempt_.sessionScene = rt_.recordSessionScene_;
            }
        }
        const bool session = rt_.recordSessionAudio_;
        TakeGeometry g;
        g.loop = captureLoop_;
        g.wrapped = captureWrapped_;
        g.origin = captureOrigin_;
        g.reached = captureWritePos_;
        g.loopFrames = captureLoopFrames_;
        g.loopStartBeat = captureLoopStartBeat_;
        if (g.loop && captureWritePos_ > capturePassFrom_) { // its open pass, as finishLoopPass would
            const size_t ch = static_cast<size_t>(lane.channels);
            LoopPass p;
            p.channels = lane.channels;
            p.buf.assign(captureLoopFrames_ * ch, 0.0f);
            std::copy(lane.buf.begin() + static_cast<std::ptrdiff_t>(capturePassFrom_ * ch),
                lane.buf.begin() + static_cast<std::ptrdiff_t>(captureWritePos_ * ch),
                p.buf.begin() + static_cast<std::ptrdiff_t>(capturePassFrom_ * ch));
            p.from = capturePassFrom_;
            p.to = captureWritePos_;
            lane.passes.push_back(std::move(p));
        }
        materialiseCaptureLane(lane, g);
        rt_.recordSessionAudio_ = session; // the other lanes still record into their slots
        break;
    }
    updateCaptureLayout();
}

// A Session slot launched on another armed audio track while a Session audio take runs: it
// joins the take as a lane of its own from now (the take's clock and correction), so several
// slots record together and each stops on its own (specs/086).
bool RecordingOps::addSessionAudioLane(int32_t trackId, int32_t scene) {
    if (!rt_.audioRecording_ || !rt_.recordSessionAudio_ ||
        rt_.internalRecordSource_.load(std::memory_order_relaxed) != 0)
        return false;
    if (captureLaneOf(trackId)) return false;
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Audio || t->recordInputSource() != 0) return false;
    const int32_t inputs = inputChannelCount();
    if (inputs > 0 && t->inputFirst() + t->inputWidth() > inputs) return false;
    for (int32_t c = t->inputFirst(); c < t->inputFirst() + t->inputWidth() && c < kMaxInputChannels; ++c)
        if (inputDisabled_[static_cast<size_t>(c)]) return false;
    drainInputQueue(); // the cursor up to now: the lane starts here
    CaptureLane lane;
    lane.trackId = trackId;
    lane.first = t->inputFirst();
    lane.width = t->inputWidth();
    lane.channels = lane.width;
    lane.scene = scene;
    lane.offset = captureWritePos_;
    { // its own slot's length (#503), counted from now: it records from here
        const SessionSlot* sl = scene < static_cast<int32_t>(t->sessionSlots.size())
                                    ? &t->sessionSlots[static_cast<size_t>(scene)]
                                    : nullptr;
        lane.lenBeats = rt_.session().resolveTakeBeats(sl && !sl->hasClip ? sl : nullptr);
        lane.ownLen = rt_.session().ownTakeLength(sl);
        lane.fresh = !sl || !sl->hasClip; // its landing fires the slot's rule (#481)
        lane.startBeat = rt_.transport_.uiPositionBeats();
    }
    rt_.captureLanes_.push_back(std::move(lane));
    noteTakeTrack(trackId);
    if (rt_.takeAttempt_.active) rt_.takeAttempt_.sessionSlots.emplace_back(trackId, scene); // a retry relaunches it
    updateCaptureLayout(); // its input joins the capture
    return true;
}

// One lane of a stopped take into its track: loop passes as take lanes (specs/067), a Session
// slot (M5-4), or a clip where recording began (latency-corrected), carving what it lands on.
void RecordingOps::materialiseCaptureLane(CaptureLane& lane, const TakeGeometry& g) {
    const int32_t trackId = lane.trackId;
    const size_t ch = static_cast<size_t>(lane.channels);
    auto old = trackId > 0 ? rt_.findTrackAuthoring(trackId) : nullptr;
    if (!old || lane.buf.empty()) return;

    // Two or more passes keep every pass as a take (specs/067). A session take never loops here.
    if (g.loop && lane.passes.size() >= 2 && lane.scene < 0) {
        const double sr = audioRecordSampleRate_ > 0 ? audioRecordSampleRate_ : rt_.transport_.sampleRate();
        auto nt = rt_.cloneTrack(*old);
        materialiseLoopTakes(*nt, lane.passes, g.loopFrames, g.loopStartBeat, sr);
        rt_.republishWithTrack(trackId, nt);
        return;
    }

    // A Session audio retry (specs/078) captured from the retry on; the take starts on the launch
    // quantum after it, so what came before that boundary goes.
    // The boundary frame was noted as the capture crossed it (drainInputQueue); stopped before
    // that, nothing of the retried take is kept.
    // A slot lane (lane.scene), not recordSessionAudio_: the first slot landed clears that flag,
    // and every slot of a multi-slot retry needs the same trim.
    if (lane.scene >= 0 && !std::isnan(rt_.retryStartBeat_)) {
        const size_t have = lane.buf.size() / ch;
        const size_t keep = retryKeepFrom_ < 0 ? have + lane.offset : static_cast<size_t>(retryKeepFrom_);
        const size_t drop = std::min(have, keep > lane.offset ? keep - lane.offset : 0); // in the lane's frames
        lane.buf.erase(lane.buf.begin(), lane.buf.begin() + static_cast<std::ptrdiff_t>(drop * ch));
    }
    if (lane.buf.empty()) { // stopped before the retried take's boundary: nothing to keep
        rt_.recordSessionAudio_ = false;
        return;
    }

    auto sample = std::make_shared<SampleBuffer>();
    sample->channels = lane.channels;
    sample->frames = static_cast<int64_t>(lane.buf.size() / ch);
    sample->sourceSampleRate = audioRecordSampleRate_ > 0 ? audioRecordSampleRate_ : rt_.transport_.sampleRate();
    lane.buf.shrink_to_fit();
    sample->samples = std::move(lane.buf);

    auto nt = rt_.cloneTrack(*old);

    // Session-slot take (M5-4): store into the slot with a loop length derived
    // from the captured duration at the current tempo.
    if (lane.scene >= 0) {
        const int32_t scene = lane.scene;
        rt_.recordSessionAudio_ = false;
        rt_.session().keepPassSlot(trackId, scene); // a take over a clip the pass played (#1024)
        auto& slots = nt->sessionSlots.write();
        if (static_cast<int32_t>(slots.size()) < rt_.authoring_->sceneCount)
            slots.resize(static_cast<size_t>(rt_.authoring_->sceneCount));
        if (scene < static_cast<int32_t>(slots.size())) {
            SessionSlot& s = slots[static_cast<size_t>(scene)];
            s.hasClip = true;
            s.contentId = nextSlotContentId();
            s.audio = AudioClip{};
            s.audio.sample = sample;
            const double sr = rt_.transport_.sampleRate();
            const double spb = rt_.transport_.samplesPerBeat();
            const double deviceFrames =
                static_cast<double>(sample->frames) * (sr > 0 ? sr / sample->sourceSampleRate : 1.0);
            s.lengthBeats = spb > 0 ? deviceFrames / spb : 4.0;
            if (s.lengthBeats <= 0.0) s.lengthBeats = 4.0;
            // Fixed-length capture keeps its length; an open-ended take is cut to whole quanta.
            // A take of the slot's own length stopped by hand before it is cut the same way (#503).
            if (lane.lenBeats <= 0.0) s.lengthBeats = rt_.session().roundedTakeBeats(s.lengthBeats);
            else if (lane.ownLen && !rt_.takeLengthReached_)
                s.lengthBeats = std::min(lane.lenBeats, rt_.session().roundedTakeBeats(s.lengthBeats));
            else
                s.lengthBeats = lane.lenBeats;
        }
        rt_.republishWithTrack(trackId, nt);
        if (lane.fresh) rt_.session().noteTakeLanded(trackId, scene); // a playable clip now: its rule may fire (#481)
        return;
    }

    // Place the take and carve whatever it lands on (overwrite/comp). Loop punch: a
    // completed pass fills the loop region [loopStart, loopEnd]; a partial pass is the
    // recorded sub-range. Linear: sits where recording began, spanning the captured length.
    // setBpm stores the new tempo before the transport applies it. Playback will measure
    // this clip in that tempo, so the beat range it occupies — and the carve — must too.
    const double spb = rt_.authoringSamplesPerBeat();
    const double devSR = rt_.transport_.sampleRate();
    const double sampleSR = sample->sourceSampleRate > 0 ? sample->sourceSampleRate : devSR;
    const double beatsPerFrame = (spb > 0.0 && sampleSR > 0.0) ? devSR / sampleSR / spb : 0.0;
    auto beatAtFrame = [&](double origin, double frame) {
        return captureTempoMap_ ? captureTempoMap_->beatAt(captureTempoMap_->secondsAt(origin) + frame / sampleSR)
                                : origin + frame * beatsPerFrame;
    };

    AudioClip clip;
    clip.sample = sample;
    double ns = 0.0, ne = 0.0;
    if (g.loop && g.loopFrames > 0) {
        if (g.wrapped) { // at least one full pass → the whole loop
            clip.startBeat = g.loopStartBeat;
            ns = g.loopStartBeat;
            ne = beatAtFrame(g.loopStartBeat, static_cast<double>(g.loopFrames));
        } else if (g.reached > g.origin) { // partial pass → just what was recorded
            clip.sourceOffsetFrames = static_cast<double>(g.origin);
            clip.lengthFrames = static_cast<int64_t>(g.reached - g.origin);
            clip.startBeat = beatAtFrame(g.loopStartBeat, static_cast<double>(g.origin));
            ns = clip.startBeat;
            ne = beatAtFrame(g.loopStartBeat, static_cast<double>(g.reached));
        } else {
            return; // loop armed but nothing captured
        }
    } else {
        // Linear take: move it earlier by the device latency so it lines up with what was
        // playing when it was performed. (Loop and session takes keep their grid as before.)
        double trimDevice = 0.0;
        clip.startBeat =
            latencyCompensatedStart(rt_.audioRecordStartBeat_, audioRecordLatencyFrames_, spb, &trimDevice);
        if (captureTempoMap_) {
            const double seconds =
                captureTempoMap_->secondsAt(rt_.audioRecordStartBeat_) - audioRecordLatencyFrames_ / devSR;
            clip.startBeat = captureTempoMap_->beatAt(std::max(0.0, seconds));
            trimDevice = std::max(0.0, -seconds * devSR);
        }
        double kept = static_cast<double>(sample->frames);
        if (trimDevice > 0.0 && devSR > 0.0) {
            const double trim = std::min(kept, trimDevice * sampleSR / devSR);
            clip.sourceOffsetFrames = trim;
            kept -= trim;
            clip.lengthFrames = static_cast<int64_t>(kept);
        }
        ns = clip.startBeat;
        ne = beatAtFrame(clip.startBeat, kept);
    }
    if (ne <= ns) return;
    auto& clipsW = nt->clips.write();
    rt_.clips().overwriteAudioClipsInRange(clipsW, ns, ne, spb);
    clipsW.push_back(clip);
    rt_.republishWithTrack(trackId, nt);
}

// Every pass becomes a take (one new group, numbers continuing on the track), and the comp is
// what the in-place loop buffer would have held: each frame from the newest pass that recorded
// it. The loop region is carved as a wrapped loop take always was.
void RecordingOps::materialiseLoopTakes(
    Track& nt, std::vector<LoopPass>& passes, size_t loopFrames, double loopStartBeat, double sampleRate) {
    const double bpf = rt_.beatsPerSourceFrame(sampleRate);
    auto beatAtFrame = [&](double frame) {
        return captureTempoMap_
                   ? captureTempoMap_->beatAt(captureTempoMap_->secondsAt(loopStartBeat) + frame / sampleRate)
                   : loopStartBeat + frame * bpf;
    };
    const int32_t group = ++rt_.nextTakeGroup_;
    int32_t number = 0;
    for (const auto& k : nt.takes) number = std::max(number, k.number);

    std::vector<AudioTake> takes;
    takes.reserve(passes.size());
    for (auto& p : passes) {
        auto sb = std::make_shared<SampleBuffer>();
        sb->channels = p.channels;
        sb->frames = static_cast<int64_t>(loopFrames);
        sb->sourceSampleRate = sampleRate;
        sb->samples = std::move(p.buf);
        AudioTake k;
        k.sample = std::move(sb);
        k.id = ++rt_.nextTakeId_;
        k.number = ++number;
        k.group = group;
        k.originBeat = loopStartBeat;
        k.sourceOffsetFrames = static_cast<double>(p.from);
        k.lengthFrames = static_cast<int64_t>(p.to - p.from);
        k.beatsPerFrame = bpf;
        k.tempoMap = captureTempoMap_;
        takes.push_back(std::move(k));
    }

    auto& clipsW = nt.clips.write();
    rt_.clips().overwriteAudioClipsInRange(
        clipsW, loopStartBeat, beatAtFrame(static_cast<double>(loopFrames)), rt_.authoringSamplesPerBeat());
    std::vector<std::pair<size_t, size_t>> open{{0, loopFrames}}; // loop frames no newer pass covers yet
    for (size_t i = passes.size(); i-- > 0 && !open.empty();) {
        const size_t from = passes[i].from, to = passes[i].to;
        std::vector<std::pair<size_t, size_t>> rest;
        for (auto [a, b] : open) {
            const size_t s = std::max(a, from), e = std::min(b, to);
            if (s >= e) {
                rest.emplace_back(a, b);
                continue;
            }
            AudioClip clip;
            clip.sample = takes[i].sample;
            clip.startBeat = beatAtFrame(static_cast<double>(s));
            clip.sourceOffsetFrames = static_cast<double>(s);
            clip.lengthFrames = static_cast<int64_t>(e - s);
            clip.takeId = takes[i].id;
            clipsW.push_back(std::move(clip));
            if (a < s) rest.emplace_back(a, s);
            if (e < b) rest.emplace_back(e, b);
        }
        open = std::move(rest);
    }
    auto& takesW = nt.takes.write();
    for (auto& k : takes) takesW.push_back(std::move(k));
}

double RecordingOps::latencyCompensatedStart(
    double startBeat, int32_t latencyFrames, double samplesPerBeat, double* trimFrames) {
    if (trimFrames) *trimFrames = 0.0;
    if (latencyFrames <= 0 || samplesPerBeat <= 0.0) return startBeat;
    const double shift = latencyFrames / samplesPerBeat;
    if (startBeat >= shift) return startBeat - shift;
    if (trimFrames) *trimFrames = (shift - std::max(0.0, startBeat)) * samplesPerBeat;
    return 0.0;
}

namespace {

float laneMonoAt(const CaptureLane& l, size_t frame) {
    const size_t ch = static_cast<size_t>(l.channels);
    const float* fr = l.buf.data() + frame * ch;
    return ch == 2 ? 0.5f * (fr[0] + fr[1]) : fr[0];
}

float laneSampleAt(const CaptureLane& l, size_t frame, engine::ClipPeakChannel ch) noexcept {
    const size_t nch = static_cast<size_t>(l.channels);
    const float* fr = l.buf.data() + frame * nch;
    if (nch < 2) return fr[0];
    switch (ch) {
    case engine::ClipPeakChannel::Left: return fr[0];
    case engine::ClipPeakChannel::Right: return fr[1];
    default: return 0.5f * (fr[0] + fr[1]);
    }
}

void sampleLanePeak(const CaptureLane& l, int64_t begin, int64_t end, float& outMin, float& outMax,
    engine::ClipPeakChannel ch = engine::ClipPeakChannel::Mix) {
    if (l.channels < 2) ch = engine::ClipPeakChannel::Mix;
    const auto* pyramid = l.peaks;
    if (ch == engine::ClipPeakChannel::Left) pyramid = l.peaksL;
    else if (ch == engine::ClipPeakChannel::Right)
        pyramid = l.peaksR;
    bool have = false;
    float mn = 0.0f, mx = 0.0f;
    auto acc = [&](float lo, float hi) {
        if (!have) {
            mn = lo;
            mx = hi;
            have = true;
        } else {
            mn = std::min(mn, lo);
            mx = std::max(mx, hi);
        }
    };
    const int64_t blk0 = static_cast<int64_t>(CaptureLane::kPeakBlockFrames[0]);
    int64_t pos = begin;
    while (pos < end) {
        bool took = false;
        for (int lv = static_cast<int>(CaptureLane::kPeakLevels) - 1; lv >= 0; --lv) {
            const int64_t blk = static_cast<int64_t>(CaptureLane::kPeakBlockFrames[static_cast<size_t>(lv)]);
            const auto& arr = pyramid[static_cast<size_t>(lv)];
            if (pos % blk == 0 && pos + blk <= end) {
                const size_t idx = static_cast<size_t>(pos / blk) * 2;
                if (idx + 1 < arr.size()) {
                    acc(arr[idx], arr[idx + 1]);
                    pos += blk;
                    took = true;
                    break;
                }
            }
        }
        if (took) continue;
        // Unaligned head/tail or missing cache: scan raw samples until the next L0 boundary or end.
        const int64_t next =
            (pos % blk0 != 0 && pyramid[0].size() >= 2) ? std::min(end, ((pos / blk0) + 1) * blk0) : end;
        for (; pos < next; ++pos) {
            const float m = laneSampleAt(l, static_cast<size_t>(pos), ch);
            acc(m, m);
        }
    }
    outMin = mn;
    outMax = mx;
}

void rollupPyramid(std::vector<float> (&pyr)[CaptureLane::kPeakLevels], size_t b0, size_t b1) {
    for (size_t lv = 1; lv < CaptureLane::kPeakLevels; ++lv) {
        const size_t fanout = CaptureLane::kPeakBlockFrames[lv] / CaptureLane::kPeakBlockFrames[lv - 1];
        const auto& prev = pyr[lv - 1];
        const size_t prevBlocks = prev.size() / 2;
        const size_t curBlocks = (prevBlocks + fanout - 1) / fanout;
        auto& cur = pyr[lv];
        if (cur.size() < curBlocks * 2) cur.resize(curBlocks * 2, 0.0f);
        b0 /= fanout;
        b1 /= fanout;
        for (size_t b = b0; b <= b1; ++b) {
            const size_t cb = b * fanout;
            const size_t ce = std::min(prevBlocks, cb + fanout);
            float mn = prev[cb * 2];
            float mx = prev[cb * 2 + 1];
            for (size_t c = cb + 1; c < ce; ++c) {
                mn = std::min(mn, prev[c * 2]);
                mx = std::max(mx, prev[c * 2 + 1]);
            }
            cur[b * 2] = mn;
            cur[b * 2 + 1] = mx;
        }
    }
}

} // namespace

void RecordingOps::updateLanePeaks(CaptureLane& l, size_t startFrame, size_t frameCount) {
    const size_t ch = static_cast<size_t>(l.channels);
    const size_t total = ch > 0 ? l.buf.size() / ch : 0;
    if (total == 0 || frameCount == 0 || startFrame >= total) return;
    const bool stereo = ch >= 2;
    const size_t endFrame = std::min(total, startFrame + frameCount);
    const size_t blk0 = CaptureLane::kPeakBlockFrames[0];
    const size_t blocks0 = (total + blk0 - 1) / blk0;
    if (l.peaks[0].size() < blocks0 * 2) l.peaks[0].resize(blocks0 * 2, 0.0f);
    if (stereo) {
        if (l.peaksL[0].size() < blocks0 * 2) l.peaksL[0].resize(blocks0 * 2, 0.0f);
        if (l.peaksR[0].size() < blocks0 * 2) l.peaksR[0].resize(blocks0 * 2, 0.0f);
    }
    const size_t b0 = startFrame / blk0;
    const size_t b1 = (endFrame - 1) / blk0;
    for (size_t b = b0; b <= b1; ++b) {
        const size_t fb = b * blk0;
        const size_t fe = std::min(total, fb + blk0);
        if (!stereo) {
            float mn = laneMonoAt(l, fb);
            float mx = mn;
            for (size_t f = fb + 1; f < fe; ++f) {
                const float m = laneMonoAt(l, f);
                mn = std::min(mn, m);
                mx = std::max(mx, m);
            }
            l.peaks[0][b * 2] = mn;
            l.peaks[0][b * 2 + 1] = mx;
        } else {
            const float* p0 = l.buf.data() + fb * ch;
            float mnL = p0[0], mxL = p0[0];
            float mnR = p0[1], mxR = p0[1];
            float mn = 0.5f * (p0[0] + p0[1]), mx = mn;
            for (size_t f = fb + 1; f < fe; ++f) {
                const float* p = l.buf.data() + f * ch;
                const float sl = p[0], sr = p[1];
                const float m = 0.5f * (sl + sr);
                mn = std::min(mn, m);
                mx = std::max(mx, m);
                mnL = std::min(mnL, sl);
                mxL = std::max(mxL, sl);
                mnR = std::min(mnR, sr);
                mxR = std::max(mxR, sr);
            }
            l.peaks[0][b * 2] = mn;
            l.peaks[0][b * 2 + 1] = mx;
            l.peaksL[0][b * 2] = mnL;
            l.peaksL[0][b * 2 + 1] = mxL;
            l.peaksR[0][b * 2] = mnR;
            l.peaksR[0][b * 2 + 1] = mxR;
        }
    }
    rollupPyramid(l.peaks, b0, b1);
    if (stereo) {
        rollupPyramid(l.peaksL, b0, b1);
        rollupPyramid(l.peaksR, b0, b1);
    }
}

int32_t RecordingOps::audioRecordChannels(int32_t trackId) const {
    if (!rt_.audioRecording_) return 0;
    const CaptureLane* l =
        trackId > 0 ? captureLaneOf(trackId) : (rt_.captureLanes_.empty() ? nullptr : &rt_.captureLanes_[0]);
    return l ? l->channels : 0;
}

int32_t RecordingOps::audioRecordPeaks(float* outMinMax, int32_t maxPoints, int32_t trackId) const {
    if (!outMinMax || maxPoints <= 0 || !rt_.audioRecording_) return 0;
    const CaptureLane* l =
        trackId > 0 ? captureLaneOf(trackId) : (rt_.captureLanes_.empty() ? nullptr : &rt_.captureLanes_[0]);
    if (!l) return 0;
    const size_t ch = static_cast<size_t>(l->channels);
    const int64_t total = static_cast<int64_t>(l->buf.size() / ch); // frames
    if (total <= 0) return 0;
    const int32_t buckets = static_cast<int32_t>(std::min<int64_t>(maxPoints, total));
    for (int32_t b = 0; b < buckets; ++b) {
        const int64_t begin = (static_cast<int64_t>(b) * total) / buckets;
        const int64_t end = std::max(begin + 1, (static_cast<int64_t>(b + 1) * total) / buckets);
        float mn = 0.0f, mx = 0.0f;
        sampleLanePeak(*l, begin, end, mn, mx);
        outMinMax[b * 2] = mn;
        outMinMax[b * 2 + 1] = mx;
    }
    return buckets;
}

int32_t RecordingOps::audioRecordPeaksRange(float* outMinMax, int32_t maxPoints, double fromBeat, double toBeat,
    int32_t trackId, engine::ClipPeakChannel channel) const {
    if (!outMinMax || maxPoints <= 0 || !rt_.audioRecording_ || !(toBeat > fromBeat)) return 0;
    const CaptureLane* l =
        trackId > 0 ? captureLaneOf(trackId) : (rt_.captureLanes_.empty() ? nullptr : &rt_.captureLanes_[0]);
    if (!l) return 0;
    const size_t ch = static_cast<size_t>(l->channels);
    const int64_t total = static_cast<int64_t>(l->buf.size() / ch); // frames
    if (total <= 0) return 0;
    const double spb = rt_.transport_.samplesPerBeat();
    const double devSR = rt_.transport_.sampleRate();
    const double sampleSR = audioRecordSampleRate_ > 0 ? audioRecordSampleRate_ : devSR;
    if (spb <= 0.0 || devSR <= 0.0 || sampleSR <= 0.0) return 0;
    const bool mapped = captureTempoMap_ && l->scene < 0;
    const double origin = captureLoop_ ? captureLoopStartBeat_ : rt_.audioRecordStartBeat_;
    const double originSec = mapped ? captureTempoMap_->secondsAt(origin) : 0.0;
    const double sec0 = mapped ? captureTempoMap_->secondsAt(origin + fromBeat) : 0.0;
    const double sec1 = mapped ? captureTempoMap_->secondsAt(origin + toBeat) : 0.0;
    auto frameAt = [&](int32_t i) -> double {
        const double t = static_cast<double>(i) / static_cast<double>(maxPoints);
        if (mapped) return (sec0 + t * (sec1 - sec0) - originSec) * sampleSR;
        return (fromBeat + t * (toBeat - fromBeat)) * spb * sampleSR / devSR;
    };
    for (int32_t b = 0; b < maxPoints; ++b) {
        const int64_t raw0 = static_cast<int64_t>(std::floor(frameAt(b)));
        const int64_t raw1 = static_cast<int64_t>(std::ceil(frameAt(b + 1)));
        const int64_t begin = std::max<int64_t>(0, raw0);
        const int64_t end = std::min<int64_t>(total, raw1);
        if (begin >= end) {
            // No captured frames in this bucket yet: sentinel min > max.
            outMinMax[b * 2] = 1.0f;
            outMinMax[b * 2 + 1] = -1.0f;
            continue;
        }
        float mn = 0.0f, mx = 0.0f;
        sampleLanePeak(*l, begin, end, mn, mx, channel);
        outMinMax[b * 2] = mn;
        outMinMax[b * 2 + 1] = mx;
    }
    return maxPoints;
}

int32_t RecordingOps::audioRecordingTracks(int32_t* out, int32_t cap) const {
    if (!rt_.audioRecording_) return 0;
    const int32_t n = static_cast<int32_t>(rt_.captureLanes_.size());
    for (int32_t i = 0; out && i < n && i < cap; ++i) out[i] = rt_.captureLanes_[static_cast<size_t>(i)].trackId;
    return n;
}

int32_t RecordingOps::recordSkipped(int32_t* trackIds, int32_t* reasons, int32_t cap) const {
    const int32_t n = static_cast<int32_t>(recordSkipped_.size());
    for (int32_t i = 0; i < n && i < cap; ++i) {
        if (trackIds) trackIds[i] = recordSkipped_[static_cast<size_t>(i)].first;
        if (reasons) reasons[i] = recordSkipped_[static_cast<size_t>(i)].second;
    }
    return n;
}

void RecordingOps::pushInputFramesForTest(const float* interleavedStereo, int32_t frames) {
    pushInputFramesForTestN(interleavedStereo, frames, 2);
}

void RecordingOps::feedInputForTest(const float* interleaved, int32_t frames, int32_t channels) {
    constexpr int32_t kChunk = 1024; // well inside the ring, drained like poll() would
    for (int32_t at = 0; at < frames; at += kChunk) {
        pushInputFramesForTestN(interleaved + static_cast<size_t>(at) * static_cast<size_t>(channels),
            std::min(kChunk, frames - at), channels);
        if (rt_.audioRecording_) drainInputQueue();
    }
}

void RecordingOps::pushInputFramesForTestN(const float* interleaved, int32_t frames, int32_t channels) {
    if (testLayoutChannels_ < channels) {
        testLayoutChannels_ = std::min(channels, kMaxInputChannels);
        updateCaptureLayout();
    }
    // As the input thread does: the first push after a retry marks the new capture epoch.
    rt_.markCaptureEpoch(hwCaptureEpoch_, rt_.captureEpoch_.load(std::memory_order_acquire), /*hardware=*/true);
    if (!rt_.recordRing_.pushGather(
            layoutMsg_.generation, interleaved, channels, frames, layoutMsg_.channel.data(), layoutMsg_.count))
        rt_.inputDroppedFrames_.fetch_add(frames, std::memory_order_relaxed);
}

// Tests: one lane on `trackId` with this pick, the cursor at the start (no device).
void RecordingOps::beginTestLane(int32_t trackId, int32_t first, int32_t width) {
    captureTempoMap_ = rt_.authoring_ ? rt_.authoring_->tempoMap : nullptr;
    rt_.captureLanes_.clear();
    CaptureLane lane;
    lane.trackId = trackId;
    lane.first = first;
    lane.width = width;
    lane.channels = width;
    rt_.captureLanes_.push_back(std::move(lane));
    captureWritePos_ = 0;
    captureLoop_ = false;
    audioRecordTrackId_ = trackId;
}

bool RecordingOps::audioRecordSelfTest() {
    const int32_t tid = rt_.tracks().addAudioTrack();
    beginTestLane(tid, 0, 2);
    rt_.audioRecordStartBeat_ = 0.0;
    audioRecordSampleRate_ = 44100.0;
    audioRecordLatencyFrames_ = 0;
    rt_.audioRecording_ = true; // simulate a take without opening a device

    constexpr int32_t kFrames = 4410; // 0.1 s
    std::vector<float> sig(static_cast<size_t>(kFrames) * 2);
    for (int32_t i = 0; i < kFrames; ++i) {
        const float v =
            0.5f * static_cast<float>(std::sin(2.0 * nota::math::rounded::piTo14Places * 440.0 * i / 44100.0));
        sig[static_cast<size_t>(i) * 2] = v;
        sig[static_cast<size_t>(i) * 2 + 1] = v;
    }
    pushInputFramesForTest(sig.data(), kFrames);
    drainInputQueue();    // ring -> buffer (mimics poll during recording)
    stopAudioRecording(); // materialise the clip

    auto t = rt_.findTrackAuthoring(tid);
    if (!t || t->clips.empty() || !t->clips.back().sample) return false;
    const SampleBuffer& sb = *t->clips.back().sample;
    double sum = 0.0;
    for (float s : sb.samples) sum += static_cast<double>(s) * s;
    const double rms = sb.samples.empty() ? 0.0 : std::sqrt(sum / static_cast<double>(sb.samples.size()));
    if (sb.frames < kFrames - 4 || rms <= 0.01) return false;
    // Live preview peaks (#1327): fixed beat-range buckets stay identical as the take grows,
    // single-sample transients and remainder frames are never skipped, and loop overwrites
    // recompute their peak blocks in both directions (up and down).
    {
        auto liveStorage = std::make_unique<EngineRuntime>();
        EngineRuntime& live = *liveStorage;
        live.transport_.setSampleRate(48000);
        live.transport_.setBpm(120); // 24000 frames per beat
        const int32_t track = live.tracks().addAudioTrack();
        live.recorder().beginTestLane(track, 0, 2);
        live.audioRecordStartBeat_ = 2.0;
        live.recorder().audioRecordSampleRate_ = 48000;
        live.recorder().audioRecordLatencyFrames_ = 0;
        live.audioRecording_ = true;

        std::vector<float> first(24000 * 2, 0.0f);
        for (int32_t i = 0; i < 24000; ++i) {
            const float v =
                0.25f * static_cast<float>(std::sin(2.0 * nota::math::rounded::piTo14Places * 440.0 * i / 48000.0));
            first[static_cast<size_t>(i) * 2] = v;
            first[static_cast<size_t>(i) * 2 + 1] = v;
        }
        // Single-sample spike at an awkward offset (tests no step-decimation loss) and
        // a spike in the very last frame (tests no dropped remainder).
        first[1031 * 2] = 0.9f;
        first[1031 * 2 + 1] = 0.9f;
        first[23999 * 2] = -0.85f;
        first[23999 * 2 + 1] = -0.85f;
        live.recorder().feedInputForTest(first.data(), 24000, 2);

        std::vector<float> p1(100 * 2, 0.0f);
        if (live.recorder().audioRecordPeaksRange(p1.data(), 100, 0.0, 1.0, track) != 100) return false;
        const int32_t spikeBucket = 1031 * 100 / 24000;
        if (p1[static_cast<size_t>(spikeBucket) * 2 + 1] < 0.89f) return false;
        if (p1[99 * 2] > -0.84f) return false;

        // Buckets past the captured end must report sentinel min > max.
        float past[4] = {};
        if (live.recorder().audioRecordPeaksRange(past, 2, 1.0, 2.0, track) != 2) return false;
        if (!(past[0] > past[1] && past[2] > past[3])) return false;

        // Whole-take audioRecordPeaks must also catch both spikes without decimation.
        std::vector<float> whole(100 * 2, 0.0f);
        if (live.recorder().audioRecordPeaks(whole.data(), 100, track) != 100) return false;
        if (whole[static_cast<size_t>(spikeBucket) * 2 + 1] < 0.89f || whole[99 * 2] > -0.84f) return false;

        // Grow the take 3x (past 65536 frames, exercising L2); peaks for [0, 1) must stay bit-identical
        // and a coarse whole-take read must still preserve the single-sample spikes.
        std::vector<float> more(48000 * 2, 0.0f);
        for (int32_t i = 0; i < 48000; ++i) {
            more[static_cast<size_t>(i) * 2] = 0.8f;     // L loud
            more[static_cast<size_t>(i) * 2 + 1] = 0.2f; // R quiet
        }
        live.recorder().feedInputForTest(more.data(), 48000, 2);
        std::vector<float> p2(100 * 2, 0.0f);
        if (live.recorder().audioRecordPeaksRange(p2.data(), 100, 0.0, 1.0, track) != 100) return false;
        for (size_t i = 0; i < p1.size(); ++i)
            if (p1[i] != p2[i]) return false;
        // Stereo L/R split on live capture (#440): [1, 3) has L=0.8, R=0.2, Mix=0.5.
        if (live.recorder().audioRecordChannels(track) != 2) return false;
        float lrL[4] = {}, lrR[4] = {};
        if (live.recorder().audioRecordPeaksRange(lrL, 2, 1.0, 3.0, track, engine::ClipPeakChannel::Left) != 2)
            return false;
        if (live.recorder().audioRecordPeaksRange(lrR, 2, 1.0, 3.0, track, engine::ClipPeakChannel::Right) != 2)
            return false;
        if (std::abs(lrL[1] - 0.8f) > 1e-4f || std::abs(lrR[1] - 0.2f) > 1e-4f) return false;
        float coarse[2] = {};
        if (live.recorder().audioRecordPeaks(coarse, 1, track) != 1) return false;
        if (coarse[0] > -0.84f || coarse[1] < 0.89f) return false;

        // Loop overwrite updates only the overwritten block, both upward and downward.
        live.loopEnabled_ = true;
        live.loopStart_ = 0.0;
        live.loopEnd_ = 1.0; // 24000 frames
        live.audioRecordStartBeat_ = 0.0;
        live.recorder().beginCaptureLayout();
        std::vector<float> pass1(24000 * 2, 0.2f);
        live.recorder().feedInputForTest(pass1.data(), 24000, 2);
        std::vector<float> passLoud(1024 * 2, 0.8f);
        live.recorder().feedInputForTest(passLoud.data(), 1024, 2);
        float loopPx[8] = {};
        if (live.recorder().audioRecordPeaksRange(loopPx, 4, 0.0, 1.0, track) != 4) return false;
        if (loopPx[1] < 0.79f || std::abs(loopPx[5] - 0.2f) > 1e-4f) return false;
        // Wrap back to 0 and overwrite with a quieter value to prove blocks recompute (not sticky max).
        std::vector<float> rest(22976 * 2, 0.2f);
        live.recorder().feedInputForTest(rest.data(), 22976, 2);
        std::vector<float> passQuiet(1024 * 2, 0.1f);
        live.recorder().feedInputForTest(passQuiet.data(), 1024, 2);
        if (live.recorder().audioRecordPeaksRange(loopPx, 4, 0.0, 1.0, track) != 4) return false;
        if (loopPx[1] > 0.21f || loopPx[0] > 0.11f) return false;
    }
    { // specs/147: a BPM change during a take leaves it where it was played, 2 s in
        auto storage = std::make_unique<EngineRuntime>();
        EngineRuntime& rec = *storage;
        rec.transport_.setSampleRate(48000);
        const int32_t track = rec.tracks().addAudioTrack();
        rec.recorder().beginTestLane(track, 0, 2);
        rec.audioRecordStartBeat_ = 4.0;
        rec.recorder().audioRecordSampleRate_ = 48000;
        rec.recorder().audioRecordLatencyFrames_ = 0;
        rec.audioRecording_ = true;
        std::vector<float> input(4800 * 2, .25f);
        rec.recorder().feedInputForTest(input.data(), 4800, 2);
        if (!rec.setBpm(150)) return false;
        rec.recorder().feedInputForTest(input.data(), 4800, 2);
        rec.recorder().stopAudioRecording();
        auto recorded = rec.findTrackAuthoring(track);
        if (!recorded || recorded->clips.size() != 1 || std::abs(recorded->clips[0].startBeat - 5.0) > 1e-9)
            return false;
    }
    for (double start : {0.0, 5.0}) {
        auto mappedStorage = std::make_unique<EngineRuntime>();
        EngineRuntime& mapped = *mappedStorage;
        mapped.transport_.setSampleRate(48000);
        mapped.transport_.setBpm(120);
        { // 120 BPM stepping to 60 at beat 4, on the master Tempo lane (specs/099)
            const int32_t lane = mapped.automation().addAutomationLane(
                kMasterTrackId, static_cast<int32_t>(AutomationTarget::Tempo), -1, -1);
            const AutomationPointData tempo[] = {{0, 120, 0}, {4, 120, 0}, {4, 60, 0}};
            if (lane < 0 || !mapped.automation().setAutomationPoints(kMasterTrackId, lane, tempo, 3)) return false;
        }
        const int32_t track = mapped.tracks().addAudioTrack();
        mapped.recorder().beginTestLane(track, 0, 2);
        mapped.audioRecordStartBeat_ = start;
        mapped.recorder().audioRecordSampleRate_ = 48000;
        mapped.recorder().audioRecordLatencyFrames_ = 0;
        mapped.audioRecording_ = true;
        mapped.loopEnabled_ = true;
        mapped.loopStart_ = 0;
        mapped.loopEnd_ = 8;
        mapped.recorder().beginCaptureLayout();
        if (mapped.recorder().captureLoopFrames_ != 6 * 48000 ||
            mapped.recorder().captureOrigin_ != (start == 0 ? 0 : 3 * 48000))
            return false;
        const int frames = (start == 0 ? 7 : 2) * 48000;
        std::vector<float> input(static_cast<size_t>(frames) * 2, .25f);
        mapped.recorder().feedInputForTest(input.data(), frames, 2);
        mapped.recorder().stopAudioRecording();
        auto recorded = mapped.findTrackAuthoring(track);
        if (!recorded || recorded->clips.empty()) return false;
        double end = 0;
        for (size_t i = 0; i < recorded->clips.size(); ++i) {
            ClipInfo info{};
            if (!mapped.tracks().clipInfo(track, static_cast<int32_t>(i), &info)) return false;
            end = std::max(end, info.startBeat + info.lengthBeats);
        }
        if (std::abs(end - (start == 0 ? 8 : 7)) > 1e-6) return false;
        if (start != 0 && std::abs(recorded->clips[0].startBeat - start) > 1e-6) return false;
        if (start == 0) {
            TakeInfo pass{};
            if (mapped.recorder().takeCount(track) != 2 || !mapped.recorder().takeInfo(track, 0, &pass) ||
                std::abs(pass.lengthBeats - 8) > 1e-6)
                return false;
            if (!mapped.recorder().compTake(track, pass.id, 5, 6)) return false;
            bool correct = false;
            for (const auto& c : mapped.findTrackAuthoring(track)->clips)
                if (std::abs(c.startBeat - 5) < 1e-6 && std::abs(c.sourceOffsetFrames - 3 * 48000) < 1) correct = true;
            if (!correct) return false;
        }
    }
    return true;
}

bool RecordingOps::sessionAudioRecordSelfTest() {
    const int32_t tid = rt_.tracks().addAudioTrack();
    const int32_t scene = 0;

    // Begin a session audio take without opening a device (mimic the input ring).
    beginTestLane(tid, 0, 2);
    rt_.captureLanes_[0].scene = scene; // a Session lane lands in its slot (specs/086)
    rt_.recordSessionTrackId_ = tid;
    rt_.recordSessionScene_ = scene;
    rt_.recordSessionAudio_ = true;
    audioRecordTrackId_ = tid;
    rt_.audioRecordStartBeat_ = 0.0;
    audioRecordSampleRate_ = 44100.0;
    audioRecordLatencyFrames_ = 0;
    rt_.audioRecording_ = true;

    constexpr int32_t kFrames = 4410; // 0.1 s
    std::vector<float> sig(static_cast<size_t>(kFrames) * 2);
    for (int32_t i = 0; i < kFrames; ++i) {
        const float v =
            0.5f * static_cast<float>(std::sin(2.0 * nota::math::rounded::piTo14Places * 440.0 * i / 44100.0));
        sig[static_cast<size_t>(i) * 2] = v;
        sig[static_cast<size_t>(i) * 2 + 1] = v;
    }
    pushInputFramesForTest(sig.data(), kFrames);
    drainInputQueue();
    rt_.session().stopSessionRecord(); // -> stopAudioRecording materialises into slot.audio, then launches

    auto t = rt_.findTrackAuthoring(tid);
    if (!t || scene >= static_cast<int32_t>(t->sessionSlots.size())) return false;
    const SessionSlot& s = t->sessionSlots[scene];
    if (!s.hasClip || !s.audio.sample || s.lengthBeats <= 0.0) return false;

    // Play the slot back through the looped renderer and confirm it carries signal.
    if (rt_.transport_.sampleRate() <= 0) rt_.transport_.setSampleRate(44100.0);
    t->sessionPlayer->playing.store(scene, std::memory_order_relaxed);
    t->sessionPlayer->localBeats = 0.0;
    const double spb = rt_.transport_.samplesPerBeat();
    std::vector<float> buf(2048 * 2, 0.0f);
    rt_.renderSessionAudioSlotRaw(*t, buf.data(), 2048, spb);
    t->sessionPlayer->playing.store(-1, std::memory_order_relaxed);

    double sum = 0.0;
    for (float v : buf) sum += static_cast<double>(v) * v;
    const double rms = std::sqrt(sum / static_cast<double>(buf.size()));
    return rms > 0.01;
}

} // namespace nota::detail
