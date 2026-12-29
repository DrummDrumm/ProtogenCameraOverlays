using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace ProtogenCameraOverlays.Tests;

/// <summary>Checks the game-free code and renders every overlay to PNGs (the folder given, else "previews").</summary>
internal static class Program
{
    private static int failed, passed;

    private static void Check(bool ok, string what)
    {
        if (ok) { passed++; return; }
        failed++;
        Console.WriteLine("FAIL: " + what);
    }

    private static int Main(string[] args)
    {
        Settings();
        MapLooks();
        Lcd();
        string dir = args.Length > 0 ? args[0] : "previews";
        Directory.CreateDirectory(dir);
        Sheet(Path.Combine(dir, "styles.png"));
        var screen = new Box(1920 * 0.14f, 1080 * 0.1f, 1920 * 0.72f, 1080 * 0.74f);
        Single(Path.Combine(dir, "camera-fullscreen.png"), 1920, 1080, screen, 1080 / 460f, FeedOverlay.ProtoHex, MapTheme.Protogen, "Bow Camera", double.NaN, false, "CAM");
        Single(Path.Combine(dir, "camera-fullscreen-locked.png"), 1920, 1080, screen, 1080 / 460f, FeedOverlay.TachiLock, MapTheme.Tachi, "Bow Camera", 12400, true, "CAM");
        Single(Path.Combine(dir, "tynan.png"), 1920, 1080, new Box(0, 0, 1920, 1080), 1080 / 460f, FeedOverlay.Tynan, MapTheme.Opa, "Xaltewe", 5000, true, "CAM");
        Single(Path.Combine(dir, "tynan-lcd.png"), 512, 512, new Box(0, 0, 512, 512), 512 / 220f, FeedOverlay.Tynan, MapTheme.Opa, "Dock Cam 2", double.NaN, false, "CAM");
        Check(DestOverlay.TryParse("Tynan", out var ty) && ty == FeedOverlay.Tynan && LcdOptions.Parse("overlay = tynan").Style == FeedOverlay.Tynan, "Tynan style by name");
        Single(Path.Combine(dir, "lcd-512.png"), 512, 512, new Box(0, 0, 512, 512), 512 / 220f, FeedOverlay.OpaContact, MapTheme.Opa, "Dock Cam 2", double.NaN, false, "CAM");
        Single(Path.Combine(dir, "lcd-wide.png"), 1024, 512, new Box(0, 106, 1024, 300), 300 / 220f, FeedOverlay.UnnPlot, MapTheme.Unn, "Dock Cam 2", 850, true, "CAM");
        Single(Path.Combine(dir, "target-view.png"), 500, 500, new Box(0, 0, 500, 500), 500 / 220f, FeedOverlay.BelterTag, MapTheme.Belter, "TARGET", 31250, true, "TGT",
            new TargetInfo { Weapons = 12, Paint = true, PaintUsed = true, PaintX = 262, PaintY = 248, PaintName = TargetInfo.Short("Large Reactor"),
                Rail = new TargetInfo.Group { Count = 2, Ready = 1, Known = true, Control = "PAINTER", SubSystem = "POWER" },
                Torp = new TargetInfo.Group { Count = 4, Ready = 4, Known = true, Control = "AUTO", SubSystem = "THRUST" },
                Pdc = new TargetInfo.Group { Count = 6, Ready = 0, Known = true, Control = "AUTO", SubSystem = "ANY" } });
        Single(Path.Combine(dir, "target-view-tynan.png"), 500, 500, new Box(0, 0, 500, 500), 500 / 220f, FeedOverlay.Tynan, MapTheme.Opa, "TARGET", 9400, true, "TGT",
            new TargetInfo { Weapons = 14, Paint = true, PaintUsed = true, PaintX = 262, PaintY = 248, PaintName = TargetInfo.Short("Large Reactor"),
                Rail = new TargetInfo.Group { Count = 2, Ready = 0, Known = true, Control = "AUTO", SubSystem = "POWER" },
                Pdc = new TargetInfo.Group { Count = 12, Ready = 12, Known = true, Control = "AUTO", SubSystem = "OFFENSE" } });
        var cf = new OverlaySettings(); cf.SetCameraFrame(0.3f, 0.2f, 0.5f, 0.4f);
        var cf2 = OverlaySettings.Parse(cf.Serialize());
        Check(Math.Abs(cf2.CamX - 0.3f) < 1e-4 && Math.Abs(cf2.CamW - 0.5f) < 1e-4 && Math.Abs(cf2.CamH - 0.4f) < 1e-4, "camera frame round trip");
        var cf3 = new OverlaySettings(); cf3.SetCameraFrame(0.95f, -1f, 0.05f, 2f);
        Check(cf3.CamW == OverlaySettings.MinCam && cf3.CamH == 1f && cf3.CamY == 0f && Math.Abs(cf3.CamX + cf3.CamW - 1f) < 1e-4, "camera frame kept on the display, no smaller than the least");
        Check(OverlaySettings.Parse("CameraFrame=junk").CamX == OverlaySettings.DefCam[0], "a bad camera frame keeps the default");
        var nm = OverlaySettings.Parse(new OverlaySettings { NoseMarker = false, NoseStyle = "Tachi", CrosshairStyle = OverlaySettings.OwnStyle }.Serialize());
        Check(!nm.NoseMarker && nm.NoseStyle == "Tachi" && nm.CrosshairStyle == OverlaySettings.OwnStyle && new OverlaySettings().NoseMarker, "nose marker on by default, its style set apart from the crosshair's");
        var pm = OverlaySettings.Parse(new OverlaySettings { PaintMark = 1 }.Serialize());
        Check(pm.PaintMark == 1 && new OverlaySettings().PaintMark == 0 && OverlaySettings.Parse("PaintMark=9").PaintMark == 2, "painted point setting round trip, mark and name by default");
        Single(Path.Combine(dir, "target-view-paint-edge.png"), 500, 500, new Box(0, 0, 500, 500), 500 / 220f, FeedOverlay.ProtoHex, MapTheme.Protogen, "TARGET", 8200, true, "TGT",
            new TargetInfo { Weapons = 2, Paint = true, PaintX = 250, PaintY = 200, PaintName = TargetInfo.Short("Large Hydrogen Thruster Industrial"),
                Rail = new TargetInfo.Group { Count = 2, Ready = 2, Known = true, Control = "PAINTER", SubSystem = "ANY" } });
        Check(TargetInfo.LabelFrom("foo\noverlay label = rg1") == "RG1" && TargetInfo.LabelFrom("Overlay_Label: Forward Rail") == "FORW" && TargetInfo.LabelFrom("label = x") == null && TargetInfo.LabelFrom(null) == null, "weapon short names from Custom Data");
        Check(new RailAim { Has = true, Right = 3, Up = -4, InReach = true }.InArc && !new RailAim { Has = true, Right = 6, InReach = true }.InArc && !new RailAim { Has = true, Right = 1, InReach = false }.InArc
            && new RailAim { Has = true, Right = 1, InReach = false }.Words() == "OUT OF RANGE" && new RailAim { Has = true, Right = 6, Up = 0, InReach = true }.Words() == "6.0°", "railgun aim");
        new RailAim { Has = true, Right = 30, Up = 0 }.Dot(10, out float ax, out float ay, out bool aout);
        Check(aout && Math.Abs(ax - 10) < 0.01f && Math.Abs(ay) < 0.01f, "railgun aim pointer kept at the gauge's edge");
        var ao = OverlaySettings.Parse(new OverlaySettings { AmmoBars = false, RailGauge = false }.Serialize());
        Check(!ao.AmmoBars && !ao.RailGauge && new OverlaySettings().AmmoBars && new OverlaySettings().RailGauge, "ammo bars and aim gauge settings round trip, on by default");
        Single(Path.Combine(dir, "target-view-aim.png"), 500, 500, new Box(0, 0, 500, 500), 500 / 220f, FeedOverlay.Tynan, MapTheme.Opa, "TARGET", 4200, true, "TGT",
            new TargetInfo { Weapons = 14, Aim = new RailAim { Has = true, Guns = 2, Right = 2.4f, Up = -1.3f, InReach = true },
                Rail = new TargetInfo.Group { Count = 2, Ready = 2, Known = true, Control = "AUTO", SubSystem = "POWER" },
                Pdc = new TargetInfo.Group { Count = 12, Ready = 12, Known = true, Control = "AUTO", SubSystem = "OFFENSE" } });
        Icons(Path.Combine(dir, "target-icons.png"));
        AmmoIcons(Path.Combine(dir, "target-icons-ammo.png"));
        HudStripChecks(Path.Combine(dir, "hud-strips.png"));
        SecondScreenChecks(dir);
        Single(Path.Combine(dir, "target-view-auto.png"), 500, 500, new Box(0, 0, 500, 500), 500 / 220f, FeedOverlay.ProtoHex, MapTheme.Protogen, "TARGET", 8200, true, "TGT",
            new TargetInfo { Weapons = 4, Paint = true, PaintX = 300, PaintY = 210,
                Pdc = new TargetInfo.Group { Count = 4, Control = "AUTO", SubSystem = "ANY" } });
        Targets();
        Cameras();
        Single(Path.Combine(dir, "camera-details.png"), 1920, 1080, screen, 1080 / 460f, FeedOverlay.TachiLock, MapTheme.Tachi, "Zoom Camera", 5000, true, "CAM", null,
            new CameraInfo { Zoom = 4.2f, GunCount = 2, Guns = new[] { CameraInfo.GunLine(0, 2, GunState.Ready, true, "Auto", "Any"), CameraInfo.GunLine(1, 2, GunState.Loading, false, "Painter", "Power") } });
        Single(Path.Combine(dir, "railgun-ready.png"), 1920, 1080, screen, 1080 / 460f, FeedOverlay.TachiLock, MapTheme.Tachi, "Forward Camera", 5000, true, "CAM", null,
            new CameraInfo { Zoom = 1f, GunCount = 1, Guns = new[] { CameraInfo.GunLine(0, 1, GunState.Ready, true, "Auto", "Any") } }, new ReadyPopup { Text = ReadyPopup.Words(1, 1), Age = 0.8f });
        Single(Path.Combine(dir, "railgun-ready-target.png"), 500, 500, new Box(0, 0, 500, 500), 500 / 220f, FeedOverlay.ProtoHex, MapTheme.Protogen, "TARGET", 8200, true, "TGT",
            new TargetInfo { Weapons = 2, Rail = new TargetInfo.Group { Count = 2, Ready = 1, Known = true, Control = "AUTO", SubSystem = "ANY" } }, null, new ReadyPopup { Text = ReadyPopup.Words(1, 2), Age = 0.1f });
        Check(ReadyPopup.Words(1, 1) == "RAILGUN READY" && ReadyPopup.Words(2, 2) == "RAILGUNS READY" && ReadyPopup.Words(1, 2) == "RAILGUN READY  1/2" && ReadyPopup.Words(0, 2) == null, "ready notice words");
        Check(ReadyPopup.Due(true, 0, 1) && ReadyPopup.Due(true, 1, 2) && !ReadyPopup.Due(false, 0, 2) && !ReadyPopup.Due(true, 2, 2) && !ReadyPopup.Due(true, 2, 1), "ready notice only when the ready count rises, not on the first look");
        Check(ReadyPopup.Alpha(0) == 1 && ReadyPopup.Alpha(ReadyPopup.Seconds) == 0 && ReadyPopup.Alpha(ReadyPopup.Seconds - 0.3f) > 0.4f && ReadyPopup.Alpha(ReadyPopup.Seconds - 0.3f) < 0.6f
            && new ReadyPopup { Text = "X", Age = 1 }.Showing && !new ReadyPopup { Text = "X", Age = 3 }.Showing && !new ReadyPopup { Age = 1 }.Showing, "ready notice shows for a moment and fades");
        var rp = OverlaySettings.Parse(new OverlaySettings { ReadyPopup = false }.Serialize());
        Check(!rp.ReadyPopup && new OverlaySettings().ReadyPopup, "ready notice setting round trip, on by default");
        Crosshairs();
        CrossSheet(Path.Combine(dir, "crosshairs.png"));
        NoseMarks(Path.Combine(dir, "nose-markers.png"));
        Console.WriteLine(passed + " checks passed, " + failed + " failed. Previews in " + Path.GetFullPath(dir));
        return failed == 0 ? 0 : 1;
    }

