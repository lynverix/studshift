using System.Buffers.Binary;
using System.Text;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>
/// Writes Roblox binary model files (.rbxm), which Studio loads faster than XML. Chunks are left
/// uncompressed, which the format allows. See rbx-dom's docs/binary.md.
/// </summary>
public static class RobloxBinaryWriter
{
    private enum Type : byte { String = 0x01, Bool = 0x02, Float = 0x04, Color3 = 0x0C, Vector3 = 0x0E, CFrame = 0x10, Enum = 0x12,
        Vector2 = 0x0D, NumberSequence = 0x15, ColorSequence = 0x16, NumberRange = 0x17, Color3uint8 = 0x1A }

    private sealed record Property(string Name, Type Type, Func<RobloxInstance, object?> Get, object? Default = null);

    private static readonly Property[] Properties =
    [
        new("Contrast", Type.Float, i => i.Grade is { } g ? (float)g.Contrast : null),
        new("Saturation", Type.Float, i => i.Grade is { } g ? (float)g.Saturation : null),
        .. Emitter("Texture", Type.String), .. Emitter("Color", Type.ColorSequence), .. Emitter("Size", Type.NumberSequence),
        .. Emitter("Transparency", Type.NumberSequence), .. Emitter("Lifetime", Type.NumberRange), .. Emitter("Speed", Type.NumberRange),
        .. Emitter("Rate", Type.Float), .. Emitter("SpreadAngle", Type.Vector2), .. Emitter("Acceleration", Type.Vector3),
        .. Emitter("LightEmission", Type.Float), .. Emitter("LightInfluence", Type.Float), .. Emitter("EmissionDirection", Type.Enum),
        .. Emitter("Orientation", Type.Enum), .. Emitter("Squash", Type.NumberSequence),
        new("Name", Type.String, i => Utf8(NameFilter.Clean(i.Name))),
        new("AttributesSerialize", Type.String,
            i => i.Attributes.Count > 0 ? RobloxModelWriter.SerializeAttributes(i.Attributes) : null, Array.Empty<byte>()),
        new("Value", Type.String, i => i.Value is { } value ? Utf8(value) : null),
        new("RunContext", Type.Enum, i => i.Source is null ? null : 0u),
        new("Source", Type.String, i => i.Source is { } source ? Utf8(source) : null, Array.Empty<byte>()),
        new("Anchored", Type.Bool, i => i.Part is null ? null : i.Anchored),
        new("shape", Type.Enum, i => i.Part is null || i.Shape is not { } shape ? null : (uint)shape, 1u),
        new("CanCollide", Type.Bool, i => i.Part is null ? null : i.CanCollide),
        new("CastShadow", Type.Bool, i => i.Part is null ? null : false),
        new("Transparency", Type.Float, i => i.Part is null ? null : (float)i.Transparency),
        new("Material", Type.Enum, i => i.Neon ? 288u : null, 256u),
        new("TopSurface", Type.Enum, i => i.Part is null ? null : 0u),
        new("BottomSurface", Type.Enum, i => i.Part is null ? null : 0u),
        new("Color3uint8", Type.Color3uint8, i => i.Part is null ? null : i.Color),
        new("CFrame", Type.CFrame, i => i.Part),
        new("Velocity", Type.Vector3, i => i.Part is null ? null : i.Velocity, default(Vec3)),
        new("size", Type.Vector3, i => i.Part?.Size),
        new("Brightness", Type.Float, i => i.Light is { } l ? (float)l.Brightness : null),
        new("Range", Type.Float, i => i.Light is { } l ? (float)l.Range : null),
        new("Shadows", Type.Bool, i => i.Light is null ? null : false),
        new("Color", Type.Color3, i => i.Light is { } l ? new Vec3(l.Color.R / 255.0, l.Color.G / 255.0, l.Color.B / 255.0) : null),
        new("Angle", Type.Float, i => i.Light?.Angle is { } angle ? (float)angle : null),
        new("Face", Type.Enum, i => i.Light?.Angle is null ? null : 5u),
    ];

    private static Property[] Emitter(string name, Type type) =>
    [
        new(name, type, i => i.Particles is not { } p ? null : ParticleExport.Properties(p)[name] switch
        {
            string text => Utf8(text),
            double number => (float)number,
            var value => value,
        }),
    ];

    public static void Write(Stream stream, RobloxInstance root) => Write(stream, [root], services: false, lighting: null);

