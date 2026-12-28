// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

namespace nota::media {
class AudioCodecRegistry;
}

namespace nota::media::detail {

void registerWavCodec(AudioCodecRegistry& reg);
void registerFlacCodec(AudioCodecRegistry& reg);
void registerMp3Codec(AudioCodecRegistry& reg);

} // namespace nota::media::detail
