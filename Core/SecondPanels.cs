using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProtogenCameraOverlays;

/// <summary>The parts of the Target View window on the second screen, each shown or hidden on its own.</summary>
[Flags]
public enum TargetParts
{
    None = 0,
    /// <summary>Target View's own picture of the target, copied from the game.</summary>
    Picture = 1,
    /// <summary>The overlay style's frame and marks.</summary>
    Marks = 2,
    /// <summary>The range to the locked target.</summary>
    Range = 4,
    /// <summary>The fire control lines (railguns, torpedoes, point defence).</summary>
    Readout = 8,
    /// <summary>The painted point and its block's name.</summary>
    Paint = 16,
    /// <summary>The fixed railguns' aim gauge.</summary>
    Gauge = 32,
    /// <summary>The railgun-ready notice.</summary>
    Popup = 64,
    /// <summary>The weapon icons along the bottom.</summary>
    Icons = 128,
    All = 255,
}

/// <summary>The three windows Camera Overlays puts on the shared Protogen second screen.</summary>
public enum PanelKind { Target, Weapons, Ammo }

/// <summary>
/// One second-screen window's own settings: on or off, its share of the screen beside the others (10-70 %), filling its
/// place without a border, hidden until it has something to show, and its monitor ("" automatic). Saved as one line.
/// </summary>
public sealed class PanelScreen
{
    public bool On;
    public int Share;
    public bool Fill = true;
    public bool Auto;
    public string Monitor = "";

    public PanelScreen(int share) { Share = share; }

    public PanelScreen Copy() => new PanelScreen(Share) { On = On, Fill = Fill, Auto = Auto, Monitor = Monitor };

    public static int ClampShare(int pct) => Math.Max(10, Math.Min(70, pct));

    /// <summary>"on;share;fill;auto;monitor".</summary>
    public string Format() => string.Join(";", On.ToString(), Share.ToString(CultureInfo.InvariantCulture), Fill.ToString(), Auto.ToString(), Monitor ?? "");

    /// <summary>Reads <see cref="Format"/>'s line; a part that doesn't read keeps its value.</summary>
    public void Parse(string v)
    {
        var f = (v ?? "").Split(';');
        if (f.Length > 0 && bool.TryParse(f[0].Trim(), out var on)) On = on;
        if (f.Length > 1 && int.TryParse(f[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var share)) Share = ClampShare(share);
        if (f.Length > 2 && bool.TryParse(f[2].Trim(), out var fill)) Fill = fill;
        if (f.Length > 3 && bool.TryParse(f[3].Trim(), out var auto)) Auto = auto;
        if (f.Length > 4) Monitor = f[4].Trim();
    }
}

/// <summary>
/// What a second-screen window shows, planned on the game thread a few times a second and painted on the window's own
/// thread (so nothing in it is changed after it is handed over).
/// </summary>
public sealed class PanelFrame
{
    public PanelKind Kind;
    public MapTheme Theme;
    public FeedOverlay Style;
    public bool Noise;
    public double Time;
    public TargetParts Parts = TargetParts.All;
    /// <summary>Target View is drawing a target now (its picture is fresh).</summary>
    public bool Locked;
    /// <summary>A target is locked, though Target View draws no picture of it (too close, or its window is off).</summary>
    public bool Held;
    /// <summary>The shape of Target View's picture (width over height).</summary>
    public float Aspect = 4f / 3f;
    public double Dist = double.NaN;
    /// <summary>The weapons; for the target window the painted point is in fractions of the picture (0 to 1).</summary>
    public TargetInfo Info;
    public ReadyPopup Popup;
    public bool Labels;
    public int IconStyle;
    public AmmoLine[] Ammo;
    public int AmmoCount;
    /// <summary>Said in the middle when there is nothing to show (null: nothing said). The target window's may have more lines.</summary>
    public string Note;
}

/// <summary>
/// Paints the second-screen windows (game-free: the tests render them). Each fills a w x h window inside its frame.
/// </summary>
public static class SecondPaint
{
    /// <summary>Room for the shared second screen's frame round the picture (pixels).</summary>
    public const int Inset = 8;

