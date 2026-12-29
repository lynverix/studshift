using System.Globalization;
using System.Text.RegularExpressions;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <param name="Source">Destination targetname, or the player start class.</param>
/// <param name="Place">What the spawn belongs to, such as "stage 3", when the map says so.</param>
public sealed record SpawnPoint(int Number, string Source, Vec3 Origin, double Yaw, bool Guessed, string? Place = null);

/// <summary>
/// Optional StrafesNET part names taken from map data. Names only: no scripts are generated.
/// </summary>
public sealed partial class StrafesNetNaming
{
    private const double StartRadius = 1024;
    private const double ForceRadius = 512;
    private readonly Dictionary<MapEntity, int> _triggers = new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<MapEntity> _forced = new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<MapEntity> _conditional = new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<MapEntity> _shadowed = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<MapEntity, string> _courses = new(ReferenceEqualityComparer.Instance);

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

        // Names are only a fallback: a map with real timer triggers often names other triggers like zones too.
        static bool IsTimer(MapEntity e) => e.ClassName.StartsWith("trigger_momentum_timer_", StringComparison.OrdinalIgnoreCase);
        if (map.Entities.Any(IsTimer)) plan._shadowed.UnionWith(map.Entities.Where(e => !IsTimer(e)));

        if (!map.Entities.Any(IsTimer))
        {
            plan.NameCourses(map);
            plan.NameBonusStarts(map, destinations);
        }

