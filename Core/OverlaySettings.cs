using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ProtogenCameraOverlays;

/// <summary>The three pictures an overlay goes over.</summary>
public enum Feed
{
    /// <summary>A camera block's own full-screen view.</summary>
    Camera,
    /// <summary>An LCD showing a camera through the Camera LCD plugin.</summary>
    Lcd,
    /// <summary>The Target View plugin's window.</summary>
    Target,
}

/// <summary>What to draw over one picture: the theme (its overlay colours), the style of marks and the noise.</summary>
public struct OverlayLook
{
    public MapTheme Theme;
    public FeedOverlay Style;
    public bool Noise;
}

/// <summary>The plugin's settings (game-free, so the tests can check them). Saved as key=value lines.</summary>
public sealed class OverlaySettings
{
    /// <summary>The setting value that means "the theme's own overlay".</summary>
    public const string OwnStyle = "Theme";

    public bool Enabled = true;
    public bool CameraView = true, CameraLcd = true, TargetView = true;
    /// <summary>Take the theme, its overlay style and its overlay colours from the SDX2 System Map plugin's settings when it has any.</summary>
    public bool FollowMap = true;
    /// <summary>The theme when the map isn't followed (or has no settings).</summary>
    public string Theme = "Protogen";
    /// <summary>Each picture's style of marks: <see cref="OwnStyle"/> or a <see cref="FeedOverlay"/> name.</summary>
    public string CameraOverlay = OwnStyle, LcdOverlay = OwnStyle, TargetOverlay = OwnStyle;
    public bool Noise = true;
    /// <summary>How solid the marks are (0.3 to 1).</summary>
    public float Opacity = 1;
    /// <summary>How often a moving LCD overlay is redrawn (2 to 20 a second).</summary>
    public int LcdFps = 10;
    /// <summary>Show the range to the ship's locked target when a camera looks at it.</summary>
    public bool ShowRange = true;
    /// <summary>A crosshair in the middle of cameras that look the way the ship flies.</summary>
    public bool Crosshair = true;
    /// <summary>Its style: <see cref="OwnStyle"/> (the theme in use) or a theme's name.</summary>
    public string CrosshairStyle = OwnStyle;
    /// <summary>Tie the crosshair to the ship's fixed railguns firing the camera's way: their window and their line.</summary>
    public bool Railguns = true;
    /// <summary>Add WeaponCore's own state for those guns: how many are ready to fire, and where their barrels point.</summary>
    public bool LiveGuns = true;
    /// <summary>On cameras: the zoom, and a line for each fixed gun firing the camera's way.</summary>
    public bool CameraDetails = true;
    /// <summary>A notice over the camera, Camera LCD and target window pictures when a railgun becomes ready to fire.</summary>
    public bool ReadyPopup = true;
    /// <summary>In the target window: the ship's weapons' fire control mode and subsystem, and the painted point.</summary>
    public bool FireControl = true;
    /// <summary>Under each weapon icon below the target window: its state in a few letters.</summary>
    public bool IconText;
    /// <summary>How the weapon icons below the target window are drawn: 0 plain shapes, 1 silhouettes of a railgun, a
    /// torpedo and a turret, 2 each weapon's own block icon from the game.</summary>
    public int IconStyle;
    /// <summary>The painted point in the target window: 0 its mark and the block's name, 1 the name only (with a small
    /// dot), 2 nothing.</summary>
    public int PaintMark;
    /// <summary>Under each weapon icon: a bar for how full its magazine is.</summary>
    public bool AmmoBars = true;
    /// <summary>In the target window: a gauge of where the target sits in the fixed railguns' steering window.</summary>
    public bool RailGauge = true;
    /// <summary>In third person in a seat: a marker where the ship's nose (the seat's forward) points.</summary>
    public bool NoseMarker = true;
    /// <summary>The nose marker's shape: the theme's own (OwnStyle) or a theme's name, set apart from the crosshair's.</summary>
    public string NoseStyle = OwnStyle;
    /// <summary>Where a camera's full-screen view draws its frame, gun lines and readouts: fractions of the display
    /// (left, top, width, height). Moved and resized by dragging it in the settings preview.</summary>
    public float CamX = DefCam[0], CamY = DefCam[1], CamW = DefCam[2], CamH = DefCam[3];
    public static readonly float[] DefCam = { 0.14f, 0.1f, 0.72f, 0.74f };
    /// <summary>The smallest the camera frame can be made (fraction of the display each way).</summary>
    public const float MinCam = 0.2f;
    /// <summary>On the HUD while flying the ship: a strip with an icon per weapon (its state, ammo and heat), and a panel
    /// of the ammo the ship's weapons load and how much of it is on board. Each is placed by the middle of its bottom edge
    /// (fractions of the display), above the toolbar by default; dragged in the settings preview.</summary>
    public bool WeaponStrip = true, AmmoTotals = true;
    public float StripX = DefStrip[0], StripY = DefStrip[1], AmmoX = DefAmmo[0], AmmoY = DefAmmo[1];
    public static readonly float[] DefStrip = { 0.5f, 0.875f }, DefAmmo = { 0.5f, 0.82f };
    /// <summary>The windows on the shared Protogen second screen: Target View's picture with its overlay, the weapon icons,
    /// and the ammo on board. Each is off by default.</summary>
    public PanelScreen SecondTarget = new PanelScreen(40), SecondWeapons = new PanelScreen(20), SecondAmmo = new PanelScreen(20);
    /// <summary>What the second screen's Target View window shows, each part on its own.</summary>
    public TargetParts SecondShows = TargetParts.All;
    /// <summary>How often the second screen's Target View window takes a new picture (5 to 30 a second).</summary>
    public int SecondFps = 15;

