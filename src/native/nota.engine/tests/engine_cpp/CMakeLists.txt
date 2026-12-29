# SPDX-License-Identifier: AGPL-3.0-only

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
        nota::pluginhost
        nota::dsp
        nota::io
        nota::math)
# The mock plug-in back end the host tests use.
target_include_directories(catch2_test_engine_cpp PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/../pluginhost")
