using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>Map objects that do not carry over, or only roughly, so they are not lost silently.</summary>
public static class Coverage
{
    private static readonly (string Class, string Note)[] Notes =
    [
        ("info_particle_system", "particles are approximated from the particle file, or guessed from the name without one"),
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
        ("env_beam", "beams are approximated by thin glowing parts, without scrolling or flicker"),
        ("env_laser", "beams are approximated by thin glowing parts, without scrolling or flicker"),
        ("point_spotlight", "light beams are see-through strips that do not turn to face you"),
        ("move_rope", "ropes and chains hang still, as two crossed strips"),
        ("keyframe_rope", "ropes and chains hang still, as two crossed strips"),
        ("env_projectedtexture", "projected textures are not ported"),
        ("sky_camera", "the 3D skybox scenery is enlarged and placed around the map"),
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

    // Read by some part of the converter, or without anything to see or feel in the map.
    private static readonly HashSet<string> Handled = new(StringComparer.OrdinalIgnoreCase)
    {
        "worldspawn", "light", "light_spot", "light_environment", "light_dynamic", "env_fog_controller", "env_sun", "env_cubemap", "env_tonemap_controller",
        "shadow_control", "water_lod_control", "env_cascade_light", "info_target", "info_null", "info_landmark", "info_no_dynamic_shadow", "info_lighting",
        "info_teleport_destination", "trigger_teleport", "trigger_multiple", "trigger_once", "trigger_push", "trigger_momentum_timer_start",
        "trigger_momentum_timer_stop", "func_brush", "func_detail", "func_illusionary", "func_wall", "func_lod", "func_areaportal", "func_areaportalwindow",
        "func_occluder", "func_viscluster", "func_ladder", "func_buyzone", "func_bomb_target", "func_hostage_rescue", "infodecal", "info_overlay",
        "logic_auto", "logic_relay", "logic_timer", "logic_case", "math_counter", "game_player_equip", "point_servercommand", "point_clientcommand", "player_weaponstrip",
    };

    private static bool IsHandled(string name) => Handled.Contains(name)
        || new[] { "info_player_", "prop_", "filter_", "weapon_" }.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    public static List<string> Entities(IEnumerable<MapEntity> entities)
    {
        var counts = entities.GroupBy(e => e.ClassName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        return [.. Notes.Where(n => counts.ContainsKey(n.Class)).Select(n => $"{counts[n.Class]} x {n.Class}: {n.Note}"),
            .. counts.Where(c => !IsHandled(c.Key) && Notes.All(n => !n.Class.Equals(c.Key, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Value} x {c.Key}: not supported, so it is left out")];
    }
}