    private static void Settings()
    {
        var s = new OverlaySettings { Theme = "Tachi", CameraOverlay = "UnnPlot", Opacity = 0.5f, LcdFps = 4, ShowRange = false, FollowMap = false, CameraLcd = false };
        var r = OverlaySettings.Parse(s.Serialize());
        Check(r.Theme == "Tachi" && r.CameraOverlay == "UnnPlot" && Math.Abs(r.Opacity - 0.5f) < 1e-4 && r.LcdFps == 4 && !r.ShowRange && !r.FollowMap && !r.CameraLcd && r.TargetView, "settings round trip");
        Check(OverlaySettings.Parse("Opacity=9").Opacity == 1, "opacity clamped");
        Check(OverlaySettings.Parse("LcdFps=900").LcdFps == 20 && OverlaySettings.Parse("LcdFps=0").LcdFps == 2, "fps clamped");
        Check(OverlaySettings.Parse("CameraOverlay=nonsense").CameraOverlay == OverlaySettings.OwnStyle, "unknown style falls back");
        Check(!r.On(Feed.Lcd) && r.On(Feed.Camera), "per-picture switches");
        Check(!new OverlaySettings { Enabled = false }.On(Feed.Camera), "master switch");

        var d = new OverlaySettings { FollowMap = false };
        Check(d.Resolve(Feed.Camera).Style == FeedOverlay.ProtoHex && ReferenceEquals(d.Resolve(Feed.Camera).Theme, MapTheme.Protogen), "default: Protogen's own");
        d.TargetOverlay = "ClassicRulers";
        Check(d.Resolve(Feed.Target).Style == FeedOverlay.ClassicRulers && d.Resolve(Feed.Lcd).Style == FeedOverlay.ProtoHex, "a style per picture");
        byte before = MapTheme.Protogen.OverlayLine.A;
        d.Opacity = 0.5f;
        var faded = d.Resolve(Feed.Camera).Theme;
        Check(!ReferenceEquals(faded, MapTheme.Protogen) && faded.OverlayLine.A < before && faded.OverlayLine.R == MapTheme.Protogen.OverlayLine.R, "opacity fades the overlay colours");
        Check(ReferenceEquals(faded, d.Resolve(Feed.Lcd).Theme), "faded theme is made once");
        Check(MapTheme.Protogen.OverlayLine.A == before, "the built-in theme is untouched");
        d.Noise = false;
        Check(!d.Resolve(Feed.Camera).Noise, "noise off");
    }

