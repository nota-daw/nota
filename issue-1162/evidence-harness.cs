// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Nota.App;
using Nota.Application;
using Nota.Infrastructure;

bool after = args[0] == "after";
bool bench = args[1] == "bench";
Environment.SetEnvironmentVariable("NOTA_DATA_DIR", Path.Combine(Path.GetTempPath(), "nota-1162-evidence-settings"));
if (!bench)
    AppBuilder.Configure<App>().UseSkia().UseHeadless(new() { UseHeadlessDrawing = false }).WithNotaFonts().SetupWithoutStarting();
using var engine = new NotaEngine();
engine.SetBpm(120);
void AddPattern(int track, int pitch, int repeats)
{
    void AddNotes(int clip) => engine.SetClipNotes(track, clip,
        [new NotaNote(pitch, 0.25, 0.35, 0.75f), new NotaNote(pitch + 4, 0.75, 0.2, 0.65f),
         new NotaNote(pitch + 7, 1.25, 0.45, 0.70f), new NotaNote(pitch + 4, 1.75, 0.2, 0.60f)]);
    if (after)
    {
        int clip = engine.AddMidiClip(track, 0, 2);
        AddNotes(clip);
        var method = typeof(NotaEngine).GetMethod("SetArrangementClipLoop")!;
        if (!(bool)method.Invoke(engine, [track, clip, 0d, 2d, 0d, repeats * 2d, true])!)
            throw new InvalidOperationException("Could not establish loop");
    }
    else
        for (int i = 0; i < repeats; ++i) AddNotes(engine.AddMidiClip(track, i * 2, 2));
}
int count = bench ? 16 : 3;
for (int i = 0; i < count; ++i)
{
    int track = engine.AddInstrumentTrack();
    engine.SetTrackName(track, new[] { "Keys", "Bass", "Melody" }[i % 3]);
    if (bench) engine.SetTrackBuiltinInstrument(track, 0);
    AddPattern(track, 48 + i % 12, bench ? 32 : 4 + i);
}
if (bench)
{
    const int rate = 48000;
    const int frames = 480;
    var buffer = new float[frames * 2];
    void Render(int blocks)
    {
        for (int i = 0; i < blocks; ++i) engine.RenderOffline(buffer, frames, rate);
    }
    engine.Seek(0);
    engine.Play();
    Render(100);
    engine.StopTransport();
    engine.Seek(0);
    engine.Play();
    var timer = Stopwatch.StartNew();
    Render(1200);
    timer.Stop();
    Console.WriteLine(timer.Elapsed.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture));
    return;
}
var view = new ArrangementView { Engine = engine };
var window = new Window { Width = 1080, Height = 420, Content = view };
window.Show();
Dispatcher.UIThread.RunJobs();
Dispatcher.UIThread.RunJobs();
window.CaptureRenderedFrame()?.Save(args[2]);
window.Close();
