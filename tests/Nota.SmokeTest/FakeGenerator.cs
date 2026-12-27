// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Nota.SmokeTest;

/// <summary>Stands in for am-server: this test program started again as a generator (specs/152).
/// It plays clicks at the requested tempo, or fails the way <c>NOTA_FAKE_GENERATOR</c> says.</summary>
internal static class FakeGenerator
{
    public const string Variable = "NOTA_FAKE_GENERATOR";

    public static int Run(string mode, string[] args)
    {
        if (mode == "memory" && !args.Contains("--low-vram"))
        {
            Console.Error.WriteLine("ggml_vulkan: Device memory allocation of size 6442450944 failed: ErrorOutOfDeviceMemory");
            return 1;
        }
        var http = new HttpListener();
        http.Prefixes.Add($"http://127.0.0.1:{args[Array.IndexOf(args, "--port") + 1]}/");
        http.Start();
        byte[] made = [];
        while (true)
        {
            var c = http.GetContext();
            byte[] answer = Encoding.UTF8.GetBytes("{}");
            string path = c.Request.Url!.AbsolutePath, query = c.Request.Url.Query;
            if (path == "/synth")
            {
                if (mode == "crash") return 3;
                var asked = JsonNode.Parse(new StreamReader(c.Request.InputStream).ReadToEnd())!;
                made = Clicks((double)asked["bpm"]! / (mode == "half" ? 2 : 1), (double)asked["duration"]!, mode == "silent");
                answer = Encoding.UTF8.GetBytes("""{"id":"1"}""");
            }
            else if (path == "/job") answer = query.Contains("stream=0") ? made : Encoding.UTF8.GetBytes(mode == "hang" ? """{"status":"running"}""" : """{"status":"done"}""");
            c.Response.OutputStream.Write(answer);
            c.Response.Close();
        }
    }

    /// <summary>A kick on each beat, louder on the bar, with a quieter hat between, after a short silence.</summary>
    public static byte[] Clicks(double bpm, double seconds, bool silent = false, int rate = 48000)
    {
        int n = (int)(seconds * rate), lead = rate / 5;
        var x = new float[n];
        if (!silent)
            for (int e = 0; ; e++)
            {
                int at = lead + (int)Math.Round(e * 30 / bpm * rate);
                if (at >= n) break;
                double level = e % 8 == 0 ? 0.9 : e % 2 == 0 ? 0.6 : 0.2, tone = e % 2 == 0 ? 70 : 3000;
                for (int i = 0; i < rate / 12 && at + i < n; i++)
                    x[at + i] += (float)(level * Math.Exp(-i / (rate * 0.02)) * Math.Sin(2 * Math.PI * tone * i / rate + 1));
            }
        using var s = new MemoryStream();
        using var w = new BinaryWriter(s);
        w.Write("RIFF"u8); w.Write(36 + n * 4); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2);
        w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(n * 4);
        foreach (float v in x) { short p = (short)(Math.Clamp(v, -1, 1) * 32767); w.Write(p); w.Write(p); }
        return s.ToArray();
    }
}
