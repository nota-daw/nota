// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/PluginDescriptor.h"
#include "hosting/PluginLoader.h"

#include "nota/core/ConfigFile.h"
#include "nota/core/Utf8Path.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <algorithm>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <deque>
#include <filesystem>
#include <memory>
#include <mutex>
#include <sstream>
#include <string>
#include <system_error>
#include <thread>
#include <utility>
#include <vector>

namespace nota::plugins::detail {
namespace {

using Clock = std::chrono::steady_clock;

double secondsSince(Clock::time_point t) {
    return t == Clock::time_point{} ? 0.0 : std::chrono::duration<double>(Clock::now() - t).count();
}

const std::string& idOf(const plugins::PluginDescriptor& d) {
    return d.identifier;
}

void logLoad(const plugins::PluginDescriptor& d, const char* step, double secs, const std::string& what) {
    std::fprintf(stderr, "[nota plugin] '%s' (%s, %s): %s after %.1f s in %s\n", d.name.c_str(), d.formatName.c_str(),
        d.fileOrIdentifier.c_str(), what.c_str(), secs, step);
}

std::string trimAscii(std::string s) {
    while (!s.empty() && (s.front() == ' ' || s.front() == '\t' || s.front() == '\r' || s.front() == '\n'))
        s.erase(s.begin());
    while (!s.empty() && (s.back() == ' ' || s.back() == '\t' || s.back() == '\r' || s.back() == '\n')) s.pop_back();
    return s;
}

std::string guardFile(const char* name) {
    std::string dir = core::cfgfile::dataDir();
#if defined(__APPLE__)
    if (dir.empty()) {
        if (const char* home = std::getenv("HOME"); home != nullptr && *home != '\0') {
            dir = core::pathToUtf8(core::utf8ToPath(home) / "Library" / "Application Support" / "Nota");
        }
    }
#elif defined(_WIN32)
    if (dir.empty()) {
        if (const wchar_t* appData = ::_wgetenv(L"APPDATA"); appData != nullptr && *appData != L'\0') {
            dir = core::pathToUtf8(std::filesystem::path(appData) / L"Nota");
        }
    }
#else
    if (dir.empty()) {
        if (const char* xdg = std::getenv("XDG_DATA_HOME"); xdg != nullptr && *xdg != '\0') {
            dir = core::pathToUtf8(core::utf8ToPath(xdg) / "nota");
        } else if (const char* home = std::getenv("HOME"); home != nullptr && *home != '\0') {
            dir = core::pathToUtf8(core::utf8ToPath(home) / ".local" / "share" / "nota");
        }
    }
#endif
    if (dir.empty()) return {};
    const auto dirPath = core::utf8ToPath(dir);
    std::error_code ec;
    std::filesystem::create_directories(dirPath, ec);
    return core::pathToUtf8(dirPath / name);
}

constexpr const char* kLoadingFile = "plugin-loading.txt";
constexpr const char* kFrozeFile = "plugins-froze-nota.txt";

std::string reasonText(LoadReason r, const std::string& arg) {
    switch (r) {
    case LoadReason::WaitingFor: return "waiting for " + arg;
    case LoadReason::NotResponding: return "not responding";
    case LoadReason::GaveUp: return "given up: it stopped responding while loading";
    case LoadReason::RestartRequired: return "a load that never returned blocks loading until a restart";
    case LoadReason::FrozeNota: return "it was loading when Nota last ended; held back";
    case LoadReason::Failed: return arg.empty() ? "it failed to load" : "it failed to load: " + arg;
    case LoadReason::Removed: return "it left the project while it loaded";
    case LoadReason::NotInstalled: return "it isn't installed";
    case LoadReason::None: break;
    }
    return {};
}

} // namespace

struct PluginLoader::WorkerState {
    std::mutex mx;
    std::condition_variable cv;
    std::condition_variable exitCv;
    std::deque<std::shared_ptr<LoadTicket>> queue;
    std::shared_ptr<LoadTicket> current;
    Clock::time_point currentStarted{};
    std::vector<std::shared_ptr<LoadTicket>> loaded;
    bool finishing = false;
    bool stuck = false;
    bool stop = false;
    bool exited = false;
};

PluginLoader& PluginLoader::instance() {
    static PluginLoader loader;
    return loader;
}

PluginLoader::PluginLoader() : state_(std::make_shared<WorkerState>()) {
    readLeftoverRecord();
    thread_ = std::thread(&PluginLoader::run, state_);
}

PluginLoader::~PluginLoader() {
    {
        const std::lock_guard<std::mutex> lock(state_->mx);
        state_->stop = true;
    }
    state_->cv.notify_all();
    bool canJoin = false;
    {
        std::unique_lock<std::mutex> lock(state_->mx);
        if (!state_->stuck) {
            constexpr auto kShutdownWait = std::chrono::milliseconds(2000);
            state_->exitCv.wait_for(lock, kShutdownWait, [this] { return state_->exited; });
        }
        canJoin = state_->exited;
    }
    if (thread_.joinable()) {
        if (canJoin) thread_.join();
        else
            thread_.detach();
    }
}

std::chrono::milliseconds PluginLoader::timeout() {
    if (const char* env = std::getenv("NOTA_PLUGIN_LOAD_TIMEOUT_MS"); env != nullptr && *env != '\0') {
        const long ms = std::strtol(env, nullptr, 10);
        if (ms > 0) return std::chrono::milliseconds(ms);
    }
    return std::chrono::seconds(30);
}

std::shared_ptr<LoadTicket> PluginLoader::request(
    const plugins::PluginDescriptor& desc, PluginHostBackendRegistry& registry, LoadTicket::Finish finish) {
    auto t = std::make_shared<LoadTicket>(desc, &registry, std::move(finish));
    active_.push_back(t);
    if (isMissing(desc)) {
        fail(*t, LoadReason::NotInstalled);
        return t;
    }
    if (autoloadScope_ > 0 && frozen(idOf(desc))) {
        fail(*t, LoadReason::FrozeNota);
        return t;
    }
    // The next service() hands it to the worker: a plug-in made on a track that is off is held
    // before then, so not even its binary is loaded (specs/153). Behind a load that never came
    // back there is nothing to wait for.
    t->started_ = Clock::now();
    if (workerStuck()) fail(*t, LoadReason::RestartRequired);
    return t;
}

void PluginLoader::enqueueUnlessStuck(const std::shared_ptr<LoadTicket>& t) {
    if (workerStuck()) fail(*t, LoadReason::RestartRequired);
    else
        enqueue(t);
}

bool PluginLoader::workerStuck() const {
    const std::lock_guard<std::mutex> lock(state_->mx);
    return state_->stuck;
}

void PluginLoader::hold(const std::shared_ptr<LoadTicket>& t) {
    if (!t || t->state_ == LoadState::Failed || t->state_ == LoadState::Unloaded) return;
    std::vector<std::shared_ptr<LoadTicket>> behind;
    {
        const std::lock_guard<std::mutex> lock(state_->mx);
        t->gaveUp_ = true;
        state_->queue.erase(std::remove(state_->queue.begin(), state_->queue.end(), t), state_->queue.end());
        state_->loaded.erase(std::remove(state_->loaded.begin(), state_->loaded.end(), t), state_->loaded.end());
        if (state_->current == t) behind = poisonLocked();
    }
    state_->cv.notify_one();
    t->state_ = LoadState::Unloaded;
    t->reason_ = LoadReason::None;
    t->reasonArg_.clear();
    for (auto& q : behind) fail(*q, LoadReason::RestartRequired);
}

void PluginLoader::resume(const std::shared_ptr<LoadTicket>& t) {
    if (t && t->state_ == LoadState::Unloaded && t->finish) enqueueUnlessStuck(t);
}

void PluginLoader::enqueue(const std::shared_ptr<LoadTicket>& t) {
    if (t->registry && !isMissing(t->desc)) {
        if (const auto backend = t->registry->findForPlugin(t->desc)) backend->prepareOnMainThread();
    }
    t->state_ = LoadState::Waiting;
    t->reason_ = LoadReason::None;
    t->reasonArg_.clear();
    t->started_ = Clock::now();
    t->deadline_ = {};
    {
        const std::lock_guard<std::mutex> lock(state_->mx);
        t->cancelled_ = false;
        t->gaveUp_ = false;
        t->binaryDone_ = false;
        t->binaryError_.clear();
        ++t->attempt_;
        state_->queue.push_back(t);
    }
    state_->cv.notify_one();
}

void PluginLoader::run(std::shared_ptr<WorkerState> state) {
    struct ExitGuard {
        const std::shared_ptr<WorkerState>& s;
        ~ExitGuard() {
            {
                const std::lock_guard<std::mutex> lock(s->mx);
                s->exited = true;
            }
            s->exitCv.notify_all();
        }
    } const exitGuard{state};

    for (;;) {
        std::shared_ptr<LoadTicket> t;
        uint32_t attempt = 0;
        {
            std::unique_lock<std::mutex> lock(state->mx);
            state->cv.wait(lock, [&state] {
                return state->stop || (!state->queue.empty() && state->loaded.empty() && !state->finishing);
            });
            if (state->stop) break;
            t = state->queue.front();
            state->queue.pop_front();
            attempt = t->attempt_;
            state->current = t;
            state->currentStarted = Clock::now();
        }
        const auto t0 = Clock::now();
        std::string err;
        bool ok = true;
        if (t->registry != nullptr) {
            if (auto backend = t->registry->findForPlugin(t->desc)) { ok = backend->preloadBinary(t->desc, err); }
        }
        const double secs = secondsSince(t0);
        if (!ok) {
            logLoad(t->desc, "the binary load", secs, "binary preload failed (" + err + "); the main thread will try");
        } else if (secs > 2.0) {
            logLoad(t->desc, "the binary load", secs, "binary loaded");
        }
        const std::lock_guard<std::mutex> lock(state->mx);
        state->current.reset();
        state->stuck = false;
        if (!state->stop && !t->cancelled_ && !t->gaveUp_ && t->attempt_ == attempt) {
            t->binaryDone_ = true;
            t->binaryError_ = ok ? std::string{} : err;
            state->loaded.push_back(t);
        }
    }
}

void PluginLoader::fail(LoadTicket& t, LoadReason reason, std::string arg) {
    t.state_ = LoadState::Failed;
    t.reason_ = reason;
    t.reasonArg_ = std::move(arg);
    logLoad(t.desc, "loading", secondsSince(t.started_), "couldn't load: " + reasonText(t.reason_, t.reasonArg_));
}

std::vector<std::shared_ptr<LoadTicket>> PluginLoader::poisonLocked() {
    std::vector<std::shared_ptr<LoadTicket>> behind;
    if (!state_->current || state_->stuck || !(state_->current->cancelled_ || state_->current->gaveUp_)) return behind;
    if (Clock::now() - state_->currentStarted < timeout()) return behind;
    state_->stuck = true;
    behind.assign(state_->queue.begin(), state_->queue.end());
    for (auto& q : behind) q->gaveUp_ = true;
    state_->queue.clear();
    return behind;
}

void PluginLoader::finishOne(const std::shared_ptr<LoadTicket>& t, Serviced& s) {
    {
        const std::lock_guard<std::mutex> lock(state_->mx);
        if (t->cancelled_ || t->gaveUp_) return;
    }
    if (!t->finish || t->state_ == LoadState::Failed) return;
    const auto t0 = Clock::now();
    std::string err;
    beginMainThreadStep(*t);
    const bool ok = t->finish(err);
    endMainThreadStep();
    const double secs = secondsSince(t0);
    if (secs > 2.0) logLoad(t->desc, "instance creation", secs, ok ? "created" : "failed");
    if (ok) {
        t->state_ = LoadState::Loaded;
        t->reason_ = LoadReason::None;
        t->reasonArg_.clear();
        ++s.attached;
        setFrozen(idOf(t->desc), false);
    } else {
        fail(*t, isMissing(t->desc) && err.empty() ? LoadReason::NotInstalled : LoadReason::Failed, err);
    }
}

PluginLoader::Serviced PluginLoader::service() {
    Serviced s;
    std::vector<std::shared_ptr<LoadTicket>> ready;
    std::vector<std::shared_ptr<LoadTicket>> behind;
    std::shared_ptr<LoadTicket> current;
    for (size_t i = 0; i < active_.size(); ++i)
        if (auto t = active_[i].lock(); t && t->attempt_ == 0 && t->state_ == LoadState::Waiting && t->finish)
            enqueueUnlessStuck(t);
    {
        const std::lock_guard<std::mutex> lock(state_->mx);
        ready.swap(state_->loaded);
        state_->finishing = !ready.empty();
        behind = poisonLocked();
        current = state_->current;
    }
    for (auto& q : behind) fail(*q, LoadReason::RestartRequired);
    for (const auto& t : ready) finishOne(t, s);
    if (!ready.empty()) {
        {
            const std::lock_guard<std::mutex> lock(state_->mx);
            state_->finishing = false;
        }
        state_->cv.notify_one();
    }

    const auto now = Clock::now();
    const std::string currentName = current ? current->desc.name : std::string{};
    active_.erase(
        std::remove_if(active_.begin(), active_.end(), [](const std::weak_ptr<LoadTicket>& w) { return w.expired(); }),
        active_.end());
    for (const auto& w : active_) {
        auto t = w.lock();
        if (!t) continue;
        if (t->state_ == LoadState::Waiting || t->state_ == LoadState::Loading) {
            if (t == current) {
                if (t->state_ == LoadState::Waiting) t->deadline_ = now + timeout();
                t->state_ = LoadState::Loading;
                t->reason_ = LoadReason::None;
                t->reasonArg_.clear();
            } else if (t->state_ == LoadState::Waiting) {
                t->reason_ = currentName.empty() ? LoadReason::None : LoadReason::WaitingFor;
                t->reasonArg_ = currentName;
            }
            if (t->state_ == LoadState::Loading && t->deadline_ != Clock::time_point{} && now > t->deadline_) {
                t->state_ = LoadState::NotResponding;
                t->reason_ = LoadReason::NotResponding;
                t->reasonArg_ = t->desc.name;
                logLoad(t->desc, "the binary load", secondsSince(t->started_), "not responding");
            }
        }
        if (t->state_ != t->reported_) {
            t->reported_ = t->state_;
            ++s.changed;
        }
    }
    return s;
}

int32_t PluginLoader::pending() const {
    int32_t n = 0;
    for (const auto& w : active_) {
        if (auto t = w.lock(); t && (t->state_ == LoadState::Waiting || t->state_ == LoadState::Loading ||
                                        t->state_ == LoadState::NotResponding))
            ++n;
    }
    return n;
}

void PluginLoader::act(const std::shared_ptr<LoadTicket>& t, LoadAction a) {
    if (!t) return;
    switch (a) {
    case LoadAction::KeepWaiting:
        if (t->state_ == LoadState::NotResponding) {
            t->state_ = LoadState::Loading;
            t->reason_ = LoadReason::None;
            t->reasonArg_.clear();
            t->deadline_ = Clock::now() + timeout();
        }
        break;
    case LoadAction::GiveUp:
    case LoadAction::Abandon: {
        if (t->state_ == LoadState::Loaded || t->state_ == LoadState::Failed || t->state_ == LoadState::Unloaded) break;
        std::vector<std::shared_ptr<LoadTicket>> behind;
        {
            const std::lock_guard<std::mutex> lock(state_->mx);
            t->gaveUp_ = true;
            state_->queue.erase(std::remove(state_->queue.begin(), state_->queue.end(), t), state_->queue.end());
            state_->loaded.erase(std::remove(state_->loaded.begin(), state_->loaded.end(), t), state_->loaded.end());
            if (state_->current == t) behind = poisonLocked();
        }
        state_->cv.notify_one();
        fail(*t, a == LoadAction::Abandon ? LoadReason::Removed : LoadReason::GaveUp);
        for (auto& q : behind) fail(*q, LoadReason::RestartRequired);
        break;
    }
    case LoadAction::TryAgain: {
        if (t->state_ != LoadState::Failed || !t->finish) break;
        enqueueUnlessStuck(t);
        break;
    }
    }
}

void PluginLoader::cancel(const std::shared_ptr<LoadTicket>& t) {
    if (!t) return;
    t->finish = nullptr;
    const std::lock_guard<std::mutex> lock(state_->mx);
    t->cancelled_ = true;
    state_->queue.erase(std::remove(state_->queue.begin(), state_->queue.end(), t), state_->queue.end());
    state_->loaded.erase(std::remove(state_->loaded.begin(), state_->loaded.end(), t), state_->loaded.end());
    state_->cv.notify_one();
}

void PluginLoader::readLeftoverRecord() {
    const std::string froze = guardFile(kFrozeFile);
    if (froze.empty()) return;
    {
        std::istringstream iss(core::cfgfile::readFile(froze));
        std::string line;
        while (std::getline(iss, line)) {
            const std::string trimmed = trimAscii(std::move(line));
            if (!trimmed.empty()) frozenIds_.insert(trimmed);
        }
    }
    const std::string loading = guardFile(kLoadingFile);
    std::error_code ec;
    if (loading.empty() || !std::filesystem::is_regular_file(loading, ec)) return;

    std::vector<std::string> rec;
    {
        std::istringstream iss(core::cfgfile::readFile(loading));
        std::string line;
        while (std::getline(iss, line)) rec.push_back(trimAscii(std::move(line)));
    }
    std::filesystem::remove(loading, ec);
    if (rec.empty() || rec[0].empty()) return;
    setFrozen(rec[0], true);
    frozenNotice_ = (rec.size() > 1 && !rec[1].empty()) ? rec[1] : rec[0];
    std::fprintf(stderr, "[nota plugin] '%s' was loading when Nota last ended; it won't load on project open\n",
        frozenNotice_.c_str());
}

void PluginLoader::setFrozen(const std::string& id, bool on) {
    if (on == frozen(id)) return;
    if (on) frozenIds_.insert(id);
    else
        frozenIds_.erase(id);
    const std::string froze = guardFile(kFrozeFile);
    if (froze.empty()) return;
    std::string text;
    for (const auto& f : frozenIds_) {
        text.append(f);
        text.push_back('\n');
    }
    core::cfgfile::writeFileAtomic(froze, text);
}

void PluginLoader::beginMainThreadStep(const LoadTicket& t) {
    const std::string loading = guardFile(kLoadingFile);
    if (!loading.empty()) core::cfgfile::writeFileAtomic(loading, idOf(t.desc) + "\n" + t.desc.name + "\n");
}

void PluginLoader::endMainThreadStep() {
    const std::string loading = guardFile(kLoadingFile);
    if (!loading.empty()) {
        std::error_code ec;
        std::filesystem::remove(loading, ec);
    }
}

std::string PluginLoader::takeFrozenNotice() {
    return std::exchange(frozenNotice_, std::string{});
}

} // namespace nota::plugins::detail
