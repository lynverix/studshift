using System.Text;
using System.Text.Json.Nodes;

namespace Studshift.Core.Roblox;

/// <summary>Cuts meshes out of a Studshift glTF into a self-contained, untextured GLB.</summary>
public static class Glb
{
    public static byte[] Extract(JsonNode gltf, byte[] bin, IReadOnlyList<string> meshNames)
    {
        var byName = gltf["meshes"]!.AsArray().ToDictionary(m => m!["name"]!.GetValue<string>(), m => m!);
        var data = new MemoryStream();
        var views = new JsonArray();
        var accessors = new JsonArray();

        int Copy(JsonNode index)
        {
            var accessor = gltf["accessors"]![index.GetValue<int>()]!.DeepClone();
            var view = gltf["bufferViews"]![accessor["bufferView"]!.GetValue<int>()]!.DeepClone();
            var (at, length) = (view["byteOffset"]!.GetValue<int>(), view["byteLength"]!.GetValue<int>());
            view["byteOffset"] = (int)data.Length;
            data.Write(bin, at, length);
            accessor["bufferView"] = views.Count;
            views.Add(view);
            accessors.Add(accessor);
            return accessors.Count - 1;
        }

        var nodes = new JsonArray();
        var meshes = new JsonArray();
        foreach (var meshName in meshNames)
        {
            var mesh = byName.GetValueOrDefault(meshName) ?? throw new InvalidDataException($"No mesh named {meshName}.");
            var primitive = mesh["primitives"]![0]!;
            var attributes = new JsonObject();
            foreach (var (name, index) in primitive["attributes"]!.AsObject()) attributes[name] = Copy(index!);
            nodes.Add((JsonNode)new JsonObject { ["name"] = meshName, ["mesh"] = meshes.Count });
            meshes.Add((JsonNode)new JsonObject
            {
                ["name"] = meshName,
                ["primitives"] = new JsonArray(new JsonObject { ["attributes"] = attributes, ["indices"] = Copy(primitive["indices"]!) }),
            });
        }
        var result = new JsonObject
        {
            ["asset"] = gltf["asset"]!.DeepClone(),
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject
            {
                ["nodes"] = new JsonArray([.. Enumerable.Range(0, nodes.Count).Select(i => (JsonNode)JsonValue.Create(i))]),
            }),
            ["nodes"] = nodes,
            ["meshes"] = meshes,
            ["accessors"] = accessors,
            ["bufferViews"] = views,
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = (int)data.Length }),
        };

        var json = Encoding.UTF8.GetBytes(result.ToJsonString());
        var jsonLength = (json.Length + 3) & ~3;
        var binLength = ((int)data.Length + 3) & ~3;
        var glb = new MemoryStream();
        var writer = new BinaryWriter(glb);
        writer.Write("glTF"u8);
        writer.Write(2);
        writer.Write(12 + 8 + jsonLength + 8 + binLength);
        writer.Write(jsonLength);
        writer.Write("JSON"u8);
        writer.Write(json);
        for (var i = json.Length; i < jsonLength; i++) writer.Write((byte)' ');
        writer.Write(binLength);
        writer.Write("BIN\0"u8);
        writer.Write(data.ToArray());
        for (var i = (int)data.Length; i < binLength; i++) writer.Write((byte)0);
        return glb.ToArray();
    }
}