    private static void MapLooks()
    {
        Check(MapLook.Parse("") == null && MapLook.Parse("PipSize=3") == null, "no theme: no look");
        Check(MapLook.PerShipOf("Theme=OPA") && MapLook.PerShipOf("PerShip=True\r\n") && !MapLook.PerShipOf("Theme=OPA\r\nPerShip=False\r\n"),
            "the map keeps a theme per ship unless its PerShip is off");
        var m = MapLook.Parse("Theme=OPA\r\nFeedNoise=False\r\nOverlay.OPA=TachiArcs\r\nOverlay.Tachi=UnnPlot\r\nColor.OPA.OvLine=#FF0000\r\nColor.Tachi.OvLine=#00FF00\r\n");
        Check(m != null && m.Theme.Base == MapTheme.Opa && m.Overlay == FeedOverlay.TachiArcs && !m.Noise, "map look read");
        Check(m.Theme.OverlayLine.R == 255 && m.Theme.OverlayLine.G == 0, "map overlay colour read (its own theme's only)");
        var s = new OverlaySettings();
        var look = s.Resolve(Feed.Camera, m);
        Check(look.Style == FeedOverlay.TachiArcs && look.Theme.OverlayLine.R == 255 && !look.Noise, "map followed");
        s.CameraOverlay = "BelterTag";
        Check(s.Resolve(Feed.Camera, m).Style == FeedOverlay.BelterTag, "a set style beats the map's");
        s.FollowMap = false; s.CameraOverlay = OverlaySettings.OwnStyle;
        Check(s.Resolve(Feed.Camera, m).Style == FeedOverlay.ProtoHex && s.Resolve(Feed.Camera, m).Noise, "map not followed");
        var plain = MapLook.Parse("Theme=Tachi");
        Check(plain.Overlay == null && new OverlaySettings().Resolve(Feed.Lcd, plain).Style == FeedOverlay.TachiLock, "map theme's own style");
    }

    private static void Lcd()
    {
        Check(ReferenceEquals(LcdOptions.Parse("N:Bow Camera"), LcdOptions.None) && ReferenceEquals(LcdOptions.Parse(null), LcdOptions.None), "no options");
        Check(LcdOptions.Parse("Bow Camera\noverlay = off").Style == FeedOverlay.None, "overlay off");
        Check(LcdOptions.Parse("overlay: ProtoRing").Style == FeedOverlay.ProtoRing, "style by enum name, colon");
        Check(LcdOptions.Parse("Overlay = tachi side arcs").Style == FeedOverlay.TachiArcs, "style by listed name");
        var t = LcdOptions.Parse("overlay = mcrn");
        Check(t.Style == FeedOverlay.TachiLock && t.Theme == MapTheme.Tachi, "a theme's own by faction word");
        var o = LcdOptions.Parse("overlay_theme = belter\r\noverlay = ClassicCorners\r\n");
        Check(o.Theme == MapTheme.Belter && o.Style == FeedOverlay.ClassicCorners, "theme and style");
        Check(ReferenceEquals(LcdOptions.Parse("overlay = gibberish"), LcdOptions.None), "unknown value ignored");
        Check(ReferenceEquals(LcdOptions.Parse("My overlay camera"), LcdOptions.None), "a camera named overlay is no option");
        var s = new OverlaySettings();
        var map = MapLook.Parse("Theme=OPA");
        Check(s.Resolve(Feed.Lcd, map, o).Style == FeedOverlay.ClassicCorners && s.Resolve(Feed.Lcd, map, o).Theme == MapTheme.Belter, "the LCD's own choice wins");
        Check(s.Resolve(Feed.Lcd, map, LcdOptions.Parse("overlay = off")).Style == FeedOverlay.None, "off on one LCD");
        Check(Fmt.Dist(850) == "850 m" && Fmt.Dist(12400) == "12.4 km", "range format");
    }

    private static void Crosshairs()
    {
        const double fov = Math.PI / 3; // 60 degrees
        Check(Crosshair.Project(0, 0, 100, fov, 960, 540, 1080, out float x, out float y) && x == 960 && y == 540, "straight ahead lands in the middle");
        // the top edge of a 60-degree picture is 30 degrees up
        Crosshair.Project(0, Math.Tan(Math.PI / 6) * 100, 100, fov, 960, 540, 1080, out x, out y);
        Check(Math.Abs(y) < 0.01f && x == 960, "the picture's top edge");
        Crosshair.Project(10, 0, 100, fov, 960, 540, 1080, out x, out y);
        Check(x > 960 && y == 540, "right is right");
        Check(!Crosshair.Project(0, 0, -5, fov, 960, 540, 1080, out x, out y), "behind the camera");
        // a gun 5 m below the camera: its line lands under the middle, less so farther out
        Crosshair.Project(0, -5, 500, fov, 960, 540, 1080, out _, out float near);
        Crosshair.Project(0, -5, 8000, fov, 960, 540, 1080, out _, out float far);
        Check(near > far && far > 540 && far - 540 < 1, "parallax shrinks with range");
        float span = Crosshair.Span(Crosshair.GimbalDeg, fov, 1080);
        Check(Math.Abs(span - Math.Tan(5 * Math.PI / 180) / Math.Tan(Math.PI / 6) * 540) < 0.01 && span > 80 && span < 83, "the 5 degree window's size");
        Check(Crosshair.Span(5, 0, 1080) == 0, "no field of view: no window");

        var s = OverlaySettings.Parse(new OverlaySettings { Crosshair = false, CrosshairStyle = "Tachi", Railguns = false }.Serialize());
        Check(!s.Crosshair && s.CrosshairStyle == "Tachi" && !s.Railguns, "crosshair settings round trip");
        Check(s.CrosshairStyleFor(MapTheme.Opa) == ThemeStyle.Tachi, "a set crosshair style");
        Check(new OverlaySettings().LiveGuns && !OverlaySettings.Parse(new OverlaySettings { LiveGuns = false }.Serialize()).LiveGuns, "live gun state round trip, on by default");
        Check(new CrosshairView { Guns = 2, InArc = true }.Label() == "RAIL x2  IN ARC", "label without WeaponCore");
        Check(new CrosshairView { Guns = 2, Live = true, Known = 2, Ready = 2 }.Label() == "RAIL x2  RDY", "all guns ready");
        Check(new CrosshairView { Guns = 3, Live = true, Known = 3, Ready = 1, Tracking = true, InArc = true }.Label() == "RAIL x3  1/3 RDY  TRACK  IN ARC", "some guns ready, tracking");
        Check(new CrosshairView { Guns = 1, Live = true, Known = 1, Ready = 0 }.Label() == "RAIL  NOT RDY", "no gun ready");
        Check(new OverlaySettings().CrosshairStyleFor(MapTheme.Opa) == ThemeStyle.Contact && new OverlaySettings().Crosshair, "the theme's own crosshair, on by default");
        Check(OverlaySettings.Parse("CrosshairStyle=mcrn").CrosshairStyle == "Tachi" && OverlaySettings.Parse("CrosshairStyle=zzz").CrosshairStyle == OverlaySettings.OwnStyle, "crosshair style by word");
    }

    // ---- pictures

