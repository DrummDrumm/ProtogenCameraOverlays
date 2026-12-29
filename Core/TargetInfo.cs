using System;
using System.Collections.Generic;

namespace ProtogenCameraOverlays;

/// <summary>What the target window says about how the ship's own weapons are set to engage (worked out in the plugin).</summary>
public struct TargetInfo
{
    /// <summary>One kind of weapon on the ship: how many, how many WeaponCore says are ready, and how they are set.</summary>
    public struct Group
    {
        public int Count, Ready;
        /// <summary>How many are firing slowly from heat, and how many have overheated and stopped.</summary>
        public int Hot, Over;
        /// <summary>WeaponCore answered about readiness (otherwise Ready means nothing).</summary>
        public bool Known;
        public string Control, SubSystem;

        /// <summary>"RAIL x2   2/2 RDY   AUTO   SUB ANY"; just the label and dashes when the ship has none.</summary>
        public string Line(string label)
        {
            if (Count <= 0) return label + "   ----";
            string s = label + " x" + Count;
            if (Known) s += "   " + (Ready >= Count ? "RDY" : Ready <= 0 ? "NOT RDY" : Ready + "/" + Count + " RDY");
            s += "   " + (Control ?? "----") + "   SUB " + (SubSystem ?? "----");
            if (Hot > 0) s += "   " + Hot + " HOT";
            if (Over > 0) s += "   " + Over + " OVH";
            return s;
        }
    }

    /// <summary>The ship's railguns, torpedo launchers and point defence guns.</summary>
    public Group Rail, Torp, Pdc;

    /// <summary>Every one of those weapons on its own, railguns first, then torpedoes, then point defence: its state and
    /// its kind (0, 1, 2). IconCount of each array is in use.</summary>
    public GunState[] IconStates;
    public int[] IconKinds;
    public int IconCount;
    /// <summary>Each weapon's heat, as a share of the heat at which it overheats (0 to 1); and the level marked on its
    /// bar: where its fire starts to slow, or, once overheated, where it may fire again. Null: heat isn't known.</summary>
    public float[] IconHeat, IconMark;
    /// <summary>Each weapon is firing slowly from heat.</summary>
    public bool[] IconHot;
    /// <summary>Each weapon's own block icon (the game's picture of the block), where known.</summary>
    public string[] IconTextures;
    /// <summary>Each weapon's short name from its Custom Data ("overlay label = RG1"), drawn over its icon; null or empty: none.</summary>
    public string[] IconLabels;
    /// <summary>How full each weapon's magazine is (0 to 1), and whether it is reloading; below 0: not known. Null: no ammo bars.</summary>
    public float[] IconAmmo;
    public bool[] IconLoading;

    /// <summary>The most letters a weapon's short name keeps.</summary>
    public const int LabelMax = 4;

    /// <summary>A weapon's short name from its Custom Data: the line "overlay label = RG1" (or "overlay label: RG1"),
    /// in capitals, cut to <see cref="LabelMax"/> letters. Null when there is none.</summary>
    public static string LabelFrom(string customData)
    {
        if (string.IsNullOrEmpty(customData) || customData.IndexOf("label", StringComparison.OrdinalIgnoreCase) < 0) return null;
        foreach (var raw in customData.Split('\n'))
        {
            var line = raw.Trim();
            int cut = line.IndexOfAny(new[] { '=', ':' });
            if (cut <= 0) continue;
            string k = line.Substring(0, cut).Trim().ToLowerInvariant().Replace('_', ' ');
            if (k != "overlay label") continue;
            string v = line.Substring(cut + 1).Trim().ToUpperInvariant();
            if (v.Length == 0) return null;
            return v.Length <= LabelMax ? v : v.Substring(0, LabelMax);
        }
        return null;
    }

    /// <summary>
    /// A weapon's ammo bar, w wide with its left end at x: filled to how full its magazine is; pale, amber when a quarter
    /// or less is left or it is reloading (then it fills as an outline only), red when it is empty.
    /// </summary>
    public static void AmmoBar(IMapCanvas c, float x, float y, float w, float h, float ammo, bool loading)
    {
        if (ammo < 0) return;
        ammo = Math.Min(1f, ammo);
        var empty = !loading && ammo <= 0;
        c.Rect(x, y, w, h, empty ? Red.WithAlpha(0.45f) : new MapColor(255, 255, 255, 46));
        if (loading) { float lw = Math.Max(1f, h * 0.35f); c.Line(x, y, x + w, y, lw, Amber); c.Line(x, y + h, x + w, y + h, lw, Amber); return; }
        if (ammo > 0) c.Rect(x, y, w * ammo, h, ammo <= 0.25f ? Amber : Pale);
    }

