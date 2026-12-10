using System;

namespace ProtogenCameraOverlays;

/// <summary>One gun as WeaponCore has it.</summary>
public enum GunState
{
    /// <summary>WeaponCore didn't answer for it.</summary>
    None,
    /// <summary>Ready to fire: working, loaded, charged.</summary>
    Ready,
    /// <summary>A round is in, but it can't fire yet (charging, heat, switched off).</summary>
    Loaded,
    /// <summary>Reloading.</summary>
    Loading,
    /// <summary>No round in and none on the way.</summary>
    Empty,
    /// <summary>Not ready, and why isn't known.</summary>
    NotReady,
    /// <summary>Overheated: it won't fire until it has cooled to its restart level.</summary>
    Overheated,
}

/// <summary>What a forward-facing camera's crosshair shows (worked out in the plugin, drawn here).</summary>
public struct CrosshairView
{
    /// <summary>The middle of the picture: where the camera looks.</summary>
    public float X, Y;
    /// <summary>Fixed railguns that fire the way the camera looks (0: a plain crosshair).</summary>
    public int Guns;
    /// <summary>Where the guns' line lands in the picture at the range in use (the middle with no range).</summary>
    public float GunX, GunY;
    /// <summary>Half the width and height (pixels) of the window the guns can steer inside.</summary>
    public float ArcW, ArcH;
    /// <summary>The locked target is inside that window and in reach.</summary>
    public bool InArc;
    /// <summary>The lowest the window's label may reach (the top of the camera's details in the corner); 0: the picture's bottom.</summary>
    public float LabelFloor;
    /// <summary>WeaponCore's state for the guns is known (the fields below).</summary>
    public bool Live;
    /// <summary>How many of the guns WeaponCore answered for, and how many of those are ready to fire.</summary>
    public int Known, Ready;
    /// <summary>Each of those guns' state, four bits a gun (the first eight guns). 0: only Known and Ready are known.</summary>
    public uint States;

    /// <summary>Gun i's state (from States, else from the counts).</summary>
    public GunState State(int i)
    {
        if (i < 0 || i >= Known) return GunState.None;
        if (States != 0 && i < 8) { var st = (GunState)((States >> (4 * i)) & 15); if (st != GunState.None) return st; }
        return i < Ready ? GunState.Ready : GunState.NotReady;
    }

    /// <summary>States with gun i set.</summary>
    public static uint With(uint states, int i, GunState state) => i < 0 || i >= 8 ? states : (states & ~(15u << (4 * i))) | ((uint)state << (4 * i));
    /// <summary>A gun holds a target of its own.</summary>
    public bool Tracking;
    /// <summary>Where the barrels really point in the picture.</summary>
    public float AimX, AimY;

    /// <summary>The words under the guns' window.</summary>
    public string Label()
    {
        string s = "RAIL" + (Guns > 1 ? " x" + Guns : "");
        if (Live) s += Ready >= Known ? "  RDY" : Ready <= 0 ? "  NOT RDY" : "  " + Ready + "/" + Known + " RDY";
        if (Live && Tracking) s += "  TRACK";
        if (InArc) s += "  IN ARC";
        return s;
    }
}

/// <summary>
/// A themed crosshair for cameras that look the way the ship flies (the System Map's nose marker, in the overlay's
/// colours), and the firing window of the ship's fixed railguns round it.
/// </summary>
public static class Crosshair
{
    /// <summary>How far SDX2's fixed railguns steer off their line, each way (degrees): the same for all five.</summary>
    public const double GimbalDeg = 5;
    /// <summary>How far they fire on their own (m).</summary>
    public const double ReachM = 10000;

    /// <summary>
    /// Where a point lands in a camera's picture. <paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>: the
    /// point from the camera, along its right, up and forward (m). <paramref name="fov"/>: the picture's vertical field
    /// of view (radians); <paramref name="h"/> its height in pixels. False for a point behind the camera.
    /// </summary>
    public static bool Project(double x, double y, double z, double fov, float cx, float cy, float h, out float px, out float py)
    {
        px = cx; py = cy;
        if (z <= 0.01 || fov <= 0.001 || fov >= Math.PI) return false;
        double k = h / 2 / Math.Tan(fov / 2);
        px = cx + (float)(x / z * k);
        py = cy - (float)(y / z * k);
        return !float.IsNaN(px) && !float.IsNaN(py);
    }

    /// <summary>How many pixels an angle off the camera's line spans (degrees; a picture h pixels tall).</summary>
    public static float Span(double degrees, double fov, float h)
    {
        if (fov <= 0.001 || fov >= Math.PI) return 0;
        return (float)(Math.Tan(degrees * Math.PI / 180) / Math.Tan(fov / 2) * h / 2);
    }

