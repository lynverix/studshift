using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;
using Studshift.Core.Tools;

const string Usage = """
    studshift — Counter-Strike: Source to Roblox converter (visuals and physics only, no gameplay)

      games
      textures export-png --input <dir> --output <dir> [--recursive] [--overwrite] [--compression fastest|optimal|smallest]
      textures info <file.vtf>
      material inspect <material> [--game <dir>] [--assets <dir>] [--bsp <map.bsp>]
      map inspect <map.bsp|map.vmf>
      map decompile <map.bsp> --output <dir>
      studio-test --output <dir>
      upload --visuals <dir> --output <dir> [--ask|--all|--open-use [--mesh-ids <id>,...] [--yes]] [--skip <text>[,<text>]] [--skip-file <file>] [--allow <text>[,<text>]] [--cache <file>] [--glass roblox|texture] [--no-scenery]
      visuals <map.bsp> --output <dir> [--scale <n>] [--game <dir>] [--assets <dir>] [--replace <dir>] [--overwrite] [--blend-steps 4|8|16] [--shared-blend]
      convert <map.bsp|map.vmf> --output <dir> [--scale 1/16|source2roblox|<n>[,<n>...]] [--game <dir>] [--assets <dir>] [--overwrite]
              [--strafesnet-names [--spawns <spawns.json>]] [--show-hidden] [--no-lighting] [--xml] [--terrain-water] [--terrain-tolerance <studs>]

    visuals writes textured glTF meshes and every packed texture (see textures.html); nothing is uploaded. --baked-light uses the map's own lightmaps (many more triangles).
    Terrain that blends two pictures does so in --blend-steps 4, 8 (default) or 16 steps. --shared-blend puts the
    in-between steps of each blend in one picture: fewer meshes and uploads, less sharp.
    --replace takes PNGs from <dir>, laid out like the textures folder, instead of the originals. Several folders are split by |.
    --no-scenery leaves the 3D skybox scenery out of the upload.
    --terrain-water fills water with Roblox terrain when the map loads, through a script in the model.
    upload lists what it would send. --ask confirms (and can rename) each asset, --all sends everything; IDs are kept
    in <output>/uploads.json and reused. It writes finish.lua for the Studio command bar.
    Pictures with a readable link or a QR code are held back (--allow sends them anyway). The check can miss.
    --open-use lets every game use the uploaded images and meshes (permanent, asks first).
    The key is read from the STUDSHIFT_ROBLOX_API_KEY environment variable.
    --scale sets studs per Hammer unit (default 1/16); list several to get one model per scale.
    Parts the game does not draw (clips, triggers, nodraw) are invisible; --show-hidden colours them.
    Terrain collision may be up to --terrain-tolerance studs (default 0.25) from the drawn ground to save parts; 0 keeps it exact.
    The model is a binary .rbxm; --xml writes a readable .rbxmx instead.
    The model includes LightingScript, set from the map's sun and fog; --no-lighting omits it.
    --strafesnet-names names parts Surf, Trigger# and Spawn#. Those names act as gameplay in StrafesNET.
    Output directories must be new, empty, or created by Studshift. VMFs are never overwritten;
    other Studshift outputs are replaced only with --overwrite.
    convert currently exports collision geometry, volumes and entity metadata; not visuals or props.

    Run studshift with no arguments, or drop a .bsp on it, to use it in the browser.
    """;

using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

var map = args is [var only] && only.EndsWith(".bsp", StringComparison.OrdinalIgnoreCase) && File.Exists(only) ? only : null;
return args.Length == 0 || map != null ? await new App(Run).Serve(map, cancel.Token, browser: Environment.GetEnvironmentVariable("STUDSHIFT_NO_BROWSER") != "1") : await Run(args);

async Task<int> Run(string[] args)
{
  try
  {
    var cli = new Arguments(args);
    if (cli.Flag("help"))
    {
        Console.WriteLine(Usage);
        return 0;
    }
    return (cli.Next(), cli.Next(optional: true)) switch
    {
        ("games", null) => Games(cli),
        ("textures", "export-png") => ExportPng(cli),
        ("textures", "info") => TextureInfo(cli),
        ("material", "inspect") => InspectMaterial(cli),
        ("map", "inspect") => InspectMap(cli),
        ("map", "decompile") => await Decompile(cli),
        ("studio-test", null) => WriteStudioTest(cli),
        ("upload", null) => await Upload(cli),
        ("visuals", { } map) => Visuals(cli, map),
        ("convert", { } map) => await Convert(cli, map),
        var (a, b) => throw new UsageException($"Unknown command: {a} {b}"),
    };
}
catch (UsageException e)
{
    Console.Error.WriteLine($"{e.Message}\nRun 'studshift --help' for usage.");
    return 2;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Cancelled.");
    return 130;
}
catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException
    or NotSupportedException or BspSourceException or OpenCloudException or HttpRequestException)
{
    Console.Error.WriteLine($"Error: {e.Message}");
    return 1;
}
}

