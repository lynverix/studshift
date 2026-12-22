using System.Globalization;
using System.Text.RegularExpressions;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <param name="Source">Destination targetname, or the player start class.</param>
public sealed record SpawnPoint(int Number, string Source, Vec3 Origin, double Yaw, bool Guessed);

/// <summary>
/// Optional StrafesNET part names taken from map data. Names only: no scripts are generated.
/// </summary>
public sealed partial class StrafesNetNaming
{
    private const double StartRadius = 1024;
    private readonly Dictionary<MapEntity, int> _triggers = new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<MapEntity> _conditional = new(ReferenceEqualityComparer.Instance);

    public List<SpawnPoint> Spawns { get; } = [];
    /// <summary>Destination targetname to spawn number; can be edited and fed back.</summary>
    public SortedDictionary<string, int> Mapping { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Warnings { get; } = [];

    public static StrafesNetNaming Plan(MapModel map, IReadOnlyDictionary<string, int>? overrides = null)
    {
        var plan = new StrafesNetNaming();
        var teleports = map.Brushes.Select(b => b.Entity).OfType<MapEntity>()
            .Where(e => e.ClassName.Equals("trigger_teleport", StringComparison.OrdinalIgnoreCase))
            .Distinct(ReferenceEqualityComparer.Instance).Cast<MapEntity>().ToList();

        var destinations = new SortedDictionary<string, MapEntity>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in teleports.Select(t => t.Get("target") ?? "").Distinct(StringComparer.OrdinalIgnoreCase))
            if (target.Length > 0 && map.Entities.FirstOrDefault(e => target.Equals(e.Get("targetname"), StringComparison.OrdinalIgnoreCase)) is { } found)
                destinations[target] = found;

        var guessed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<int>();
        foreach (var name in destinations.Keys)
            if (overrides != null && overrides.TryGetValue(name, out var number))
                used.Add(plan.Mapping[name] = number);
        foreach (var name in destinations.Keys.Where(n => !plan.Mapping.ContainsKey(n)))
            if (StageNumber(name) is { } number && used.Add(number))
                plan.Mapping[name] = number;

        var start = map.Entities.FirstOrDefault(e => e.ClassName is "info_player_terrorist" or "info_player_counterterrorist");
        // Otherwise the destination beside the player start is where the map begins.
        if (!used.Contains(1) && start != null)
        {
            var home = Position(start);
            var nearest = destinations.Where(d => !plan.Mapping.ContainsKey(d.Key) && !Bonus().IsMatch(d.Key))
                .Select(d => (d.Key, Distance: (Position(d.Value) - home).Length))
                .OrderBy(d => d.Distance).FirstOrDefault();
            if (nearest.Key != null && nearest.Distance <= StartRadius)
            {
                plan.Mapping[nearest.Key] = 1;
                guessed.Add(nearest.Key);
            }
            used.Add(1);
        }
        // Any unused number works for a bonus, so they are numbered after every other spawn.
        var next = 2;
        foreach (var name in destinations.Keys.Where(n => !plan.Mapping.ContainsKey(n)).OrderBy(n => Bonus().IsMatch(n)))
        {
            while (used.Contains(next)) next++;
            used.Add(plan.Mapping[name] = next);
            guessed.Add(name);
        }

        foreach (var group in plan.Mapping.GroupBy(p => p.Value).OrderBy(g => g.Key))
            plan.Spawns.Add(Spawn(group.Key, group.First().Key, destinations[group.First().Key], guessed.Contains(group.First().Key)));
        if (plan.Spawns.All(s => s.Number != 1))
        {
            if (start != null) plan.Spawns.Insert(0, Spawn(1, start.ClassName, start, true));
            else plan.Warnings.Add("No Spawn1: the map has neither a stage 1 destination nor a player start.");
        }

        // Some maps rename the player in one trigger so that a later, filtered teleport lets them pass.
        // StrafesNET has no such state, so a teleport that does not always fire must not fire at all.
        var classes = map.Entities.SelectMany(e => Outputs(e, "classname")).Append("player").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var teleport in teleports)
        {
            if (teleport.Get("filtername") is { Length: > 0 } filterName
                && map.Entities.FirstOrDefault(e => filterName.Equals(e.Get("targetname"), StringComparison.OrdinalIgnoreCase)
                    && e.ClassName.Equals("filter_activator_class", StringComparison.OrdinalIgnoreCase)) is { } filter
                && !classes.All(c => c.Equals(filter.Get("filterclass"), StringComparison.OrdinalIgnoreCase) != (filter.Get("Negated") == "1")))
            {
                plan._conditional.Add(teleport);
                continue;
            }
            var target = teleport.Get("target") ?? "";
            if (plan.Mapping.TryGetValue(target, out var number)) plan._triggers[teleport] = number;
            else
            {
                plan._triggers[teleport] = 1;
                plan.Warnings.Add($"Teleport destination '{target}' was not found; its trigger is named Trigger1.");
            }
        }
        if (plan._conditional.Count > 0)
            plan.Warnings.Add($"{plan._conditional.Count} teleports only catch players in some states (anti-cheat filters). "
                + "They are left unnamed, so they do nothing; name them Trigger# by hand to make them always teleport.");
        foreach (var zone in map.Brushes.Select(b => ZoneName(b.Entity)).OfType<string>().GroupBy(z => z).Where(g => g.Count() > 1))
            plan.Warnings.Add($"{zone.Key} is made of {zone.Count()} brushes; StrafesNET expects one part.");
        if (!map.Entities.Any(e => ZoneName(e) == "MapStart") || !map.Entities.Any(e => ZoneName(e) == "MapFinish"))
            plan.Warnings.Add("MapStart or MapFinish was not found in the map data; add it by hand.");
        foreach (var spawn in plan.Spawns.Where(s => s.Guessed))
            plan.Warnings.Add($"Spawn{spawn.Number} is a guess (from '{spawn.Source}'). Check it, or set it in the spawns file.");
        return plan;
    }

    public string? TriggerName(MapEntity? entity) =>
        entity != null && _triggers.TryGetValue(entity, out var number) ? $"Trigger{number}" : null;

    public bool IsConditional(MapEntity? entity) => entity != null && _conditional.Contains(entity);

    /// <summary>The speed, in Source units, that a trigger adds to whoever touches it.</summary>
    public static Vec3? Boost(MapEntity? entity)
    {
        if (entity is null || !entity.ClassName.StartsWith("trigger_", StringComparison.OrdinalIgnoreCase)) return null;
        var v = Outputs(entity, "basevelocity").FirstOrDefault()?.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => double.TryParse(t, CultureInfo.InvariantCulture, out var d) ? d : 0).ToArray();
        return v is { Length: 3 } ? new Vec3(v[0], v[1], v[2]) : null;
    }

    /// <summary>Upward speed CS:S gives a jump, in units per second.</summary>
    public const double JumpSpeed = 301.993377;

    /// <summary>
    /// A boost given when leaving a thin trigger: Source adds it as the player jumps off the floor under it.
    /// </summary>
    public static bool IsJumpPad(MapEntity? entity, double height) =>
        height <= 4 && Boost(entity) != null
        && entity!.Properties.Any(p => p.Key.Equals("OnEndTouch", StringComparison.OrdinalIgnoreCase) && p.Value.Contains("basevelocity "));

    // What the entity's outputs set on the player: "!activator,AddOutput,<key> <value>,delay,times".
    private static IEnumerable<string> Outputs(MapEntity entity, string key) =>
        entity.Properties.Select(p => p.Value.Split(',', '\u001b'))
            .Where(p => p.Length > 2 && p[0].Equals("!activator", StringComparison.OrdinalIgnoreCase)
                && p[1].Equals("AddOutput", StringComparison.OrdinalIgnoreCase)
                && p[2].StartsWith(key + " ", StringComparison.OrdinalIgnoreCase))
            .Select(p => p[2][(key.Length + 1)..].Trim());

    /// <summary>Timer zone name from Momentum Mod triggers (track 0 is the main run, others are bonuses).</summary>
    public static string? ZoneName(MapEntity? entity)
    {
        var start = entity?.ClassName switch
        {
            "trigger_momentum_timer_start" => true,
            "trigger_momentum_timer_stop" => false,
            _ => (bool?)null,
        };
        if (start is null || !int.TryParse(entity!.Get("track_number"), out var track) || track < 0) return null;
        return (track == 0 ? "Map" : $"Bonus{track}") + (start.Value ? "Start" : "Finish");
    }

    /// <summary>True when Source itself would surf a face of this brush (upward normal below 0.7).</summary>
    public static bool IsSurf(MapBrush brush) => brush.Sides.Any(s => s.Plane.Normal.Z is > 0.05 and <= 0.7);

    /// <summary>Walkable in Source, but steep enough that StrafesNET's Rust code would surf it.</summary>
    public static bool IsBorderline(MapBrush brush) => brush.Sides.Any(s => s.Plane.Normal.Z is > 0.7 and <= 0.75);

    private static int? StageNumber(string name)
    {
        if (Bonus().IsMatch(name)) return null;
        var match = Stage().Match(name);
        if (match.Success && int.TryParse(match.Groups[1].Value, out var number) && number > 0) return number;
        return name.Equals("start", StringComparison.OrdinalIgnoreCase) ? 1 : null;
    }

    private static Vec3 Position(MapEntity entity)
    {
        var v = Numbers(entity, "origin");
        return v.Length == 3 ? new Vec3(v[0], v[1], v[2]) : default;
    }

    private static double[] Numbers(MapEntity entity, string key) =>
        [.. (entity.Get(key) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => double.TryParse(t, CultureInfo.InvariantCulture, out var v) ? v : 0)];

    private static SpawnPoint Spawn(int number, string source, MapEntity entity, bool guessed)
    {
        var angles = Numbers(entity, "angles");
        return new SpawnPoint(number, source, Position(entity), angles.Length == 3 ? angles[1] : 0, guessed);
    }

    [GeneratedRegex(@"(?:^|_)(?:s|stage|lvl|level)_?(\d{1,3})(?:_|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Stage();

    [GeneratedRegex(@"bonus|(?:^|_)b_?\d", RegexOptions.IgnoreCase)]
    private static partial Regex Bonus();
}