    /// <summary>How the icons are drawn: plain shapes, silhouettes, or each weapon's block icon from the game.</summary>
    public const int Plain = 0, Silhouettes = 1, Blocks = 2;
    public static readonly string[] IconStyles = { "Plain shapes", "Silhouettes", "Block previews" };

    public static readonly MapColor Green = MapColor.Rgb(0x4CD964), Amber = MapColor.Rgb(0xFFB020), Red = MapColor.Rgb(0xFF3B30), Grey = MapColor.Rgb(0x8A8F98),
        Orange = MapColor.Rgb(0xFF7A1A), Pale = MapColor.Rgb(0xE6E8EC);

    /// <summary>A weapon's colour at a look: green ready, amber loaded or loading, red empty or overheated, grey off or
    /// unknown; orange when it works but heat has slowed its fire.</summary>
    public static MapColor IconColor(GunState state, bool hot = false)
    {
        if (hot && state != GunState.Overheated && state != GunState.Empty && state != GunState.None) return Orange;
        switch (state)
        {
            case GunState.Overheated: return Red;
            case GunState.Ready: return Green;
            case GunState.Loaded: case GunState.Loading: return Amber;
            case GunState.Empty: return Red;
            default: return Grey;
        }
    }

    /// <summary>A weapon's state in a few letters, for under its icon.</summary>
    public static string IconText(GunState state, bool hot = false)
    {
        if (hot && state != GunState.Overheated && state != GunState.Empty && state != GunState.None) return "HOT";
        switch (state)
        {
            case GunState.Overheated: return "OVH";
            case GunState.Ready: return "RDY";
            case GunState.Loaded: return "LD";
            case GunState.Loading: return "RLD";
            case GunState.Empty: return "MT";
            case GunState.NotReady: return "NR";
            default: return "OFF";
        }
    }

    /// <summary>
    /// One weapon's icon, size across, centred at x, y: a shape of its own for each kind (0 railgun: an upright barrel
    /// with two prongs; 1 torpedo: a pointed dart; 2 point defence: a round turret), filled by its state (solid ready, a
    /// core loaded, a dot loading, struck through empty, a flame in it overheated, bare otherwise).
    /// </summary>
    public static void KindIcon(IMapCanvas c, int kind, float x, float y, float size, GunState state, MapColor col, int style = Plain, string texture = null)
    {
        float r = size / 2, w = Math.Max(1f, size / 7f);
        bool shapes = style != Plain;
        // the block's own picture, tinted by state (dimmer the less ready it is); the silhouette when there is none
        if (style == Blocks && c is IIconCanvas pics && pics.Icon(texture, x - r, y - r, size, size,
            col.WithAlpha(state == GunState.Ready ? 1f : state == GunState.Loaded ? 0.85f : state == GunState.Loading ? 0.65f : state == GunState.Empty || state == GunState.Overheated ? 0.75f : 0.5f)))
        {
            if (state == GunState.Loading) c.Line(x - r, y + r, x - r + size * 0.5f, y + r, w, col);   // half a bar: reloading
            shapes = false; kind = -1;
        }
        float fill = state == GunState.Ready ? 1f : state == GunState.Loaded ? 0.55f : state == GunState.Loading ? 0.25f : 0f;
        if (shapes && kind >= 0 && kind < WeaponShapes.All.Length)
        {
            // the weapon's silhouette, a little taller than the plain icon; the fill's strength is its state
            float a = state == GunState.Ready ? 0.6f : state == GunState.Loaded ? 0.32f : state == GunState.Loading ? 0.14f : 0f;
            WeaponShapes.Draw(c, kind, x, y, r * 1.12f, col.WithAlpha(a), col);
        }
        else if (kind < 0) { }
        else if (kind == 0)
        {
            // the barrel: a narrow body, the two rails standing out of its top
            float bw = size * 0.5f, top = y - r * 0.45f, bh = y + r - top;
            c.Line(x - bw / 2, top, x + bw / 2, top, w, col); c.Line(x + bw / 2, top, x + bw / 2, y + r, w, col);
            c.Line(x + bw / 2, y + r, x - bw / 2, y + r, w, col); c.Line(x - bw / 2, y + r, x - bw / 2, top, w, col);
            c.Line(x - bw / 2, y - r, x - bw / 2, top, w, col); c.Line(x + bw / 2, y - r, x + bw / 2, top, w, col);
            if (fill > 0) { float cy = top + bh / 2; c.Rect(x - bw / 2 * fill, cy - bh / 2 * fill, bw * fill, bh * fill, col); }
        }
        else if (kind == 1)
        {
            // the dart: a triangle, point up
            float hw = r * 0.85f;
            c.Line(x, y - r, x + hw, y + r, w, col); c.Line(x + hw, y + r, x - hw, y + r, w, col); c.Line(x - hw, y + r, x, y - r, w, col);
            if (fill > 0)
            {
                // a smaller triangle about the same centre, built from rows
                float cy = y + r / 3, fh = size * fill, ftop = cy - fh * 2 / 3;
                int rows = Math.Max(2, (int)Math.Ceiling(fh));
                for (int i = 0; i < rows; i++)
                {
                    float k = (i + 0.5f) / rows, half = hw * fill * k, ly = ftop + fh * k;
                    c.Line(x - half, ly, x + half, ly, fh / rows + 0.6f, col);
                }
            }
        }
        else if (kind == 2)
        {
            // the turret: round
            for (int i = 0; i < 12; i++)
            {
                double p = Math.PI / 6 * i, q = p + Math.PI / 6;
                c.Line(x + r * (float)Math.Cos(p), y + r * (float)Math.Sin(p), x + r * (float)Math.Cos(q), y + r * (float)Math.Sin(q), w, col);
            }
            if (fill > 0) c.Disc(x, y, Math.Max(1f, r * fill), col);
        }
        if (state == GunState.Empty) c.Line(x - r * 1.15f, y + r * 1.15f, x + r * 1.15f, y - r * 1.15f, w, col);
        if (state == GunState.Overheated)
        {
            // a flame: a round base drawn to a point
            float fr = r * 0.34f, by = y + r * 0.3f;
            c.Disc(x, by, fr, col);
            int rows = Math.Max(2, (int)Math.Ceiling(r * 0.8f));
            for (int i = 0; i < rows; i++)
            {
                float k = (i + 0.5f) / rows, ly = by - r * 0.8f * (1 - k);
                c.Line(x - fr * k, ly, x + fr * k, ly, r * 0.8f / rows + 0.6f, col);
            }
        }
    }