int Games(Arguments cli)
{
    cli.End();
    var found = GameLocator.FindCounterStrikeSource();
    found.ToList().ForEach(Console.WriteLine);
    if (found.Count == 0) Console.Error.WriteLine("Counter-Strike: Source was not found. Use --game <dir>.");
    return found.Count > 0 ? 0 : 1;
}

int WriteStudioTest(Arguments cli)
{
    var path = cli.Required("output");
    var overwrite = cli.Flag("overwrite");
    cli.End();
    var output = OutputDirectory.Open(path, overwrite);
    var (model, meshes) = StudioTest.Build();
    var xml = new MemoryStream();
    RobloxModelWriter.Write(xml, model);
    Console.WriteLine(output.Write("StudshiftStudioTest.rbxmx", xml.ToArray()));
    foreach (var (name, data) in meshes) Console.WriteLine(output.Write(name, data));
    Console.WriteLine("Follow docs/STUDIO_TESTS.md.");
    return 0;
}

int Visuals(Arguments cli, string input)
{
    var path = cli.Required("output");
    var transform = new CoordinateTransform(CoordinateTransform.ParseScale(cli.Option("scale") ?? "1/16"));
    var game = GameLocator.Resolve(cli.Option("game"));
    var extra = cli.Option("assets") is { } dir ? new[] { dir } : [];
    var replace = cli.Option("replace")?.Split('|', StringSplitOptions.RemoveEmptyEntries) ?? [];
    var overwrite = cli.Flag("overwrite");
    var baked = cli.Flag("baked-light");
    var shadows = double.TryParse(cli.Option("shadows") ?? "1", CultureInfo.InvariantCulture, out var s) && s is >= 0.2 and <= 3
        ? s : throw new UsageException("--shadows is a number from 0.2 to 3.");
    var detail = int.TryParse(cli.Option("light-detail") ?? $"{BakedLight.UsualDetail}", out var d) && d is >= 1 and <= BakedLight.MostDetail
        ? d : throw new UsageException($"--light-detail is a whole number from 1 to {BakedLight.MostDetail}.");
    var geometryOnly = cli.Flag("geometry-only");
    var sharedBlend = cli.Flag("shared-blend");
    if (!int.TryParse(cli.Option("blend-steps") ?? $"{TextureBlend.UsualSteps}", out var blendSteps) || !TextureBlend.Allowed(blendSteps))
        throw new UsageException("--blend-steps is 4, 8 or 16.");
    cli.End();
    if (replace.FirstOrDefault(d => !Directory.Exists(d)) is { } absent) throw new DirectoryNotFoundException($"Replacement folder not found: {absent}");

    var bsp = Bsp.Parse(File.ReadAllBytes(input));
    var faces = bsp.Faces(out var displacements);
    var output = OutputDirectory.Open(path, overwrite, [input, .. replace, .. extra]);
    var pakfile = bsp.Pakfile;
    using var assets = AssetFileSystem.ForCounterStrikeSource(game, extra, pakfile, bsp.IsGlobalOffensive);
    if (bsp.IsGlobalOffensive && extra.Length == 0 && GameLocator.FindGlobalOffensive() is null)
        Console.WriteLine("This is a CS:GO map and that game was not found, so its own pictures and models will be missing.");
    var name = Path.GetFileNameWithoutExtension(input);
    var unread = new List<string>();
    var props = bsp.Props();
    var ambient = baked ? bsp.ModelLight() : null;
    List<BspFace> distant = [];
    List<PropModel> distantModels = [];
    var rooms = bsp.SkyRooms();
    var entities = bsp.Entities();
    List<BspFace> ropes = [.. RibbonExport.Ropes(entities, assets), .. RibbonExport.Spotlights(entities)];
    if (bsp.Scenery() is { } scenery)
    {
        bool IsFar(BspFace f) => bsp.IsScenery(scenery, f.Vertices.Aggregate((a, b) => a + b) / f.Vertices.Count + f.Normal);
        distant = faces.Where(IsFar).ToList();
        faces = [.. faces.Except(distant, ReferenceEqualityComparer.Instance).Cast<BspFace>()];
        var far = props.Where(p => bsp.IsScenery(scenery, p.Origin)).ToHashSet<BspProp>(ReferenceEqualityComparer.Instance);
        props = [.. props.Where(p => !far.Contains(p))];
        distantModels = PropVisuals.Load([.. far], assets, unread, baked, ambient);
        distant = [.. distant.Concat(ropes.Where(IsFar)).Concat(distantModels.SelectMany(m => m.Placed()))
            .Select(f => f with { Vertices = [.. f.Vertices.Select(scenery.Enlarge)] })];
        // With sky rooms the game lowers the scenery under the room the camera is in. Without them it is cut around the map.
        if (rooms is null) distant = [.. distant.SelectMany(f => bsp.OutsideMap(scenery, f))];
        ropes = [.. ropes.Where(f => !IsFar(f))];
    }
    var models = PropVisuals.Load(props, assets, unread, baked, ambient);
    var overlays = bsp.Overlays();
    var unplaced = new List<string>();
    var decals = DecalExport.Faces(entities, faces, assets, unplaced);
    var sky = entities.FirstOrDefault(e => e.ClassName == "worldspawn")?.Get("skyname");
    var report = VisualExport.Export(name, [.. faces, .. overlays, .. decals, .. ropes], displacements, assets, pakfile, transform, output,
        replace, cancel.Token, models, sky, baked, shadows, rooms, distant, detail, geometryOnly, blendSteps, sharedBlend);

    Console.WriteLine($"{report.Surfaces} surfaces, {report.Triangles} triangles in {report.Meshes.Count} meshes");
    Console.WriteLine($"{report.Textures.Count} textures ({report.Textures.Count(t => t.Replaced)} replaced); review textures.html before uploading anything");
    report.Missing.ForEach(m => Console.WriteLine($"Missing: {m}"));
    unread.ForEach(m => Console.WriteLine($"Missing: {m}"));
    Console.WriteLine($"{models.Sum(m => m.Places.Count)} of {props.Count} props, from {models.Count} models");
    if (displacements > 0) Console.WriteLine($"{displacements} displacement surfaces included.");
    Console.WriteLine($"{overlays.Count} overlays, {decals.Count} decals, {report.Sky?.Count ?? 0} of 6 sky pictures");
    if (distant.Count > 0) Console.WriteLine($"3D skybox: {distant.Count} surfaces, {distantModels.Sum(m => m.Places.Count)} props");
    if (ropes.Count > 0) Console.WriteLine($"Ropes and light beams: {ropes.Count} surfaces");
    if (rooms is not null) Console.WriteLine($"{rooms.Count} separate sky rooms");
    unplaced.ForEach(m => Console.WriteLine($"Not applied: {m}"));
    Console.WriteLine("Nothing was uploaded.");
    Console.WriteLine(output.Root);
    return report.Meshes.Count > 0 ? 0 : 1;
}

