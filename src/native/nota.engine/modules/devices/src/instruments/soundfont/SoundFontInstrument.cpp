// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "instruments/soundfont/SoundFontInstrument.h"

#include "nota/core/Utf8Path.h"
#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/math/Constants.h"

#include <algorithm>
#include <cmath>
#include <cstring>
#include <utility>

namespace nota::soundfont {

namespace {
constexpr char kMagic[4] = {'N', 'S', 'F', '1'};
// v2 adds flags after the program: bit 0 = take the envelope controls from the file once it loads.
constexpr uint32_t kVersion = 2;
constexpr uint32_t kSeedFlag = 1;
constexpr double kBendSemis = 2.0;
constexpr double kStealSeconds = 0.005;

bool failed(const SoundFontBank& b) {
    const int32_t s = b.state.load(std::memory_order_acquire);
    return s == static_cast<int32_t>(BankState::Missing) || s == static_cast<int32_t>(BankState::Unplayable);
}

void putU32(std::vector<uint8_t>& b, uint32_t v) {
    for (int i = 0; i < 4; ++i) b.push_back(static_cast<uint8_t>(v >> (8 * i)));
}
bool getU32(const uint8_t* d, int32_t size, int32_t& at, uint32_t& v) {
    if (at < 0 || size - at < 4) return false;
    v = static_cast<uint32_t>(d[at]) | (static_cast<uint32_t>(d[at + 1]) << 8) |
        (static_cast<uint32_t>(d[at + 2]) << 16) | (static_cast<uint32_t>(d[at + 3]) << 24);
    at += 4;
    return true;
}
} // namespace

SoundFontInstrument::SoundFontInstrument() {
    for (int32_t i = 0; i < kNumParams; ++i) pn_[static_cast<size_t>(i)].store(paramDefault(i));
    select({}, -1, -1);
}

const char* SoundFontInstrument::displayName() const {
    return name_.empty() ? "SoundFont" : name_.c_str();
}

void SoundFontInstrument::setSampleRate(double sr) {
    sr_ = sr > 0 ? sr : 48000.0;
    gate_.prepare(sr_, 0.0);
}

void SoundFontInstrument::pluginParamSet(int32_t i, float v) {
    if (i < 0 || i >= kNumParams) return;
    pn_[static_cast<size_t>(i)].store(std::clamp(v, 0.0f, 1.0f), std::memory_order_relaxed);
    wake();
}

void SoundFontInstrument::select(std::string path, int32_t bank, int32_t program) {
    // Same file: keep the bank unless it failed, so a restored or repaired file plays once
    // it is located or the project reopens.
    if (path != path_ || !data_ || failed(*data_)) data_ = acquireBank(path);
    path_ = std::move(path);
    name_ = path_.empty() ? std::string() : core::pathToUtf8(core::utf8ToPath(path_).stem());
    bank_ = bank;
    program_ = program;
    auto s = std::make_shared<Selection>();
    s->path = path_;
    s->bank = bank_;
    s->program = program_;
    s->data = data_;
    selection_.publish(std::move(s));
    wake();
}

EnvAdjust SoundFontInstrument::adjust(const EnvSpec& rep) const noexcept {
    // The controls set the representative zone's envelope; every zone follows in proportion.
    // A control still where the file puts it plays the file's own time, which may lie past the
    // controls' 3 s range; moving it sets the time.
    EnvAdjust a;
    const double repAttack = timecentsToSeconds(rep.attackTc), repDecay = decayToSustainSeconds(rep, 60),
                 repRelease = timecentsToSeconds(rep.releaseTc);
    a.attack = atFile(Attack, repAttack) ? 1.0 : timeSeconds(get(Attack)) / repAttack;
    if (atFile(Decay, repDecay)) { // every zone keeps its own decay, whatever the shown zone does
        a.decay = 1.0;
        a.decaySeconds = repDecay;
    } else {
        a.decaySeconds = timeSeconds(get(Decay));
        a.decay = repDecay > 1e-6 ? a.decaySeconds / repDecay : -1.0;
    }
    a.release = atFile(Release, repRelease) ? 1.0 : timeSeconds(get(Release)) / repRelease;
    const double level = std::pow(10.0, -rep.sustainCb / 200.0);
    if (level > 1e-6) a.sustainScale = sustainOf(get(Sustain)) / level;
    else
        a.sustainLevel = sustainOf(get(Sustain));
    return a;
}

bool SoundFontInstrument::atFile(int32_t param, double fileSeconds) const noexcept {
    return std::abs(get(param) - timeValue(fileSeconds)) < 1e-6f;
}

double SoundFontInstrument::effectiveSeconds(int32_t param, double fileSeconds) const noexcept {
    return atFile(param, fileSeconds) ? fileSeconds : timeSeconds(get(param));
}
void SoundFontInstrument::seed(const EnvSpec& rep) noexcept {
    pn_[Attack].store(timeValue(timecentsToSeconds(rep.attackTc)), std::memory_order_relaxed);
    pn_[Decay].store(timeValue(decayToSustainSeconds(rep, 60)), std::memory_order_relaxed);
    pn_[Sustain].store(static_cast<float>(std::pow(10.0, -rep.sustainCb / 200.0)), std::memory_order_relaxed);
    pn_[Release].store(timeValue(timecentsToSeconds(rep.releaseTc)), std::memory_order_relaxed);
}

SoundFontVoice* SoundFontInstrument::freeSlot() noexcept {
    int32_t live = 0;
    for (auto& v : voices_)
        if (v.active() && !v.fading()) ++live;
    // At the voice limit: fade out the least audible voice (released ones first).
    if (live >= kVoices) {
        SoundFontVoice* victim = nullptr;
        float best = 0.0f;
        for (auto& v : voices_) {
            if (!v.active() || v.fading()) continue;
            const float score = v.loudness() * (v.releasing() ? 0.25f : 1.0f);
            if (!victim || score < best) victim = &v, best = score;
        }
        if (victim) victim->fade(static_cast<int32_t>(kStealSeconds * sr_));
    }
    for (auto& v : voices_)
        if (!v.active()) return &v;
    // Every slot busy (the fade pool too): cut the oldest fading voice.
    SoundFontVoice* oldest = &voices_[0];
    for (auto& v : voices_)
        if (v.age() < oldest->age()) oldest = &v;
    oldest->stop();
    return oldest;
}

void SoundFontInstrument::noteOn(int32_t pitch, float velocity) {
    wake();
    sync();
    const Selection* sel = lastSel_;
    if (!lastReady_ || preset_ < 0) return;
    const SoundFontBank& bank = *sel->data;
    const PresetRegions& p = bank.presets[static_cast<size_t>(preset_)];
    const int32_t key = std::clamp(pitch, 0, 127);
    const int32_t vel = std::clamp(static_cast<int32_t>(std::lround(velocity * 127.0f)), 1, 127);
    const EnvAdjust adj = adjust(p.representative);
    const auto k = static_cast<size_t>(key);
    const uint64_t firstOfNote = age_ + 1; // voices this note-on starts are this age or newer
    for (uint32_t j = p.keyStart[k]; j < p.keyStart[k + 1]; ++j) {
        const Region& r = p.regions[p.keyList[j]];
        if (vel < r.velLo || vel > r.velHi) continue;
        if (r.exclusiveClass != 0)
            for (auto& v : voices_)
                if (v.active() && v.age() < firstOfNote && v.exclusiveClass() == r.exclusiveClass)
                    v.fade(static_cast<int32_t>(kStealSeconds * sr_));
        SoundFontVoice* v = freeSlot();
        v->start(r, bank, key, vel, adj, sr_, ++age_);
    }
}

void SoundFontInstrument::noteOff(int32_t pitch) {
    if (!lastReady_ || preset_ < 0) return;
    const double rel = adjust(lastSel_->data->presets[static_cast<size_t>(preset_)].representative).release;
    for (auto& v : voices_)
        if (v.active() && v.held() && v.key() == pitch) v.release(rel);
}

void SoundFontInstrument::allNotesOff() {
    for (auto& v : voices_) v.stop();
    bend_ = 0.0f;
    wake();
}

void SoundFontInstrument::noteExpression(int32_t pitch, int32_t dim, float value) {
    if (pitch < 0 && dim == dsp::ExprBend) bend_ = std::clamp(value, -1.0f, 1.0f);
}

void SoundFontInstrument::sync() noexcept {
    const Selection* sel = selection_.live();
    const bool ready = sel && sel->data && sel->data->ready();
    // Renders while idle only as long as the file is still loading; a missing or broken file
    // keeps the request (saved with the state), so the envelope comes from it once it is fixed.
    loading_.store(sel && sel->data &&
                       sel->data->state.load(std::memory_order_acquire) == static_cast<int32_t>(BankState::Loading),
        std::memory_order_relaxed);
    if (sel == lastSel_ && ready == lastReady_) return;
    // A new selection, or its bank just finished loading: resolve the preset. Voices keep
    // playing if they read the same file (a preset change), else they stop — the old bank
    // stays alive only two more renders.
    const int32_t before = preset_;
    preset_ = -1;
    bool found = false;
    if (ready) preset_ = sel->data->findPreset(sel->bank, sel->program, &found);
    if (preset_ != before) presetFromAge_ = age_; // notes from here on are this preset's
    presetFound_.store(found ? 1 : 0, std::memory_order_relaxed);
    if (preset_ >= 0) {
        const auto& p = sel->data->presets[static_cast<size_t>(preset_)];
        playingBank_.store(p.bank, std::memory_order_relaxed);
        playingProgram_.store(p.program, std::memory_order_relaxed);
        if (seedPending_.exchange(false, std::memory_order_relaxed)) seed(p.representative);
    }
    if (ready && preset_ < 0) seedPending_.store(false, std::memory_order_relaxed); // no presets
    const SoundFontBank* keep = ready ? sel->data.get() : nullptr;
    for (auto& v : voices_)
        if (v.active() && v.bank() != keep) v.stop();
    lastSel_ = sel;
    lastReady_ = ready;
}

void SoundFontInstrument::followEnvelope() noexcept {
    if (!lastReady_ || preset_ < 0) return;
    const std::array<float, 4> now{get(Attack), get(Decay), get(Sustain), get(Release)};
    if (now == lastEnv_ && preset_ == lastEnvPreset_) return;
    lastEnv_ = now;
    if (preset_ != lastEnvPreset_) {
        // A new preset (and the controls it seeds): notes already sounding keep their envelope.
        lastEnvPreset_ = preset_;
        return;
    }
    const EnvAdjust adj = adjust(lastSel_->data->presets[static_cast<size_t>(preset_)].representative);
    for (auto& v : voices_)
        if (v.active() && v.age() > presetFromAge_) v.update(adj); // only this preset's notes
}

void SoundFontInstrument::render(float* out, int32_t frames) {
    dsp::SnapshotHistory<Selection>::RenderScope scope(selection_);
    sync();

    bool skip = false;
    const uint32_t gateEpoch = gate_.beginBlock(&skip);
    if (skip) return;

    const double vol = volumeGain(get(Volume));
    const double angle = (panOf(get(Pan)) + 1.0) * math::pi<double> / 4.0;
    const auto gl = static_cast<float>(vol * std::cos(angle) * std::sqrt(2.0));
    const auto gr = static_cast<float>(vol * std::sin(angle) * std::sqrt(2.0));
    const double semis = transposeSemis(get(Transpose)) + fineCents(get(Fine)) / 100.0 + bend_ * kBendSemis;
    followEnvelope();

    int32_t count = 0;
    const SoundFontVoice* newest = nullptr;
    for (auto& v : voices_) {
        if (!v.active()) continue;
        v.render(out, frames, semis, gl_, gr_, gl, gr);
        if (!v.active()) continue;
        ++count;
        if (!newest || v.age() > newest->age()) newest = &v;
    }
    gl_ = gl;
    gr_ = gr;

    float peak = 0.0f;
    for (int32_t i = 0; i < frames * 2; ++i) peak = std::max(peak, std::abs(out[i]));
    peak_.store(std::max(peak, peak_.load(std::memory_order_relaxed)), std::memory_order_relaxed);
    activeVoices_.store(count, std::memory_order_relaxed);
    voiceStage_.store(
        static_cast<int32_t>(newest ? newest->stage() : SoundFontVoice::Stage::Off), std::memory_order_relaxed);
    voiceProgress_.store(newest ? newest->stageProgress() : 0.0f, std::memory_order_relaxed);
    gate_.observe(count > 0, frames, gateEpoch);
}

int32_t SoundFontInstrument::scopeRead(float* out, int32_t maxN) const {
    if (!out || maxN <= 0) return 0;
    std::array<float, kTeleFloats> t{};
    int32_t status = static_cast<int32_t>(BankState::Empty);
    if (data_) status = data_->state.load(std::memory_order_acquire);
    t[0] = static_cast<float>(status);
    t[1] = data_ ? (status == static_cast<int32_t>(BankState::Ready) ? 1.0f : data_->progress()) : 0.0f;
    t[2] = static_cast<float>(activeVoices_.load(std::memory_order_relaxed));
    t[3] = static_cast<float>(presetFound_.load(std::memory_order_relaxed));
    t[4] = static_cast<float>(playingBank_.load(std::memory_order_relaxed));
    t[5] = static_cast<float>(playingProgram_.load(std::memory_order_relaxed));
    t[6] = peak_.exchange(0.0f, std::memory_order_relaxed);
    t[7] = data_ ? static_cast<float>(data_->reason.load(std::memory_order_relaxed)) : 0.0f;
    // The representative envelope (seconds, sustain as a level), as adjusted by the card.
    if (data_ && data_->ready()) {
        bool found = false;
        const int32_t pi = data_->findPreset(bank_, program_, &found);
        if (pi >= 0) {
            const EnvSpec& e = data_->presets[static_cast<size_t>(pi)].representative;
            auto opt = [](int32_t tc) { return tc <= -12000 ? 0.0 : timecentsToSeconds(tc); };
            t[8] = static_cast<float>(opt(e.delayTc));
            t[9] = static_cast<float>(effectiveSeconds(Attack, timecentsToSeconds(e.attackTc)));
            t[10] = static_cast<float>(opt(e.holdTc));
            t[11] = static_cast<float>(effectiveSeconds(Decay, decayToSustainSeconds(e, 60)));
            t[12] = static_cast<float>(sustainOf(get(Sustain)));
            t[13] = static_cast<float>(effectiveSeconds(Release, timecentsToSeconds(e.releaseTc)));
            // The file's own values, so the card can draw what each control does to them.
            t[18] = static_cast<float>(timecentsToSeconds(e.attackTc));
            t[19] = static_cast<float>(decayToSustainSeconds(e, 60));
            t[20] = static_cast<float>(std::pow(10.0, -e.sustainCb / 200.0));
            t[21] = static_cast<float>(timecentsToSeconds(e.releaseTc));
        }
    }
    t[16] = static_cast<float>(voiceStage_.load(std::memory_order_relaxed));
    t[17] = voiceProgress_.load(std::memory_order_relaxed);
    // How many holders share this file's loaded samples (one copy however many tracks use it).
    t[22] = data_ ? static_cast<float>(data_.use_count()) : 0.0f;
    const int32_t n = std::min(maxN, kTeleFloats);
    std::copy_n(t.begin(), n, out);
    return n;
}

std::vector<uint8_t> SoundFontInstrument::getState() const {
    std::vector<uint8_t> b(kMagic, kMagic + 4);
    putU32(b, kVersion);
    putU32(b, static_cast<uint32_t>(kNumParams));
    for (int32_t i = 0; i < kNumParams; ++i) {
        const float v = get(i);
        uint32_t u = 0;
        std::memcpy(&u, &v, 4);
        putU32(b, u);
    }
    putU32(b, static_cast<uint32_t>(path_.size()));
    b.insert(b.end(), path_.begin(), path_.end());
    putU32(b, static_cast<uint32_t>(bank_));
    putU32(b, static_cast<uint32_t>(program_));
    putU32(b, seedPending_.load(std::memory_order_relaxed) ? kSeedFlag : 0u);
    return b;
}

void SoundFontInstrument::setState(const uint8_t* data, int32_t size) {
    if (!data || size < 12 || std::memcmp(data, kMagic, 4) != 0) return;
    int32_t at = 4;
    uint32_t version = 0, n = 0;
    if (!getU32(data, size, at, version) || version < 1 || !getU32(data, size, at, n)) return;
    // Values past the ones this build knows are skipped; ones it knows but the blob lacks
    // keep their defaults (the list is append-only).
    std::array<float, kNumParams> vals{};
    for (int32_t i = 0; i < kNumParams; ++i) vals[static_cast<size_t>(i)] = paramDefault(i);
    for (uint32_t i = 0; i < n; ++i) {
        uint32_t u = 0;
        if (!getU32(data, size, at, u)) return;
        float v = 0.0f;
        std::memcpy(&v, &u, 4);
        if (i < static_cast<uint32_t>(kNumParams) && std::isfinite(v)) vals[i] = std::clamp(v, 0.0f, 1.0f);
    }
    uint32_t len = 0, bank = 0, program = 0;
    if (!getU32(data, size, at, len) || len > static_cast<uint32_t>(size - at)) return;
    std::string path(reinterpret_cast<const char*>(data + at), len);
    at += static_cast<int32_t>(len);
    if (!getU32(data, size, at, bank) || !getU32(data, size, at, program)) return;
    // v1 blobs (before the envelope controls were absolute) take theirs from the file too.
    uint32_t flags = kSeedFlag;
    if (version >= 2 && !getU32(data, size, at, flags)) return;

    for (int32_t i = 0; i < kNumParams; ++i)
        pn_[static_cast<size_t>(i)].store(vals[static_cast<size_t>(i)], std::memory_order_relaxed);
    seedPending_.store((flags & kSeedFlag) != 0, std::memory_order_relaxed);
    select(std::move(path), static_cast<int32_t>(bank), static_cast<int32_t>(program));
}

std::shared_ptr<dsp::Instrument> SoundFontInstrument::clone() const {
    auto c = std::make_shared<SoundFontInstrument>();
    const auto s = getState();
    c->setState(s.data(), static_cast<int32_t>(s.size()));
    c->setSampleRate(sr_);
    return c;
}

} // namespace nota::soundfont
