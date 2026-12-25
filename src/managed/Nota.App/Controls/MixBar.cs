// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.App;

    // The mix-sum bar under Volt's noise panel: Osc1 / Osc2 / Noise levels as
    // proportional neutral segments (bright → faint) — a reading, not a live control.
    internal sealed class MixBar : Control
    {
        private static readonly IBrush Sunken = NotaPalette.BgSunken;
        private readonly InstrumentCardEditing _edit; private readonly int[] _ix;
        private static readonly IBrush S0 = NotaPalette.VizInk;
        private static readonly IBrush S1 = NotaPalette.Wash(NotaPalette.VizInk, 0x8C);
        private static readonly IBrush S2 = NotaPalette.Wash(NotaPalette.VizInk, 0x47);
        public MixBar(InstrumentCardEditing edit, int[] ix) { _edit = edit; _ix = ix; Height = 6; }
        private (float, float, float) _shown;
        /// <summary>Called at the UI clock: repaint only when a level moved (#55).</summary>
        public void Refresh()
        {
            var now = (V(0), V(1), V(2));
            if (now == _shown) return;
            _shown = now;
            InvalidateVisual();
        }
        private float V(int k) => _ix[k] >= 0 ? _edit.Get(_ix[k]) : 0f;
        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            ctx.DrawRectangle(Sunken, null, new Rect(0, 0, w, h), NotaRadius.FieldValue, NotaRadius.FieldValue);
            float a = V(0), b = V(1), c = V(2), sum = a + b + c;
            if (sum <= 1e-4f) return;
            var cols = new[] { S0, S1, S2 }; var v = new[] { a, b, c };
            double x = 0;
            for (int i = 0; i < 3; i++) { double seg = w * v[i] / sum; if (seg > 0.5) ctx.FillRectangle(cols[i], new Rect(x, 0, seg, h)); x += seg; }
        }
    }
