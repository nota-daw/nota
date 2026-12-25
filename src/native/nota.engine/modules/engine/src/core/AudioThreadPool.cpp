// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// AudioThreadPool implementation. Thread management and the worker
// spin-then-park loop live here; dispatch() is a header
// template (type-erased via a non-owning trampoline — no std::function,
// no allocation on the audio path).

#include "core/AudioThreadPool.h"

#include "core/EnginePrelude.h"
#include "nota/dsp/rt/RenderExecutor.h"
#include "nota/dsp/rt/RtAttributes.h"

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cstdint>
#include <limits>
#include <thread>

#if defined(_WIN32)
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h> // IWYU pragma: keep
#include <handleapi.h>
#include <minwindef.h>
#include <processthreadsapi.h>
#include <winnt.h>
#elif defined(__APPLE__)
#include <cstddef>
#include <mach/kern_return.h>
#include <mach/mach.h>
#include <mach/mach_time.h>
#include <mach/message.h>
#include <mach/port.h>
#include <mach/thread_act.h>
#include <mach/thread_info.h>
#include <mach/thread_policy.h>
#include <os/object.h>
#include <os/workgroup.h>
#include <pthread.h>
#include <pthread/qos.h>
#include <sys/sysctl.h>

#include <mutex>
#include <vector>
#else
#include <pthread.h>
#include <time.h>
#endif

