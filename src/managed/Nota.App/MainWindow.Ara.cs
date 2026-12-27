// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// ARA plug-ins on audio clips (specs/155): Edit in and the plug-in's notes in the clip menu, the
// clip the plug-in shows, and renders that wait for an analysis.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation;

namespace Nota.App;

public partial class MainWindow
{
    private AraClips _ara = null!;

    /// <summary>What the window does with ARA plug-ins on audio clips.</summary>
    private sealed class AraClips
    {
        private readonly MainWindow w;

        public AraClips(MainWindow window)
        {
            w = window;
            (w.Timeline.Ara.EditInItems, w.Timeline.Ara.PluginNotesItem) = (EditInItems, PluginNotesItem);
        }

        private IReadOnlyList<Control> EditInItems(int trackId, int clipIndex) =>
            [.. w.Insertion.Plugins.Where(p => p is { HasAra: true, IsInstrument: false })
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(p => MenuKit.Item(p.Name, null, () => EditIn(p, trackId, clipIndex)))];

        // The plug-in goes first in the chain and gets every audio clip of the track. One that has them
        // already is only opened.
        private void EditIn(PluginEntry plugin, int trackId, int clipIndex)
        {
            if (w._vm is null || w.Engine.Tracks.FindById(trackId) is not { } track) return;
            w.Timeline.Select(trackId, clipIndex);
            int has = track.AraDeviceIndex;
            if (has >= 0 && track.Devices.GetAudioEffectPluginId(has) == plugin.Id)
            {
                w.ShowDevices(trackId);
                w._deviceChain?.Ara.Open(trackId, has);
            }
            else
                w.ApplyInsertResult(w.Insertion.Insert(new BrowserItem
                {
                    Name = plugin.Name, Format = plugin.Format, Vendor = plugin.Vendor, Category = plugin.Category,
                    Kind = BrowserItemKind.PluginEffect, CatalogIndex = plugin.Index, PluginId = plugin.Id,
                }, new InsertTarget(trackId, InsertPlacement.Insert, 0)));
            w._deviceChain?.Ara.FollowClip(trackId, clipIndex);
        }

        /// <summary>The chain opens the plug-in that has the picked clip on that clip.</summary>
        public void ShowSelected()
        {
            if (w.SelectedClip(out int track, out int clip, out bool midi) && !midi) w._deviceChain?.Ara.FollowClip(track, clip);
        }

        private Control? PluginNotesItem(int trackId, int clipIndex)
        {
            if (w.Engine.Tracks.FindById(trackId) is not { AraDeviceIndex: >= 0 and var device } track
                || !track.GetAraInfo(device).SharesNotes || track.GetAraClipInfo(clipIndex) is not { Plays: true, State: AraClipState.Playing })
                return null;
            string plugin = track.Devices.GetAudioEffectName(device);
            return MenuKit.Item(Loc.F("device.ara.notes_to_new_midi_track", plugin), null, () => PluginNotesToMidi(track, clipIndex, plugin));
        }

        private void PluginNotesToMidi(Track source, int clipIndex, string plugin)
        {
            if (!source.Clips.TryGetSnapshot(clipIndex, out var clip)) return;
            var notes = source.ReadAraNotes(clipIndex)
                .Select(n => (Start: Math.Max(0, n.StartBeat), End: Math.Min(clip.LengthBeats, n.StartBeat + n.LengthBeats), n.Pitch, n.Velocity))
                .Where(n => n.End - n.Start > 1e-4)
                .Select(n => new MidiNote(n.Pitch, n.Start, n.End - n.Start, n.Velocity)).ToArray();
            if (notes.Length == 0) { w.Status(Loc.F("device.ara.no_notes", plugin)); return; }
            var track = w.Engine.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            int midi = track.Clips.AddMidi(clip.StartBeat, Math.Max(0.25, clip.LengthBeats));
            track.Clips.SetNotes(midi, notes);
            w.Timeline.Refresh(); w.Timeline.Select(track.Id, midi); w.ShowDevices(track.Id); w._session?.Refresh();
            w.Status(Loc.Plural("device.ara.converted_notes", notes.Length));
        }

        /// <summary>Reserves the engine for a render, after the clips' analysis: one still being analysed would
        /// come out as recorded. Null when the user cancelled, or another render has it.</summary>
        public async Task<IDisposable?> BeginRenderAsync(string title)
        {
            if (w.Engine.Tracks.PendingAraClips > 0 && !await w.RunBlockingAsync(title, Loc.T("device.ara.waiting"), async (progress, cancelled) =>
                {
                    for (int left; (left = w.Engine.Tracks.PendingAraClips) > 0;)
                    {
                        progress.Report(ProgressReport.Indeterminate(Loc.Plural("device.ara.waiting_for_clips", left)));
                        await Task.Delay(100, cancelled);
                    }
                })) return null;
            return await w._vm!.TryBeginRenderAsync();
        }

        /// <summary>A plug-in the user just added opens: in ARA2 if it gets the track's clips, else in its own
        /// window (#250). One without an editor, or whose window fails, just stays closed: the card's Open
        /// editor reports the failure if asked.</summary>
        public void ShowAdded(int trackId, int deviceIndex)
        {
            if (w._deviceChain?.Ara.Open(trackId, deviceIndex) == true || w._vm?.Settings.Current.OpenPluginWindowOnInsert != true) return;
            try { w.Engine.Tracks.FindById(trackId)?.Devices.OpenPluginEditor(deviceIndex); }
            catch { /* no editor: nothing to open */ }
        }
    }
}
