// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "core/MeterMap.h"

#include <array>

#include <catch2/catch_test_macros.hpp>

namespace {

using nota::detail::MeterMap;
using nota::detail::MeterMarker;

TEST_CASE("MeterMap: Meter transitions and snapping") {
    const std::array markers{MeterMarker{0, 4, 4}, MeterMarker{2, 7, 8}, MeterMarker{4, 6, 8}, MeterMarker{6, 5, 4}};
    const auto map = MeterMap::build(markers);
    REQUIRE(map);

    SECTION("Meter transitions") {
        CHECK(map->beatAtBar(2) == 8.0);
        CHECK(map->beatAtBar(4) == 15.0);
        CHECK(map->beatAtBar(6) == 21.0);
        CHECK(map->beatAtBar(7) == 26.0);
        CHECK(map->atBeat(7.999).marker.numerator == 4);
        CHECK(map->atBeat(8.0).marker.numerator == 7);
        CHECK(map->atBeat(15.0).marker.numerator == 6);
        CHECK(map->atBeat(21.0).marker.numerator == 5);
    }

    SECTION("Beat snapping") {
        CHECK(map->snapBeatToBar(14.0) == 15.0);
        CHECK(map->snapBeatToBar(11.0) == 11.5);
        CHECK(map->snapBeatToBar(-1.0) == 0.0);
        CHECK(map->barAtBeat(14.999) == 3);
        CHECK(map->barAtBeat(15.0) == 4);
        CHECK(map->barAtBeat(26.0) == 7);
    }
}

TEST_CASE("MeterMap: Marker validation and bar anchoring") {
    SECTION("Bar anchoring") {
        const std::array markers{
            MeterMarker{0, 4, 4}, MeterMarker{2, 7, 8}, MeterMarker{4, 6, 8}, MeterMarker{6, 5, 4}};
        auto edited = markers;
        edited[0].numerator = 3;
        const auto shifted = MeterMap::build(edited);
        REQUIRE(shifted);
        CHECK(shifted->beatAtBar(2) == 6.0);
        CHECK(shifted->atBeat(6.0).marker.bar == 2);
        CHECK(shifted->beatAtBar(6) == 19.0);
    }

    SECTION("Marker validation") {
        CHECK(!MeterMap::build(std::array{MeterMarker{1, 4, 4}}));
        CHECK(!MeterMap::build(std::array{MeterMarker{0, 4, 0}}));
        CHECK(!MeterMap::build(std::array{MeterMarker{0, 4, 4}, MeterMarker{0, 7, 8}}));
    }
}

} // namespace
