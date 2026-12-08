using System.Drawing;
using System.Text.Json;
using OddSnap.Capture;
using OddSnap.Models;
using Xunit;

namespace OddSnap.Tests;

public sealed class RotationTests
{
    [Fact]
    public void QuarterTurnSwapsWidthAndHeightAroundTheMiddle()
    {
        var bounds = RegionOverlayForm.TurnedBounds(new Rectangle(10, 20, 40, 20), 90f);
        Assert.Equal(new Rectangle(20, 10, 20, 40), bounds);
    }

    [Fact]
    public void TurningBackReturnsThePoint()
    {
        var center = new PointF(50, 50);
        var turned = RegionOverlayForm.Turn(new PointF(80, 60), center, 37f);
        var back = RegionOverlayForm.Turn(turned, center, -37f);
        Assert.Equal(80f, back.X, 3);
        Assert.Equal(60f, back.Y, 3);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(370f, 10f)]
    [InlineData(190f, -170f)]
    [InlineData(-180f, 180f)]
    [InlineData(-360f, 0f)]
    public void AnglesStayBetweenMinusAndPlusHalfATurn(float degrees, float expected)
    {
        Assert.Equal(expected, RegionOverlayForm.NormalizeDegrees(degrees), 3);
    }

    [Fact]
    public void RotationIsSavedWithTheDrawing()
    {
        Annotation shape = new RectShapeAnnotation(new Rectangle(1, 2, 30, 40), Color.Red) { Rotation = 45f };
        var json = JsonSerializer.Serialize(shape);
        var back = JsonSerializer.Deserialize<Annotation>(json);
        Assert.Equal(45f, back!.Rotation);
    }
}
