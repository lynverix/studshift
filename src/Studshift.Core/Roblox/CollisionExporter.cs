using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

public sealed record CollisionReport(
    string Map, double Scale, int Brushes, int Exported, int Parts,
    Dictionary<string, int> Categories, Dictionary<string, int> Shapes, Dictionary<string, int> Skipped,
    int InvalidBrushes, int OversizedParts, double MaxProtrusionStuds, List<string> Warnings)
{
    /// <summary>What each input contributed.</summary>
    public Dictionary<string, int> Sources { get; init; } = [];
}

public static class CollisionExporter
{
    private const double MaxPartSize = 2048;

    private sealed record Style(bool Collide, double Transparency, byte R, byte G, byte B);

    private static readonly Dictionary<string, Style> Styles = new()
    {
        ["Collision"] = new(true, 0, 163, 162, 165),
        ["Nodraw"] = new(true, 0, 196, 168, 128),
        ["Clips"] = new(true, 0.6, 255, 89, 89),
        ["NpcClips"] = new(false, 0.8, 255, 150, 89),
        ["Ladders"] = new(true, 0.5, 120, 90, 60),
        ["Triggers"] = new(false, 0.7, 245, 205, 48),
        ["Water"] = new(false, 0.5, 13, 105, 172),
        ["NonSolid"] = new(false, 0.5, 90, 200, 120),
        ["SkyShell"] = new(true, 1, 128, 187, 219),
        ["Props"] = new(true, 0, 110, 150, 190),
        ["Spawns"] = new(false, 0.5, 80, 220, 80),
    };

