# SPDX-License-Identifier: AGPL-3.0-only

nota_add_catch2_test(catch2_test_engine_cpp
    PREFIX
        engine_cpp
    SOURCE
        test_engine_cpp.cpp
    LIBRARIES
        nota::engine
        nota::dsp
        nota::io
        nota::math)