    /// <summary>
    /// A weapon's heat bar, w wide with its left end at x: filled to its heat, pale while it fires freely, orange once
    /// heat slows it, red when it has overheated, with a notch at <paramref name="mark"/> (nothing while it is cold).
    /// </summary>
    public static void HeatBar(IMapCanvas c, float x, float y, float w, float h, float heat, float mark, bool hot, bool over)
    {
        if (!(heat >= 0.01f)) return;
        heat = Math.Min(1f, heat);
        c.Rect(x, y, w, h, new MapColor(255, 255, 255, 46));
        c.Rect(x, y, w * heat, h, over ? Red : hot ? Orange : Pale);
        if (mark > 0 && mark < 1) c.Rect(x + w * mark - 0.5f, y - h * 0.5f, Math.Max(1f, h * 0.4f), h * 2, new MapColor(255, 255, 255, 220));
    }

    /// <summary>
    /// The icons under the window: one per weapon, each kind in its own shape, centred under it. They go in one row
    /// with a gap between kinds while that fits at full size; when it does not (two railguns, four torpedo launchers and
    /// twelve point defence guns with letters, say) each kind the ship has gets a row of its own, and only then do the
    /// icons shrink. With <paramref name="labels"/> each has its state in a few letters under it. A weapon with heat in it
    /// has a heat bar under its icon. <paramref name="style"/>: plain shapes, the weapons' silhouettes, or each weapon's own
    /// block icon from the game (larger, so more of them go a row per kind).
    /// <paramref name="top"/>: the window's bottom edge on the screen; nothing is drawn wider than the window.
    /// Returns the height they take; with <paramref name="measure"/> nothing is drawn.
    /// </summary>
    public static float DrawIcons(IMapCanvas c, float left, float top, float width, float u, TargetInfo v, bool labels = false, int style = Plain, bool measure = false)
        => DrawIcons(c, left, top, width, u, v, labels, style, measure, out _);

