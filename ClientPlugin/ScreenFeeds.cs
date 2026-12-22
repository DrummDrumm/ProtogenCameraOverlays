using System;
using System.Diagnostics;
using Sandbox.Game.Entities;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics;
using VRageMath;

namespace ProtogenCameraOverlays;

/// <summary>
/// The two overlays drawn on the screen itself with the game's sprites: over a camera block's full-screen view, and over
/// the Target View plugin's window (which that plugin has already drawn into the picture by then).
/// </summary>
internal static class ScreenFeeds
{
    private static readonly GameCanvas canvas = new GameCanvas();

    /// <summary>From the game screen's Draw (main thread).</summary>
    public static void Draw()
    {
        var s = Plugin.Settings;
        if (!s.Enabled || MySession.Static == null) return;
        if (StarMapSignal.AnyMapOpen || UnderMenu) return;   // a Star Map full-screen map, or a menu, is up: nothing drawn over it
        var full = MyGuiManager.GetFullscreenRectangle();
        if (full.Width < 64 || full.Height < 64) return;
        try
        {
            if (s.CameraView) CameraView(s, full.Width, full.Height);
            if (s.TargetView) TargetView(s, full.Width, full.Height);
            if (s.NoseMarker) NoseMarker(s, full.Width, full.Height);
            if (s.WeaponStrip || s.AmmoTotals) HudStripsNow(s, full.Width, full.Height);
        }
        finally { canvas.EndClips(); }
    }

    /// <summary>
    /// A menu or another window has the focus (the pause menu, a terminal, a plugin's screen), as Docking Solutions,
    /// Virtual Displays, Damage Control and Suit HUD hide for it: the overlays would lie over its buttons. The game view,
    /// chat (the game's or a plugin's, by name), the shared Protogen cursor and these settings (they show the overlays
    /// behind them) don't count.
    /// </summary>
    private static bool UnderMenu
    {
        get
        {
            var focus = Sandbox.Graphics.GUI.MyScreenManager.GetScreenWithFocus();
            if (focus == null || focus is MyGuiScreenGamePlay) return false;
            var name = focus.GetFriendlyName() ?? "";
            return name != "ProtogenCameraOverlaysSettings" && name != "ProtogenCursor" && name.IndexOf("chat", StringComparison.OrdinalIgnoreCase) < 0;
        }
    }

    /// <summary>The camera frame on a w x h display: by default inside the screen's edge, clear of the game's own HUD in the corners.</summary>
    public static Box CameraBox(float w, float h)
    {
        var s = Plugin.Settings;
        return new Box(w * s.CamX, h * s.CamY, w * s.CamW, h * s.CamH);   // where the player put it (a setting)
    }

    /// <summary>The size of the marks on a full screen: finer than on a small window.</summary>
    public static float CameraUnit(float h) => Math.Max(1f, h / 460f);

    private static void CameraView(OverlaySettings s, float w, float h)
    {
        if (!(MySession.Static.CameraController is MyCameraBlock cam)) return;
        var look = s.Resolve(Feed.Camera, Plugin.Map);
        var world = cam.WorldMatrix;
        float fov = MySector.MainCamera?.FieldOfView ?? Links.FovOf(cam);
        if (look.Style != FeedOverlay.None)
        {
            bool contact = Links.LooksAtTarget(world.Translation, world.Forward, fov, out double dist);
            if (!s.ShowRange) dist = double.NaN;
            DestOverlay.Draw(canvas, CameraBox(w, h), look.Style, look.Theme, CameraUnit(h), Name(cam), dist, contact, look.Noise, Plugin.Now, "CAM");
        }
        var details = s.CameraDetails ? Guns.Details(cam, Plugin.Now, fov, s.Railguns, s.LiveGuns) : default;
        if (s.Crosshair && Guns.Crosshair(cam, Plugin.Now, s.Railguns, s.LiveGuns, fov, w / 2, h / 2, h, out var view))
        {
            view.LabelFloor = CameraInfo.Top(CameraBox(w, h), CameraUnit(h), details);   // the window's label stays clear of the details
            Crosshair.Draw(canvas, look.Theme, s.CrosshairStyleFor(look.Theme), CameraUnit(h), view, new Box(0, 0, w, h));
        }
        if (s.CameraDetails)
        {
            CameraInfo.Draw(canvas, CameraBox(w, h), look.Theme, CameraUnit(h), details);
            if (details.GunCount > 0) HudAreas.DrewGunLines(CameraInfo.Bounds(CameraBox(w, h), CameraUnit(h), details), w, h);
        }
        if (s.ReadyPopup) ReadyPopup.Draw(canvas, CameraBox(w, h), look.Theme, CameraUnit(h), Targeting.Popup(cam.CubeGrid, Plugin.Now), w / 2, h / 2);
    }