async Task<int> Upload(Arguments cli)
{
    var visuals = Path.GetFullPath(cli.Required("visuals"));
    var path = cli.Required("output");
    var ask = cli.Flag("ask");
    var all = cli.Flag("all");
    var openUse = cli.Flag("open-use");
    var meshIds = cli.Option("mesh-ids")?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(t => long.TryParse(t, out var id) ? id : throw new UsageException($"Not an asset ID: {t}")).ToArray() ?? [];
    var skip = cli.Option("skip")?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    if (cli.Option("skip-file") is { } skipFile)
        skip = [.. skip ?? [], .. File.ReadAllLines(skipFile).Where(l => l.Length > 0)];
    var shared = cli.Option("cache");
    var renames = cli.Option("names") is { } nameFile ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(nameFile))! : [];
    var yes = cli.Flag("yes");
    var scriptOnly = cli.Flag("script-only");
    var allow = cli.Option("allow")?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
    var noCheck = cli.Flag("no-picture-check");
    var scenery = !cli.Flag("no-scenery");
    var glass = cli.Option("glass")?.ToLowerInvariant() ?? "roblox";
    cli.End();
    if (ask && all) throw new UsageException("Choose --ask or --all.");
    if (glass is not ("roblox" or "texture")) throw new UsageException($"Unknown glass option: {glass}");

    var report = JsonSerializer.Deserialize<VisualReport>(File.ReadAllText(Path.Combine(visuals, "visuals.json")))!;
    var mapName = Path.GetFileNameWithoutExtension(Directory.GetFiles(visuals, "*.gltf").Single());
    var plan = MapUpload.Plan(visuals, report, mapName, glass == "texture", skip, scenery);
    var cacheFile = shared != null ? Path.GetFullPath(shared) : Path.Combine(Path.GetFullPath(path), "uploads.json");
    var ids = File.Exists(cacheFile) ? JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(cacheFile))! : [];
    var pending = plan.Items.Where(i => !ids.ContainsKey(i.Key)).ToList();

    foreach (var item in pending) Console.WriteLine($"{item.AssetType,-6} {item.Data.Length / 1024,5} KB  {item.Label}");
    Console.WriteLine($"{pending.Count(i => i.AssetType == "Image")} images and {pending.Count(i => i.AssetType == "Model")} models to upload, "
        + $"{plan.Items.Count() - pending.Count} already uploaded.");
    report.NotApplied?.ForEach(n => Console.WriteLine($"Not applied: {n}"));
    if (openUse) return await OpenUse(plan, ids, meshIds, yes);
    if (scriptOnly)
    {
        OutputDirectory.Open(path, overwrite: true, visuals).Write("finish.lua", System.Text.Encoding.UTF8.GetBytes(MapUpload.Script(mapName, plan, ids)));
        Console.WriteLine(pending.Count == 0 ? "Studio script updated, nothing new to upload."
            : $"Studio script updated, but {pending.Count} assets are new: press Upload before running it.");
        return 0;
    }
    if (!ask && !all)
    {
        Console.WriteLine("Nothing was uploaded. Use --ask to choose each asset, or --all.");
        return 0;
    }

    var output = OutputDirectory.Open(path, overwrite: true, visuals);
    var cache = shared is null ? output : OutputDirectory.Open(Path.GetDirectoryName(cacheFile)!, overwrite: true);
    var images = pending.Where(i => i.AssetType == "Image").DistinctBy(i => i.Key).ToDictionary(i => i.Key, i => i.Data);
    if (images.Count > 0 && !noCheck)
    {
        Console.WriteLine($"Checking {images.Count} pictures for links and QR codes...");
        var flagged = Studshift.Core.Imaging.PictureCheck.Check(images);
        pending.RemoveAll(i =>
        {
            if (!flagged.TryGetValue(i.Key, out var why) || allow.Any(a => i.Label.Contains(a, StringComparison.OrdinalIgnoreCase))) return false;
            Console.WriteLine($"HELD BACK {i.Label}: {why}. Clean it, or if you have looked and it is fine, use --allow.");
            return true;
        });
        // A blend shows both of its pictures, so it is held back with either of them.
        var held = flagged.Keys.Select(key => plan.Items.First(i => i.Key == key).Label)
            .Where(label => !allow.Any(a => label.Contains(a, StringComparison.OrdinalIgnoreCase))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        pending.RemoveAll(i => report.Textures.Any(t => t.File == i.Label && t.MadeFrom?.Any(held.Contains) == true));
    }
    var failures = new List<string>();
    if (pending.Count > 0)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        var cloud = new OpenCloud(http, OpenCloud.ReadKey());
        var user = await cloud.UserIdAsync(cancel.Token);
        var names = pending.Where(i => renames.ContainsKey(i.Label)).DistinctBy(i => i.Key).ToDictionary(i => i.Key, i => renames[i.Label]);
        bool? Confirm(UploadItem item)
        {
            if (all) return true;
            var (answer, name) = MapUpload.Ask(item, Console.ReadLine, Console.Write);
            names[item.Key] = name;
            all = answer == UploadAnswer.All;
            return answer == UploadAnswer.Quit ? null : answer != UploadAnswer.No;
        }
        failures = await MapUpload.RunAsync(pending, ids, Confirm,
            item => cloud.UploadAsync(item.AssetType, names.GetValueOrDefault(item.Key) ?? Path.GetFileNameWithoutExtension(item.FileName), item.FileName,
                item.ContentType, item.Data, user, cancel.Token),
            item =>
            {
                cache.Write(Path.GetFileName(cacheFile), JsonSerializer.SerializeToUtf8Bytes(ids, new JsonSerializerOptions { WriteIndented = true }));
                Console.WriteLine($"Uploaded {item.Label}: {ids[item.Key]}");
            });
    }

    failures.ForEach(f => Console.Error.WriteLine($"Failed: {f}"));
    Console.WriteLine(output.Write("finish.lua", System.Text.Encoding.UTF8.GetBytes(MapUpload.Script(mapName, plan, ids))));
    var left = plan.Items.Count(i => !ids.ContainsKey(i.Key));
    if (left > 0) Console.WriteLine($"{left} assets were not uploaded; run the command again to add them.");
    return failures.Count == 0 ? 0 : 1;
}

