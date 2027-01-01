// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginLoader — background binary preloader + freeze guard so plug-in loads never block the UI.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <chrono>
#include <cstdint>
#include <functional>
#include <memory>
#include <set>
#include <string>
#include <thread>
#include <utility>
#include <vector>

namespace nota::plugins::detail {

enum class LoadState : int32_t {
    Loaded = 0,
    Waiting = 1,
    Loading = 2,
    NotResponding = 3,
    Failed = 4,
    Unloaded = 5,
};

enum class LoadAction : int32_t {
    KeepWaiting = 1,
    GiveUp = 2,
    TryAgain = 3,
    Abandon = 4,
};

enum class LoadReason : int32_t {
    None = 0,
    WaitingFor = 1,
    NotResponding = 2,
    GaveUp = 3,
    RestartRequired = 4,
    FrozeNota = 5,
    Failed = 6,
    Removed = 7,
    NotInstalled = 8, // known only by its identifier: the catalog doesn't have it (specs/155)
};

/// A plug-in of a project that this computer doesn't have: its descriptor is an identifier and a
/// name, without the format every catalog entry has.
inline bool isMissing(const plugins::PluginDescriptor& d) {
    return d.formatName.empty() && d.fileOrIdentifier.empty();
}

class PluginLoader;

class LoadTicket {
  public:
    using Finish = std::function<bool(std::string& error)>;

    LoadTicket(plugins::PluginDescriptor d, PluginHostBackendRegistry* reg, Finish f)
        : desc(std::move(d)), registry(reg), finish(std::move(f)) {}

    LoadState state() const { return state_; }
    LoadReason reason() const { return reason_; }
    const std::string& reasonArg() const { return reasonArg_; }

    const plugins::PluginDescriptor desc;
    PluginHostBackendRegistry* const registry;

  private:
    friend class PluginLoader;
    Finish finish;
    LoadState state_ = LoadState::Waiting;
    LoadState reported_ = LoadState::Waiting;
    LoadReason reason_ = LoadReason::None;
    std::string reasonArg_;
    std::chrono::steady_clock::time_point started_{};
    std::chrono::steady_clock::time_point deadline_{};
    bool cancelled_ = false;
    bool gaveUp_ = false;
    bool binaryDone_ = false;
    std::string binaryError_;
    uint32_t attempt_ = 0; // 0: not handed to the worker yet
};

class PluginLoader {
  public:
    static PluginLoader& instance();

    std::shared_ptr<LoadTicket> request(
        const plugins::PluginDescriptor& desc, PluginHostBackendRegistry& registry, LoadTicket::Finish finish);

    struct Serviced {
        int32_t changed = 0;
        int32_t attached = 0;
    };
    Serviced service();

    int32_t pending() const;
    void act(const std::shared_ptr<LoadTicket>& t, LoadAction a);
    void cancel(const std::shared_ptr<LoadTicket>& t);
    // specs/153: the plug-in isn't wanted for now. Stops its load, or marks a loaded one as given
    // back; resume() loads it again. A failed load stays failed.
    void hold(const std::shared_ptr<LoadTicket>& t);
    void resume(const std::shared_ptr<LoadTicket>& t);

    void setAutoloadScope(bool on) { autoloadScope_ += on ? 1 : (autoloadScope_ > 0 ? -1 : 0); }
    std::string takeFrozenNotice();

    static std::chrono::milliseconds timeout();

  private:
    struct WorkerState;

    PluginLoader();
    ~PluginLoader();

    void enqueue(const std::shared_ptr<LoadTicket>& t);
    bool workerStuck() const; // a binary load never came back; only a restart helps
    void enqueueUnlessStuck(const std::shared_ptr<LoadTicket>& t);
    void fail(LoadTicket& t, LoadReason reason, std::string arg = {});
    std::vector<std::shared_ptr<LoadTicket>> poisonLocked();
    void finishOne(const std::shared_ptr<LoadTicket>& t, Serviced& s);
    bool frozen(const std::string& id) const { return frozenIds_.count(id) != 0; }
    void readLeftoverRecord();
    void setFrozen(const std::string& id, bool on);
    void beginMainThreadStep(const LoadTicket& t);
    void endMainThreadStep();
    static void run(std::shared_ptr<WorkerState> state);

    std::shared_ptr<WorkerState> state_;
    std::thread thread_;
    std::vector<std::weak_ptr<LoadTicket>> active_;
    std::set<std::string> frozenIds_;
    int autoloadScope_ = 0;
    std::string frozenNotice_;
};

} // namespace nota::plugins::detail