    /// <summary>Each theme's crosshair: plain, with the railguns' window, and with a locked target in the window at close range.</summary>
    private static void CrossSheet(string path)
    {
        const int w = 400, h = 225, pad = 8;
        var themes = MapTheme.All;
        using var bmp = new Bitmap(5 * (w + pad) + pad, themes.Length * (h + pad) + pad, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        using var c = new GdiCanvas();
        g.Clear(Color.FromArgb(18, 18, 22));
        c.Bind(g, bmp.Width, bmp.Height);
        for (int row = 0; row < themes.Length; row++)
            for (int col = 0; col < 5; col++)
            {
                var box = new Box(pad + col * (w + pad), pad + row * (h + pad), w, h);
                float u = Math.Max(1f, h / 220f), cx = box.X + w / 2f, cy = box.Y + h / 2f;
                var v = new CrosshairView { X = cx, Y = cy, GunX = cx, GunY = cy };
                if (col > 0) { v.Guns = Math.Min(col, 2); v.ArcW = v.ArcH = Crosshair.Span(Crosshair.GimbalDeg, Math.PI / 3, h) * 2.2f; }
                if (col == 2) { v.InArc = true; v.GunX = cx + 4; v.GunY = cy + 9; }
                // WeaponCore's state: one of two ready and steering onto a target; then none ready
                if (col == 3) { v.InArc = true; v.Live = true; v.Known = 2; v.Ready = 1; v.Tracking = true; v.AimX = cx + 22; v.AimY = cy - 13; v.States = CrosshairView.With(CrosshairView.With(0, 0, GunState.Ready), 1, GunState.Loaded); }
                // every state in a row: ready, loaded, loading, empty, not ready
                if (col == 4)
                {
                    v.Guns = 5; v.Live = true; v.Known = 5; v.Ready = 1; v.AimX = cx; v.AimY = cy;
                    var all = new[] { GunState.Ready, GunState.Loaded, GunState.Loading, GunState.Empty, GunState.NotReady };
                    for (int i = 0; i < all.Length; i++) v.States = CrosshairView.With(v.States, i, all[i]);
                }
                c.PushClip(box.X, box.Y, box.W, box.H);
                DestOverlay.Feed(c, box);
                Crosshair.Draw(c, themes[row], themes[row].Style, u, v, box);
                c.PopClip();
            }
        bmp.Save(path, ImageFormat.Png);
    }

    /// <summary>Every style twice: with a locked target in view (range, bright marks) and without.</summary>
    private static void Sheet(string path)
    {
        const int w = 400, h = 225, pad = 8, cols = 4;
        var cells = new List<(FeedOverlay, MapTheme, bool)>();
        foreach (var st in DestOverlay.Styles)
        {
            if (st.Style == FeedOverlay.None) continue;
            string n = st.Style.ToString();
            var th = n.StartsWith("Tachi") ? MapTheme.Tachi : n.StartsWith("Unn") ? MapTheme.Unn : n.StartsWith("Belter") ? MapTheme.Belter
                : n.StartsWith("Proto") ? MapTheme.Protogen : n.StartsWith("Opa") ? MapTheme.Opa : MapTheme.Classic;
            cells.Add((st.Style, th, true)); cells.Add((st.Style, th, false));
        }
        int rows = (cells.Count + cols - 1) / cols, i = 0;
        using var bmp = new Bitmap(cols * (w + pad) + pad, rows * (h + pad) + pad, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        using var c = new GdiCanvas();
        g.Clear(Color.FromArgb(18, 18, 22));
        c.Bind(g, bmp.Width, bmp.Height);
        foreach (var (style, th, locked) in cells)
        {
            var box = new Box(pad + i % cols * (w + pad), pad + i / cols * (h + pad), w, h);
            c.PushClip(box.X, box.Y, box.W, box.H);
            DestOverlay.Feed(c, box);
            DestOverlay.Draw(c, box, style, th, Math.Max(1f, h / 220f), "Bow Camera", locked ? 4820 : double.NaN, locked, true, 3.3, "CAM");
            c.PopClip();
            i++;
        }
        bmp.Save(path, ImageFormat.Png);
    }

    private static void Cameras()
    {
        Check(Math.Abs(CameraInfo.ZoomOf(1.0, 1.0) - 1) < 1e-4 && CameraInfo.ZoomOf(0.2, 1.0) > 5 && CameraInfo.ZoomOf(0, 1.0) == 0 && CameraInfo.ZoomOf(1.2, 1.0) == 1, "zoom from the field of view");
        Check(CameraInfo.ZoomText(1) == "ZOOM 100%" && CameraInfo.ZoomText(2.5f) == "ZOOM 250%" && CameraInfo.ZoomText(0) == "", "zoom as a percentage");
        Check(CameraInfo.GunLine(0, 2, GunState.Ready, true, "Auto", "Any") == "RAIL 1   RDY   TRACK   AUTO   SUB ANY", "a gun's line");
        Check(CameraInfo.GunLine(0, 1, GunState.None, true, null, null) == "RAIL" && CameraInfo.GunLine(1, 2, GunState.Empty, false, null, "Power") == "RAIL 2   EMPTY   SUB POWER", "one gun unnumbered, nothing without WeaponCore, an empty gun");
        Check(CameraInfo.StateText(GunState.Loaded) == "LOADED" && CameraInfo.StateText(GunState.Loading) == "LOADING" && CameraInfo.StateText(GunState.NotReady) == "NOT RDY", "state words");
        var cv = new CrosshairView { Known = 3, Ready = 1 };
        Check(cv.State(0) == GunState.Ready && cv.State(1) == GunState.NotReady && cv.State(3) == GunState.None, "gun states from the counts alone");
        cv.States = CrosshairView.With(CrosshairView.With(0, 0, GunState.Empty), 2, GunState.Loading);
        Check(cv.State(0) == GunState.Empty && cv.State(1) == GunState.NotReady && cv.State(2) == GunState.Loading, "gun states packed per gun");
        Check(!new CameraInfo().Any && new CameraInfo { Zoom = 1 }.Any, "nothing to draw without zoom or guns");
        var s = OverlaySettings.Parse(new OverlaySettings { CameraDetails = false }.Serialize());
        Check(!s.CameraDetails && new OverlaySettings().CameraDetails, "camera details setting round trip, on by default");
    }

    /// <summary>The row under the target window in every theme's shape: two railguns, four torpedoes, six point defence guns.</summary>
    /// <summary>Counts the rows of letters drawn (their distinct heights) and remembers their size.</summary>
    private sealed class RowCanvas : IMapCanvas
    {
        public readonly HashSet<int> Rows = new HashSet<int>(); public int Texts; public float Size;
        public void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0) { }
        public void Line(float x1, float y1, float x2, float y2, float width, MapColor col) { }
        public void Disc(float x, float y, float r, MapColor col) { if (!Lettered) Rows.Add((int)Math.Round(y)); }
        public void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left) { if (!Lettered) Rows.Clear(); Lettered = true; Texts++; Size = px; Rows.Add((int)Math.Round(y)); }
        private bool Lettered;
        public float TextWidth(string text, float px) => text.Length * px * 0.6f;
        public void PushClip(float x, float y, float w, float h) { }
        public void PopClip() { }
    }