    /// <summary>The same, giving the width of their backing too (centred in <paramref name="width"/>).</summary>
    public static float DrawIcons(IMapCanvas c, float left, float top, float width, float u, TargetInfo v, bool labels, int style, bool measure, out float drawnWidth)
    {
        drawnWidth = 0;
        bool shapes = style != Plain;
        int n = v.IconStates == null || v.IconKinds == null ? 0 : Math.Min(v.IconCount, Math.Min(v.IconStates.Length, v.IconKinds.Length));
        if (n <= 0 || width <= 8) return 0;
        // the runs of one kind, and the longest of them
        int runs = 1, longest = 1, run = 1;
        for (int i = 1; i < n; i++)
        {
            if (v.IconKinds[i] != v.IconKinds[i - 1]) { runs++; run = 0; }
            if (++run > longest) longest = run;
        }
        // each icon takes its size and a gap (wider when there are letters under it); a break between kinds takes one more size
        bool anyName = false;
        if (v.IconLabels != null) for (int i = 0; i < Math.Min(n, v.IconLabels.Length) && !anyName; i++) anyName = !string.IsNullOrEmpty(v.IconLabels[i]);
        float spread = style == Blocks ? (labels || anyName ? 1.5f : 1.2f) : labels || anyName ? 2.1f : 1.5f, full = (style == Blocks ? 13 : 8) * u, pad = 4 * u, room = width - 2 * pad;
        float size = Math.Min(full, room / (n * spread - (spread - 1) + (runs - 1)));
        bool split = runs > 1 && size < full - 0.01f;
        if (split) size = Math.Min(full, room / (longest * spread - (spread - 1)));
        // a big ship (a Cruiser or Battleship has dozens of launchers): a run too long for one row wraps onto more,
        // so the icons keep a readable size instead of shrinking away
        int cols = int.MaxValue, rowCount = split ? runs : 1;
        float least = Math.Min(full, 4 * u);
        if (size < least)
        {
            split = true;
            cols = Math.Max(1, (int)((room + least * (spread - 1)) / (least * spread)));
            size = Math.Min(full, room / (Math.Min(cols, longest) * spread - (spread - 1)));
            rowCount = 0;
            for (int i = 0; i < n;)
            {
                int end = i + 1;
                while (end < n && v.IconKinds[end] == v.IconKinds[i]) end++;
                rowCount += (end - i + cols - 1) / cols;
                i = end;
            }
            longest = Math.Min(longest, cols);
        }
        if (size < 2) return 0;
        float step = size * spread, t = size * (style == Blocks ? 0.4f : 0.7f);
        bool words = labels && t >= 5;   // letters too small to read are left out
        // room for the heat bars whenever heat is known, so the rows don't jump as guns warm up; the ammo bars over them
        bool heat = v.IconHeat != null && v.IconHeat.Length >= n;
        bool ammo = v.IconAmmo != null && v.IconAmmo.Length >= n;
        bool named = false;
        if (v.IconLabels != null && v.IconLabels.Length >= n) for (int i = 0; i < n && !named; i++) named = !string.IsNullOrEmpty(v.IconLabels[i]);
        float lt = Math.Max(t, 7 * u * (style == Blocks ? 0.9f : 0.8f)), nameH = named ? lt + 1.5f * u : 0;
        float barH = heat || ammo ? Math.Max(2f, size * 0.2f) : 0, barGap = heat || ammo ? Math.Max(1f, size * 0.2f) : 0;
        float bars = (heat ? barH : 0) + (ammo ? barH : 0) + (heat && ammo ? Math.Max(1f, size * 0.1f) : 0);
        float rowH = nameH + size + barGap + bars + (words ? t + 1.5f * u : 0), gapY = pad * (shapes ? 0.95f : 0.75f);
        if (shapes) barGap += size * 0.08f;
        int rows = rowCount;
        float most = split ? longest * step - size * (spread - 1) : n * step - size * (spread - 1) + (runs - 1) * size;
        float back = Math.Min(width, most + 2 * pad), height = rows * rowH + (rows + 1) * gapY;
        drawnWidth = back;
        if (measure) return height;
        c.Rect(left + (width - back) / 2, top, back, height, new MapColor(0, 0, 0, 150));
        float y = top + gapY + nameH + size / 2;
        for (int i = 0; i < n;)
        {
            // one row: a run of one kind when split, everything otherwise
            int end = i + 1;
            while (end < n && (!split || v.IconKinds[end] == v.IconKinds[i]) && end - i < cols) end++;
            float w = split ? (end - i) * step - size * (spread - 1) : most;
            float x = left + (width - w) / 2 + size / 2;
            for (int k = i; k < end; k++)
            {
                if (k > i && v.IconKinds[k] != v.IconKinds[k - 1]) x += size;
                bool hot = v.IconHot != null && k < v.IconHot.Length && v.IconHot[k];
                var col = IconColor(v.IconStates[k], hot);
                KindIcon(c, v.IconKinds[k], x, y, size, v.IconStates[k], col, style, v.IconTextures != null && k < v.IconTextures.Length ? v.IconTextures[k] : null);
                if (named && !string.IsNullOrEmpty(v.IconLabels[k])) c.Text(v.IconLabels[k], x, y - size / 2 - 1.5f * u - lt, lt, Pale, TextAnchor.Center);
                float by = y + size / 2 + barGap;
                if (ammo) { AmmoBar(c, x - size / 2, by, size, barH, v.IconAmmo[k], v.IconLoading != null && k < v.IconLoading.Length && v.IconLoading[k]); by += barH + Math.Max(1f, size * 0.1f); }
                if (heat) HeatBar(c, x - size / 2, by, size, barH, v.IconHeat[k], v.IconMark != null && k < v.IconMark.Length ? v.IconMark[k] : 0, hot, v.IconStates[k] == GunState.Overheated);
                if (words) c.Text(IconText(v.IconStates[k], hot), x, y + size / 2 + barGap + bars + 1.5f * u, t, col, TextAnchor.Center);
                x += step;
            }
            y += rowH + gapY;
            i = end;
        }
        return height;
    }