    /// <param name="isWater">Identifies water materials for inputs that carry no contents flags.</param>
    public static (RobloxInstance Root, CollisionReport Report) Export(
        MapModel map, CoordinateTransform transform, Func<string, bool>? isWater = null, CancellationToken cancel = default,
        Func<IReadOnlyList<Polygon>, (Decomposition, List<RobloxPart>)>? strategy = null,
        StrafesNetNaming? naming = null, bool showHidden = false, bool terrainWater = false,
        double terrainTolerance = TerrainSimplify.UsualTolerance,
        Func<string, double[]?>? waterFog = null)
    {
        strategy ??= PartDecomposer.Decompose;
        var root = new RobloxInstance("Model", map.Name);
        root.Attributes.Add(new("Studshift_Scale", transform.Scale.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        // An invisible marker at the map's origin, so finish.lua can follow the model wherever it is moved.
        root.Children.Add(new RobloxInstance("Part", "StudshiftOrigin")
        {
            Part = new RobloxPart(PartKind.Block, new Vec3(1, 1, 1), default, new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1)),
            CanCollide = false, Transparency = 1,
        });
        var folders = new Dictionary<string, RobloxInstance>();
        var categories = new Dictionary<string, int>();
        var shapes = new Dictionary<string, int>();
        var skipped = new Dictionary<string, int>();
        int exported = 0, partCount = 0, invalid = 0, oversized = 0;
        double protrusion = 0;
        var warnings = map.Warnings.ToList();

        var doors = StrafesNetNaming.OpenedDoors(map);
        var zones = naming is null ? [] : JoinZones(map, naming, transform, warnings);
        var joined = new HashSet<MapEntity>(ReferenceEqualityComparer.Instance);
        var solids = new List<List<Polygon>>();
        // Brushes that are always there for players, to find what is buried in them.
        var cover = new HiddenFaces();
        var covering = new HashSet<MapBrush>(ReferenceEqualityComparer.Instance);
        foreach (var brush in map.Brushes.Where(b => AlwaysSolid(b, isWater)))
            if (BrushBuilder.Build([.. brush.Sides.Select(s => s.Plane)])?.Select(transform.Apply).ToList() is { } built)
            {
                cover.Add(brush, built);
                covering.Add(brush);
            }
        var waterAreas = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var brush in map.Brushes)
        {
            cancel.ThrowIfCancellationRequested();
            var (category, skipReason) = Classify(brush, isWater);
            if (category == "Collision" && brush.Entity?.ClassName == "func_door" && doors.Contains(brush.Entity.Get("targetname") ?? ""))
                category = "NonSolid";
            if (category is null)
            {
                Count(skipped, skipReason!);
                continue;
            }
            // Displacement brushes collide as their displaced surface, not as the source solid.
            if (brush.Sides.Any(s => s.Displacement))
            {
                Count(skipped, "displacement");
                continue;
            }
            var faces = BrushBuilder.Build([.. brush.Sides.Select(s => s.Plane)])?.Select(transform.Apply).ToList();
            if (faces is null)
            {
                invalid++;
                continue;
            }

            var (kind, parts) = strategy(faces);
            var whole = brush.Entity is { } owner ? zones.GetValueOrDefault(owner) : null;
            if (whole != null && !joined.Add(brush.Entity!))
            {
                Count(skipped, "joined into one zone");
                continue;
            }
            if (whole != null) parts = [whole];
            // Each piece of a split booster would boost again, and a start should be one part: box those brushes.
            if (parts.Count > 1 && category == "Triggers" && naming != null && naming.TriggerName(brush.Entity) is null
                && naming.Zone(brush.Entity)?.EndsWith("Finish", StringComparison.Ordinal) != true
                && (naming.Zone(brush.Entity) ?? (object?)StrafesNetNaming.Boost(brush.Entity) ?? StrafesNetNaming.Launch(brush.Entity)) != null)
            {
                parts = [PartDecomposer.Enclose(faces)];
            }
            if (parts.Count == 0)
            {
                invalid++;
                continue;
            }
            // Water that only shows is often an entity rather than a volume, so its material decides too.
            var filled = terrainWater && (category == "Water" || category == "NonSolid" && isWater != null && brush.Sides.Any(s => isWater(s.Material)));
            if (filled)
            {
                (category, parts) = ("Water", TerrainWater.Fillable(parts, () => PartDecomposer.Enclose(faces)));
                // Roblox has one water colour, so the material on top of the most water gives it.
                var top = brush.Sides.Where(s => isWater?.Invoke(s.Material) != false).MaxBy(s => s.Plane.Normal.Z)?.Material;
                if (top != null)
                {
                    var corners = faces.SelectMany(f => f.Vertices).ToList();
                    waterAreas[top] = waterAreas.GetValueOrDefault(top)
                        + (corners.Max(c => c.X) - corners.Min(c => c.X)) * (corners.Max(c => c.Z) - corners.Min(c => c.Z));
                }
            }
            var reach = whole != null ? 0 : PartDecomposer.Protrusion(faces, parts);
            protrusion = Math.Max(protrusion, reach);
            // Only the boxing above reaches this far: say so, because the trigger now fires outside its old shape.
            if (category == "Triggers" && reach > 1)
                warnings.Add($"Brush {brush.Id} ({naming?.Zone(brush.Entity) ?? "booster"}) is one box reaching {reach:0.#} studs beyond its original shape. Check it in game.");
            oversized += parts.Count(p => Math.Max(p.Size.X, Math.Max(p.Size.Y, p.Size.Z)) > MaxPartSize);

            var style = Styles[category];
            if (style.Collide) solids.Add(faces);
            if (covering.Contains(brush))
            {
                var hidden = faces.Where(f => cover.Hides(f, brush)).ToHashSet<Polygon>(ReferenceEqualityComparer.Instance);
                if (hidden.Count == faces.Count)
                {
                    Count(skipped, "inside other brushes");
                    continue;
                }
                // Only a shell is made face by face. A filled brush needs all of its parts.
                if (kind == Decomposition.Shell && hidden.Count > 0) parts = PartDecomposer.Shell(faces, hidden);
            }
            var transparency = !showHidden && IsUndrawn(category, brush) ? 1 : style.Transparency;
            var boost = naming != null ? StrafesNetNaming.Boost(brush.Entity) : null;
            // StrafesNET boosts whoever enters a part that cannot be stood on, so a falling player would lose
            // the boost to their fall speed. A jump pad is solid instead, and its speed includes the jump,
            // because StrafesNET takes the larger of the two rather than adding them.
            var heights = faces.SelectMany(f => f.Vertices).Select(v => v.Y).ToList();
            var pad = boost != null
                && StrafesNetNaming.IsJumpPad(brush.Entity, (heights.Max() - heights.Min()) / transform.Scale + 1e-6);
            if (pad) boost += new Vec3(0, 0, StrafesNetNaming.JumpSpeed);
            var launch = naming != null ? StrafesNetNaming.Launch(brush.Entity) : null;
            RobloxInstance Make(RobloxPart p, string name) => new(ClassName(p), name)
            {
                Part = p, Shape = p.Kind == PartKind.Cylinder ? 2 : null, CanCollide = pad || style.Collide, Transparency = transparency, Color = (style.R, style.G, style.B),
                // StrafesNET treats a part with a velocity as a booster.
                Velocity = (launch ?? boost) is { } speed ? transform.Point(speed) : null,
            };

            var name = $"Brush_{brush.Id}";
            var functional = naming?.TriggerName(brush.Entity) ?? naming?.Zone(brush.Entity)
                ?? (launch != null ? "SetVelocity" : boost != null ? "Booster" : filled ? TerrainWater.PartName : null);
            if (functional is null && naming != null && category is "Collision" or "Nodraw" or "Clips" or "Props" && StrafesNetNaming.IsSurf(brush))
                functional = "Surf";
            RobloxInstance instance;
            if (parts.Count == 1) instance = Make(parts[0], functional ?? name);
            else
            {
                instance = new RobloxInstance("Model", name);
                instance.Children.AddRange(parts.Select((p, i) => Make(p, functional ?? $"{name}_{i}")));
            }
            Describe(instance, brush);
            if (naming?.IsConditional(brush.Entity) == true) instance.Attributes.Add(new("Studshift_Conditional", "true"));
            Folder(category).Children.Add(instance);

            exported++;
            partCount += parts.Count;
            Count(categories, category);
            Count(shapes, kind.ToString());
        }

        if (map.Terrain.Count > 0)
        {
            var style = Styles["Collision"];
            var terrain = map.Terrain.Select(transform.Apply).ToList();
            var simple = TerrainSimplify.Simplify(terrain, terrainTolerance);
            if (simple.Count < terrain.Count)
                warnings.Add($"Terrain was simplified from {terrain.Count} to {simple.Count} triangles. Its collision is up to {terrainTolerance.ToString(System.Globalization.CultureInfo.InvariantCulture)} studs from the ground that is drawn.");
            var shown = simple.Where(t => !cover.Hides(t, null)).ToList();
            if (shown.Count < simple.Count) skipped["terrain triangle inside brushes"] = simple.Count - shown.Count;
            foreach (var part in PartDecomposer.Surface(shown))
            {
                // The slab's thickness is along X, so X is the surface normal, up to sign.
                var surf = naming != null && TerrainSimplify.Surfable(part.X);
                Folder("Terrain").Children.Add(new RobloxInstance(ClassName(part), surf ? "Surf" : "Terrain")
                {
                    Part = part, Color = (style.R, style.G, style.B),
                });
                partCount++;
                Count(categories, "Terrain");
            }
        }

        partCount -= PartMerger.Merge(folders.Values);

        if (terrainWater && folders.ContainsKey("Water"))
        {
            var colors = waterAreas.OrderByDescending(w => w.Value).Select(w => VisualExport.TerrainWaterColor(waterFog?.Invoke(w.Key))).ToList();
            root.Children.Add(TerrainWater.Script(colors.FirstOrDefault()));
            if (colors.Select(c => c is null ? "" : string.Join(' ', c)).Distinct().Count() > 1)
                warnings.Add("The map has water of several colors. Roblox terrain water has one, so it takes that of the largest.");
            warnings.Add("Water becomes Roblox terrain when the map loads. Terrain is made of 4-stud cells, so thin or slanted water loses its exact shape.");
        }

        if (naming != null)
        {
            var style = Styles["Spawns"];
            foreach (var spawn in naming.Spawns)
            {
                // A 64 x 16 x 64 unit pad with its top at the destination, facing its yaw.
                var (sin, cos) = Math.SinCos(spawn.Yaw * Math.PI / 180);
                var size = new Vec3(64, 16, 64) * transform.Scale;
                var part = new RobloxPart(PartKind.Block, size, transform.Point(spawn.Origin) - new Vec3(0, size.Y / 2, 0),
                    new Vec3(sin, 0, cos), new Vec3(0, 1, 0), new Vec3(-cos, 0, sin));
                var instance = new RobloxInstance("Part", $"Spawn{spawn.Number}")
                {
                    Part = part, CanCollide = style.Collide, Transparency = showHidden ? style.Transparency : 1, Color = (style.R, style.G, style.B),
                };
                instance.Attributes.Add(new("Source_Destination", spawn.Source));
                if (spawn.Place != null) instance.Attributes.Add(new("Studshift_Place", spawn.Place));
                instance.Attributes.Add(new("Studshift_Guessed", spawn.Guessed ? "true" : "false"));
                Folder("Spawns").Children.Add(instance);
            }
            CenterStarts(folders.Values, naming, transform, solids);
            if (folders.TryGetValue("Triggers", out var triggers)) GroupByCourse(triggers, naming);
            warnings.AddRange(naming.Warnings);
            var borderline = map.Brushes.Count(StrafesNetNaming.IsBorderline);
            if (borderline > 0)
                warnings.Add($"{borderline} brushes have slopes Source walks on but StrafesNET may surf (normal 0.7 to 0.75).");
        }

        foreach (var (entity, index) in map.Entities.Select((e, i) => (e, i)))
        {
            var metadata = new RobloxInstance("Configuration", $"{entity.ClassName}_{index}");
            metadata.Attributes.AddRange(entity.Properties.Select(p => KeyValuePair.Create("Source_" + p.Key, p.Value)));
            Folder("Entities").Children.Add(metadata);
        }

        if (oversized > 0) warnings.Add($"{oversized} parts exceed Roblox's {MaxPartSize} stud size limit.");
        if (invalid > 0) warnings.Add($"{invalid} brushes could not be reconstructed.");
        return (root, new CollisionReport(map.Name, transform.Scale, map.Brushes.Count, exported, partCount,
            categories, shapes, skipped, invalid, oversized, protrusion, warnings));

        RobloxInstance Folder(string name)
        {
            if (folders.TryGetValue(name, out var folder)) return folder;
            root.Children.Add(folder = new RobloxInstance("Folder", name));
            return folders[name] = folder;
        }

        static void Count(Dictionary<string, int> d, string key) => d[key] = d.GetValueOrDefault(key) + 1;
    }