    /// <summary>Writes a place file (.rbxl): the model in Workspace, and Lighting already set up to match the map.</summary>
    public static void WritePlace(Stream stream, RobloxInstance model, RobloxLighting? lighting = null)
    {
        var workspace = new RobloxInstance("Workspace", "Workspace");
        workspace.Children.Add(model);
        var sky = new RobloxInstance("Lighting", "Lighting");
        if (lighting != null) sky.Children.Add(LightingExport.Grade(lighting.Punch));
        Write(stream, lighting is null ? [workspace] : [workspace, sky], services: true, lighting);
    }

    private static void Write(Stream stream, RobloxInstance[] roots, bool services, RobloxLighting? lighting)
    {
        // Referents are positions in this list; parents come before their children.
        var instances = new List<RobloxInstance>();
        var parents = new List<int>();
        var childrenFirst = new List<int>();
        void Add(RobloxInstance instance, int parent)
        {
            var referent = instances.Count;
            instances.Add(instance);
            parents.Add(parent);
            foreach (var child in instance.Children) Add(child, referent);
            childrenFirst.Add(referent);
        }
        foreach (var root in roots) Add(root, -1);
        var classes = Enumerable.Range(0, instances.Count).GroupBy(i => instances[i].ClassName, StringComparer.Ordinal).ToList();

        var file = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        file.Write("<roblox!"u8);
        file.Write([0x89, 0xFF, 0x0D, 0x0A, 0x1A, 0x0A]);
        file.Write((ushort)0);
        file.Write(classes.Count);
        file.Write(instances.Count);
        file.Write(0L);

        for (var id = 0; id < classes.Count; id++)
            Chunk(file, "INST", data =>
            {
                data.Write(id);
                String(data, Utf8(classes[id].Key));
                var service = services && classes[id].All(i => parents[i] == -1);
                data.Write(service);
                data.Write(classes[id].Count());
                Referents(data, [.. classes[id]]);
                if (service) foreach (var _ in classes[id]) data.Write((byte)1);
            });

        for (var id = 0; id < classes.Count; id++)
        {
            var members = classes[id].Select(i => instances[i]).ToList();
            foreach (var property in Properties)
            {
                var values = members.Select(property.Get).ToList();
                if (values.All(v => v is null)) continue;
                Chunk(file, "PROP", data =>
                {
                    data.Write(id);
                    String(data, Utf8(property.Name));
                    data.Write((byte)property.Type);
                    Values(data, property.Type, [.. values.Select(v => v ?? property.Default
                        ?? throw new InvalidOperationException($"{property.Name} is missing on a {members[0].ClassName}."))]);
                });
            }
        }

        var lightingClass = classes.FindIndex(c => c.Key == "Lighting");
        if (lighting != null && lightingClass >= 0)
            foreach (var (name, type, value) in Settings(lighting))
                Chunk(file, "PROP", data =>
                {
                    data.Write(lightingClass);
                    String(data, Utf8(name));
                    data.Write((byte)type);
                    Values(data, type, [value]);
                });

        Chunk(file, "PRNT", data =>
        {
            data.Write((byte)0);
            data.Write(instances.Count);
            Referents(data, childrenFirst);
            Referents(data, [.. childrenFirst.Select(i => parents[i])]);
        });
        Chunk(file, "END\0", data => data.Write("</roblox>"u8));
        file.Flush();
    }

    // The same values LightingScript sets when the map runs, so the place looks right while editing too.
    private static IEnumerable<(string, Type, object)> Settings(RobloxLighting l)
    {
        static Vec3 Rgb((int R, int G, int B) c) => new(c.R / 255.0, c.G / 255.0, c.B / 255.0);
        // ClockTime is not saved in files; TimeOfDay is.
        var time = TimeSpan.FromSeconds(Math.Round(l.ClockTime * 3600) % 86400).ToString(@"hh\:mm\:ss");
        return
        [
            ("Ambient", Type.Color3, Rgb(l.Ambient)), ("OutdoorAmbient", Type.Color3, Rgb(l.OutdoorAmbient ?? l.Ambient)),
            ("Brightness", Type.Float, (float)l.Brightness), ("ColorShift_Top", Type.Color3, Rgb(l.SunColor)),
            ("ColorShift_Bottom", Type.Color3, default(Vec3)), ("EnvironmentDiffuseScale", Type.Float, (float)l.Diffuse),
            ("EnvironmentSpecularScale", Type.Float, (float)l.Specular), ("ExposureCompensation", Type.Float, (float)l.Exposure), ("GlobalShadows", Type.Bool, l.Shadows),
            ("TimeOfDay", Type.String, Utf8(time)), ("GeographicLatitude", Type.Float, (float)l.GeographicLatitude),
            ("FogColor", Type.Color3, Rgb(l.FogColor)), ("FogStart", Type.Float, (float)l.FogStart), ("FogEnd", Type.Float, (float)l.FogEnd),
            // ShadowMap: hundreds of lamps cost much less than with Future.
            ("Technology", Type.Enum, 3u),
        ];
    }

