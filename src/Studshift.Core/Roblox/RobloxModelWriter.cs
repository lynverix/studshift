using System.Globalization;
using System.Text;
using System.Xml;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

public sealed class RobloxInstance(string className, string name)
{
    public string ClassName { get; } = className;
    public string Name { get; } = name;
    public RobloxPart? Part { get; set; }
    public Vec3? Velocity { get; init; }
    public RobloxLight? Light { get; init; }
    public RobloxParticles? Particles { get; init; }
    public (double Contrast, double Saturation)? Grade { get; init; }
    public string? Source { get; init; }
    /// <summary>What a StringValue holds.</summary>
    public string? Value { get; init; }
    public bool Anchored { get; init; } = true;
    public int? Shape { get; init; }
    public bool CanCollide { get; init; } = true;
    public double Transparency { get; init; }
    public bool Neon { get; init; }
    public (byte R, byte G, byte B) Color { get; init; } = (163, 162, 165);
    public List<KeyValuePair<string, string>> Attributes { get; } = [];
    public List<RobloxInstance> Children { get; } = [];
}

/// <summary>Writes Roblox XML model files (.rbxmx). The only script is the lighting script (<see cref="LightingExport"/>).</summary>
public static class RobloxModelWriter
{
    public static void Write(Stream stream, RobloxInstance root)
    {
        using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) });
        xml.WriteStartElement("roblox");
        xml.WriteAttributeString("version", "4");
        var referent = 0;
        WriteItem(xml, root, ref referent);
        xml.WriteEndElement();
    }

    private static void WriteItem(XmlWriter xml, RobloxInstance instance, ref int referent)
    {
        xml.WriteStartElement("Item");
        xml.WriteAttributeString("class", instance.ClassName);
        xml.WriteAttributeString("referent", $"RBX{referent++}");
        xml.WriteStartElement("Properties");
        Property(xml, "string", "Name", NameFilter.Clean(Sanitize(instance.Name)));
        if (instance.Attributes.Count > 0)
            Property(xml, "BinaryString", "AttributesSerialize", Convert.ToBase64String(SerializeAttributes(instance.Attributes)));

        if (instance.Value is { } held) Property(xml, "string", "Value", Sanitize(held));
        if (instance.Source is { } source)
        {
            Property(xml, "token", "RunContext", "0");
            Property(xml, "ProtectedString", "Source", source);
        }

        if (instance.Part is { } part)
        {
            Property(xml, "bool", "Anchored", instance.Anchored ? "true" : "false");
            if (instance.Shape is { } shape) Property(xml, "token", "shape", shape.ToString());
            Property(xml, "bool", "CanCollide", instance.CanCollide ? "true" : "false");
            Property(xml, "bool", "CastShadow", "false");
            Property(xml, "float", "Transparency", Number(instance.Transparency));
            if (instance.Neon) Property(xml, "token", "Material", "288");
            Property(xml, "token", "TopSurface", "0");
            Property(xml, "token", "BottomSurface", "0");
            var (r, g, b) = instance.Color;
            Property(xml, "Color3uint8", "Color3uint8", (0xFF000000u | (uint)(r << 16) | (uint)(g << 8) | b).ToString());

            xml.WriteStartElement("CoordinateFrame");
            xml.WriteAttributeString("name", "CFrame");
            Vector(xml, part.Position);
            Vec3 x = part.X, y = part.Y, z = part.Z;
            double[] rotation = [x.X, y.X, z.X, x.Y, y.Y, z.Y, x.Z, y.Z, z.Z];
            for (var i = 0; i < 9; i++) xml.WriteElementString($"R{i / 3}{i % 3}", Number(rotation[i]));
            xml.WriteEndElement();

            if (instance.Velocity is { } velocity)
            {
                xml.WriteStartElement("Vector3");
                xml.WriteAttributeString("name", "Velocity");
                Vector(xml, velocity);
                xml.WriteEndElement();
            }

            xml.WriteStartElement("Vector3");
            xml.WriteAttributeString("name", "size");
            Vector(xml, part.Size);
            xml.WriteEndElement();
        }

        if (instance.Light is { } light)
        {
            Property(xml, "float", "Brightness", Number(light.Brightness));
            Property(xml, "float", "Range", Number(light.Range));
            Property(xml, "bool", "Shadows", "false");
            xml.WriteStartElement("Color3");
            xml.WriteAttributeString("name", "Color");
            xml.WriteElementString("R", Number(light.Color.R / 255.0));
            xml.WriteElementString("G", Number(light.Color.G / 255.0));
            xml.WriteElementString("B", Number(light.Color.B / 255.0));
            xml.WriteEndElement();
            if (light.Angle is { } angle)
            {
                Property(xml, "float", "Angle", Number(angle));
                Property(xml, "token", "Face", "5"); // Front
            }
        }

        if (instance.Grade is var (contrast, saturation))
        {
            Property(xml, "float", "Contrast", Number(contrast));
            Property(xml, "float", "Saturation", Number(saturation));
        }

        if (instance.Particles is { } particles)
            foreach (var (name, value) in ParticleExport.Properties(particles)) Particle(xml, name, value);

        xml.WriteEndElement();
        foreach (var child in instance.Children) WriteItem(xml, child, ref referent);
        xml.WriteEndElement();
    }

    private static void Particle(XmlWriter xml, string name, object value)
    {
        static string All(params double[] values) => string.Concat(values.Select(v => Number(v) + " "));
        switch (value)
        {
            case double number: Property(xml, "float", name, Number(number)); break;
            case uint token: Property(xml, "token", name, token.ToString()); break;
            case NumberRange range: Property(xml, "NumberRange", name, All(range.Min, range.Max)); break;
            case NumberSequence sequence:
                Property(xml, "NumberSequence", name, string.Concat(sequence.Points.Select(p => All(p.Time, p.Value, 0))));
                break;
            case ColorSequence { Color: var (r, g, b) }:
                Property(xml, "ColorSequence", name, All(0, r / 255.0, g / 255.0, b / 255.0, 0) + All(1, r / 255.0, g / 255.0, b / 255.0, 0));
                break;
            default:
                xml.WriteStartElement(value is string ? "Content" : value is Vector2 ? "Vector2" : "Vector3");
                xml.WriteAttributeString("name", name);
                if (value is string url) xml.WriteElementString("url", url);
                else if (value is Vector2 two)
                {
                    xml.WriteElementString("X", Number(two.X));
                    xml.WriteElementString("Y", Number(two.Y));
                }
                else Vector(xml, (Vec3)value);
                xml.WriteEndElement();
                break;
        }
    }

    private static void Vector(XmlWriter xml, Vec3 v)
    {
        xml.WriteElementString("X", Number(v.X));
        xml.WriteElementString("Y", Number(v.Y));
        xml.WriteElementString("Z", Number(v.Z));
    }

    private static string Number(double value) => ((float)value).ToString("R", CultureInfo.InvariantCulture);

    private static void Property(XmlWriter xml, string type, string name, string value)
    {
        xml.WriteStartElement(type);
        xml.WriteAttributeString("name", name);
        xml.WriteString(value);
        xml.WriteEndElement();
    }

    // Source strings can contain control characters (entity output separators) that XML rejects.
    private static string Sanitize(string value) => new([.. value.Select(c => c >= ' ' && c < '\uD800' ? c : ' ')]);

    /// <summary>Roblox attribute blob with string values only.</summary>
    public static byte[] SerializeAttributes(IReadOnlyList<KeyValuePair<string, string>> attributes)
    {
        var stream = new MemoryStream();
        var writer = new BinaryWriter(stream);
        var used = new HashSet<string>(StringComparer.Ordinal);
        writer.Write(attributes.Count);
        foreach (var (key, value) in attributes)
        {
            var clean = new string([.. NameFilter.Clean(key).Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '_')]);
            if (clean.Length > 90) clean = clean[..90];
            var name = clean;
            for (var n = 2; !used.Add(name); n++) name = $"{clean}_{n}";
            WriteString(writer, name);
            writer.Write((byte)0x02);
            WriteString(writer, NameFilter.Clean(value));
        }
        return stream.ToArray();
    }

    private static void WriteString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }
}