    private static bool AlwaysSolid(MapBrush brush, Func<string, bool>? isWater)
    {
        var owner = brush.Entity?.ClassName.ToLowerInvariant();
        return (owner is null or "func_detail" || owner.StartsWith("prop_", StringComparison.Ordinal)) && !brush.Sides.Any(s => s.Displacement)
            && Classify(brush, isWater).Category is "Collision" or "Nodraw" or "Clips" or "Props" or "SkyShell";
    }

    // StrafesNET expects one start part per course, so a start made of several brushes becomes the box around them,
    // unless most of that box would be space the trigger neither covers nor surrounds. A finish may be several parts,
    // so it keeps its exact shape: a box round a frame or a hoop would end the run in mid air over the hole.
    private static Dictionary<MapEntity, RobloxPart> JoinZones(MapModel map, StrafesNetNaming naming, CoordinateTransform transform, List<string> warnings)
    {
        var boxes = new Dictionary<MapEntity, RobloxPart>(ReferenceEqualityComparer.Instance);
        foreach (var group in map.Brushes.Where(b => naming.Zone(b.Entity)?.EndsWith("Start", StringComparison.Ordinal) == true && naming.TriggerName(b.Entity) is null)
            .GroupBy(b => b.Entity!, (IEqualityComparer<MapEntity>)ReferenceEqualityComparer.Instance))
        {
            var brushes = group.Select(b => BrushBuilder.Build([.. b.Sides.Select(s => s.Plane)])?.Select(transform.Apply).ToList()).OfType<List<Polygon>>().ToList();
            if (brushes.Count < 2) continue;
            var points = brushes.SelectMany(b => b).SelectMany(f => f.Vertices).ToList();
            Vec3 low = new(points.Min(p => p.X), points.Min(p => p.Y), points.Min(p => p.Z)), high = new(points.Max(p => p.X), points.Max(p => p.Y), points.Max(p => p.Z));
            var size = high - low;
            var filled = Math.Max(brushes.Sum(Volume) / (size.X * size.Y * size.Z), Surrounded(brushes, low, size));
            var name = naming.Zone(group.Key);
            if (filled >= 0.5)
                boxes[group.Key] = new RobloxPart(PartKind.Block, size, (low + high) / 2, new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1));
            warnings.Add(filled >= 0.5
                ? $"{name} was {brushes.Count} brushes and is now one box around them; they cover or surround {filled * 100:0}% of it. Check its edges in game."
                : $"{name} stays {brushes.Count} parts, because one box around them would be mostly empty. StrafesNET expects one part, so fix it by hand.");
        }
        return boxes;

