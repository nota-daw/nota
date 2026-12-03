// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SlotAnnotationState — shared UTF-8 band label/note sanitization and "NEQ1" state codec
// reused by Nota EQ-8 and Nota Dynamic EQ-8.

#pragma once

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <string>
#include <vector>

namespace nota::devices {

struct SlotAnnotationState {
    static constexpr int kBands = 8;
    static constexpr size_t kLabelMax = 24;
    static constexpr size_t kNoteMax = 2000;

    std::string labels[kBands];
    std::string notes[kBands];

    static std::string cleanText(const std::string& in, size_t max, bool multiline) {
        std::string out;
        size_t cps = 0;
        for (size_t i = 0; i < in.size() && cps < max;) {
            const auto c = static_cast<unsigned char>(in[i]);
            const size_t len = c < 0x80 ? 1 : (c >> 5) == 0x6 ? 2 : (c >> 4) == 0xE ? 3 : (c >> 3) == 0x1E ? 4 : 0;
            if (len == 0 || i + len > in.size()) {
                ++i;
                continue;
            }
            bool ok = true;
            for (size_t k = 1; k < len; ++k)
                if ((static_cast<unsigned char>(in[i + k]) & 0xC0) != 0x80) ok = false;
            if (!ok) {
                ++i;
                continue;
            }
            if (len == 1 && (c < 0x20 || c == 0x7F)) {
                i += 1;
                if (c == '\t' || c == '\n') {
                    out += multiline && c == '\n' ? '\n' : ' ';
                    ++cps;
                }
                continue;
            }
            out.append(in, i, len);
            i += len;
            ++cps;
        }
        const auto first = out.find_first_not_of(" \n");
        if (first == std::string::npos) return {};
        if (multiline) return out;
        const auto last = out.find_last_not_of(" \n");
        return out.substr(first, last - first + 1);
    }

    const std::string& label(int b) const { return labels[std::clamp(b, 0, kBands - 1)]; }
    const std::string& note(int b) const { return notes[std::clamp(b, 0, kBands - 1)]; }

    void set(int b, const std::string& lab, const std::string& nt) {
        if (b < 0 || b >= kBands) return;
        labels[b] = cleanText(lab, kLabelMax, false);
        notes[b] = cleanText(nt, kNoteMax, true);
    }

    std::vector<uint8_t> encode() const {
        bool any = false;
        for (int b = 0; b < kBands; ++b) any |= !labels[b].empty() || !notes[b].empty();
        if (!any) return {};
        std::vector<uint8_t> v{'N', 'E', 'Q', '1'};
        auto put = [&v](const std::string& s) {
            const auto n = static_cast<uint16_t>(std::min<size_t>(s.size(), 0xFFFF));
            v.push_back(static_cast<uint8_t>(n & 0xFF));
            v.push_back(static_cast<uint8_t>(n >> 8));
            v.insert(v.end(), s.begin(), s.begin() + n);
        };
        for (int b = 0; b < kBands; ++b) {
            put(labels[b]);
            put(notes[b]);
        }
        return v;
    }

    void decode(const uint8_t* data, int32_t size) {
        std::string lab[kBands], nt[kBands];
        if (data && size >= 4 && std::memcmp(data, "NEQ1", 4) == 0) {
            size_t at = 4;
            const auto n = static_cast<size_t>(size);
            auto get = [&](std::string& out) {
                if (at + 2 > n) return false;
                const size_t len = data[at] | (static_cast<size_t>(data[at + 1]) << 8);
                at += 2;
                if (at + len > n) return false;
                out.assign(reinterpret_cast<const char*>(data + at), len);
                at += len;
                return true;
            };
            for (int b = 0; b < kBands; ++b)
                if (!get(lab[b]) || !get(nt[b])) {
                    lab[b].clear();
                    nt[b].clear();
                    break;
                }
        }
        for (int b = 0; b < kBands; ++b) set(b, lab[b], nt[b]);
    }
};

} // namespace nota::devices
