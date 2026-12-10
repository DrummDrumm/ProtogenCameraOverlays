using System;

namespace ProtogenCameraOverlays;

/// <summary>What a camera's picture says in its lower left corner: how far it is zoomed in, and a line for each of the
/// ship's fixed guns that fire its way (worked out in the plugin, drawn here).</summary>
public struct CameraInfo
{
    /// <summary>The camera's magnification over its widest view (1: not zoomed; 0: not known).</summary>
    public float Zoom;
    /// <summary>A line per fixed gun (may be null).</summary>
    public string[] Guns;
    /// <summary>How many of those lines are in use.</summary>
    public int GunCount;

    public bool Any => Zoom > 0 || GunCount > 0;

    /// <summary>Magnification of a view this wide (radians) over the widest the camera goes. 0 when either is off.</summary>
    public static float ZoomOf(double fov, double widest)
    {
        if (fov <= 0.001 || fov >= Math.PI || widest <= 0.001 || widest >= Math.PI) return 0;
        return (float)Math.Max(1, Math.Tan(widest / 2) / Math.Tan(fov / 2));
    }

    /// <summary>"ZOOM 250%" (100%: not zoomed).</summary>
    public static string ZoomText(float zoom) => zoom <= 0 ? "" : "ZOOM " + (int)Math.Round(zoom * 100) + "%";

    /// <summary>The word for a gun's state ("" when WeaponCore didn't answer).</summary>
    public static string StateText(GunState state)
    {
        switch (state)
        {
            case GunState.Ready: return "RDY";
            case GunState.Loaded: return "LOADED";
            case GunState.Loading: return "LOADING";
            case GunState.Empty: return "EMPTY";
            case GunState.NotReady: return "NOT RDY";
            case GunState.Overheated: return "OVERHEAT";
            default: return "";
        }
    }

    /// <summary>"RAIL 1   RDY   TRACK   AUTO   SUB ANY": the ship's i-th railgun of n (just "RAIL" for one). The state
    /// only when WeaponCore answered; the settings only when read.</summary>
    public static string GunLine(int i, int n, GunState state, bool tracking, string control, string sub, string name = null)
    {
        // the gun's own short name (its Custom Data's "overlay label") when it has one
        string s = !string.IsNullOrEmpty(name) ? name : n > 1 ? "RAIL " + (i + 1) : "RAIL";
        bool known = state != GunState.None;
        if (known) s += "   " + StateText(state);
        if (known && tracking) s += "   TRACK";
        if (!string.IsNullOrEmpty(control)) s += "   " + control.ToUpperInvariant();
        if (!string.IsNullOrEmpty(sub)) s += "   SUB " + sub.ToUpperInvariant();
        return s;
    }

    /// <summary>The top of the details' backing in the box (the box's bottom when there is nothing to show).</summary>
    public static float Top(Box box, float u, CameraInfo v)
    {
        if (!v.Any) return box.Bottom;
        float t = 8 * u, step = t + 3 * u;
        int guns = v.Guns == null ? 0 : Math.Min(v.GunCount, v.Guns.Length);
        int rows = guns + (ZoomText(v.Zoom).Length > 0 ? 1 : 0);
        return box.Bottom - 16 * u - (rows * step + 3 * u);
    }

    /// <summary>The details' backing in the box (empty when there is nothing to show).</summary>
    public static Box Bounds(Box box, float u, CameraInfo v)
    {
        if (!v.Any) return default;
        float t = 8 * u;
        string zoom = ZoomText(v.Zoom);
        int guns = v.Guns == null ? 0 : Math.Min(v.GunCount, v.Guns.Length);
        int longest = zoom.Length;
        for (int i = 0; i < guns; i++) longest = Math.Max(longest, (v.Guns[i] ?? "").Length);
        float bw = Math.Min(box.W - 20 * u, longest * t * 0.55f + 10 * u), top = Top(box, u, v);
        return new Box(box.X + 10 * u, top, bw, box.Bottom - 16 * u - top);
    }

    /// <summary>Draws the lines in the lower left of the picture's box, the zoom on top. u: the overlay's unit.</summary>
    public static void Draw(IMapCanvas c, Box box, MapTheme th, float u, CameraInfo v)
    {
        if (!v.Any) return;
        MapColor line = th.OverlayLine, trim = th.OverlayTrim, text = th.OverlayText;
        float t = 8 * u, step = t + 3 * u, w = Math.Max(1f, u);
        string zoom = ZoomText(v.Zoom);
        int guns = v.Guns == null ? 0 : Math.Min(v.GunCount, v.Guns.Length);
        int rows = guns + (zoom.Length > 0 ? 1 : 0);
        int longest = zoom.Length;
        for (int i = 0; i < guns; i++) longest = Math.Max(longest, (v.Guns[i] ?? "").Length);
        // an opaque dark backing so the words read over any picture, and a style's own frame (the Tachi lock box's
        // corner) is hidden behind them rather than running through them; up from the box's bottom edge. Fully opaque:
        // the game blends sprites in linear light, so even 92% left a bright line showing at about a third
        float bw = Math.Min(box.W - 20 * u, longest * t * 0.55f + 10 * u), bh = rows * step + 3 * u;
        float x = box.X + 10 * u, y = Top(box, u, v);
        c.Rect(x, y, bw, bh, new MapColor(6, 8, 12, 255));
        c.Line(x, y, x, y + bh, w, line.WithAlpha(0.6f));
        float ty = y + 2.5f * u;
        if (zoom.Length > 0) { c.Text(zoom, x + 5 * u, ty, t, v.Zoom > 1.01f ? trim : text.WithAlpha(0.8f)); ty += step; }
        for (int i = 0; i < guns; i++, ty += step)
        {
            string words = v.Guns[i] ?? "";
            c.Text(words, x + 5 * u, ty, t, words.Contains("NOT RDY") || words.Contains("LOADING") || words.Contains("EMPTY") ? text.WithAlpha(0.55f) : text);
        }
    }
}
