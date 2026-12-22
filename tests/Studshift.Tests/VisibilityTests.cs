using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class VisibilityTests
{
    private static double Transparency(string material, int contents, string? className, bool showHidden)
    {
        var cube = Core.Formats.Vmf.Parse(Fixtures.CubeVmf(material), "c").Brushes[0];
        var map = new MapModel { Name = "m" };
        map.Brushes.Add(cube with
        {
            Contents = contents,
            Entity = className is null ? null : new MapEntity([KeyValuePair.Create("classname", className)]),
        });
        var (root, _) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16), showHidden: showHidden);
        return Assert.Single(Assert.Single(root.Children, f => f.ClassName == "Folder" && f.Name != "Entities").Children).Transparency;
    }

    [Theory]
    [InlineData("TOOLS/TOOLSPLAYERCLIP", Contents.PlayerClip, null)]
    [InlineData("tools/toolstrigger", Contents.Solid, "trigger_multiple")]
    [InlineData("tools/toolsnodraw", Contents.Solid, null)]
    [InlineData("tools/toolsinvisible", Contents.Solid, null)]
    [InlineData("fog/volume", 0, "func_dustmotes")]
    [InlineData("fog/volume", 0, "func_precipitation")]
    public void WhatTheGameDoesNotDrawIsInvisibleUnlessRequested(string material, int contents, string? className)
    {
        Assert.Equal(1, Transparency(material, contents, className, showHidden: false));
        Assert.True(Transparency(material, contents, className, showHidden: true) < 1);
    }

    [Theory]
    [InlineData("wood/wall", Contents.Solid, null, 0)]
    [InlineData("water/blue", Contents.Water, null, 0.5)]
    [InlineData("wood/wall", Contents.Solid, "func_illusionary", 0.5)]
    public void DrawnBrushesStayVisible(string material, int contents, string? className, double expected) =>
        Assert.Equal(expected, Transparency(material, contents, className, showHidden: false));
}
