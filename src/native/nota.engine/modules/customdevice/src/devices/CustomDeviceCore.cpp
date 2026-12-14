// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CustomDeviceCore: programs, parameters, state, trust, faults and taps for every custom
// device kind. Message thread except where a function says otherwise.

#include "devices/CustomDeviceCore.h"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace nota::customdevice {

namespace {

constexpr char kStateMagic[4] = {'N', 'C', 'D', 'S'};
constexpr uint16_t kStateVersion = 1;

template <typename T> void put(std::vector<uint8_t>& out, T v) {
    const auto* p = reinterpret_cast<const uint8_t*>(&v);
    out.insert(out.end(), p, p + sizeof(T));
}

template <typename T> bool take(const uint8_t*& p, const uint8_t* end, T& v) {
    if (end - p < static_cast<std::ptrdiff_t>(sizeof(T))) return false;
    std::memcpy(&v, p, sizeof(T));
    p += sizeof(T);
    return true;
}

std::atomic<int32_t> gOffline{0};

} // namespace

void freeProgram(LoadedProgram* p) noexcept {
    ProgramPtr owned(p);
}

bool offlineRender() noexcept {
    return gOffline.load(std::memory_order_relaxed) > 0;
}
OfflineRenderGuard::OfflineRenderGuard() noexcept {
    gOffline.fetch_add(1, std::memory_order_relaxed);
}
OfflineRenderGuard::~OfflineRenderGuard() {
    gOffline.fetch_sub(1, std::memory_order_relaxed);
}

ICustomDevice::~ICustomDevice() = default;

CustomDeviceCore::CustomDeviceCore() {
    for (auto& n : norm_) n.store(0.0f, std::memory_order_relaxed);
}

CustomDeviceCore::~CustomDeviceCore() {
    // The engine destroys a device only once the audio thread is done with it.
    freeProgram(pending_.exchange(nullptr));
    drainRetired();
}

void CustomDeviceCore::drainRetired() {
    LoadedProgram* p = nullptr;
    while (retired_.pop(p)) freeProgram(p);
}

void CustomDeviceCore::retire(LoadedProgram* p) noexcept {
    if (p != nullptr && !retired_.push(p)) {
        // The message thread has not emptied the queue: keep it running silently rather than
        // free it here. Never happens in practice (32 swaps between two UI polls).
        p->reset();
    }
}

void CustomDeviceCore::setRate(double sr) {
    if (!(sr > 0)) return;
    const double before = sampleRate_.exchange(sr, std::memory_order_relaxed);
    // A program's buffers and coefficients are sized for one rate: make a new instance.
    if (image_ && before != sr) setProgram(ProgramPtr(std::make_unique<LoadedProgram>(image_, layout_, sr).release()));
}

bool CustomDeviceCore::setProgram(ProgramPtr program) {
    drainRetired();
    if (!program) return false;
    const ProgramImage& next = program->image();
    // A program of another kind reads frame state this device does not give it (an
    // instrument's voice on an effect): it is refused, never run.
    if (next.kind != programKind()) return false;
    // Carry values over by parameter id; a new parameter starts at its default. Values that
    // restored state brought (undo, a project opening) win over the running program's.
    std::array<float, kMaxParams> values{};
    for (const auto& p : next.params) {
        float v = static_cast<float>(paramNormalized(p, p.def));
        bool found = false;
        for (const auto& [id, value] : restoredValues_)
            if (id == p.id) {
                v = value;
                found = true;
            }
        if (!found && image_)
            for (const auto& old : image_->params)
                if (old.id == p.id) {
                    v = norm_[old.slot].load(std::memory_order_relaxed);
                    break;
                }
        values[p.slot] = v;
    }
    for (int32_t s = 0; s < kMaxParams; ++s) norm_[s].store(values[s], std::memory_order_relaxed);
    restoredValues_.clear();
    restoredPending_ = false;
    previousImage_ = std::move(image_);
    image_ = program->shared();
    layout_ = program->layout();
    // A program made for another rate is rebuilt for ours.
    const double sr = sampleRate_.load(std::memory_order_relaxed);
    if (program->sampleRate() != sr) program.reset(std::make_unique<LoadedProgram>(image_, layout_, sr).release());
    // A program the audio thread never picked up is still ours to free.
    freeProgram(pending_.exchange(program.release(), std::memory_order_acq_rel));
    return true;
}