    /// <summary>A weapon block's kind by its subtype: 0 railgun, 1 torpedo launcher, 2 point defence, -1 other.</summary>
    public static int Kind(string subtype)
    {
        if (string.IsNullOrEmpty(subtype)) return -1;
        if (subtype.StartsWith("sdx_railgun", StringComparison.OrdinalIgnoreCase)) return 0;
        if (subtype.StartsWith("sdx_torpedo", StringComparison.OrdinalIgnoreCase)) return 1;
        if (subtype.StartsWith("sdx_pdc", StringComparison.OrdinalIgnoreCase)) return 2;
        return -1;
    }

    /// <summary>WeaponCore weapons on the ship (0: nothing to show).</summary>
    public int Weapons;
    /// <summary>The fixed railguns' aim at the locked target, for its gauge (Has false: no gauge).</summary>
    public RailAim Aim;
    /// <summary>Their fire control mode and the subsystem they go for, over all weapons.</summary>
    public string Control, SubSystem;
    /// <summary>The player has painted a point on this target, and it is in the picture at PaintX, PaintY.</summary>
    public bool Paint;
    public float PaintX, PaintY;
    /// <summary>A weapon is set to fire at the painted point.</summary>
    public bool PaintUsed;
    /// <summary>The block at the painted point (may be empty).</summary>
    public string PaintName;
    /// <summary>How the painted point is drawn: 0 its mark and name, 1 the name only (a small dot marks the spot), 2 not at all.</summary>
    public int PaintMark;
    public static readonly string[] PaintMarks = { "Mark and name", "Name only", "Off" };

    /// <summary>One value when all agree, MIXED when they don't, null for none.</summary>
    public static string Fold(IEnumerable<string> values)
    {
        string one = null;
        foreach (var v in values)
        {
            if (string.IsNullOrEmpty(v)) continue;
            if (one == null) one = v;
            else if (!string.Equals(one, v, StringComparison.OrdinalIgnoreCase)) return "MIXED";
        }
        return one?.ToUpperInvariant();
    }

    /// <summary>The three lines near the bottom of the window: railguns, torpedoes, point defence. Empty without weapons.</summary>
    public string[] Lines()
    {
        if (Weapons <= 0) return new string[0];
        return new[] { Rail.Line("RAIL"), Torp.Line("TORP"), Pdc.Line("PDC") };
    }

    private Group At(int i) => i == 0 ? Rail : i == 1 ? Torp : Pdc;