    /// <summary>The crosshair, and the railguns' window when there are any. u: the overlay's unit.</summary>
    public static void Draw(IMapCanvas c, MapTheme th, ThemeStyle style, float u, CrosshairView v, Box clip)
    {
        float px = 20 * u;
        Mark(c, th, style, px, v.X, v.Y);
        if (v.Guns <= 0) return;
        // a widget for each gun WeaponCore answered for, in a row under the reticle
        if (v.Live && v.Known > 0)
        {
            int n = Math.Min(v.Known, 8);
            float size = 7 * u, gap = 4 * u, wx = v.X - (n * size + (n - 1) * gap) / 2 + size / 2, wy = v.Y + px * 1.25f + size / 2;
            for (int i = 0; i < n; i++) Widget(c, th, style, wx + i * (size + gap), wy, size, v.State(i));
        }

        MapColor line = th.OverlayLine, trim = th.OverlayTrim, text = th.OverlayText;
        bool down = v.Live && v.Ready <= 0;   // nothing to fire: the window stays dim
        var col = v.InArc && !down ? trim : line.WithAlpha(down ? 0.35f : 0.6f);
        float w = Math.Max(1f, u), t = 9 * u;
        // the window: corner brackets, dropped where the picture is narrower than the window
        var win = new Box(v.GunX - v.ArcW, v.GunY - v.ArcH, 2 * v.ArcW, 2 * v.ArcH);
        bool fits = v.ArcW > px && v.ArcH > px && win.X >= clip.X && win.Y >= clip.Y && win.Right <= clip.Right && win.Bottom <= clip.Bottom;
        if (fits)
        {
            PanelStyle.Brackets(c, win, Math.Min(14 * u, v.ArcW * 0.3f), w, col);
            // under the window, or over it when under would run into the details in the corner (or off the picture)
            float floor = v.LabelFloor > 0 ? Math.Min(v.LabelFloor, clip.Bottom) : clip.Bottom;
            float ly = win.Bottom + 2 * u;
            if (ly + t > floor && win.Y - 2 * u - t >= clip.Y) ly = win.Y - 2 * u - t;
            c.Text(v.Label(), win.X + 3 * u, ly, t, v.InArc && !down ? trim : text.WithAlpha(0.7f));
        }
        // a small diamond where the barrels really point (WeaponCore), else where the guns' own line lands: apart from
        // the crosshair when a gun steers, or at close range
        float ax = v.Live ? v.AimX : v.GunX, ay = v.Live ? v.AimY : v.GunY;
        float off = Math.Abs(ax - v.X) + Math.Abs(ay - v.Y);
        if (off > 2 * u && ax >= clip.X && ax <= clip.Right && ay >= clip.Y && ay <= clip.Bottom)
        {
            float r = 4 * u;
            var dc = down ? line.WithAlpha(0.6f) : trim;
            c.Line(ax - r, ay, ax, ay - r, w, dc); c.Line(ax, ay - r, ax + r, ay, w, dc);
            c.Line(ax + r, ay, ax, ay + r, w, dc); c.Line(ax, ay + r, ax - r, ay, w, dc);
            if (v.Live && v.Tracking && !down) c.Disc(ax, ay, 1.5f * u, dc);
        }
    }

    /// <summary>
    /// One gun's state as a small widget in a theme's shape, size across, centred at x, y. Ready: solid, in the theme's
    /// bright colour. Loaded: outlined with a core. Loading: outlined with a dot. Empty: outlined in the theme's warning
    /// colour, struck through. Not ready (cause unknown): a dim outline.
    /// </summary>
    public static void Widget(IMapCanvas c, MapTheme th, ThemeStyle style, float x, float y, float size, GunState state)
    {
        if (state == GunState.None) return;
        MapColor line = th.OverlayLine, trim = th.OverlayTrim;
        var edge = state == GunState.Ready ? trim : state == GunState.Empty || state == GunState.Overheated ? th.Warn : state == GunState.NotReady ? line.WithAlpha(0.5f) : line;
        Widget(c, style, x, y, size, state, edge);
    }

