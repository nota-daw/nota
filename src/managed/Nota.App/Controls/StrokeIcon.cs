// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.App;

/// <summary>A drawn glyph on a chip, in the ink of the picked or the other cells. Drawn again when that changes.</summary>
internal abstract class StrokeIcon : Control
{
    private IBrush _stroke = NotaPalette.TextTertiary;

    public IBrush Stroke
    {
        get => _stroke;
        set
        {
            if (ReferenceEquals(value, _stroke)) return;
            _stroke = value;
            InvalidateVisual();
        }
    }
}