    /// <summary>A second-screen window's settings.</summary>
    public PanelScreen Panel(PanelKind k) => k == PanelKind.Target ? SecondTarget : k == PanelKind.Weapons ? SecondWeapons : SecondAmmo;

    /// <summary>Puts a HUD strip's anchor (the middle of its bottom edge) at x, y, kept on the display.</summary>
    public void SetStrip(bool ammo, float x, float y)
    {
        if (float.IsNaN(x + y)) return;
        x = Math.Max(0f, Math.Min(1f, x)); y = Math.Max(0.02f, Math.Min(1f, y));
        if (ammo) { AmmoX = x; AmmoY = y; } else { StripX = x; StripY = y; }
    }

    /// <summary>Puts the camera frame at that rect (fractions), kept on the display and no smaller than <see cref="MinCam"/>.</summary>
    public void SetCameraFrame(float x, float y, float w, float h)
    {
        if (float.IsNaN(x + y + w + h)) return;
        CamW = Math.Max(MinCam, Math.Min(1f, w)); CamH = Math.Max(MinCam, Math.Min(1f, h));
        CamX = Math.Max(0f, Math.Min(1f - CamW, x)); CamY = Math.Max(0f, Math.Min(1f - CamH, y));
    }

    /// <summary>The nose marker's style over a picture drawn in this theme (its own setting, apart from the crosshair's).</summary>
    public ThemeStyle NoseStyleFor(MapTheme theme) => IsOwn(NoseStyle) ? (theme?.Style ?? ThemeStyle.Chart) : MapTheme.Find(NoseStyle).Style;

    /// <summary>The crosshair's style over a picture drawn in this theme.</summary>
    public ThemeStyle CrosshairStyleFor(MapTheme theme) => IsOwn(CrosshairStyle) ? (theme?.Style ?? ThemeStyle.Chart) : MapTheme.Find(CrosshairStyle).Style;

    public bool On(Feed f) => Enabled && (f == Feed.Camera ? CameraView : f == Feed.Lcd ? CameraLcd : TargetView);

    public string StyleOf(Feed f) => f == Feed.Camera ? CameraOverlay : f == Feed.Lcd ? LcdOverlay : TargetOverlay;

    public void SetStyle(Feed f, string v)
    {
        if (f == Feed.Camera) CameraOverlay = v; else if (f == Feed.Lcd) LcdOverlay = v; else TargetOverlay = v;
    }

    /// <summary>
    /// What to draw over a picture. The theme: the LCD's own (its Custom Data), else the map's when followed, else the
    /// one set here. The style: the LCD's own, else this picture's setting, else the map's choice for its theme, else
    /// the theme's own.
    /// </summary>
    public OverlayLook Resolve(Feed feed, MapLook map = null, LcdOptions lcd = null)
    {
        bool fromMap = FollowMap && map != null && lcd?.Theme == null;
        var theme = lcd?.Theme ?? (fromMap ? map.Theme : MapTheme.Find(Theme));
        FeedOverlay style;
        if (lcd != null && lcd.Style.HasValue) style = lcd.Style.Value;
        else if (!IsOwn(StyleOf(feed)) && DestOverlay.TryParse(StyleOf(feed), out var set)) style = set;
        else if (fromMap && map.Overlay.HasValue) style = map.Overlay.Value;
        else style = DestOverlay.Default(theme.Style);
        bool noise = Noise && (!fromMap || map.Noise);
        return new OverlayLook { Theme = Faded(theme, Opacity), Style = style, Noise = noise };
    }

