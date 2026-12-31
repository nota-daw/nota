// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Infrastructure;
using static Nota.App.ClipEditorKit;
using ActionKind = Nota.App.PianoRollView.LiltAction;
using PitchState = Nota.App.PianoRollView.LiltState;

namespace Nota.App;

public sealed partial class ClipPropsView
{
    private Control PitchInspector(Control manual)
    {
        var speed = VibratoSlider(5.5, 1, 12, "0.00");
        var depth = VibratoSlider(35, 0, 100, "0");
        var human = VibratoSlider(.7, 0, 1, "0.00");
        var asym = VibratoSlider(.2, 0, 1, "0.00");
        var onset = VibratoSlider(150, 0, 2000, "0");
        var fadeIn = VibratoSlider(350, 0, 2000, "0");
        var fadeOut = VibratoSlider(250, 0, 2000, "0");
        var attack = VibratoSlider(.75, 0, 2, "0.00");
        var release = VibratoSlider(1, 0, 2, "0.00");
        var drift = VibratoSlider(.15, 0, 2, "0.00");
        var channel = VibratoSlider(1, 1, 16, "0");
        var range = VibratoSlider(2, 1, 96, "0");
        var cc = VibratoSlider(-1, -1, 119, "0");
        var status = RowLabel("", double.NaN);
        status.TextWrapping = TextWrapping.Wrap;
        status.IsVisible = false;
        void Status(string text)
        {
            status.Text = text;
            status.IsVisible = text.Length != 0;
        }

        bool mpe = false;
        var models = Path.Combine(AppContext.BaseDirectory, "LILT");
        IModelStore? Store() => App.Services?.GetService<IModelStore>();
        string? Runtime() => Store()?.RuntimePath ?? _roll.LiltRuntime;
        LiltControls Controls() => new(speed.Value + 1, depth.Value, human.Value, asym.Value,
            onset.Value / 1000, fadeIn.Value / 1000, fadeOut.Value / 1000,
            attack.Value, release.Value, drift.Value);
        float Route() => NoteBendRoute.Encode(mpe ? 0 : 1 + (int)Math.Round(channel.Value),
            1 + (int)Math.Round(range.Value), (int)Math.Round(cc.Value) - 1);

        // Keep one active render and the newest pointer position. The roll holds the
        // committed notes until release, so previews never build on the previous preview.
        CancellationTokenSource? running = null;
        Func<PitchState, PitchState>? queued = null;
        Func<PitchState, PitchState>? previousGesture = null;
        Func<PitchState, PitchState>? currentGesture = null;
        bool dragging = false;
        void CancelPreview()
        {
            queued = null;
            previousGesture = currentGesture = null;
            running?.Cancel();
            running = null;
            _roll.EndPitchPreview(false);
        }
        async void Preview(Func<PitchState, PitchState> edit)
        {
            if (!_roll.SelectedNotes().Any(n => _roll.LiltOf(n) != null)) return;
            var previous = previousGesture;
            queued = currentGesture = previous == null ? edit : s => edit(previous(s));
            if (running != null) return;
            using var request = new CancellationTokenSource();
            running = request;
            try
            {
                while (queued is { } change)
                {
                    queued = null;
                    string message = await _roll.EditLilt(ActionKind.Apply, Controls(), Route(), Runtime(),
                        models, change, request.Token);
                    if (request.IsCancellationRequested) return;
                    Status(message);
                    if (message.Length != 0) _roll.EndPitchPreview(false);
                }
            }
            finally
            {
                if (running == request)
                {
                    running = null;
                    if (!dragging) _roll.EndPitchPreview(true);
                }
            }
        }
        void Bind(MiniFader fader, Func<LiltControls, double, LiltControls> set)
        {
            fader.GestureBegin += () =>
            {
                KeepRunning();
                dragging = true;
            };
            fader.ValueChanged += value => Preview(s => s with { Controls = set(s.Controls, value) });
            fader.GestureEnd += () => dragging = false;
            fader.GestureEnd += ValueGrab.Kept(() => { if (running == null) _roll.EndPitchPreview(true); }, TakeBack);
        }
        // What an earlier drag is still rendering stays.
        void TakeBack() { if (previousGesture == null) CancelPreview(); else Preview(s => s); }
        void KeepRunning() => previousGesture = running == null ? null : currentGesture;
        Bind(depth, (p, v) => p with { Depth = v });
        Bind(speed, (p, v) => p with { Speed = v + 1 });
        Bind(human, (p, v) => p with { Humanization = v });
        Bind(asym, (p, v) => p with { Asymmetry = v });
        Bind(onset, (p, v) => p with { Onset = v / 1000 });
        Bind(fadeIn, (p, v) => p with { FadeIn = v / 1000 });
        Bind(fadeOut, (p, v) => p with { FadeOut = v / 1000 });
        Bind(attack, (p, v) => p with { Attack = v });
        Bind(release, (p, v) => p with { Release = v });
        Bind(drift, (p, v) => p with { Drift = v });
        void UpdateRoute()
        {
            // Commit a discrete MIDI destination on release. Sweeping the fader
            // must not send pitch to every controller that the pointer crosses.
            KeepRunning();
            var route = Route();
            Preview(s => s with { Route = route });
        }
        foreach (var destination in new[] { channel, range, cc })
        {
            bool moved = false;
            destination.ValueChanged += _ => moved = true;
            destination.GestureEnd += ValueGrab.Kept(() =>
            {
                if (moved) UpdateRoute();
                moved = false;
            }, () => moved = false);
        }
        Action sync = () => { };
        var mode = SwitchRow(Loc.T("clip_props.lilt_mpe"), () => mpe, () =>
        {
            mpe = !mpe;
            channel.IsEnabled = !mpe;
            range.Value = mpe ? 47 : 1;
            sync();
            UpdateRoute();
        }, out sync);
        ToolTip.SetTip(mode, Loc.T("clip_props.lilt_mpe_tip"));
        ToolTip.SetTip(cc, Loc.T("clip_props.lilt_cc_tip"));
        ToolTip.SetTip(range, Loc.T("clip_props.lilt_range_tip"));
        var panel = new StackPanel { Spacing = 4 };
        var install = new Button { Content = Loc.T("clip_props.lilt_install"), IsVisible = false };
        install.Click += async (_, _) =>
        {
            panel.IsEnabled = false;
            try
            {
                var store = App.Services.GetRequiredService<IModelStore>();
                Status(Loc.T("clip_props.lilt_installing"));
                await store.InstallAsync(AiModels.Runtime);
                install.IsVisible = false;
                Status("");
            }
            catch (StoreException ex) { Status(ex.Message); }
            finally { panel.IsEnabled = true; }
        };

        Button Command(string label, ActionKind action) => ClipEditorKit.Button(label, async () =>
        {
            CancelPreview();
            panel.IsEnabled = false;
            try
            {
                string? runtime = Runtime();
                bool needsRuntime = action is not (ActionKind.Remove or ActionKind.Bypass);
                install.IsVisible = needsRuntime && runtime == null && Store()?.Runtime != null;
                if (install.IsVisible) { Status(Loc.T("clip_props.lilt_needs_runtime")); return; }
                Status(Loc.T("clip_props.lilt_working"));
                Status(await _roll.EditLilt(action, Controls(), Route(), runtime, models));
            }
            finally { panel.IsEnabled = true; }
        });

        var generate = Command(Loc.T("clip_props.lilt_apply"), ActionKind.Apply);
        ToolTip.SetTip(generate, Loc.T("clip_props.lilt_apply_tip"));
        var bypass = Command(Loc.T("clip_props.lilt_bypass"), ActionKind.Bypass);
        var retakes = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                RowLabel(Loc.T("clip_props.lilt_retake"), double.NaN),
                Pair(Command(Loc.T("clip_props.lilt_vibrato"), ActionKind.Vibrato),
                    Command(Loc.T("clip_props.lilt_drift"), ActionKind.Drift)),
                Pair(Command(Loc.T("clip_props.lilt_attack"), ActionKind.Attack),
                    Command(Loc.T("clip_props.lilt_release"), ActionKind.Release)),
                Pair(bypass, Command(Loc.T("clip_props.lilt_remove"), ActionKind.Remove)),
            },
        };
        panel.Children.AddRange(new Control[]
        {
            Row(Loc.T("clip_props.vibrato_depth"), depth), Row(Loc.T("clip_props.vibrato_rate"), speed),
            Row(Loc.T("clip_props.lilt_human"), human), Row(Loc.T("clip_props.lilt_asym"), asym),
            Row(Loc.T("clip_props.vibrato_delay"), onset), Row(Loc.T("clip_props.lilt_in"), fadeIn),
            Row(Loc.T("clip_props.lilt_out"), fadeOut), Row(Loc.T("clip_props.lilt_attack"), attack),
            Row(Loc.T("clip_props.lilt_release"), release), Row(Loc.T("clip_props.lilt_drift"), drift),
            mode, Row(Loc.T("clip_props.lilt_channel"), channel), Row(Loc.T("clip_props.lilt_range"), range),
            Row(Loc.T("clip_props.lilt_cc"), cc), generate, install, status, retakes,
        });
        int last = -1;
        void Refresh()
        {
            CancelPreview();
            var selected = _roll.SelectedNotes();
            var first = selected.FirstOrDefault(n => _roll.LiltOf(n) != null);
            int id = first.ExpressionId;
            if (last == id) return;
            last = id;
            var state = _roll.LiltOf(first);
            retakes.IsVisible = state != null;
            bypass.Content = state?.Bypassed == true ? Loc.T("clip_props.lilt_resume") : Loc.T("clip_props.lilt_bypass");
            if (state == null) return;
            var p = state.Controls;
            speed.Value = p.Speed - 1;
            depth.Value = p.Depth;
            human.Value = p.Humanization;
            asym.Value = p.Asymmetry;
            onset.Value = p.Onset * 1000;
            fadeIn.Value = p.FadeIn * 1000;
            fadeOut.Value = p.FadeOut * 1000;
            attack.Value = p.Attack;
            release.Value = p.Release;
            drift.Value = p.Drift;
            var route = NoteBendRoute.Decode(state.Route);
            mpe = route.Channel == 0;
            sync();
            channel.IsEnabled = !mpe;
            channel.Value = route.Channel - 1;
            range.Value = route.Range - 1;
            cc.Value = route.Controller + 1;
        }
        _roll.Changed += Refresh;
        Refresh();
        manual.IsVisible = false;
        Action syncMode = () => { };
        var toggle = SwitchRow(Loc.T("clip_props.lilt_title"), () => panel.IsVisible, () =>
        {
            CancelPreview();
            panel.IsVisible = !panel.IsVisible;
            manual.IsVisible = !panel.IsVisible;
            syncMode();
        }, out syncMode);
        return new StackPanel { Spacing = 4, Children = { toggle, panel, manual } };
    }
}
