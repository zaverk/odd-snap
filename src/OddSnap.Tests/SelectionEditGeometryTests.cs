using System.Drawing;
using OddSnap.Helpers;
using Xunit;

namespace OddSnap.Tests;

public class SelectionEditGeometryTests
{
    private static readonly Rectangle Screen = new(0, 0, 1920, 1080);
    private static readonly Rectangle Selection = new(100, 200, 400, 300); // right edge x=499, bottom y=499

    [Theory]
    [InlineData(100, 200, SelectionEditGeometry.TopLeft)]
    [InlineData(499, 200, SelectionEditGeometry.TopRight)]
    [InlineData(499, 499, SelectionEditGeometry.BottomRight)]
    [InlineData(100, 499, SelectionEditGeometry.BottomLeft)]
    [InlineData(300, 203, SelectionEditGeometry.Top)]
    [InlineData(150, 497, SelectionEditGeometry.Bottom)]
    [InlineData(96, 400, SelectionEditGeometry.Left)]
    [InlineData(503, 260, SelectionEditGeometry.Right)]
    [InlineData(300, 350, SelectionEditGeometry.Move)]
    [InlineData(700, 700, SelectionEditGeometry.None)]
    [InlineData(300, 180, SelectionEditGeometry.None)]
    public void HitTest_FindsCornersEdgesAndInside(int x, int y, int expected)
    {
        Assert.Equal(expected, SelectionEditGeometry.HitTest(Selection, new Point(x, y), tolerance: 6, allowMove: true));
    }

    [Fact]
    public void HitTest_WithoutMove_InsideIsNone()
    {
        Assert.Equal(SelectionEditGeometry.None,
            SelectionEditGeometry.HitTest(Selection, new Point(300, 350), tolerance: 6, allowMove: false));
    }

    [Fact]
    public void HitTest_TinySelection_PrefersTheCloserEdge()
    {
        var tiny = new Rectangle(100, 100, 6, 6); // right edge x=105
        Assert.Equal(SelectionEditGeometry.TopRight,
            SelectionEditGeometry.HitTest(tiny, new Point(105, 100), tolerance: 6, allowMove: true));
        Assert.Equal(SelectionEditGeometry.TopLeft,
            SelectionEditGeometry.HitTest(tiny, new Point(101, 100), tolerance: 6, allowMove: true));
    }

    [Fact]
    public void HitTestHandles_OnlyHandlesCount()
    {
        // Middle of the top edge has a handle...
        Assert.Equal(SelectionEditGeometry.Top,
            SelectionEditGeometry.HitTestHandles(Selection, new Point(300, 201), tolerance: 6));
        // ...but the rest of the edge and the inside do not.
        Assert.Equal(SelectionEditGeometry.None,
            SelectionEditGeometry.HitTestHandles(Selection, new Point(150, 200), tolerance: 6));
        Assert.Equal(SelectionEditGeometry.None,
            SelectionEditGeometry.HitTestHandles(Selection, new Point(300, 350), tolerance: 6));
    }

    [Fact]
    public void Adjust_Move_KeepsSizeAndStaysInBounds()
    {
        var moved = SelectionEditGeometry.Adjust(Selection, SelectionEditGeometry.Move, 50, -20, Screen);
        Assert.Equal(new Rectangle(150, 180, 400, 300), moved);

        var clamped = SelectionEditGeometry.Adjust(Selection, SelectionEditGeometry.Move, 5000, 5000, Screen);
        Assert.Equal(new Rectangle(1520, 780, 400, 300), clamped);
    }

    [Fact]
    public void Adjust_ResizeCornerAndEdges()
    {
        Assert.Equal(Rectangle.FromLTRB(110, 220, 500, 500),
            SelectionEditGeometry.Adjust(Selection, SelectionEditGeometry.TopLeft, 10, 20, Screen));
        Assert.Equal(Rectangle.FromLTRB(100, 200, 560, 500),
            SelectionEditGeometry.Adjust(Selection, SelectionEditGeometry.Right, 60, 999, Screen));
        Assert.Equal(Rectangle.FromLTRB(100, 200, 500, 450),
            SelectionEditGeometry.Adjust(Selection, SelectionEditGeometry.Bottom, 999, -50, Screen));
    }

