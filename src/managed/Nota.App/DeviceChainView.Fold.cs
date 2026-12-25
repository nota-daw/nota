// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — folding a card into a narrow strip (specs/022), so a long chain fits
// the panel. A double-click on a card's header (or "Fold" in its menu) folds it; the strip
// keeps the bypass switch on top and the name, rotated to read top to bottom, and still
// selects, opens the device menu and drags like the card. A double-click on it unfolds.
// The fold lives on the engine's device (beside bypass), so it follows moves and undo, and
// it is saved with the project. A folded card's body is not built.

using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using static Nota.App.DeviceCardKit;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class DeviceChainView
{
    // The strip's width: the "+" key's, just room for the bypass switch and a rotated name.
    internal const double FoldedW = 28;

    private bool IsFolded(ChainKind k, int di)
        => CurrentDevices is { } d && (k == ChainKind.Midi ? d.IsMidiEffectFolded(di) : d.IsDeviceFolded(di));

    private void SetFolded(ChainKind k, int di, bool folded)
    {
        if (CurrentDevices is not { } d) return;
        if (k == ChainKind.Midi) d.SetMidiEffectFolded(di, folded);
        else d.SetDeviceFolded(di, folded);
        Rebuild();
    }

    // True when the pointer event started on `control` or inside it (a header control the
    // fold double-click must leave alone).
    private static bool Within(object? source, Control? control)
        => control is not null && source is Visual v && (ReferenceEquals(v, control) || v.GetVisualAncestors().Contains<Visual>(control));

    private Control FoldedStrip(ChainKind k, int di, string name, bool bypassable, bool bypassed)
    {
        bool movable = k != ChainKind.Instrument;   // the instrument is the track's, not a chain slot
        var power = new Border { Height = SwitchTrack.H, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 6) };
        if (bypassable)
        {
            var bypass = new SwitchTrack { IsOn = !bypassed, Cursor = new Cursor(StandardCursorType.Hand) };
            ToolTip.SetTip(bypass, bypassed ? Loc.T("device_chain.bypassed_click_to_enable") : Loc.T("device_chain.active_click_to_bypass"));
            bypass.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(bypass).Properties.IsLeftButtonPressed) return;
                e.Handled = true;   // not a drag, not a selection click, not a fold toggle
                if (CurrentDevices is not { } d) return;
                if (k == ChainKind.Midi) d.SetMidiEffectBypassed(di, !bypassed);
                else d.SetAudioEffectBypassed(di, !bypassed);
                Rebuild(); Changed?.Invoke();
            };
            power.Child = bypass;
        }
        var label = new TextBlock
        {
            Text = name, FontSize = NotaType.DeviceName, FontWeight = FontWeight.SemiBold,
            Foreground = bypassed ? TextTertiary : TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // Rotated a quarter turn clockwise, so the name reads top to bottom down the strip.
        var rotated = new LayoutTransformControl
        {
            LayoutTransform = new RotateTransform(90), Child = label,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
        };
        DockPanel.SetDock(power, Dock.Top);
        // The Remove control (#110) at the strip's foot; on the instrument it clears the slot (#451).
        var remove = RemoveButton(k == ChainKind.Instrument ? Loc.T("device_chain.remove_instrument") : Loc.T("device_chain.remove_device"), () => RemoveDeviceAt(k, di));
        DockPanel.SetDock(remove, Dock.Bottom);
        var strip = new Border
        {
            Background = ShellHdr, BorderBrush = BorderDef, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Card, ClipToBounds = true,
            Padding = new Thickness(0, 0, 0, 8),
            Child = new DockPanel { LastChildFill = true, Children = { power, remove, rotated } },
            Cursor = movable ? new Cursor(StandardCursorType.SizeAll) : null,
        };
        strip.BindResource(Border.BoxShadowProperty, "Shadow.Raised");
        ToolTip.SetTip(strip, Loc.F("device_chain.fold.double_click_to_unfold", name));

        const double RingGap = 3;   // the same focus ring as the full card (BuildCardShell)
        var selRing = new Border
        {
            BorderBrush = Brass, BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(NotaRadius.CardValue + RingGap), Margin = new Thickness(-RingGap),
            IsHitTestVisible = false, IsVisible = IsSelected(k, di),
        };
        _selRings.Add(selRing);
        var card = new Border { Width = FoldedW, Height = CardH, Child = new Panel { Children = { strip, selRing } } };

        void Menu(MenuFlyout flyout)
        {
            flyout.Items.Add(MenuKit.Item(Loc.T("device_chain.fold.unfold"), null, () => SetFolded(k, di, false)));
            flyout.Items.Add(new Separator());
        }
        strip.PointerPressed += (_, e) =>
        {
            var pt = e.GetCurrentPoint(strip).Properties;
            if (pt.IsRightButtonPressed) { ShowDeviceContextMenu(strip, k, di, Menu); return; }
            if (!pt.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) { e.Handled = true; SetFolded(k, di, false); return; }
            SelectDevice(k, di, e.KeyModifiers);
        };
        HookDeviceDrag(strip, card, k, di);   // the instrument's strip drags onto other tracks only
        NotaTextSize.SetFixed(card, true);   // as the full card: its text keeps its size
        return card;
    }
}
