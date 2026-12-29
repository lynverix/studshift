using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>A part as the converter made it. Values are in studs, in Roblox axes.</summary>
/// <param name="Source">The destination a spawn was made from, or the one a teleport leads to.</param>
/// <param name="Place">What a spawn belongs to, such as "stage 3".</param>
/// <param name="Beam">The colour of a glowing beam.</param>
/// <param name="Group">Shared by all parts of one map trigger.</param>
public sealed record SpecialPart(string Key, string Name, double[] Position, double[] Size, double[]? Velocity, bool CanCollide, double[][] Corners, RobloxLight? Light = null, RobloxParticles? Particles = null,
    string? Source = null, string? Place = null, string? Group = null, int[]? Beam = null);

/// <summary>What the user changed about one part; null keeps the converter's value.</summary>
public sealed record PartEdit(string? Name = null, double[]? Position = null, double[]? Size = null, double[]? Velocity = null, bool? CanCollide = null,
    double? Brightness = null, double? Range = null, string? Color = null,
    double? Rate = null, double? ParticleSize = null);

public sealed record Edits(Dictionary<string, PartEdit>? Parts = null, double LightBrightness = 1, double LightRange = 1, double ParticleAmount = 1, double Punch = 1, bool Scenery = true, bool TerrainWater = false,
    LightingEdit? Lighting = null, string? DisplayName = null, string? Creator = null);

public static class MapEdits
{
    /// <summary>For parts.json. A light's colour is a tuple, which is left out unless fields are included.</summary>
    public static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web) { IncludeFields = true };

    /// <summary>Applies <paramref name="edits"/> to the model and lists its parts as they were before.</summary>
    public static List<SpecialPart> Apply(RobloxInstance root, double scale, Edits edits)
    {
        var found = new List<SpecialPart>();
        Walk(root);
        return found;

        void Walk(RobloxInstance parent)
        {
            // A brush made of several parts keeps its attributes on the model around them.
            for (var i = 0; i < parent.Children.Count; i++)
            {
                var node = parent.Children[i];
                string? Said(string name) => node.Attributes.Concat(parent.Attributes).FirstOrDefault(a => a.Key == name).Value;
                if (node.Part is { } part)
                {
                    var lamp = node.Children.FindIndex(c => c.Light != null);
                    var light = lamp < 0 ? null : node.Children[lamp].Light;
                    // Keyed in Source units, so an edit survives a rebuild at another scale.
                    var at = part.Position * (1 / scale);
                    var key = FormattableString.Invariant($"{node.Name}@{Math.Round(at.X)},{Math.Round(at.Y)},{Math.Round(at.Z)}");
                    var spray = node.Children.FindIndex(c => c.Particles != null);
                    var particles = spray < 0 ? null : node.Children[spray].Particles;
                    found.Add(new(key, node.Name, Array(part.Position), Array(part.Size), node.Velocity is { } v ? Array(v) : null,
                        node.CanCollide, [.. part.Corners().Select(c => Array(c).Select(n => Math.Round(n, 2)).ToArray())], light, particles,
                        Said("Source_Destination") ?? Said("Source_target"), Said("Studshift_Place"), Said("Source_model") ?? Said("Source_hammerid") ?? Said("Source_id"),
                        node.Neon ? [node.Color.R, node.Color.G, node.Color.B] : null));
                    var edit = edits.Parts?.GetValueOrDefault(key);
                    if (light != null)
                    {
                        var child = node.Children[lamp];
                        node.Children[lamp] = Copy(child, child.Name, child.Part, child.Velocity, child.CanCollide, light with
                        {
                            Brightness = (edit?.Brightness ?? light.Brightness) * edits.LightBrightness,
                            Range = Math.Min(120, (edit?.Range ?? light.Range) * edits.LightRange),
                            Color = Rgb(edit?.Color) ?? light.Color,
                        });
                    }
                    if (particles != null)
                    {
                        var child = node.Children[spray];
                        var grow = edit?.ParticleSize ?? 1;
                        node.Children[spray] = Copy(child, child.Name, child.Part, child.Velocity, child.CanCollide, null, particles with
                        {
                            // The amount slider leaves sprite glows alone; their own strength is what changes them.
                            Rate = particles.Style == "halo" ? particles.Rate : Math.Clamp((edit?.Rate ?? particles.Rate) * edits.ParticleAmount, 0, 500),
                            Opacity = particles.Style == "halo" ? Math.Clamp(particles.Opacity * (edit?.Brightness ?? 1), 0, 1) : particles.Opacity,
                            StartSize = particles.StartSize * grow, EndSize = particles.EndSize * grow,
                            Color = Rgb(edit?.Color) ?? particles.Color,
                        });
                    }
                    if (edit != null)
                        parent.Children[i] = Copy(node, string.IsNullOrWhiteSpace(edit.Name) ? node.Name : edit.Name.Trim(),
                            part with { Position = Vector(edit.Position) ?? part.Position, Size = Vector(edit.Size) ?? part.Size },
                            Vector(edit.Velocity) ?? node.Velocity, edit.CanCollide ?? node.CanCollide, null);
                }
                Walk(parent.Children[i]);
            }
        }
    }

    internal static (byte, byte, byte)? Rgb(string? hex) =>
        hex is ['#', .. var digits] && digits.Length == 6 && int.TryParse(digits, System.Globalization.NumberStyles.HexNumber, null, out var n)
            ? ((byte)(n >> 16), (byte)(n >> 8), (byte)n) : null;

    private static double[] Array(Vec3 v) => [v.X, v.Y, v.Z];
    private static Vec3? Vector(double[]? v) => v is [var x, var y, var z] ? new Vec3(x, y, z) : null;

    private static RobloxInstance Copy(RobloxInstance from, string name, RobloxPart? part, Vec3? velocity, bool collide, RobloxLight? light, RobloxParticles? particles = null)
    {
        var copy = new RobloxInstance(from.ClassName, name)
        {
            Part = part, Velocity = velocity, CanCollide = collide, Light = light, Particles = particles, Source = from.Source, Anchored = from.Anchored,
            Value = from.Value, Shape = from.Shape, Transparency = from.Transparency, Neon = from.Neon, Color = from.Color,
        };
        copy.Attributes.AddRange(from.Attributes);
        copy.Children.AddRange(from.Children);
        return copy;
    }
}
