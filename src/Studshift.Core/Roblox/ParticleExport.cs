using System.Globalization;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>One ParticleEmitter. Sizes and speeds are in studs; Fall is the upward acceleration (negative falls).</summary>
public sealed record RobloxParticles(
    string Style, (byte R, byte G, byte B) Color, double Rate, double LifeMin, double LifeMax, double SpeedMin, double SpeedMax,
    double StartSize, double EndSize, double Opacity, double Spread = 0, double Fall = 0, bool Aimed = false);

public sealed record NumberRange(double Min, double Max);
public sealed record NumberSequence((double Time, double Value)[] Points);
public sealed record ColorSequence((byte R, byte G, byte B) Color);
public sealed record Vector2(double X, double Y);

/// <summary>
/// The map's dust, smoke, steam, fire, spark and precipitation entities as invisible parts holding Roblox
/// ParticleEmitters, using textures that ship with Roblox. They are approximations. An
/// info_particle_system follows its particle file, or a guess from its name when no file has it.
/// </summary>
public static class ParticleExport
{
    private const double MaxSide = 2048; // Roblox's largest part
    private const double MaxRate = 500, MaxLife = 20;

    public static (RobloxInstance? Folder, int Entities) Export(MapModel map, CoordinateTransform transform, Func<string, List<EffectEmitter>>? effects = null)
    {
        var folder = new RobloxInstance("Folder", "Particles");
        var entities = 0;
        foreach (var entity in map.Entities)
        {
            var before = folder.Children.Count;
            Read(map, entity, transform, folder.Children, effects);
            if (folder.Children.Count > before) entities++;
        }
        return entities == 0 ? (null, 0) : (folder, entities);
    }