// Only what this map already uploaded. Models stay private; the meshes inside them are what a game loads.
async Task<int> OpenUse(UploadPlan plan, Dictionary<string, long> ids, long[] meshIds, bool yes)
{
    long[] Uploaded(IEnumerable<UploadItem> items) => [.. items.Where(i => ids.ContainsKey(i.Key)).Select(i => ids[i.Key]).Distinct()];
    var (images, models) = (Uploaded(plan.Images), Uploaded(plan.Models.Select(m => m.Item)));
    if (images.Length + models.Length == 0) throw new UsageException("Nothing from these visuals has been uploaded yet.");

    Console.Write($"Make {images.Length} images and the meshes of {models.Length} models usable by everyone? "
        + "This cannot be undone. Type yes: ");
    if (!yes && Console.ReadLine()?.Trim() != "yes")
    {
        Console.WriteLine("Nothing changed.");
        return 0;
    }
    using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
    var cloud = new OpenCloud(http, OpenCloud.ReadKey());
    var assets = new List<long>([.. images, .. meshIds]);
    var unread = meshIds.Length == 0 && models.Length > 0;
    if (unread)
        try
        {
            foreach (var model in models) assets.AddRange(await cloud.DependenciesAsync(model, cancel.Token));
            unread = false;
        }
        catch (OpenCloudException e)
        {
            Console.Error.WriteLine($"Could not list the meshes inside the models, so they stay private: {e.Message}\n"
                + "Pass their IDs with --mesh-ids.");
        }
    var refused = await cloud.OpenUseAsync(assets, cancel.Token);
    refused.ForEach(r => Console.Error.WriteLine($"Refused: {r}"));
    Console.WriteLine($"{assets.Distinct().Count() - refused.Count} assets are now Open Use.");
    return refused.Count == 0 && !unread ? 0 : 1;
}