int32_t CustomDeviceCore::slotCount() const {
    int32_t n = 0;
    if (image_)
        for (const auto& p : image_->params) n = std::max(n, p.slot + 1);
    return n;
}

const char* CustomDeviceCore::slotName(int32_t index) const {
    const ParamDef* p = image_ ? image_->paramAtSlot(index) : nullptr;
    return p != nullptr ? p->name.c_str() : "";
}

float CustomDeviceCore::slotValue(int32_t index) const {
    return index >= 0 && index < kMaxParams ? norm_[index].load(std::memory_order_relaxed) : 0.0f;
}

void CustomDeviceCore::setSlotValue(int32_t index, float value) {
    if (index < 0 || index >= kMaxParams) return;
    norm_[index].store(std::clamp(std::isfinite(value) ? value : 0.0f, 0.0f, 1.0f), std::memory_order_relaxed);
}

bool CustomDeviceCore::slotUsed(int32_t index) const {
    return image_ && image_->paramAtSlot(index) != nullptr;
}

float CustomDeviceCore::paramDefault(int32_t slot) const {
    const ParamDef* p = image_ ? image_->paramAtSlot(slot) : nullptr;
    return p != nullptr ? static_cast<float>(paramNormalized(*p, p->def)) : 0.0f;
}

void CustomDeviceCore::paramDisplay(int32_t slot, double* value) const {
    const ParamDef* p = image_ ? image_->paramAtSlot(slot) : nullptr;
    if (value != nullptr) *value = p != nullptr ? customdevice::paramDisplay(*p, slotValue(slot)) : 0.0;
}

void CustomDeviceCore::updateTargets(const LoadedProgram& p) noexcept {
    for (const auto& def : p.image().params)
        targets_[def.slot] = customdevice::paramDisplay(def, norm_[def.slot].load(std::memory_order_relaxed));
}

std::vector<uint8_t> CustomDeviceCore::saveState() const {
    std::vector<uint8_t> out(kStateMagic, kStateMagic + 4);
    put<uint16_t>(out, kStateVersion);
    uint8_t fp[32];
    fingerprint(fp);
    out.insert(out.end(), fp, fp + 32);
    // The values go with the fingerprint: restored state still waiting for its program (a preset
    // or undo naming another script) saves its own values, not the running program's.
    if (image_ && !restoredPending_) {
        put<uint16_t>(out, static_cast<uint16_t>(image_->params.size()));
        for (const auto& p : image_->params) {
            put<uint32_t>(out, p.id);
            put<float>(out, norm_[p.slot].load(std::memory_order_relaxed));
        }
    } else {
        put<uint16_t>(out, static_cast<uint16_t>(restoredValues_.size()));
        for (const auto& [id, v] : restoredValues_) {
            put<uint32_t>(out, id);
            put<float>(out, v);
        }
    }
    return out;
}

void CustomDeviceCore::restoreState(const uint8_t* data, int32_t size) {
    if (data == nullptr || size < 38 || std::memcmp(data, kStateMagic, 4) != 0) return;
    const uint8_t* p = data + 4;
    const uint8_t* end = data + size;
    uint16_t version = 0, count = 0;
    if (!take(p, end, version) || version != kStateVersion || end - p < 32) return;
    std::memcpy(restoredFingerprint_.data(), p, 32);
    p += 32;
    if (!take(p, end, count)) return;
    std::vector<std::pair<uint32_t, float>> values;
    for (uint16_t i = 0; i < count; ++i) {
        uint32_t id = 0;
        float v = 0;
        if (!take(p, end, id) || !take(p, end, v)) return;
        values.emplace_back(id, std::clamp(std::isfinite(v) ? v : 0.0f, 0.0f, 1.0f));
    }
    // The program it names may already run (undo) or arrive later (a project opening).
    if (image_ && std::memcmp(image_->fingerprint.data(), restoredFingerprint_.data(), 32) == 0) {
        for (const auto& [id, v] : values)
            for (const auto& def : image_->params)
                if (def.id == id) norm_[def.slot].store(v, std::memory_order_relaxed);
        restoredValues_.clear();
        restoredPending_ = false;
    } else {
        restoredValues_ = std::move(values);
        restoredPending_ = true;
    }
}

