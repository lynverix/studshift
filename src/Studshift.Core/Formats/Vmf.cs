using System.Globalization;
using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

public static class Vmf
{
    public static MapModel Parse(string text, string name)
    {
        var map = new MapModel { Name = name };
        var root = KeyValues.Parse(text);
        var displacements = 0;
        var hidden = 0;

        void AddEntity(KvNode node, bool isHidden)
        {
            var entity = new MapEntity([.. node.Children.Where(c => c.Value != null)
                .Select(c => KeyValuePair.Create(c.Name, c.Value!))]);
            var isWorld = node.Is("world");
            if (!isWorld) map.Entities.Add(entity);

            // Hidden solids are wrapped in "hidden" blocks; they still belong to the map.
            // Point entities also have a "solid" property, so only blocks count.
            static IEnumerable<KvNode> Solids(KvNode parent) => parent.All("solid").Where(s => s.Value is null);
            var wrapped = node.All("hidden").SelectMany(Solids).ToList();
            hidden += wrapped.Count + (isHidden ? Solids(node).Count() : 0);
            foreach (var solid in Solids(node).Concat(wrapped))
            {
                var sides = new List<MapSide>();
                foreach (var side in solid.All("side"))
                {
                    var displaced = side.Child("dispinfo") != null;
                    if (displaced) displacements++;
                    sides.Add(new MapSide(ParsePlane(side.Get("plane")), side.Get("material") ?? "", displaced));
                }
                int.TryParse(solid.Get("id"), out var id);
                map.Brushes.Add(new MapBrush(id, sides, 0, isWorld ? null : entity));
            }
        }

        foreach (var node in root.Children)
        {
            if (node.Is("world") || node.Is("entity")) AddEntity(node, false);
            else if (node.Is("hidden"))
                foreach (var entity in node.All("entity")) AddEntity(entity, true);
        }

        if (hidden > 0) map.Warnings.Add($"{hidden} hidden solids are included.");
        if (displacements > 0) map.Warnings.Add($"{displacements} displacement surfaces are not exported yet.");
        if (map.Entities.Any(e => e.ClassName.StartsWith("prop_", StringComparison.OrdinalIgnoreCase)))
            map.Warnings.Add("Props are not exported yet.");
        return map;
    }

    /// <summary>"(x y z) (x y z) (x y z)"; outward normal is (p2−p0)×(p1−p0).</summary>
    public static Plane ParsePlane(string? text)
    {
        var n = (text ?? "").Split([' ', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        if (n.Length != 9) throw new InvalidDataException($"Malformed VMF plane: '{text}'");
        var v = n.Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        var p0 = new Vec3(v[0], v[1], v[2]);
        var normal = (new Vec3(v[6], v[7], v[8]) - p0).Cross(new Vec3(v[3], v[4], v[5]) - p0);
        if (normal.Length < 1e-9) throw new InvalidDataException($"Degenerate VMF plane: '{text}'");
        normal = normal.Normalized();
        return new Plane(normal, normal.Dot(p0));
    }
}
