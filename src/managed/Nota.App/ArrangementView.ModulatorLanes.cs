// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Lanes on Modular's CV nodes (specs/164), as the Arrangement's target menu and rows need them:
// the node a row drives, the menu's entries and labels, and a row whose node was deleted.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private sealed class ModulatorLanes(ArrangementView view)
    {
        public ModulatorKind KindOf(TrackVM t)
            => view._engine?.Tracks.FindById(t.Id)?.Modulation.GetKindById(t.AutoDeviceIndex) ?? (ModulatorKind)(-1);

        // The node a row's lane drove was deleted: the row goes back to Volume, as for a removed device.
        public void Resync(TrackVM t)
        {
            if (t.AutoTarget != AutomationTarget.ModulatorParameter || ModulatorFields.TryGet(KindOf(t), t.AutoParamIndex, out _)) return;
            (t.AutoTarget, t.AutoDeviceIndex, t.AutoParamIndex) = (AutomationTarget.Volume, -1, -1);
            view._autoTargets[t.Id] = (AutomationTarget.Volume, -1, -1, "", -1, -1, -1);
        }

        /// <summary>The menu's quick entry for an automated node field or device parameter.</summary>
        public (string Key, Action Apply) QuickEntry(TrackVM t, AutomationLaneInfo info)
        {
            var (target, owner, param) = (info.Target, info.DeviceIndex, info.ParameterIndex);
            return target == AutomationTarget.ModulatorParameter
                ? ($"CV:{owner}:{param}", () => view.SetAutoTarget(t, target, owner, param))
                : ($"D:{owner}:{param}", () => view.SetAutoTarget(t, AutomationTarget.DeviceParameter, owner, param));
        }

        public string QuickLabel(Track track, AutomationLaneInfo info, AutomationLanes lanes, int index)
        {
            if (info.Target != AutomationTarget.ModulatorParameter) return Label(track.Devices, info, lanes, index);
            var kind = track.Modulation.GetKindById(info.DeviceIndex);
            return $"{ModulatorText.Node(kind, info.DeviceIndex)} · {ModulatorText.Field(kind, info.ParameterIndex)}";
        }

        // Human-readable "Device · Param" label for an existing lane (used in the quick-access section).
        private string Label(DeviceChain devices, AutomationLaneInfo info, AutomationLanes lanes, int laneIndex) => info.Target switch
        {
            AutomationTarget.Volume => Loc.T("common.volume"),
            AutomationTarget.Pan => Loc.T("common.pan"),
            AutomationTarget.Tempo => Loc.T("tempo.target"),
            AutomationTarget.Send => Loc.F("arrangement.send", SendLetter(info.DeviceIndex), view.SendBusName(info.DeviceIndex)),
            AutomationTarget.MidiController => MidiController.Label(info.ParameterIndex),
            AutomationTarget.MidiEffectParameter => $"{devices.GetMidiEffectName(info.DeviceIndex)} · {devices.GetMidiEffectParameterName(info.DeviceIndex, info.ParameterIndex)}",
            AutomationTarget.PluginParameter => $"{devices.GetAudioEffectName(info.DeviceIndex)} · {PluginParamNameById(devices, info.DeviceIndex, lanes.GetParameterId(laneIndex))}",
            _ => $"{devices.GetAudioEffectName(info.DeviceIndex)} · {devices.GetAudioEffectParameterName(info.DeviceIndex, info.ParameterIndex)}",
        };

        /// <summary>The track's CV nodes, a submenu of fields each.</summary>
        public void AddTargets(ItemCollection items, TrackVM t, HashSet<string> automated)
        {
            if (view._engine?.Tracks.FindById(t.Id)?.Modulation is not { } nodes) return;
            bool first = true;
            for (int i = 0; i < nodes.Count; i++)
            {
                int id = nodes.GetIdAt(i);
                var kind = nodes.GetKindById(id);
                if (ModulatorFields.Of(kind) is not { Count: > 0 } fields) continue;
                if (first) { items.Add(new Separator()); first = false; }
                var menu = new MenuItem { Header = ModulatorText.Node(kind, id) };
                foreach (var f in fields)
                    menu.Items.Add(view.Leaf(ModulatorText.Field(kind, f.Id), $"CV:{id}:{f.Id}",
                        () => view.SetAutoTarget(t, AutomationTarget.ModulatorParameter, id, f.Id), automated));
                items.Add(menu);
            }
        }
    }
}
