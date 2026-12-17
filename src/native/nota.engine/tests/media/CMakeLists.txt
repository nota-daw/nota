# SPDX-License-Identifier: AGPL-3.0-only

nota_add_catch2_test(catch2_test_media
    PREFIX
        media
    SOURCE
        test_media.cpp
        test_media_wav.cpp
        test_media_flac.cpp
        test_media_mp3.cpp
        test_media_offline.cpp
    LIBRARIES
        nota::media
        nota::math)
