using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Roblox;

/// <summary>
/// The browser interface. It only listens on this computer, and every request needs the key in the opened
/// address, so other web pages cannot start an upload. The work is done by the ordinary commands.
/// </summary>
public sealed partial class App(Func<string[], Task<int>> run, string? home = null)
{
    private readonly string _home = home ?? Environment.GetEnvironmentVariable("STUDSHIFT_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Studshift");
    private readonly string _token = System.Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private readonly StringBuilder _log = new();
    private string? _map;
    private List<string> _pictures = [];
    private volatile bool _busy;

    private string Folder(params string[] parts) => Path.Combine([_home, _map!, .. parts]);
    private string BspFile => Folder("input", _map + ".bsp");
    private string VisualFolder => Folder("visuals");
    private string Cache => Path.Combine(_home, "cache", "uploads.json");
    private bool Built => _map != null && File.Exists(Folder("visuals", "visuals.json")) && File.Exists(Folder("collision", _map + ".rbxm"))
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
            Reply(context, 403, "text/plain", "Open the address Studshift printed."u8.ToArray());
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
            case ("GET", "/image") when int.TryParse(query["i"], out var i) && i >= 0 && i < _pictures.Count:
                Reply(context, 200, "image/png", File.ReadAllBytes(Path.Combine(VisualFolder, _pictures[i])));
                return;
            case ("GET", "/script") when Built && File.Exists(Folder("upload", "finish.lua")):
                Reply(context, 200, "text/plain; charset=utf-8", File.ReadAllBytes(Folder("upload", "finish.lua")));
                return;
        }
        if (request.HttpMethod != "POST" || _busy)
        {
            Reply(context, _busy ? 409 : 404, "text/plain", Encoding.UTF8.GetBytes(_busy ? "Still working." : "Not found."));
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
                var scale = query["scale"] == "1/16" ? "1/16" : "0.07017543859649122";
                Start(() => Build(scale));
                break;
            case "/upload" when Built:
                var skip = await JsonSerializer.DeserializeAsync<string[]>(request.InputStream) ?? [];
                var output = OutputDirectory.Open(Folder("upload"), overwrite: true);
                var file = output.Write("skip.txt", Encoding.UTF8.GetBytes(string.Join('\n', skip)));
                Start(() => run(["upload", "--visuals", VisualFolder, "--output", output.Root, "--cache", Cache, "--skip-file", file, "--all"]));
                break;
            case "/openuse" when Built:
                Start(OpenUse);
                break;
            case "/folder" when _map != null:
                Process.Start(new ProcessStartInfo(Folder()) { UseShellExecute = true });
                break;
            default:
                Reply(context, 404, "text/plain", "Not found."u8.ToArray());
                return;
        }
        Json(context, State());
    }

    private object State()
    {
        var skipped = _map != null && File.Exists(Folder("upload", "skip.txt")) ? File.ReadAllLines(Folder("upload", "skip.txt")) : [];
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
            hasKey,
            pictures = built ? _pictures.Select(p => new { file = p, skip = skipped.Contains(p) }).ToArray() : [],
            script = built && File.Exists(Folder("upload", "finish.lua")),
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
        LoadPictures();
    }

    private void LoadPictures() => _pictures = Built
        ? [.. MapUpload.Plan(VisualFolder, Report(), _map!, texturedGlass: false).Textures.Keys.Order(StringComparer.OrdinalIgnoreCase)]
        : [];

    private VisualReport Report() => JsonSerializer.Deserialize<VisualReport>(File.ReadAllText(Folder("visuals", "visuals.json")))!;

    private void Start(Func<Task<int>> job)
    {
        _busy = true;
        lock (_log) _log.Clear();
        _ = Task.Run(async () =>
        {
            try
            {
                Console.WriteLine(await job() == 0 ? "Finished." : "Stopped with problems; see above.");
            }
            // The page must not stay "working" whatever the job threw.
            catch (Exception e) { Console.WriteLine($"Error: {e.Message}"); }
            finally { _busy = false; }
        });
    }

    private async Task<int> Build(string scale)
    {
        Console.WriteLine("Building collision and lighting...");
        var code = await run(["convert", BspFile, "--output", Folder("collision"), "--scale", scale, "--strafesnet-names", "--overwrite"]);
        if (code != 0) return code;
        Console.WriteLine("Building textures and models...");
        code = await run(["visuals", BspFile, "--output", VisualFolder, "--scale", scale, "--overwrite"]);
        if (code != 0) return code;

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
        LoadPictures();
        return 0;
    }

    private async Task<int> OpenUse()
    {
        var upload = Folder("upload");
        var skip = Path.Combine(upload, "skip.txt");
        string[] skipArgs = File.Exists(skip) ? ["--skip-file", skip] : [];
        var plan = MapUpload.Plan(VisualFolder, Report(), _map!, texturedGlass: false, File.Exists(skip) ? File.ReadAllLines(skip) : null);
        var ids = File.Exists(Cache) ? JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(Cache))! : [];
        // finish.lua marks its list with the first model's ID, so another map's meshes are never picked up.
        var first = plan.Models.Count > 0 && ids.TryGetValue(plan.Models[0].Item.Key, out var id) ? id : 0;
        var meshes = first == 0 ? [] : StudioLogs().Select(log => MapUpload.MeshIds(ReadShared(log), first)).FirstOrDefault(m => m.Length > 0) ?? [];
        if (meshes.Length == 0)
        {
            Console.WriteLine("The mesh IDs are not in a Studio log yet. Upload, run the Studio script, then try again.");
            return 1;
        }
        return await run(["upload", "--visuals", VisualFolder, "--output", upload, "--cache", Cache, .. skipArgs,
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
        Reply(context, 200, "application/json", JsonSerializer.SerializeToUtf8Bytes(value));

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