int ExportPng(Arguments cli)
{
    var input = cli.Required("input");
    var output = cli.Required("output");
    var level = cli.Option("compression")?.ToLowerInvariant() switch
    {
        null or "optimal" => CompressionLevel.Optimal,
        "fastest" => CompressionLevel.Fastest,
        "smallest" => CompressionLevel.SmallestSize,
        var other => throw new UsageException($"Unknown compression: {other}"),
    };
    var options = new TextureExportOptions(cli.Flag("recursive"), cli.Flag("overwrite"), level);
    cli.End();

    var gate = new object();
    var progress = new SyncProgress<(int Done, int Total)>(p =>
    {
        if (p.Done % 100 == 0 || p.Done == p.Total)
            lock (gate) Console.Error.WriteLine($"{p.Done}/{p.Total}");
    });
    var records = TextureExporter.ExportDirectory(input, output, options, progress, cancel.Token);
    var failed = records.Where(r => r.Error != null).ToList();
    foreach (var record in failed) Console.Error.WriteLine($"{record.Source}: {record.Error}");
    Console.WriteLine($"{records.Count} textures, {records.Sum(r => r.Outputs.Count)} PNG files written, {records.Sum(r => r.Skipped)} existing skipped, {failed.Count} with errors. " +
        $"Output: {Path.GetFullPath(output)}");
    return failed.Count == 0 ? 0 : 1;
}

int TextureInfo(Arguments cli)
{
    var file = cli.Next();
    cli.End();
    var vtf = Vtf.Parse(File.ReadAllBytes(file));
    Console.WriteLine($"VTF {vtf.Major}.{vtf.Minor} {vtf.Width}x{vtf.Height}x{vtf.Depth} {vtf.Format}");
    Console.WriteLine($"frames={vtf.Frames} faces={vtf.Faces} mips={vtf.MipCount} bumpScale={vtf.BumpScale}");
    Console.WriteLine($"flags={vtf.Flags}");
    Console.WriteLine($"reflectivity={string.Join(' ', vtf.Reflectivity)}");
    return 0;
}

