// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The AI models' C# ports against golden output from the Python originals: htdemucs's STFT /
// iSTFT and the whole separation (demucs.apply.apply_model), basic-pitch's inference and note
// decoding. Needs the ONNX Runtime library, the models and fixtures written by
// nota-models/scripts/fixtures.py, so it is opt-in:
//   dotnet run --project tests/Nota.SmokeTest -- --ai-golden <libonnxruntime> <dir>
// where <dir> holds htdemucs.onnx, nmp.onnx and fx/ (raw little-endian float32 files).

using System.Text.Json;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class AiGoldenTests
{
    public static IEnumerable<(bool Ok, string Label)> Run(string runtime, string dir)
    {
        string fx = Path.Combine(dir, "fx");
        var mix = Floats(Path.Combine(fx, "mix44.f32"));
        int n = mix.Length / 2;
        var left = mix[..n];
        var right = mix[n..];

        // ---- STFT ----------------------------------------------------------------------------
        const int seg = 343980;
        int frames = DemucsSpec.Frames(seg);
        int plane = DemucsSpec.Bins * frames;
        var re = new float[plane];
        var im = new float[plane];
        var refMag = Floats(Path.Combine(fx, "mag.f32"));
        double magErr = 0, magPeak = 0;
        for (int c = 0; c < 2; c++)
        {
            DemucsSpec.Forward((c == 0 ? left : right).AsSpan(0, seg), re, im);
            for (int j = 0; j < plane; j++)
            {
                magErr = Math.Max(magErr, Math.Abs(re[j] - refMag[(2 * c) * plane + j]));
                magErr = Math.Max(magErr, Math.Abs(im[j] - refMag[(2 * c + 1) * plane + j]));
                magPeak = Math.Max(magPeak, Math.Abs(refMag[(2 * c) * plane + j]));
            }
        }
        yield return (magErr < 1e-4 * Math.Max(1, magPeak), $"htdemucs spectrogram matches _spec (max err {magErr:g3}, peak {magPeak:g3})");

        var refIspec = Floats(Path.Combine(fx, "ispec.f32"));
        var back = new float[seg];
        double ispecErr = 0;
        for (int c = 0; c < 2; c++)
        {
            DemucsSpec.Forward((c == 0 ? left : right).AsSpan(0, seg), re, im);
            DemucsSpec.Inverse(re, im, 0, 0, seg, back);
            for (int i = 0; i < seg; i++) ispecErr = Math.Max(ispecErr, Math.Abs(back[i] - refIspec[c * seg + i]));
        }
        yield return (ispecErr < 1e-4, $"…and the iSTFT matches _ispec (max err {ispecErr:g3})");

        // ---- separation ----------------------------------------------------------------------
        var refStems = Floats(Path.Combine(fx, "stems.f32"));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        float[][][] stems;
        using (var sep = new StemSeparator(runtime, Path.Combine(dir, "htdemucs.onnx")))
            stems = sep.Separate(left, right);
        sw.Stop();
        for (int s = 0; s < StemSeparator.Stems.Length; s++)
        {
            double err = 0, sig = 0;
            for (int c = 0; c < 2; c++)
                for (int i = 0; i < n; i++)
                {
                    double r = refStems[(s * 2 + c) * n + i], d = stems[s][c][i] - r;
                    err += d * d; sig += r * r;
                }
            double snr = 10 * Math.Log10(sig / Math.Max(1e-20, err));
            yield return (snr > 50, $"{StemSeparator.Stems[s]} stem matches apply_model ({snr:0} dB SNR)");
        }
        Console.WriteLine($"    separation of {n / 44100.0:0.0} s took {sw.Elapsed.TotalSeconds:0.0} s");

        // ---- basic-pitch ---------------------------------------------------------------------
        var mono = Floats(Path.Combine(fx, "mono22.f32"));
        var refNote = Floats(Path.Combine(fx, "bp_note.f32"));
        var refOnset = Floats(Path.Combine(fx, "bp_onset.f32"));
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(fx, "bp_notes.json")));
        int bpFrames = doc.RootElement.GetProperty("frames").GetInt32();
        var refNotes = doc.RootElement.GetProperty("notes").EnumerateArray()
            .Select(e => (Start: e[0].GetDouble(), End: e[1].GetDouble(), Pitch: e[2].GetInt32())).ToList();

        // Decoding alone, fed the reference activations: must reproduce the notes exactly.
        var decoded = PitchTranscriber.Decode(refNote, refOnset, bpFrames);
        yield return (decoded.Count == refNotes.Count, $"basic-pitch decoding finds the reference's {refNotes.Count} notes (got {decoded.Count})");

        List<TranscribedNote> notes;
        using (var tr = new PitchTranscriber(runtime, Path.Combine(dir, "nmp.onnx")))
            notes = tr.Transcribe(mono);
        int matched = refNotes.Count(r => notes.Any(nn => nn.Pitch == r.Pitch && Math.Abs(nn.Start - r.Start) < 0.012 && Math.Abs(nn.End - r.End) < 0.012));
        yield return (matched >= refNotes.Count * 0.98 && Math.Abs(notes.Count - refNotes.Count) <= Math.Max(2, refNotes.Count / 50),
            $"basic-pitch end to end: {matched}/{refNotes.Count} reference notes matched to a frame ({notes.Count} found)");

        foreach (var r in ClipFlow(runtime, dir, left, right)) yield return r;
        foreach (var r in McpFlow(runtime, dir, mono)) yield return r;

        // ---- resampler -----------------------------------------------------------------------
        var tone = new float[48000];
        for (int i = 0; i < tone.Length; i++) tone[i] = (float)Math.Sin(2 * Math.PI * 1000 * i / 48000.0);
        var down = Resampler.Convert(tone, 48000, 44100);
        double rErr = 0;
        for (int i = 200; i < down.Length - 200; i++) rErr = Math.Max(rErr, Math.Abs(down[i] - Math.Sin(2 * Math.PI * 1000 * i / 44100.0)));
        yield return (down.Length == 44100 && rErr < 1e-3, $"resampler 48 → 44.1 kHz keeps a 1 kHz tone (max err {rErr:g3})");
    }

    // Separate Stems end to end on a real engine: a 48 kHz clip using part of its file, read,
    // separated, applied as a group of stem tracks shaped like the clip — one undo step — and
    // the stems summed back sound like the clip.
    private static IEnumerable<(bool, string)> ClipFlow(string runtime, string dir, float[] left44, float[] right44)
    {
        const int rate = 48000;
        var l = Resampler.Convert(left44, 44100, rate);
        var r = Resampler.Convert(right44, 44100, rate);
        var wav = Path.Combine(Path.GetTempPath(), $"nota-ai-clip-{Guid.NewGuid():N}.wav");
        var inter = new float[l.Length * 2];
        for (int i = 0; i < l.Length; i++) { inter[2 * i] = l[i]; inter[2 * i + 1] = r[i]; }
        using (var w = new Nota.Infrastructure.WavWriter(wav, rate, 2, WavBitDepth.Float32)) w.WriteFrames(inter, l.Length);

        using var eng = new Nota.Engine.Engine();
        eng.Transport.SetBpm(120);
        var samples = new SampleProvenance(eng.Tracks);
        var track = eng.Tracks.AddAudio();
        track.Name = "Mix";
        int c = track.Clips.AddAudio(wav, 4, 2 * rate, 8 * rate, 1f);   // beat 4 (2 s), 8 s from 2 s into the file
        if (track.Clips.TryGetAudioClipInfo(c, out var info)) samples.RememberSource(info.SampleId, wav);
        File.Delete(wav);
        int before = eng.Tracks.Count;

        var ai = eng.ClipAi(new FixedModels(runtime, Path.Combine(dir, "htdemucs.onnx")), samples);
        var job = ai.ReadStemSource(track.Id, c);
        int group;
        using (var stems = ai.Separate(job))
            group = ai.ApplyStems(job, stems);

        var tracks = Enumerable.Range(0, eng.Tracks.Count).Select(i => { eng.Tracks.TryGetSnapshot(i, out var ti); return ti; }).ToList();
        var kids = tracks.Where(x => x.GroupId == group).ToList();
        yield return (group > 0 && eng.Tracks.Count == before + 5 && tracks[1].Id == group
                      && kids.Select(k => eng.Tracks.FindById(k.Id)!.Name).SequenceEqual(StemSeparator.Stems),
            "Separate Stems puts a group of Drums, Bass, Other, Vocals right under the clip's track");
        track.Clips.TryGetAudioClipInfo(c, out var orig);
        bool shaped = kids.All(k => eng.Tracks.FindById(k.Id)!.Clips.TryGetAudioClipInfo(0, out var sc)
            && sc.StartBeat == orig.StartBeat && sc.SourceOffsetFrames == orig.SourceOffsetFrames && sc.LengthFrames == orig.LengthFrames);
        yield return (shaped, "…each stem clip shaped exactly like the original");
        yield return (track.Clips.TryGetSnapshot(c, out var oc) && !oc.IsActive && eng.Tracks.FindById(kids[3].Id)!.Clips.GetName(0) == "Mix Vocals",
            "…the original clip switched off, the stem clips named after it");

        eng.History.Undo();
        bool undone = eng.Tracks.Count == before && track.Clips.TryGetSnapshot(c, out var uc) && uc.IsActive;
        eng.History.Redo();
        yield return (undone && eng.Tracks.Count == before + 5, "…as one undo step");

        // The stems summed against the clip itself, over the clip's span (2 s … 10 s).
        float[] Render()
        {
            var buf = new float[11 * rate * 2];
            eng.Transport.Seek(0); eng.Transport.Play();
            eng.RenderOffline(buf, 11 * rate, rate);
            eng.Transport.Stop();
            return buf;
        }
        var sum = Render();
        track.Clips.SetActive(c, true);
        eng.Tracks.FindById(group)!.SetMute(true);
        var mix = Render();
        double err = 0, sig = 0;
        for (int i = 2 * rate * 2 + 2000; i < 10 * rate * 2 - 2000; i++) { double d = sum[i] - mix[i]; err += d * d; sig += mix[i] * (double)mix[i]; }
        double snr = 10 * Math.Log10(sig / Math.Max(1e-20, err));
        yield return (sig > 0 && snr > 15, $"…and the stems add back up to the clip ({snr:0.0} dB)");
    }

    // The MCP tools over the same pieces: what's installed, convert_audio_to_midi, and the
    // message an AI gets when a model is missing.
    private static IEnumerable<(bool, string)> McpFlow(string runtime, string dir, float[] mono22)
    {
        var wav = Path.Combine(Path.GetTempPath(), $"nota-ai-mcp-{Guid.NewGuid():N}.wav");
        using (var w = new Nota.Infrastructure.WavWriter(wav, 22050, 1, WavBitDepth.Float32)) w.WriteFrames(mono22[..(22050 * 8)], 22050 * 8);
        using var eng = new Nota.Engine.Engine();
        eng.Transport.SetBpm(120);
        var samples = new SampleProvenance(eng.Tracks);
        var t = eng.Tracks.AddAudio();
        int c = t.Clips.AddAudio(wav, 0, 0, 0, 1f);
        if (t.Clips.TryGetAudioClipInfo(c, out var info)) samples.RememberSource(info.SampleId, wav);
        File.Delete(wav);

        var store = new FixedModels(runtime, Path.Combine(dir, "htdemucs.onnx"), Path.Combine(dir, "nmp.onnx"));
        var tools = new Nota.Mcp.Tools.AiTools(eng.Tracks, eng.Transport, eng.History, new SyncDispatch(), new NoRefresh(), store, eng.ClipAi(store, samples));
        var conv = tools.ConvertAudioToMidi(t.Id, c, "harmony").GetAwaiter().GetResult();
        var notes = eng.Tracks.FindById(conv.TrackId)!.Clips.GetNotes(conv.ClipIndex);
        yield return (conv.Notes > 10 && notes.Length == conv.Notes && notes.All(n => n.StartBeat >= 0 && n.StartBeat < 16 && n.Velocity > 0),
            $"convert_audio_to_midi puts {conv.Notes} notes on a new track, inside the clip's 16 beats");
        var mel = tools.ConvertAudioToMidi(t.Id, c, "melody").GetAwaiter().GetResult();
        var line = eng.Tracks.FindById(mel.TrackId)!.Clips.GetNotes(mel.ClipIndex).OrderBy(n => n.StartBeat).ToArray();
        bool mono = line.Zip(line.Skip(1)).All(p => p.First.StartBeat + p.First.LengthBeats <= p.Second.StartBeat + 1e-9);
        yield return (mel.Notes > 0 && mel.Notes < conv.Notes && mono, $"…'melody' keeps one line ({mel.Notes} notes, none overlapping)");

        var none = new Nota.Mcp.Tools.AiTools(eng.Tracks, eng.Transport, eng.History, new SyncDispatch(), new NoRefresh(), new FixedModels(null, null, null), eng.ClipAi(new FixedModels(null, null, null), samples));
        string? msg = null;
        try { none.SeparateStems(t.Id, c).GetAwaiter().GetResult(); } catch (InvalidOperationException e) { msg = e.Message; }
        yield return (msg?.Contains("Settings → Downloads → AI Models") == true, "without the model, separate_stems tells the AI to ask the user to install it");
    }

    private sealed class FixedModels(string? runtime, string? stems, string? transcription = null) : IModelStore
    {
        public IReadOnlyList<StoreModel> Models => [];
        public StoreModel? Runtime => null;
        public bool IsInstalled(string id) => ModelPath(id) is not null;
        public long DownloadSize(string id) => 0;
        public Task InstallAsync(string id, IProgress<StoreProgress>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public void Uninstall(string id) { }
        public string? RuntimePath => runtime;
        public string? ModelPath(string id) => id == AiModels.Stems ? stems : id == AiModels.Transcription ? transcription : null;
        public event Action? Changed { add { } remove { } }
    }

    private static float[] Floats(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var f = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, f, 0, f.Length * 4);
        return f;
    }
}
