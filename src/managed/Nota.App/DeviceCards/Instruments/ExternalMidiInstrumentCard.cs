// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — External MIDI (specs/115): the instrument that plays a synth over a MIDI
// output. Its card picks the output and the channel and says whether the notes get there. A port
// that isn't connected stays chosen under the name it had (FR-006): nothing stands in for it.
// Every pick makes a new instance in the engine (one undo step), so the card rebuilds after it.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Engine;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class ExternalMidiInstrumentCard : IInstrumentCard
{
    public bool BodyOnly => true;
    public double CardWidth => 260;
    public string Subtitle => Loc.T("device.external_midi.subtitle");

    public Control Build(DeviceCardContext ctx)
    {
        var track = ctx.TargetTrack;
        var midi = ctx.Midi;
        var dest = track?.GetExternalMidi() ?? new ExternalMidiInfo("", 1, "", "");

        var status = new TextBlock
        {
            Text = StatusText(track), TextWrapping = TextWrapping.Wrap,
            FontSize = NotaType.DeviceBody, Foreground = NotaPalette.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ctx.AddDeviceRefresher(() =>
        {
            string now = StatusText(track);
            if (status.Text != now) status.Text = now;
        });

        var connection = new DockPanel();
        var portIcon = new Glyph(GlyphKind.MidiPort, 14)
        {
            Foreground = NotaPalette.TextTertiary, Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(portIcon, Dock.Left);
        connection.Children.Add(portIcon);
        connection.Children.Add(status);
        var body = new StackPanel
        {
            Spacing = NotaSpace.DeviceInsetWide,
            Children =
            {
                DestinationField(Loc.T("device.external_midi.output"), OutputText(midi, dest), () => OutputMenu(ctx, dest)),
                DestinationField(Loc.T("device.external_midi.channel"), ChannelText(dest.Channel), () => ChannelMenu(ctx, dest)),
                new Border
                {
                    BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0),
                    Padding = new Thickness(0, NotaSpace.DeviceInsetWide, 0, 0), Child = connection,
                },
            },
        };
        var section = Section(body);
        section.Padding = new Thickness(12);
        return new Border
        {
            Padding = new Thickness(12), VerticalAlignment = VerticalAlignment.Center, Child = section,
        };
    }

    private static Control DestinationField(string label, string value, Func<MenuFlyout> menu)
    {
        var content = new DockPanel();
        var chevron = new Glyph(GlyphKind.ChevronDown, 8)
        {
            Foreground = NotaPalette.TextTertiary, Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(chevron, Dock.Right);
        content.Children.Add(chevron);
        content.Children.Add(new TextBlock
        {
            Text = value, FontSize = NotaType.DeviceValue, Foreground = NotaPalette.TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        });
        var button = new Button
        {
            Classes = { "chip" }, Content = content, Height = NotaSize.Dropdown, MinHeight = 0,
            CornerRadius = NotaRadius.Field, Padding = new Thickness(8, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(button, label + ", " + value);
        ToolTip.SetTip(button, value);
        button.Click += (_, _) => menu().ShowAt(button);

        return new StackPanel
        {
            Spacing = NotaSpace.DeviceHair,
            Children =
            {
                new TextBlock { Text = label, FontSize = NotaType.RowLabel, Foreground = NotaPalette.TextSecondary },
                button,
            },
        };
    }

    // ---- text ------------------------------------------------------------------------------

    private static string OutputText(MidiIo? midi, ExternalMidiInfo d)
    {
        // A role shows itself and the port it is bound to: "Stage Synth → Port X" (FR-014).
        if (midi is null) return Loc.T("device.external_midi.no_output");
        if (d.RoleId.Length > 0 && midi.GetRoles().FirstOrDefault(r => r.Id == d.RoleId) is { } role)
            return role.OutputUid.Length == 0 ? Loc.F("device.external_midi.role_unbound", role.Name)
                : Loc.F("device.external_midi.role_port", role.Name, PortName(midi, role.OutputUid, role.OutputName));
        if (d.OutputUid.Length == 0) return Loc.T("device.external_midi.no_output");
        var connected = midi.GetOutputs().FirstOrDefault(o => o.Uid == d.OutputUid);
        return connected.Uid is not null ? connected.Name : (d.OutputName.Length > 0 ? d.OutputName : d.OutputUid);
    }

    internal static string ChannelText(int channel) =>
        channel == Nota.Engine.ExternalMidiInfo.KeepChannels ? Loc.T("device.external_midi.keep_channels") : Loc.F("device.external_midi.channel_n", channel);

    private static string StatusText(Track? track)
    {
        if (track is not { IsAvailable: true }) return Loc.T("device.external_midi.choose_output");
        int s = track.ExternalMidiStatus;
        string text = s switch
        {
            1 => Loc.T("device.external_midi.sending"),
            2 => Loc.T("device.external_midi.not_connected"),
            _ => Loc.T("device.external_midi.choose_output"),
        };
        uint dropped = track.ExternalMidiDropped;
        return dropped > 0 ? text + " · " + Loc.F("device.external_midi.dropped", dropped) : text;
    }

    // ---- menus -----------------------------------------------------------------------------

    private static string PortName(MidiIo midi, string uid, string saved)
    {
        var o = midi.GetOutputs().FirstOrDefault(x => x.Uid == uid);
        return o.Uid is not null ? o.Name : saved.Length > 0 ? saved : uid;
    }

    private static MenuFlyout OutputMenu(DeviceCardContext ctx, ExternalMidiInfo d)
    {
        var f = new MenuFlyout();
        if (ctx.Midi is not { } midi) return f;
        // Roles first (specs/115 US4): picking one makes the track follow it.
        foreach (var r in midi.GetRoles())
        {
            string id = r.Id;
            string text = r.OutputUid.Length == 0 ? Loc.F("device.external_midi.role_unbound", r.Name)
                : Loc.F("device.external_midi.role_port", r.Name, PortName(midi, r.OutputUid, r.OutputName));
            f.Items.Add(MenuKit.Item(text, d.RoleId == id ? GlyphKind.Check : null, () =>
            {
                if (ctx.TargetTrack is { } track)
                    Nota.Application.Midi.MidiOutputRoles.Assign(midi, track, id);
                ctx.NotifyChanged();
                ctx.RequestRebuild();
            }));
        }
        f.Items.Add(MenuKit.Item(Loc.T("device.external_midi.manage_roles"), null, () =>
        {
            if (ctx.Tracks is not { } tracks || ctx.Transport is not { } transport) return;
            var owner = (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            var win = new MidiRolesWindow(tracks, midi, transport, () => { ctx.NotifyChanged(); });
            win.Closed += (_, _) => ctx.RequestRebuild();
            if (owner is not null) _ = win.ShowDialog(owner);
            else win.Show();
        }));
        f.Items.Add(new Separator());
        var outputs = midi.GetOutputs();
        // The saved port first when it isn't connected: still chosen, shown by its saved name.
        if (d.RoleId.Length == 0 && d.OutputUid.Length > 0 && !outputs.Any(o => o.Uid == d.OutputUid))
            f.Items.Add(MenuKit.Item(Loc.F("device.external_midi.missing_output", d.OutputName.Length > 0 ? d.OutputName : d.OutputUid),
                GlyphKind.Check, null, null, enabled: false));
        foreach (var o in outputs)
        {
            var mi = MenuKit.Item(o.Name, d.RoleId.Length == 0 && o.Uid == d.OutputUid ? GlyphKind.Check : null,
                () => Set(ctx, o.Uid, o.Name, d.Channel));
            f.Items.Add(mi);
        }
        if (outputs.Count == 0)
            f.Items.Add(MenuKit.Item(Loc.T("device.external_midi.no_outputs_connected"), null, null, null, enabled: false));
        f.Items.Add(new Separator());
        f.Items.Add(MenuKit.Item(Loc.T("device.external_midi.none"), d.OutputUid.Length == 0 ? GlyphKind.Check : null,
            () => Set(ctx, "", "", d.Channel)));
        return f;
    }

    private static MenuFlyout ChannelMenu(DeviceCardContext ctx, ExternalMidiInfo d)
    {
        var f = new MenuFlyout();
        for (int c = 1; c <= 16; c++)
        {
            int ch = c;
            f.Items.Add(MenuKit.Item(ChannelText(ch), d.Channel == ch ? GlyphKind.Check : null,
                () => SetChannel(ctx, ch)));
        }
        f.Items.Add(new Separator());
        f.Items.Add(MenuKit.Item(ChannelText(Nota.Engine.ExternalMidiInfo.KeepChannels),
            d.Channel == Nota.Engine.ExternalMidiInfo.KeepChannels ? GlyphKind.Check : null,
            () => SetChannel(ctx, Nota.Engine.ExternalMidiInfo.KeepChannels)));
        return f;
    }

    // A port picked by hand leaves any role it followed (specs/115 US4: a role is picked as a role).
    private static void Set(DeviceCardContext ctx, string uid, string name, int channel)
    {
        if (ctx.TargetTrack is not { IsAvailable: true } track) return;
        var cur = track.GetExternalMidi();
        if (cur is { } c && c.OutputUid == uid && c.Channel == channel && c.RoleId.Length == 0) return;
        track.SetExternalMidi(uid, channel, name, "");
        ctx.NotifyChanged();
        ctx.RequestRebuild();
    }

    // A channel pick changes only the channel: the output, and any role the track follows, stay.
    private static void SetChannel(DeviceCardContext ctx, int channel)
    {
        if (ctx.TargetTrack is not { IsAvailable: true } track) return;
        if (track.GetExternalMidi() is not { } cur || cur.Channel == channel) return;
        track.SetExternalMidi(cur.OutputUid, channel, cur.OutputName, cur.RoleId);
        ctx.NotifyChanged();
        ctx.RequestRebuild();
    }
}