    /// <summary>The same widget in a colour of the caller's choosing (a state of None draws as not ready).</summary>
    public static void Widget(IMapCanvas c, ThemeStyle style, float x, float y, float size, GunState state, MapColor edge)
    {
        float r = size / 2, w = Math.Max(1f, size / 6f);
        // how much of the shape is filled: all, a core, a dot, none
        float fill = state == GunState.Ready ? 1f : state == GunState.Loaded ? 0.55f : state == GunState.Loading ? 0.25f : 0f;
        switch (style)
        {
            case ThemeStyle.Tachi:
                // round
                Arc(c, x, y, r, 0, Math.PI * 2, w, edge);
                if (fill > 0) c.Disc(x, y, Math.Max(1f, r * fill), edge);
                break;
            case ThemeStyle.Naval:
                // an upright bar
                Outline(c, x - r * 0.55f, y - r, r * 1.1f, size, w, edge);
                if (fill > 0) c.Rect(x - r * 0.55f * fill, y - r * fill, r * 1.1f * fill, size * fill, edge);
                break;
            case ThemeStyle.Protogen:
                // a hexagon
                for (int i = 0; i < 6; i++)
                {
                    double p = Math.PI / 3 * i + Math.PI / 6, q = p + Math.PI / 3;
                    c.Line(x + r * (float)Math.Cos(p), y + r * (float)Math.Sin(p), x + r * (float)Math.Cos(q), y + r * (float)Math.Sin(q), w, edge);
                }
                if (fill > 0) c.Disc(x, y, Math.Max(1f, r * 0.86f * fill), edge);
                break;
            case ThemeStyle.Contact:
                // a diamond
                c.Line(x - r, y, x, y - r, w, edge); c.Line(x, y - r, x + r, y, w, edge);
                c.Line(x + r, y, x, y + r, w, edge); c.Line(x, y + r, x - r, y, w, edge);
                if (fill > 0) c.Rect(x - r * 0.7f * fill, y - r * 0.7f * fill, r * 1.4f * fill, r * 1.4f * fill, edge, (float)(Math.PI / 4));
                break;
            case ThemeStyle.Belter:
                // a heavy block
                w *= 1.5f;
                Outline(c, x - r, y - r * 0.8f, size, r * 1.6f, w, edge);
                if (fill > 0) c.Rect(x - r * fill, y - r * 0.8f * fill, size * fill, r * 1.6f * fill, edge);
                break;
            default:
                Outline(c, x - r, y - r, size, size, w, edge);
                if (fill > 0) c.Rect(x - r * fill, y - r * fill, size * fill, size * fill, edge);
                break;
        }
        if (state == GunState.Empty) c.Line(x - r * 1.2f, y + r * 1.2f, x + r * 1.2f, y - r * 1.2f, w, edge);
    }

    private static void Outline(IMapCanvas c, float x, float y, float bw, float bh, float w, MapColor col)
    {
        c.Line(x, y, x + bw, y, w, col); c.Line(x + bw, y, x + bw, y + bh, w, col);
        c.Line(x + bw, y + bh, x, y + bh, w, col); c.Line(x, y + bh, x, y, w, col);
    }

    /// <summary>The crosshair itself in a theme's style, px across (about), at x, y.</summary>
    public static void Mark(IMapCanvas c, MapTheme t, ThemeStyle style, float px, float x, float y)
    {
        MapColor col = t.OverlayLine.WithAlpha(0.95f), trim = t.OverlayTrim;
        float r = px * 0.55f, lw = Math.Max(1.5f, px / 12f);
        switch (style)
        {
            case ThemeStyle.Tachi:
                // four arc segments with gaps, ticks out through the gaps, a centre dot
                for (int q = 0; q < 4; q++) Arc(c, x, y, r, q * Math.PI / 2 + 0.25, q * Math.PI / 2 + Math.PI / 2 - 0.25, lw, col);
                c.Line(x - r * 1.7f, y, x - r * 1.05f, y, lw, col); c.Line(x + r * 1.05f, y, x + r * 1.7f, y, lw, col);
                c.Line(x, y - r * 1.7f, x, y - r * 1.05f, lw, col); c.Line(x, y + r * 1.05f, x, y + r * 1.7f, lw, col);
                c.Disc(x, y, lw, col);
                break;
            case ThemeStyle.Naval:
                // a ring with ruler ticks out at three bearings and a gold pip on top
                Arc(c, x, y, r, 0, 2 * Math.PI, lw, col);
                c.Line(x - r * 1.7f, y, x - r, y, lw, col); c.Line(x + r, y, x + r * 1.7f, y, lw, col);
                c.Line(x, y + r, x, y + r * 1.5f, lw, col);
                c.Rect(x - lw * 1.2f, y - r - lw * 3.2f, lw * 2.4f, lw * 2.4f, trim);
                c.Disc(x, y, lw * 0.8f, col);
                break;
            case ThemeStyle.Belter:
                // a hexagon with a hazard bar under it
                Poly(c, x, y, r * 1.1f, 6, Math.PI / 6, lw, col);
                c.Line(x - r * 0.4f, y + r * 1.5f, x + r * 0.4f, y + r * 1.5f, lw * 1.6f, trim);
                c.Disc(x, y, lw * 0.9f, col);
                break;
            case ThemeStyle.Protogen:
                // a ring with chevrons either side, a magenta centre
                Arc(c, x, y, r, 0, 2 * Math.PI, lw, col);
                float g = r * 1.35f, k = r * 0.45f;
                c.Line(x - g - k, y - k, x - g, y, lw, col); c.Line(x - g - k, y + k, x - g, y, lw, col);
                c.Line(x + g + k, y - k, x + g, y, lw, col); c.Line(x + g + k, y + k, x + g, y, lw, col);
                c.Disc(x, y, lw, trim);
                break;
            case ThemeStyle.Contact:
                // a radar contact cross with a gap and a dashed ring
                for (int i = 0; i < 8; i += 2) Arc(c, x, y, r, i * Math.PI / 4, (i + 1) * Math.PI / 4, lw, col.WithAlpha(0.7f));
                c.Line(x - r * 1.6f, y, x - r * 0.4f, y, lw, col); c.Line(x + r * 0.4f, y, x + r * 1.6f, y, lw, col);
                c.Line(x, y - r * 1.6f, x, y - r * 0.4f, lw, col); c.Line(x, y + r * 0.4f, x, y + r * 1.6f, lw, col);
                break;
            default:
                // a plain cross with a gap and a dot
                c.Line(x - r * 1.5f, y, x - r * 0.4f, y, lw, col); c.Line(x + r * 0.4f, y, x + r * 1.5f, y, lw, col);
                c.Line(x, y - r * 1.5f, x, y - r * 0.4f, lw, col); c.Line(x, y + r * 0.4f, x, y + r * 1.5f, lw, col);
                c.Disc(x, y, lw * 0.8f, col);
                break;
        }
    }

