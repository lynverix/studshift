using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Studshift.Core.Imaging;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Roblox;

/// <summary>
/// The browser interface. It only listens on this computer, and every request needs the key in the opened
/// address, so other web pages cannot start an upload. The work is done by the ordinary commands.
/// </summary>
public sealed partial class App(Func<string[], Task<int>> run, string? home = null, Func<string, Task<MapCredit?>>? findCredit = null)
{
    // Change the number to make every map build again. It is the last file a build writes.
    private const string MaterialsFile = "materials-v27.json";
    private const string FlaggedFile = "flagged.json";
    private readonly string _home = Path.GetFullPath(home ?? Environment.GetEnvironmentVariable("STUDSHIFT_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Studshift Maps"));
    private readonly string _token = System.Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private readonly StringBuilder _log = new();
    private string? _map;
    private volatile bool _busy;

    private string Folder(params string[] parts) => Path.Combine([_home, _map!, .. parts]);
    private string BspFile => Folder("input", _map + ".bsp");
    private string VisualFolder => Folder("visuals");
    private string Cache => Path.Combine(_home, "cache", "uploads.json");
    private string AutoMarker => Path.Combine(_home, "autorun");
    private static string PluginFolder => Environment.GetEnvironmentVariable("STUDSHIFT_PLUGINS")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Plugins");
    private string PluginFile => Path.Combine(PluginFolder, $"Studshift_{_map}.rbxmx");
    private bool Built => _map != null && File.Exists(Folder("visuals", "visuals.json")) && File.Exists(Folder("collision", _map + ".rbxm"))
        && File.Exists(Folder("visuals", MaterialsFile))
        && File.GetLastWriteTimeUtc(Folder("visuals", "visuals.json")) >= File.GetLastWriteTimeUtc(BspFile);

    public async Task<int> Serve(string? map, CancellationToken cancel, bool browser = true, Action<string>? started = null)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        using var stop = cancel.Register(listener.Stop);

        var url = $"http://localhost:{port}/?t={_token}";
        var console = Console.Out;
        console.WriteLine($"Studshift is running at {url}\nClose this window to quit.");
        if (map != null) Add(Path.GetFileName(map), File.ReadAllBytes(map));
        var tee = TextWriter.Synchronized(new Tee(console, _log));
        Console.SetOut(tee);
        Console.SetError(tee);
        started?.Invoke(url);
        if (browser)
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { console.WriteLine("Open that address in your browser."); }

