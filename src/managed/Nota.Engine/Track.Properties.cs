// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Buffers;
using System.Text;
using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Track
{
    public string Name
    {
        get { EnsureAvailable(); return NativeText.ReadUtf8((b, c) => NativeMethods.TrackGetName(_engine.Handle, Id, b, c)); }
        set { EnsureAvailable(); NativeMethods.TrackSetName(_engine.Handle, Id, value ?? ""); }
    }

    public int ColorIndex
    {
        get { EnsureAvailable(); return NativeMethods.TrackGetColor(_engine.Handle, Id); }
        set { EnsureAvailable(); NativeMethods.TrackSetColor(_engine.Handle, Id, value); }
    }

    public bool IsPianoFolded
    {
        get { EnsureAvailable(); return NativeMethods.TrackGetPianoFold(_engine.Handle, Id) == 1; }
        set { EnsureAvailable(); NativeMethods.TrackSetPianoFold(_engine.Handle, Id, value ? 1 : 0); }
    }

    public bool IsEditLinked => NativeMethods.TrackGetEditLink(_engine.Handle, Id) == 1;

    /// <summary>Link or unlink a group's tracks for arming and clip edits in one undo step.
    /// Returns false if the track is not a group.</summary>
    public bool SetEditLink(bool enabled)
    {
        EnsureAvailable();
        return NativeMethods.TrackSetEditLink(_engine.Handle, Id, enabled ? 1 : 0) == EngineResult.Ok;
    }

    /// <summary>The track's own state (specs/153): false once it was deactivated. A track inside a
    /// deactivated group is off too, whatever this says; see <see cref="IsOff"/>.</summary>
    public bool IsActive => NativeMethods.TrackGetActive(_engine.Handle, Id) != 0;

    /// <summary>Whether the track, or a group above it, is deactivated: it is silent, isn't processed,
    /// and its hosted plug-ins are out of memory.</summary>
    public bool IsOff => NativeMethods.TrackIsOff(_engine.Handle, Id) == 1;

    /// <summary>How many of its hosted plug-ins, rack children included, are still loading.</summary>
    public int LoadingPlugins => NativeMethods.TrackLoadingPlugins(_engine.Handle, Id);

    public int RecordInputSource
    {
        get { EnsureAvailable(); return NativeMethods.TrackGetRecordInput(_engine.Handle, Id); }
        set { EnsureAvailable(); NativeMethods.TrackSetRecordInput(_engine.Handle, Id, value); }
    }

    public int InputChannels
    {
        get { EnsureAvailable(); return NativeMethods.TrackGetInputChannels(_engine.Handle, Id); }
        set { EnsureAvailable(); NativeMethods.TrackSetInputChannels(_engine.Handle, Id, value); }
    }

    public bool SetInput(int firstChannel, int width)
    {
        EnsureAvailable();
        return NativeMethods.TrackSetInput(_engine.Handle, Id, firstChannel, width) == EngineResult.Ok;
    }

    public (int FirstChannel, int Width) GetInput()
    {
        EnsureAvailable();
        int value = NativeMethods.TrackGetInput(_engine.Handle, Id);
        return value < 0 ? (0, 2) : (value & 0xFF, (value >> 8) & 0xFF);
    }

    public bool IsInputAvailable => NativeMethods.TrackInputAvailable(_engine.Handle, Id) != 0;

    public bool Monitor
    {
        get { EnsureAvailable(); return NativeMethods.TrackGetMonitor(_engine.Handle, Id) != 0; }
        set { EnsureAvailable(); NativeMethods.TrackSetMonitor(_engine.Handle, Id, value ? 1 : 0); }
    }

    public bool SetMidiInput(string? uid, int channel)
    {
        EnsureAvailable();
        return NativeMethods.TrackSetMidiInputUid(_engine.Handle, Id, string.IsNullOrEmpty(uid) ? null : uid, channel) == EngineResult.Ok;
    }

    public bool SetMidiInputSource(int source, int channel)
    {
        EnsureAvailable();
        return NativeMethods.TrackSetMidiInput(_engine.Handle, Id, source, channel) == EngineResult.Ok;
    }

    public (string? Uid, int Channel, bool Connected) GetMidiInput()
    {
        EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        string uid = NativeText.ReadUtf8((b, c) => NativeMethods.TrackGetMidiInputUid(handle, Id, b, c));
        int value = NativeMethods.TrackGetMidiInput(handle, Id);
        int source = (value & 0xFF) - 2;
        int channel = (value >> 8) & 0xFF;
        return (uid.Length == 0 ? null : uid, channel, uid.Length == 0 || source >= 0);
    }

    public bool SetMidiInputs(bool allInputs, ushort allChannels, IReadOnlyList<TrackMidiRoute> routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        EnsureAvailable();
        var uids = new string[routes.Count];
        var names = new string[routes.Count];
        var masks = new ushort[routes.Count];
        for (int i = 0; i < routes.Count; i++)
        {
            uids[i] = routes[i].Uid;
            names[i] = routes[i].Name;
            masks[i] = routes[i].Channels;
        }
        return NativeMethods.TrackSetMidiInputs(_engine.Handle, Id, allInputs ? 1 : 0, allChannels,
            uids, names, masks, routes.Count) == EngineResult.Ok;
    }

    public (bool AllInputs, ushort AllChannels, IReadOnlyList<TrackMidiRoute> Routes) GetMidiInputs()
    {
        EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.TrackMidiInputCount(handle, Id);
        if (count < 0)
        {
            ushort allChannels = count == -1 ? NativeMethods.TrackMidiInputAllChannels(handle, Id) : (ushort)0xFFFF;
            return (true, allChannels, []);
        }
        var routes = new List<TrackMidiRoute>(count);
        for (int i = 0; i < count; i++)
        {
            string ReadField(int field, out ushort mask)
            {
                int len = NativeMethods.TrackMidiInputAt(handle, Id, i, field, null, 0, out mask);
                if (len <= 0)
                    return "";
                var buffer = new byte[len + 1];
                NativeMethods.TrackMidiInputAt(handle, Id, i, field, buffer, buffer.Length, out mask);
                return Encoding.UTF8.GetString(buffer, 0, len);
            }
            string uid = ReadField(0, out ushort channels);
            if (uid.Length == 0)
                continue;
            routes.Add(new TrackMidiRoute(uid, channels, ReadField(1, out _)));
        }
        return (false, 0xFFFF, routes);
    }

    /// <summary>Assign the compiled map and the JSON saved with the project in one undo step.
    /// Returns false and leaves the map intact when the engine rejects the table or track kind.</summary>
    public unsafe bool SetArticulationMap(int defaultId, ReadOnlySpan<ArticulationEntry> entries,
        ReadOnlySpan<ArticulationAction> actions, string mapJson)
    {
        EnsureAvailable();
        byte[] jsonBytes = Encoding.UTF8.GetBytes(mapJson ?? "");
        NativeArticulationEntry[]? rentedEntries = null;
        NativeArticulationAction[]? rentedActions = null;
        Span<NativeArticulationEntry> nativeEntries = entries.Length <= 64
            ? stackalloc NativeArticulationEntry[entries.Length]
            : (rentedEntries = ArrayPool<NativeArticulationEntry>.Shared.Rent(entries.Length)).AsSpan(0, entries.Length);
        Span<NativeArticulationAction> nativeActions = actions.Length <= 64
            ? stackalloc NativeArticulationAction[actions.Length]
            : (rentedActions = ArrayPool<NativeArticulationAction>.Shared.Rent(actions.Length)).AsSpan(0, actions.Length);
        try
        {
            for (int i = 0; i < entries.Length; i++)
            {
                ArticulationEntry entry = entries[i];
                nativeEntries[i] = new NativeArticulationEntry
                {
                    Id = entry.Id,
                    TriggerMode = entry.TriggerMode,
                    OffsetMs = entry.OffsetMs,
                    LeadMs = entry.LeadMs,
                    ActionStart = entry.ActionStart,
                    ActionCount = entry.ActionCount,
                };
            }
            for (int i = 0; i < actions.Length; i++)
            {
                ArticulationAction action = actions[i];
                nativeActions[i] = new NativeArticulationAction
                {
                    Kind = action.Kind,
                    Channel = action.Channel,
                    Data1 = action.Data1,
                    Data2 = action.Data2,
                };
            }
            fixed (NativeArticulationEntry* entryPtr = nativeEntries)
            fixed (NativeArticulationAction* actionPtr = nativeActions)
            {
                return NativeMethods.TrackSetArticulationMap(_engine.Handle, Id, defaultId,
                    entryPtr, nativeEntries.Length, actionPtr, nativeActions.Length, jsonBytes, jsonBytes.Length) == EngineResult.Ok;
            }
        }
        finally
        {
            if (rentedEntries is not null)
                ArrayPool<NativeArticulationEntry>.Shared.Return(rentedEntries);
            if (rentedActions is not null)
                ArrayPool<NativeArticulationAction>.Shared.Return(rentedActions);
        }
    }

    /// <summary>Remove the map in one undo step. Clip notes keep their articulation IDs.</summary>
    public bool ClearArticulationMap()
    {
        EnsureAvailable();
        return NativeMethods.TrackClearArticulationMap(_engine.Handle, Id) == EngineResult.Ok;
    }

    /// <summary>Read the map's original JSON, or null when no map is assigned.</summary>
    public string? GetArticulationMapJson()
    {
        EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        int length = NativeMethods.TrackGetArticulationMapJson(handle, Id, null, 0);
        if (length <= 0)
            return null;
        var buffer = new byte[length];
        int got = NativeMethods.TrackGetArticulationMapJson(handle, Id, buffer, length);
        return got == length ? Encoding.UTF8.GetString(buffer) : null;
    }
}

public readonly record struct TrackMidiRoute(string Uid, ushort Channels, string Name = "")
{
    public const ushort AllChannels = 0xFFFF;
    public static ushort Mask(IEnumerable<int> channels) =>
        (ushort)channels.Where(c => c is >= 1 and <= 16).Aggregate(0, (m, c) => m | (1 << (c - 1)));
    public IReadOnlyList<int> ChannelList { get { ushort m = Channels; return Enumerable.Range(1, 16).Where(c => ((m >> (c - 1)) & 1) != 0).ToList(); } }
}

/// <summary>One entry in a compiled map. IDs are positive and strictly increasing.
/// Trigger mode is 0 for latching and 1 for momentary. The action range begins at
/// <see cref="ActionStart"/> and contains <see cref="ActionCount"/> actions.</summary>
public readonly record struct ArticulationEntry(int Id, int TriggerMode, double OffsetMs, double LeadMs, int ActionStart, int ActionCount);

/// <summary>A compiled map action. Kinds 0 through 4 are keyswitch, control change,
/// program change, bank select MSB and bank select LSB. Channel 0 uses the note's channel.
/// Channels 1 through 16 select an explicit output channel.</summary>
public readonly record struct ArticulationAction(int Kind, int Channel, int Data1, int Data2);
