# SPDX-License-Identifier: AGPL-3.0-only

nota_add_catch2_test(catch2_test_meter_map
    PREFIX
        meter_map
    SOURCE
        test_meter_map.cpp)
target_include_directories(catch2_test_meter_map PRIVATE
    "${PROJECT_SOURCE_DIR}/modules/engine/src"
    "${PROJECT_SOURCE_DIR}/modules/engine/include"
)
