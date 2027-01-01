# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

nota_add_catch2_test(catch2_test_engine_cpp
    PREFIX
        engine_cpp
    SOURCE
        test_engine_cpp.cpp
        test_track_activity.cpp
        test_track_solo.cpp
        test_undo_group.cpp
    LIBRARIES
        nota::engine
        nota::dsp
        nota::io
        nota::math)
# The mock plug-in back end the host tests use.
target_include_directories(catch2_test_engine_cpp PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/../pluginhost")

# No production plug-in libraries on this executable's link line.
nota_add_catch2_test(catch2_test_engine_runtime
    PREFIX engine_runtime
    SOURCE test_engine_runtime.cpp
    LIBRARIES nota::engine_runtime)