int InspectMaterial(Arguments cli)
{
    var name = AssetFileSystem.Normalize(cli.Next());
    var game = GameLocator.Resolve(cli.Option("game"));
    var extra = cli.Option("assets") is { } dir ? new[] { dir } : [];
    var pakfile = cli.Option("bsp") is { } bsp ? Bsp.Parse(File.ReadAllBytes(bsp)).Pakfile : null;
    cli.End();

    using var assets = AssetFileSystem.ForCounterStrikeSource(game, extra, pakfile);
    if (!name.StartsWith("materials/", StringComparison.OrdinalIgnoreCase)) name = "materials/" + name;
    if (!name.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase)) name += ".vmt";
    var asset = assets.TryRead(name) ?? throw new FileNotFoundException($"Material not found: {name}");

    var vmt = Vmt.Parse(Text(asset), path => assets.TryRead(path) is { } a ? Text(a) : null);
    Console.WriteLine($"{asset.Path}\n  source: {asset.Source}\n  shader: {vmt.Shader}");
    foreach (var include in vmt.Includes) Console.WriteLine($"  include: {include}");
    foreach (var (key, value) in vmt.Parameters) Console.WriteLine($"  {key} = {value}");
    var missing = 0;
    foreach (var (parameter, path) in vmt.Textures())
    {
        if (assets.TryRead(path) is { } texture)
        {
            var vtf = Vtf.Parse(texture.Data);
            Console.WriteLine($"  {parameter} -> {path} [{vtf.Width}x{vtf.Height} {vtf.Format}] from {texture.Source}");
        }
        else
        {
            missing++;
            Console.WriteLine($"  {parameter} -> {path} MISSING");
        }
    }
    return missing == 0 ? 0 : 1;
}

int InspectMap(Arguments cli)
{
    var path = cli.Next();
    cli.End();
    var map = LoadMap(path);
    Console.WriteLine($"{map.Name}: {map.Brushes.Count} brushes, {map.Entities.Count} entities");
    foreach (var group in map.Entities.GroupBy(e => e.ClassName).OrderByDescending(g => g.Count()))
        Console.WriteLine($"  {group.Count(),5}  {group.Key}");
    map.Warnings.ForEach(w => Console.WriteLine($"Warning: {w}"));
    return 0;
}

async Task<int> Decompile(Arguments cli)
{
    var bsp = cli.Next();
    var output = cli.Required("output");
    cli.End();
    var name = Path.GetFileNameWithoutExtension(bsp);
    var vmf = await DecompileInto(OutputDirectory.Open(output, inputs: bsp), name, bsp, name, Console.Error.WriteLine);
    Console.WriteLine(vmf);
    return 0;
}

