using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>Map objects that do not carry over, or only roughly, so they are not lost silently.</summary>
public static class Coverage
{
    private static readonly (string Class, string Note)[] Notes =
    [
        ("info_particle_system", "particles are guessed from the effect name"),
        ("env_smokestack", "smoke is approximated"),
        ("env_steam", "steam is approximated"),
        ("env_fire", "fire is approximated"),
        ("func_dustmotes", "dust is approximated"),
        ("func_dustcloud", "dust is approximated"),
        ("func_smokevolume", "smoke is approximated"),
        ("env_spark", "sparks are approximated"),
        ("env_embers", "embers are not ported"),
        ("func_precipitation", "rain and snow are approximated"),
        ("env_sprite", "glow sprites are approximated"),
        ("env_glow", "glow sprites are approximated"),
        ("env_beam", "beams are not ported"),
        ("env_laser", "beams are not ported"),
        ("point_spotlight", "light beams are not ported"),
        ("env_projectedtexture", "projected textures are not ported"),
        ("sky_camera", "the 3D skybox scenery is not ported"),
        ("ambient_generic", "sounds are not ported"),
        ("env_soundscape", "sounds are not ported"),
        ("func_door", "doors do not move"),
        ("func_door_rotating", "doors do not move"),
        ("func_rotating", "rotating objects do not turn"),
        ("func_movelinear", "moving platforms do not move"),
        ("func_tracktrain", "trains do not move"),
        ("func_breakable", "breakable objects cannot break"),
        ("trigger_gravity", "gravity changes are not ported"),
        ("player_speedmod", "speed changes are not ported"),
        ("point_viewcontrol", "camera scenes are not ported"),
        ("func_water_analog", "moving water is not ported"),
    ];

    public static List<string> Entities(IEnumerable<MapEntity> entities)
    {
        var counts = entities.GroupBy(e => e.ClassName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        return [.. Notes.Where(n => counts.ContainsKey(n.Class)).Select(n => $"{counts[n.Class]} x {n.Class}: {n.Note}")];
    }
}
