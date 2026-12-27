using System.Globalization;
using System.Text;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

public sealed record RobloxLighting(
    (int R, int G, int B) SunColor, (int R, int G, int B) Ambient, double Brightness,
    double ClockTime, double GeographicLatitude,
    (int R, int G, int B) FogColor, double FogStart, double FogEnd, double Punch = 1,
    (int R, int G, int B)? OutdoorAmbient = null, double Exposure = 0, double Diffuse = 0.4, double Specular = 0.2, bool Shadows = true, bool Baked = false);

/// <summary>What the user changed about Lighting; null keeps the map's value. Colours are "#rrggbb", distances studs.</summary>
public sealed record LightingEdit(string? Ambient = null, string? OutdoorAmbient = null, double? Brightness = null, string? SunColor = null,
    double? ClockTime = null, double? Latitude = null, double? Exposure = null, double? Diffuse = null, double? Specular = null, bool? Shadows = null,
    bool? Fog = null, string? FogColor = null, double? FogStart = null, double? FogEnd = null);

/// <summary>
/// The lighting script StrafesNET maps carry: it sets Lighting properties and moves its own children
/// (sky, effects) into Lighting. No gameplay. Only numbers taken from the map reach the source text.
/// </summary>
public static class LightingExport
{
    /// <summary>A line of LightingScript saying its values already suit CS:S lighting, so the Studio script keeps them.</summary>
    public const string BakedMark = "-- Studshift: CS:S lighting";

    private const double NoFog = 100000;

    /// <summary>The map's lighting as it will be set: flat white under CS:S lighting and without fog, then the user's changes.</summary>
    public static RobloxLighting Edited(RobloxLighting l, LightingEdit? e, bool baked)
    {
        // The meshes carry the map's own light, so Roblox must show them evenly and add none of its own.
        if (baked) l = l with { Ambient = (255, 255, 255), OutdoorAmbient = (255, 255, 255), Brightness = 0, Diffuse = 0, Specular = 0, Baked = true };
        e ??= new LightingEdit();
        static (int, int, int)? Colour(string? hex) => MapEdits.Rgb(hex) is var (r, g, b) ? (r, g, b) : null;
        static double Within(double? value, double otherwise, double low, double high) =>
            value is { } v && double.IsFinite(v) ? Math.Clamp(v, low, high) : otherwise;
        return l with
        {
            Ambient = Colour(e.Ambient) ?? l.Ambient,
            OutdoorAmbient = Colour(e.OutdoorAmbient) ?? l.OutdoorAmbient,
            Brightness = Within(e.Brightness, l.Brightness, 0, 10),
            SunColor = Colour(e.SunColor) ?? l.SunColor,
            ClockTime = Within(e.ClockTime, l.ClockTime, 0, 24),
            GeographicLatitude = Within(e.Latitude, l.GeographicLatitude, -90, 90),
            Exposure = Within(e.Exposure, l.Exposure, -5, 5),
            Diffuse = Within(e.Diffuse, l.Diffuse, 0, 1),
            Specular = Within(e.Specular, l.Specular, 0, 1),
            Shadows = e.Shadows ?? l.Shadows,
            FogColor = Colour(e.FogColor) ?? l.FogColor,
            FogStart = e.Fog != true ? NoFog : Within(e.FogStart, l.FogStart, 0, NoFog),
            FogEnd = e.Fog != true ? NoFog : Within(e.FogEnd, l.FogEnd, 0, NoFog),
        };
    }

