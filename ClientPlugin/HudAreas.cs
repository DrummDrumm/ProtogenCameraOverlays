using System;
using System.Collections.Generic;
using System.Diagnostics;
using VRage;
using VRageMath;

namespace ProtogenCameraOverlays;

/// <summary>
/// Camera Overlays' part in the shared HUD areas (<see cref="HudAreasApi"/>): where it last drew its own panels on the
/// screen, for the other plugins' settings previews, and theirs for its own preview. Its lasting panels are the HUD
/// strips (weapons, and ammo on board), movable from Virtual Displays' HUD tab; its temporary ones are the gun lines in
/// the corner of a camera's view and the weapon icons under Target View's window. All are reported where they were
/// last drawn, shown while they are being drawn and hidden otherwise.
/// </summary>
internal static class HudAreas
{
    private const string GunLines = "Camera gun lines", Icons = "Weapon icons under Target View";
    /// <summary>The camera's full-screen frame and Target View's window: the two that can be dragged and resized in this
    /// plugin's preview. Only the window is reported to other plugins (and movable from Virtual Displays' HUD tab): the
    /// frame isn't a HUD part, it's only up while a camera is picked for the full screen.</summary>
    public const string Frame = "Camera view frame", WindowName = "Target View window";
    private const string Window = WindowName + "|Target View Settings (Pulsar's plugin list, Target View, Config), or drag it in Camera Overlays settings";
    /// <summary>The HUD strips: up whenever the ship is flown, so reported as lasting areas (where they were last drawn,
    /// else where they'll go at a typical size).</summary>
    public const string StripName = "Weapon strip", AmmoName = "Ammo on board";
    private static readonly List<MyTuple<string, Vector4, bool>> lasting = new List<MyTuple<string, Vector4, bool>>(2);
    private static Vector4 stripRect, ammoRect;
    private static long stripTick, ammoTick;

    private static List<MyTuple<string, Vector4, bool>> Lasting()
    {
        lasting.Clear();
        if (Sandbox.Game.World.MySession.Static == null) return lasting;
        var s = Plugin.Settings;
        if (!s.Enabled) return lasting;
        if (s.WeaponStrip) lasting.Add(MyTuple.Create(StripName, StripPlace(false), Recent(stripTick)));
        if (s.AmmoTotals) lasting.Add(MyTuple.Create(AmmoName, StripPlace(true), Recent(ammoTick)));
        return lasting;
    }

    /// <summary>A strip's place as fractions of the display: its last drawn size about its anchor now (a typical size if
    /// it hasn't been drawn yet).</summary>
    public static Vector4 StripPlace(bool ammo)
    {
        var s = Plugin.Settings;
        var last = ammo ? ammoRect : stripRect;
        float w = last.Z > 0 ? last.Z : ammo ? 0.1f : 0.16f, h = last.W > 0 ? last.W : ammo ? 0.06f : 0.04f;
        float x = ammo ? s.AmmoX : s.StripX, y = ammo ? s.AmmoY : s.StripY;
        return new Vector4(x - w / 2, y - h, w, h);
    }

    /// <summary>A HUD strip was drawn here (pixels on a screen w x h).</summary>
    public static void DrewStrip(bool ammo, Box b, float w, float h)
    {
        if (ammo) { ammoRect = Frac(b, w, h); ammoTick = Stopwatch.GetTimestamp(); }
        else { stripRect = Frac(b, w, h); stripTick = Stopwatch.GetTimestamp(); }
    }
    private static HudAreasApi api;
    private static readonly List<MyTuple<string, Vector4, bool>> mine = new List<MyTuple<string, Vector4, bool>>(2);
    private static Vector4 gunRect, iconRect, windowRect;
    private static long gunTick, iconTick, windowTick;

