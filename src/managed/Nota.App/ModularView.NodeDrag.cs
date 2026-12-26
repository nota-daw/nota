// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Nota.App;

public sealed partial class ModularView
{
    /// <summary>Dragging a node by its header. The drop places the node, or reorders its chain when it
    /// crossed a sibling. A drag that loses the pointer puts the node back.</summary>
    private sealed class NodeDrag(ModularView graph)
    {
        private bool _moved;
        private Point _start;    // viewport space
        private Point _origin;   // the node's place when it was pressed
        private readonly Border _dropBar = new()
        {
            Width = 3, Background = NotaPalette.AccentBright, CornerRadius = NotaRadius.Field, IsHitTestVisible = false,
        };

        internal bool IsActive { get; private set; }

        internal void Follow(Control header, GNode n)
        {
            header.PointerPressed += (_, e) => Begin(n, header, e);
            header.PointerMoved += (_, e) => Move(n, e);
            header.PointerReleased += (_, e) => End(n, e);
            // On macOS the button-up can come after a lost pointer, and it goes first.
            header.PointerCaptureLost += (_, _) => { if (IsActive) Dispatcher.UIThread.Post(() => Cancel(n)); };
        }

        private void Begin(GNode n, Control header, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2 && n.Global is { } global) { graph.OpenTrack(global.Address.Track); e.Handled = true; return; }
            // Double-click: expand a chain device, or open an island's track in Track view.
            if (e.ClickCount == 2 && (n.IsChainDevice || n.Slot == Slot.Instrument) && graph.CanExpand(n)) { graph.ToggleExpand(n); e.Handled = true; return; }
            if (e.ClickCount == 2 && n.Slot == Slot.Island) { graph.OpenTrack(n.SlotIndex); e.Handled = true; return; }
            graph.Focus();          // route B / ⌘D / Delete to this view
            graph.SelectNode(n);
            (IsActive, _moved) = (true, false);
            (_start, _origin) = (e.GetPosition(graph._viewport), n.World);
            e.Pointer.Capture(header);
            e.Handled = true;
        }

        private void Move(GNode n, PointerEventArgs e)
        {
            if (!IsActive) return;
            var by = (e.GetPosition(graph._viewport) - _start) / graph._scale;
            if (Math.Abs(by.X) + Math.Abs(by.Y) > 2) _moved = true;
            Place(n, new Point(_origin.X + by.X, _origin.Y + by.Y));
            if (!graph._global && n.IsChainDevice && _moved) ShowDropBar(n);
        }

        private void End(GNode n, PointerReleasedEventArgs e)
        {
            if (!IsActive) return;
            IsActive = false;
            graph._world.Children.Remove(_dropBar);
            e.Pointer.Capture(null);

            // A drag that crosses a sibling reorders the chain (snaps back to auto-layout).
            if (!graph._global && n.IsChainDevice && _moved && LaneTarget(n) is var target && target != n.SlotIndex)
            {
                if (graph.CurrentTrack?.Devices is { } d)
                {
                    if (n.Slot == Slot.MidiFx) d.MoveMidiEffect(n.SlotIndex, target);
                    else d.MoveAudioEffect(n.SlotIndex, target);
                }
                graph._savedPos.Clear();
                graph.Rebuild(); graph.Changed?.Invoke();
                return;
            }
            graph._savedPos[graph.PosKey(n)] = n.World;   // free reposition
        }

        // The pointer went away in the middle of a drag, or the graph was built again: nothing was dropped.
        private void Cancel(GNode n)
        {
            if (!IsActive) return;
            IsActive = false;
            graph._world.Children.Remove(_dropBar);
            Place(n, _origin);
        }

        private void Place(GNode n, Point at)
        {
            n.World = at;
            Canvas.SetLeft(n.View, at.X);
            Canvas.SetTop(n.View, at.Y);
            graph._edges.InvalidateVisual();
            graph._mini.InvalidateVisual();
        }

        // Target index within the node's lane, from its current X among same-slot siblings.
        private int LaneTarget(GNode n)
        {
            double cx = n.World.X + n.NodeWidth / 2;
            return graph._nodes.Count(s => s != n && s.Slot == n.Slot && s.World.X + s.NodeWidth / 2 < cx);
        }

        private void ShowDropBar(GNode n)
        {
            var others = graph._nodes.Where(x => x != n && x.Slot == n.Slot).OrderBy(x => x.World.X).ToList();
            graph._world.Children.Remove(_dropBar);
            if (others.Count == 0) return;
            int t = LaneTarget(n);
            double barX = t <= 0 ? others[0].World.X - GapX / 2
                : t >= others.Count ? others[^1].World.X + others[^1].NodeWidth + GapX / 2
                : (others[t - 1].World.X + others[t - 1].NodeWidth + others[t].World.X) / 2;
            _dropBar.Height = n.View.Bounds.Height > 0 ? n.View.Bounds.Height : 120;
            Canvas.SetLeft(_dropBar, barX - 1.5);
            Canvas.SetTop(_dropBar, others[0].World.Y);
            graph._world.Children.Add(_dropBar);
        }
    }
}
