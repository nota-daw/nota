# SPDX-License-Identifier: AGPL-3.0-only

nota_add_catch2_test(catch2_test_dsp
    PREFIX
        dsp
    SOURCE
        test_dsp.cpp
    LIBRARIES
        nota::dsp
        nota::media
        nota::math)