        // The share of the box, seen from above, that lies in the trigger or in the middle of a ring of it.
        static double Surrounded(List<List<Polygon>> brushes, Vec3 low, Vec3 size)
        {
            const int Steps = 32;
            var all = Enumerable.Range(0, Steps).ToList();
            var heights = all.Select(i => low.Y + size.Y * (i + 0.5) / Steps).ToList();
            var spans = brushes.Select(b => b.SelectMany(f => f.Vertices).Select(v => v.Y).ToList()).Select(y => (Low: y.Min(), High: y.Max())).ToList();
            if (heights.Any(y => !spans.Any(b => b.Low <= y && y <= b.High))) return 0;
            var solid = new bool[Steps, Steps];
            for (var x = 0; x < Steps; x++)
                for (var z = 0; z < Steps; z++)
                {
                    var (across, along) = (low.X + size.X * (x + 0.5) / Steps, low.Z + size.Z * (z + 0.5) / Steps);
                    solid[x, z] = brushes.Any(b => heights.Any(y => b.All(f => f.Normal.Dot(new Vec3(across, y, along) - f.Vertices[0]) <= 0)));
                }
            return all.Sum(x => all.Count(z => solid[x, z]
                || all.Any(i => i < x && solid[i, z]) && all.Any(i => i > x && solid[i, z])
                && all.Any(i => i < z && solid[x, i]) && all.Any(i => i > z && solid[x, i]))) / (double)(Steps * Steps);
        }

