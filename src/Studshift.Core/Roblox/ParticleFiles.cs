using System.Text;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>One emitter of a particle system: how wide its source is, which way it aims (Source axes, null for all round) and its look.</summary>
public sealed record EffectEmitter(double Width, Vec3? Aim, RobloxParticles Particles);

/// <summary>Finds particle systems by name in the game's and the map's .pcf files, and turns them into Roblox emitters.</summary>
public sealed class ParticleFiles(AssetFileSystem assets)
{
    private const int MaxEmitters = 8;
    private List<Pcf>? _files;

    /// <summary>Sizes and speeds are in Source units. Empty when no file has the effect, or none of it lasts.</summary>
    public List<EffectEmitter> Find(string effect)
    {
        _files ??= [.. assets.List("particles/", ".pcf").Select(path =>
        {
            try { return Pcf.Parse(assets.TryRead(path)!.Data); }
            catch (InvalidDataException) { return null; }
        }).OfType<Pcf>()];
        foreach (var file in _files)
            if (file.System(effect) is { Count: > 0 } systems)
                return [.. systems.Select(s => Emitter(file, s)).OfType<EffectEmitter>().OrderByDescending(e => e.Particles.Opacity * e.Particles.Rate).Take(MaxEmitters)];
        return [];
    }

    private EffectEmitter? Emitter(Pcf file, PcfElement system)
    {
        PcfElement? Part(string list, string name) =>
            file.List(system, list).FirstOrDefault(e => (e.Text("functionName") ?? e.Name).Equals(name, StringComparison.OrdinalIgnoreCase));
        static double Middle(PcfElement? e, string low, string high, double fallback) =>
            e is null ? fallback : (e.Number(low, fallback) + e.Number(high, fallback)) / 2;

        // Bursts are over before anyone sees them, so only what keeps coming is carried over.
        if (Part("emitters", "emit_continuously") is not { } source || source.Number("emission_duration", 0) > 0) return null;
        var rate = source.Number("emission_rate", 100);
        var lifetime = Part("initializers", "Lifetime Random");
        var (shortest, longest) = lifetime is null ? (1, 1) : (lifetime.Number("lifetime_min", 0), lifetime.Number("lifetime_max", 0));
        var radius = Middle(Part("initializers", "Radius Random"), "radius_min", "radius_max", system.Number("radius", 5));
        var opacity = Middle(Part("initializers", "Alpha Random"), "alpha_min", "alpha_max", 255) / 255;
        if (rate <= 0 || longest <= 0 || radius <= 0 || opacity < 0.02) return null;

        var plain = system.Numbers("color", 4) ?? [255, 255, 255, 255];
        var random = Part("initializers", "Color Random");
        var (one, two) = (random?.Numbers("color1", 4) ?? plain, random?.Numbers("color2", 4) ?? plain);
        // An emitter here has one colour, so it is the one halfway through a particle's life.
        var late = Part("operators", "Color Fade")?.Numbers("color_fade", 4);
        byte Channel(int i) => (byte)Math.Clamp(late is null ? (one[i] + two[i]) / 2 : (one[i] + two[i]) / 4 + late[i] / 2, 0, 255);

        var place = Part("initializers", "Position Within Sphere Random");
        var low = place?.Numbers("speed_in_local_coordinate_system_min", 3) ?? [0, 0, 0];
        var high = place?.Numbers("speed_in_local_coordinate_system_max", 3) ?? [0, 0, 0];
        var (slow, fast) = (place?.Number("speed_min", 0) ?? 0, place?.Number("speed_max", 0) ?? 0);
        var drift = new Vec3(low[0] + high[0], low[1] + high[1], low[2] + high[2]) / 2;
        var stray = new Vec3(high[0] - low[0], high[1] - low[1], high[2] - low[2]).Length / 2 + fast;
        var aimed = drift.Length > 1 && drift.Length > stray / 2;
        if (aimed) (slow, fast) = (Math.Max(0, drift.Length - stray), drift.Length + stray);

        var grow = Part("operators", "Radius Scale");
        return new EffectEmitter((place?.Number("distance_max", 0) ?? 0) * 2, aimed ? drift.Normalized() : null, new RobloxParticles(
            Adds(system.Text("material")) ? "halo" : "smoke", (Channel(0), Channel(1), Channel(2)),
            Math.Min(rate, system.Number("max_particles", 1000) / longest), shortest, longest, slow, fast,
            radius * 2 * (grow?.Number("radius_start_scale", 1) ?? 1), radius * 2 * (grow?.Number("radius_end_scale", 1) ?? 1), opacity,
            aimed ? Math.Atan2(stray, drift.Length) * 180 / Math.PI : 180,
            Part("operators", "Movement Basic")?.Numbers("gravity", 3)?[2] ?? 0));
    }

    private bool Adds(string? material)
    {
        if (material is null) return false;
        string? Read(string path) => assets.TryRead(path) is { } asset ? Encoding.UTF8.GetString(asset.Data) : null;
        var path = "materials/" + AssetFileSystem.Normalize(material);
        try
        {
            return Read(path.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase) ? path : path + ".vmt") is { } text
                && Vmt.Parse(text, Read).IsSet("$additive");
        }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException) { return false; }
    }
}
