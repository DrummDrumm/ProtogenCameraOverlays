using System;

namespace ProtogenCameraOverlays;

// The drawing primitives the overlays need, as in the SDX2 System Map plugin (its Core/Primitives.cs, without the map's
// own vector type and formats).

/// <summary>Straight (not premultiplied) RGBA colour.</summary>
public struct MapColor
{
    public byte R, G, B, A;
    public MapColor(int r, int g, int b, int a = 255) { R = (byte)r; G = (byte)g; B = (byte)b; A = (byte)a; }

    public static MapColor Rgb(int rgb, int a = 255) => new MapColor((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255, a);

    public MapColor WithAlpha(float k) => new MapColor(R, G, B, (int)Math.Max(0, Math.Min(255, A * k)));

    public static MapColor Lerp(MapColor a, MapColor b, float t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return new MapColor((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t), (int)(a.A + (b.A - a.A) * t));
    }

    public static readonly MapColor White = new MapColor(255, 255, 255);
    public static readonly MapColor Black = new MapColor(0, 0, 0);
}

public enum TextAnchor { Left, Center, Right }

/// <summary>
/// The few 2D primitives the overlays need. On screen the game draws them with its sprites (GameCanvas); for an LCD's
/// picture and the tests GDI+ does (GdiCanvas).
/// </summary>
public interface IMapCanvas
{
    /// <summary>Filled rectangle; rotation (radians) is around its centre.</summary>
    void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0);
    void Line(float x1, float y1, float x2, float y2, float width, MapColor col);
    void Disc(float cx, float cy, float r, MapColor col);
    /// <summary>Text whose top is at y; px = line height in pixels.</summary>
    void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left);
    float TextWidth(string text, float px);
    /// <summary>Only draw inside this rectangle until PopClip.</summary>
    void PushClip(float x, float y, float w, float h);
    void PopClip();
}

/// <summary>A screen rectangle.</summary>
public struct Box
{
    public float X, Y, W, H;
    public Box(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
    public float Right => X + W;
    public float Bottom => Y + H;
    public Box Inflate(float d) => new Box(X - d, Y - d, W + 2 * d, H + 2 * d);
}

public static class Fmt
{
    private static readonly System.Globalization.CultureInfo C = System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>"850 m", "12.4 km", "1,250 km", "12.5 Mm".</summary>
    public static string Dist(double m)
    {
        double a = Math.Abs(m);
        if (a < 1000) return m.ToString("0", C) + " m";
        if (a < 100e3) return (m / 1000).ToString("0.0", C) + " km";
        if (a < 10e6) return (m / 1000).ToString("#,0", C) + " km";
        return (m / 1e6).ToString("0.00", C) + " Mm";
    }
}

/// <summary>The one piece of the map's panel style the overlays use.</summary>
public static class PanelStyle
{
    public static void Brackets(IMapCanvas c, Box b, float len, float w, MapColor col)
    {
        c.Rect(b.X, b.Y, len, w, col); c.Rect(b.X, b.Y, w, len, col);
        c.Rect(b.Right - len, b.Y, len, w, col); c.Rect(b.Right - w, b.Y, w, len, col);
        c.Rect(b.X, b.Bottom - w, len, w, col); c.Rect(b.X, b.Bottom - len, w, len, col);
        c.Rect(b.Right - len, b.Bottom - w, len, w, col); c.Rect(b.Right - w, b.Bottom - len, w, len, col);
    }
}
