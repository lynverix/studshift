using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Studshift.Core.Imaging;

/// <summary>
/// Looks in pictures for QR codes and written links, which Roblox moderates the account for. Text is read by the
/// OCR built into Windows. It can miss things (stylised or tiny writing), so it does not replace looking.
/// </summary>
public static partial class PictureCheck
{
    [GeneratedRegex(@"https?\s*:|\bwww\s*\.|[a-z0-9-]{2,}\s?\.\s?(com|net|org)\b|[a-z0-9-]{2,}\.(info|gg|tv|be|io|me|ly|xyz|ru)\b|discord|twitch|youtube|twitter|instagram|tiktok|patreon|paypal|steamcommunity", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    public static string? FindLink(string text) => Link().Match(text) is { Success: true } m ? m.Value : null;

    /// <summary>Why each flagged picture was flagged. Pictures that cannot be read are flagged too.</summary>
    public static Dictionary<string, string> Check(IReadOnlyDictionary<string, byte[]> pictures)
    {
        var flagged = new Dictionary<string, string>();
        var folder = Directory.CreateTempSubdirectory("studshift-ocr-");
        try
        {
            var names = pictures.Keys.ToList();
            for (var n = 0; n < names.Count; n++)
            {
                try
                {
                    var (width, height, rgba) = Png.Decode(pictures[names[n]]);
                    // Over mid grey, so both dark and light writing on a see-through picture stays visible.
                    var gray = new byte[width * height];
                    for (var i = 0; i < gray.Length; i++)
                    {
                        var (p, a) = (i * 4, rgba[i * 4 + 3]);
                        var light = (rgba[p] * 299 + rgba[p + 1] * 587 + rgba[p + 2] * 114) / 1000;
                        gray[i] = (byte)((light * a + 128 * (255 - a)) / 255);
                    }
                    if (HasQrCode(gray, width, height)) flagged[names[n]] = "looks like a QR code";

                    // Small writing is read better enlarged.
                    var scale = Math.Clamp(1600 / Math.Max(width, height), 1, 4);
                    var large = new byte[width * scale * height * scale * 4];
                    for (var y = 0; y < height * scale; y++)
                        for (var x = 0; x < width * scale; x++)
                        {
                            var p = (y * width * scale + x) * 4;
                            large.AsSpan(p, 3).Fill(gray[y / scale * width + x / scale]);
                            large[p + 3] = 255;
                        }
                    File.WriteAllBytes(Path.Combine(folder.FullName, $"{n}.png"),
                        Png.Encode(width * scale, height * scale, large, System.IO.Compression.CompressionLevel.Fastest));
                }
                catch (InvalidDataException e) { flagged[names[n]] = $"could not be checked ({e.Message})"; }
            }

            foreach (var (n, text) in ReadText(folder.FullName))
                if (FindLink(text) is { } link) flagged.TryAdd(names[n], $"has a link: \"{link}\"");
        }
        finally { folder.Delete(recursive: true); }
        return flagged;
    }

    /// <summary>A QR code has three square "finder" marks, whose dark and light runs are 1:1:3:1:1 both ways.</summary>
    public static bool HasQrCode(ReadOnlySpan<byte> gray, int width, int height)
    {
        byte low = 255, high = 0;
        foreach (var g in gray) (low, high) = (Math.Min(low, g), Math.Max(high, g));
        if (high - low < 60) return false;
        var dark = new bool[gray.Length];
        for (var i = 0; i < gray.Length; i++) dark[i] = gray[i] < (low + high) / 2;

        foreach (var ink in new[] { true, false }) // and light on dark
        {
            var marks = new List<(int X, int Y, double Mx, double My, int Hits)>();
            var runs = new List<(int Start, int Length, bool Ink)>();
            for (var y = 0; y < height; y++)
            {
                runs.Clear();
                for (int x = 0, start = 0; x < width; x++)
                    if (x == width - 1 || dark[y * width + x] != dark[y * width + x + 1])
                    {
                        runs.Add((start, x - start + 1, dark[y * width + x] == ink));
                        start = x + 1;
                    }
                for (var i = 0; i + 4 < runs.Count; i++)
                {
                    if (!runs[i].Ink || Module(i) is not { } module) continue;
                    var x = runs[i + 2].Start + runs[i + 2].Length / 2;
                    if (Vertical(x, y, module) is not var (middle, tall) || !Square(x, middle, module, tall)) continue;
                    var m = marks.FindIndex(k => Math.Abs(k.X - x) <= 3 * k.Mx && Math.Abs(k.Y - y) <= 3 * k.My);
                    if (m < 0) marks.Add((x, middle, module, tall, 1));
                    else marks[m] = marks[m] with { Hits = marks[m].Hits + 1 };
                }
            }
            // A real mark is crossed by several rows; three of one size make a code.
            var solid = marks.Where(k => k.Hits >= Math.Max(2, k.My)).ToList();
            // Three corners of a square, at least 12 modules apart. The code may be stretched, so each way has its own module.
            static bool Like(double a, double b) => a > b * 0.8 && a < b * 1.25;
            foreach (var a in solid)
            {
                var alike = solid.Where(k => Like(k.Mx, a.Mx) && Like(k.My, a.My)).ToList();
                foreach (var b in alike)
                {
                    var across = Math.Abs(b.X - a.X) / a.Mx;
                    if (across < 12 || Math.Abs(b.Y - a.Y) > Math.Abs(b.X - a.X) * 0.1) continue;
                    if (alike.Any(c => Like(Math.Abs(c.Y - a.Y) / a.My, across) && Math.Abs(c.X - a.X) <= Math.Abs(c.Y - a.Y) * 0.1)) return true;
                }
            }

            double? Module(int i) => Ratio(runs[i].Length, runs[i + 1].Length, runs[i + 2].Length, runs[i + 3].Length, runs[i + 4].Length);

            (int Middle, double Module)? Vertical(int x, int y, double module)
            {
                Span<int> length = stackalloc int[5];
                var at = y;
                bool Is(int row, bool wanted) => row >= 0 && row < height && (dark[row * width + x] == ink) == wanted;
                while (Is(at, true)) { at--; length[2]++; }
                while (Is(at, false)) { at--; length[1]++; }
                while (Is(at, true) && length[0] <= 4 * module) { at--; length[0]++; }
                at = y + 1;
                while (Is(at, true)) { at++; length[2]++; }
                while (Is(at, false)) { at++; length[3]++; }
                while (Is(at, true) && length[4] <= 4 * module) { at++; length[4]++; }
                if (Ratio(length[0], length[1], length[2], length[3], length[4]) is not { } v || v < module * 0.5 || v > module * 2) return null;
                return (at - length[4] - length[3] - (length[2] + 1) / 2, v);
            }

            // All the way round: light two modules out from the middle, dark three out.
            bool Square(int x, int y, double wide, double tall)
            {
                var wrong = 0;
                foreach (var (radius, wanted) in new[] { (2, false), (3, true) })
                    for (var i = -1; i <= 1; i++)
                        for (var j = -1; j <= 1; j++)
                        {
                            if (i == 0 && j == 0) continue;
                            int column = x + (int)Math.Round(i * radius * wide), row = y + (int)Math.Round(j * radius * tall);
                            if (column < 0 || column >= width || row < 0 || row >= height || (dark[row * width + column] == ink) != wanted) wrong++;
                        }
                return wrong <= 1;
            }
        }
        return false;

        static double? Ratio(int a, int b, int c, int d, int e)
        {
            var module = (a + b + c + d + e) / 7.0;
            bool Near(int run, int size) => Math.Abs(run - size * module) <= size * module * 0.45;
            return Near(a, 1) && Near(b, 1) && Near(c, 3) && Near(d, 1) && Near(e, 1) ? module : null;
        }
    }

    private const string Script = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        [Console]::OutputEncoding = [Text.Encoding]::UTF8
        Add-Type -AssemblyName System.Runtime.WindowsRuntime
        $null = [Windows.Media.Ocr.OcrEngine,Windows.Media.Ocr,ContentType=WindowsRuntime]
        $null = [Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
        $null = [Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
        $asTask = [WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
        function Wait($operation, [type]$type) { $task = $asTask.MakeGenericMethod($type).Invoke($null, @($operation)); $task.Wait(); $task.Result }
        $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
        if (-not $engine) { throw 'Windows has no OCR language installed.' }
        foreach ($file in Get-ChildItem -LiteralPath $env:STUDSHIFT_OCR -Filter *.png) {
            $stream = Wait ((Wait ([Windows.Storage.StorageFile]::GetFileFromPathAsync($file.FullName)) ([Windows.Storage.StorageFile])).OpenAsync('Read')) ([Windows.Storage.Streams.IRandomAccessStream])
            $decoder = Wait ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
            $bitmap = Wait ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
            $result = Wait ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
            "$($file.BaseName)`t$(($result.Lines | ForEach-Object Text) -join ' ')"
            $stream.Dispose()
        }
        """;

    private static IEnumerable<(int, string)> ReadText(string folder)
    {
        var start = new ProcessStartInfo("powershell.exe")
        {
            ArgumentList = { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)) },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.Environment["STUDSHIFT_OCR"] = folder;
        // Inherited from PowerShell 7 this would stop Windows PowerShell loading its own modules.
        start.Environment.Remove("PSModulePath");
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new IOException($"Pictures could not be checked for links, so nothing was uploaded: {errors.Result.Trim()}");
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t', 2))
            .Where(p => p.Length == 2).Select(p => (int.Parse(p[0]), p[1]));
    }
}
