# SPDX-License-Identifier: AGPL-3.0-only

nota_add_catch2_test(catch2_test_io
    PREFIX
        io
    SOURCE
        test_io.cpp
        fixtures/FakeAsioDriver.cpp
    LIBRARIES
        nota::io
        nota::dsp
        nota::core
        nota::math)
target_include_directories(catch2_test_io PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
