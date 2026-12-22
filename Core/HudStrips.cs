using System;

namespace ProtogenCameraOverlays;

/// <summary>One kind of ammo the ship's weapons load: its name, how many of it are on board, and how many weapons use it.</summary>
public struct AmmoLine
{
    public string Name;
    /// <summary>Magazines (or rounds, for ammo that comes one at a time) in the ship's inventories, weapons' own included.</summary>
    public int Count;
    /// <summary>The weapons that load it now.</summary>
    public int Users;
    /// <summary>Below this many it reads amber: not enough for one more full load in each weapon that uses it.</summary>
    public int Low;
}

/// <summary>
/// The two HUD strips drawn while flying the ship: the weapon icons (as under the target window, see
/// <see cref="TargetInfo.DrawIcons(IMapCanvas, float, float, float, float, TargetInfo, bool, int, bool)"/>) and the ammo on
/// board. Each is placed by the middle of its bottom edge.
/// </summary>
public static class HudStrips
{
    /// <summary>The widest the weapon strip may get, as a share of the display's width (its icons shrink past that).</summary>
    public const float StripRoom = 0.46f;

    /// <summary>
    /// The weapon icons with the middle of their bottom edge at cx, bottom, no wider than <paramref name="room"/>.
    /// Returns where they went (empty: nothing drawn); with <paramref name="measure"/> nothing is drawn.
    /// </summary>
    public static Box Weapons(IMapCanvas c, float cx, float bottom, float room, float u, TargetInfo v, bool labels, int style, bool measure = false)
    {
        float h = TargetInfo.DrawIcons(c, cx - room / 2, 0, room, u, v, labels, style, true, out float w);
        if (h <= 0) return default;
        var at = new Box(cx - w / 2, bottom - h, w, h);
        if (!measure) TargetInfo.DrawIcons(c, cx - room / 2, at.Y, room, u, v, labels, style);
        return at;
    }

    /// <summary>The words for a count: NONE at 0.</summary>
    public static string CountText(int count) => count <= 0 ? "NONE" : count.ToString();

    /// <summary>A line's colour: red with none left, amber when low, pale otherwise.</summary>
    public static MapColor CountColor(AmmoLine a) => a.Count <= 0 ? TargetInfo.Red : a.Count < a.Low ? TargetInfo.Amber : TargetInfo.Pale;

    /// <summary>
    /// The ammo panel: a title and a line per kind of ammo (its name, then how many are on board), with the middle of its
    /// bottom edge at cx, bottom. Returns where it went (empty: nothing drawn); with <paramref name="measure"/> nothing is drawn.
    /// </summary>
    public static Box Ammo(IMapCanvas c, float cx, float bottom, float u, AmmoLine[] lines, int count, bool measure = false)
    {
        int n = lines == null ? 0 : Math.Min(count, lines.Length);
        if (n <= 0) return default;
        float t = 7 * u, title = 6 * u, pad = 4 * u, step = t + 2.5f * u, gap = 10 * u;
        const string head = "AMMO ON BOARD";
        float nameW = 0, numW = 0;
        for (int i = 0; i < n; i++)
        {
            nameW = Math.Max(nameW, c.TextWidth(Name(lines[i]), t));
            numW = Math.Max(numW, c.TextWidth(CountText(lines[i].Count), t));
        }
        float w = Math.Max(c.TextWidth(head, title), nameW + gap + numW) + 2 * pad;
        float h = pad + title + 2.5f * u + n * step - 2.5f * u + pad;
        var at = new Box(cx - w / 2, bottom - h, w, h);
        if (measure) return at;
        c.Rect(at.X, at.Y, at.W, at.H, new MapColor(0, 0, 0, 150));
        float y = at.Y + pad;
        c.Text(head, at.X + pad, y, title, TargetInfo.Grey);
        y += title + 2.5f * u;
        for (int i = 0; i < n; i++)
        {
            var col = CountColor(lines[i]);
            c.Text(Name(lines[i]), at.X + pad, y, t, lines[i].Count <= 0 ? col : TargetInfo.Pale);
            c.Text(CountText(lines[i].Count), at.Right - pad, y, t, col, TextAnchor.Right);
            y += step;
        }
        return at;
    }

    private static string Name(AmmoLine a) => TargetInfo.Short(a.Name, 24);
}
