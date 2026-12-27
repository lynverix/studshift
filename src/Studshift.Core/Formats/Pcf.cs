using System.Buffers.Binary;
using System.Text;

namespace Studshift.Core.Formats;

/// <summary>One thing in a particle file: its kind, name and values. Lists of other elements hold their numbers.</summary>
public sealed record PcfElement(string Type, string Name, Dictionary<string, object> Values)
{
    public double Number(string key, double fallback) => Values.GetValueOrDefault(key) switch { double d when double.IsFinite(d) => d, int i => i, _ => fallback };
    public double[]? Numbers(string key, int count) => Values.GetValueOrDefault(key) is double[] v && v.Length == count && v.All(double.IsFinite) ? v : null;
    public string? Text(string key) => Values.GetValueOrDefault(key) as string;
}

/// <summary>A Source particle file (.pcf): a binary DMX file, versions 2 to 5, listing particle systems.</summary>
public sealed class Pcf
{
    public IReadOnlyList<PcfElement> Elements { get; }

    private readonly byte[] _data;
    private int _at;

    public static Pcf Parse(byte[] data)
    {
        try { return new Pcf(data); }
        catch (ArgumentOutOfRangeException) { throw new InvalidDataException("Particle file is truncated."); }
    }

    private Pcf(byte[] data)
    {
        _data = data;
        var version = Text().Split("encoding binary ") is [_, var rest] && int.TryParse(rest.Split(' ')[0], out var v) ? v : 0;
        if (version is < 2 or > 5) throw new InvalidDataException("Not a particle file that can be read.");
        var strings = new string[Count(version >= 4 ? Int() : Short())];
        for (var i = 0; i < strings.Length; i++) strings[i] = Text();

        var elements = new PcfElement[Count(Int())];
        for (var i = 0; i < elements.Length; i++)
        {
            var (type, name) = (Shared(), version >= 4 ? Shared() : Text());
            Take(16);
            elements[i] = new PcfElement(type, name, new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase));
        }
        foreach (var element in elements)
            for (var left = Count(Int()); left > 0; left--)
            {
                var (key, kind) = (Shared(), (int)Take(1)[0]);
                if (kind <= 14) element.Values[key] = Value(kind, false);
                else
                {
                    var values = new object[Count(Int())];
                    for (var i = 0; i < values.Length; i++) values[i] = Value(kind - 14, true);
                    element.Values[key] = values;
                }
            }
        Elements = elements;

        string Shared()
        {
            var index = version >= 5 ? Int() : Short();
            return index >= 0 && index < strings.Length ? strings[index] : throw new InvalidDataException("Particle file names a missing string.");
        }

        object Value(int kind, bool listed) => kind switch
        {
            1 or 2 => Int(),
            3 => (double)Float(),
            4 => Take(1)[0] != 0 ? 1 : 0,
            5 => version >= 4 && !listed ? Shared() : Text(),
            6 => Take(Count(Int())).Length,
            7 => Int() / 10000.0,
            8 => Take(4).ToArray().Select(b => (double)b).ToArray(),
            9 => Floats(2),
            10 or 12 => Floats(3),
            11 or 13 => Floats(4),
            14 => Floats(16),
            _ => throw new InvalidDataException($"Particle file has a value of unknown kind {kind}."),
        };
    }

    /// <summary>A particle system by name, and every system it starts along with itself.</summary>
    public List<PcfElement> System(string name)
    {
        var found = new List<PcfElement>();
        if (Elements.FirstOrDefault(e => e.Type == "DmeParticleSystemDefinition" && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } root) Add(root);
        return found;

        void Add(PcfElement system)
        {
            if (found.Any(f => ReferenceEquals(f, system))) return;
            found.Add(system);
            foreach (var child in List(system, "children"))
                if (child.Values.GetValueOrDefault("child") is int at && at >= 0 && at < Elements.Count) Add(Elements[at]);
        }
    }

    public IEnumerable<PcfElement> List(PcfElement system, string key) => system.Values.GetValueOrDefault(key) is object[] list
        ? list.OfType<int>().Where(i => i >= 0 && i < Elements.Count).Select(i => Elements[i]) : [];

    private ReadOnlySpan<byte> Take(int count)
    {
        var span = _data.AsSpan(_at, count);
        _at += count;
        return span;
    }

    private int Count(int count) => count >= 0 && count <= _data.Length ? count : throw new InvalidDataException("Particle file has an impossible count.");
    private int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
    private int Short() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
    private float Float() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));

    private double[] Floats(int count)
    {
        var values = new double[count];
        for (var i = 0; i < count; i++) values[i] = Float();
        return values;
    }

    private string Text()
    {
        var length = _data.AsSpan(_at).IndexOf((byte)0);
        if (length < 0) throw new InvalidDataException("Particle file is truncated.");
        var text = Encoding.UTF8.GetString(Take(length));
        _at++;
        return text;
    }
}
