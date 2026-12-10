// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using EngineAuditionNote = Nota.Engine.AuditionNote;
using EngineAuditionRig = Nota.Engine.AuditionRig;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    public IAuditionRig CreateAuditionRig()
    {
        ThrowIfDisposed();
        return new AuditionAdapter(_engine.Preview.CreateAuditionRig());
    }

    public void StoreAudition(IAuditionRig rig, string key)
    {
        ThrowIfDisposed();
        if (rig is not AuditionAdapter adapter)
            throw new ArgumentException("Not a NotaEngine audition.", nameof(rig));
        _engine.Preview.StoreAudition(adapter.Rig, key);
    }

    public bool IsAuditionCached(string key)
    { ThrowIfDisposed(); return _engine.Preview.IsAuditionCached(key); }

    public bool PreviewAuditionAt(string key, double startSeconds)
    { ThrowIfDisposed(); return _engine.Preview.PlayAudition(key, startSeconds); }

    private sealed class AuditionAdapter(EngineAuditionRig rig) : IAuditionRig
    {
        internal EngineAuditionRig Rig => rig;
        public double Seconds => rig.Seconds;
        public IAuditionRig CreatePart() => new AuditionAdapter(rig.CreatePart());
        public bool SetInstrument(int kind) => rig.SetInstrument(kind);
        public bool InstrumentParam(string id, float value) => rig.InstrumentParam(id, value);
        public int AddDevice(int kind) => rig.AddDevice(kind);
        public bool DeviceParam(int index, string name, float value) => rig.DeviceParam(index, name, value);
        public int AddMidiEffect(int kind) => rig.AddMidiEffect(kind);
        public bool MidiParam(int index, string name, float value) => rig.MidiParam(index, name, value);
        public bool SetSamplerSample(string? path, int rootNote = 60) => rig.SetSamplerSample(path, rootNote);
        public bool SetMosaicProgram(string text) => rig.SetMosaicProgram(text);
        public bool InstrumentState(byte[] data) => rig.InstrumentState(data);
        public bool AddSourceFrom(IAuditionRig part, float gain) => part is AuditionAdapter adapter && rig.AddSourceFrom(adapter.Rig, gain);
        public bool UseCachedSource(string key) => rig.UseCachedSource(key);
        public bool CacheSource(string key, float targetPeak) => rig.CacheSource(key, targetPeak);
        public bool UseKit() => rig.UseKit();
        public int KitAddPad(int note, string path, float gain, float pan, int choke) => rig.KitAddPad(note, path, gain, pan, choke);
        public int KitPadAddDevice(int pad, int kind) => rig.KitPadAddDevice(pad, kind);
        public bool KitPadDeviceParam(int pad, int device, string name, float value) => rig.KitPadDeviceParam(pad, device, name, value);
        public bool SetSourceFile(string path, double maxSeconds) => rig.SetSourceFile(path, maxSeconds);
        public int ReadPeaks(float[] outMinMax, int maxPoints) => rig.ReadPeaks(outMinMax, maxPoints);
        public void Cancel() => rig.Cancel();
        public void Dispose() => rig.Dispose();

        public long Render(IReadOnlyList<AuditionNote> notes, double bpm, double phraseBeats, double maxTailSeconds, bool rolling)
        {
            Span<EngineAuditionNote> phrase = notes.Count <= 64
                ? stackalloc EngineAuditionNote[notes.Count] : new EngineAuditionNote[notes.Count];
            for (int i = 0; i < notes.Count; i++)
            {
                var note = notes[i];
                phrase[i] = new EngineAuditionNote(note.StartBeat, note.LengthBeats, note.Pitch, note.Velocity);
            }
            return rig.Render(phrase, bpm, phraseBeats, maxTailSeconds, rolling);
        }
    }
}
