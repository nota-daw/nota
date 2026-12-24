// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The standardized Nota mark (avares://Nota.App/Assets/logo.png), kept identical across
// all colour themes on About Nota and the start screen.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Nota.App;

internal sealed class BrandMark : Control
{
    private const double TileSize = 56;
    private static Bitmap? _logo;
    private static bool _loaded;

    public BrandMark()
    {
        Width = TileSize;
        Height = TileSize;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
    }

    public override void Render(DrawingContext ctx)
    {
        if (!_loaded)
        {
            _loaded = true;
            try
            {
                using var stream = AssetLoader.Open(new Uri("avares://Nota.App/Assets/logo.png"));
                _logo = new Bitmap(stream);
            }
            catch { /* logo is decorative */ }
        }
        if (_logo is not null)
            ctx.DrawImage(_logo, new Rect(0, 0, TileSize, TileSize));
    }
}