    /// <summary>A block's name short enough for the window.</summary>
    public static string Short(string name, int max = 22)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        name = name.Trim().ToUpperInvariant();
        return name.Length <= max ? name : name.Substring(0, max - 1).TrimEnd() + ".";
    }

    /// <summary>Draws the line and the painted point's marker inside the window. u: the overlay's unit.</summary>
    /// <param name="room">From <see cref="DestOverlay.ReadoutRoom"/>: the lowest and rightmost the lines may reach (NaN: the box's own).</param>
    public static void Draw(IMapCanvas c, Box box, MapTheme th, float u, TargetInfo v, float roomBottom = float.NaN, float roomRight = float.NaN)
    {
        MapColor line = th.OverlayLine, trim = th.OverlayTrim, text = th.OverlayText;
        float t = 8 * u, w = Math.Max(1f, u);
        var words = v.Lines();
        if (words.Length > 0)
        {
            // a dark strip so the words read over any picture
            // a little above the bottom edge, where most styles keep their own words
            float stripBottom = box.Bottom - 14 * u, stripRight = box.Right;
            if (!float.IsNaN(roomBottom)) stripBottom = Math.Min(stripBottom, roomBottom);
            if (!float.IsNaN(roomRight) && roomRight > box.X + box.W * 0.5f) stripRight = Math.Min(stripRight, roomRight);
            float step = t + 3 * u, sh = step * words.Length + 3 * u, sy = stripBottom - sh;
            c.Rect(box.X, sy, stripRight - box.X, sh, new MapColor(0, 0, 0, 150));
            c.Line(box.X, sy, stripRight, sy, w, line.WithAlpha(0.5f));
            for (int i = 0; i < words.Length; i++)
            {
                var grp = v.At(i);
                // a kind the ship doesn't have, or with nothing ready, reads dimmer
                var ink = grp.Count <= 0 ? text.WithAlpha(0.35f) : grp.Known && grp.Ready <= 0 ? text.WithAlpha(0.6f) : text;
                c.Text(words[i], box.X + 5 * u, sy + 2.5f * u + i * step, t, ink);
            }
        }
        if (v.Aim.Has)
        {
            // the railguns' aim: a small gauge over the right end of the lines (or of where they would be)
            // at the right, clear of a style's side marks, sitting on the lines
            float gb = box.Bottom - 14 * u, gr = box.Right - 26 * u;
            if (!float.IsNaN(roomBottom)) gb = Math.Min(gb, roomBottom);
            if (words.Length > 0) gb -= (t + 3 * u) * words.Length + 3 * u;
            float gs = Math.Min(36 * u, box.H * 0.18f), gh = RailAim.Height(gs, u);
            RailAim.Draw(c, gr - gs, gb - gh - 3 * u, gs, u, th, v.Aim);
        }
        if (!v.Paint || v.PaintMark >= 2) return;
        // the painted point: a small crosshair with corner ticks, bright when a weapon fires at it
        var col = v.PaintUsed ? trim : line.WithAlpha(0.7f);
        float x = v.PaintX, y = v.PaintY, r = 7 * u, g = 2.5f * u, k = 3 * u;
        if (v.PaintMark == 1) { c.Disc(x, y, 1.5f * u, col); r = 2 * u; }
        else
        {
        c.Line(x - r, y, x - g, y, w, col); c.Line(x + g, y, x + r, y, w, col);
        c.Line(x, y - r, x, y - g, w, col); c.Line(x, y + g, x, y + r, w, col);
        c.Line(x - r, y - r, x - r + k, y - r, w, col); c.Line(x - r, y - r, x - r, y - r + k, w, col);
        c.Line(x + r, y - r, x + r - k, y - r, w, col); c.Line(x + r, y - r, x + r, y - r + k, w, col);
        c.Line(x - r, y + r, x - r + k, y + r, w, col); c.Line(x - r, y + r, x - r, y + r - k, w, col);
        c.Line(x + r, y + r, x + r - k, y + r, w, col); c.Line(x + r, y + r, x + r, y + r - k, w, col);
        }
        string label = string.IsNullOrEmpty(v.PaintName) ? "PAINT" : "PAINT  " + v.PaintName;
        float lw = c.TextWidth(label, t), gap = r + 3 * u;
        var paintInk = v.PaintUsed ? trim : text.WithAlpha(0.8f);
        // beside the mark, on whichever side has room; a name too long for either side goes under it, kept in the box
        if (x + gap + lw <= box.Right) c.Text(label, x + gap, y - t / 2, t, paintInk, TextAnchor.Left);
        else if (x - gap - lw >= box.X) c.Text(label, x - gap, y - t / 2, t, paintInk, TextAnchor.Right);
        else
        {
            float lx = Math.Max(box.X + 2 * u, Math.Min(x - lw / 2, box.Right - 2 * u - lw));
            float ly = y + gap + t <= box.Bottom ? y + gap : y - gap - t;
            c.Text(label, lx, ly, t, paintInk, TextAnchor.Left);
        }
    }
}
