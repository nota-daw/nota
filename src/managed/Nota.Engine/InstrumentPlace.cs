// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Engine;

/// <summary>Where an instrument sits: a track of one project, and a chain of a rack on it (zero for the
/// track's own instrument). It stays the same when the instrument there is replaced.</summary>
public readonly record struct InstrumentPlace(long Project, int Track, int Rack = 0, long Chain = 0, int Device = -1);
