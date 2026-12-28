using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>
/// Joins blocks that lie the same way, have the same cross-section and touch into one block over the same space.
/// Only plain solid parts are joined: nothing that teleports, times, boosts or carries its own name.
/// </summary>
public static class PartMerger
{
    private const double Cell = 0.005, Gap = 0.001, MaxSize = 2048;

    private sealed class Box
    {
        public required RobloxInstance Instance;
        public required Vec3[] Axes;
        public required double[] Low, High;
        public bool Grown, Gone;
    }

    /// <returns>How many parts were joined into another.</returns>
    public static int Merge(IEnumerable<RobloxInstance> folders)
    {
        var removed = 0;
        foreach (var folder in folders.Where(f => f.Name is not ("Triggers" or "Water")))
        {
            var boxes = folder.Children.SelectMany(c => c.Part is null ? c.Children : [c])
                .Where(c => c.Part is { Kind: PartKind.Block } && c.CanCollide && c.Velocity is null
                    && (c.Name is "Surf" or "Terrain" || c.Name.StartsWith("Brush_", StringComparison.Ordinal))
                    && c.Attributes.All(a => a.Key != "Studshift_Conditional"))
                .Select(Frame).ToList();
            // Parts are only alike if a player cannot tell them apart.
            var alike = boxes.GroupBy(b => (b.Instance.Name is "Surf" or "Terrain" ? b.Instance.Name : "", b.Instance.Transparency, b.Instance.Color,
                string.Join(' ', b.Axes.SelectMany(a => new[] { a.X, a.Y, a.Z }).Select(v => Math.Round(v, 5) + 0.0))));
            foreach (var group in alike) Join([.. group]);

            foreach (var box in boxes.Where(b => b.Grown && !b.Gone))
            {
                var (x, y) = (box.Axes[0], box.Axes[1]);
                var z = x.Cross(y);
                var size = new double[3];
                var position = default(Vec3);
                for (var i = 0; i < 3; i++)
                {
                    size[i] = box.High[i] - box.Low[i];
                    position += box.Axes[i] * ((box.Low[i] + box.High[i]) / 2);
                }
                box.Instance.Part = new RobloxPart(PartKind.Block, new Vec3(size[0], size[1], size[2]), position, x, y, z);
            }
            var gone = boxes.Where(b => b.Gone).Select(b => b.Instance).ToHashSet(ReferenceEqualityComparer.Instance);
            removed += gone.Count;
            foreach (var model in folder.Children.Where(c => c.Part is null)) model.Children.RemoveAll(gone.Contains);
            folder.Children.RemoveAll(c => gone.Contains(c) || c.ClassName == "Model" && c.Children.Count == 0);
        }
        return removed;
    }

    // The same block can be described with its axes in any order and direction, so they are put in one order.
    private static Box Frame(RobloxInstance instance)
    {
        var part = instance.Part!;
        var sorted = new[] { (Axis: part.X, Size: part.Size.X), (Axis: part.Y, Size: part.Size.Y), (Axis: part.Z, Size: part.Size.Z) }
            .Select(a => (Axis: Forward(a.Axis), a.Size))
            .OrderByDescending(a => Math.Round(a.Axis.X, 4)).ThenByDescending(a => Math.Round(a.Axis.Y, 4)).ThenByDescending(a => Math.Round(a.Axis.Z, 4))
            .ToArray();
        var at = sorted.Select(a => part.Position.Dot(a.Axis)).ToArray();
        return new Box
        {
            Instance = instance,
            Axes = [.. sorted.Select(a => a.Axis)],
            Low = [.. sorted.Select((a, i) => at[i] - a.Size / 2)],
            High = [.. sorted.Select((a, i) => at[i] + a.Size / 2)],
        };

        static Vec3 Forward(Vec3 v)
        {
            var first = Math.Abs(v.X) > 1e-6 ? v.X : Math.Abs(v.Y) > 1e-6 ? v.Y : v.Z;
            return first < 0 ? -v : v;
        }
    }

    // Joining along one axis can make neighbours along another, so it goes on until nothing changes.
    private static void Join(List<Box> boxes)
    {
        for (var changed = true; changed;)
        {
            changed = false;
            for (var axis = 0; axis < 3; axis++)
            {
                var (u, v) = ((axis + 1) % 3, (axis + 2) % 3);
                static long At(double value) => (long)Math.Round(value / Cell);
                foreach (var row in boxes.Where(b => !b.Gone).GroupBy(b => (At(b.Low[u]), At(b.High[u]), At(b.Low[v]), At(b.High[v]))))
                {
                    Box? last = null;
                    foreach (var next in row.OrderBy(b => b.Low[axis]))
                    {
                        if (last != null && next.Low[axis] <= last.High[axis] + Gap && Math.Max(last.High[axis], next.High[axis]) - last.Low[axis] <= MaxSize)
                        {
                            last.High[axis] = Math.Max(last.High[axis], next.High[axis]);
                            (last.Grown, next.Gone, changed) = (true, true, true);
                        }
                        else last = next;
                    }
                }
            }
        }
    }
}