    /// <summary>
    /// In third person in a seat: a marker where the ship's nose (the seat's forward) points, since the game's crosshair
    /// isn't the nose there. Not in first person or a camera's view (the crosshair is), nor with the HUD hidden.
    /// </summary>
    private static void NoseMarker(OverlaySettings s, float w, float h)
    {
        if (!(MySession.Static.ControlledEntity is MyShipController seat) || !MyHud.IsVisible) return;
        var camCtl = MySession.Static.CameraController;
        if (camCtl == null || camCtl is MyCameraBlock || camCtl.IsInFirstPersonView) return;
        var cam = MySector.MainCamera;
        if (cam == null) return;
        var dir = Vector3D.TransformNormal(seat.WorldMatrix.Forward, cam.ViewMatrix);   // x right, y up, looking down -z
        if (!ProtogenCameraOverlays.Crosshair.Project(dir.X, dir.Y, -dir.Z, cam.FieldOfView, w / 2, h / 2, h, out float x, out float y)) return;
        if (x < 0 || x > w || y < 0 || y > h) return;
        var look = s.Resolve(Feed.Camera, Plugin.Map);
        ProtogenCameraOverlays.Crosshair.NoseMark(canvas, look.Theme, s.NoseStyleFor(look.Theme), 20 * CameraUnit(h), x, y);
    }

    /// <summary>
    /// The HUD strips while in a seat (or a turret, or a camera) of a ship with WeaponCore weapons: the weapon icons, and
    /// the ammo they load with how much of it is on board. Not with the HUD hidden.
    /// </summary>
    private static void HudStripsNow(OverlaySettings s, float w, float h)
    {
        if (!MyHud.IsVisible || !(MySession.Static.ControlledEntity?.Entity is MyCubeBlock seat)) return;
        var grid = seat.CubeGrid;
        float u = CameraUnit(h);
        if (s.WeaponStrip && Targeting.Strip(grid, Plugin.Now, out var info))
        {
            if (!s.AmmoBars) info.IconAmmo = null;
            var at = HudStrips.Weapons(canvas, s.StripX * w, s.StripY * h, HudStrips.StripRoom * w, u, info, s.IconText, s.IconStyle);
            if (at.W > 0) HudAreas.DrewStrip(false, at, w, h);
        }
        if (s.AmmoTotals && Targeting.Stock(grid, Plugin.Now, out var lines, out int count))
        {
            var at = HudStrips.Ammo(canvas, s.AmmoX * w, s.AmmoY * h, u, lines, count);
            if (at.W > 0) HudAreas.DrewStrip(true, at, w, h);
        }
    }

    private static void TargetView(OverlaySettings s, float w, float h)
    {
        var shot = Links.Shot;
        if (shot == null || shot.ScreenW <= 0 || shot.ScreenH <= 0) return;
        // only while Target View is drawing: its last picture is a few frames old at most
        if ((Stopwatch.GetTimestamp() - shot.Tick) > Stopwatch.Frequency / 4) return;
        HudAreas.SawWindow(new Box(shot.X * w / shot.ScreenW, shot.Y * h / shot.ScreenH, shot.W * w / shot.ScreenW, shot.H * h / shot.ScreenH), w, h);
        var look = s.Resolve(Feed.Target, Plugin.Map);
        if (look.Style == FeedOverlay.None) return;
        float kx = w / shot.ScreenW, ky = h / shot.ScreenH;
        float icons = TargetWindow(canvas, s, look, shot, kx, ky, false);
        if (icons > 0) HudAreas.DrewIcons(new Box(shot.X * kx, (shot.Y + shot.H) * ky + 2 * Math.Max(1f, shot.H * ky / 220f), shot.W * kx, icons), w, h);
    }

    private static readonly GameCanvas screenCanvas = new GameCanvas();

