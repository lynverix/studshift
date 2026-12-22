using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Studshift.Core.Tools;

public sealed class BspSourceException(string message) : Exception(message);

public sealed partial class BspSource
{
    private const string Launcher = "info.ata4.bspsrc.app/info.ata4.bspsrc.app.src.BspSourceLauncher";
    private readonly string _java;

    private BspSource(string java) => _java = java;

    /// <summary>STUDSHIFT_BSPSRC, then bspsrc/ beside the executable, then .tools/bspsrc above it or the working directory.</summary>
    public static BspSource Locate()
    {
        var candidates = new List<string?> { Environment.GetEnvironmentVariable("STUDSHIFT_BSPSRC"), Path.Combine(AppContext.BaseDirectory, "bspsrc") };
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                candidates.Add(Path.Combine(dir.FullName, ".tools", "bspsrc"));

        var java = candidates.Where(c => !string.IsNullOrEmpty(c))
            .Select(c => Path.Combine(c!, "bin", OperatingSystem.IsWindows() ? "java.exe" : "java"))
            .FirstOrDefault(File.Exists);
        return new BspSource(java ?? throw new BspSourceException("BSPSource was not found. Run scripts/fetch-tools.ps1."));
    }

    /// <summary>Decompiles into <paramref name="vmf"/>; embedded files are unpacked beside it. The BSP is not modified.</summary>
    public async Task DecompileAsync(string bsp, string vmf, Action<string>? log = null, CancellationToken cancel = default)
    {
        bsp = Path.GetFullPath(bsp);
        vmf = Path.GetFullPath(vmf);
        if (!File.Exists(bsp)) throw new FileNotFoundException($"BSP not found: {bsp}");
        // BSPSource writes a VMF, a log and unpacked assets; only an unused directory guarantees nothing is replaced.
        var folder = Path.GetDirectoryName(vmf)!;
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new IOException($"Decompile directory is not empty: {folder}");
        Directory.CreateDirectory(folder);

        var start = new ProcessStartInfo(_java) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in new[] { "-m", Launcher, "--unpack_embedded", "-o", vmf, bsp }) start.ArgumentList.Add(arg);

        var errors = new List<string>();
        using var process = new Process { StartInfo = start };
        void Receive(object _, DataReceivedEventArgs e)
        {
            if (e.Data is null) return;
            var line = Ansi().Replace(e.Data, "");
            lock (errors)
            {
                if (line.Contains(" ERROR ") || line.Contains("Exception")) errors.Add(line);
                log?.Invoke(line);
            }
        }
        process.OutputDataReceived += Receive;
        process.ErrorDataReceived += Receive;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancel);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        // BSPSource can report failures while still exiting with 0.
        if (process.ExitCode != 0 || !File.Exists(vmf))
            throw new BspSourceException($"BSPSource failed (exit code {process.ExitCode}): "
                + (errors.Count > 0 ? string.Join(Environment.NewLine, errors.Take(5)) : "no VMF was written."));
    }

    [GeneratedRegex(@"\x1B\[[0-9;]*m")]
    private static partial Regex Ansi();
}