        // A bonus that is the main course with a different player state has its zones on top of the map's.
        static string Volume(MapBrush brush) => string.Join(';', brush.Sides
            .Select(s => FormattableString.Invariant($"{s.Plane.Normal.X:0.##} {s.Plane.Normal.Y:0.##} {s.Plane.Normal.Z:0.##} {s.Plane.Distance:0}"))
            .Order(StringComparer.Ordinal));
        var mapZones = map.Brushes.Where(b => plan.Zone(b.Entity) is "MapStart" or "MapFinish").Select(Volume).ToHashSet();
        foreach (var brush in map.Brushes)
            if (plan.Zone(brush.Entity) is { } name && name.StartsWith("Bonus") && brush.Entity!.ClassName.StartsWith("trigger_multiple") && mapZones.Contains(Volume(brush))
                && plan._shadowed.Add(brush.Entity!))
                plan.Warnings.Add($"{name} fills the same space as the map's own zone, so it is left out. "
                    + "That bonus changes the player, which StrafesNET cannot track.");
        // Timer plugins send players to the destination inside a start zone, so the zone says what a destination is for.
        var zones = map.Brushes.Select(b => (Brush: b, Place: plan.Place(b.Entity)))
            .Where(z => z.Place != null).Select(z => (z.Place, Box: Box(z.Brush))).Where(z => z.Box != null).ToList();
        var places = new Dictionary<string, (string Kind, int Number)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, destination) in destinations)
            if (zones.Where(z => Inside(z.Box!.Value, Position(destination)))
                .OrderBy(z => z.Place!.Value.Kind == "bonus" != Bonus().IsMatch(name)).FirstOrDefault() is { Place: { } place }) places[name] = place;
            else if (StageNumber(name) is { } stage) places[name] = ("stage", stage);
            else if (Lobby().IsMatch(name)) places[name] = ("lobby", 0);

        var guessed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<int>();
        foreach (var name in destinations.Keys)
            if (overrides != null && overrides.TryGetValue(name, out var number))
                used.Add(plan.Mapping[name] = number);

        var start = map.Entities.FirstOrDefault(e => e.ClassName is "info_player_terrorist" or "info_player_counterterrorist");
        // Players begin beside this destination. It is the lobby when stage 1 is somewhere else, and stage 1 otherwise.
        var home = start is null ? null : destinations.Where(d => !Bonus().IsMatch(d.Key))
            .Select(d => (d.Key, Distance: (Position(d.Value) - Position(start)).Length))
            .Where(d => d.Distance <= StartRadius).OrderBy(d => d.Distance).FirstOrDefault().Key;
        if (home != null && !places.ContainsKey(home) && places.ContainsValue(("stage", 1))) places[home] = ("lobby", 0);

        // The lobby is always Spawn0 and stage N always SpawnN. Destinations in the same place share its spawn.
        foreach (var place in places.Where(p => p.Value.Kind != "bonus" && !plan.Mapping.ContainsKey(p.Key)).GroupBy(p => p.Value.Number).ToList())
            if (used.Add(place.Key))
                foreach (var (name, _) in place) plan.Mapping[name] = place.Key;
        if (!used.Contains(1) && home != null && !plan.Mapping.ContainsKey(home))
        {
            plan.Mapping[home] = 1;
            guessed.Add(home);
        }
        used.UnionWith([0, 1]);

        // Any unused number works for a bonus, so they are numbered after every other spawn, in order.
        int? BonusOf(string name) => places.TryGetValue(name, out var p) ? p.Kind == "bonus" ? p.Number : null
            : Bonus().IsMatch(name) ? BonusNumber(name) ?? int.MaxValue : null;
        var next = 2;
        foreach (var group in destinations.Keys.Where(n => !plan.Mapping.ContainsKey(n))
            .GroupBy(n => places.TryGetValue(n, out var p) ? $"{p.Kind} {p.Number}" : "name " + n)
            .OrderBy(g => BonusOf(g.First()) ?? 0).ToList())
        {
            while (used.Contains(next)) next++;
            used.Add(next);
            foreach (var name in group)
            {
                plan.Mapping[name] = next;
                if (!places.ContainsKey(name)) guessed.Add(name);
            }
        }

        foreach (var group in plan.Mapping.GroupBy(p => p.Value).OrderBy(g => g.Key))
        {
            // Where several destinations share a spawn, players land at the one they began beside.
            var name = group.Select(p => p.Key).OrderByDescending(n => n == home).First();
            var place = places.TryGetValue(name, out var p) ? p.Kind == "lobby" ? "lobby" : $"{p.Kind} {p.Number}"
                : BonusOf(name) is { } bonus ? bonus == int.MaxValue ? "bonus" : $"bonus {bonus}" : null;
            plan.Spawns.Add(Spawn(group.Key, name, destinations[name], guessed.Contains(name)) with { Place = place });
            if (group.Count() > 1)
                plan.Warnings.Add($"Spawn{group.Key} stands for {group.Count()} destinations ({string.Join(", ", group.Select(p => p.Key))}). "
                    + $"StrafesNET allows one of each spawn, so all of them lead to '{name}'.");
        }
        if (plan.Spawns.All(s => s.Number != 1))
        {
            if (start != null && plan.Spawns.All(s => s.Number != 0)) plan.Spawns.Insert(0, Spawn(1, start.ClassName, start, true));
            else plan.Warnings.Add("No Spawn1: the map has neither a stage 1 destination nor a player start outside its lobby.");
        }

        // Some maps rename the player in one trigger so that a later, filtered teleport lets them pass.
        // StrafesNET has no such state, so a teleport that does not always fire must not fire at all.
        List<string> Values(string key, string initial) =>
            [.. map.Entities.SelectMany(e => Outputs(e, key)).Append(initial).Distinct(StringComparer.OrdinalIgnoreCase)];
        List<string> classes = Values("classname", "player"), names = Values("targetname", "");
        bool AlwaysFires(MapEntity filter)
        {
            var (possible, key) = filter.ClassName.ToLowerInvariant() switch
            {
                "filter_activator_class" => (classes, "filterclass"),
                "filter_activator_name" => (names, "filtername"),
                _ => (null, ""),
            };
            if (key == "filtername" && filter.Get("Negated") != "1" && filter.Get(key) is { Length: > 0 } wanted && (SetByFinish(wanted) || SetAtTheBeginning(wanted))) return true;
            return possible is null
                || possible.All(c => c.Equals(filter.Get(key), StringComparison.OrdinalIgnoreCase) != (filter.Get("Negated") == "1"));
        }
        // A finish that renames the player for the teleport behind it: whoever gets there has finished.
        bool SetByFinish(string name)
        {
            var setters = map.Entities.Where(e => Outputs(e, "targetname").Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
            return setters.Count > 0 && setters.All(e => plan.Zone(e)?.EndsWith("Finish") == true);
        }
        // A name everyone gets where the map begins marks the main run, which is the one state StrafesNET players are in.
        bool SetAtTheBeginning(string name) => map.Brushes.Any(b => b.Entity is { } e && Outputs(e, "targetname").Contains(name, StringComparer.OrdinalIgnoreCase)
            && Box(b) is { } box && plan.Spawns.Any(s => s.Number is 0 or 1 && Inside(box, s.Origin)));
        foreach (var teleport in teleports)
        {
            if (teleport.Get("filtername") is { Length: > 0 } filterName
                && map.Entities.FirstOrDefault(e => filterName.Equals(e.Get("targetname"), StringComparison.OrdinalIgnoreCase)
                    && e.ClassName.StartsWith("filter_", StringComparison.OrdinalIgnoreCase)) is { } filter
                && !AlwaysFires(filter))
            {
                plan._conditional.Add(teleport);
                continue;
            }
            var target = teleport.Get("target") ?? "";
            if (!plan.Mapping.TryGetValue(target, out var number))
            {
                var missing = $"Teleport destination '{target}' is not in the map, so that teleport does nothing in CS:S either. It is left unnamed.";
                if (!plan.Warnings.Contains(missing)) plan.Warnings.Add(missing);
                continue;
            }
            plan._triggers[teleport] = number;
            // Trigger# never sends a player back to a lower spawn, but ForceTrigger# does.
            if (number == 0 || map.Brushes.Where(b => ReferenceEquals(b.Entity, teleport)).Select(Box)
                .Any(b => b is { } box && plan.Spawns.Any(s => s.Number > number && Gap(box, s.Origin) <= ForceRadius)))
                plan._forced.Add(teleport);
        }
        if (plan._conditional.Count > 0)
            plan.Warnings.Add($"{plan._conditional.Count} teleports only catch players in some states (anti-cheat filters). "
                + "They are left unnamed, so they do nothing; name them Trigger# by hand to make them always teleport.");
        plan.NameHiddenBonus(map, destinations);
        if (map.Brushes.Any(b => b.Entity?.ClassName.Equals("trigger_push", StringComparison.OrdinalIgnoreCase) == true && Boost(b.Entity) != null))
            plan.Warnings.Add("Push triggers are approximated by Booster parts, which add the push speed once.");
        foreach (var zone in map.Brushes.Select(b => b.Entity).Distinct().Select(plan.Zone).OfType<string>().GroupBy(z => z).Where(g => g.Count() > 1))
            plan.Warnings.Add($"{zone.Key} is made of {zone.Count()} triggers; StrafesNET expects one part.");
        if (!map.Entities.Any(e => plan.Zone(e) == "MapStart") || !map.Entities.Any(e => plan.Zone(e) == "MapFinish"))
            plan.Warnings.Add("MapStart or MapFinish was not found in the map data; add it by hand.");
        foreach (var spawn in plan.Spawns.Where(s => s.Guessed))
            plan.Warnings.Add($"Spawn{spawn.Number} is a guess (from '{spawn.Source}'). Check it, or set it in the spawns file.");
        return plan;
    }

    /// <summary>
    /// Some servers start a bonus from their own timer, so nothing in the map leads there. What gives such a course
    /// away: a trigger around its destination, and teleports that bring fallen players back to it, one of them tiny
    /// next to the others and between them. That one is taken for the end.
    /// </summary>
    private void NameHiddenBonus(MapModel map, IReadOnlyDictionary<string, MapEntity> destinations)
    {
        if (map.Entities.Any(e => Zone(e)?.StartsWith("Bonus") == true)) return;
        var number = 1;
        foreach (var (name, destination) in destinations.OrderBy(d => d.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (StageNumber(name) != null || Mapping[name] <= 1) continue;
            var at = Position(destination);
            var start = map.Brushes.Where(b => b.Entity?.ClassName == "trigger_multiple" && Zone(b.Entity) is null)
                .FirstOrDefault(b => Box(b) is { } box && Inside(box, at));
            var back = map.Brushes.Where(b => b.Entity is { } e && _triggers.ContainsKey(e) && name.Equals(e.Get("target"), StringComparison.OrdinalIgnoreCase))
                .Select(b => (Brush: b, Box: Box(b))).Where(b => b.Box != null).Select(b => (b.Brush, Box: b.Box!.Value))
                .OrderBy(b => Volume(b.Box)).ToList();
            if (start is null || back.Count < 2 || Volume(back[0].Box) * 50 > Volume(back[1].Box)) continue;
            var middle = (back[0].Box.Low + back[0].Box.High) / 2;
            bool Among(Vec3 p) => p.X >= back.Skip(1).Min(b => b.Box.Low.X) && p.X <= back.Skip(1).Max(b => b.Box.High.X)
                && p.Y >= back.Skip(1).Min(b => b.Box.Low.Y) && p.Y <= back.Skip(1).Max(b => b.Box.High.Y);
            if (!Among(middle) || !Among(at)) continue;
            _courses[start.Entity!] = $"Bonus{number}Start";
            _courses[back[0].Brush.Entity!] = $"Bonus{number}Finish";
            _triggers.Remove(back[0].Brush.Entity!);
            var spawn = Spawns.FindIndex(s => s.Number == Mapping[name]);
            Spawns[spawn] = Spawns[spawn] with { Place = $"bonus {number}" };
            Warnings.Add($"Bonus{number} is a guess: nothing in the map leads to '{name}', so it looks like a bonus started by the server. Check its start and finish.");
            number++;
        }

        static double Volume((Vec3 Low, Vec3 High) b) => (b.High.X - b.Low.X) * (b.High.Y - b.Low.Y) * (b.High.Z - b.Low.Z);
    }

    private static bool Inside((Vec3 Low, Vec3 High) b, Vec3 p) =>
        p.X >= b.Low.X && p.X <= b.High.X && p.Y >= b.Low.Y && p.Y <= b.High.Y && p.Z >= b.Low.Z && p.Z <= b.High.Z;
    private static (Vec3 Low, Vec3 High)? Box(MapBrush brush)
    {
        if (BrushBuilder.Build([.. brush.Sides.Select(s => s.Plane)])?.SelectMany(p => p.Vertices).ToList() is not { Count: > 0 } v) return null;
        return (new Vec3(v.Min(p => p.X), v.Min(p => p.Y), v.Min(p => p.Z)), new Vec3(v.Max(p => p.X), v.Max(p => p.Y), v.Max(p => p.Z)));
    }

    // A stage zone without a word for it, such as "mapZoneStage3", marks where the stage begins.
    private static bool IsEnd(Match zone) => zone.Groups["kind"].Value.Equals("end", StringComparison.OrdinalIgnoreCase);

    private static double Gap((Vec3 Low, Vec3 High) b, Vec3 p) => new Vec3(
        Math.Max(0, Math.Max(b.Low.X - p.X, p.X - b.High.X)), Math.Max(0, Math.Max(b.Low.Y - p.Y, p.Y - b.High.Y)),
        Math.Max(0, Math.Max(b.Low.Z - p.Z, p.Z - b.High.Z))).Length;

    // The course a start zone begins, or null for anything else.
    private (string Kind, int Number)? Place(MapEntity? entity)
    {
        if (entity is null || _shadowed.Contains(entity)) return null;
        if (Zone(entity) is { } zone)
            return zone == "MapStart" ? ("stage", 1)
                : zone.StartsWith("Bonus") && zone.EndsWith("Start") ? ("bonus", int.Parse(zone["Bonus".Length..^"Start".Length])) : null;
        if (!entity.ClassName.StartsWith("trigger_multiple", StringComparison.OrdinalIgnoreCase)) return null;
        var stage = StageZone().Match(Filler().Replace(entity.Get("targetname") ?? "", ""));
        return stage.Success && !IsEnd(stage)
            ? ("stage", int.Parse(stage.Groups["number"].Value)) : null;
    }

    public string? TriggerName(MapEntity? entity) =>
        entity != null && _triggers.TryGetValue(entity, out var number) ? $"{(_forced.Contains(entity) ? "Force" : "")}Trigger{number}" : null;

    public string? Zone(MapEntity? entity) =>
        entity is null || _shadowed.Contains(entity) ? null : _courses.GetValueOrDefault(entity) ?? ZoneName(entity);

    // A trigger "b2" around the destination "b2" is where bonus 2 starts. On its own the name says too little.
    private void NameBonusStarts(MapModel map, IReadOnlyDictionary<string, MapEntity> destinations)
    {
        foreach (var brush in map.Brushes.Where(b => b.Entity?.ClassName.Equals("trigger_multiple", StringComparison.OrdinalIgnoreCase) == true && Zone(b.Entity) is null))
            if (brush.Entity!.Get("targetname") is { } name && BonusCourse().Match(name) is { Success: true } match
                && destinations.TryGetValue(name, out var destination) && Box(brush) is { } box && Inside(box, Position(destination)))
                _courses[brush.Entity] = $"Bonus{int.Parse(match.Groups[1].Value)}Start";
    }

    // Without zones of its own, a staged map starts where stage 1 does and ends where the last stage does.
    private void NameStages(MapModel map)
    {
        var stages = map.Entities.Where(e => e.ClassName.StartsWith("trigger_multiple", StringComparison.OrdinalIgnoreCase))
            .Select(e => (Entity: e, Match: StageZone().Match(Filler().Replace(e.Get("targetname") ?? "", ""))))
            .Where(z => z.Match.Success)
            .Select(z => (z.Entity, Number: int.Parse(z.Match.Groups["number"].Value), Start: !IsEnd(z.Match)))
            .ToList();
        if (stages.Count == 0) return;
        if (!map.Entities.Any(e => ZoneName(e) == "MapStart"))
            foreach (var zone in stages.Where(z => z.Start && z.Number == 1))
                _courses[zone.Entity] = "MapStart";
        var last = stages.Max(z => z.Number);
        if (!map.Entities.Any(e => ZoneName(e) == "MapFinish") && stages.Any(z => z.Start && z.Number == 1))
            foreach (var zone in stages.Where(z => !z.Start && z.Number == last && last > 1))
                _courses[zone.Entity] = "MapFinish";
    }

    // Staged maps start at stage 1, and name further courses "<author>_startzone" and "<author>_endzone".
    private void NameCourses(MapModel map)
    {
        var zones = map.Entities.Where(e => e.ClassName.StartsWith("trigger_multiple", StringComparison.OrdinalIgnoreCase))
            .Select(e => (Entity: e, Match: Course().Match(e.Get("targetname") ?? "")))
            .Where(z => z.Match.Success && ZoneName(z.Entity) is null)
            .Select(z => (z.Entity, Course: Filler().Replace(z.Match.Groups["course"].Value, "").ToLowerInvariant(),
                Start: z.Match.Groups["kind"].Value.Equals("start", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        NameStages(map);

        var courses = zones.Where(z => z.Course != "map" && !StageCourse().IsMatch(z.Course)).GroupBy(z => z.Course)
            .Where(g => g.Any(z => z.Start) && g.Any(z => !z.Start)).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        var numbers = new Dictionary<string, int>();
        var used = map.Entities.Select(e => ZoneName(e)).Where(n => n?.StartsWith("Bonus") == true)
            .Select(n => int.Parse(new string([.. n!.Where(char.IsAsciiDigit)]))).ToHashSet();
        foreach (var course in courses)
            if (CourseNumber().Match(course.Key) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) && used.Add(n))
                numbers[course.Key] = n;
        // A bonus that only has a destination, such as "B1TELE", keeps its number too.
        var taken = map.Entities.Where(e => e.ClassName.Equals("info_teleport_destination", StringComparison.OrdinalIgnoreCase))
            .Select(e => BonusNumber(e.Get("targetname") ?? "")).OfType<int>().ToHashSet();
        var next = 1;
        foreach (var course in courses)
        {
            if (!numbers.TryGetValue(course.Key, out var number))
            {
                while (used.Contains(next) || taken.Contains(next)) next++;
                used.Add(number = next);
            }
            foreach (var zone in course)
                _courses[zone.Entity] = $"Bonus{number}{(zone.Start ? "Start" : "Finish")}";
        }
    }

    public bool IsConditional(MapEntity? entity) => entity != null && _conditional.Contains(entity);

    /// <summary>The speed, in Source units, that a trigger adds to whoever touches it.</summary>
    public static Vec3? Boost(MapEntity? entity)
    {
        if (entity is null || !entity.ClassName.StartsWith("trigger_", StringComparison.OrdinalIgnoreCase)) return null;
        if (entity.ClassName.Equals("trigger_push", StringComparison.OrdinalIgnoreCase)) return Push(entity);
        var v = Outputs(entity, "basevelocity").FirstOrDefault()?.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => double.TryParse(t, CultureInfo.InvariantCulture, out var d) ? d : 0).ToArray();
        return v is { Length: 3 } ? new Vec3(v[0], v[1], v[2]) : null;
    }

    // Source carries a pushed player at this speed and leaves them with it on the way out.
    private static Vec3? Push(MapEntity entity)
    {
        var speed = Numbers(entity, "speed");
        if (speed.Length != 1 || speed[0] == 0 || entity.Get("StartDisabled") == "1") return null;
        var angles = Numbers(entity, "pushdir");
        var (pitch, yaw) = angles.Length == 3 ? (angles[0] * Math.PI / 180, angles[1] * Math.PI / 180) : (0, 0);
        double Part(double value) => Math.Round(value * speed[0], 4) + 0.0;
        return new Vec3(Part(Math.Cos(pitch) * Math.Cos(yaw)), Part(Math.Cos(pitch) * Math.Sin(yaw)), Part(-Math.Sin(pitch)));
    }

    /// <summary>The speed, in Source units, that a trigger's script gives whoever touches it.</summary>
    public static Vec3? Launch(MapEntity? entity)
    {
        if (entity?.ClassName is not ("trigger_multiple" or "trigger_once")) return null;
        foreach (var (key, value) in entity.Properties)
            if (key is "OnStartTouch" or "OnTrigger" && ScriptVelocity().Match(value) is { Success: true } m)
            {
                double Part(int i) => double.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
                return new Vec3(Part(1), Part(2), Part(3));
            }
        return null;
    }

    [GeneratedRegex(@"SetAbsVelocity\(\s*Vector\(\s*(-?[\d.]+)[\s,]+(-?[\d.]+)[\s,]+(-?[\d.]+)\s*\)")]
    private static partial Regex ScriptVelocity();

    /// <summary>Doors the map opens. StrafesNET cannot move them, so they are left passable.</summary>
    public static HashSet<string> OpenedDoors(MapModel map) =>
        map.Entities.SelectMany(e => e.Properties).Select(p => p.Value.Split(',', '\u001b'))
            .Where(p => p.Length > 2 && p[1] is "Open" or "Toggle").Select(p => p[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>
    /// Timer zone name from Momentum Mod triggers (track 0 is the main run, others are bonuses),
    /// or from the names map authors commonly give their start and end triggers.
    /// </summary>
    public static string? ZoneName(MapEntity? entity)
    {
        var start = entity?.ClassName switch
        {
            "trigger_momentum_timer_start" => true,
            "trigger_momentum_timer_stop" => false,
            _ => (bool?)null,
        };
        if (start is null && entity?.ClassName is "trigger_multiple" or "trigger_once") return NamedZone(entity.Get("targetname"));
        if (start is null || !int.TryParse(entity!.Get("track_number"), out var track) || track < 0) return null;
        return (track == 0 ? "Map" : $"Bonus{track}") + (start.Value ? "Start" : "Finish");
    }

    private static string? NamedZone(string? targetname)
    {
        var name = Filler().Replace(targetname ?? "", "");
        var match = MainZone().Match(name);
        if (match.Success) return IsStart(match) ? "MapStart" : "MapFinish";
        match = BonusZone().Match(name);
        if (!match.Success) return null;
        var number = int.TryParse(match.Groups["number"].Value, out var n) && n > 0 ? n : 1;
        return $"Bonus{number}{(IsStart(match) ? "Start" : "Finish")}";

        static bool IsStart(Match m) => m.Groups["kind"].Value.Equals("start", StringComparison.OrdinalIgnoreCase);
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

    private static int? BonusNumber(string name) =>
        BonusDigits().Match(name) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) && n > 0 ? n : null;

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

    [GeneratedRegex(@"(?:^|_|^map_?)(?:s|stage|lvl|level)_?(\d{1,3})(?:_|$|tele|spawn|dest|start)", RegexOptions.IgnoreCase)]
    private static partial Regex Stage();

    [GeneratedRegex("^(?<course>.+?)(?:_(?<kind>start|end)(?:_?zone)?|(?<kind>start|end)_?zone)$", RegexOptions.IgnoreCase)]
    private static partial Regex Course();

    [GeneratedRegex(@"^(?:(?<kind>start|end)(?:s|stage)(?<number>\d{1,3})|(?:s|stage)(?<number>\d{1,3})(?<kind>start|end)|map(?:s|stage)(?<number>\d{1,3}))$", RegexOptions.IgnoreCase)]
    private static partial Regex StageZone();

    [GeneratedRegex(@"^(?:b|bonus)_?(\d{1,3})$", RegexOptions.IgnoreCase)]
    private static partial Regex BonusCourse();

    [GeneratedRegex(@"^(?:s|stage)\d+$")]
    private static partial Regex StageCourse();

    [GeneratedRegex(@"b(?:onus)?(\d+)$")]
    private static partial Regex CourseNumber();

    [GeneratedRegex("trigger|zone|[_ -]", RegexOptions.IgnoreCase)]
    private static partial Regex Filler();

    [GeneratedRegex("^(?:map|main)?(?<kind>start|end|finish)$", RegexOptions.IgnoreCase)]
    private static partial Regex MainZone();

    [GeneratedRegex(@"^(?:(?<kind>start|end|finish)(?:bonus|b)(?<number>\d*)|(?:bonus|b)(?<number>\d*)(?<kind>start|end|finish))$", RegexOptions.IgnoreCase)]
    private static partial Regex BonusZone();

    [GeneratedRegex("(?:^|_)(?:hub|lobby)", RegexOptions.IgnoreCase)]
    private static partial Regex Lobby();

    [GeneratedRegex(@"(?:bonus|(?:^|_)b)_?(\d{1,3})", RegexOptions.IgnoreCase)]
    private static partial Regex BonusDigits();

    [GeneratedRegex(@"bonus|(?:^|_)b_?\d", RegexOptions.IgnoreCase)]
    private static partial Regex Bonus();
}