    /// <summary>Joins the shared areas, once from the plugin's Init (works in the main menu too).</summary>
    public static void Load()
    {
        try
        {
            // the HUD strips stay while the ship is flown; the rest is temporary, up only while it's drawn
            if (api == null) api = new HudAreasApi("Camera Overlays", Lasting, "Camera Overlays settings (Ctrl+Alt+O)", Mine, Move);
            api.Load();
        }
        catch (Exception e) { Plugin.LogThrottled("HUD areas link failed: " + e.Message); }
    }

    public static void Unload()
    {
        try { api?.Unload(); } catch { }
    }

    /// <summary>The other plugins' areas now: (owner, name, rect as fractions of the display, showing).</summary>
    public static List<MyTuple<string, string, Vector4, bool, string, bool>> Others()
    {
        try { return api?.Others(); } catch { return null; }
    }

    /// <summary>
    /// Asked by Virtual Displays' HUD tab (or this plugin's preview): put the camera frame or Target View's window at rect,
    /// fractions of the display, kept on it, and save. Other names are ignored.
    /// </summary>
    public static void Move(string name, Vector4 rect)
    {
        int bar = name?.IndexOf('|') ?? -1;
        if (bar >= 0) name = name.Substring(0, bar);
        if (name == Frame) { Plugin.Settings.SetCameraFrame(rect.X, rect.Y, rect.Z, rect.W); Plugin.SaveSettings(); }
        else if (name == StripName || name == AmmoName)
        {
            // placed by the middle of the bottom edge; the size is the strip's own
            Plugin.Settings.SetStrip(name == AmmoName, rect.X + rect.Z / 2, rect.Y + rect.W);
            Plugin.SaveSettings();
        }
        else if (name == WindowName && Links.MoveTargetView(rect)) windowRect = rect;
    }

    /// <summary>Target View's window: where that plugin is set to put it, else where it was last seen.</summary>
    public static bool WindowPlace(out Vector4 rect) => Links.TargetViewPlace(out rect) || LastWindow(out rect);

    /// <summary>The camera's gun lines were drawn here (pixels on a screen w x h).</summary>
    public static void DrewGunLines(Box b, float w, float h) { gunRect = Frac(b, w, h); gunTick = Stopwatch.GetTimestamp(); }

    /// <summary>The weapon icons under Target View's window were drawn here (pixels on a screen w x h).</summary>
    public static void DrewIcons(Box b, float w, float h) { iconRect = Frac(b, w, h); iconTick = Stopwatch.GetTimestamp(); }

    /// <summary>The Target View plugin's window (its picture in picture) is up here (pixels on a screen w x h); that
    /// plugin doesn't report itself, so it's reported here.</summary>
    public static void SawWindow(Box b, float w, float h) { windowRect = Frac(b, w, h); windowTick = Stopwatch.GetTimestamp(); }

    /// <summary>Where Target View's window was last seen (fractions of the display); false if not seen since the game started.</summary>
    public static bool LastWindow(out Vector4 rect) { rect = windowRect; return windowTick != 0 && rect.Z > 0 && rect.W > 0; }

    private static Vector4 Frac(Box b, float w, float h) => new Vector4(b.X / w, b.Y / h, b.W / w, b.H / h);

    private static bool Recent(long tick) => tick != 0 && Stopwatch.GetTimestamp() - tick < Stopwatch.Frequency / 2;

    /// <summary>Asked by another plugin's settings preview (as temporary areas): the panels drawn so far, showing if drawn just now.</summary>
    private static List<MyTuple<string, Vector4, bool>> Mine()
    {
        mine.Clear();
        if (Sandbox.Game.World.MySession.Static == null) return mine;   // no world: nothing of ours is set up
        if (gunTick != 0) mine.Add(MyTuple.Create(GunLines, gunRect, Recent(gunTick)));
        if (iconTick != 0) mine.Add(MyTuple.Create(Icons, iconRect, Recent(iconTick)));
        if (WindowPlace(out var w)) mine.Add(MyTuple.Create(Window, w, Recent(windowTick)));
        return mine;
    }
}
