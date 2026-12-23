using System.Text.RegularExpressions;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>A gameplay part as the converter made it. Values are in studs, in Roblox axes.</summary>
public sealed record SpecialPart(string Key, string Name, double[] Position, double[] Size, double[]? Velocity, bool CanCollide, double[][] Corners);

/// <summary>What the user changed about one part; null keeps the converter's value.</summary>
public sealed record PartEdit(string? Name = null, double[]? Position = null, double[]? Size = null, double[]? Velocity = null, bool? CanCollide = null);

public sealed record Edits(Dictionary<string, PartEdit>? Parts = null, double LightBrightness = 1, double LightRange = 1);

public static partial class MapEdits
{
    [GeneratedRegex(@"^(Map(Start|Finish)|Bonus\d+(Start|Finish)|Spawn\d+|(Force)?Trigger\d+|Teleport\d+|Booster|Accelerator|SetVelocity|Platform)$")]
    private static partial Regex Special();

    /// <summary>Applies <paramref name="edits"/> to the model and lists its gameplay parts as they were before.</summary>
    public static List<SpecialPart> Apply(RobloxInstance root, double scale, Edits edits)
    {
        var found = new List<SpecialPart>();
        Walk(root);
        return found;

        void Walk(RobloxInstance parent)
        {
            for (var i = 0; i < parent.Children.Count; i++)
            {
                var node = parent.Children[i];
                Walk(node);
                if (node.Light is { } light)
                    parent.Children[i] = Copy(node, node.Name, node.Part, node.Velocity, node.CanCollide,
                        light with { Brightness = light.Brightness * edits.LightBrightness, Range = Math.Min(60, light.Range * edits.LightRange) });
                else if (node.Part is { } part && Special().IsMatch(node.Name))
                {
                    // Keyed in Source units, so an edit survives a rebuild at another scale.
                    var at = part.Position * (1 / scale);
                    var key = FormattableString.Invariant($"{node.Name}@{Math.Round(at.X)},{Math.Round(at.Y)},{Math.Round(at.Z)}");
                    found.Add(new(key, node.Name, Array(part.Position), Array(part.Size), node.Velocity is { } v ? Array(v) : null,
                        node.CanCollide, [.. part.Corners().Select(Array)]));
                    if (edits.Parts?.GetValueOrDefault(key) is not { } edit) continue;
                    parent.Children[i] = Copy(node, string.IsNullOrWhiteSpace(edit.Name) ? node.Name : edit.Name.Trim(),
                        part with { Position = Vector(edit.Position) ?? part.Position, Size = Vector(edit.Size) ?? part.Size },
                        Vector(edit.Velocity) ?? node.Velocity, edit.CanCollide ?? node.CanCollide, null);
                }
            }
        }
    }

    private static double[] Array(Vec3 v) => [v.X, v.Y, v.Z];
    private static Vec3? Vector(double[]? v) => v is [var x, var y, var z] ? new Vec3(x, y, z) : null;

    private static RobloxInstance Copy(RobloxInstance from, string name, RobloxPart? part, Vec3? velocity, bool collide, RobloxLight? light)
    {
        var copy = new RobloxInstance(from.ClassName, name)
        {
            Part = part, Velocity = velocity, CanCollide = collide, Light = light, Source = from.Source, Anchored = from.Anchored,
            Shape = from.Shape, Transparency = from.Transparency, Color = from.Color,
        };
        copy.Attributes.AddRange(from.Attributes);
        copy.Children.AddRange(from.Children);
        return copy;
    }
}