async Task<int> Convert(Arguments cli, string input)
{
    var output = Path.GetFullPath(cli.Required("output"));
    var scales = (cli.Option("scale") ?? "1/16").Split(',', StringSplitOptions.TrimEntries)
        .Select(text => (Label: text.Replace('/', '-'), Value: CoordinateTransform.ParseScale(text))).ToList();
    if (scales.DistinctBy(x => x.Label, StringComparer.OrdinalIgnoreCase).Count() != scales.Count)
        throw new UsageException("The same scale is listed twice.");
    var game = GameLocator.Resolve(cli.Option("game"));
    var extra = cli.Option("assets") is { } dir ? new[] { dir } : [];
    var overwrite = cli.Flag("overwrite");
    var useNames = cli.Flag("strafesnet-names");
    var spawnFile = cli.Option("spawns");
    var showHidden = cli.Flag("show-hidden");
    if (!double.TryParse(cli.Option("terrain-tolerance") ?? "0.25", System.Globalization.CultureInfo.InvariantCulture, out var terrainTolerance) || terrainTolerance is not (>= 0 and <= 2))
        throw new UsageException("--terrain-tolerance is a number of studs from 0 to 2.");
    var lighting = !cli.Flag("no-lighting");
    var extension = cli.Flag("xml") ? ".rbxmx" : ".rbxm";
    var edits = cli.Option("edits") is { } editFile
        ? JsonSerializer.Deserialize<Edits>(File.ReadAllText(editFile), new JsonSerializerOptions(JsonSerializerDefaults.Web))! : new Edits();
    if (cli.Flag("terrain-water")) edits = edits with { TerrainWater = true };
    var baked = cli.Flag("baked-light");
    // What the user typed on the page wins over what was looked up.
    var (displayOption, creatorOption) = (cli.Option("display-name"), cli.Option("creator"));
    var displayName = string.IsNullOrWhiteSpace(edits.DisplayName) ? displayOption : edits.DisplayName.Trim();
    var creator = string.IsNullOrWhiteSpace(edits.Creator) ? creatorOption : edits.Creator.Trim();
    cli.End();
    if (spawnFile != null && !useNames) throw new UsageException("--spawns needs --strafesnet-names.");
    var overrides = spawnFile is null ? null : JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(spawnFile));

    var name = Path.GetFileNameWithoutExtension(input);
    var target = OutputDirectory.Open(output, overwrite, [input, .. extra]);
    string Suffix(string label) => scales.Count == 1 ? "" : $".scale-{label}";
    foreach (var (label, _) in scales)
        if (!target.CanWrite(name + Suffix(label) + extension))
            throw new IOException($"{target.Resolve(name + Suffix(label) + extension)} already exists. Use --overwrite.");

    byte[]? pakfile = null;
    var globalOffensive = false;
    string extracted;
    var sources = new Dictionary<string, int>();
    MapModel map;
    if (Path.GetExtension(input).Equals(".bsp", StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine("Decompiling with BSPSource...");
        var vmf = await DecompileInto(target, "intermediate", input, name);
        extracted = Path.ChangeExtension(vmf, null);
        var bytes = File.ReadAllBytes(input);
        var bsp = Bsp.Parse(bytes);
        pakfile = bsp.Pakfile;
        globalOffensive = bsp.IsGlobalOffensive;
        // Compiled brushes are what the game collides with; the VMF supplies what the BSP lists elsewhere.
        map = bsp.ToMapModel(name);
        sources["BspBrushes"] = map.Brushes.Count;
        sources["VmfEntities"] = MapModel.AddRecoveredEntities(map, LoadMap(vmf));
    }
    else
    {
        map = LoadMap(input);
        extracted = Path.ChangeExtension(Path.GetFullPath(input), null);
        sources["VmfBrushes"] = map.Brushes.Count;
    }
    var hasExtracted = Directory.Exists(extracted);
    sources["ExtractedFiles"] = hasExtracted ? Directory.GetFiles(extracted, "*", SearchOption.AllDirectories).Length : 0;

    using var assets = AssetFileSystem.ForCounterStrikeSource(game, hasExtracted ? [extracted, .. extra] : extra, pakfile, globalOffensive);
    var water = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    bool IsWater(string material)
    {
        if (water.TryGetValue(material, out var known)) return known;
        var result = false;
        if (assets.TryRead($"materials/{material}.vmt") is { } asset)
            try { result = Vmt.Parse(Text(asset), p => assets.TryRead(p) is { } a ? Text(a) : null).IsSet("%compilewater"); }
            catch (Exception e) when (e is InvalidDataException or FileNotFoundException) { }
        return water[material] = result;
    }

    double[]? WaterFog(string material)
    {
        if (assets.TryRead($"materials/{material}.vmt") is not { } asset) return null;
        try { return VisualExport.FogColor(Vmt.Parse(Text(asset), p => assets.TryRead(p) is { } a ? Text(a) : null)); }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException) { return null; }
    }

    sources["SolidProps"] = PropCollision.Add(map, assets);
    map.Warnings.RemoveAll(w => w.StartsWith("Static props") || w == "Props are not exported yet.");

    var effectFiles = new ParticleFiles(assets);
    var naming = useNames ? StrafesNetNaming.Plan(map, overrides) : null;
    var json = new JsonSerializerOptions { WriteIndented = true };
    var exported = true;
    foreach (var (label, scale) in scales)
    {
        var (root, report) = CollisionExporter.Export(map, new CoordinateTransform(scale), IsWater, cancel.Token, naming: naming, showHidden: showHidden, terrainWater: edits.TerrainWater, terrainTolerance: terrainTolerance, waterFog: WaterFog);
        RobloxLighting? sunAndSky = null;
        report = report with { Sources = sources };
        if (lighting)
        {
            sunAndSky = LightingExport.Read(map, new CoordinateTransform(scale)) with { Punch = edits.Punch };
            root.Children.Add(LightingExport.Script(LightingExport.Edited(sunAndSky, edits.Lighting, baked)));
            var (lights, lamps) = LightExport.Export(map, new CoordinateTransform(scale));
            if (lights != null) root.Children.Add(lights);
            var (emitters, effects) = ParticleExport.Export(map, new CoordinateTransform(scale), effectFiles.Find);
            if (emitters != null) root.Children.Add(emitters);
            if (BeamExport.Export(map, new CoordinateTransform(scale)) is { } beams)
            {
                root.Children.Add(beams);
                Console.WriteLine($"Beams: {beams.Children.Count}");
            }
            Console.WriteLine($"Particles: {effects} map effects -> {emitters?.Children.Count ?? 0} emitters");
            Console.WriteLine($"Lights: {lamps} map lights -> {lights?.Children.Count ?? 0} Roblox lights");
        }
        var special = MapEdits.Apply(root, scale, edits);
        // StrafesNET reads the map's title and maker from these.
        if (useNames)
        {
            root.Children.Add(new RobloxInstance("StringValue", "DisplayName") { Value = displayName ?? MapCredits.DisplayName(name) });
            if (creator != null) root.Children.Add(new RobloxInstance("StringValue", "Creator") { Value = creator });
        }
        if (sunAndSky != null) target.Write($"lighting{Suffix(label)}.json", JsonSerializer.SerializeToUtf8Bytes(sunAndSky, MapEdits.Json));
        target.Write($"parts{Suffix(label)}.json", JsonSerializer.SerializeToUtf8Bytes(special, MapEdits.Json));
        var modelName = name + Suffix(label) + extension;
        if (report.Exported > 0)
        {
            var bytes = new MemoryStream();
            if (extension == ".rbxm")
            {
                using var place = new MemoryStream();
                RobloxBinaryWriter.WritePlace(place, root, sunAndSky is null ? null : LightingExport.Edited(sunAndSky, edits.Lighting, baked));
                target.Write(target.FreeName($"{root.Name}{Suffix(label)}.rbxl"), place.ToArray());
                RobloxBinaryWriter.Write(bytes, root);
            }
            else RobloxModelWriter.Write(bytes, root);
            target.Write(modelName, bytes.ToArray());
        }
        target.Write(target.FreeName($"conversion-report{Suffix(label)}.json"), JsonSerializer.SerializeToUtf8Bytes(report, json));

        Console.WriteLine($"{report.Exported}/{report.Brushes} brushes -> {report.Parts} parts, scale {scale:0.######} studs/unit");
        Console.WriteLine($"Shapes: {string.Join(", ", report.Shapes.Select(p => $"{p.Key} {p.Value}"))}");
        Console.WriteLine($"Max protrusion: {report.MaxProtrusionStuds:0.####} studs");
        report.Warnings.ForEach(w => Console.WriteLine($"Warning: {w}"));
        if (report.Exported > 0) Console.WriteLine(target.Resolve(modelName));
        exported &= report.Exported > 0;
    }

    if (naming != null)
    {
        // Users edit this file, so it is never overwritten, even with --overwrite.
        var file = "spawns.json";
        for (var n = 2; File.Exists(target.Resolve(file)); n++) file = $"spawns-{n}.json";
        Console.WriteLine(target.Write(file, JsonSerializer.SerializeToUtf8Bytes(naming.Mapping, json)));
    }
    if (!exported) Console.Error.WriteLine("Error: nothing was exported; no model was written.");
    return exported ? 0 : 1;
}

