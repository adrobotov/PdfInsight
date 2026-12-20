using PdfInsight.Core.Models;

namespace PdfInsight.Tests;

/// <summary>Geometry helpers on <see cref="PdfRect"/> used throughout the pipeline.</summary>
public class PdfRectTests
{
    [Fact]
    public void Derived_edges_compose_from_origin_and_size()
    {
        var rect = new PdfRect(X: 10, Y: 20, Width: 100, Height: 30);

        Assert.Equal(10, rect.Left);
        Assert.Equal(20, rect.Bottom);
        Assert.Equal(110, rect.Right);
        Assert.Equal(50, rect.Top);
    }

    [Fact]
    public void ToArray_emits_x_y_w_h_in_order()
    {
        var rect = new PdfRect(72.5, 410.0, 320.0, 18.0);

        Assert.Equal([72.5, 410.0, 320.0, 18.0], rect.ToArray());
    }

    [Fact]
    public void Intersects_is_true_for_overlapping_rects()
    {
        var a = new PdfRect(0, 0, 100, 100);
        var b = new PdfRect(50, 50, 100, 100);

        Assert.True(a.Intersects(b));
        Assert.True(b.Intersects(a));
    }

    [Fact]
    public void Intersects_is_false_for_disjoint_rects()
    {
        var a = new PdfRect(0, 0, 10, 10);
        var b = new PdfRect(20, 20, 10, 10);

        Assert.False(a.Intersects(b));
    }

    [Fact]
    public void Edge_touching_rects_do_not_intersect()
    {
        // Half-open interval semantics: sharing only an edge is not an overlap.
        var a = new PdfRect(0, 0, 10, 10);
        var b = new PdfRect(10, 0, 10, 10);

        Assert.False(a.Intersects(b));
    }

    [Fact]
    public void Union_encompasses_both_rects()
    {
        var a = new PdfRect(10, 10, 20, 20); // right/top = 30
        var b = new PdfRect(25, 0, 100, 10); // right = 125, bottom = 0

        var union = PdfRect.Union(a, b);

        Assert.Equal(10, union.Left);
        Assert.Equal(0, union.Bottom);
        Assert.Equal(125, union.Right);
        Assert.Equal(30, union.Top);
    }
}