    private static bool IsOwn(string v) => string.IsNullOrWhiteSpace(v) || string.Equals(v.Trim(), OwnStyle, StringComparison.OrdinalIgnoreCase);

    // one faded copy per theme and opacity (the settings preview and every picture ask each frame)
    private static MapTheme fadedFrom, faded;
    private static float fadedK;
    private static readonly object fadeLock = new object();

    /// <summary>The theme with its overlay colours at this opacity (the theme itself at 1).</summary>
    public static MapTheme Faded(MapTheme theme, float k)
    {
        k = Math.Max(0.3f, Math.Min(1f, float.IsNaN(k) ? 1 : k));
        if (k >= 0.995f) return theme;
        lock (fadeLock)
        {
            if (ReferenceEquals(fadedFrom, theme) && fadedK == k) return faded;
            var t = MapTheme.Make(theme);
            foreach (var (key, _) in MapTheme.AllSlots) t.Set(key, theme.Get(key));
            foreach (var (key, _) in MapTheme.OverlaySlots) t.Set(key, theme.Get(key).WithAlpha(k));
            fadedFrom = theme; fadedK = k; faded = t;
            return t;
        }
    }

    // ---- file

    public static OverlaySettings Load(string path)
    {
        try { return File.Exists(path) ? Parse(File.ReadAllText(path)) : new OverlaySettings(); }
        catch { return new OverlaySettings(); }
    }