async Task<string> DecompileInto(OutputDirectory target, string folder, string bsp, string name, Action<string>? log = null)
{
    var vmf = Path.Combine(target.NewSubdirectory(folder), name + ".vmf");
    await BspSource.Locate().DecompileAsync(bsp, vmf, log, cancel.Token);
    foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(vmf)!, "*", SearchOption.AllDirectories))
        target.Claim(file);
    return vmf;
}

static MapModel LoadMap(string path)
{
    var name = Path.GetFileNameWithoutExtension(path);
    return Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".bsp" => Bsp.Parse(File.ReadAllBytes(path)).ToMapModel(name),
        ".vmf" => Vmf.Parse(File.ReadAllText(path), name),
        _ => throw new UsageException($"Expected a .bsp or .vmf file: {path}"),
    };
}

static string Text(Asset asset) => System.Text.Encoding.UTF8.GetString(asset.Data);

sealed class UsageException(string message) : Exception(message);

sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}

sealed class Arguments
{
    private static readonly HashSet<string> Flags = ["help", "recursive", "overwrite", "strafesnet-names", "show-hidden", "no-lighting", "xml", "ask", "all", "open-use", "yes", "no-picture-check", "baked-light", "geometry-only", "script-only", "no-scenery", "terrain-water", "shared-blend"];
    private readonly Queue<string> _positional = new();
    private readonly Dictionary<string, string?> _options = new(StringComparer.OrdinalIgnoreCase);

    public Arguments(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--"))
            {
                _positional.Enqueue(args[i]);
                continue;
            }
            var key = args[i][2..];
            if (Flags.Contains(key)) _options[key] = null;
            else if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) _options[key] = args[++i];
            else throw new UsageException($"Option --{key} needs a value.");
        }
    }

    public string? Next(bool optional) => _positional.TryDequeue(out var value) ? value
        : optional ? null : throw new UsageException("Missing argument.");

    public string Next() => Next(false)!;
    public bool Flag(string name) => _options.Remove(name);
    public string? Option(string name) => _options.Remove(name, out var value) ? value : null;
    public string Required(string name) => Option(name) ?? throw new UsageException($"Missing --{name}.");

    public void End()
    {
        if (_options.Count > 0) throw new UsageException($"Unknown option: --{_options.Keys.First()}");
        if (_positional.Count > 0) throw new UsageException($"Unexpected argument: {_positional.Peek()}");
    }
}