void CustomDeviceCore::copyInto(CustomDeviceCore& copy) const {
    const double sr = sampleRate_.load(std::memory_order_relaxed);
    copy.sampleRate_.store(sr, std::memory_order_relaxed);
    copy.trusted_.store(trusted_.load(std::memory_order_relaxed), std::memory_order_relaxed);
    copy.restoredFingerprint_ = restoredFingerprint_;
    copy.restoredValues_ = restoredValues_;
    copy.restoredPending_ = restoredPending_;
    if (image_) copy.setProgram(ProgramPtr(std::make_unique<LoadedProgram>(image_, layout_, sr).release()));
    for (int32_t s = 0; s < kMaxParams; ++s) copy.norm_[s].store(norm_[s].load(std::memory_order_relaxed));
}

void CustomDeviceCore::fingerprint(uint8_t out[32]) const {
    const auto& fp = image_ && !restoredPending_ ? image_->fingerprint : restoredFingerprint_;
    std::memcpy(out, fp.data(), 32);
}

void CustomDeviceCore::runningFingerprint(uint8_t out[32]) const {
    if (image_) std::memcpy(out, image_->fingerprint.data(), 32);
    else
        std::memset(out, 0, 32);
}

Fault CustomDeviceCore::fault(double* atBeat, float* overrunMs, int32_t* codeOffset) const {
    const_cast<CustomDeviceCore*>(this)->drainRetired();
    const auto f = static_cast<Fault>(fault_.load(std::memory_order_acquire));
    if (atBeat != nullptr) *atBeat = faultBeat_.load(std::memory_order_relaxed);
    if (overrunMs != nullptr) *overrunMs = faultOverrunMs_.load(std::memory_order_relaxed);
    if (codeOffset != nullptr) *codeOffset = faultOffset_.load(std::memory_order_relaxed);
    if (f != Fault::Running) return f;
    if (!trusted_.load(std::memory_order_relaxed)) return Fault::Untrusted;
    if (!image_) return Fault::NoProgram;
    return Fault::Running;
}

void CustomDeviceCore::clearFault() {
    drainRetired();
    resetRequested_.store(true, std::memory_order_release);
    fault_.store(0, std::memory_order_release);
}

void CustomDeviceCore::setTrusted(bool trusted) {
    trusted_.store(trusted, std::memory_order_relaxed);
}

void CustomDeviceCore::raiseFault(Fault f, int32_t offset, float overrunMs, double atBeat) noexcept {
    if (fault_.load(std::memory_order_relaxed) != 0) return;
    faultOffset_.store(offset, std::memory_order_relaxed);
    faultOverrunMs_.store(overrunMs, std::memory_order_relaxed);
    faultBeat_.store(atBeat, std::memory_order_relaxed);
    fault_.store(static_cast<int32_t>(f), std::memory_order_release);
}

void CustomDeviceCore::writeTap(void* self, int32_t tap, float value) noexcept {
    if (tap < 0 || tap >= kMaxTaps) return;
    Tap& t = static_cast<CustomDeviceCore*>(self)->taps_[static_cast<size_t>(tap)];
    const uint32_t w = t.written.load(std::memory_order_relaxed);
    t.data[w % kTapLength] = std::isfinite(value) ? value : 0.0f;
    t.written.store(w + 1, std::memory_order_release);
}

int32_t CustomDeviceCore::tapRead(int32_t tapId, float* out, int32_t maxN) const {
    if (tapId < 0 || tapId >= kMaxTaps || out == nullptr || maxN <= 0) return 0;
    const Tap& t = taps_[static_cast<size_t>(tapId)];
    const uint32_t written = t.written.load(std::memory_order_acquire);
    const int32_t n =
        std::min<int32_t>({maxN, kTapLength, static_cast<int32_t>(std::min<uint32_t>(written, kTapLength))});
    for (int32_t i = 0; i < n; ++i)
        out[i] = t.data[(written - static_cast<uint32_t>(n) + static_cast<uint32_t>(i)) % kTapLength];
    return n;
}

} // namespace nota::customdevice