    public static OverlaySettings Parse(string text)
    {
        var s = new OverlaySettings();
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            int eq = line.IndexOf('=');
            if (line.Length == 0 || line[0] == '#' || eq <= 0) continue;
            string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
            switch (k)
            {
                case "Enabled": s.Enabled = B(v, true); break;
                case "CameraView": s.CameraView = B(v, true); break;
                case "CameraLcd": s.CameraLcd = B(v, true); break;
                case "TargetView": s.TargetView = B(v, true); break;
                case "FollowMap": s.FollowMap = B(v, true); break;
                case "Theme": s.Theme = MapTheme.Find(v).Name; break;
                case "CameraOverlay": s.CameraOverlay = Style(v); break;
                case "LcdOverlay": s.LcdOverlay = Style(v); break;
                case "TargetOverlay": s.TargetOverlay = Style(v); break;
                case "Noise": s.Noise = B(v, true); break;
                case "Opacity": s.Opacity = float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var o) ? o : 1; break;
                case "LcdFps": s.LcdFps = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var f) ? f : 10; break;
                case "ShowRange": s.ShowRange = B(v, true); break;
                case "Crosshair": s.Crosshair = B(v, true); break;
                case "CrosshairStyle": s.CrosshairStyle = MapTheme.Match(v)?.Name ?? OwnStyle; break;
                case "Railguns": s.Railguns = B(v, true); break;
                case "LiveGuns": s.LiveGuns = B(v, true); break;
                case "CameraDetails": s.CameraDetails = B(v, true); break;
                case "ReadyPopup": s.ReadyPopup = B(v, true); break;
                case "FireControl": s.FireControl = B(v, true); break;
                case "IconText": s.IconText = B(v, false); break;
                case "IconShapes": if (B(v, false) && s.IconStyle == 0) s.IconStyle = 1; break;   // the setting's older form
                case "IconStyle": { int n; if (int.TryParse(v, out n)) s.IconStyle = Math.Max(0, Math.Min(2, n)); } break;
                case "AmmoBars": s.AmmoBars = B(v, true); break;
                case "RailGauge": s.RailGauge = B(v, true); break;
                case "CameraFrame":
                {
                    var f4 = v.Split(',');
                    float[] n4 = new float[4];
                    bool ok = f4.Length == 4;
                    for (int i = 0; ok && i < 4; i++) ok = float.TryParse(f4[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out n4[i]);
                    if (ok) s.SetCameraFrame(n4[0], n4[1], n4[2], n4[3]);
                }
                break;
                case "WeaponStrip": s.WeaponStrip = B(v, true); break;
                case "AmmoTotals": s.AmmoTotals = B(v, true); break;
                case "WeaponStripAt": if (Pair(v, out float sx, out float sy)) s.SetStrip(false, sx, sy); break;
                case "AmmoTotalsAt": if (Pair(v, out float ax, out float ay)) s.SetStrip(true, ax, ay); break;
                case "NoseMarker": s.NoseMarker = B(v, true); break;
                case "NoseStyle": s.NoseStyle = MapTheme.Match(v)?.Name ?? OwnStyle; break;
                case "PaintMark": { int n; if (int.TryParse(v, out n)) s.PaintMark = Math.Max(0, Math.Min(2, n)); } break;
                case "SecondTarget": s.SecondTarget.Parse(v); break;
                case "SecondWeapons": s.SecondWeapons.Parse(v); break;
                case "SecondAmmo": s.SecondAmmo.Parse(v); break;
                case "SecondShows": s.SecondShows = SecondPaint.ParseParts(v, TargetParts.All); break;
                case "SecondFps": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.SecondFps = n; } break;
            }
        }
        s.Opacity = Math.Max(0.3f, Math.Min(1f, float.IsNaN(s.Opacity) ? 1 : s.Opacity));
        s.LcdFps = Math.Max(2, Math.Min(20, s.LcdFps));
        s.SecondFps = Math.Max(5, Math.Min(30, s.SecondFps));
        return s;
    }

    private static string Style(string v) => DestOverlay.TryParse(v, out var o) ? o.ToString() : OwnStyle;
    private static bool B(string v, bool def) => bool.TryParse(v, out var b) ? b : def;

    private static bool Pair(string v, out float x, out float y)
    {
        x = y = 0;
        var f = v.Split(',');
        return f.Length == 2 && float.TryParse(f[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
            && float.TryParse(f[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y);
    }

    public string Serialize()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Protogen Systems Camera Overlays settings. An overlay is Theme (the theme's own) or a style: " + string.Join(", ", Enum.GetNames(typeof(FeedOverlay))) + ".");
        void L(string k, object v) => sb.Append(k).Append('=').AppendLine(Convert.ToString(v, CultureInfo.InvariantCulture));
        L("Enabled", Enabled); L("CameraView", CameraView); L("CameraLcd", CameraLcd); L("TargetView", TargetView);
        L("FollowMap", FollowMap); L("Theme", Theme);
        L("CameraOverlay", CameraOverlay); L("LcdOverlay", LcdOverlay); L("TargetOverlay", TargetOverlay);
        L("Noise", Noise); L("Opacity", Opacity); L("LcdFps", LcdFps); L("ShowRange", ShowRange);
        L("Crosshair", Crosshair); L("CrosshairStyle", CrosshairStyle); L("Railguns", Railguns); L("LiveGuns", LiveGuns); L("CameraDetails", CameraDetails); L("ReadyPopup", ReadyPopup); L("FireControl", FireControl); L("IconText", IconText); L("IconStyle", IconStyle); L("PaintMark", PaintMark); L("AmmoBars", AmmoBars); L("RailGauge", RailGauge); L("NoseMarker", NoseMarker); L("NoseStyle", NoseStyle);
        L("WeaponStrip", WeaponStrip); L("AmmoTotals", AmmoTotals);
        L("WeaponStripAt", string.Format(CultureInfo.InvariantCulture, "{0:0.####},{1:0.####}", StripX, StripY));
        L("AmmoTotalsAt", string.Format(CultureInfo.InvariantCulture, "{0:0.####},{1:0.####}", AmmoX, AmmoY));
        L("SecondTarget", SecondTarget.Format()); L("SecondWeapons", SecondWeapons.Format()); L("SecondAmmo", SecondAmmo.Format());
        L("SecondShows", SecondPaint.FormatParts(SecondShows)); L("SecondFps", SecondFps);
        L("CameraFrame", string.Format(CultureInfo.InvariantCulture, "{0:0.####},{1:0.####},{2:0.####},{3:0.####}", CamX, CamY, CamW, CamH));
        return sb.ToString();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, Serialize());
    }
}

/// <summary>
/// The look set in the SDX2 System Map plugin (read from its settings file, never written): its theme with the palette
/// and colours chosen there, the overlay style picked for that theme, and its screen-noise switch.
/// </summary>
public sealed class MapLook
{
    public MapTheme Theme;
    /// <summary>The overlay picked for the theme there; null: the theme's own.</summary>
    public FeedOverlay? Overlay;
    public bool Noise = true;

    /// <summary>From the text of SDX2_SystemMap.ini; null when it names no theme.</summary>
    /// <summary>Whether the map's set for all ships says each ship keeps its own settings (the map's default: yes).</summary>
    public static bool PerShipOf(string text)
    {
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("PerShip=", StringComparison.Ordinal)) continue;
            return !bool.TryParse(line.Substring(8).Trim(), out var b) || b;
        }
        return true;
    }

    public static MapLook Parse(string text)
    {
        string theme = null;
        bool noise = true;
        var lines = new List<KeyValuePair<string, string>>();
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            int eq = line.IndexOf('=');
            if (line.Length == 0 || line[0] == '#' || eq <= 0) continue;
            string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
            if (k == "Theme") theme = v;
            else if (k == "FeedNoise") noise = !bool.TryParse(v, out var b) || b;
            else lines.Add(new KeyValuePair<string, string>(k, v));
        }
        if (string.IsNullOrWhiteSpace(theme)) return null;
        var look = MapTheme.Find(theme);
        MapTheme palette = null;
        FeedOverlay? overlay = null;
        var colors = new Dictionary<string, int>();
        foreach (var kv in lines)
        {
            if (Is(kv.Key, "Palette.", look.Name)) palette = MapTheme.Find(kv.Value);
            else if (Is(kv.Key, "Overlay.", look.Name)) { if (DestOverlay.TryParse(kv.Value, out var o)) overlay = o; }
            else if (kv.Key.StartsWith("Color." + look.Name + ".", StringComparison.OrdinalIgnoreCase))
            {
                if (MapTheme.ParseHex(kv.Value, out int rgb)) colors[kv.Key.Substring(7 + look.Name.Length)] = rgb;
            }
        }
        return new MapLook { Theme = MapTheme.Make(look, palette, colors), Overlay = overlay, Noise = noise };
    }

    private static bool Is(string key, string prefix, string theme) => string.Equals(key, prefix + theme, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// One LCD's own choice, from its Custom Data (beside the Camera LCD plugin's camera name):
///   overlay = off            no overlay on this LCD
///   overlay = ProtoHex       a style by name ("Tachi side arcs" works too), or a theme's own ("overlay = mcrn")
///   overlay theme = Tachi    the colours of another theme
/// A colon works in place of the equals sign.
/// </summary>
public sealed class LcdOptions
{
    /// <summary>The style set on the LCD (None for off); null: not set.</summary>
    public FeedOverlay? Style;
    /// <summary>The theme set on the LCD; null: not set.</summary>
    public MapTheme Theme;

    public static readonly LcdOptions None = new LcdOptions();

    public static LcdOptions Parse(string customData)
    {
        if (string.IsNullOrEmpty(customData) || customData.IndexOf("overlay", StringComparison.OrdinalIgnoreCase) < 0) return None;
        var o = new LcdOptions();
        foreach (var raw in customData.Split('\n'))
        {
            var line = raw.Trim();
            int cut = line.IndexOfAny(new[] { '=', ':' });
            if (cut <= 0) continue;
            string k = line.Substring(0, cut).Trim().ToLowerInvariant().Replace('_', ' '), v = line.Substring(cut + 1).Trim();
            if (k == "overlay theme") { o.Theme = MapTheme.Match(v) ?? o.Theme; continue; }
            if (k != "overlay") continue;
            string w = v.ToLowerInvariant();
            if (w == "off" || w == "none" || w == "no" || w == "false") { o.Style = FeedOverlay.None; continue; }
            if (StyleByName(v, out var style)) { o.Style = style; continue; }
            var th = MapTheme.Match(v);
            if (th != null) { o.Style = DestOverlay.Default(th.Style); o.Theme = o.Theme ?? th; }
        }
        return o.Style == null && o.Theme == null ? None : o;
    }

    /// <summary>A style by its enum name or its listed name, spaces and capitals aside.</summary>
    public static bool StyleByName(string text, out FeedOverlay style)
    {
        string w = Squash(text);
        foreach (var s in DestOverlay.Styles)
            if (w == Squash(s.Style.ToString()) || w == Squash(s.Name)) { style = s.Style; return true; }
        style = FeedOverlay.None;
        return false;
    }

    private static string Squash(string s) => (s ?? "").Replace(" ", "").Replace("_", "").Replace("-", "").ToLowerInvariant();
}