    [Fact]
    public void Adjust_DraggingPastTheOppositeEdge_Flips()
    {
        // Left edge dragged 500px right: past the right edge at 500.
        var flipped = SelectionEditGeometry.Adjust(Selection, SelectionEditGeometry.Left, 500, 0, Screen);
        Assert.Equal(Rectangle.FromLTRB(500, 200, 600, 500), flipped);
    }

    [Fact]
    public void Adjust_NeverBelowMinSizeOrOutsideBounds()
    {
        var collapsed = SelectionEditGeometry.Adjust(Selection, SelectionEditGeometry.Right, -400, 0, Screen);
        Assert.Equal(SelectionEditGeometry.MinSize, collapsed.Width);

        var clipped = SelectionEditGeometry.Adjust(Selection, SelectionEditGeometry.TopLeft, -5000, -5000, Screen);
        Assert.Equal(Rectangle.FromLTRB(0, 0, 500, 500), clipped);
    }

    [Fact]
    public void AnchoredToolbar_GoesBelowRightAligned()
    {
        var rect = SelectionEditGeometry.GetAnchoredToolbarRect(Selection, Screen, 300, 40, vertical: false, gap: 8);
        Assert.Equal(new Rectangle(200, 508, 300, 40), rect);
    }

    [Fact]
    public void AnchoredToolbar_NoRoomBelow_GoesAbove()
    {
        var low = new Rectangle(100, 900, 400, 160);
        var rect = SelectionEditGeometry.GetAnchoredToolbarRect(low, Screen, 300, 40, vertical: false, gap: 8);
        Assert.Equal(900 - 8 - 40, rect.Y);
    }

    [Fact]
    public void AnchoredToolbar_FullScreenSelection_SitsInsideAndOnScreen()
    {
        var rect = SelectionEditGeometry.GetAnchoredToolbarRect(Screen, Screen, 300, 40, vertical: false, gap: 8);
        Assert.True(Screen.Contains(rect));
        Assert.Equal(1080 - 8 - 40, rect.Y);
    }

    [Fact]
    public void AnchoredToolbar_Vertical_GoesRightThenLeft()
    {
        var right = SelectionEditGeometry.GetAnchoredToolbarRect(Selection, Screen, 40, 300, vertical: true, gap: 8);
        Assert.Equal(new Rectangle(508, 200, 40, 300), right);

        var atRightEdge = new Rectangle(1700, 200, 220, 300);
        var left = SelectionEditGeometry.GetAnchoredToolbarRect(atRightEdge, Screen, 40, 300, vertical: true, gap: 8);
        Assert.Equal(1700 - 8 - 40, left.X);
    }

    [Fact]
    public void AnchoredToolbar_WiderThanSelection_IsClampedToTheScreen()
    {
        var nearLeft = new Rectangle(10, 100, 50, 50);
        var rect = SelectionEditGeometry.GetAnchoredToolbarRect(nearLeft, Screen, 600, 40, vertical: false, gap: 8);
        Assert.Equal(8, rect.X);
    }

    [Theory]
    [InlineData(20, 300, SelectionEditGeometry.Left)]
    [InlineData(900, 300, SelectionEditGeometry.Right)]
    [InlineData(300, 50, SelectionEditGeometry.Top)]
    [InlineData(300, 900, SelectionEditGeometry.Bottom)]
    [InlineData(20, 50, SelectionEditGeometry.TopLeft)]
    [InlineData(900, 50, SelectionEditGeometry.TopRight)]
    [InlineData(900, 900, SelectionEditGeometry.BottomRight)]
    [InlineData(20, 900, SelectionEditGeometry.BottomLeft)]
    [InlineData(300, 300, SelectionEditGeometry.None)]
    [InlineData(500, 300, SelectionEditGeometry.Right)] // just past the right edge
    public void HitTestOutside_PicksTheEdgeOrCornerFacingThePoint(int x, int y, int expected)
    {
        Assert.Equal(expected, SelectionEditGeometry.HitTestOutside(Selection, new Point(x, y)));
    }

    [Fact]
    public void DragFromLeftOfSelection_StretchesTheLeftEdge()
    {
        int handle = SelectionEditGeometry.HitTestOutside(Selection, new Point(20, 300));
        var adjusted = SelectionEditGeometry.Adjust(Selection, handle, -50, 0, Screen);
        Assert.Equal(Rectangle.FromLTRB(50, 200, 500, 500), adjusted);
    }
}
