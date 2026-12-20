// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MosaicProgram implementation. Mosaic.h: the text grammar, path resolution, sample cache and async loader stay
// exact — no FastMath migration (parsing and publishing are bit-critical).

#include "instruments/mosaic/MosaicProgram.h"
#include "nota/soundfont/Sf2Samples.h"
#include <map>
#include <vector>
#include <utility>
#include <thread>
#include <system_error>
#include <string>
#include <memory>
#include <filesystem>
#include <cstring>
#include <cstdint>
#include <cstddef>
#include <atomic>
#include <algorithm>
#include "common/DeviceMath.h"

namespace nota {
namespace mosaic {

std::shared_ptr<Program> parseProgram(const std::string& text) {
    auto p = std::make_shared<Program>();
    p->text = text;
    size_t i = 0;
    std::vector<std::string> tok;
    while (i <= text.size()) {
        size_t j = text.find('\n', i);
        if (j == std::string::npos) j = text.size();
        std::string line = text.substr(i, j - i);
        i = j + 1;
        if (!line.empty() && line.back() == '\r') line.pop_back();
        tok.clear();
        size_t a = 0;
        while (a < line.size()) {
            while (a < line.size() && (line[a] == ' ' || line[a] == '\t')) ++a;
            size_t b = a;
            while (b < line.size() && line[b] != ' ' && line[b] != '\t') ++b;
            if (b > a) tok.push_back(line.substr(a, b - a));
            a = b;
        }
        if (tok.empty()) {
            if (j >= text.size()) break;
            continue;
        }
        auto kv = [&](const char* key, double def) -> double {
            const size_t n = std::strlen(key);
            for (size_t t = 1; t < tok.size(); ++t)
                if (tok[t].size() > n && tok[t].compare(0, n, key) == 0 && tok[t][n] == '=')
                    return num(tok[t].c_str() + n + 1, def);
            return def;
        };
        const std::string& rec = tok[0];
        if (rec == "file" && tok.size() >= 2) {
            p->refs.push_back(unescape(tok[1]));
            p->sf2.push_back(static_cast<int32_t>(kv("sf2", -1)));
            p->sf2Extent.emplace_back(
                static_cast<int64_t>(std::max(0.0, kv("pre", 0))), static_cast<int64_t>(std::max(0.0, kv("post", 0))));
        } else if (rec == "group") {
            Group g;
            g.gainDb = static_cast<float>(kv("gain", 0));
            g.tune = static_cast<float>(kv("tune", 0));
            g.rrMode = std::clamp(static_cast<int32_t>(kv("rr", 0)), 0, 2);
            g.seqLen = std::clamp(static_cast<int32_t>(kv("seq", 1)), 1, 64);
            p->groups.push_back(g);
        } else if (rec == "zone") {
            Zone z;
            z.file = static_cast<int32_t>(kv("f", -1));
            z.group = static_cast<int32_t>(kv("g", 0));
            z.root = std::clamp(static_cast<int32_t>(kv("root", 60)), 0, 127);
            z.klo = std::clamp(static_cast<int32_t>(kv("klo", 0)), 0, 127);
            z.khi = std::clamp(static_cast<int32_t>(kv("khi", 127)), 0, 127);
            z.vlo = std::clamp(static_cast<int32_t>(kv("vlo", 0)), 0, 127);
            z.vhi = std::clamp(static_cast<int32_t>(kv("vhi", 127)), 0, 127);
            z.tune = static_cast<float>(kv("tune", 0));
            z.gainDb = static_cast<float>(kv("gain", 0));
            z.pan = std::clamp(static_cast<float>(kv("pan", 0)), -1.0f, 1.0f);
            z.start = std::max(0.0, kv("s", 0));
            z.end = kv("e", -1);
            z.loopMode = std::clamp(static_cast<int32_t>(kv("lm", 0)), 0, 2);
            z.loopStart = kv("ls", -1);
            z.loopEnd = kv("le", -1);
            z.xfade = static_cast<float>(std::clamp(kv("xf", 0), 0.0, 2.0));
            z.seq = std::max(1, static_cast<int32_t>(kv("seq", 1)));
            z.rlo = static_cast<float>(kv("rlo", 0));
            z.rhi = static_cast<float>(kv("rhi", 1));
            z.xkil = static_cast<int32_t>(kv("xkil", -1));
            z.xkih = static_cast<int32_t>(kv("xkih", -1));
            z.xkol = static_cast<int32_t>(kv("xkol", -1));
            z.xkoh = static_cast<int32_t>(kv("xkoh", -1));
            z.xvil = static_cast<int32_t>(kv("xvil", -1));
            z.xvih = static_cast<int32_t>(kv("xvih", -1));
            z.xvol = static_cast<int32_t>(kv("xvol", -1));
            z.xvoh = static_cast<int32_t>(kv("xvoh", -1));
            z.trig = kv("trig", 0) >= 0.5 ? 1 : 0;
            z.excl = static_cast<int32_t>(kv("excl", 0));
            z.offBy = static_cast<int32_t>(kv("off", 0));
            z.offMode = kv("om", 0) >= 0.5 ? 1 : 0;
            if (z.klo > z.khi) std::swap(z.klo, z.khi);
            if (z.vlo > z.vhi) std::swap(z.vlo, z.vhi);
            p->zones.push_back(z);
        }
        if (j >= text.size()) break;
    }
    if (p->groups.empty()) p->groups.push_back(Group{});
    const int32_t nf = static_cast<int32_t>(p->refs.size()), ng = static_cast<int32_t>(p->groups.size());
    // Drop zones that point nowhere; clamp groups.
    p->zones.erase(
        std::remove_if(p->zones.begin(), p->zones.end(), [&](const Zone& z) { return z.file < 0 || z.file >= nf; }),
        p->zones.end());
    for (auto& z : p->zones) z.group = std::clamp(z.group, 0, ng - 1);
    for (const auto& r : p->refs) p->paths.push_back(resolve(r));
    p->owned.resize(p->paths.size());
    p->ptr = std::make_unique<std::atomic<SampleBuffer*>[]>(std::max<size_t>(1, p->paths.size()));
    for (size_t f = 0; f < p->paths.size(); ++f) p->ptr[f].store(nullptr, std::memory_order_relaxed);
    p->diskBytes.assign(p->paths.size(), 0);
    p->fileStamps.resize(p->paths.size());
    std::map<std::string, std::pair<int64_t, std::string>> statCache;
    std::map<std::string, int64_t> sf2Shares;
    for (size_t f = 0; f < p->paths.size(); ++f)
        if (p->sf2[f] >= 0) sf2Shares[p->paths[f]]++;
    for (size_t f = 0; f < p->paths.size(); ++f) {
        auto [it, inserted] = statCache.try_emplace(p->paths[f]);
        if (inserted) {
            std::error_code ec1, ec2;
            const auto fsPath = std::filesystem::path(std::u8string(p->paths[f].begin(), p->paths[f].end()));
            const auto sz = std::filesystem::file_size(fsPath, ec1);
            const auto mt = std::filesystem::last_write_time(fsPath, ec2);
            const int64_t bytes = ec1 ? 0 : static_cast<int64_t>(sz);
            const int64_t ticks = ec2 ? 0 : static_cast<int64_t>(mt.time_since_epoch().count());
            it->second = {bytes, (ec1 && ec2) ? std::string{} : std::to_string(bytes) + ":" + std::to_string(ticks)};
        }
        p->diskBytes[f] = it->second.first;
        p->fileStamps[f] = it->second.second;
        // An .sf2 holds many samples: share its size among the refs that read from it (progress
        // only — the exact sample length isn't known until the loader reads the file's headers).
        if (p->sf2[f] >= 0) p->diskBytes[f] /= std::max<int64_t>(1, sf2Shares[p->paths[f]]);
        p->diskTotal += p->diskBytes[f];
    }
    return p;
}

void loadProgram(std::shared_ptr<Program> p) {
    const size_t n = p->paths.size();
    // A job is one audio file, or every sample one .sf2 still owes (read in one pass).
    std::vector<std::vector<size_t>> todo;
    std::map<std::string, size_t> sf2Job;
    for (size_t f = 0; f < n; ++f) {
        if (p->ptr[f].load(std::memory_order_relaxed)) continue;
        if (auto c = cached(sampleKey(*p, f))) {
            installSample(*p, f, c);
            p->done.fetch_add(1);
            p->bytesDone.fetch_add(p->diskBytes[f]);
            continue;
        }
        if (p->sf2[f] < 0) {
            todo.push_back({f});
            continue;
        }
        auto [it, added] = sf2Job.try_emplace(p->paths[f], todo.size());
        if (added) todo.emplace_back();
        todo[it->second].push_back(f);
    }
    if (todo.empty()) {
        p->ready.store(true, std::memory_order_release);
        return;
    }
    auto jobs = std::make_shared<const std::vector<std::vector<size_t>>>(std::move(todo));
    auto next = std::make_shared<std::atomic<size_t>>(0);
    const unsigned hw = std::max(1u, std::thread::hardware_concurrency());
    const int workers = static_cast<int>(std::clamp<unsigned>(hw / 2, 1u, 4u));
    auto left = std::make_shared<std::atomic<int>>(workers);
    auto finish = [](Program& prog, size_t f, std::shared_ptr<SampleBuffer> b) {
        if (b && !b->empty()) installSample(prog, f, std::move(b));
        else
            prog.missing.fetch_add(1);
        prog.bytesDone.fetch_add(prog.diskBytes[f]);
        prog.done.fetch_add(1);
    };
    for (int w = 0; w < workers; ++w) {
        std::thread([p, jobs, next, left, finish]() {
            for (;;) {
                if (p->cancel.load(std::memory_order_relaxed)) break;
                const size_t k = next->fetch_add(1);
                if (k >= jobs->size()) break;
                const auto& job = (*jobs)[k];
                if (p->sf2[job.front()] < 0) {
                    const size_t f = job.front();
                    const std::string key = sampleKey(*p, f);
                    std::shared_ptr<SampleBuffer> b = cached(key);
                    if (!b) {
                        b = decodeAudioFile(p->paths[f]);
                        if (b && !b->empty()) b = remember(key, std::move(b));
                    }
                    finish(*p, f, std::move(b));
                    continue;
                }
                // Samples of one .sf2: those another program loaded meanwhile come from the
                // cache; the rest are read from the file together.
                std::vector<size_t> want;
                std::vector<soundfont::Sf2SampleRef> idx;
                for (size_t f : job) {
                    if (auto c = cached(sampleKey(*p, f))) finish(*p, f, std::move(c));
                    else
                        want.push_back(f), idx.push_back({p->sf2[f], p->sf2Extent[f].first, p->sf2Extent[f].second});
                }
                if (want.empty()) continue;
                auto got = soundfont::readSf2Samples(p->paths[want.front()], idx, &p->cancel);
                for (size_t i = 0; i < want.size(); ++i) {
                    if (got[i] && !got[i]->empty()) got[i] = remember(sampleKey(*p, want[i]), std::move(got[i]));
                    finish(*p, want[i], std::move(got[i]));
                }
            }
            if (left->fetch_sub(1) == 1 && !p->cancel.load(std::memory_order_relaxed))
                p->ready.store(true, std::memory_order_release);
        }).detach();
    }
}

} // namespace mosaic
} // namespace nota
