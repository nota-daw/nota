// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MIDI output roles (specs/115 US4): the project's named destinations, such as "Stage Synth",
// that External MIDI tracks follow. Here a role is added, renamed, bound to an output, rebound
// (with the tracks it will move listed first, and only while the transport is stopped — FR-015)
// or deleted (refused while tracks still follow it). Each edit is one undo step.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application.Localization;
using Nota.Application.Midi;
using Nota.Engine;

namespace Nota.App;

public sealed class MidiRolesWindow : NotaWindow
{
    private readonly TrackCollection _tracks;
    private readonly MidiIo _midi;
    private readonly Transport _transport;
    private readonly Action? _edited;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly TextBlock _status = new() { FontSize = 10, Foreground = NotaPalette.TextTertiary, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel _confirm = new() { Spacing = 8, IsVisible = false };

    public MidiRolesWindow(TrackCollection tracks, MidiIo midi, Transport transport, Action? edited = null)
    {
        _tracks = tracks;
        _midi = midi;
        _transport = transport;
        _edited = edited;
        Title = Loc.T("midi_roles.title");
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.BgApp;

        var add = new Button { Content = Loc.T("midi_roles.add"), Classes = { "ghost" } };
        add.Click += (_, _) => Try(() =>
        {
            int n = 1;
            string name;
            do name = Loc.F("midi_roles.new_role_n", n++); while (MidiOutputRoles.CheckName(_midi, name) is not null);
            MidiOutputRoles.Create(_midi, name);
        });
        var close = new Button { Content = Loc.T("common.close"), Classes = { "primary" } };
        close.Click += (_, _) => Close();

        SetBody(new StackPanel
        {
            Margin = new Thickness(20), Spacing = 14,
            Children =
            {
                new TextBlock { Text = Loc.T("midi_roles.caption"), Classes = { "Caption" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new ScrollViewer { MaxHeight = 360, Content = _rows },
                _confirm,
                _status,
                new DockPanel
                {
                    Children =
                    {
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { add } },
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { close } },
                    },
                },
            },
        });
        Rebuild();
    }

    private void Try(Action a)
    {
        try { a(); _status.Text = ""; _edited?.Invoke(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { _status.Text = ex.Message; }
        Rebuild();
    }


    // The rebind preview (FR-015): which tracks move, then Rebind or Cancel.
    private void Confirm(string text, Action yes)
    {
        _confirm.Children.Clear();
        var go = new Button { Content = Loc.T("midi_roles.rebind"), Classes = { "primary" } };
        var no = new Button { Content = Loc.T("common.cancel"), Classes = { "ghost" } };
        go.Click += (_, _) => { _confirm.IsVisible = false; yes(); };
        no.Click += (_, _) => { _confirm.IsVisible = false; Rebuild(); };
        _confirm.Children.Add(new TextBlock { Text = text, FontSize = 11, Foreground = NotaPalette.TextPrimary, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        _confirm.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { go, no } });
        _confirm.IsVisible = true;
    }

    private void Rebuild()
    {
        _rows.Children.Clear();
        var roles = _midi.GetRoles();
        if (roles.Count == 0)
            _rows.Children.Add(new TextBlock { Text = Loc.T("midi_roles.none"), Foreground = NotaPalette.TextTertiary, FontSize = 10 });
        foreach (var r in roles) _rows.Children.Add(Row(r));
    }

    private Control Row(MidiRoleInfo role)
    {
        string boundUid = role.OutputUid ?? "";
        string boundName = role.OutputName ?? "";
        var name = new TextBox { Classes = { "field" }, Text = role.Name, Width = 150, MaxLength = MidiOutputRoles.MaxNameLength };
        name.LostFocus += (_, _) => { if (name.Text is { } t && t.Trim() != role.Name) Try(() => MidiOutputRoles.Rename(_midi, role.Id, t)); };

        // The output picker: the bound output first when it isn't connected, kept by its name.
        var outputs = _midi.GetOutputs().ToList();
        var pick = new ComboBox { Width = 200 };
        var uids = new System.Collections.Generic.List<string> { "" };
        pick.Items.Add(Loc.T("midi_roles.unbound"));
        if (boundUid.Length > 0 && outputs.All(o => o.Uid != boundUid))
        {
            uids.Add(boundUid);
            pick.Items.Add(Loc.F("device.external_midi.missing_output", boundName.Length > 0 ? boundName : boundUid));
        }
        foreach (var o in outputs) { uids.Add(o.Uid); pick.Items.Add(o.Name); }
        pick.SelectedIndex = Math.Max(0, uids.IndexOf(boundUid));
        bool playing = _transport.IsPlaying;
        pick.IsEnabled = !playing;   // a rebind waits for the transport to stop (FR-015)
        var users = MidiOutputRoles.UsedBy(_tracks, role.Id).Select(id => _tracks.FindById(id)?.Name ?? "").ToList();
        ToolTip.SetTip(pick, playing ? Loc.T("midi_roles.stop_to_rebind")
            : users.Count > 0 ? Loc.F("midi_roles.rebind_moves", string.Join(", ", users)) : null);
        pick.SelectionChanged += (_, _) =>
        {
            int i = pick.SelectedIndex;
            if (i < 0 || i >= uids.Count || uids[i] == boundUid) return;
            string uid = uids[i];
            string outName = outputs.FirstOrDefault(o => o.Uid == uid).Name ?? "";
            // A role nobody follows just binds; one tracks follow shows them first (FR-015).
            if (users.Count == 0) { Try(() => MidiOutputRoles.Rebind(_transport, _midi, role.Id, uid, outName)); return; }
            Confirm(Loc.F("midi_roles.confirm_rebind", role.Name, outName.Length > 0 ? outName : uid, string.Join(", ", users)), () =>
            {
                Try(() => MidiOutputRoles.Rebind(_transport, _midi, role.Id, uid, outName));
                _status.Text = Loc.F("midi_roles.moved", string.Join(", ", users));
            });
        };

        var delete = new Button { Content = Loc.T("common.delete"), Classes = { "ghost" } };
        delete.Click += (_, _) => Try(() => MidiOutputRoles.Delete(_tracks, _midi, role.Id));
        var used = new TextBlock
        {
            Text = users.Count == 0 ? Loc.T("midi_roles.unused") : Loc.F("midi_roles.used_by", string.Join(", ", users)),
            FontSize = 10, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
        };
        return new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { name, pick, delete } },
                used,
            },
        };
    }
}