        while (!cancel.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { break; }
            try { await Handle(context); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException
                or HttpListenerException or InvalidOperationException)
            {
                Console.WriteLine($"Error: {e.Message}");
                try { Reply(context, 400, "text/plain", Encoding.UTF8.GetBytes(e.Message)); }
                catch (Exception again) when (again is HttpListenerException or InvalidOperationException or ObjectDisposedException) { }
            }
        }
        return 0;
    }

    private async Task Handle(HttpListenerContext context)
    {
        var request = context.Request;
        var path = request.Url!.AbsolutePath;
        var get = request.HttpMethod == "GET";
        // Pictures and the page itself cannot send headers; everything that changes something must.
        var token = request.Headers["X-Token"] ?? (get ? request.QueryString["t"] : null);
        if (token != _token)
        {
            Reply(context, 403, "text/plain", "open the link studshift printed"u8.ToArray());
            return;
        }
        var query = request.QueryString;
        switch (request.HttpMethod, path)
        {
            case ("GET", "/"):
                using (var page = typeof(App).Assembly.GetManifestResourceStream("app.html")!)
                using (var bytes = new MemoryStream())
                {
                    page.CopyTo(bytes);
                    Reply(context, 200, "text/html; charset=utf-8", bytes.ToArray());
                }
                return;
            case ("GET", "/state"):
                Json(context, State());
                return;
            case ("GET", "/data"):
                Json(context, Data());
                return;
            case ("GET", "/file") when Built && query["p"] is { } asked:
                var from = query["from"] == "preview" ? Folder("preview") : VisualFolder;
                var full = Path.GetFullPath(Path.Combine(from, asked));
                if (!full.StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) break;
                // A preview without pictures of its own shows those of the build.
                if (!File.Exists(full) && full.EndsWith(".png")) full = Path.Combine(VisualFolder, Path.GetRelativePath(from, full));
                if (!File.Exists(full)) break;
                Reply(context, 200, full.EndsWith(".png") ? "image/png" : "application/octet-stream", File.ReadAllBytes(full));
                return;
            case ("GET", "/script") when Built && File.Exists(Folder("upload", "finish.lua")):
                Reply(context, 200, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(File.ReadAllText(Folder("upload", "finish.lua")) + Renames()));
                return;
        }
        if (request.HttpMethod != "POST" || _busy)
        {
            Reply(context, _busy ? 409 : 404, "text/plain", Encoding.UTF8.GetBytes(_busy ? "still working" : "Not found."));
            return;
        }
        switch (path)
        {
            case "/map":
                using (var body = new MemoryStream())
                {
                    await request.InputStream.CopyToAsync(body);
                    Add(query["name"] ?? "", body.ToArray());
                }
                break;
            case "/select":
                Select(query["name"] ?? "");
                break;
            case "/build" when _map != null:
                var scale = Scale(query["scale"]);
                var baked = query["baked"] == "1";
                var shadows = query["shadows"] ?? "1";
                var detail = query["detail"] ?? "2";
                string[] blend = Blend(query["steps"], query["blend"]);
                Start(() => Build(scale, baked, shadows, detail, blend));
                break;
            case "/preview" when Built:
                // In a folder of their own: the built map stays as it is until a rebuild. Only the meshes are needed,
                // unless the map blends terrain, whose pictures depend on the choice.
                var blends = Read<VisualReport>("visuals", "visuals.json")?.Textures.Any(t => t.MadeFrom != null) == true;
                string[] ask = ["visuals", BspFile, .. OwnAssets, "--output", Folder("preview"), "--scale", Scale(query["scale"]), "--overwrite",
                    "--baked-light", "--light-detail", query["detail"] ?? "2", .. Blend(query["steps"], query["blend"]),
                    .. blends ? Replacements : ["--geometry-only"]];
                Start(() => run(ask));
                break;
            case "/save" when Built:
                var save = await JsonSerializer.DeserializeAsync<JsonElement>(request.InputStream);
                var store = OutputDirectory.Open(Folder("upload"), overwrite: true);
                store.Write("edits.json", Encoding.UTF8.GetBytes(save.GetProperty("edits").GetRawText()));
                store.Write("names.json", Encoding.UTF8.GetBytes(save.GetProperty("names").GetRawText()));
                break;
            case "/replace" when Built && query["p"] is { } wanted:
                using (var body = new MemoryStream())
                {
                    await request.InputStream.CopyToAsync(body);
                    Replace(wanted, body.ToArray());
                }
                Json(context, Data());
                return;
            case "/upload" when Built:
                var skip = await JsonSerializer.DeserializeAsync<string[]>(request.InputStream) ?? [];
                var output = OutputDirectory.Open(Folder("upload"), overwrite: true);
                var file = output.Write("skip.txt", Encoding.UTF8.GetBytes(string.Join('\n', skip)));
                Start(async () =>
                {
                    var code = await run(["upload", "--visuals", VisualFolder, "--output", output.Root, "--cache", Cache, "--skip-file", file,
                    .. File.Exists(Folder("upload", "names.json")) ? ["--names", Folder("upload", "names.json")] : Array.Empty<string>(),
                    .. SceneryOption,
                    // Already checked: flagged pictures start unticked, so a ticked one is meant.
                    .. File.Exists(Folder("visuals", FlaggedFile)) ? ["--no-picture-check"] : Array.Empty<string>(), "--all"]);
                    if (code == 0 && File.Exists(AutoMarker)) InstallPlugin();
                    return code;
                });
                break;
            case "/openuse" when Built:
                Start(OpenUse);
                break;
            case "/auto":
                if (query["on"] == "1")
                {
                    Directory.CreateDirectory(_home);
                    File.WriteAllText(AutoMarker, "");
                    InstallPlugin();
                }
                else
                {
                    File.Delete(AutoMarker);
                    // Only the plugins Studshift wrote.
                    if (Directory.Exists(PluginFolder))
                        foreach (var plugin in Directory.GetFiles(PluginFolder, "Studshift_*.rbxmx")) File.Delete(plugin);
                }
                break;
            case "/place" when Built && File.Exists(Folder("collision", _map + ".rbxl")):
                Process.Start(new ProcessStartInfo(PlaceCopy()) { UseShellExecute = true });
                break;
            // For opening from a Studio window that is already signed in to another account than the one files open with.
            case "/placepath" when Built && File.Exists(Folder("collision", _map + ".rbxl")):
                Json(context, PlaceCopy());
                return;
            case "/folder" when _map != null:
                Process.Start(new ProcessStartInfo(Folder()) { UseShellExecute = true });
                break;
            default:
                Reply(context, 404, "text/plain", "Not found."u8.ToArray());
                return;
        }
        Json(context, State());
    }

    // A fresh copy each time, so a place saved from Studio is never written over.
    private string PlaceCopy()
    {
        var places = OutputDirectory.Open(Folder("places"), overwrite: true);
        return places.Write(places.FreeName(_map + ".rbxl"), File.ReadAllBytes(Folder("collision", _map + ".rbxl")));
    }

    private static readonly (string Choice, string Value)[] Scales =
        [("1/16", "1/16"), ("fit", "0.07017543859649122"), ("1/13.63", "1/13.6286"), ("1/12", "1/12")];

    private static string Scale(string? asked) => Scales.FirstOrDefault(s => s.Choice == asked, Scales[0]).Value;

    // The choice the map was last built with, so opening or rebuilding it does not change its size.
    private string BuiltScale()
    {
        var file = Folder("collision", "conversion-report.json");
        if (!File.Exists(file)) return Scales[0].Choice;
        using var report = JsonDocument.Parse(File.ReadAllText(file));
        var built = report.RootElement.GetProperty("Scale").GetDouble();
        return Scales.FirstOrDefault(s => Math.Abs(CoordinateTransform.ParseScale(s.Value) - built) < 1e-9, Scales[0]).Choice;
    }

    /// <summary>
    /// Uses the user's own picture instead of one from the map, now and in later builds, or with no data goes back
    /// to the map's own. The first original is kept beside the replacements.
    /// </summary>
    private void Replace(string file, byte[] png)
    {
        if (!Pictures(Report()).Contains(file, StringComparer.OrdinalIgnoreCase)) throw new InvalidDataException($"Not a picture of this map: {file}");
        var name = file["textures/".Length..];
        var visuals = OutputDirectory.Open(VisualFolder, overwrite: true);
        var (mine, original) = (Path.Combine(Folder("replacements"), name), Path.Combine(Folder("originals"), name));
        if (png.Length == 0)
        {
            if (!File.Exists(original)) return;
            visuals.Write(file, File.ReadAllBytes(original));
            File.Delete(mine);
        }
        else
        {
            var (width, height, _) = Png.Decode(png);
            if (Math.Max(width, height) > 1024) throw new InvalidDataException("Roblox takes pictures up to 1024 pixels wide or high.");
            if (!File.Exists(original))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(original)!);
                File.Copy(Path.Combine(VisualFolder, file), original);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(mine)!);
            File.WriteAllBytes(mine, png);
            visuals.Write(file, png);
        }
        CheckPictures();
    }

    private void InstallPlugin()
    {
        if (!Built || !File.Exists(Folder("upload", "finish.lua"))) return;
        Directory.CreateDirectory(PluginFolder);
        File.WriteAllBytes(PluginFile, MapUpload.Plugin(_map!, File.ReadAllText(Folder("upload", "finish.lua")) + Renames()));
        Console.WriteLine("studio will run the script when you open the place");
    }

    // Appended to finish.lua, where "folder" holds the placed meshes.
    private string Renames()
    {
        static string Quote(string s) => "\"" + new string([.. s.Where(c => c >= ' ' && c != '"' && c != '\\')]) + "\"";
        var pairs = (Read<Dictionary<string, string>>("upload", "names.json") ?? []).Where(n => n.Key.StartsWith("model:"))
            .Select(n => $"[{Quote(n.Key[6..])}]={Quote(n.Value)}");
        return $"\ndo local renames = {{{string.Join(',', pairs)}}} for _, p in folder:GetDescendants() do p.Name = renames[p.Name] or p.Name end end\n";
    }

    private sealed record Before(double Shadows = 1, int Detail = BakedLight.UsualDetail, int BlendSteps = TextureBlend.UsualSteps, bool SharedBlend = false);

    private object State()
    {
        var built = Built;
        var coverage = built && File.Exists(Folder("visuals", "coverage.txt")) ? File.ReadAllLines(Folder("visuals", "coverage.txt")) : [];
        string log;
        lock (_log) log = _log.ToString();
        var hasKey = true;
        try { OpenCloud.ReadKey(); }
        catch (OpenCloudException) { hasKey = false; }
        return new
        {
            busy = _busy,
            log,
            map = _map,
            maps = Directory.Exists(_home)
                ? Directory.GetDirectories(_home).Where(d => Directory.Exists(Path.Combine(d, "input"))).Select(Path.GetFileName).ToArray()
                : [],
            built,
            preview = built && File.Exists(Folder("preview", "visuals.json")) ? File.GetLastWriteTimeUtc(Folder("preview", "visuals.json")).Ticks.ToString() : "",
            // For a map that has to be built again, the choices it was built with before.
            before = !built && _map != null && !_busy && Read<Before>("visuals", "visuals.json") is { } old ? new { old.Shadows, old.Detail, old.BlendSteps, old.SharedBlend, scale = BuiltScale() } : null,
            hasKey,
            version = built ? File.GetLastWriteTimeUtc(Folder("visuals", "visuals.json")).Ticks.ToString() : "",
            script = built && File.Exists(Folder("upload", "finish.lua")),
            auto = File.Exists(AutoMarker),
            coverage,
        };
    }

    [GeneratedRegex(@"^[\w\-()\[\] ][\w.\-()\[\] ]*\.bsp$", RegexOptions.IgnoreCase)]
    private static partial Regex MapFile();

    private void Add(string file, byte[] data)
    {
        if (!MapFile().IsMatch(file)) throw new InvalidDataException($"Not a usable .bsp file name: {file}");
        var name = Path.GetFileNameWithoutExtension(file);
        var output = OutputDirectory.Open(Path.Combine(_home, name, "input"), overwrite: true);
        var target = output.Resolve(name + ".bsp");
        // The same file again keeps what was already built from it.
        if (!File.Exists(target) || !File.ReadAllBytes(target).AsSpan().SequenceEqual(data)) output.Write(name + ".bsp", data);
        Select(name);
    }

    private void Select(string name)
    {
        if (!MapFile().IsMatch(name + ".bsp") || !File.Exists(Path.Combine(_home, name, "input", name + ".bsp")))
            throw new InvalidDataException($"Unknown map: {name}");
        _map = name;
        lock (_log) _log.Clear();
    }

    [GeneratedRegex("sex|nude|naked|porn|hentai|saddam|hitler|nazi|swastika|weed|drug|blood|gore|beer|vodka|discord|youtube|www|http|logo|madison|hic[ _]|nsfw|xxx|onlyfans|pussy|kkk|suicide|fuck|shit|dick|penis|boob|tits|ahegao|rape|kys|nigg|fag|credit|thank|twitch|twitter|instagram|qr[_ ]?code|peposleep", RegexOptions.IgnoreCase)]
    private static partial Regex Suspect();

    /// <summary>A name worth a second look before it reaches Roblox. It says nothing about what a picture shows.</summary>
    public static bool Flagged(string name) => NameFilter.Clean(name) != name || Suspect().IsMatch(name) || HasBadWord(name);

    private static readonly HashSet<string> BadWords = LoadBadWords();

    private static HashSet<string> LoadBadWords()
    {
        using var reader = new StreamReader(typeof(App).Assembly.GetManifestResourceStream("words.txt")!);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    // Whole words only, so "glass" and "cockpit" pass. Also read without trailing numbers and with digits as letters.
    private static bool HasBadWord(string name)
    {
        var words = NameWord().Matches(name).Select(m => m.Value).ToList();
        return words.Concat(words.Zip(words.Skip(1), (a, b) => a + " " + b)).Any(word => BadWords.Contains(word)
            || BadWords.Contains(word.TrimEnd("0123456789".ToCharArray()))
            || word.Any(char.IsLetter) && BadWords.Contains(word.Replace('0', 'o').Replace('1', 'i').Replace('3', 'e').Replace('4', 'a').Replace('5', 's').Replace('@', 'a').Replace('$', 's')));
    }

    [GeneratedRegex("[A-Za-z0-9@$]+")]
    private static partial Regex NameWord();

    private T? Read<T>(params string[] parts) where T : class => File.Exists(Folder(parts))
        ? JsonSerializer.Deserialize<T>(File.ReadAllText(Folder(parts)), MapEdits.Json) : null;

    private object Data()
    {
        if (!Built) return new { };
        var report = Report();
        if (!File.Exists(Folder("visuals", FlaggedFile)))
            // Without the file the upload still checks the pictures itself.
            try { CheckPictures(); }
            catch (IOException e) { Console.WriteLine(e.Message); }
        var found = Read<List<string>>("visuals", FlaggedFile) ?? [];
        var pictures = Pictures(report).Select(file => new { file, flagged = found.Contains(file) || Named(report, file), replaced = File.Exists(Path.Combine(Folder("replacements"), file["textures/".Length..])) })
            .OrderByDescending(p => p.flagged).ThenBy(p => p.file, StringComparer.OrdinalIgnoreCase).ToList();
        return new
        {
            pictures,
            mapName = MapCredits.DisplayName(_map!),
            creator = Read<MapCredit>("upload", "credits.json")?.Creator,
            baked = report.Baked,
            scale = BuiltScale(),
            shadows = report.Shadows,
            detail = report.Detail,
            blendSteps = report.BlendSteps,
            sharedBlend = report.SharedBlend,
            hasBlends = report.Textures.Any(t => t.MadeFrom != null),
            sky = report.Sky,
            lighting = Read<RobloxLighting>("collision", "lighting.json"),
            materials = Read<List<MaterialNote>>("visuals", MaterialsFile) ?? [],
            models = report.Meshes.Select(m => new { name = m.Name, material = m.Material, prop = m.Places != null, glow = m.Glow, water = m.Water, seeThrough = m.Glass || m.AlphaMode != "OPAQUE", flagged = Flagged(m.Material) || Flagged(m.Model ?? "") })
                .OrderByDescending(m => m.flagged).ThenByDescending(m => m.prop).ToList(),
            parts = (Read<List<SpecialPart>>("collision", "parts.json") ?? []).Select(p => new
            {
                p.Key, p.Name, p.Position, p.Size, p.Velocity, p.CanCollide, p.Corners, p.Source, p.Place, p.Group, p.Beam,
                light = p.Light is { } l ? new { l.Brightness, l.Range, l.Angle, color = new int[] { l.Color.R, l.Color.G, l.Color.B } } : null,
                particles = p.Particles is { } e ? new
                {
                    e.Style, e.Rate, e.LifeMin, e.LifeMax, e.SpeedMin, e.SpeedMax, e.StartSize, e.EndSize, e.Opacity, e.Spread, e.Fall,
                    color = new int[] { e.Color.R, e.Color.G, e.Color.B },
                } : null,
            }),
            edits = Read<Edits>("upload", "edits.json") ?? new Edits(),
            names = Read<Dictionary<string, string>>("upload", "names.json") ?? [],
            skip = File.Exists(Folder("upload", "skip.txt")) ? File.ReadAllLines(Folder("upload", "skip.txt")) : null,
        };
    }

    private static IEnumerable<string> Pictures(VisualReport report) => report.Meshes.Where(m => m.Texture != null && !m.Glass).Select(m => m.Texture!)
        .Concat(report.Sky?.Values.ToArray() ?? [])
        .Concat(report.Textures.Where(t => t.MadeFrom != null && report.Meshes.Any(m => m.Texture == t.File)).SelectMany(t => t.MadeFrom!))
        .Distinct(StringComparer.OrdinalIgnoreCase);

    private static bool Named(VisualReport report, string file) => Flagged(file)
        || report.Meshes.Where(m => m.Texture == file).Any(m => Flagged(m.Material) || Flagged(m.Model ?? ""));

    // Flagged pictures start unticked, including in a list of unticked pictures saved earlier.
    private void CheckPictures()
    {
        var report = Report();
        var files = Pictures(report).ToList();
        Console.WriteLine($"Checking {files.Count} pictures for links, QR codes and names...");
        var found = PictureCheck.Check(files.ToDictionary(f => f, f => File.ReadAllBytes(Path.Combine(VisualFolder, f))));
        foreach (var (file, why) in found) Console.WriteLine($"Unticked {file}: {why}");
        var flagged = files.Where(f => found.ContainsKey(f) || Named(report, f)).ToList();
        var skip = Folder("upload", "skip.txt");
        if (File.Exists(skip))
            OutputDirectory.Open(Folder("upload"), overwrite: true).Write("skip.txt",
                Encoding.UTF8.GetBytes(string.Join('\n', Untick(File.ReadAllLines(skip), flagged, Read<List<string>>("visuals", FlaggedFile) ?? []))));
        OutputDirectory.Open(VisualFolder, overwrite: true).Write(FlaggedFile, JsonSerializer.SerializeToUtf8Bytes(flagged));
    }

    /// <summary>Adds newly flagged pictures. Ones flagged before and ticked again since stay ticked.</summary>
    public static string[] Untick(string[] skip, IEnumerable<string> flagged, IEnumerable<string> before) => [.. skip.Union(flagged.Except(before))];

    private VisualReport Report() => JsonSerializer.Deserialize<VisualReport>(File.ReadAllText(Folder("visuals", "visuals.json")))!;

    private void Start(Func<Task<int>> job)
    {
        _busy = true;
        lock (_log) _log.Clear();
        _ = Task.Run(async () =>
        {
            try
            {
                Console.WriteLine(await job() == 0 ? "done" : "stopped, check the log");
            }
            // The page must not stay "working" whatever the job threw.
            catch (Exception e) { Console.WriteLine($"Error: {e.Message}"); }
            finally { _busy = false; }
        });
    }

    private static string[] Blend(string? steps, string? mode) =>
        ["--blend-steps", steps ?? $"{TextureBlend.UsualSteps}", .. mode == "shared" ? ["--shared-blend"] : Array.Empty<string>()];

    // Cleaned copies of pictures that must not be uploaded as they are, by their path under "textures".
    // The map's own come first, then the ones for every map.
    private string[] Replacements
    {
        get
        {
            var folders = string.Join('|', new[] { Folder("replacements"), Path.Combine(_home, "replacements") }.Where(Directory.Exists));
            return folders.Length > 0 ? ["--replace", folders] : [];
        }
    }

    private async Task<int> Build(string scale, bool baked, string shadows, string detail, string[] blend)
    {
        var credit = await Credit();
        Console.WriteLine("Building collision and lighting...");
        var code = await run(["convert", BspFile, "--output", Folder("collision"), "--scale", scale, "--strafesnet-names", "--overwrite", .. OwnAssets,
            .. baked ? ["--baked-light"] : Array.Empty<string>(),
            .. credit is null ? Array.Empty<string>() : ["--creator", credit.Creator],
            .. File.Exists(Folder("upload", "edits.json")) ? ["--edits", Folder("upload", "edits.json")] : Array.Empty<string>()]);
        if (code != 0) return code;
        Console.WriteLine("Building textures and models...");
        code = await run(["visuals", BspFile, "--output", VisualFolder, "--scale", scale, "--overwrite",
            .. baked ? ["--baked-light", "--shadows", shadows, "--light-detail", detail] : Array.Empty<string>(),
            .. OwnAssets, .. Replacements, .. blend]);
        if (code != 0) return code;

        CheckPictures();
        // The script is made from the build, so an old one would undo what was just rebuilt.
        if (File.Exists(Folder("upload", "finish.lua")))
        {
            var skipped = Folder("upload", "skip.txt");
            code = await run(["upload", "--visuals", VisualFolder, "--output", Folder("upload"), "--cache", Cache, "--script-only",
                .. SceneryOption, .. File.Exists(skipped) ? ["--skip-file", skipped] : Array.Empty<string>()]);
            if (code != 0) return code;
        }

        var visual = Report();
        using var report = JsonDocument.Parse(File.ReadAllText(Folder("collision", "conversion-report.json")));
        string[] lines =
        [
            .. Coverage.Entities(Bsp.Parse(File.ReadAllBytes(BspFile)).Entities()),
            .. report.RootElement.GetProperty("Warnings").EnumerateArray().Select(w => w.GetString()!),
            .. visual.Missing.Select(m => "Missing: " + m),
            .. visual.NotApplied ?? [],
        ];
        OutputDirectory.Open(VisualFolder, overwrite: true).Write("coverage.txt", Encoding.UTF8.GetBytes(string.Join('\n', lines.Distinct())));
        using var assets = Assets();
        var special = visual.Meshes.Select(m => m.Material).Distinct().Order().Select(m => Describe(assets, m)).Where(m => m.Notes.Count > 0);
        OutputDirectory.Open(VisualFolder, overwrite: true).Write(MaterialsFile,
            JsonSerializer.SerializeToUtf8Bytes(special, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        if (File.Exists(AutoMarker)) InstallPlugin();
        return 0;
    }

    // Looked up once for each map, and again at the next build if nothing was found.
    private async Task<MapCredit?> Credit()
    {
        if (Read<MapCredit>("upload", "credits.json") is { } known) return known;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var credit = await (findCredit ?? (map => MapCredits.FindAsync(http, map)))(_map!);
            if (credit is null) Console.WriteLine("Creator not found online. Type it under Upload and Studio, then rebuild.");
            else
            {
                Console.WriteLine($"Creator, from {credit.Source}: {credit.Creator}");
                OutputDirectory.Open(Folder("upload"), overwrite: true).Write("credits.json", JsonSerializer.SerializeToUtf8Bytes(credit, MapEdits.Json));
            }
            return credit;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            Console.WriteLine($"Could not look up the creator: {e.Message}");
            return null;
        }
    }

    private string[] SceneryOption => Read<Edits>("upload", "edits.json")?.Scenery == false ? ["--no-scenery"] : [];

    // Materials and models for maps from games that are not installed.
    private string[] OwnAssets => Directory.Exists(Path.Combine(_home, "assets")) ? ["--assets", Path.Combine(_home, "assets")] : [];

    private sealed record MaterialNote(string Name, List<string> Notes, string Text);

    private AssetFileSystem Assets()
    {
        var bsp = Bsp.Parse(File.ReadAllBytes(BspFile));
        return AssetFileSystem.ForCounterStrikeSource(GameLocator.Resolve(null), OwnAssets.Skip(1), bsp.Pakfile, bsp.IsGlobalOffensive);
    }

    private static MaterialNote Describe(AssetFileSystem assets, string material)
    {
        if (assets.TryRead($"materials/{material}.vmt") is not { } asset)
            return new(material, ["no .vmt, using a flat colour"], "");
        var text = Encoding.UTF8.GetString(asset.Data);
        try
        {
            var vmt = Vmt.Parse(text, p => assets.TryRead(p) is { } a ? Encoding.UTF8.GetString(a.Data) : null);
            return new(material, vmt.Notes(text, p => assets.TryRead(p) != null), text);
        }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException)
        {
            return new(material, ["broken .vmt, using a flat colour"], text);
        }
    }

    private async Task<int> OpenUse()
    {
        var upload = Folder("upload");
        var skip = Path.Combine(upload, "skip.txt");
        string[] skipArgs = File.Exists(skip) ? ["--skip-file", skip] : [];
        var plan = MapUpload.Plan(VisualFolder, Report(), _map!, texturedGlass: false, File.Exists(skip) ? File.ReadAllLines(skip) : null, SceneryOption.Length == 0);
        var ids = File.Exists(Cache) ? JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(Cache))! : [];
        // finish.lua marks its list with the first model's ID, so another map's meshes are never picked up.
        var first = plan.Models.Count > 0 && ids.TryGetValue(plan.Models[0].Item.Key, out var id) ? id : 0;
        var meshes = first == 0 ? [] : StudioLogs().Select(log => MapUpload.MeshIds(ReadShared(log), first)).FirstOrDefault(m => m.Length > 0) ?? [];
        if (meshes.Length == 0)
        {
            Console.WriteLine("no mesh ids yet. upload, run the studio script, try again");
            return 1;
        }
        return await run(["upload", "--visuals", VisualFolder, "--output", upload, "--cache", Cache, .. SceneryOption, .. skipArgs,
            "--open-use", "--yes", "--mesh-ids", string.Join(',', meshes)]);
    }

    private static IEnumerable<string> StudioLogs()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*Studio*.log").OrderByDescending(File.GetLastWriteTimeUtc) : [];
    }

    // Studio keeps its current log open.
    private static IEnumerable<string> ReadShared(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        while (reader.ReadLine() is { } line) yield return line;
    }

    private static void Json(HttpListenerContext context, object value) =>
        Reply(context, 200, "application/json", JsonSerializer.SerializeToUtf8Bytes(value, MapEdits.Json));

    private static void Reply(HttpListenerContext context, int status, string type, byte[] data)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = type;
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.Close(data, willBlock: false);
    }

    private sealed class Tee(TextWriter console, StringBuilder log) : TextWriter
    {
        public override Encoding Encoding => console.Encoding;

        public override void Write(char value)
        {
            console.Write(value);
            lock (log) log.Append(value);
        }
    }
}
