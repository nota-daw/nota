// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.Infrastructure;

internal static class TemplateValidation
{
    // The project loader tolerates partial recovery. Templates must be complete
    // before any edit starts, including dependencies used only by Session clips.
    internal static void Validate(ProjectDocument doc, TemplateDocument metadata)
    {
        int count = doc.Tracks.Count;
        int endpoints = checked(count + metadata.External.Length);
        if (count == 0 || (metadata.CopyMedia && metadata.References.Count != 0))
            throw new InvalidDataException();

        void Endpoint(int index, int minimum = -1)
        {
            if (index < minimum || index >= endpoints) throw new InvalidDataException();
        }

        void Asset(string? key, bool embedded = false)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!metadata.Digests.ContainsKey(key) || (embedded && metadata.References.ContainsKey(key)))
                throw new InvalidDataException(key);
        }

        foreach (var item in doc.Scripting?.Devices ?? []) Asset(item.File, true);
        foreach (var item in doc.Scripting?.Samples ?? []) Asset(item.File, true);
        foreach (var (row, index) in doc.Tracks.Select((row, i) => (row, i)))
        {
            if (row.Type is not (0 or 1 or 3) || row.GroupId < -1 || row.GroupId >= count ||
                row.Sends.Length > 4 || row.RecordInput < -1 || row.RecordInput == 1)
                throw new InvalidDataException();
            var seen = new HashSet<int> { index };
            for (int parent = row.GroupId; parent >= 0; parent = doc.Tracks[parent].GroupId)
                if (parent >= count || !seen.Add(parent) || doc.Tracks[parent].Type != (int)TrackKind.Group)
                    throw new InvalidDataException();
            if (row.MainOutput is int output) Endpoint(output, -2);
            // An unset output follows the group bus. Explicit outputs can form
            // cycles even when the group hierarchy itself is valid.
            seen.Clear();
            for (int bus = index; bus >= 0 && bus < count;)
            {
                if (!seen.Add(bus)) throw new InvalidDataException(row.Name);
                var route = doc.Tracks[bus];
                bus = route.MainOutput ?? route.GroupId;
            }
            if (row.RecordInput >= 2) Endpoint(row.RecordInput - 2);
            Endpoint(row.MidiFrom);
            foreach (var source in row.MidiFromTracks ?? []) Endpoint(source, 0);
            foreach (var link in row.CvLinks) Endpoint(link.TargetTrack, -2);
            foreach (var nested in row.NestedSidechains ?? []) Endpoint(nested.Source);
            if ((row.Type == (int)TrackKind.Instrument) != (row.Instrument is not null))
                throw new InvalidDataException(row.Name);
            if (row.Instrument is { } instrument)
            {
                if (instrument.Kind == -1 ? string.IsNullOrEmpty(instrument.PluginId) :
                    instrument.Kind != -2 && !Enum.IsDefined((InstrumentKind)instrument.Kind)) throw new InvalidDataException(row.Name);
                if (instrument.Kind is 1 or 10 && instrument.Sampler is null) throw new InvalidDataException(row.Name);
                Endpoint(instrument.SidechainSource);
                Asset(instrument.Sampler?.Sample);
                Asset(instrument.State, true);
                foreach (var voice in instrument.VoiceSamples ?? []) Asset(voice.Sample);
                foreach (var table in instrument.Wavetables ?? []) Asset(table.Sample, true);
            }
            foreach (var device in row.Devices)
            {
                Endpoint(device.SidechainSource);
                Asset(device.State, true);
            }
            foreach (var device in row.MidiEffects) Asset(device.State, true);
            Asset(row.FrozenState, true);
            foreach (var clip in row.AudioClips) Asset(clip.Sample);
            foreach (var take in row.Takes ?? []) Asset(take.Sample);
            foreach (var slot in row.SessionSlots)
            {
                if (slot.Scene < 0) throw new InvalidDataException();
                Asset(slot.Audio?.Sample);
            }
            if (!metadata.IncludeContent && (row.AudioClips.Count != 0 || row.MidiClips.Count != 0 ||
                row.SessionSlots.Count != 0 || row.Takes is { Count: > 0 } || row.Automation.Count != 0))
                throw new InvalidDataException();
        }
    }
}
