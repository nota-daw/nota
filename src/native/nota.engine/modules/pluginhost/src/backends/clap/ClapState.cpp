// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapPluginInstance.h"

#include <clap/clap.h>

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <utility>
#include <vector>

namespace nota::pluginhost::detail::clap {
namespace {
constexpr size_t kMaxStateBytes = 256u * 1024 * 1024;

struct Reader {
    const uint8_t* data;
    size_t left;
    static int64_t CLAP_ABI read(const clap_istream_t* stream, void* out, uint64_t size) {
        if (!out && size) return -1;
        auto& r = *static_cast<Reader*>(stream->ctx);
        const auto bytes = static_cast<size_t>(std::min<uint64_t>(size, r.left));
        if (bytes) std::memcpy(out, r.data, bytes);
        r.left -= bytes;
        r.data += bytes;
        return static_cast<int64_t>(bytes);
    }
};

struct Writer {
    std::vector<uint8_t> data;
    bool failed = false;
    static int64_t CLAP_ABI write(const clap_ostream_t* stream, const void* source, uint64_t size) {
        auto& w = *static_cast<Writer*>(stream->ctx);
        if (!size) return 0;
        if (w.failed || !source || size > kMaxStateBytes - w.data.size()) {
            w.failed = true;
            return -1;
        }
        const auto* start = static_cast<const uint8_t*>(source);
        try {
            w.data.insert(w.data.end(), start, start + size);
        } catch (...) {
            w.failed = true;
            return -1;
        }
        return static_cast<int64_t>(size);
    }
};

} // namespace

std::vector<uint8_t> ClapPluginInstance::getState() const {
    std::vector<uint8_t> out;
    (void)tryGetState(out);
    return out;
}

bool ClapPluginInstance::tryGetState(std::vector<uint8_t>& out) const {
    const auto* state = extension<clap_plugin_state_t>(CLAP_EXT_STATE);
    if (!state || !state->save) {
        out.clear();
        return true;
    }
    auto& instance = const_cast<ClapPluginInstance&>(*this);
    if (dirty_.load() || flushRequested_.load()) {
        const ControlScope guard(instance);
        instance.flushParams();
    }
    Writer w;
    const clap_ostream_t stream{&w, Writer::write};
    if (!state->save(plugin_.get(), &stream) || w.failed) return false;
    out = std::move(w.data);
    return true;
}

bool ClapPluginInstance::restoreState(const uint8_t* data, int32_t size) {
    const auto* state = extension<clap_plugin_state_t>(CLAP_EXT_STATE);
    if (!data || size <= 0 || static_cast<size_t>(size) > kMaxStateBytes || !state || !state->load) return false;
    Reader r{data, static_cast<size_t>(size)};
    const clap_istream_t stream{&r, Reader::read};
    const ControlScope guard(*this);
    if (!state->load(plugin_.get(), &stream)) return false;
    dirty_ = false;
    for (auto& p : params_) p->pending = false;
    refreshValues();
    processRequested_ = true;
    return true;
}

} // namespace nota::pluginhost::detail::clap
