// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "core/MeterMap.h"

#include <array>
#include <cstdio>

int main() {
    using nota::detail::MeterMap;
    using nota::detail::MeterMarker;

    const std::array markers{MeterMarker{0, 4, 4}, MeterMarker{2, 7, 8}, MeterMarker{4, 6, 8}, MeterMarker{6, 5, 4}};
    const auto map = MeterMap::build(markers);
    if (!map || map->beatAtBar(2) != 8.0 || map->beatAtBar(4) != 15.0 || map->beatAtBar(6) != 21.0 ||
        map->beatAtBar(7) != 26.0 || map->atBeat(7.999).marker.numerator != 4 ||
        map->atBeat(8.0).marker.numerator != 7 || map->atBeat(15.0).marker.numerator != 6 ||
        map->atBeat(21.0).marker.numerator != 5 || map->snapBeatToBar(14.0) != 15.0 ||
        map->snapBeatToBar(11.0) != 11.5 || map->snapBeatToBar(-1.0) != 0.0 || map->barAtBeat(14.999) != 3 ||
        map->barAtBeat(15.0) != 4 || map->barAtBeat(26.0) != 7) {
        std::fputs("Meter transitions or snapping failed\n", stderr);
        return 1;
    }

    auto edited = markers;
    edited[0].numerator = 3;
    const auto shifted = MeterMap::build(edited);
    if (!shifted || shifted->beatAtBar(2) != 6.0 || shifted->atBeat(6.0).marker.bar != 2 ||
        shifted->beatAtBar(6) != 19.0 || MeterMap::build(std::array{MeterMarker{1, 4, 4}}) ||
        MeterMap::build(std::array{MeterMarker{0, 4, 0}}) ||
        MeterMap::build(std::array{MeterMarker{0, 4, 4}, MeterMarker{0, 7, 8}})) {
        std::fputs("Meter marker validation or bar anchoring failed\n", stderr);
        return 1;
    }
    return 0;
}
