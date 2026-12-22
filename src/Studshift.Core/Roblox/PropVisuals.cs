using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>One model with one skin: its surfaces around its own origin, and everywhere it stands.</summary>
public sealed record PropModel(string Name, IReadOnlyList<BspFace> Faces, IReadOnlyList<BspProp> Places);

public static class PropVisuals
{
    public static List<PropModel> Load(IReadOnlyList<BspProp> props, AssetFileSystem assets, ICollection<string> missing)
    {
        var result = new List<PropModel>();
        foreach (var group in props.GroupBy(p => (Model: p.Model.Replace('\\', '/').ToLowerInvariant(), p.Skin))
                     .OrderBy(g => g.Key.Model, StringComparer.Ordinal).ThenBy(g => g.Key.Skin))
        {
            var (path, skin) = group.Key;
            try
            {
                var model = Mdl.Parse(Read(path), Read(Path.ChangeExtension(path, ".vvd")), Read(Path.ChangeExtension(path, ".dx90.vtx")));
                var faces = new List<BspFace>();
                foreach (var mesh in model.Meshes)
                {
                    var candidates = model.Materials(mesh.Material, skin).ToList();
                    var material = candidates.FirstOrDefault(m => assets.TryRead($"materials/{m}.vmt") != null)
                        ?? candidates.FirstOrDefault() ?? "missing";
                    for (var i = 0; i < mesh.Indices.Count; i += 3)
                    {
                        var v = new[] { model.Vertices[mesh.Indices[i]], model.Vertices[mesh.Indices[i + 1]], model.Vertices[mesh.Indices[i + 2]] };
                        // Clockwise from the front, so the front is along this cross product.
                        var normal = (v[2].Position - v[0].Position).Cross(v[1].Position - v[0].Position);
                        if (normal.Length <= 1e-9) continue;
                        faces.Add(new BspFace([.. v.Select(x => x.Position)], [.. v.Select(x => (x.U, x.V))],
                            normal.Normalized(), material, new Vec3(0.5, 0.5, 0.5), null, [.. v.Select(x => x.Normal)]));
                    }
                }
                result.Add(new PropModel(path, faces, [.. group]));
            }
            catch (Exception e) when (e is InvalidDataException or FileNotFoundException)
            {
                missing.Add($"{path} ({group.Count()} props): {e.Message}");
            }
        }
        return result;

        byte[] Read(string file) => assets.TryRead(file)?.Data ?? throw new FileNotFoundException($"{file} not found.");
    }
}