    /// <summary>Takes any picture, and counts them.</summary>
    private sealed class PicCanvas : IMapCanvas, IIconCanvas
    {
        public int Pics; public string Last;
        public bool Icon(string texture, float x, float y, float w, float h, MapColor tint) { if (texture == null) return false; Pics++; Last = texture; return true; }
        public void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0) { }
        public void Line(float x1, float y1, float x2, float y2, float width, MapColor col) { }
        public void Disc(float x, float y, float r, MapColor col) { }
        public void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left) { }
        public float TextWidth(string text, float px) => 0;
        public void PushClip(float x, float y, float w, float h) { }
        public void PopClip() { }
    }

    private static void AmmoIcons(string path)
    {
        var st = new[] { GunState.Ready, GunState.Loading, GunState.Ready, GunState.Loaded, GunState.Empty, GunState.Ready, GunState.Ready };
        var kinds = new[] { 0, 0, 1, 1, 1, 2, 2 };
        var v = new TargetInfo { Weapons = 7, IconStates = st, IconKinds = kinds, IconCount = st.Length,
            IconLabels = new[] { "RG1", "RG2", "T1", null, "T3", "PD1", "PD2" },
            IconAmmo = new[] { 1f, 0f, 1f, 0.2f, 0f, 0.7f, 0.15f }, IconLoading = new[] { false, true, false, false, false, false, false },
            IconHeat = new[] { 0.6f, 0f, 0f, 0f, 0f, 0.3f, 0.9f }, IconMark = new[] { 0.7f, 0, 0, 0, 0, 0.7f, 0.7f }, IconHot = new bool[7] };
        using var bmp = new Bitmap(560, 330, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        using var c = new GdiCanvas();
        g.Clear(Color.FromArgb(40, 40, 46));
        c.Bind(g, bmp.Width, bmp.Height);
        float h1 = TargetInfo.DrawIcons(c, 10, 10, 540, 2.3f, v);
        float h2 = TargetInfo.DrawIcons(c, 10, 20 + h1, 540, 2.3f, v, true, TargetInfo.Silhouettes);
        TargetInfo.DrawIcons(c, 10, 30 + h1 + h2, 540, 2.3f, v, true, TargetInfo.Blocks);
        Check(h1 > 0 && h2 > h1, "icons with names and ammo bars take room");
        bmp.Save(path);
    }

    private static void SecondScreenChecks(string dir)
    {
        var d = new OverlaySettings();
        Check(!d.SecondTarget.On && !d.SecondWeapons.On && !d.SecondAmmo.On && d.SecondShows == TargetParts.All && d.SecondFps == 15, "second screen windows off by default, showing everything");
        var s = new OverlaySettings { SecondShows = TargetParts.Picture | TargetParts.Readout, SecondFps = 99 };
        s.SecondTarget.On = true; s.SecondTarget.Share = 55; s.SecondTarget.Auto = true; s.SecondTarget.Monitor = @"\\.\DISPLAY2";
        s.SecondAmmo.On = true; s.SecondAmmo.Fill = false;
        var r = OverlaySettings.Parse(s.Serialize());
        Check(r.SecondTarget.On && r.SecondTarget.Share == 55 && r.SecondTarget.Auto && r.SecondTarget.Monitor == @"\\.\DISPLAY2" && r.SecondTarget.Fill, "second screen Target View window round trip");
        Check(r.SecondAmmo.On && !r.SecondAmmo.Fill && !r.SecondWeapons.On, "second screen other windows round trip");
        Check(r.SecondShows == (TargetParts.Picture | TargetParts.Readout) && r.SecondFps == 30, "second screen parts round trip, rate kept in range");
        Check(OverlaySettings.Parse("SecondShows=None").SecondShows == TargetParts.None && OverlaySettings.Parse("SecondShows=junk").SecondShows == TargetParts.All, "parts: none, and a bad value keeps the default");
        Check(OverlaySettings.Parse("SecondTarget=True;5;x").SecondTarget.Share == 10 && OverlaySettings.Parse("SecondTarget=True;5;x").SecondTarget.Fill, "share kept in range, a bad part keeps its value");
        var pb = SecondPaint.PictureBox(1000, 500, 2f);
        Check(Math.Abs(pb.W / pb.H - 2f) < 0.02f && pb.X >= SecondPaint.Inset && pb.Bottom <= 500 - SecondPaint.Inset + 0.5f, "picture fitted inside the frame at its shape");

        var st = new[] { GunState.Ready, GunState.Loading, GunState.Ready, GunState.Empty, GunState.Ready, GunState.Ready, GunState.Loaded, GunState.Ready, GunState.Empty };
        var v = new TargetInfo { Weapons = 9, IconStates = st, IconKinds = new[] { 0, 0, 1, 1, 1, 1, 2, 2, 2 }, IconCount = st.Length,
            IconAmmo = new[] { 1f, 0f, 1f, 0f, 1f, 1f, 0.3f, 0.8f, 0f }, IconLoading = new[] { false, true, false, false, false, false, false, false, false },
            Paint = true, PaintUsed = true, PaintX = 0.55f, PaintY = 0.45f, PaintName = TargetInfo.Short("Large Reactor"), PaintMark = 0,
            Rail = new TargetInfo.Group { Count = 2, Ready = 1, Known = true, Control = "PAINTER", SubSystem = "POWER" },
            Torp = new TargetInfo.Group { Count = 4, Ready = 4, Known = true, Control = "AUTO", SubSystem = "THRUST" },
            Pdc = new TargetInfo.Group { Count = 3, Ready = 1, Known = true, Control = "AUTO", SubSystem = "ANY" } };
        var lines = new[] { new AmmoLine { Name = "Railgun Slug", Count = 6, Users = 2, Low = 2 }, new AmmoLine { Name = "Torpedo", Count = 3, Users = 4, Low = 4 }, new AmmoLine { Name = "PDC Box", Count = 0, Users = 3, Low = 3 } };
        void Render(string file, int w, int h, PanelFrame f)
        {
            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(bmp);
            using var c = new GdiCanvas();
            g.Clear(Color.Black);
            c.Bind(g, w, h);
            bool pic = false;
            if (f.Kind == PanelKind.Target && (f.Parts & TargetParts.Picture) != 0)
            {
                // a stand-in for Target View's picture: a dim gradient with a hull shape
                var b = SecondPaint.PictureBox(w, h, f.Aspect);
                using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(b.X, b.Y, b.W, b.H), Color.FromArgb(20, 26, 38), Color.FromArgb(4, 6, 10), 90f))
                    g.FillRectangle(br, b.X, b.Y, b.W, b.H);
                using (var hull = new SolidBrush(Color.FromArgb(90, 96, 104))) g.FillEllipse(hull, b.X + b.W * 0.3f, b.Y + b.H * 0.35f, b.W * 0.4f, b.H * 0.22f);
                pic = true;
            }
            if (f.Kind == PanelKind.Target) SecondPaint.Target(c, w, h, f, pic);
            else if (f.Kind == PanelKind.Weapons) SecondPaint.Weapons(c, w, h, f);
            else SecondPaint.Ammo(c, w, h, f);
            bmp.Save(Path.Combine(dir, file));
        }
        Render("second-target.png", 900, 620, new PanelFrame { Kind = PanelKind.Target, Theme = MapTheme.Protogen, Style = FeedOverlay.ProtoHex, Locked = true, Aspect = 16f / 10f, Dist = 14200, Info = v, Time = 1,
            Popup = new ReadyPopup { Text = "RAILGUN READY", Age = 0.5f } });
        Render("second-target-picture-only.png", 900, 620, new PanelFrame { Kind = PanelKind.Target, Theme = MapTheme.Protogen, Style = FeedOverlay.ProtoHex, Locked = true, Aspect = 16f / 10f, Dist = 14200, Info = v, Parts = TargetParts.Picture | TargetParts.Range });
        Render("second-target-nolock.png", 600, 400, new PanelFrame { Kind = PanelKind.Target, Theme = MapTheme.Tachi, Style = FeedOverlay.TachiLock, Locked = false, Note = "NO TARGET", Parts = TargetParts.All & ~TargetParts.Picture });
        Render("second-target-close.png", 600, 400, new PanelFrame { Kind = PanelKind.Target, Theme = MapTheme.Tachi, Style = FeedOverlay.TachiLock, Held = true, Dist = 56, Note = "TOO CLOSE\nFOR A PICTURE", Parts = TargetParts.All & ~TargetParts.Picture });
        Render("second-target-close-ruler.png", 600, 400, new PanelFrame { Kind = PanelKind.Target, Theme = MapTheme.All[0], Style = FeedOverlay.UnnPlot, Held = true, Dist = 56, Note = "TOO CLOSE\nFOR A PICTURE", Parts = TargetParts.All & ~TargetParts.Picture });
        Render("second-weapons.png", 700, 220, new PanelFrame { Kind = PanelKind.Weapons, Info = v, Labels = true });
        Render("second-weapons-tall.png", 300, 600, new PanelFrame { Kind = PanelKind.Weapons, Info = v, IconStyle = TargetInfo.Silhouettes });
        Render("second-ammo.png", 500, 300, new PanelFrame { Kind = PanelKind.Ammo, Ammo = lines, AmmoCount = lines.Length });
        Render("second-ammo-none.png", 400, 200, new PanelFrame { Kind = PanelKind.Ammo, Note = "NOT IN A SHIP" });
        using (var bmp = new Bitmap(10, 10))
        using (var g = Graphics.FromImage(bmp))
        using (var c = new GdiCanvas())
        {
            c.Bind(g, 300, 600);
            var a = SecondPaint.Inside(300, 600);
            float u = SecondPaint.FitWeapons(c, a, v, false, TargetInfo.Silhouettes);
            float ih = TargetInfo.DrawIcons(c, a.X, 0, a.W, u, v, false, TargetInfo.Silhouettes, true, out float iw);
            Check(ih <= a.H + 0.5f && iw <= a.W + 0.5f && u > 1, "weapon icons fit their window, larger than on the HUD");
        }
    }

    private static void HudStripChecks(string path)
    {
        var d = new OverlaySettings();
        Check(d.WeaponStrip && d.AmmoTotals, "HUD strips on by default");
        var hs = new OverlaySettings { WeaponStrip = false };
        hs.SetStrip(false, 0.3f, 0.7f); hs.SetStrip(true, 2f, -1f);
        var hr = OverlaySettings.Parse(hs.Serialize());
        Check(!hr.WeaponStrip && hr.AmmoTotals && Math.Abs(hr.StripX - 0.3f) < 1e-4 && Math.Abs(hr.StripY - 0.7f) < 1e-4, "HUD strip settings round trip");
        Check(hr.AmmoX == 1f && hr.AmmoY >= 0.02f, "HUD strip kept on the display");
        Check(OverlaySettings.Parse("WeaponStripAt=nonsense").StripX == OverlaySettings.DefStrip[0], "bad strip place keeps the default");

        Check(HudStrips.CountText(0) == "NONE" && HudStrips.CountText(12) == "12", "ammo count words");
        Check(HudStrips.CountColor(new AmmoLine { Count = 0, Low = 2 }).Equals(TargetInfo.Red)
            && HudStrips.CountColor(new AmmoLine { Count = 1, Low = 2 }).Equals(TargetInfo.Amber)
            && HudStrips.CountColor(new AmmoLine { Count = 2, Low = 2 }).Equals(TargetInfo.Pale), "ammo count colours: none red, low amber");

        var lines = new[]
        {
            new AmmoLine { Name = "Railgun Slug", Count = 6, Users = 2, Low = 2 },
            new AmmoLine { Name = "Torpedo", Count = 3, Users = 4, Low = 4 },
            new AmmoLine { Name = "PDC Box", Count = 0, Users = 6, Low = 6 },
        };
        var st = new[] { GunState.Ready, GunState.Loading, GunState.Ready, GunState.Empty, GunState.Ready, GunState.Ready, GunState.Loaded, GunState.Ready, GunState.Empty };
        var v = new TargetInfo { Weapons = 9, IconStates = st, IconKinds = new[] { 0, 0, 1, 1, 1, 1, 2, 2, 2 }, IconCount = st.Length,
            IconAmmo = new[] { 1f, 0f, 1f, 0f, 1f, 1f, 0.3f, 0.8f, 0f }, IconLoading = new[] { false, true, false, false, false, false, false, false, false } };
        using var bmp = new Bitmap(960, 300, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        using var c = new GdiCanvas();
        g.Clear(Color.FromArgb(40, 40, 46));
        c.Bind(g, bmp.Width, bmp.Height);
        float u = 300 / 460f * 2;
        var w = HudStrips.Weapons(c, 480, 280, HudStrips.StripRoom * 960, u, v, true, TargetInfo.Plain);
        var a = HudStrips.Ammo(c, 480, w.Y - 8, u, lines, lines.Length);
        Check(w.W > 0 && Math.Abs(w.Bottom - 280) < 0.5f && Math.Abs(w.X + w.W / 2 - 480) < 0.5f, "weapon strip sits on its anchor");
        Check(a.W > 0 && Math.Abs(a.Bottom - (w.Y - 8)) < 0.5f && Math.Abs(a.X + a.W / 2 - 480) < 0.5f, "ammo panel sits on its anchor");
        Check(HudStrips.Ammo(c, 0, 0, u, lines, 0).W == 0 && HudStrips.Weapons(c, 0, 0, 500, u, default, false, 0).W == 0, "nothing to show: nothing drawn");
        var m = HudStrips.Weapons(c, 480, 280, HudStrips.StripRoom * 960, u, v, true, TargetInfo.Plain, true);
        Check(m.W == w.W && m.H == w.H, "measuring a strip matches drawing it");
        bmp.Save(path);
    }

    private static void Icons(string path)
    {
        var st = new[] { GunState.Ready, GunState.Loading, GunState.Ready, GunState.Ready, GunState.Loaded, GunState.Empty,
            GunState.Ready, GunState.Ready, GunState.Empty, GunState.None, GunState.NotReady, GunState.Ready };
        var kinds = new[] { 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 2, 2 };
        var v = new TargetInfo { Weapons = 12, IconStates = st, IconKinds = kinds, IconCount = st.Length };
        using var bmp = new Bitmap(1050, 730, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        using var c = new GdiCanvas();
        g.Clear(Color.FromArgb(40, 40, 46));
        c.Bind(g, bmp.Width, bmp.Height);
        TargetInfo.DrawIcons(c, 10, 10, 540, 2.3f, v);
        TargetInfo.DrawIcons(c, 10, 60, 540, 2.3f, v, true);
        // a full warship (2 railguns, 4 torpedo launchers, 12 point defence guns) under a window too narrow for one row
        var fs = new GunState[18]; var fk = new int[18];
        for (int i = 0; i < 18; i++) { fk[i] = i < 2 ? 0 : i < 6 ? 1 : 2; fs[i] = i == 1 ? GunState.Loading : i == 4 ? GunState.Empty : i == 9 ? GunState.Loaded : i == 15 ? GunState.None : GunState.Ready; }
        // the point defence guns at every stage of heat: cold, warming, slowed, overheated and cooling
        var fh = new float[18]; var fm = new float[18]; var fhot = new bool[18];
        for (int i = 6; i < 18; i++) fm[i] = 0.8f;
        fh[7] = 0.2f; fh[8] = 0.45f; fh[10] = 0.7f; fh[11] = 0.86f; fhot[11] = true; fh[12] = 0.97f; fhot[12] = true;
        fh[13] = 1f; fs[13] = GunState.Overheated; fm[13] = 0.822f; fh[14] = 0.9f; fs[14] = GunState.Overheated; fm[14] = 0.822f; fh[16] = 0.6f; fhot[16] = true;
        var fleet = new TargetInfo { Weapons = 18, IconStates = fs, IconKinds = fk, IconCount = 18, IconHeat = fh, IconMark = fm, IconHot = fhot };
        float fu = 1.8f, fw = 250 * fu;
        TargetInfo.DrawIcons(c, 580, 10, fw, fu, fleet);
        TargetInfo.DrawIcons(c, 580, 66, fw, fu, fleet, true);
        // the same as silhouettes
        TargetInfo.DrawIcons(c, 10, 225, 540, 2.3f, v, false, TargetInfo.Silhouettes);
        TargetInfo.DrawIcons(c, 10, 285, 540, 2.3f, v, true, TargetInfo.Silhouettes);
        TargetInfo.DrawIcons(c, 580, 225, fw, fu, fleet, false, TargetInfo.Silhouettes);
        TargetInfo.DrawIcons(c, 580, 285, fw, fu, fleet, true, TargetInfo.Silhouettes);
        // and as the game's block icons (PNG copies made by Tools/export-block-icons.py; silhouettes without them)
        c.IconFolder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), "block-icons");
        string[] pics = { "sdx_railgunMcrnMediumFixed", "sdx_torpedoLauncherLightDouble", "sdx_pdcMcrn" };
        var vt = new string[st.Length]; for (int i = 0; i < vt.Length; i++) vt[i] = pics[kinds[i]] + ".dds";
        var ft = new string[18]; for (int i = 0; i < 18; i++) ft[i] = pics[fk[i]] + ".dds";
        v.IconTextures = vt; fleet.IconTextures = ft;
        TargetInfo.DrawIcons(c, 10, 440, 540, 2.3f, v, false, TargetInfo.Blocks);
        TargetInfo.DrawIcons(c, 10, 500, 540, 2.3f, v, true, TargetInfo.Blocks);
        TargetInfo.DrawIcons(c, 580, 440, fw, fu, fleet, false, TargetInfo.Blocks);
        TargetInfo.DrawIcons(c, 580, 570, fw, fu, fleet, true, TargetInfo.Blocks);
        var blocks = new PicCanvas(); TargetInfo.DrawIcons(blocks, 0, 0, 400, 2f, v, false, TargetInfo.Blocks);
        var none = new ProbeCanvas(); TargetInfo.DrawIcons(none, 0, 0, 400, 2f, v, false, TargetInfo.Blocks);
        Check(blocks.Pics == st.Length && blocks.Last == "sdx_pdcMcrn.dds" && none.Calls > st.Length, "block icons: each weapon's own picture, silhouettes where the canvas has none");
        var plain = new ProbeCanvas(); TargetInfo.DrawIcons(plain, 0, 0, 400, 2f, v);
        var shaped = new ProbeCanvas(); TargetInfo.DrawIcons(shaped, 0, 0, 400, 2f, v, false, TargetInfo.Silhouettes);
        Check(shaped.Calls > plain.Calls && shaped.MinX >= -0.5f && shaped.MaxX <= 400.5f && WeaponShapes.All.Length == 3, "weapon silhouettes draw inside the window's width");
        var sh = OverlaySettings.Parse(new OverlaySettings { IconStyle = 2 }.Serialize());
        Check(sh.IconStyle == 2 && new OverlaySettings().IconStyle == 0 && OverlaySettings.Parse("IconShapes=true").IconStyle == 1, "icon style setting round trip, plain by default, the older setting still read");
        var one = new RowCanvas(); TargetInfo.DrawIcons(one, 0, 0, fw, fu, new TargetInfo { Weapons = 18, IconStates = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat(GunState.Ready, 18)), IconKinds = fk, IconCount = 18 });
        var three = new RowCanvas(); TargetInfo.DrawIcons(three, 0, 0, fw, fu, fleet, true);
        Check(one.Rows.Count == 1 && three.Rows.Count == 3 && three.Texts == 18 && Math.Abs(three.Size - 0.7f * 8 * fu) < 0.01f, "2 railguns, 4 torpedoes, 12 PDCs: a row per kind at full size when one row does not fit");
        Check(TargetInfo.IconText(GunState.Ready, true) == "HOT" && TargetInfo.IconText(GunState.Overheated, true) == "OVH" && TargetInfo.IconText(GunState.Empty, true) == "MT" && TargetInfo.IconText(GunState.None, true) == "OFF", "heat letters: HOT while slowed, OVH overheated");
        Check(TargetInfo.IconColor(GunState.Ready, true).Equals(TargetInfo.Orange) && TargetInfo.IconColor(GunState.Overheated).Equals(TargetInfo.Red) && TargetInfo.IconColor(GunState.Ready).Equals(TargetInfo.Green), "heat colours: orange slowed, red overheated");
        var cold = new ProbeCanvas(); TargetInfo.HeatBar(cold, 0, 0, 20, 3, 0f, 0.8f, false, false);
        var warm = new ProbeCanvas(); TargetInfo.HeatBar(warm, 10, 0, 20, 3, 0.5f, 0.8f, false, false);
        Check(cold.Calls == 0 && warm.Calls == 3 && warm.MinX >= 9.5f && warm.MaxX <= 30.5f, "a heat bar only on a gun with heat, inside its width");
        Check(new TargetInfo.Group { Count = 8, Ready = 5, Known = true, Control = "Auto", SubSystem = "Any", Hot = 2, Over = 1 }.Line("PDC") == "PDC x8   5/8 RDY   Auto   SUB Any   2 HOT   1 OVH"
            && CameraInfo.StateText(GunState.Overheated) == "OVERHEAT", "heat in the point defence line");
        var pdcOnly = new RowCanvas(); TargetInfo.DrawIcons(pdcOnly, 0, 0, fw, fu, new TargetInfo { Weapons = 12, IconStates = new GunState[12], IconKinds = new[] { 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2 }, IconCount = 12 }, true);
        Check(pdcOnly.Rows.Count == 1, "only the kinds the ship has get a row");
        bmp.Save(path, ImageFormat.Png);
        Check(TargetInfo.IconColor(GunState.Ready).Equals(TargetInfo.Green) && TargetInfo.IconColor(GunState.Loaded).Equals(TargetInfo.Amber) && TargetInfo.IconColor(GunState.Loading).Equals(TargetInfo.Amber)
            && TargetInfo.IconColor(GunState.Empty).Equals(TargetInfo.Red) && TargetInfo.IconColor(GunState.None).Equals(TargetInfo.Grey) && TargetInfo.IconColor(GunState.NotReady).Equals(TargetInfo.Grey), "icon colours: green, amber, red, grey");
        // more weapons than fit at full size still stay inside the window's width
        var many = new TargetInfo { Weapons = 60, IconStates = new GunState[60], IconKinds = new int[60], IconCount = 60 };
        var probe = new ProbeCanvas();
        TargetInfo.DrawIcons(probe, 100, 0, 200, 2f, many);
        Check(probe.MaxX <= 300.5f && probe.MinX >= 99.5f && probe.Calls > 60, "sixty icons shrink to the window's width");
        // a full Cruiser: 1 turreted + 2 fixed railguns, 70 torpedo launchers, 26 PDCs on a narrow strip
        var ck = new int[99];
        for (int i = 0; i < 99; i++) ck[i] = i < 3 ? 0 : i < 73 ? 1 : 2;
        var cruiser = new TargetInfo { Weapons = 99, IconStates = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat(GunState.Ready, 99)), IconKinds = ck, IconCount = 99 };
        var crRows = new RowCanvas(); float crH = TargetInfo.DrawIcons(crRows, 0, 0, 200, 2f, cruiser);
        var crProbe = new ProbeCanvas(); TargetInfo.DrawIcons(crProbe, 100, 0, 200, 2f, cruiser);
        Check(crH > 0 && crRows.Rows.Count == 2 /* rows with PDC discs: the 26 wrap onto two */ && crProbe.Calls >= 99 && crProbe.MaxX <= 300.5f && crProbe.MinX >= 99.5f,
            "a Cruiser's 99 weapons wrap onto more rows instead of shrinking away");
        var lettered = new ProbeCanvas();
        TargetInfo.DrawIcons(lettered, 0, 0, 400, 2f, v, true);
        Check(lettered.Texts == st.Length && new ProbeCanvas().Texts == 0 && probe.Texts == 0, "letters under each icon only when asked for");
        Check(TargetInfo.IconText(GunState.Ready) == "RDY" && TargetInfo.IconText(GunState.Loading) == "RLD" && TargetInfo.IconText(GunState.Empty) == "MT" && TargetInfo.IconText(GunState.None) == "OFF", "icon letters");
        var so = OverlaySettings.Parse(new OverlaySettings { IconText = true }.Serialize());
        Check(so.IconText && !new OverlaySettings().IconText, "icon letters setting round trip, off by default");
    }

    /// <summary>Records how far drawing reaches.</summary>
    private sealed class ProbeCanvas : IMapCanvas
    {
        public float MinX = float.MaxValue, MaxX = float.MinValue, MinY = float.MaxValue, MaxY = float.MinValue; public int Calls, Texts;
        private void Tall(float a, float b) { MinY = Math.Min(MinY, Math.Min(a, b)); MaxY = Math.Max(MaxY, Math.Max(a, b)); }
        private void See(float a, float b) { Calls++; MinX = Math.Min(MinX, Math.Min(a, b)); MaxX = Math.Max(MaxX, Math.Max(a, b)); }
        public void Rect(float x, float y, float w, float h, MapColor col, float rotation = 0) { See(x, x + w); Tall(y, y + h); }
        public void Line(float x1, float y1, float x2, float y2, float width, MapColor col) { See(x1, x2); Tall(y1, y2); }
        public void Disc(float cx, float cy, float r, MapColor col) { See(cx - r, cx + r); Tall(cy - r, cy + r); }
        public void Text(string text, float x, float y, float px, MapColor col, TextAnchor anchor = TextAnchor.Left) { Texts++; }
        public float TextWidth(string text, float px) => 0;
        public void PushClip(float x, float y, float w, float h) { }
        public void PopClip() { }
    }

    private static void Targets()
    {
        Check(TargetInfo.Fold(new[] { "Auto", "Auto", null }) == "AUTO", "weapons that agree");
        Check(TargetInfo.Fold(new[] { "Auto", "Painter" }) == "MIXED", "weapons that differ");
        Check(TargetInfo.Fold(new string[0]) == null, "no weapons, no mode");
        var g = new TargetInfo.Group { Count = 2, Ready = 1, Known = true, Control = "MANUAL", SubSystem = "THRUST" };
        Check(g.Line("RAIL") == "RAIL x2   1/2 RDY   MANUAL   SUB THRUST", "a weapon line, some ready");
        g.Ready = 2; Check(g.Line("RAIL") == "RAIL x2   RDY   MANUAL   SUB THRUST", "a weapon line, all ready");
        g.Ready = 0; Check(g.Line("RAIL").Contains("NOT RDY"), "a weapon line, none ready");
        g.Known = false; Check(g.Line("PDC") == "PDC x2   MANUAL   SUB THRUST", "no readiness without WeaponCore's answer");
        Check(new TargetInfo.Group().Line("TORP") == "TORP   ----", "a kind the ship doesn't have");
        var three = new TargetInfo { Weapons = 2, Rail = g }.Lines();
        Check(new TargetInfo().Lines().Length == 0 && three.Length == 3 && three[0].StartsWith("RAIL x2") && three[1] == "TORP   ----" && three[2] == "PDC   ----", "three lines: rail, torpedo, point defence");
        Check(TargetInfo.Kind("sdx_railgunImprovisedLightFixed") == 0 && TargetInfo.Kind("sdx_torpedoLauncherLightDouble") == 1 && TargetInfo.Kind("sdx_pdcMcrnAdv") == 2 && TargetInfo.Kind("LargeBlockDrill") == -1 && TargetInfo.Kind(null) == -1, "weapon kinds by subtype");
        Check(TargetInfo.Kind("sdx_railgunImprovisedLightTurretedSlope") == 0 && TargetInfo.Kind("sdx_railgunUnnMediumTurretedSlopeMes") == 0 && TargetInfo.Kind("sdx_pdcUnnAdvHalfSlope") == 2,
            "the 45-degree sloped turreted railguns and coilgun (12-28 patch) are railguns");
        Check(TargetInfo.Short("  Large Reactor ") == "LARGE REACTOR" && TargetInfo.Short("A very long block name indeed, too long").Length <= 22 && TargetInfo.Short(null) == "", "block names kept short");
        var s = OverlaySettings.Parse(new OverlaySettings { FireControl = false }.Serialize());
        Check(!s.FireControl && new OverlaySettings().FireControl, "targeting setting round trip, on by default");
    }

    /// <summary>Each style's crosshair (top) and nose marker (under it), in each theme's overlay colours.</summary>
    public static void NoseMarks(string path)
    {
        var themes = MapTheme.All;
        int cell = 110, w = cell * themes.Length, h = 230;
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        using var c = new GdiCanvas();
        c.Bind(g, w, h);
        DestOverlay.Feed(c, new Box(0, 0, w, h));
        for (int i = 0; i < themes.Length; i++)
        {
            float x = cell * i + cell / 2f;
            Crosshair.Mark(c, themes[i], themes[i].Style, 40, x, 60);
            Crosshair.NoseMark(c, themes[i], themes[i].Style, 40, x, 160);
            c.Text(themes[i].Name, cell * i + 6, h - 22, 12, themes[i].OverlayText);
        }
        bmp.Save(path, ImageFormat.Png);
    }

    private static void Single(string path, int w, int h, Box box, float unit, FeedOverlay style, MapTheme th, string name, double dist, bool contact, string tag, TargetInfo? info = null, CameraInfo? cam = null, ReadyPopup? popup = null)
    {
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        using var c = new GdiCanvas();
        c.Bind(g, w, h);
        DestOverlay.Feed(c, new Box(0, 0, w, h));
        c.PushClip(box.X, box.Y, box.W, box.H);
        DestOverlay.Draw(c, box, style, th, unit, name, dist, contact, true, 3.3, tag);
        if (info.HasValue) { DestOverlay.ReadoutRoom(c, box, style, unit, out float rb, out float rr); TargetInfo.Draw(c, box, th, unit, info.Value, rb, rr); }
        if (cam.HasValue) CameraInfo.Draw(c, box, th, unit, cam.Value);
        if (popup.HasValue)
        {
            // the reticle is in the picture's middle, not the box's
            if (cam.HasValue) Crosshair.Mark(c, th, th.Style, 20 * unit, w / 2f, h / 2f);
            ReadyPopup.Draw(c, box, th, unit, popup.Value, w / 2f, h / 2f);
            var probe = new ProbeCanvas(); ReadyPopup.Draw(probe, box, th, unit, popup.Value, w / 2f, h / 2f);
            Check(probe.MaxY <= h / 2f - 11 * unit && probe.MinY >= h / 2f - 45 * unit && Math.Abs((probe.MinX + probe.MaxX) / 2 - w / 2f) < 1.5f, "ready notice sits just above the reticle: " + Path.GetFileName(path));
        }
        c.PopClip();
        bmp.Save(path, ImageFormat.Png);
    }
}
