namespace Anima.C2E.Presentation;

/// <summary>
/// One LINE (Command_LINE @004617A0 → EntityImage::DrawLine @00577EF0 → MainCamera::NewLine @0057E940): a world-space
/// line kept by the image it was drawn on. It stays where it was drawn (it doesn't follow the agent), is cut to the main
/// camera's view at the moment it is made, goes when the image goes (the agent, a TINT) or on LINE with both ends equal,
/// and is not saved. <see cref="Plane"/> is engine_plane_for_lines until the image's plane changes from
/// <see cref="ImagePlane"/>, which rewrites it (EntityImage::SetPlane @00577DD0). Display only.
/// </summary>
public sealed record DrawnLine(int X1, int Y1, int X2, int Y2, byte R, byte G, byte B, byte On, byte Off, int Plane, int ImagePlane, byte Phase = 0)
{
    /// <summary>The RGB565 value DisplayEngine::DrawLine @004745E0 writes; 0, 0, 0 is 0xC7FF (pale cyan).</summary>
    public ushort Colour => (R | G | B) == 0 ? (ushort)0xC7FF : (ushort)((R & 0xF8) << 8 | (G & 0xFC) << 3 | B >> 3);

    /// <summary>Pure magenta writes 0xF81F, which the windowed game does not show (live in DS; the value beside it does).</summary>
    public bool Unseen => Colour == 0xF81F;

    /// <summary>The pixels DisplayEngine::DrawLine writes, first end first; black marks the stipple's gap pixels. With a
    /// stipple, <see cref="On"/> pixels of colour, <see cref="Off"/> of black, then one pixel left as it was.</summary>
    public IEnumerable<(int X, int Y, bool Black)> Pixels()
    {
        int x = X1, y = Y1, sx = X1 <= X2 ? 1 : -1, sy = Y1 <= Y2 ? 1 : -1;
        int dx = Math.Abs(X2 - X1), dy = Math.Abs(Y2 - Y1), phase = 0, gap = 0;
        // DisplayEngine::DrawLine takes the stipple's start: that far into dash + gap
        if (On + Off != 0 && (phase = Phase % (On + Off)) > On - 1) (gap, phase) = (phase - On, On);
        bool steep = dx < dy;
        int n = steep ? dy : dx, err = n >> 1;
        for (int i = 0; i <= n; i++)
        {
            if (i > 0)
            {
                err += steep ? dx : dy;
                bool over = err > n;
                if (over) err -= n;
                if (steep) { y += sy; if (over) x += sx; }
                else { x += sx; if (over) y += sy; }
            }
            if (On == 0 && Off == 0) yield return (x, y, false);
            else if (phase < On) { phase++; gap = 0; yield return (x, y, false); }
            else if (gap < Off) { gap++; yield return (x, y, true); }
            else gap = phase = 0;
        }
    }

    /// <summary>DisplayEngine::ClipLine @00476000 (Cohen-Sutherland, right and bottom exclusive, C division); false
    /// when no part is inside <paramref name="rect"/> (left, top, right, bottom).</summary>
    public static bool Clip(int[] rect, ref int x1, ref int y1, ref int x2, ref int y2)
    {
        int Code(int x, int y) => (y >= rect[3] ? 1 : y < rect[1] ? 2 : 0) | (x >= rect[2] ? 4 : x < rect[0] ? 8 : 0);
        int a = Code(x1, y1), b = Code(x2, y2);
        while ((a | b) != 0)
        {
            if ((a & b) != 0) return false;
            int c = a != 0 ? a : b, x, y;
            if ((c & 1) != 0) { x = (rect[3] - y1 - 1) * (x2 - x1) / (y2 - y1) + x1; y = rect[3] - 1; }
            else if ((c & 2) != 0) { y = rect[1]; x = (x2 - x1) * (y - y1) / (y2 - y1) + x1; }
            else if ((c & 4) != 0) { y = (rect[2] - x1 - 1) * (y2 - y1) / (x2 - x1) + y1; x = rect[2] - 1; }
            else { x = rect[0]; y = (x - x1) * (y2 - y1) / (x2 - x1) + y1; }
            if (a != 0) { (x1, y1) = (x, y); a = Code(x, y); }
            else { (x2, y2) = (x, y); b = Code(x, y); }
        }
        return true;
    }
}
