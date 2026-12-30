// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The saved edits of an ARA plug-in (specs/155, research R8): what goes in comes out, and a state
// that was cut short or damaged is refused as a whole.

#include "ara/AraArchive.h"

#include <catch2/catch_test_macros.hpp>

#include <cstddef>
#include <cstdint>
#include <vector>

using namespace nota::pluginhost::detail;

namespace {

AraState sample() {
    AraState s;
    s.plugin = {1, 2, 3, 0, 255};
    s.archives.push_back({"com.example.edits",
        {{7, "nota-version-7-a", "a", 48000, 44100.5, 2}, {8, "k", "", 1, 48000.0, 1}}, {9, 8, 7}});
    s.archives.push_back({"", {}, {}});
    return s;
}

} // namespace

TEST_CASE("ara: saved edits come back as they were", "[ara]") {
    const auto in = sample();
    const auto bytes = packAraState(in);
    REQUIRE(isAraState(bytes.data(), static_cast<int64_t>(bytes.size())));
    AraState out;
    REQUIRE(unpackAraState(bytes.data(), static_cast<int64_t>(bytes.size()), out));
    CHECK(out.plugin == in.plugin);
    CHECK(out.archives == in.archives);
    CHECK(packAraState(out) == bytes);
}

TEST_CASE("ara: a state without edits, and a plug-in's own state", "[ara]") {
    const auto bytes = packAraState({});
    AraState out = sample();
    REQUIRE(unpackAraState(bytes.data(), static_cast<int64_t>(bytes.size()), out));
    CHECK(out.plugin.empty());
    CHECK(out.archives.empty());

    const std::vector<uint8_t> own{'V', 's', 't', '3', 0, 1, 2, 3, 4, 5};
    CHECK_FALSE(isAraState(own.data(), static_cast<int64_t>(own.size())));
    CHECK_FALSE(isAraState(nullptr, 0));
}

TEST_CASE("ara: a damaged state is refused and changes nothing", "[ara]") {
    const auto bytes = packAraState(sample());
    for (size_t size = 0; size < bytes.size(); ++size) {
        const std::vector<uint8_t> cut(bytes.begin(), bytes.begin() + static_cast<std::ptrdiff_t>(size));
        AraState out;
        out.plugin = {42};
        REQUIRE_FALSE(unpackAraState(cut.data(), static_cast<int64_t>(cut.size()), out));
        REQUIRE(out.plugin == std::vector<uint8_t>{42});
    }
    // Every length and count in turn says there is far more than the file holds.
    for (size_t at = 8; at + 8 <= bytes.size(); ++at) {
        auto wrong = bytes;
        for (size_t i = 0; i < 8; ++i) wrong[at + i] = 0xff;
        AraState out;
        if (unpackAraState(wrong.data(), static_cast<int64_t>(wrong.size()), out)) CHECK(out.archives.size() <= 2);
    }
}
