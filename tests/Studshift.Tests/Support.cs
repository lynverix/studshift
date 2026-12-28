using Studshift.Core.Roblox;
using System.Diagnostics;
using System.Text;
using Studshift.Core.Assets;

namespace Studshift.Tests;

/// <summary>A directory created by, and deleted only by, one test.</summary>
public sealed class TempDir : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("studshift-test-").FullName;
    public string At(params string[] parts) => Path.GetFullPath(Path.Combine([Root, .. parts]));

    public string Write(string name, byte[] data)
    {
        var path = At(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }

    public string Write(string name, string text) => Write(name, Encoding.UTF8.GetBytes(text));
    public void Dispose() => Directory.Delete(Root, recursive: true);
}

public static class Env
{
    public static readonly string? Css = Environment.GetEnvironmentVariable("STUDSHIFT_CSS_DIR")
        ?? GameLocator.FindCounterStrikeSource().FirstOrDefault();

    public static string Map(string name) => Path.Combine(Css!, "cstrike", "maps", name + ".bsp");

    public static readonly string? Tools = FindUp(".tools");
    public static readonly string? VtfCmd = Environment.GetEnvironmentVariable("STUDSHIFT_VTFCMD")
        ?? (Tools is null ? null : Directory.EnumerateFiles(Tools, "VTFCmd.exe", SearchOption.AllDirectories).FirstOrDefault());
    public static readonly bool HasBspSource = Tools is not null && File.Exists(Path.Combine(Tools, "bspsrc", "bin", "java.exe"));

    private static string? FindUp(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, name))) return Path.Combine(dir.FullName, name);
        return null;
    }

    public static (int Code, string Output) Run(string file, params string[] args)
    {
        var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }

    public static (int Code, string Output) Cli(params string[] args)
    {
        var dll = Path.Combine(AppContext.BaseDirectory, "studshift.dll");
        Assert.True(File.Exists(dll), "CLI assembly is missing from the test output");
        return Run(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet", [dll, .. args]);
    }
}

// Missing local content shows up as "skipped", never as a silent pass.
public sealed class CssFactAttribute : FactAttribute
{
    public CssFactAttribute() { if (Env.Css is null) Skip = "Counter-Strike: Source is not installed."; }
}

public sealed class BspSourceFactAttribute : FactAttribute
{
    public BspSourceFactAttribute() { if (Env.Css is null || !Env.HasBspSource) Skip = "Needs CS:S and .tools/bspsrc."; }
}

public sealed class VtfCmdFactAttribute : FactAttribute
{
    public VtfCmdFactAttribute() { if (Env.VtfCmd is null) Skip = "VTFCmd is not available."; }
}

public static class Fixtures
{
    private static string Side(string plane, string material) =>
        $"side {{ \"plane\" \"{plane}\" \"material\" \"{material}\" }}\n";

    /// <summary>A 128-unit cube using Hammer's plane point order.</summary>
    public static string CubeVmf(string material = "dev/dev_measuregeneric01") =>
        "world { \"classname\" \"worldspawn\" solid { \"id\" \"1\"\n"
        + Side("(-64 64 64) (64 64 64) (64 -64 64)", material)
        + Side("(-64 -64 -64) (64 -64 -64) (64 64 -64)", material)
        + Side("(-64 64 64) (-64 -64 64) (-64 -64 -64)", material)
        + Side("(64 64 -64) (64 -64 -64) (64 -64 64)", material)
        + Side("(64 64 64) (-64 64 64) (-64 64 -64)", material)
        + Side("(64 -64 -64) (-64 -64 -64) (-64 -64 64)", material)
        + "} }";
}

public static class Models
{
    /// <summary>Everything in the Triggers folder, whichever course folder it is in.</summary>
    public static List<RobloxInstance> Triggers(this RobloxInstance root) =>
        [.. root.Children.Single(c => c.Name == "Triggers").Children.SelectMany(c => c.ClassName == "Folder" ? c.Children : [c])];
}