namespace nota::detail {

int AudioThreadPool::defaultWorkers() {
    int hw = static_cast<int>(std::thread::hardware_concurrency());
#if defined(__APPLE__)
    // Performance cores only: a job split onto efficiency cores waits for its
    // slowest part, and the same work costs those cores more CPU time.
    int perf = 0;
    size_t size = sizeof perf;
    if (sysctlbyname("hw.perflevel0.physicalcpu", &perf, &size, nullptr, 0) == 0 && perf > 0) hw = std::min(hw, perf);
#endif
    if (hw <= 2) return 0;       // tiny machines: render inline
    return std::min(hw - 1, 16); // cap: past this the fork-join overhead wins
}

AudioThreadPool::AudioThreadPool(int workers) {
    int w = workers < 0 ? defaultWorkers() : workers;
    w = std::clamp(w, 0, 64);
    for (int i = 0; i < w; ++i) workers_.emplace_back([this, i] { workerLoop(i); });
}

AudioThreadPool::~AudioThreadPool() {
    stop_.store(true, std::memory_order_seq_cst);
    epoch_.fetch_add(1, std::memory_order_seq_cst);
    wake_.fetch_add(1, std::memory_order_release); // wake parked workers so they observe stop_
    wake_.notify_all();
    for (auto& t : workers_)
        if (t.joinable()) t.join();
}

namespace {

constexpr double unavailable = std::numeric_limits<double>::quiet_NaN();

#if defined(_WIN32)
double threadSeconds(HANDLE thread) {
    FILETIME created, exited, kernel, user;
    if (!GetThreadTimes(thread, &created, &exited, &kernel, &user)) return unavailable;
    auto ticks = [](const FILETIME& f) { return (static_cast<uint64_t>(f.dwHighDateTime) << 32) | f.dwLowDateTime; };
    return static_cast<double>(ticks(kernel) + ticks(user)) * 1e-7; // 100 ns units
}

double callbackSeconds(int64_t token) {
    HANDLE thread = OpenThread(THREAD_QUERY_LIMITED_INFORMATION, FALSE, static_cast<DWORD>(token));
    if (!thread) return unavailable;
    const double seconds = threadSeconds(thread);
    CloseHandle(thread);
    return seconds;
}
#elif defined(__APPLE__)
double callbackSeconds(int64_t token) {
    thread_basic_info_data_t info;
    mach_msg_type_number_t count = THREAD_BASIC_INFO_COUNT;
    if (thread_info(static_cast<mach_port_t>(token), THREAD_BASIC_INFO, reinterpret_cast<thread_info_t>(&info),
            &count) != KERN_SUCCESS)
        return unavailable;
    return info.user_time.seconds + info.user_time.microseconds * 1e-6 + info.system_time.seconds +
           info.system_time.microseconds * 1e-6;
}

double threadSeconds(pthread_t thread) {
    return callbackSeconds(pthread_mach_thread_np(thread));
}
#else
double callbackSeconds(int64_t token) {
    timespec ts{};
    if (clock_gettime(static_cast<clockid_t>(token), &ts) != 0) return unavailable;
    return static_cast<double>(ts.tv_sec) + static_cast<double>(ts.tv_nsec) * 1e-9;
}

double threadSeconds(pthread_t thread) {
    clockid_t clock;
    return pthread_getcpuclockid(thread, &clock) == 0 ? callbackSeconds(clock) : unavailable;
}
#endif

} // namespace

int64_t AudioThreadPool::currentThreadToken() noexcept {
#if defined(_WIN32)
    return GetCurrentThreadId();
#elif defined(__APPLE__)
    return pthread_mach_thread_np(pthread_self());
#else
    // A clock ID remains safe to query after a driver retires its thread, unlike a pthread_t.
    clockid_t clock;
    return pthread_getcpuclockid(pthread_self(), &clock) == 0 ? clock : 0;
#endif
}

int AudioThreadPool::readThreadCpuSeconds(int64_t callback, double* seconds, int capacity) {
    if (!seconds || capacity < workerCount() + 1) return 0;
    seconds[0] = callback ? callbackSeconds(callback) : unavailable;
    int n = 1;
    for (auto& t : workers_) seconds[n++] = threadSeconds(t.native_handle());
    return n;
}

double AudioThreadPool::workersCpuSeconds() {
    double total = 0.0;
    for (auto& t : workers_) {
        const double seconds = threadSeconds(t.native_handle());
        if (seconds >= 0.0) total += seconds;
    }
    return total;
}

// Block until wake_ moves, unless a job (or stop) arrived since `seen`.
void AudioThreadPool::park(uint64_t seen) {
    const WakeWord w = wake_.load(std::memory_order_acquire);
    sleepers_.fetch_add(1, std::memory_order_seq_cst);
    if (epoch_.load(std::memory_order_seq_cst) == seen && !stop_.load(std::memory_order_seq_cst))
        wake_.wait(w, std::memory_order_acquire);
    sleepers_.fetch_sub(1, std::memory_order_relaxed);
}

bool AudioThreadPool::tryRunSub(int32_t count, dsp::RenderExecutorHost::RunFn fn, void* ctx) noexcept {
    if (count <= 1 || workers_.empty()) return false;
    uint64_t s = subState_.load(std::memory_order_acquire);
    if ((s & (kSubPublishBit | kSubActiveBit | kSubRefMask)) != 0) return false;
    const uint64_t nextGen = ((s >> kSubGenShift) + 1u) & 0x7FFFFFFFull;
    const uint64_t pubState = (nextGen << kSubGenShift) | kSubPublishBit;
    if (!subState_.compare_exchange_strong(s, pubState, std::memory_order_acq_rel, std::memory_order_relaxed))
        return false;

    subSlot_.fn = fn;
    subSlot_.ctx = ctx;
    subSlot_.total = count;
    subSlot_.nextIdx.store(0, std::memory_order_relaxed);
    subSlot_.done.store(0, std::memory_order_relaxed);
    subState_.store((nextGen << kSubGenShift) | kSubActiveBit, std::memory_order_release);

    for (;;) {
        const int32_t idx = subSlot_.nextIdx.fetch_add(1, std::memory_order_relaxed);
        if (idx >= count) break;
        fn(ctx, idx);
        subSlot_.done.fetch_add(1, std::memory_order_release);
    }

    subState_.fetch_and(~kSubActiveBit, std::memory_order_acq_rel);
    while ((subState_.load(std::memory_order_acquire) & kSubRefMask) != 0 ||
           subSlot_.done.load(std::memory_order_acquire) < count) {
        NOTA_CPU_PAUSE();
    }
    return true;
}

bool AudioThreadPool::tryHelpSubTask() noexcept {
    uint64_t s = subState_.load(std::memory_order_acquire);
    if ((s & kSubActiveBit) == 0) return false;
    while ((s & kSubActiveBit) != 0) {
        if (subState_.compare_exchange_weak(s, s + 1, std::memory_order_acquire, std::memory_order_relaxed)) {
            const auto fn = subSlot_.fn;
            void* const ctx = subSlot_.ctx;
            const int32_t total = subSlot_.total;
            for (;;) {
                const int32_t idx = subSlot_.nextIdx.fetch_add(1, std::memory_order_relaxed);
                if (idx >= total) break;
                fn(ctx, idx);
                subSlot_.done.fetch_add(1, std::memory_order_release);
            }
            subState_.fetch_sub(1, std::memory_order_release);
            return true;
        }
    }
    return false;
}

void AudioThreadPool::setWorkgroup(void* osWorkgroup, double periodNs) {
#if defined(__APPLE__)
    if (osWorkgroup != nullptr) {
        // Workers leave the old workgroup only when they next wake, so every one handed in
        // stays retained (one per device start).
        static std::mutex mx;
        static std::vector<void*> kept;
        const std::lock_guard<std::mutex> lock(mx);
        if (std::find(kept.begin(), kept.end(), osWorkgroup) == kept.end()) {
            if (__builtin_available(macOS 11.0, *)) os_retain(static_cast<os_workgroup_t>(osWorkgroup));
            kept.push_back(osWorkgroup);
        }
    }
    workgroupPeriodNs_.store(periodNs, std::memory_order_relaxed);
    workgroup_.store(osWorkgroup, std::memory_order_relaxed);
    workgroupGen_.fetch_add(1, std::memory_order_release);
    // Parked workers follow on their next job; nothing to wake them for.
#else
    (void)osWorkgroup;
    (void)periodNs;
#endif
}

// Worker thread: catch up with setWorkgroup. `joined` is the workgroup this thread is in
// (null for none) and `token` its join token (os_workgroup_join_token_s storage).
void AudioThreadPool::followWorkgroup(uint32_t& seenGen, void*& joined, void* token) {
#if defined(__APPLE__)
    const uint32_t gen = workgroupGen_.load(std::memory_order_acquire);
    if (gen == seenGen) return;
    seenGen = gen;
    if (__builtin_available(macOS 11.0, *)) {
        auto* tok = static_cast<os_workgroup_join_token_s*>(token);
        if (joined) {
            os_workgroup_leave(static_cast<os_workgroup_t>(joined), tok);
            joined = nullptr;
        }
        void* wg = workgroup_.load(std::memory_order_relaxed);
        const double periodNs = workgroupPeriodNs_.load(std::memory_order_relaxed);
        if (wg == nullptr || !(periodNs > 0.0)) { // no device: back to an ordinary thread
            thread_standard_policy_data_t std{};
            thread_policy_set(pthread_mach_thread_np(pthread_self()), THREAD_STANDARD_POLICY,
                reinterpret_cast<thread_policy_t>(&std), THREAD_STANDARD_POLICY_COUNT);
            pthread_set_qos_class_self_np(QOS_CLASS_USER_INTERACTIVE, 0);
            return;
        }
        // A real-time thread for the device's period first: an audio workgroup takes those.
        mach_timebase_info_data_t tb;
        mach_timebase_info(&tb);
        const double toAbs = static_cast<double>(tb.denom) / static_cast<double>(tb.numer);
        thread_time_constraint_policy_data_t pol;
        pol.period = static_cast<uint32_t>(periodNs * toAbs);
        pol.computation = static_cast<uint32_t>(periodNs * 0.5 * toAbs);
        pol.constraint = static_cast<uint32_t>(periodNs * toAbs);
        pol.preemptible = 1;
        thread_policy_set(pthread_mach_thread_np(pthread_self()), THREAD_TIME_CONSTRAINT_POLICY,
            reinterpret_cast<thread_policy_t>(&pol), THREAD_TIME_CONSTRAINT_POLICY_COUNT);
        if (os_workgroup_join(static_cast<os_workgroup_t>(wg), tok) == 0) joined = wg;
    }
#else
    (void)seenGen;
    (void)joined;
    (void)token;
#endif
}

void AudioThreadPool::workerLoop(int id) {
    // Pause-spins before parking, plus the linger dispatch() picked from the
    // gap between jobs. With a live device the next job is a buffer period
    // away, and a fixed longer spin (measured: 20, 50, 100 us) only burned CPU
    // there; offline renders get the linger instead.
    using Clock = std::chrono::steady_clock;
    constexpr int kSpinPauses = 64;
    ScopedNoDenormals ftz; // whole thread lifetime: FTZ + DAZ
#if defined(__APPLE__)
    pthread_set_qos_class_self_np(QOS_CLASS_USER_INTERACTIVE, 0);
#endif
    uint64_t seen = 0;
    int spins = 0;
    Clock::time_point idleSince{};
    uint32_t wgSeen = 0;
    void* wgJoined = nullptr;
#if defined(__APPLE__)
    os_workgroup_join_token_s wgToken{};
#else
    int wgToken = 0;
#endif
    struct LeaveOnExit { // a joined thread must leave before it ends
        void*& wg;
        void* token;
        ~LeaveOnExit() {
#if defined(__APPLE__)
            if (wg)
                if (__builtin_available(macOS 11.0, *))
                    os_workgroup_leave(static_cast<os_workgroup_t>(wg), static_cast<os_workgroup_join_token_s*>(token));
#endif
        }
    } leaveOnExit{wgJoined, &wgToken};
    const dsp::RenderExecutorHost host = executorHost();
    const dsp::RenderExecutor::ScopedHost workerExecScope(&host, false);
    const AudioThreadPool* const prevPool = tTopDispatchPool_;
    tTopDispatchPool_ = this;
    for (;;) {
        const uint64_t e = epoch_.load(std::memory_order_acquire);
        if (e == seen) { // idle: brief pause-spin, then park on the futex word
            if (stop_.load(std::memory_order_relaxed)) {
                tTopDispatchPool_ = prevPool;
                return;
            }
            if (hasSubTask() && tryHelpSubTask()) {
                spins = 0;
                continue;
            }
            if (spins < kSpinPauses) {
                ++spins;
                NOTA_CPU_PAUSE();
                continue;
            }
            if (const int64_t ns = lingerNs_.load(std::memory_order_relaxed); ns > 0) {
                if (spins == kSpinPauses) idleSince = Clock::now();
                ++spins;
                // Sample the monotonic clock every 16 pauses instead of every spin iteration.
                if (((spins - kSpinPauses) & 15) != 0 || Clock::now() - idleSince < std::chrono::nanoseconds(ns)) {
                    NOTA_CPU_PAUSE();
                    continue;
                }
            }
            park(seen);
            spins = 0;
            continue;
        }
        seen = e;
        if (stop_.load(std::memory_order_relaxed)) {
            tTopDispatchPool_ = prevPool;
            return;
        }
        followWorkgroup(wgSeen, wgJoined, &wgToken); // one relaxed load unless the device changed
        // Same check-then-CAS claim loop as the caller (see header
        // comment): overshoot probes never consume, so a lagging probe
        // can never eat the next job's head tickets.
        uint64_t subGen = 0;
        for (;;) {
            const uint64_t t = claimed_.load(std::memory_order_relaxed);
            const uint64_t lg = epoch_.load(std::memory_order_acquire);
            if (stop_.load(std::memory_order_relaxed)) {
                dsp::RenderExecutor::setCurrentAllowed(false);
                tTopDispatchPool_ = prevPool;
                return;
            }
            // Snapshot the slot, then prove it is generation lg's: the slot is rewritten
            // only for generation lg + kSlots, published once epoch_ has passed lg, and
            // a field read from that rewrite makes the re-load below see the newer epoch.
            const JobSlot& s = slots_[lg & (kSlots - 1)];
            const uint64_t base = s.base.load(std::memory_order_relaxed);
            const int n = s.n.load(std::memory_order_relaxed);
            const JobCall call = s.call.load(std::memory_order_relaxed);
            void* const ctx = s.ctx.load(std::memory_order_relaxed);
            const bool allowSub = s.allowSub.load(std::memory_order_relaxed);
            std::atomic_thread_fence(std::memory_order_acquire);
            if (epoch_.load(std::memory_order_relaxed) != lg) continue; // moved on: re-read
            if (t - base >= static_cast<uint64_t>(n)) break;            // stable: truly beyond
            if (subGen != lg) {
                dsp::RenderExecutor::setCurrentAllowed(allowSub);
                subGen = lg;
            }
            uint64_t expect = t;
            if (claimed_.compare_exchange_weak(expect, t + 1, std::memory_order_relaxed)) {
                // The CAS proved no ticket was claimed since t, so job lg is still live.
                call(ctx, id, static_cast<int>(t - base));
                done_.fetch_add(1, std::memory_order_release); // publishes this task's writes
            }
        }
        if (subGen != 0) dsp::RenderExecutor::setCurrentAllowed(false);
        spins = 0;
    }
}

} // namespace nota::detail