        static double Volume(List<Polygon> faces)
        {
            var from = faces[0].Vertices[0];
            return faces.Sum(f => Enumerable.Range(1, f.Vertices.Count - 2)
                .Sum(i => Math.Abs((f.Vertices[0] - from).Dot((f.Vertices[i] - from).Cross(f.Vertices[i + 1] - from))) / 6));
        }
    }

    // StrafesNET's restart puts the player by the start part, so each start becomes a thin slab on the floor under its
    // course's spawn. In the game a taller part left the player in the air, and one reaching under the floor put them
    // below it. CS:S often hangs a narrow box round a spawn, and the slab also keeps the restart under that. The edge
    // the spawn faces stays where it was, so the timer starts where it did; the others move out, or in behind the player.
    private static void CenterStarts(IEnumerable<RobloxInstance> folders, StrafesNetNaming naming, CoordinateTransform transform, List<List<Polygon>> solids)
    {
        // The spawn pad's top is at the destination. Farther down than Reach there is no floor to speak of.
        const double Standing = 3, Height = 8, Reach = 32;
        foreach (var start in folders.SelectMany(f => f.Children).Where(c => c.Name.EndsWith("Start", StringComparison.Ordinal) && c.Part is { Kind: PartKind.Block }))
        {
            var corners = start.Part!.Corners().ToList();
            Vec3 low = new(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Min(c => c.Z)), high = new(corners.Max(c => c.X), corners.Max(c => c.Y), corners.Max(c => c.Z));
            // A turned part has no edges along the axes to keep.
            if (corners.Any(c => Off(c.X, low.X, high.X) || Off(c.Y, low.Y, high.Y) || Off(c.Z, low.Z, high.Z))) continue;
            var inside = naming.Spawns.Select(s => (s.Yaw, At: transform.Point(s.Origin) + new Vec3(0, Standing, 0)))
                .Where(s => s.At.X > low.X && s.At.X < high.X && s.At.Y > low.Y && s.At.Y < high.Y + Standing && s.At.Z > low.Z && s.At.Z < high.Z)
                .OrderBy(s => (s.At - (low + high) / 2).Length).ToList();
            if (inside.Count == 0) continue;
            var (yaw, at) = inside[0];
            // How far below the spawn each brush begins, straight down. Null when the line misses it.
            var drop = solids.Select(faces =>
            {
                double enter = double.MinValue, leave = double.MaxValue;
                foreach (var f in faces)
                {
                    var (rate, over) = (-f.Normal.Y, f.Normal.Dot(at - f.Vertices[0]));
                    if (Math.Abs(rate) < 1e-9) { if (over > 1e-9) return (double?)null; }
                    else if (rate < 0) enter = Math.Max(enter, -over / rate);
                    else leave = Math.Min(leave, -over / rate);
                }
                return enter <= leave && enter > 0 ? enter : null;
            }).Min();
            var floor = drop <= Reach ? at.Y - drop.Value : at.Y - Standing;
            var (sin, cos) = Math.SinCos(yaw * Math.PI / 180);
            var facing = CoordinateTransform.Direction(new Vec3(cos, sin, 0));
            var alongX = Math.Abs(facing.X) >= Math.Abs(facing.Z);
            double x = Half(at.X, low.X, high.X, alongX ? facing.X : 0), z = Half(at.Z, low.Z, high.Z, alongX ? 0 : facing.Z);
            start.Part = new RobloxPart(PartKind.Block, new Vec3(x * 2, Height, z * 2), new Vec3(at.X, floor + Height / 2, at.Z),
                new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1));
        }

        static bool Off(double value, double low, double high) => Math.Abs(value - low) > 0.01 && Math.Abs(value - high) > 0.01;

        static double Half(double at, double low, double high, double facing) =>
            facing > 0.5 ? high - at : facing < -0.5 ? at - low : Math.Max(at - low, high - at);
    }

    // A folder for each course inside Triggers: its start and finish, and the triggers that lead to its spawn.
    private static void GroupByCourse(RobloxInstance triggers, StrafesNetNaming naming)
    {
        var groups = new Dictionary<string, RobloxInstance>();
        foreach (var child in triggers.Children.ToList())
        {
            // A brush of several parts is a model, and its parts carry the name.
            var name = child.Part != null ? child.Name : child.Children[0].Name;
            if (Course(name) is not { } course) continue;
            triggers.Children.Remove(child);
            if (!groups.TryGetValue(course, out var group)) groups[course] = group = new RobloxInstance("Folder", course);
            group.Children.Add(child);
        }
        triggers.Children.AddRange(groups.Values);

        string? Course(string name)
        {
            if (name is "MapStart" or "MapFinish") return "Map";
            if (name.StartsWith("Bonus", StringComparison.Ordinal))
                return name.EndsWith("Start", StringComparison.Ordinal) ? name[..^"Start".Length] : name[..^"Finish".Length];
            var spawn = naming.Spawns.FirstOrDefault(s => name == $"Trigger{s.Number}" || name == $"ForceTrigger{s.Number}");
            if (spawn is null) return null;
            // "stage 3" becomes Stage3.
            return spawn.Place is { } place ? char.ToUpperInvariant(place[0]) + place[1..].Replace(" ", "") : $"To spawn {spawn.Number}";
        }
    }

    // Clips, triggers, tool textures and effect volumes are not rendered by the game.
    private static bool IsUndrawn(string category, MapBrush brush) =>
        category is "Clips" or "NpcClips" or "Triggers" or "Ladders" or "Nodraw" or "SkyShell"
        || brush.Entity?.ClassName.ToLowerInvariant() is "func_dustmotes" or "func_dustcloud" or "func_precipitation" or "func_smokevolume"
        || (brush.Sides.All(s => s.Material.StartsWith("tools/", StringComparison.OrdinalIgnoreCase)));

    public static string ClassName(RobloxPart part) => part.Kind switch
    {
        PartKind.Wedge => "WedgePart",
        PartKind.CornerWedge => "CornerWedgePart",
        _ => "Part",
    };

    private static void Describe(RobloxInstance instance, MapBrush brush)
    {
        var materials = brush.Sides.Select(s => s.Material).Where(m => m.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
        instance.Attributes.Add(new("Source_Materials", string.Join(";", materials)));
        if (brush.Contents != 0) instance.Attributes.Add(new("Source_Contents", $"0x{brush.Contents:X}"));
        if (brush.Entity is { } entity)
            instance.Attributes.AddRange(entity.Properties.Select(p => KeyValuePair.Create("Source_" + p.Key, p.Value)));
    }

    public static (string? Category, string? SkipReason) Classify(MapBrush brush, Func<string, bool>? isWater = null)
    {
        var className = brush.Entity?.ClassName.ToLowerInvariant() ?? "";
        if (className.StartsWith("prop_")) return ("Props", null);
        if (className.StartsWith("trigger_") || className is "func_buyzone" or "func_bomb_target" or "func_hostage_rescue")
            return ("Triggers", null);
        if (className is "func_areaportal" or "func_areaportalwindow" or "func_occluder" or "func_viscluster") return (null, className);
        if (className is "func_illusionary" or "func_dustmotes" or "func_dustcloud" or "func_precipitation" or "func_smokevolume")
            return ("NonSolid", null);
        if (className == "func_water_analog") return ("Water", null);
        if (className == "func_rotating" && int.TryParse(brush.Entity!.Get("spawnflags"), out var flags) && (flags & 64) != 0)
            return ("NonSolid", null);
        if (className == "func_brush" && brush.Entity!.Get("Solidity") == "1") return ("NonSolid", null);

        var materials = brush.Sides.Select(s => s.Material.Replace('\\', '/').ToLowerInvariant()).ToList();
        bool Any(string tool) => materials.Any(m => m == "tools/" + tool);
        bool All(string tool) => materials.Count > 0 && materials.All(m => m == "tools/" + tool);

        if (brush.Contents != 0)
        {
            var c = brush.Contents;
            if ((c & (Contents.Water | Contents.Slime)) != 0) return ("Water", null);
            if ((c & (Contents.Solid | Contents.Window | Contents.Grate)) != 0)
                return (Any("toolsskybox") || Any("toolsskybox2d") ? "SkyShell" : All("toolsnodraw") ? "Nodraw" : "Collision", null);
            if ((c & Contents.PlayerClip) != 0) return ("Clips", null);
            if ((c & Contents.MonsterClip) != 0) return ("NpcClips", null);
            if ((c & Contents.Ladder) != 0) return ("Ladders", null);
            return (null, $"contents 0x{c:X}");
        }

        foreach (var tool in new[] { "toolshint", "toolsskip", "toolsareaportal", "toolsoccluder", "toolsorigin", "toolsblocklight" })
            if (Any(tool)) return (null, tool);
        if (Any("toolstrigger")) return ("Triggers", null);
        if (Any("toolsplayerclip") || Any("toolsclip")) return ("Clips", null);
        if (Any("toolsnpcclip")) return ("NpcClips", null);
        if (Any("toolsinvisibleladder")) return ("Ladders", null);
        if (Any("toolsskybox") || Any("toolsskybox2d")) return ("SkyShell", null);
        if (isWater != null && materials.Any(isWater)) return ("Water", null);
        return (All("toolsnodraw") ? "Nodraw" : "Collision", null);
    }
}
