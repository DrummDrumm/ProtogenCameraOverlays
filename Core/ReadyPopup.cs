using System;

namespace ProtogenCameraOverlays;

/// <summary>A short notice over a picture that a railgun has just become ready to fire.</summary>
public struct ReadyPopup
{
    /// <summary>What it says (null: nothing to show).</summary>
    public string Text;
    /// <summary>Seconds since the gun became ready.</summary>
    public float Age;

    /// <summary>How long it stays, the last part of it fading.</summary>
    public const float Seconds = 2.5f, Fade = 0.6f;

    public bool Showing => !string.IsNullOrEmpty(Text) && Age >= 0 && Age < Seconds;

    /// <summary>How solid it is at an age: full, then fading out.</summary>
    public static float Alpha(float age) => age < 0 || age >= Seconds ? 0 : age <= Seconds - Fade ? 1 : (Seconds - age) / Fade;

    /// <summary>"RAILGUN READY" for the ship's only gun or all of them at once; "RAILGUN READY 1/2" while others still load.</summary>
    public static string Words(int ready, int count)
    {
        if (ready <= 0 || count <= 0) return null;
        if (count == 1) return "RAILGUN READY";
        return ready >= count ? "RAILGUNS READY" : "RAILGUN READY  " + ready + "/" + count;
    }

    /// <summary>
    /// Whether a notice is due: the ready count has gone up since it was last looked at (not on the first look, when
    /// nothing is known of before).
    /// </summary>
    public static bool Due(bool seenBefore, int readyBefore, int readyNow) => seenBefore && readyNow > readyBefore;

    /// <summary>How far the plate's lower edge stands above the reticle's middle, in units: clear of the 20 unit mark.</summary>
    public const float Lift = 16f;

    /// <summary>
    /// The notice just above the reticle at (cx, cy), the box's middle when not given: a framed plate in the theme's
    /// colours, bright for a moment as it appears. The gun widgets and the zoom lines are below the reticle, so it goes above.
    /// </summary>
    public static void Draw(IMapCanvas c, Box box, MapTheme th, float u, ReadyPopup v, float cx = float.NaN, float cy = float.NaN)
    {
        if (!v.Showing) return;
        if (float.IsNaN(cx)) cx = box.X + box.W / 2;
        if (float.IsNaN(cy)) cy = box.Y + box.H / 2;
        float a = Alpha(v.Age);
        float t = Math.Max(9f, 9 * u), w = c.TextWidth(v.Text, t) + 14 * u, h = t + 8 * u;
        w = Math.Min(w, box.W - 4 * u);
        float x = Math.Max(box.X + 2 * u, Math.Min(box.Right - 2 * u - w, cx - w / 2));
        float y = Math.Max(box.Y + 2 * u, cy - Lift * u - h);
        var trim = th.OverlayTrim.WithAlpha(a);
        float flash = v.Age < 0.3f ? 1 - v.Age / 0.3f : 0;   // a blink as it appears
        c.Rect(x, y, w, h, new MapColor(0, 0, 0, (byte)(170 * a)));
        if (flash > 0) c.Rect(x, y, w, h, th.OverlayTrim.WithAlpha(0.45f * flash));
        float lw = Math.Max(1f, 1.2f * u), k = 5 * u;
        c.Line(x, y, x + w, y, lw, trim); c.Line(x, y + h, x + w, y + h, lw, trim);
        // corner ticks down the sides
        c.Line(x, y, x, y + k, lw, trim); c.Line(x + w, y, x + w, y + k, lw, trim);
        c.Line(x, y + h, x, y + h - k, lw, trim); c.Line(x + w, y + h, x + w, y + h - k, lw, trim);
        c.Text(v.Text, x + w / 2, y + (h - t) / 2, t, th.OverlayText.WithAlpha(a), TextAnchor.Center);
    }
}
