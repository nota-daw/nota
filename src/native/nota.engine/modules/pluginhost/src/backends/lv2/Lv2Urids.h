// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <lv2/urid/urid.h>

#include <map>
#include <mutex>
#include <string>
#include <vector>

namespace nota::pluginhost::detail::lv2 {

/// One URID space for every instance and editor. Mapping locks, so plug-ins map during
/// instantiation and Nota caches what the render path needs.
class Urids {
  public:
    static Urids& instance() {
        static Urids urids;
        return urids;
    }

    LV2_URID map(const char* uri) {
        const std::lock_guard lock(mutex_);
        const auto [it, added] = ids_.try_emplace(uri, static_cast<LV2_URID>(uris_.size() + 1));
        if (added) uris_.push_back(&it->first);
        return it->second;
    }

    const char* unmap(LV2_URID id) {
        const std::lock_guard lock(mutex_);
        return id && id <= uris_.size() ? uris_[id - 1]->c_str() : nullptr;
    }

    LV2_URID_Map mapFeature{
        this, [](LV2_URID_Map_Handle h, const char* uri) { return static_cast<Urids*>(h)->map(uri); }};
    LV2_URID_Unmap unmapFeature{
        this, [](LV2_URID_Unmap_Handle h, LV2_URID id) { return static_cast<Urids*>(h)->unmap(id); }};

  private:
    std::mutex mutex_;
    std::map<std::string, LV2_URID> ids_; // node-based: unmapped strings stay put
    std::vector<const std::string*> uris_;
};

} // namespace nota::pluginhost::detail::lv2