    public static readonly (TargetParts Part, string Name, string Tip)[] PartNames =
    {
        (TargetParts.Picture, "Target picture", "Target View's own picture of the locked target, copied from the game a number of times a second (Picture rate). It is as sharp as Target View's window in the game: make that bigger for a sharper picture."),
        (TargetParts.Marks, "Overlay marks", "The overlay style's frame and marks round the picture, in the theme's colours (as set for Target View on the Settings tab)."),
        (TargetParts.Range, "Range", "The range to the locked target."),
        (TargetParts.Readout, "Fire control lines", "Your railguns', torpedoes' and point defence's fire control mode, subsystem and how many are ready. Needs WeaponCore."),
        (TargetParts.Paint, "Painted point", "The point you painted on the target and its block's name (drawn as set in Painted point on the Settings tab)."),
        (TargetParts.Gauge, "Railgun aim gauge", "Where the target sits against your fixed railguns' line, as on the Settings tab."),
        (TargetParts.Popup, "Railgun ready notice", "RAILGUN READY for a couple of seconds when one of your railguns becomes ready to fire."),
        (TargetParts.Icons, "Weapon icons", "An icon per weapon along the bottom of the picture, coloured by its state (drawn as set on the Settings tab: style, letters, ammo bars)."),
    };

    /// <summary>The parts' names for the settings file, in <see cref="PartNames"/>' order.</summary>
    public static string FormatParts(TargetParts p)
    {
        var l = new List<string>();
        foreach (var (part, _, _) in PartNames) if ((p & part) != 0) l.Add(part.ToString());
        return l.Count == 0 ? "None" : string.Join(",", l);
    }

    public static TargetParts ParseParts(string v, TargetParts def)
    {
        if (string.IsNullOrWhiteSpace(v)) return def;
        var p = TargetParts.None;
        bool any = false;
        foreach (var raw in v.Split(','))
        {
            var t = raw.Trim();
            if (t.Equals("None", StringComparison.OrdinalIgnoreCase)) { any = true; continue; }
            if (Enum.TryParse(t, true, out TargetParts one) && Enum.IsDefined(typeof(TargetParts), one)) { p |= one; any = true; }
        }
        return any ? p & TargetParts.All : def;
    }

    /// <summary>The window's inside, within the frame.</summary>
    public static Box Inside(float w, float h) => new Box(Inset, Inset, Math.Max(0, w - 2 * Inset), Math.Max(0, h - 2 * Inset));

    /// <summary>Where the target's picture goes in a w x h window: as large as fits at its shape, in the middle.</summary>
    public static Box PictureBox(float w, float h, float aspect)
    {
        var a = Inside(w, h);
        if (a.W < 1 || a.H < 1) return a;
        if (float.IsNaN(aspect) || aspect < 0.2f || aspect > 5) aspect = 4f / 3f;
        float pw = Math.Min(a.W, a.H * aspect), ph = pw / aspect;
        return new Box((float)Math.Round(a.X + (a.W - pw) / 2), (float)Math.Round(a.Y + (a.H - ph) / 2), (float)Math.Round(pw), (float)Math.Round(ph));
    }

    /// <summary>
    /// The target window over its picture (already drawn at <see cref="PictureBox"/>, or not: then a dark box stands in).
    /// </summary>
    public static void Target(IMapCanvas c, float w, float h, PanelFrame f, bool pictureDrawn)
    {
        var box = PictureBox(w, h, f.Aspect);
        if (box.W < 48 || box.H < 48) return;
        var th = f.Theme ?? MapTheme.All[0];
        if (!pictureDrawn) c.Rect(box.X, box.Y, box.W, box.H, new MapColor(8, 11, 16, 255));
        float u = Math.Max(1f, box.H / 220f);
        c.PushClip(box.X, box.Y, box.W, box.H);
        var parts = f.Parts;
        if ((parts & TargetParts.Marks) != 0 && f.Style != FeedOverlay.None)
            DestOverlay.Draw(c, box, f.Style, th, u, "TARGET", (parts & TargetParts.Range) != 0 ? f.Dist : double.NaN, f.Locked || f.Held, f.Noise, f.Time, "TGT");
        else if ((parts & TargetParts.Range) != 0 && !double.IsNaN(f.Dist))
            c.Text(Fmt.Dist(f.Dist), box.Right - 6 * u, box.Y + 5 * u, 9 * u, th.OverlayText, TextAnchor.Right);
        if (!f.Locked && f.Note != null)
        {
            var lines = f.Note.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                c.Text(lines[i], box.X + box.W / 2, box.Y + box.H / 2 + (12 * i - 6 * lines.Length) * u, 10 * u, th.OverlayText.WithAlpha(0.7f), TextAnchor.Center);
        }

        var v = f.Info;
        bool icons = (parts & TargetParts.Icons) != 0 && v.Weapons > 0;
        float ih = icons ? TargetInfo.DrawIcons(c, box.X, box.Y, box.W, u, v, f.Labels, f.IconStyle, true) : 0;
        // the painted point: from fractions of the picture to the window
        if ((parts & TargetParts.Paint) != 0 && v.Paint) { v.PaintX = box.X + v.PaintX * box.W; v.PaintY = box.Y + v.PaintY * box.H; }
        else v.Paint = false;
        if ((parts & TargetParts.Gauge) == 0) v.Aim = default;
        if ((parts & TargetParts.Readout) == 0) v.Weapons = 0;   // no lines (the icons were measured above)
        if (v.Weapons > 0 || v.Aim.Has || v.Paint)
        {
            float roomBottom = float.NaN, roomRight = float.NaN;
            if ((parts & TargetParts.Marks) != 0 && f.Style != FeedOverlay.None) DestOverlay.ReadoutRoom(c, box, f.Style, u, out roomBottom, out roomRight);
            TargetInfo.Draw(c, new Box(box.X, box.Y, box.W, box.H - ih), th, u, v, roomBottom, roomRight);
        }
        if ((parts & TargetParts.Popup) != 0) ReadyPopup.Draw(c, box, th, u, f.Popup);
        c.PopClip();
        if (icons) TargetInfo.DrawIcons(c, box.X, box.Bottom - ih, box.W, u, f.Info, f.Labels, f.IconStyle);
    }

