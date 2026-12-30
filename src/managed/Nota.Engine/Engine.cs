// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>
/// A native Nota engine. Serialize authoring, offline rendering and reset on the host's
/// control thread. Dispose explicitly on that thread, with plugin hosting stopped.
/// </summary>
public sealed class Engine : IDisposable
{
    private readonly EngineHandle _handle;
    private int _disposed;
    private long _projectGeneration;

    public Engine()
    {
        IntPtr address = NativeMethods.Create();
        if (address == IntPtr.Zero)
            throw new InvalidOperationException("Failed to create native engine.");

        _handle = new EngineHandle(address);
        Transport = new Transport(this);
        Tracks = new TrackCollection(this);
        Mixer = new Mixer(this);
        History = new EditHistory(this);
        Audio = new AudioIo(this);
        Midi = new MidiIo(this);
        Gamepads = new GamepadInput(this);
        Diagnostics = new EngineDiagnostics(this);
        Samples = new SampleStreaming(this);
        Preview = new Preview(this);
        Session = new Session(this);
        Recorder = new Recorder(this);
        Automation = new AutomationController(this);
        CustomDevices = new CustomDevices(this);
        MasterTrack = new Track(this, MasterTrackId, isMaster: true);
    }

    public static string Version => NativeText.PtrToUtf8(NativeMethods.Version()) ?? "?";

    public static string DataDirectory => NativeText.PtrToUtf8(NativeMethods.DataDirectory()) ?? "";

    /// <summary>Set the process-wide data directory before creating an engine.</summary>
    public static void SetDataDirectory(string? path) =>
        EngineException.Check(NativeMethods.SetDataDirectory(path ?? ""), nameof(SetDataDirectory));

    /// <summary>Set a named root for sample references such as <c>samples:Drums/kick.wav</c>.</summary>
    public static void SetSamplePathRoot(string name, string? path) => NativeMethods.PathRootSet(name, path ?? "");

    public Transport Transport { get; }
    public TrackCollection Tracks { get; }
    public Track MasterTrack { get; }
    public Mixer Mixer { get; }
    public EditHistory History { get; }
    public AudioIo Audio { get; }
    public MidiIo Midi { get; }
    public GamepadInput Gamepads { get; }
    public EngineDiagnostics Diagnostics { get; }
    public SampleStreaming Samples { get; }
    public Preview Preview { get; }
    public Session Session { get; }
    public Recorder Recorder { get; }
    public AutomationController Automation { get; }
    public CustomDevices CustomDevices { get; }
    public int MasterTrackId => NativeMethods.MasterTrackId(Handle);

    /// <summary>Publish pending recording and authoring updates on the control thread.</summary>
    public void Poll() => NativeMethods.Poll(Handle);

    /// <summary>Service hosted plug-ins that have been queued for loading.</summary>
    public int ServicePluginLoads() => NativeMethods.PluginLoadsService(Handle);

    public int WaitForPluginLoads(int timeoutMilliseconds) => NativeMethods.PluginLoadsWait(Handle, timeoutMilliseconds);

    /// <summary>Counts up when something the clips show of their ARA plug-in changes.</summary>
    public int AraRevision => NativeMethods.AraRevision(Handle);

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;
    /// <summary>A version stamp that changes when the engine resets its project.</summary>
    public long ProjectGeneration => Volatile.Read(ref _projectGeneration);

    internal EngineHandle Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return _handle;
        }
    }

    /// <summary>Clear the project and expire track references from the previous project.</summary>
    public void Reset()
    {
        EngineHandle handle = Handle;
        NativeMethods.Reset(handle);
        Samples.DeleteRetainedTempFiles();
        Interlocked.Increment(ref _projectGeneration);
    }

    /// <summary>Switch hosted plug-ins between offline and realtime processing while the audio backend is stopped.</summary>
    public void SetOfflineRender(bool offline, double sampleRate = 0) =>
        EngineException.Check(NativeMethods.SetOfflineRender(Handle, offline ? 1 : 0, sampleRate), nameof(SetOfflineRender));

    /// <summary>Render the supplied interleaved stereo buffer at the current offline rate.</summary>
    public void RenderOffline(Span<float> stereo) => RenderOffline(stereo, FramesIn(stereo), null);

    /// <summary>Render the supplied interleaved stereo buffer at the given rate, in Hz.</summary>
    public void RenderOffline(Span<float> stereo, double sampleRate) =>
        RenderOffline(stereo, FramesIn(stereo), sampleRate);

    /// <summary>Render the requested prefix of the interleaved buffer at the given rate or the current offline rate.</summary>
    public unsafe void RenderOffline(Span<float> stereo, int frames, double? sampleRate)
    {
        EngineHandle handle = Handle;
        if (frames > stereo.Length / 2)
            throw new ArgumentException("The stereo buffer is too short for the requested frame count.", nameof(stereo));

        fixed (float* buffer = stereo)
        {
            EngineResult result = sampleRate is double rate
                ? NativeMethods.RenderOfflineAt(handle, buffer, frames, rate)
                : NativeMethods.RenderOffline(handle, buffer, frames);
            EngineException.Check(result, nameof(RenderOffline));
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _handle.CloseAndDestroy();
            Samples.DeleteRetainedTempFiles();
        }
    }

    private static int FramesIn(Span<float> stereo)
    {
        if (stereo.Length % 2 != 0)
            throw new ArgumentException("An interleaved stereo buffer must contain complete frames.", nameof(stereo));
        return stereo.Length / 2;
    }
}
