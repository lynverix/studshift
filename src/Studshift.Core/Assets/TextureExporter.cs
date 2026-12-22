using System.IO.Compression;
using System.Text.Json;
using Studshift.Core.Formats;
using Studshift.Core.Imaging;

namespace Studshift.Core.Assets;

public sealed record TextureRecord(
    string Source, string? Format, int Width, int Height, int Frames, int Faces, int Depth, int Mips,
    string? Flags, bool HdrClamped, IReadOnlyList<string> Outputs, int Skipped, string? Error);

public sealed record TextureExportOptions(
    bool Recursive = false, bool Overwrite = false, CompressionLevel Compression = CompressionLevel.Optimal);

public static class TextureExporter
{
    // Cubemap face order as stored in VTF; the seventh is the legacy sphere map.
    private static readonly string[] FaceNames = ["rt", "lf", "bk", "ft", "up", "dn", "sphere"];
    public const string ManifestName = "textures.json";

    public static IReadOnlyList<TextureRecord> ExportDirectory(
        string input, string output, TextureExportOptions options,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken cancel = default)
    {
        input = Path.GetFullPath(input);
        if (!Directory.Exists(input)) throw new DirectoryNotFoundException($"Input directory not found: {input}");

        var search = new EnumerationOptions { RecurseSubdirectories = options.Recursive, MatchCasing = MatchCasing.CaseInsensitive };
        var files = Directory.GetFiles(input, "*.vtf", search).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var records = new TextureRecord[files.Length];
        var target = OutputDirectory.Open(output, options.Overwrite, input);
        // Reserve every plain name first, so suffixes never depend on thread timing.
        var stems = files.Select(f => Path.ChangeExtension(Path.GetRelativePath(input, f), null)).ToArray();
        var claimed = new HashSet<string>(stems, StringComparer.OrdinalIgnoreCase);
        var done = 0;

        Parallel.For(0, files.Length, new ParallelOptions { CancellationToken = cancel }, i =>
        {
            var relative = Path.GetRelativePath(input, files[i]);
            records[i] = ExportFile(files[i], relative, stems[i], target, options, claimed, cancel);
            progress?.Report((Interlocked.Increment(ref done), files.Length));
        });

        target.Write(target.FreeName(ManifestName),
            JsonSerializer.SerializeToUtf8Bytes(records, new JsonSerializerOptions { WriteIndented = true }));
        return records;
    }

    private static TextureRecord ExportFile(string file, string relative, string stem, OutputDirectory output, TextureExportOptions options,
        HashSet<string> claimed, CancellationToken cancel)
    {
        var outputs = new List<string>();
        Vtf? vtf = null;
        string? error = null;
        var skipped = 0;
        try
        {
            vtf = Vtf.Parse(File.ReadAllBytes(file));
            for (var frame = 0; frame < vtf.Frames; frame++)
                for (var face = 0; face < vtf.Faces; face++)
                    for (var slice = 0; slice < vtf.Depth; slice++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        var name = stem
                            + (vtf.Frames > 1 ? $"_frame{frame:D3}" : "")
                            + (vtf.Faces > 1 ? $"_{FaceNames[face]}" : "")
                            + (vtf.Depth > 1 ? $"_slice{slice:D3}" : "");
                        var target = (name == stem ? name : Claim(name, claimed)) + ".png";
                        if (File.Exists(output.Resolve(target)) && !options.Overwrite)
                        {
                            skipped++;
                            continue;
                        }
                        output.Write(target, Png.Encode(vtf.Width, vtf.Height, vtf.DecodeRgba(frame, face, slice), options.Compression));
                        outputs.Add(target);
                    }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
            error = e.Message;
        }
        return new TextureRecord(relative, vtf?.Format.ToString(), vtf?.Width ?? 0, vtf?.Height ?? 0, vtf?.Frames ?? 0,
            vtf?.Faces ?? 0, vtf?.Depth ?? 0, vtf?.MipCount ?? 0, vtf?.Flags.ToString(), vtf?.IsHdr ?? false, outputs, skipped, error);
    }

    // e.g. frame 0 of "a.vtf" and a file literally named "a_frame000.vtf"; suffix the generated one.
    private static string Claim(string name, HashSet<string> claimed)
    {
        lock (claimed)
        {
            var result = name;
            for (var n = 2; !claimed.Add(result); n++) result = $"{name}_{n}";
            return result;
        }
    }
}
