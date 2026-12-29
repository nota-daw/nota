// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The second half of the factory library (specs/160): contemporary electronic sounds that bring
// every instrument to a hundred presets and widen the effects. One file per device; a preset is
// one line — its name and "param value" pairs in the same units FactoryPresetCatalog.cs
// documents above each device. The folders are the ones the device already has.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // The device the following Pre(…) lines belong to.
    private string _group = "";
    private int _kind;

    private void MorePresets()
    {
        MoreSampler();
        MorePhysical();
        MoreAurora();
        MoreVolt();
        MorePendulum();
        MoreOperator();
        MoreGrain();
        MoreFlux();
        MoreMonolith();
        MorePentad();
        MoreConsort();
        MoreMosaic();
        MoreKeys();
        MoreDynamics();
        MoreColour();
        MoreSpace();
        MoreMotion();
        MoreMidi();
    }

    private void On(string group, int kind) { _group = group; _kind = kind; }

    // An instrument preset of the current device; `values` as in Values().
    private void Pre(string name, string values) => Inst(_group, _kind, name, Values(values));

    // The same for the devices that play a factory source: Nota Grain and Nota Mosaic.
    private void Pre(string name, string source, string values)
    {
        Pre(name, values);
        var doc = _byId[_group + "/" + name];
        if (_group == "grain") doc.GrainSource = source; else doc.MosaicSource = source;
    }

    // An audio effect preset of the current device, for the effects written in plain values.
    private void PreFx(string name, string values) => Fx(_group, _kind, name, Values(values));

    // "cutoff .5 resonance .2" → pairs; a later value of the same param wins, so a preset can start
    // from a shared fragment. Effect params have spaces in their names: "Env Amt .5 | Freq .4".
    private static (string Key, float Value)[] Values(string text)
    {
        var list = new List<(string, float)>();
        bool named = text.Contains('|');
        var parts = text.Split(named ? '|' : ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (named)
            foreach (var part in parts)
            {
                int at = part.LastIndexOf(' ');
                list.Add((part[..at].TrimEnd(), Number(part[(at + 1)..])));
            }
        else
            for (int i = 0; i < parts.Length; i += 2) list.Add((parts[i], Number(parts[i + 1])));
        return list.ToArray();
    }

    private static float Number(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
}
