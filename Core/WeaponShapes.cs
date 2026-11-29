using System;
using System.Collections.Generic;

namespace ProtogenCameraOverlays;

/// <summary>A canvas that can also draw one of the game's pictures (a block's icon), multiplied by a colour.</summary>
public interface IIconCanvas
{
    /// <summary>False when it has no such picture: the caller draws something else.</summary>
    bool Icon(string texture, float x, float y, float w, float h, MapColor tint);
}

/// <summary>
/// The weapons as silhouettes, in the manner of the System Map's ship icons: an outline seen from above with the muzzle
/// along +X (from -1 to 1; Y across), filled a row at a time, outlined, and with a few lines of detail over it.
/// </summary>
public static class WeaponShapes
{
    public sealed class Shape
    {
        public (float X, float Y)[] Outline;
        public (float X, float Y)[] Details = new (float, float)[0];
    }

    /// <summary>The upper half (Y ≥ 0, muzzle to breech) mirrored into a closed outline.</summary>
    private static (float, float)[] Mirror(params float[] xy)
    {
        var res = new List<(float, float)>();
        for (int i = 0; i < xy.Length; i += 2) res.Add((xy[i], xy[i + 1]));
        for (int i = xy.Length - 2; i >= 0; i -= 2) if (xy[i + 1] != 0) res.Add((xy[i], -xy[i + 1]));
        return res.ToArray();
    }

    private static (float, float)[] P(params float[] xy)
    {
        var res = new (float, float)[xy.Length / 2];
        for (int i = 0; i < res.Length; i++) res[i] = (xy[2 * i], xy[2 * i + 1]);
        return res;
    }

    /// <summary>By kind: 0 railgun, 1 torpedo, 2 point defence turret.</summary>
    public static readonly Shape[] All =
    {
        // railgun: a long twin-rail barrel out of a square breech, the slot between the rails, coil bands across them
        new Shape { Outline = Mirror(1, 0, 1, 0.19f, -0.3f, 0.19f, -0.42f, 0.44f, -1, 0.44f, -1, 0),
            Details = P(1, 0, -0.3f, 0, 0.62f, 0.19f, 0.62f, -0.19f, 0.2f, 0.19f, 0.2f, -0.19f, -0.72f, 0.44f, -0.72f, -0.44f) },
        // torpedo: a pointed warhead, a slim body, fins and the drive's stub
        new Shape { Outline = Mirror(1, 0, 0.62f, 0.2f, -0.5f, 0.2f, -0.74f, 0.5f, -1, 0.5f, -0.88f, 0.2f, -1, 0.14f, -1, 0),
            Details = P(0.5f, 0.2f, 0.5f, -0.2f, -0.5f, 0.2f, -0.5f, -0.2f) },
        // point defence turret: an eight-sided mount, the gun out of its front, the hub and a muzzle band
        new Shape { Outline = Mirror(1, 0, 1, 0.13f, 0.26f, 0.13f, 0.22f, 0.25f, -0.1f, 0.58f, -0.6f, 0.58f, -0.93f, 0.25f, -0.93f, 0),
            Details = P(0.78f, 0.13f, 0.78f, -0.13f, 1, 0, 0.26f, 0,
                -0.1f, 0, -0.22f, 0.22f, -0.22f, 0.22f, -0.48f, 0.22f, -0.48f, 0.22f, -0.6f, 0, -0.6f, 0, -0.48f, -0.22f, -0.48f, -0.22f, -0.22f, -0.22f, -0.22f, -0.22f, -0.1f, 0) },
    };

    /// <summary>Where the row at height y crosses the outline (sorted X): fill between each pair.</summary>
    public static List<float> Row((float X, float Y)[] o, float y)
    {
        var xs = new List<float>();
        for (int i = 0; i < o.Length; i++)
        {
            var a = o[i]; var b = o[(i + 1) % o.Length];
            if (a.Y == b.Y) continue;
            if (y < Math.Min(a.Y, b.Y) || y >= Math.Max(a.Y, b.Y)) continue;
            xs.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
        }
        xs.Sort();
        return xs;
    }

    /// <summary>The silhouette at (x, y), muzzle up, r from its middle to its muzzle; fill may be transparent (outline only).</summary>
    public static void Draw(IMapCanvas c, int kind, float x, float y, float r, MapColor fill, MapColor edge)
    {
        if (kind < 0 || kind >= All.Length) return;
        var s = All[kind];
        var o = s.Outline;
        if (fill.A > 0)
        {
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var q in o) { minY = Math.Min(minY, q.Y); maxY = Math.Max(maxY, q.Y); }
            int rows = Math.Max(4, Math.Min(24, (int)Math.Ceiling((maxY - minY) * r)));
            float step = (maxY - minY) / rows, w = step * r + 0.5f;
            for (int i = 0; i < rows; i++)
            {
                float iy = minY + (i + 0.5f) * step;
                var xs = Row(o, iy);
                for (int k = 0; k + 1 < xs.Count; k += 2) c.Line(x + iy * r, y - xs[k] * r, x + iy * r, y - xs[k + 1] * r, w, fill);
            }
        }
        float ow = Math.Max(1f, r / 8f);
        for (int i = 0; i < o.Length; i++)
        {
            var a = o[i]; var b = o[(i + 1) % o.Length];
            c.Line(x + a.Y * r, y - a.X * r, x + b.Y * r, y - b.X * r, ow, edge);
        }
        var d = s.Details; var soft = edge.WithAlpha(0.7f);
        for (int i = 0; i + 1 < d.Length; i += 2)
            c.Line(x + d[i].Y * r, y - d[i].X * r, x + d[i + 1].Y * r, y - d[i + 1].X * r, Math.Max(1f, ow * 0.7f), soft);
    }
}