    public static RobloxLighting Read(MapModel map, CoordinateTransform transform)
    {
        var sun = map.Entities.FirstOrDefault(e => e.ClassName.Equals("light_environment", StringComparison.OrdinalIgnoreCase));
        var fog = map.Entities.FirstOrDefault(e => e.ClassName.Equals("env_fog_controller", StringComparison.OrdinalIgnoreCase)
            && e.Get("fogenable") == "1");

        // Source light direction: yaw from "angles", pitch from "pitch" (negative points down).
        var angles = Numbers(sun?.Get("angles"));
        var pitch = Radians(Number(sun?.Get("pitch")) ?? (angles.Length == 3 ? angles[0] : -60));
        var yaw = Radians(angles.Length == 3 ? angles[1] : 0);
        // Towards the sun, in Roblox axes (x, z, -y).
        double x = -Math.Cos(pitch) * Math.Cos(yaw), y = -Math.Sin(pitch), z = Math.Cos(pitch) * Math.Sin(yaw);

        // Inverse of Lighting:GetSunDirection.
        var latitude = Math.Asin(Math.Clamp(z, -1, 1)) * 180 / Math.PI + 23.5;
        var clock = ((Math.Abs(x) < 1e-9 && Math.Abs(y) < 1e-9 ? 90 : Math.Atan2(y, x) * 180 / Math.PI) / 15 + 6 + 24) % 24;

        var light = Numbers(sun?.Get("_light"));
        var ambient = Numbers(sun?.Get("_ambient"));
        // Source fog can stop short of hiding anything (fogmaxdensity). Roblox fog always ends solid, so the end is
        // moved out until it is only that dense where the map's fog ended.
        double start = Math.Max(0, (Number(fog?.Get("fogstart")) ?? 0) * transform.Scale), most = Math.Clamp(Number(fog?.Get("fogmaxdensity")) ?? 1, 0, 1);
        var reach = Number(fog?.Get("fogend")) is { } end and > 0 && most > 0 ? Math.Min(NoFog - 1, start + (end * transform.Scale - start) / most) : NoFog;

        return new RobloxLighting(
            light.Length >= 3 ? Color(light) : (255, 255, 255),
            ambient.Length >= 4 ? Ambient(ambient) : (70, 70, 70),
            // Heuristic: Source brightness has no Roblox equivalent.
            light.Length >= 4 ? Math.Clamp(light[3] / 100, 1, 3) : 2,
            clock, latitude,
            Numbers(fog?.Get("fogcolor")) is { Length: >= 3 } color ? Color(color) : (192, 192, 192),
            start, reach);
    }

    public static RobloxInstance Script(RobloxLighting l)
    {
        static string N(double value) => Math.Round(value, 4).ToString(CultureInfo.InvariantCulture);
        static string C((int R, int G, int B) c) => $"Color3.fromRGB({c.R}, {c.G}, {c.B})";
        var source = new StringBuilder("local l = game:GetService(\"Lighting\")\n\n");
        if (l.Baked) source.Append(BakedMark + "\n");
        foreach (var (property, value) in new[]
        {
            ("Ambient", C(l.Ambient)), ("Brightness", N(l.Brightness)),
            ("ColorShift_Bottom", C((0, 0, 0))), ("ColorShift_Top", C(l.SunColor)),
            ("EnvironmentDiffuseScale", N(l.Diffuse)), ("EnvironmentSpecularScale", N(l.Specular)), ("GlobalShadows", l.Shadows ? "true" : "false"),
            ("OutdoorAmbient", C(l.OutdoorAmbient ?? l.Ambient)), ("ClockTime", N(l.ClockTime)), ("GeographicLatitude", N(l.GeographicLatitude)),
            ("ExposureCompensation", N(l.Exposure)), ("FogColor", C(l.FogColor)), ("FogEnd", N(l.FogEnd)), ("FogStart", N(l.FogStart)),
        })
            source.Append($"l.{property} = {value}\n");
        source.Append("\n-- Lighting children\nfor _, child in script:GetChildren() do\n\tlocal old = l:FindFirstChild(child.Name)\n\tif old then old:Destroy() end\n\tchild.Parent = l\nend\n");
        var script = new RobloxInstance("Script", "LightingScript") { Source = source.ToString() };
        script.Children.Add(Grade(l.Punch));
        return script;
    }

    /// <summary>Roblox shows textures flatter and paler than CS:S; this puts back contrast and colour.</summary>
    public static RobloxInstance Grade(double punch) => new("ColorCorrectionEffect", "StudshiftColor")
    {
        Grade = (Math.Round(0.15 * punch, 3), Math.Round(0.25 * punch, 3)),
    };

    // Source gamma: linear = (color/255)^2.2 * brightness/255, converted back to a display colour.
    private static (int, int, int) Ambient(double[] v)
    {
        var scale = Math.Pow(Math.Max(0, v[3]) / 255, 1 / 2.2);
        int Channel(double c) => (int)Math.Clamp(Math.Round(c * scale), 70, 255);
        return (Channel(v[0]), Channel(v[1]), Channel(v[2]));
    }

    private static (int, int, int) Color(double[] v) =>
        ((int)Math.Clamp(v[0], 0, 255), (int)Math.Clamp(v[1], 0, 255), (int)Math.Clamp(v[2], 0, 255));

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;

    /// <summary>All the numbers of a space separated value, or none if any part is not a number.</summary>
    private static double[] Numbers(string? text)
    {
        var parts = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Number).ToList();
        return parts.All(p => p.HasValue) ? [.. parts.Select(p => p!.Value)] : [];
    }
}