    /// <summary>The same over Target View's picture on a Virtual Displays screen, at that rect (pixels).</summary>
    public static bool TargetScreen(float x, float y, float w, float h)
    {
        var s = Plugin.Settings;
        if (!s.Enabled || !s.TargetView || MySession.Static == null || w < 48 || h < 48) return false;
        if (StarMapSignal.AnyMapOpen || UnderMenu) return false;   // as on the screen: nothing over a full-screen map or a menu
        var look = s.Resolve(Feed.Target, Plugin.Map);
        if (look.Style == FeedOverlay.None) return false;
        var shot = new Links.TargetShot { X = x, Y = y, W = w, H = h };
        try { TargetWindow(screenCanvas, s, look, shot, 1, 1, true); }
        finally { screenCanvas.EndClips(); }
        return true;
    }

    /// <summary>
    /// Over the window at <paramref name="shot"/>. Its weapon icons go under it, or, when it fills a screen, along the
    /// bottom inside it with the fire control lines above them.
    /// </summary>
    /// <returns>The height of the icons drawn under the window (0: none, or drawn inside it).</returns>
    private static float TargetWindow(GameCanvas canvas, OverlaySettings s, OverlayLook look, Links.TargetShot shot, float kx, float ky, bool iconsInside)
    {
        int b = Links.TargetBorder(Plugin.Now);
        var box = new Box((shot.X + b) * kx, (shot.Y + b) * ky, (shot.W - 2 * b) * kx, (shot.H - 2 * b) * ky);
        if (box.W < 48 || box.H < 48) return 0;

        double dist = double.NaN;
        if (s.ShowRange)
        {
            var target = Links.LockedTarget();
            var own = MySession.Static.ControlledEntity?.Entity;
            if (target?.PositionComp != null && own?.PositionComp != null)
                dist = Vector3D.Distance(own.PositionComp.WorldVolume.Center, target.PositionComp.WorldVolume.Center);
        }
        canvas.PushClip(box.X, box.Y, box.W, box.H);
        float unit = Math.Max(1f, box.H / 220f);
        DestOverlay.Draw(canvas, box, look.Style, look.Theme, unit, "TARGET", dist, true, look.Noise, Plugin.Now, "TGT");
        var info = s.FireControl ? Targeting.Read(Plugin.Now, shot, kx, ky, box) : default(TargetInfo);
        info.PaintMark = s.PaintMark;
        if (!s.AmmoBars) info.IconAmmo = null;
        if (s.FireControl && s.RailGauge) info.Aim = Guns.Aim((MySession.Static.ControlledEntity?.Entity as MyCubeBlock)?.CubeGrid, Plugin.Now);
        float icons = iconsInside && info.Weapons > 0 ? TargetInfo.DrawIcons(canvas, box.X, box.Y, box.W, unit, info, s.IconText, s.IconStyle, true) : 0;
        if (info.Weapons > 0)
        {
            // clear of the style's own marks along the bottom (the Tynan's pills and range)
            DestOverlay.ReadoutRoom(canvas, box, look.Style, unit, out float roomBottom, out float roomRight);
            TargetInfo.Draw(canvas, new Box(box.X, box.Y, box.W, box.H - icons), look.Theme, unit, info, roomBottom, roomRight);
        }
        if (s.ReadyPopup) ReadyPopup.Draw(canvas, box, look.Theme, unit, Targeting.Popup((MySession.Static.ControlledEntity?.Entity as MyCubeBlock)?.CubeGrid, Plugin.Now));
        canvas.PopClip();
        // a weapon each, under the window's own border
        if (info.Weapons <= 0) return 0;
        if (iconsInside) { TargetInfo.DrawIcons(canvas, box.X, box.Bottom - icons, box.W, unit, info, s.IconText, s.IconStyle); return 0; }
        return TargetInfo.DrawIcons(canvas, shot.X * kx, (shot.Y + shot.H) * ky + 2 * unit, shot.W * kx, unit, info, s.IconText, s.IconStyle);
    }

    /// <summary>A camera's name as its owner set it (never empty).</summary>
    public static string Name(MyCameraBlock cam)
    {
        string n = cam?.CustomName?.ToString();
        return string.IsNullOrWhiteSpace(n) ? "CAMERA" : n.Trim();
    }
}
