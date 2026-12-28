// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Preferences;

using Nota.Application.Graphics;

public static class GraphicsRestart
{
    public static bool Required(GraphicsValues stored, GraphicsValues startup, GraphicsOs os)
        => Resolve(stored, os) != Resolve(startup, os);

    private static GraphicsChoice Resolve(GraphicsValues values, GraphicsOs os)
        => GraphicsChoice.Resolve(values.Rendering, values.Card, values.Presentation, os, false);
}