    /// <summary>
    /// The ship's nose: a ring with wings out either side and a fin on top (a boresight, apart from the crosshair), in its style's
    /// shape: segmented (Tachi), octagon with a gold pip (UNN), hexagon (Belter), magenta centre (Protogen), dashed
    /// (OPA), plain ring (Classic). The overlay's colours.
    /// </summary>
    public static void NoseMark(IMapCanvas c, MapTheme t, ThemeStyle style, float px, float x, float y)
    {
        MapColor col = t.OverlayLine.WithAlpha(0.95f), trim = t.OverlayTrim;
        float r = px * 0.4f, lw = Math.Max(1.5f, px / 12f);
        switch (style)
        {
            case ThemeStyle.Tachi: for (int q = 0; q < 4; q++) Arc(c, x, y, r, q * Math.PI / 2 + 0.3, q * Math.PI / 2 + Math.PI / 2 - 0.3, lw, col); break;
            case ThemeStyle.Naval: Poly(c, x, y, r * 1.05f, 8, Math.PI / 8, lw, col); c.Rect(x - lw * 1.2f, y - r * 2.1f - lw * 2.4f, lw * 2.4f, lw * 2.4f, trim); break;
            case ThemeStyle.Belter: Poly(c, x, y, r * 1.1f, 6, Math.PI / 6, lw, col); break;
            case ThemeStyle.Contact: for (int i = 0; i < 8; i += 2) Arc(c, x, y, r, i * Math.PI / 4, (i + 1) * Math.PI / 4, lw, col); break;
            default: Arc(c, x, y, r, 0, 2 * Math.PI, lw, col); break;
        }
        // the wings, level, and the fin
        c.Line(x - r * 2.6f, y, x - r * 1.1f, y, lw, col); c.Line(x + r * 1.1f, y, x + r * 2.6f, y, lw, col);
        c.Line(x, y - r * 1.1f, x, y - r * 2f, lw, col);
        c.Disc(x, y, lw * 0.8f, style == ThemeStyle.Protogen || style == ThemeStyle.Belter ? trim : col);
    }

    private static void Arc(IMapCanvas c, float x, float y, float r, double a0, double a1, float w, MapColor col)
    {
        int n = Math.Max(2, (int)Math.Ceiling((a1 - a0) / (Math.PI / 8)));
        for (int i = 0; i < n; i++)
        {
            double p = a0 + (a1 - a0) * i / n, q = a0 + (a1 - a0) * (i + 1) / n;
            c.Line(x + r * (float)Math.Cos(p), y + r * (float)Math.Sin(p), x + r * (float)Math.Cos(q), y + r * (float)Math.Sin(q), w, col);
        }
    }

    private static void Poly(IMapCanvas c, float x, float y, float r, int sides, double start, float w, MapColor col)
    {
        for (int i = 0; i < sides; i++)
        {
            double p = start + i * 2 * Math.PI / sides, q = start + (i + 1) * 2 * Math.PI / sides;
            c.Line(x + r * (float)Math.Cos(p), y + r * (float)Math.Sin(p), x + r * (float)Math.Cos(q), y + r * (float)Math.Sin(q), w, col);
        }
    }
}
