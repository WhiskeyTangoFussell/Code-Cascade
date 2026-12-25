using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using CascadeRain;
using CascadeRain.Rendering;
using Windows.Win32;

namespace CodeCascade;

/// Renders the effect offscreen to a PNG, for checking visuals without
/// installing anything. Deterministic (seed 42), so renders are comparable.
///
///   Code-Cascade.scr --snapshot out.png [width] [height] [color] [glyphStyle] [seconds] [scale] [battery]
internal static class Snapshot
{
    public static int Run(string[] args)
    {
        // A GUI-subsystem process has no console of its own; borrow the caller's.
        PInvoke.AttachConsole(unchecked((uint)-1));
        if (args.Length < 1)
        {
            Console.WriteLine("usage: Code-Cascade.scr --snapshot <out.png> [width] [height] [color] [glyphStyle] [seconds] [scale] [battery]");
            Console.WriteLine($"colors: {string.Join(", ", Enum.GetValues<RainTheme>().Select(c => c.RawValue()))}");
            Console.WriteLine($"styles: {string.Join(", ", Enum.GetValues<GlyphStyle>().Select(s => s.RawValue()))}");
            return 1;
        }

        string? Arg(int i) => args.ElementAtOrDefault(i);
        var width = int.TryParse(Arg(1), out var w) ? w : 1440;
        var height = int.TryParse(Arg(2), out var h) ? h : 900;
        var settings = RainSettings.Load();
        settings.Color = RainThemes.Parse(Arg(3)) ?? settings.Color;
        settings.GlyphStyle = GlyphStyles.Parse(Arg(4)) ?? settings.GlyphStyle;
        // From the arguments, not the real power source, to stay deterministic.
        settings.OnBattery = Arg(7) == "battery";
        var seconds = double.TryParse(Arg(5), out var s) ? s : 6;
        var scale = float.TryParse(Arg(6), out var k) ? k : 1;

        using var gpu = new GpuDevice();
        using var target = new TextureSurface(gpu, (int)(width * scale), (int)(height * scale));
        using var scene = new RainScene(gpu, settings, scale, seed: 42);
        scene.Simulation(target.Width, target.Height);
        for (var i = 0; i < (int)(seconds / RainSimulation.FixedStep); i++) scene.Advance(RainSimulation.FixedStep);

        // The first draw pays for buffer creation; report the steady-state
        // cost (CPU and GPU, since reading back waits for the GPU).
        scene.Draw(target);
        target.ReadPixels();
        const int timedFrames = 60;
        var start = Stopwatch.GetTimestamp();
        var cpu = TimeSpan.Zero;
        for (var i = 0; i < timedFrames; i++)
        {
            var frameStart = Stopwatch.GetTimestamp();
            scene.Advance(RainSimulation.FixedStep);
            scene.Draw(target);
            cpu += Stopwatch.GetElapsedTime(frameStart);
        }
        var pixels = target.ReadPixels();
        var frameTime = Stopwatch.GetElapsedTime(start).TotalMilliseconds / timedFrames;

        WritePng(args[0], target.Width, target.Height, pixels);
        Console.WriteLine($"wrote {Path.GetFullPath(args[0])} " +
            $"(steady-state frame: {frameTime:0.00} ms, of which CPU {cpu.TotalMilliseconds / timedFrames:0.00} ms)");
        return 0;
    }

    /// A minimal 8-bit RGB PNG encoder; `bgra` is tightly packed BGRA rows.
    private static void WritePng(string path, int width, int height, byte[] bgra)
    {
        var raw = new byte[height * (1 + width * 3)];
        for (var y = 0; y < height; y++)
        {
            var row = y * (1 + width * 3);   // each row starts with filter type 0 (none)
            for (var x = 0; x < width; x++)
            {
                var source = (y * width + x) * 4;
                raw[row + 1 + x * 3] = bgra[source + 2];
                raw[row + 2 + x * 3] = bgra[source + 1];
                raw[row + 3 + x * 3] = bgra[source];
            }
        }
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true)) zlib.Write(raw);

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;   // bit depth
        header[9] = 2;   // color type: RGB

        using var file = File.Create(path);
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(file, "IHDR", header);
        WriteChunk(file, "IDAT", compressed.ToArray());
        WriteChunk(file, "IEND", []);
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length);
        stream.Write(buffer);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(buffer, Crc32(typeBytes, data));
        stream.Write(buffer);
    }

    private static uint Crc32(byte[] type, byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in type.Concat(data))
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1));
        }
        return ~crc;
    }
}
