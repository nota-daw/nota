// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/media/StreamingAudioSource.h"
#include "nota/media/AudioCodecRegistry.h"
#include "nota/media/AudioSource.h"
#include "nota/media/AudioCodecTypes.h"
#include "nota/media/IAudioDecoder.h"
#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cstdint>
#include <cstddef>
#include <cstring>
#include <vector>
#include <utility>
#include <thread>
#include <string>
#include <mutex>
#include <memory>

#ifdef _WIN32
#include "codecs/PathUtils.h"
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#else
#include <sys/stat.h>
#endif

namespace nota::media {

namespace {

// An open decoder can outlive its directory entry. A replacement can have
// exactly the same audio format and duration as the original recording.
std::array<uint64_t, 2> fileIdentity(const std::string& path) {
#ifdef _WIN32
    const auto handle = CreateFileW(detail::widePath(path).c_str(), FILE_READ_ATTRIBUTES,
        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (handle == INVALID_HANDLE_VALUE) return {};
    BY_HANDLE_FILE_INFORMATION info{};
    const auto ok = GetFileInformationByHandle(handle, &info);
    CloseHandle(handle);
    if (!ok) return {};
    return {info.dwVolumeSerialNumber, (static_cast<uint64_t>(info.nFileIndexHigh) << 32) | info.nFileIndexLow};
#else
    struct stat info{};
    if (::stat(path.c_str(), &info) != 0) return {};
    return {static_cast<uint64_t>(info.st_dev), static_cast<uint64_t>(info.st_ino)};
#endif
}

std::mutex g_schedMu;
std::weak_ptr<StreamingIoScheduler> g_sharedSched;

} // namespace

std::shared_ptr<StreamingIoScheduler> StreamingIoScheduler::shared() {
    std::lock_guard<std::mutex> lk(g_schedMu);
    auto sp = g_sharedSched.lock();
    if (!sp) {
        sp = std::make_shared<StreamingIoScheduler>();
        g_sharedSched = sp;
    }
    return sp;
}

StreamingIoScheduler::StreamingIoScheduler()
    : state_(std::make_shared<State>()), worker_([st = state_] { runLoop(st); }) {}

StreamingIoScheduler::~StreamingIoScheduler() {
    {
        std::lock_guard<std::mutex> lk(state_->mu);
        state_->stop = true;
        state_->dirty = true;
    }
    state_->cv.notify_all();
    if (worker_.joinable()) {
        if (std::this_thread::get_id() == worker_.get_id()) worker_.detach();
        else
            worker_.join();
    }
}

void StreamingIoScheduler::registerSource(const std::shared_ptr<StreamingAudioSource>& src) {
    if (!src) return;
    {
        std::lock_guard<std::mutex> lk(state_->mu);
        state_->sources.push_back(Entry{src, src.get()});
        state_->dirty = true;
    }
    state_->cv.notify_one();
}

void StreamingIoScheduler::unregisterSource(const StreamingAudioSource* src) {
    std::lock_guard<std::mutex> lk(state_->mu);
    auto& list = state_->sources;
    list.erase(
        std::remove_if(list.begin(), list.end(), [src](const Entry& e) { return e.key == src || e.weak.expired(); }),
        list.end());
}

void StreamingIoScheduler::wake() noexcept {
    {
        std::lock_guard<std::mutex> lk(state_->mu);
        state_->dirty = true;
    }
    state_->cv.notify_one();
}

void StreamingIoScheduler::runLoop(std::shared_ptr<State> st) {
    std::vector<std::weak_ptr<StreamingAudioSource>> pending;
    std::vector<std::shared_ptr<StreamingAudioSource>> snapshot;
    for (;;) {
        {
            std::lock_guard<std::mutex> lk(st->mu);
            if (st->stop) break;
            st->dirty = false;
            pending.clear();
            auto& list = st->sources;
            for (auto it = list.begin(); it != list.end();) {
                if (it->weak.expired()) {
                    it = list.erase(it);
                } else {
                    pending.push_back(it->weak);
                    ++it;
                }
            }
        }

        bool anyWork = false;
        bool anyPlaying = false;
        snapshot.clear();
        snapshot.reserve(pending.size());
        for (const auto& w : pending) {
            if (auto sp = w.lock()) snapshot.push_back(std::move(sp));
        }

        for (auto& src : snapshot) {
            if (src->hasPendingPrefetch() && src->servicePrefetchStep()) anyWork = true;
        }
        for (auto& src : snapshot) {
            if (src->hasPendingPrefetch()) anyWork = true;
            if (src->isPlaybackActive()) anyPlaying = true;
        }
        snapshot.clear();
        pending.clear();

        if (anyWork) continue;

        std::unique_lock<std::mutex> lk(st->mu);
        if (st->stop) break;
        if (st->dirty) continue;
        if (anyPlaying) {
            st->cv.wait_for(lk, std::chrono::milliseconds(8), [&] { return st->stop || st->dirty; });
            continue;
        }
        st->cv.wait(lk, [&] { return st->stop || st->dirty; });
    }
}

StreamingAudioSource::StreamingAudioSource(PrivateTag) {}

StreamingAudioSource::~StreamingAudioSource() {
    if (scheduler_) scheduler_->unregisterSource(this);
}

bool StreamingAudioSource::probeHeader(
    const std::string& path, int32_t& outChannels, int64_t& outFrames, double& outSampleRate) {
    auto dec = AudioCodecRegistry::instance().openDecoder(path);
    if (!dec) return false;
    const AudioStreamInfo info = dec->info();
    if (!info.valid() || !info.seekable || info.totalFrames <= 0) return false;
    outChannels = info.channels;
    outFrames = info.totalFrames;
    outSampleRate = info.sampleRate;
    return true;
}

std::shared_ptr<StreamingAudioSource> StreamingAudioSource::open(const std::string& path,
    std::vector<float>* outPeakTable, std::vector<float>* outRmsTable, const float* seededPeaks,
    int64_t seededPeakCount, std::vector<float>* outPeakTableL, std::vector<float>* outPeakTableR,
    std::vector<float>* outRmsTableL, std::vector<float>* outRmsTableR) {
    const auto identity = fileIdentity(path);
    auto dec = AudioCodecRegistry::instance().openDecoder(path);
    if (!dec) return nullptr;
    const AudioStreamInfo info = dec->info();
    if (!info.valid() || !info.seekable || info.totalFrames <= 0) return nullptr;

    auto src = std::make_shared<StreamingAudioSource>(PrivateTag{});
    src->path_ = path;
    if (identity == fileIdentity(path)) src->fileId_ = identity;
    src->asyncDec_ = std::move(dec);
    src->channels_ = info.channels;
    src->frames_ = info.totalFrames;
    src->sampleRate_ = info.sampleRate;

    const size_t pageFloats = static_cast<size_t>(kPageFrames) * static_cast<size_t>(src->channels_);
    src->slots_ = std::vector<PageSlot>(static_cast<size_t>(kRingPages));
    for (auto& s : src->slots_) s.data.assign(pageFloats, 0.0f);
    src->asyncScratch_.assign(pageFloats, 0.0f);
    src->syncScratch_.assign(pageFloats, 0.0f);

    const int64_t totalHead = std::min<int64_t>(src->frames_, static_cast<int64_t>(kHeadPages) * kPageFrames);
    src->headFrames_ = totalHead;
    src->headSamples_.assign(static_cast<size_t>(totalHead) * static_cast<size_t>(src->channels_), 0.0f);

    const bool stereo = src->channels_ >= 2;
    const bool wantStereoOut = stereo && (outPeakTableL || outPeakTableR || outRmsTableL || outRmsTableR);
    const bool needOverview = (outPeakTable != nullptr || outRmsTable != nullptr || wantStereoOut);
    const int64_t nBlocks = (src->frames_ + SampleBuffer::kPeakBlock - 1) / SampleBuffer::kPeakBlock;
    const bool useSeeded = !outRmsTable && !wantStereoOut && seededPeaks && seededPeakCount == nBlocks * 2;
    if (outPeakTable) {
        if (useSeeded) outPeakTable->assign(seededPeaks, seededPeaks + seededPeakCount);
        else
            outPeakTable->assign(static_cast<size_t>(nBlocks) * 2, 0.0f);
    }
    if (outRmsTable) outRmsTable->assign(static_cast<size_t>(nBlocks), 0.0f);
    if (stereo) {
        if (outPeakTableL) outPeakTableL->assign(static_cast<size_t>(nBlocks) * 2, 0.0f);
        if (outPeakTableR) outPeakTableR->assign(static_cast<size_t>(nBlocks) * 2, 0.0f);
        if (outRmsTableL) outRmsTableL->assign(static_cast<size_t>(nBlocks), 0.0f);
        if (outRmsTableR) outRmsTableR->assign(static_cast<size_t>(nBlocks), 0.0f);
    }

    constexpr int64_t kScanFrames = 16384;
    static_assert(kScanFrames % SampleBuffer::kPeakBlock == 0, "kScanFrames must align to peak block size");

    if (needOverview && !useSeeded) {
        std::vector<float> scan(static_cast<size_t>(kScanFrames) * static_cast<size_t>(src->channels_));
        src->asyncDec_->seekToFrame(0);
        int64_t pos = 0;
        while (pos < src->frames_) {
            const int64_t want = std::min<int64_t>(kScanFrames, src->frames_ - pos);
            const int64_t got = src->asyncDec_->readFrames(want, scan.data());
            if (got <= 0) break;

            if (pos < totalHead) {
                const int64_t copyFrames = std::min<int64_t>(got, totalHead - pos);
                std::memcpy(src->headSamples_.data() + pos * src->channels_, scan.data(),
                    sizeof(float) * static_cast<size_t>(copyFrames) * static_cast<size_t>(src->channels_));
            }

            const int64_t blockStart = pos / SampleBuffer::kPeakBlock;
            const int64_t blockEnd = (pos + got + SampleBuffer::kPeakBlock - 1) / SampleBuffer::kPeakBlock;
            for (int64_t b = blockStart; b < blockEnd && b < nBlocks; ++b) {
                const int64_t f0 = std::max<int64_t>(pos, b * SampleBuffer::kPeakBlock);
                const int64_t f1 = std::min<int64_t>(pos + got, (b + 1) * SampleBuffer::kPeakBlock);
                if (f1 > f0) {
                    float mn = 0.0f, mx = 0.0f, meanSq = 0.0f;
                    float mnL = 0.0f, mxL = 0.0f, meanSqL = 0.0f;
                    float mnR = 0.0f, mxR = 0.0f, meanSqR = 0.0f;
                    SampleBuffer::computeBlockChannelLevels(
                        scan.data() + static_cast<size_t>(f0 - pos) * static_cast<size_t>(src->channels_),
                        src->channels_, f1 - f0, mn, mx, meanSq, wantStereoOut ? &mnL : nullptr,
                        wantStereoOut ? &mxL : nullptr, wantStereoOut ? &meanSqL : nullptr,
                        wantStereoOut ? &mnR : nullptr, wantStereoOut ? &mxR : nullptr,
                        wantStereoOut ? &meanSqR : nullptr);
                    const size_t idx = static_cast<size_t>(b);
                    if (outPeakTable) {
                        (*outPeakTable)[idx * 2] = mn;
                        (*outPeakTable)[idx * 2 + 1] = mx;
                    }
                    if (outRmsTable) (*outRmsTable)[idx] = meanSq;
                    if (wantStereoOut) {
                        if (outPeakTableL) {
                            (*outPeakTableL)[idx * 2] = mnL;
                            (*outPeakTableL)[idx * 2 + 1] = mxL;
                        }
                        if (outPeakTableR) {
                            (*outPeakTableR)[idx * 2] = mnR;
                            (*outPeakTableR)[idx * 2 + 1] = mxR;
                        }
                        if (outRmsTableL) (*outRmsTableL)[idx] = meanSqL;
                        if (outRmsTableR) (*outRmsTableR)[idx] = meanSqR;
                    }
                }
            }
            pos += got;
        }
    } else if (totalHead > 0) {
        src->asyncDec_->seekToFrame(0);
        int64_t pos = 0;
        while (pos < totalHead) {
            const int64_t got =
                src->asyncDec_->readFrames(totalHead - pos, src->headSamples_.data() + pos * src->channels_);
            if (got <= 0) break;
            pos += got;
        }
    }

    size_t cacheFloats = src->headSamples_.capacity() + src->asyncScratch_.capacity() + src->syncScratch_.capacity();
    for (const auto& slot : src->slots_) cacheFloats += slot.data.capacity();
    src->cacheBytes_ = static_cast<int64_t>(cacheFloats * sizeof(float));
    src->scheduler_ = StreamingIoScheduler::shared();
    src->scheduler_->registerSource(src);
    return src;
}

int64_t StreamingAudioSource::memoryBytes() const noexcept {
    return cacheBytes_;
}

bool StreamingAudioSource::isPageResident(int64_t page, bool touch) const noexcept {
    if (page < kHeadPages || page > (frames_ - 1) / kPageFrames) return true;
    const size_t base = static_cast<size_t>(page & (kNumSets - 1)) * kWays;
    for (size_t w = 0; w < kWays; ++w) {
        auto& slot = slots_[base + w];
        if (slot.pageIdx.load(std::memory_order_acquire) != page) continue;
        if (touch) slot.stamp.store(accessStamp_.fetch_add(1, std::memory_order_relaxed), std::memory_order_relaxed);
        return true;
    }
    return false;
}

void StreamingAudioSource::requestPage(int64_t page) const noexcept {
    const size_t set = static_cast<size_t>(page & (kNumSets - 1));
    const size_t start = static_cast<size_t>(page / kNumSets) % kRequestsPerSet;
    std::atomic<int64_t>* free = nullptr;
    for (size_t i = 0; i < kRequestsPerSet; ++i) {
        const size_t lane = (start + i) % kRequestsPerSet;
        auto& request = requests_[lane * kNumSets + set];
        const int64_t pending = request.load(std::memory_order_relaxed);
        if (pending == page) return;
        if (pending == 0 && !free) free = &request;
    }
    // A full or contended mailbox is retried by the next render block.
    int64_t empty = 0;
    if (free && free->compare_exchange_strong(empty, page, std::memory_order_relaxed))
        needsPrefetch_.store(true, std::memory_order_release);
}

bool StreamingAudioSource::hasPendingPrefetch() const noexcept {
    return needsPrefetch_.load(std::memory_order_acquire);
}

StreamingAudioSource::PageSlot* StreamingAudioSource::claimVictimSlot(int64_t page) noexcept {
    const size_t base = static_cast<size_t>(page & (kNumSets - 1)) * kWays;
    unsigned tried = 0;
    while (tried != (1u << kWays) - 1) {
        size_t oldest = kWays;
        uint64_t oldestStamp = 0;
        for (size_t w = 0; w < kWays; ++w) {
            if (tried & (1u << w)) continue;
            auto& slot = slots_[base + w];
            if (slot.access.load(std::memory_order_relaxed) != 0) {
                tried |= 1u << w;
                continue;
            }
            const auto stamp = slot.stamp.load(std::memory_order_relaxed);
            if (oldest == kWays || stamp < oldestStamp) {
                oldest = w;
                oldestStamp = stamp;
            }
        }
        if (oldest == kWays) break;
        auto& slot = slots_[base + oldest];
        uint32_t idle = 0;
        if (slot.access.compare_exchange_strong(idle, PageSlot::kWriting, std::memory_order_acq_rel)) return &slot;
        tried |= 1u << oldest;
    }
    return nullptr;
}

bool StreamingAudioSource::fillPageLocked(IAudioDecoder& dec, int64_t page, bool isAsync) {
    if (page < 0 || page * kPageFrames >= frames_) return false;
    const int64_t totalPages = (frames_ + kPageFrames - 1) / kPageFrames;
    if (page >= totalPages) return false;
    const int64_t startFrame = page * kPageFrames;
    const int64_t want = std::min<int64_t>(kPageFrames, frames_ - startFrame);
    auto& scratch = isAsync ? asyncScratch_ : syncScratch_;
    std::fill(scratch.begin(), scratch.end(), 0.0f);
    if (!dec.seekToFrame(startFrame)) return false;
    int64_t readTotal = 0;
    while (readTotal < want) {
        const int64_t got = dec.readFrames(want - readTotal, scratch.data() + readTotal * channels_);
        if (got <= 0) break;
        readTotal += got;
    }

    auto* slot = claimVictimSlot(page);
    // An offline read (export, bounce) has to return the samples. Parallel renderers can pin
    // every slot of the set for a moment, and a pin lasts two loads while no other writer can
    // run (ioMu_ is held), so wait for one to come free. The prefetch worker gives up instead:
    // live playback asks for the page again on its next block.
    while (!slot && !isAsync) {
        std::this_thread::yield();
        slot = claimVictimSlot(page);
    }
    if (!slot) return false;
    slot->data.swap(scratch);
    slot->stamp.store(accessStamp_.fetch_add(1, std::memory_order_relaxed), std::memory_order_relaxed);
    slot->pageIdx.store(page, std::memory_order_release);
    slot->access.fetch_sub(PageSlot::kWriting, std::memory_order_release);

    pagesFaulted_.fetch_add(1, std::memory_order_relaxed);
    if (isAsync) pagesServedAsync_.fetch_add(1, std::memory_order_relaxed);
    else
        pagesServedSync_.fetch_add(1, std::memory_order_relaxed);
    return true;
}

void StreamingAudioSource::fillPageSync(int64_t page) const {
    std::lock_guard<std::mutex> lk(ioMu_);
    ensurePageLocked(page);
}

bool StreamingAudioSource::ensurePageLocked(int64_t page) const {
    if (isPageResident(page)) return true;
    IAudioDecoder* dec = syncDec_.get();
    if (!dec) {
        syncDec_ = AudioCodecRegistry::instance().openDecoder(path_);
        dec = syncDec_.get();
    }
    // If path_ was unlinked or moved after open (POSIX keeps the inode alive on asyncDec_),
    // reuse asyncDec_ under ioMu_ rather than failing offline reads with silence.
    if (!dec) dec = asyncDec_.get();
    if (!dec) return false;
    auto* mut = const_cast<StreamingAudioSource*>(this);
    return mut->fillPageLocked(*dec, page, false);
}

bool StreamingAudioSource::servicePrefetchStep() {
    std::lock_guard<std::mutex> lk(ioMu_);
    if (!needsPrefetch_.exchange(false, std::memory_order_acquire) || !asyncDec_) return false;

    int32_t attempts = 0;
    bool filled = false;
    for (size_t scanned = 0; scanned < requests_.size(); ++scanned) {
        auto& request = requests_[nextRequest_];
        nextRequest_ = (nextRequest_ + 1) % requests_.size();
        const int64_t page = request.load(std::memory_order_relaxed);
        if (page == 0) continue;
        const bool missing = !isPageResident(page);
        if (missing) filled |= fillPageLocked(*asyncDec_, page, true);
        request.store(0, std::memory_order_relaxed);
        if (!missing) continue;
        if (++attempts == 4) {
            needsPrefetch_.store(true, std::memory_order_release);
            break;
        }
    }
    return filled;
}

bool StreamingAudioSource::PageSlot::tryRead(
    int64_t page, size_t offset, size_t rightOffset, float& l, float& r) const noexcept {
    static_assert(std::atomic<uint32_t>::is_always_lock_free);
    if (pageIdx.load(std::memory_order_relaxed) != page) return false;

    // A writer claims only an unpinned slot. Readers that arrive during a write
    // release their pin without touching PCM. The writer clears only its own bit.
    const auto previous = access.fetch_add(1, std::memory_order_acquire);
    const bool ready = (previous & kWriting) == 0 && pageIdx.load(std::memory_order_relaxed) == page;
    if (ready) {
        l = data[offset];
        r = data[rightOffset];
    }
    access.fetch_sub(1, std::memory_order_release);
    return ready;
}

bool StreamingAudioSource::findSlotLockFree(
    int64_t page, int32_t& slotHint, int64_t inPage, float& l, float& r) const noexcept {
    const int32_t ch = channels_;
    if (inPage < 0 || inPage >= kPageFrames || ch <= 0) return false;
    const size_t off = static_cast<size_t>(inPage) * static_cast<size_t>(ch);
    const size_t right = off + (ch >= 2 ? 1 : 0);
    if (slotHint >= 0 && slotHint < kRingPages && slots_[static_cast<size_t>(slotHint)].tryRead(page, off, right, l, r))
        return true;

    const int32_t base = static_cast<int32_t>(page & (kNumSets - 1)) * kWays;
    for (int32_t idx = base; idx < base + kWays; ++idx) {
        if (idx != slotHint && slots_[static_cast<size_t>(idx)].tryRead(page, off, right, l, r)) {
            slotHint = idx;
            return true;
        }
    }
    return false;
}

bool StreamingAudioSource::findSlotExactCh(int64_t page, int64_t inPage, int32_t ch, float& outVal) const noexcept {
    if (inPage < 0 || inPage >= kPageFrames || ch < 0 || ch >= channels_) return false;
    const size_t off = static_cast<size_t>(inPage) * static_cast<size_t>(channels_) + static_cast<size_t>(ch);
    const size_t base = static_cast<size_t>(page & (kNumSets - 1)) * kWays;
    float unused = 0.0f;
    for (size_t w = 0; w < kWays; ++w) {
        if (slots_[base + w].tryRead(page, off, off, outVal, unused)) return true;
    }
    return false;
}

float StreamingAudioSource::at(int64_t frame, int32_t ch) const noexcept {
    if (frame < 0 || frame >= frames_ || ch < 0 || ch >= channels_) return 0.0f;
    if (frame < headFrames_) {
        return headSamples_[static_cast<size_t>(frame) * static_cast<size_t>(channels_) + static_cast<size_t>(ch)];
    }
    const int64_t page = frame / kPageFrames;
    const int64_t inPage = frame - page * kPageFrames;
    float val = 0.0f;
    if (findSlotExactCh(page, inPage, ch, val)) return val;
    if (!playbackActive_.load(std::memory_order_relaxed)) {
        std::lock_guard<std::mutex> lk(ioMu_);
        if (ensurePageLocked(page) && findSlotExactCh(page, inPage, ch, val)) return val;
    } else {
        requestPage(page);
        rtUnderruns_.fetch_add(1, std::memory_order_relaxed);
    }
    return 0.0f;
}

void StreamingAudioSource::readStereo(int64_t frame, float& l, float& r) const noexcept {
    int32_t hint = -1;
    readStereoHinted(frame, hint, !playbackActive_.load(std::memory_order_relaxed), l, r);
}

void StreamingAudioSource::readStereoHinted(
    int64_t frame, int32_t& slotHint, bool allowSyncFill, float& l, float& r) const noexcept {
    if (frame < 0 || frame >= frames_ || channels_ <= 0) {
        l = 0.0f;
        r = 0.0f;
        return;
    }
    if (frame < headFrames_) {
        const size_t base = static_cast<size_t>(frame) * static_cast<size_t>(channels_);
        l = headSamples_[base];
        r = channels_ >= 2 ? headSamples_[base + 1] : l;
        return;
    }
    const int64_t page = frame / kPageFrames;
    const int64_t inPage = frame - page * kPageFrames;
    if (findSlotLockFree(page, slotHint, inPage, l, r)) return;
    if (allowSyncFill) {
        std::lock_guard<std::mutex> lk(ioMu_);
        if (ensurePageLocked(page) && findSlotLockFree(page, slotHint, inPage, l, r)) return;
    } else {
        requestPage(page);
        rtUnderruns_.fetch_add(1, std::memory_order_relaxed);
    }
    l = 0.0f;
    r = 0.0f;
}

void StreamingAudioSource::preparePlaybackWindow(
    int64_t minFrame, int64_t maxFrame, bool reverse, bool allowSyncFill) const noexcept {
    if (frames_ <= 0) return;
    minFrame = std::clamp<int64_t>(minFrame, 0, frames_ - 1);
    maxFrame = std::clamp<int64_t>(maxFrame, 0, frames_ - 1);
    if (minFrame > maxFrame) std::swap(minFrame, maxFrame);
    const int64_t p0 = minFrame / kPageFrames;
    const int64_t p1 = maxFrame / kPageFrames;
    for (int64_t page = std::max<int64_t>(p0, kHeadPages); page <= p1; ++page) {
        if (isPageResident(page, true)) continue;
        if (allowSyncFill) fillPageSync(page);
        else
            requestPage(page);
    }
    if (allowSyncFill) return;

    const int64_t first = reverse ? std::max<int64_t>(kHeadPages, p0 - 4) : std::max<int64_t>(kHeadPages, p1 + 1);
    const int64_t last = reverse ? p0 - 1 : std::min((frames_ - 1) / kPageFrames, p1 + 6);
    for (int64_t page = first; page <= last; ++page) {
        if (!isPageResident(page)) requestPage(page);
    }
}

void StreamingAudioSource::primeAround(int64_t frame, bool reverse) const {
    if (frames_ <= 0) return;
    frame = std::clamp<int64_t>(frame, 0, frames_ - 1);
    const int64_t focus = frame / kPageFrames;
    const int64_t pLo = std::max<int64_t>(kHeadPages, reverse ? focus - 2 : focus);
    const int64_t pHi = std::min((frames_ - 1) / kPageFrames, reverse ? focus : focus + 2);
    for (int64_t p = pLo; p <= pHi; ++p)
        if (!isPageResident(p, true)) fillPageSync(p);
    preparePlaybackWindow(frame, frame, reverse, false);
    if (scheduler_) scheduler_->wake();
}

std::unique_ptr<IAudioDecoder> StreamingAudioSource::openCopyDecoder() const {
    if (fileId_[1] == 0 || fileIdentity(path_) != fileId_) return nullptr;
    auto decoder = AudioCodecRegistry::instance().openDecoder(path_);
    if (!decoder || fileIdentity(path_) != fileId_) return nullptr;
    const auto info = decoder->info();
    if (info.channels != channels_ || info.totalFrames != frames_ || info.sampleRate != sampleRate_) return nullptr;
    return decoder;
}

int64_t StreamingAudioSource::readFramesAt(int64_t start, float* out, int64_t frames) const {
    if (!out || start < 0 || start >= frames_ || frames <= 0) return 0;
    // Keep reading the original file even if its path was removed or reused.
    std::lock_guard<std::mutex> lk(ioMu_);
    if (!asyncDec_ || !asyncDec_->seekToFrame(start)) return 0;
    return asyncDec_->readFrames(std::min(frames, frames_ - start), out);
}

int64_t StreamingAudioSource::readAllInterleaved(float* out, int64_t capFloats) const {
    const int64_t total = frames_ * static_cast<int64_t>(channels_);
    if (!out || capFloats <= 0) return total;

    const int64_t wantFrames = std::min<int64_t>(frames_, capFloats / std::max<int32_t>(1, channels_));
    auto readFrom = [&](IAudioDecoder& dec) -> int64_t {
        if (!dec.seekToFrame(0)) return 0;
        int64_t done = 0;
        while (done < wantFrames) {
            const int64_t chunk = std::min<int64_t>(16384, wantFrames - done);
            const int64_t got = dec.readFrames(chunk, out + done * channels_);
            if (got <= 0) break;
            done += got;
        }
        return done * static_cast<int64_t>(channels_);
    };

    if (auto dec = AudioCodecRegistry::instance().openDecoder(path_)) { return readFrom(*dec); }
    // Fallback when path_ was unlinked or moved while asyncDec_ still holds an open handle.
    std::lock_guard<std::mutex> lk(ioMu_);
    return asyncDec_ ? readFrom(*asyncDec_) : 0;
}

// Reads through a decoder of its own: during playback at() gives silence for pages that are not
// resident, and an offline analysis would miss that audio without an error (#1566).
int64_t StreamingAudioSource::readMono(int64_t first, int64_t count, float* out) const {
    if (!out || first < 0 || first >= frames_ || channels_ <= 0) return 0;
    const int64_t want = std::min(count, frames_ - first);
    constexpr int64_t kChunkFrames = 16384;
    std::vector<float> chunk(static_cast<size_t>(kChunkFrames * channels_));
    auto readFrom = [&](IAudioDecoder& dec) -> int64_t {
        // The file may have been replaced since it was loaded.
        if (dec.info().channels != channels_ || !dec.seekToFrame(first)) return 0;
        int64_t done = 0;
        while (done < want) {
            const int64_t got = dec.readFrames(std::min(kChunkFrames, want - done), chunk.data());
            if (got <= 0) break;
            const float* p = chunk.data();
            for (int64_t i = 0; i < got; ++i, p += channels_) {
                float acc = 0.0f;
                for (int32_t ch = 0; ch < channels_; ++ch) acc += p[ch];
                out[done + i] = acc / static_cast<float>(channels_);
            }
            done += got;
        }
        return done;
    };

    if (auto dec = AudioCodecRegistry::instance().openDecoder(path_)) return readFrom(*dec);
    // Same fallback as readAllInterleaved: the path is gone, the open handle still reads.
    std::lock_guard<std::mutex> lk(ioMu_);
    return asyncDec_ ? readFrom(*asyncDec_) : 0;
}

StreamRuntimeStats StreamingAudioSource::runtimeStats() const noexcept {
    StreamRuntimeStats st;
    st.cacheBytes = memoryBytes();
    st.pagesFaulted = pagesFaulted_.load(std::memory_order_relaxed);
    st.pagesServedAsync = pagesServedAsync_.load(std::memory_order_relaxed);
    st.pagesServedSync = pagesServedSync_.load(std::memory_order_relaxed);
    st.rtUnderruns = rtUnderruns_.load(std::memory_order_relaxed);
    return st;
}

void StreamingAudioSource::setPlaybackActive(bool active) const noexcept {
    const bool wasActive = playbackActive_.exchange(active, std::memory_order_acq_rel);
    if (active && !wasActive && scheduler_) scheduler_->wake();
}

} // namespace nota::media