    private static void Chunk(BinaryWriter file, string name, Action<BinaryWriter> content)
    {
        var buffer = new MemoryStream();
        var data = new BinaryWriter(buffer);
        content(data);
        data.Flush();
        file.Write(Utf8(name));
        file.Write(0); // compressed length: stored as is
        file.Write((int)buffer.Length);
        file.Write(0);
        file.Write(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static void Values(BinaryWriter data, Type type, object[] values)
    {
        switch (type)
        {
            case Type.String:
                foreach (byte[] value in values) String(data, value);
                break;
            case Type.Bool:
                foreach (bool value in values) data.Write(value);
                break;
            case Type.Float:
                Floats(data, values.Cast<float>());
                break;
            case Type.Color3:
            case Type.Vector3:
                Vectors(data, [.. values.Cast<Vec3>()]);
                break;
            case Type.CFrame:
                foreach (RobloxPart part in values)
                {
                    data.Write((byte)0);
                    Vec3 x = part.X, y = part.Y, z = part.Z;
                    foreach (var r in (double[])[x.X, y.X, z.X, x.Y, y.Y, z.Y, x.Z, y.Z, z.Z]) data.Write((float)r);
                }
                Vectors(data, [.. values.Cast<RobloxPart>().Select(p => p.Position)]);
                break;
            case Type.Enum:
                Interleaved(data, [.. values.Cast<uint>()]);
                break;
            case Type.Vector2:
                Floats(data, values.Cast<Vector2>().Select(v => (float)v.X));
                Floats(data, values.Cast<Vector2>().Select(v => (float)v.Y));
                break;
            case Type.NumberRange:
                foreach (NumberRange range in values)
                {
                    data.Write((float)range.Min);
                    data.Write((float)range.Max);
                }
                break;
            case Type.NumberSequence:
                foreach (NumberSequence sequence in values)
                {
                    data.Write(sequence.Points.Length);
                    foreach (var (time, value) in sequence.Points)
                        foreach (var v in (double[])[time, value, 0]) data.Write((float)v);
                }
                break;
            case Type.ColorSequence:
                foreach (ColorSequence sequence in values)
                {
                    var (r, g, blue) = sequence.Color;
                    data.Write(2);
                    foreach (var time in (double[])[0, 1])
                        foreach (var v in (double[])[time, r / 255.0, g / 255.0, blue / 255.0, 0]) data.Write((float)v);
                }
                break;
            case Type.Color3uint8:
                var colors = values.Cast<(byte R, byte G, byte B)>().ToList();
                foreach (var c in colors) data.Write(c.R);
                foreach (var c in colors) data.Write(c.G);
                foreach (var c in colors) data.Write(c.B);
                break;
        }
    }

    private static void Vectors(BinaryWriter data, Vec3[] values)
    {
        Floats(data, values.Select(v => (float)v.X));
        Floats(data, values.Select(v => (float)v.Y));
        Floats(data, values.Select(v => (float)v.Z));
    }

    // Roblox moves the sign bit to the bottom.
    private static void Floats(BinaryWriter data, IEnumerable<float> values) =>
        Interleaved(data, [.. values.Select(v => uint.RotateLeft(BitConverter.SingleToUInt32Bits(v), 1))]);

    // Each referent is stored as the zigzag difference from the one before it.
    private static void Referents(BinaryWriter data, IReadOnlyList<int> values)
    {
        var encoded = new uint[values.Count];
        for (int i = 0, previous = 0; i < values.Count; previous = values[i++])
        {
            var delta = values[i] - previous;
            encoded[i] = (uint)((delta << 1) ^ (delta >> 31));
        }
        Interleaved(data, encoded);
    }

    /// <summary>Big-endian, all the first bytes, then all the second bytes, and so on.</summary>
    private static void Interleaved(BinaryWriter data, uint[] values)
    {
        var bytes = new byte[values.Length * 4];
        Span<byte> one = stackalloc byte[4];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(one, values[i]);
            for (var b = 0; b < 4; b++) bytes[b * values.Length + i] = one[b];
        }
        data.Write(bytes);
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static void String(BinaryWriter data, byte[] value)
    {
        data.Write(value.Length);
        data.Write(value);
    }
}
