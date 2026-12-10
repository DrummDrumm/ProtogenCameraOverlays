using System;

namespace ProtogenCameraOverlays;

/// <summary>
/// Where the locked target sits against the ship's fixed railguns' line, for the target window: so the guns can be
/// brought to bear while flying in third person. Angles are degrees off the guns' line, right and up as the pilot sits.
/// </summary>
public struct RailAim
{
    /// <summary>There are fixed railguns and a locked target in front of them.</summary>
    public bool Has;
    public int Guns;
    public float Right, Up;
    /// <summary>The target is within reach (<see cref="Crosshair.ReachM"/>).</summary>
    public bool InReach;

    /// <summary>The guns can steer onto the target: inside their window and in reach.</summary>
    public bool InArc => Has && InReach && Math.Abs(Right) <= Crosshair.GimbalDeg && Math.Abs(Up) <= Crosshair.GimbalDeg;

    /// <summary>How far off the guns' line the target is, in degrees.</summary>
    public float Off => (float)Math.Sqrt(Right * Right + Up * Up);

    /// <summary>The gauge's edge is this many degrees off the line (the window, 5 degrees each way, fills half of it).</summary>
    public const float GaugeDeg = 10;

    /// <summary>"IN ARC", "OUT OF RANGE" or how far off the line, e.g. "3.2°".</summary>
    public string Words() => !Has ? "" : InArc ? "IN ARC" : Off <= Crosshair.GimbalDeg && !InReach ? "OUT OF RANGE" : Off.ToString(Off < 10 ? "0.0" : "0", System.Globalization.CultureInfo.InvariantCulture) + "°";

    /// <summary>Where the target's dot goes in a gauge of half-width <paramref name="half"/>: x right, y down, clamped
    /// to its edge (then <paramref name="outside"/>).</summary>
    public void Dot(float half, out float x, out float y, out bool outside)
    {
        x = Right / GaugeDeg * half; y = -Up / GaugeDeg * half;
        float most = Math.Max(Math.Abs(x), Math.Abs(y));
        outside = most > half;
        if (outside) { x *= half / most; y *= half / most; }
    }

    /// <summary>
    /// The gauge, <paramref name="size"/> across with its top left at x, y: a square for the gauge, corner brackets for
    /// the guns' window, a cross for their line, a dot (a pointer at the edge when the target is off the gauge) and
    /// the words under it. Bright when the guns are in arc.
    /// </summary>
    public static void Draw(IMapCanvas c, float x, float y, float size, float u, MapTheme th, RailAim a)
    {
        if (!a.Has || size < 12) return;
        MapColor line = th.OverlayLine, trim = th.OverlayTrim, text = th.OverlayText;
        float w = Math.Max(1f, u), half = size / 2, cx = x + half, cy = y + half, t = Math.Max(7f, 7 * u);
        bool arc = a.InArc;
        c.Rect(x, y, size, size + t + 4 * u, new MapColor(0, 0, 0, 150));
        c.Text("RAIL AIM", x + 2 * u, y + 1.5f * u, t * 0.85f, text.WithAlpha(0.7f));
        var dim = line.WithAlpha(0.45f);
        c.Line(x, y, x + size, y, w, dim); c.Line(x + size, y, x + size, y + size, w, dim);
        c.Line(x + size, y + size, x, y + size, w, dim); c.Line(x, y + size, x, y, w, dim);
        // the window: 5 degrees each way
        float wh = half * (float)(Crosshair.GimbalDeg / GaugeDeg), k = wh * 0.35f;
        var wc = arc ? trim : line.WithAlpha(0.8f);
        c.Line(cx - wh, cy - wh, cx - wh + k, cy - wh, w, wc); c.Line(cx - wh, cy - wh, cx - wh, cy - wh + k, w, wc);
        c.Line(cx + wh, cy - wh, cx + wh - k, cy - wh, w, wc); c.Line(cx + wh, cy - wh, cx + wh, cy - wh + k, w, wc);
        c.Line(cx - wh, cy + wh, cx - wh + k, cy + wh, w, wc); c.Line(cx - wh, cy + wh, cx - wh, cy + wh - k, w, wc);
        c.Line(cx + wh, cy + wh, cx + wh - k, cy + wh, w, wc); c.Line(cx + wh, cy + wh, cx + wh, cy + wh - k, w, wc);
        // the guns' line
        float g = 3 * u;
        c.Line(cx - g, cy, cx + g, cy, w, dim); c.Line(cx, cy - g, cx, cy + g, w, dim);
        // the target
        a.Dot(half - 3 * u, out float dx, out float dy, out bool outside);
        var col = arc ? trim : a.InReach ? text : text.WithAlpha(0.6f);
        if (outside)
        {
            // a pointer at the edge, towards the target
            float len = (float)Math.Sqrt(dx * dx + dy * dy), ux = dx / len, uy = dy / len, px = cx + dx, py = cy + dy, r = 3.5f * u;
            c.Line(px, py, px - ux * r * 1.6f - uy * r, py - uy * r * 1.6f + ux * r, w * 1.5f, col);
            c.Line(px, py, px - ux * r * 1.6f + uy * r, py - uy * r * 1.6f - ux * r, w * 1.5f, col);
        }
        else c.Disc(cx + dx, cy + dy, 2.2f * u, col);
        c.Text(a.Words(), cx, y + size + 2 * u, t, col, TextAnchor.Center);
    }

    /// <summary>The gauge's height for its width (the words under it).</summary>
    public static float Height(float size, float u) => size + Math.Max(7f, 7 * u) + 4 * u;
}