    /// <summary>The weapon icons, as large as fit the window.</summary>
    public static void Weapons(IMapCanvas c, float w, float h, PanelFrame f)
    {
        var a = Inside(w, h);
        if (a.W < 40 || a.H < 30) return;
        var v = f.Info;
        if (v.IconCount <= 0 || v.IconStates == null) { NoteIn(c, a, f.Note ?? "NO WEAPONS"); return; }
        float u = FitWeapons(c, a, v, f.Labels, f.IconStyle);
        float ih = TargetInfo.DrawIcons(c, a.X, 0, a.W, u, v, f.Labels, f.IconStyle, true);
        TargetInfo.DrawIcons(c, a.X, a.Y + (a.H - ih) / 2, a.W, u, v, f.Labels, f.IconStyle);
    }

    /// <summary>The largest unit the icons fit the box at (they also shrink to its width on their own).</summary>
    public static float FitWeapons(IMapCanvas c, Box a, TargetInfo v, bool labels, int style)
    {
        float h1 = TargetInfo.DrawIcons(c, a.X, 0, a.W, 1, v, labels, style, true);
        if (h1 <= 0) return 1;
        float u = Math.Max(0.5f, Math.Min(12f, a.H * 0.92f / h1));
        for (int i = 0; i < 6; i++)
        {
            float hu = TargetInfo.DrawIcons(c, a.X, 0, a.W, u, v, labels, style, true);
            if (hu <= a.H * 0.95f || hu <= 0) break;
            u *= a.H * 0.92f / hu;
        }
        return Math.Max(0.5f, u);
    }

    /// <summary>The ammo on board, as large as fits the window.</summary>
    public static void Ammo(IMapCanvas c, float w, float h, PanelFrame f)
    {
        var a = Inside(w, h);
        if (a.W < 40 || a.H < 30) return;
        if (f.Ammo == null || f.AmmoCount <= 0) { NoteIn(c, a, f.Note ?? "NO AMMO TO COUNT"); return; }
        var one = HudStrips.Ammo(c, 0, 0, 1, f.Ammo, f.AmmoCount, true);
        if (one.W <= 0) return;
        float u = Math.Max(0.5f, Math.Min(10f, Math.Min(a.W * 0.94f / one.W, a.H * 0.94f / one.H)));
        var at = HudStrips.Ammo(c, 0, 0, u, f.Ammo, f.AmmoCount, true);
        HudStrips.Ammo(c, a.X + a.W / 2, a.Y + (a.H + at.H) / 2, u, f.Ammo, f.AmmoCount);
    }

    private static void NoteIn(IMapCanvas c, Box a, string note)
    {
        float t = Math.Max(10f, Math.Min(22f, a.H / 8f));
        c.Text(note, a.X + a.W / 2, a.Y + a.H / 2 - t / 2, t, TargetInfo.Grey, TextAnchor.Center);
    }
}
