// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The ADSR of an audio clip, in the clip editor's side panel (specs/148; moved out of the editor):
// Attack, Decay, Sustain and Release with a curve each, and Reset. Times run on a square-law
// slider over the clip's length, so short attacks stay fine-grained.

using System;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal sealed class ClipAdsrPanel
{
    private const double LabelW = 52, ValueW = 52;

    private readonly Func<ClipAdsrSettings> _get;
    private readonly Action<ClipAdsrSettings> _commit;
    private readonly Func<double> _beats, _bpm;
    private readonly CurveColumn _curves;
    private readonly Action[] _sync;

    /// <param name="preview">Shows a shape before it is written.</param>
    /// <param name="beats">The clip's length.</param>
    public ClipAdsrPanel(Func<ClipAdsrSettings> get, Action<ClipAdsrSettings> preview, Action<ClipAdsrSettings> commit, Func<double> beats, Func<double> bpm)
    {
        (_get, _commit, _beats, _bpm) = (get, commit, beats, bpm);
        _curves = new CurveColumn(get, preview, commit);
        var attack = Time(Loc.T("common.attack"), a => a.AttackBeats, beat => Drag(AdsrHandle.Attack, beat, get().Sustain),
            a => ClipAdsrKit.Reset(AdsrHandle.Attack, a), out var syncAttack);
        var decay = Time(Loc.T("common.decay"), a => a.DecayBeats, beat => Drag(AdsrHandle.DecaySustain, get().AttackBeats + beat, get().Sustain),
            a => a with { DecayBeats = 0, DecayCurve = 0 }, out var syncDecay);
        var sustain = ClipEditorKit.SliderRow(Loc.T("common.sustain"), LabelW, () => get().Sustain,
            v => Drag(AdsrHandle.DecaySustain, get().AttackBeats + get().DecayBeats, v), () => ClipAdsrKit.SustainText(get().Sustain), out var syncSustain,
            reset: () => commit(get() with { Sustain = 1f }), valueW: ValueW);
        var release = Time(Loc.T("common.release"), a => a.ReleaseBeats, beat => Drag(AdsrHandle.Release, beats() - beat, get().Sustain),
            a => ClipAdsrKit.Reset(AdsrHandle.Release, a), out var syncRelease);
        _sync = [syncAttack, syncDecay, syncSustain, syncRelease, _curves.Sync];
        var reset = ClipEditorKit.Button(Loc.T("audio_clip_editor.reset"), () => commit(ClipAdsrSettings.Identity));
        ToolTip.SetTip(reset, Loc.T("audio_clip_editor.play_the_whole_sample_at"));
        View = _curves.Panel(attack, decay, sustain, release, reset);
    }

    public Control View { get; }

    /// <summary>Shows the clip's values.</summary>
    public void Sync() { foreach (var sync in _sync) sync(); }

    /// <summary>Drops a drag on a curve cell. False when none is held.</summary>
    public bool Cancel() => _curves.Cancel();

    private Control Time(string name, Func<ClipAdsrSettings, double> read, Action<double> write, Func<ClipAdsrSettings, ClipAdsrSettings> reset, out Action sync)
        => ClipEditorKit.SliderRow(name, LabelW, () => _beats() > 0 ? Math.Sqrt(Math.Clamp(read(_get()) / _beats(), 0, 1)) : 0,
            v => write(v * v * _beats()), () => NotaNum.Time(read(_get()) * 60.0 / Math.Max(1, _bpm())), out sync,
            reset: () => _commit(reset(_get())), valueW: ValueW);

    // A slider moves one stage the way its handle would (it stops at its neighbours).
    private void Drag(AdsrHandle handle, double beat, double level) => _commit(ClipAdsrKit.Drag(handle, _get(), beat, level, _beats()));
}
