
namespace Anima.C2E.Presentation;

/// <summary>
/// One image part of a scripted agent (EntityImage): its sprite, first image and count, BASE, the image
/// shown (relative to the first) and the animation.
/// </summary>
/// <summary>UIGraph (@004B9450): <see cref="Width"/> values per line (+0x38); AddLine @004B94A0 appends a line of that many
/// zeros, AddValue @004B95E0 writes the next slot and wraps (marking the line full).</summary>
public sealed class GraphPart(int width)
{
    public readonly int Width = width;
    public sealed class Line { public int R, G, B; public float Min, Max; public float[] Values = []; public int Next; public bool Wrapped; }
    public readonly List<Line> Lines = [];
    public int AddLine(int r, int g, int b, float min, float max)
    {
        Lines.Add(new Line { R = (byte)r, G = (byte)g, B = (byte)b, Min = min, Max = max, Values = new float[Math.Max(Width, 0)] });
        return Lines.Count - 1;
    }
    public void AddValue(int line, float v)
    {
        if (line < 0 || line >= Lines.Count) return;
        var l = Lines[line];
        if (l.Next < l.Values.Length) l.Values[l.Next] = v;
        if (++l.Next == Width) { l.Next = 0; l.Wrapped = true; }
        if (line == Lines.Count - 1)
            Picture = Lines.Select(x => new Trace(x.R, x.G, x.B, x.Min, x.Max, (float[])x.Values.Clone(),
                                                  x.Wrapped ? x.Next : 0, x.Wrapped ? Width : x.Next)).ToArray();
    }

    /// <summary>A line as UIGraph::Draw last saw it: <see cref="Count"/> values of the ring from <see cref="Start"/>.</summary>
    public sealed record Trace(int R, int G, int B, float Min, float Max, float[] Values, int Start, int Count);

    /// <summary>What the part shows: null until the first redraw (the sprite's own image), then these traces on a
    /// cleared canvas. UIGraph::Draw @004B9760 runs only on a value for the last line. Display only.</summary>
    public Trace[]? Picture;

    /// <summary>The redraw on a canvas of the part image's size: newest value at the right, Min at the bottom; ends
    /// held inside the canvas (DisplayEngine::DrawLineToBitmap @00474040, which draws nothing for a single point).</summary>
    public IEnumerable<DrawnLine> Segments(Trace[] picture, int w, int h)
    {
        if (w <= 0 || h <= 0) yield break;
        foreach (var t in picture)
        {
            if (t.Count <= 1) continue;
            (int X, int Y) Point(int i)     // i = 0 the oldest; __ftol truncates
            {
                float v = t.Values[(t.Start + i) % Width];
                int x = (Width - t.Count + i) * w / Width;
                int y = (int)(h - ((double)v - t.Min) * h / ((double)t.Max - t.Min));
                return (Math.Clamp(x, 0, w - 1), Math.Clamp(y, 0, h - 1));
            }
            var a = Point(0);
            for (int i = 1; i < t.Count; i++)
            {
                var b = Point(i);
                if (a != b) yield return new DrawnLine(a.X, a.Y, b.X, b.Y, (byte)t.R, (byte)t.G, (byte)t.B, 0, 0, 0, 0);
                a = b;
            }
        }
    }
}