    private static void Read(MapModel map, MapEntity entity, CoordinateTransform transform, List<RobloxInstance> into, Func<string, List<EffectEmitter>>? effects)
    {
        var kind = entity.ClassName.ToLowerInvariant();
        if (kind is not ("func_dustmotes" or "func_dustcloud" or "func_smokevolume" or "func_precipitation"
            or "env_sprite" or "env_glow" or "env_smokestack" or "env_steam" or "env_fire" or "env_spark" or "info_particle_system")) return;
        var scale = transform.Scale;
        double N(string key, double fallback) =>
            double.TryParse(entity.Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : fallback;
        if (N("StartDisabled", 0) == 1) return;

        if (kind.StartsWith("func_"))
        {
            foreach (var brush in map.Brushes.Where(b => ReferenceEquals(b.Entity, entity)))
            {
                if (BrushBuilder.Build([.. brush.Sides.Select(s => s.Plane)]) is not { } faces) continue;
                var points = faces.SelectMany(f => f.Vertices).Select(transform.Point).ToList();
                var low = new Vec3(points.Min(p => p.X), points.Min(p => p.Y), points.Min(p => p.Z));
                var high = new Vec3(points.Max(p => p.X), points.Max(p => p.Y), points.Max(p => p.Z));
                var (size, middle) = (high - low, (low + high) * 0.5);
                if (kind == "func_precipitation")
                {
                    var type = (int)N("preciptype", 0);
                    var (style, speed, density) = type switch { 1 or 3 => ("snow", 100.0, 0.02), 2 => ("ash", 60.0, 0.01), _ => ("rain", 700.0, 0.05) };
                    speed *= scale;
                    var life = Math.Clamp(size.Y / speed, 0.2, MaxLife);
                    var drop = style == "rain" ? 0.5 : 0.25;
                    Add(into, new Vec3(size.X, 0.2, size.Z), new Vec3(middle.X, high.Y, middle.Z), null, new RobloxParticles(
                        style, Rgb("rendercolor", (220, 225, 235)), Math.Clamp(size.X * size.Z * density, 5, MaxRate), life, life, speed, speed,
                        drop, drop, Math.Clamp(N("renderamt", 160) / 255, 0.25, 1)));
                }
                else if (kind == "func_smokevolume")
                {
                    var spacing = Math.Max(16, N("ParticleSpacingDistance", 80)) * scale;
                    var count = Math.Clamp(size.X * size.Y * size.Z / (spacing * spacing * spacing), 4, 400);
                    var width = N("ParticleDrawWidth", 120) * scale;
                    Add(into, size, middle, null, new RobloxParticles("smoke", Rgb("Color1", (160, 160, 160)), count / 10, 10, 10,
                        0, N("MovementSpeed", 10) * scale, width, width, Math.Clamp(N("Density", 1) * 0.35, 0.05, 0.6), 180));
                }
                else
                {
                    var cloud = kind == "func_dustcloud";
                    // Source draws motes much smaller than their SizeMin and SizeMax; a quarter looks close.
                    var mote = (N("SizeMin", 20) + N("SizeMax", 40)) / 2 * scale * (cloud ? 1 : 0.25);
                    Add(into, size, middle, null, new RobloxParticles(cloud ? "dust" : "mote", Rgb("Color", (200, 190, 170)),
                        Math.Clamp(N("SpawnRate", 40), 1, MaxRate), Math.Clamp(N("LifetimeMin", 3), 0.1, MaxLife), Math.Clamp(N("LifetimeMax", 5), 0.1, MaxLife),
                        0, N("SpeedMax", 13) * scale, mote, mote, Math.Clamp(N("Alpha", 255) / 255 * (cloud ? 0.3 : 1), 0.02, 1), 180));
                }
            }
            return;
        }

        var origin = (entity.Get("origin") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => double.TryParse(t, CultureInfo.InvariantCulture, out var v) ? v : double.NaN).ToArray();
        if (origin.Length != 3 || !origin.All(double.IsFinite)) return;
        var at = transform.Point(new Vec3(origin[0], origin[1], origin[2]));
        var point = new Vec3(0.5, 0.5, 0.5);

        if (kind is "env_sprite" or "env_glow")
        {
            // A named sprite without spawnflag 1 starts switched off.
            if (entity.Get("targetname") != null && ((int)N("spawnflags", 0) & 1) == 0) return;
            // Sprite pictures are mostly 64 units wide before "scale".
            var width = Math.Clamp(N("scale", 1), 0.1, 16) * 64 * scale;
            var strength = N("renderamt", 255) is > 0 and var amount ? amount / 255 : 1;
            Add(into, point, at, null, new RobloxParticles("halo", Rgb("rendercolor", (255, 255, 255)), 4, 1, 1, 0, 0, width, width,
                Math.Clamp(strength * 0.6, 0.05, 1)));
        }
        else if (kind is "env_smokestack" or "env_steam")
        {
            if (N("InitialState", kind == "env_steam" ? 0 : 1) == 0) return;
            var steam = kind == "env_steam";
            var speed = Math.Max(1, N("Speed", steam ? 120 : 30));
            var life = Math.Clamp(N("JetLength", steam ? 80 : 180) / speed, 0.1, MaxLife);
            var spread = Math.Atan2(N("SpreadSpeed", 15), speed) * 180 / Math.PI;
            var wide = steam ? point.X : Math.Max(point.X, N("BaseSpread", 20) * 2 * scale);
            Vec3? aim = null;
            if (steam)
            {
                var angles = (entity.Get("angles") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => double.TryParse(t, CultureInfo.InvariantCulture, out var v) ? v * Math.PI / 180 : 0).ToArray();
                var (pitch, yaw) = angles.Length == 3 ? (angles[0], angles[1]) : (0, 0);
                aim = CoordinateTransform.Direction(new Vec3(Math.Cos(pitch) * Math.Cos(yaw), Math.Cos(pitch) * Math.Sin(yaw), -Math.Sin(pitch)));
            }
            Add(into, new Vec3(wide, 0.5, wide), at, aim, new RobloxParticles(steam ? "steam" : "smoke", Rgb("rendercolor", (180, 180, 180)),
                Math.Clamp(N("Rate", 20), 1, MaxRate), life, life, speed * scale, speed * scale, N("StartSize", 20) * scale,
                N("EndSize", steam ? 25 : 30) * scale, Math.Clamp(N("renderamt", 255) / 255 * 0.6, 0.05, 1), spread));
        }
        else if (kind == "env_fire")
        {
            var size = Math.Max(8, N("firesize", 64)) * scale;
            Add(into, new Vec3(size, 0.5, size), at, null, Preset("fire", size * 1.5));
        }
        else if (kind == "env_spark")
        {
            // Spawnflag 64 means the sparks are on when the map starts.
            if (((int)N("spawnflags", 0) & 64) != 0)
                Add(into, point, at, null, Preset("spark", 0.3) with { Rate = Math.Clamp(10 / Math.Max(0.1, N("MaxDelay", 1)), 1, 60) });
        }
        else if (N("start_active", 1) != 0)
        {
            var effect = (entity.Get("effect_name") ?? "").ToLowerInvariant();
            if (effects?.Invoke(effect) is { Count: > 0 } emitters)
            {
                var turn = entity.Get("angles")?.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => double.TryParse(t, CultureInfo.InvariantCulture, out var v) ? v : 0).ToArray() is [var pitch, var yaw, var roll] ? new Vec3(pitch, yaw, roll) : default;
                foreach (var (width, way, look) in emitters)
                {
                    var wide = Math.Max(0.5, width * scale);
                    Add(into, new Vec3(wide, wide, wide), at, way is { } w ? CoordinateTransform.Direction(PropCollision.Rotate(w, turn)) : null, look with
                    {
                        Rate = Math.Clamp(look.Rate, 0.1, MaxRate), LifeMin = Math.Clamp(look.LifeMin, 0.05, MaxLife), LifeMax = Math.Clamp(look.LifeMax, 0.05, MaxLife),
                        SpeedMin = look.SpeedMin * scale, SpeedMax = look.SpeedMax * scale, StartSize = look.StartSize * scale, EndSize = look.EndSize * scale,
                        Opacity = Math.Clamp(look.Opacity, 0, 1), Fall = look.Fall * scale, Aimed = way != null,
                    });
                }
                return;
            }
            string[] styles = ["fire", "smoke", "steam", "spark", "rain", "snow", "dust"];
            var style = effect.Contains("flame") ? "fire" : effect.Contains("mist") ? "steam" : effect.Contains("fountain") ? "fountain" : styles.FirstOrDefault(effect.Contains) ?? "glow";
            Add(into, new Vec3(1, 0.5, 1), at, null, Preset(style, 2));
        }

        (byte, byte, byte) Rgb(string key, (byte, byte, byte) fallback)
        {
            var parts = (entity.Get(key) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 3 && byte.TryParse(parts[0], out var r) && byte.TryParse(parts[1], out var g) && byte.TryParse(parts[2], out var b)
                ? (r, g, b) : fallback;
        }
    }

    private static RobloxParticles Preset(string style, double size) => style switch
    {
        "fire" => new(style, (255, 150, 50), 25, 0.6, 1.2, size, size * 1.5, size, size * 0.3, 0.9, 10),
        "spark" => new(style, (255, 220, 130), 10, 0.3, 0.8, 8, 16, 0.3, 0.1, 1, 60, -40),
        "smoke" => new(style, (150, 150, 150), 10, 3, 5, 1, 2, size, size * 2, 0.35, 15),
        "steam" => new(style, (220, 220, 220), 15, 1, 2, 3, 5, size * 0.5, size * 1.5, 0.4, 15),
        "rain" => new(style, (220, 225, 235), 60, 1, 1, 40, 40, 0.5, 0.5, 0.6),
        "snow" => new(style, (240, 240, 245), 20, 3, 3, 5, 5, 0.25, 0.25, 0.8, 10),
        "fountain" => new(style, (205, 225, 235), 45, 1, 1.4, 11, 14, 0.6, 1.8, 0.45, 10, -20),
        "dust" => new(style, (200, 190, 170), 12, 2, 4, 0.2, 1, 0.3, 0.3, 0.8, 180),
        _ => new(style, (200, 230, 255), 12, 1, 2, 0.2, 1, 0.4, 0.2, 0.8, 180),
    };

    private static void Add(List<RobloxInstance> into, Vec3 size, Vec3 position, Vec3? aim, RobloxParticles particles)
    {
        static double Side(double v) => Math.Clamp(Math.Round(v, 3), 0.05, MaxSide);
        static double R(double v) => Math.Round(v, 3);
        // A part's front face looks along -Z.
        var back = aim is { } d ? d * -1 : new Vec3(0, 0, 1);
        var x = (Math.Abs(back.Y) > 0.99 ? new Vec3(1, 0, 0) : new Vec3(0, 1, 0).Cross(back)).Normalized();
        var part = new RobloxPart(PartKind.Block, new Vec3(Side(size.X), Side(size.Y), Side(size.Z)), position, x, back.Cross(x), back);
        var holder = new RobloxInstance("Part", "Particles") { Part = part, CanCollide = false, Transparency = 1 };
        holder.Children.Add(new RobloxInstance("ParticleEmitter", particles.Style)
        {
            Particles = particles with
            {
                Rate = R(particles.Rate), LifeMin = R(Math.Min(particles.LifeMin, particles.LifeMax)), LifeMax = R(Math.Max(particles.LifeMin, particles.LifeMax)),
                SpeedMin = R(particles.SpeedMin), SpeedMax = R(particles.SpeedMax), StartSize = R(particles.StartSize), EndSize = R(particles.EndSize),
                Opacity = R(particles.Opacity), Spread = R(particles.Spread),
            },
        });
        into.Add(holder);
    }

    /// <summary>The ParticleEmitter's properties, shared by both model writers.</summary>
    public static Dictionary<string, object> Properties(RobloxParticles p)
    {
        var texture = p.Style switch
        {
            // Picked by looking at them: the forcefield glow and fire spark textures are all but invisible.
            "fire" => "fire_main.dds",
            "spark" or "glow" or "mote" => "sparkles_main.dds",
            "rain" => "SquareParticle.png",
            _ => "smoke_main.dds",
        };
        var clear = 1 - p.Opacity;
        var lit = p.Style is "fire" or "spark" or "glow" or "halo";
        var squash = p.Style == "rain" ? 2.0 : 0;
        return new()
        {
            ["Texture"] = "rbxasset://textures/particles/" + texture,
            ["Color"] = new ColorSequence(p.Color),
            ["Size"] = new NumberSequence([(0, p.StartSize), (1, p.EndSize)]),
            ["Transparency"] = new NumberSequence([(0, 1), (0.15, clear), (0.8, clear), (1, 1)]),
            ["Lifetime"] = new NumberRange(p.LifeMin, p.LifeMax),
            ["Speed"] = new NumberRange(p.SpeedMin, p.SpeedMax),
            ["Rate"] = p.Rate,
            ["SpreadAngle"] = new Vector2(p.Spread, p.Spread),
            ["Acceleration"] = new Vec3(0, p.Fall, 0),
            ["LightEmission"] = lit ? 1.0 : 0.0,
            // CS:S draws dust motes at full brightness whatever the light.
            ["LightInfluence"] = lit || p.Style == "mote" ? 0.0 : 1.0,
            // Enum.NormalId: top 1, bottom 4, front 5.
            ["EmissionDirection"] = p.Style is "rain" or "snow" or "ash" ? 4u : p.Style == "steam" || p.Aimed ? 5u : 1u,
            // Rain is a stretched square lying along its fall.
            ["Orientation"] = p.Style == "rain" ? 2u : 0u,
            ["Squash"] = new NumberSequence([(0, squash), (1, squash)]),
        };
    }
}
