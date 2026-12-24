using System;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using VRage.Game.Entity;
using VRageMath;
using VRageRender;

namespace ProtogenCameraOverlays;

/// <summary>
/// The links to the two other plugins, both found by name at run time (neither is needed to build or to run):
/// Camera LCD (CameraLCD.CameraTSS, whose Draw paints an LCD's camera picture) and Target View
/// (TargetView.TargetViewManager, whose Draw renders the target window). Nothing of theirs is changed: a postfix after
/// each tells this plugin that a picture was drawn, and where.
/// </summary>
internal static class Links
{
    private static double nextTry;
    private static int tries;
    public static bool CameraLcdFound { get; private set; }
    public static bool TargetViewFound { get; private set; }
    /// <summary>Target View hands out its picture's texture (the second screen can show the picture).</summary>
    public static bool PictureFound { get; private set; }

    // Camera LCD
    private static FieldInfo tssLcd, tssComponent, tssCamera;
    // Target View
    private static FieldInfo tvTargetGrid, tvView, tvProj, tvDrawnAt;
    private static PropertyInfo tvSettings, tvMinDistance;
    private static PropertyInfo tvBorder;
    private static double nextBorder;
    private static int border = 1;

    /// <summary>Where Target View last drew its window (back buffer pixels) and when.</summary>
    public sealed class TargetShot { public float X, Y, W, H; public int ScreenW, ScreenH; public long Tick; }
    private static TargetShot shot;
    public static TargetShot Shot => Volatile.Read(ref shot);

    /// <summary>Looks for the two plugins (they may load after this one) for the first minutes; patches each once.</summary>
    public static void Hook(Harmony harmony, double now)
    {
        if (harmony == null || (CameraLcdFound && TargetViewFound) || tries > 60 || now < nextTry) return;
        nextTry = now + (tries < 10 ? 1 : 5);
        tries++;
        Type tss = null, tv = null, tvPlugin = null;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                if (asm.IsDynamic && asm.GetName().Name.StartsWith("Harmony", StringComparison.Ordinal)) continue;
                if (!CameraLcdFound && tss == null) tss = asm.GetType("CameraLCD.CameraTSS", false);
                if (!TargetViewFound && tv == null) { tv = asm.GetType("TargetView.TargetViewManager", false); if (tv != null) tvPlugin = asm.GetType("TargetView.Plugin", false); }
            }
            catch { }
        }
        if (tss != null) HookCameraLcd(harmony, tss);
        if (tv != null) HookTargetView(harmony, tv, tvPlugin);
    }

    private static void HookCameraLcd(Harmony harmony, Type tss)
    {
        CameraLcdFound = true; // one try: a version this doesn't fit is logged and left alone
        try
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var draw = tss.GetMethod("Draw", any, null, Type.EmptyTypes, null);
            tssLcd = tss.GetField("_lcd", any); tssComponent = tss.GetField("_lcdComponent", any); tssCamera = tss.GetField("_camera", any);
            if (draw == null || draw.ReturnType != typeof(bool) || tssLcd == null || tssComponent == null || tssCamera == null)
            {
                Plugin.Log("Camera LCD found, but not the version this was written for: no overlay on its LCDs.");
                return;
            }
            harmony.Patch(draw, postfix: new HarmonyMethod(typeof(Links), nameof(CameraLcdDrawn)));
            Plugin.Log("linked to Camera LCD.");
        }
        catch (Exception e) { Plugin.Log("can't link to Camera LCD: " + e); }
    }

    private static void HookTargetView(Harmony harmony, Type tv, Type tvPlugin)
    {
        TargetViewFound = true;
        try
        {
            const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo draw = null;
            foreach (var m in tv.GetMethods(any))
            {
                var p = m.GetParameters();
                if (m.Name == "Draw" && m.ReturnType == typeof(bool) && p.Length == 3 && p[2].Name == "targetViewViewport" && p[2].ParameterType == typeof(MyViewport).MakeByRefType()) draw = m;
            }
            if (draw == null)
            {
                Plugin.Log("Target View found, but not the version this was written for: no overlay on its window.");
                return;
            }
            tvTargetGrid = tv.GetField("_targetGrid", any);
            tvView = tv.GetField("_lastViewMatrix", any); tvProj = tv.GetField("_lastProjMatrix", any); tvDrawnAt = tv.GetField("_lastTargetPos", any);
            tvSettings = tvPlugin?.GetProperty("Settings", any);
            tvBorder = tvSettings?.PropertyType.GetProperty("BorderThickness");
            tvMinDistance = tvSettings?.PropertyType.GetProperty("MinDistance");
            // the version that hands out its picture's texture: the second screen can copy it
            var dp = draw.GetParameters();
            bool texture = dp[1].Name == "targetViewTexture" && dp[1].ParameterType.IsByRef && !dp[1].ParameterType.GetElementType().IsValueType;
            harmony.Patch(draw, postfix: new HarmonyMethod(typeof(Links), texture ? nameof(TargetViewDrawnPicture) : nameof(TargetViewDrawn)));
            PictureFound = texture;
            Plugin.Log("linked to Target View.");
        }
        catch (Exception e) { Plugin.Log("can't link to Target View: " + e); }
    }

    // ---- Target View's window place (its own settings)

    /// <summary>
    /// The screen's size in pixels (what Target View's Position and Size are in). Not MyRender11.BackBufferResolution:
    /// that is the renderer's current resolution, which Target View sets to its window's size while it draws its picture,
    /// so read at that moment the window came out as big as the screen (a box flickering over the whole display).
    /// </summary>
    private static Vector2I Screen() => Sandbox.MySandboxGame.ScreenSize;


    /// <summary>Where Target View puts its window, as fractions of the display (from its own settings); false without
    /// that plugin or a version that keeps Position and Size.</summary>
    public static bool TargetViewPlace(out VRageMath.Vector4 rect)
    {
        rect = default;
        try
        {
            var set = tvSettings?.GetValue(null);
            if (set == null) return false;
            var t = set.GetType();
            if (!(t.GetProperty("Position")?.GetValue(set) is Vector2I pos) || !(t.GetProperty("Size")?.GetValue(set) is Vector2I size)) return false;
            var res = Screen();
            if (res.X <= 0 || res.Y <= 0) return false;
            rect = new VRageMath.Vector4((float)pos.X / res.X, (float)pos.Y / res.Y, (float)size.X / res.X, (float)size.Y / res.Y);
            return size.X > 0 && size.Y > 0;
        }
        catch { return false; }
    }

    /// <summary>Puts Target View's window at rect (fractions of the display) in that plugin's own settings, kept on the
    /// screen and no smaller than its own 50 pixel limit, and saves them with its own Save. False if it can't.</summary>
    public static bool MoveTargetView(VRageMath.Vector4 rect)
    {
        try
        {
            var set = tvSettings?.GetValue(null);
            if (set == null || float.IsNaN(rect.X + rect.Y + rect.Z + rect.W)) return false;
            var t = set.GetType();
            var posP = t.GetProperty("Position"); var sizeP = t.GetProperty("Size");
            if (posP == null || sizeP == null || posP.PropertyType != typeof(Vector2I) || sizeP.PropertyType != typeof(Vector2I)) return false;
            var res = Screen();
            if (res.X < 100 || res.Y < 100) return false;
            int w = Math.Max(50, Math.Min(res.X, (int)Math.Round(rect.Z * res.X))), h = Math.Max(50, Math.Min(res.Y, (int)Math.Round(rect.W * res.Y)));
            int x = Math.Max(0, Math.Min(res.X - w, (int)Math.Round(rect.X * res.X))), y = Math.Max(0, Math.Min(res.Y - h, (int)Math.Round(rect.Y * res.Y)));
            posP.SetValue(set, new Vector2I(x, y));
            sizeP.SetValue(set, new Vector2I(w, h));
            t.GetMethod("Save", Type.EmptyTypes)?.Invoke(set, null);
            return true;
        }
        catch (Exception e) { Plugin.LogThrottled("can't move Target View's window: " + e.Message); return false; }
    }

    // ---- the postfixes (render thread)

    private static void CameraLcdDrawn(object __instance, bool __result)
    {
        if (!__result || __instance == null) return;
        try { LcdFeeds.Drawn(__instance); } catch (Exception e) { Plugin.LogThrottled("LCD overlay failed: " + e); }
    }

    private static void TargetViewDrawnPicture(bool __result, object targetViewTexture, MyViewport targetViewViewport)
    {
        TargetViewDrawn(__result, targetViewViewport);
        if (!__result) return;
        try { TargetGrab.Grab(targetViewTexture, targetViewViewport, tvTargetGrid?.GetValue(null)); } catch (Exception e) { Plugin.LogThrottled("second screen picture failed: " + e.Message); }
    }

    private static void TargetViewDrawn(bool __result, MyViewport targetViewViewport)
    {
        if (!__result) return;
        try
        {
            var res = Screen();
            Volatile.Write(ref shot, new TargetShot
            {
                X = targetViewViewport.OffsetX, Y = targetViewViewport.OffsetY, W = targetViewViewport.Width, H = targetViewViewport.Height,
                ScreenW = res.X, ScreenH = res.Y, Tick = System.Diagnostics.Stopwatch.GetTimestamp(),
            });
        }
        catch { }
    }

    // ---- what the feeds ask

    /// <summary>
    /// The camera Target View last drew its window with (the matrices it keeps for its own painter), and where it drew
    /// the target's middle. False when that version of Target View doesn't keep them.
    /// </summary>
    public static bool TargetCamera(out MatrixD view, out MatrixD proj, out Vector3D drawnAt)
    {
        view = proj = MatrixD.Identity; drawnAt = Vector3D.Zero;
        try
        {
            if (!(tvView?.GetValue(null) is MatrixD v) || !(tvProj?.GetValue(null) is MatrixD p) || !(tvDrawnAt?.GetValue(null) is Vector3D at)) return false;
            if (!v.IsValid() || !p.IsValid() || !at.IsValid() || at == Vector3D.Zero) return false;
            view = v; proj = p; drawnAt = at;
            return true;
        }
        catch { return false; }
    }

    public static object LcdOf(object tss) => tssLcd?.GetValue(tss);
    public static object ComponentOf(object tss) => tssComponent?.GetValue(tss);
    public static MyCameraBlock CameraOf(object tss) => tssCamera?.GetValue(tss) as MyCameraBlock;

    /// <summary>The border Target View draws round its window (pixels), read from its settings now and then.</summary>
    public static int TargetBorder(double now)
    {
        if (now >= nextBorder)
        {
            nextBorder = now + 1;
            try { if (tvBorder != null && tvSettings?.GetValue(null) is object s) border = Math.Max(0, Math.Min(40, (int)tvBorder.GetValue(s))); }
            catch { border = 1; }
        }
        return border;
    }

    /// <summary>
    /// The ship's locked target, as the client already has it: Target View's when that plugin is showing one, else the
    /// game's own lock of the seat in control. Null when nothing is locked.
    /// </summary>
    public static MyEntity LockedTarget()
    {
        try
        {
            if (tvTargetGrid?.GetValue(null) is MyCubeGrid g && !g.MarkedForClose && !g.Closed) return g;
            if (MySession.Static?.ControlledEntity is MyShipController seat && seat.TargetData.IsTargetLocked
                && MyEntities.TryGetEntityById(seat.TargetData.TargetId, out MyEntity e) && e != null && !e.MarkedForClose) return e;
        }
        catch { }
        return null;
    }

    /// <summary>
    /// Whether the target is nearer than Target View draws one: its MinDistance setting, or the two ships' radii if that is
    /// more. False when that version of Target View has no such setting.
    /// </summary>
    public static bool TooCloseForPicture(MyEntity ship, MyEntity target)
    {
        try
        {
            if (ship?.PositionComp == null || target?.PositionComp == null || !(tvSettings?.GetValue(null) is object s) || tvMinDistance == null) return false;
            var a = ship.PositionComp.WorldVolume; var b = target.PositionComp.WorldVolume;
            return Vector3D.Distance(a.Center, b.Center) < Math.Max(Convert.ToDouble(tvMinDistance.GetValue(s)), a.Radius + b.Radius);
        }
        catch { return false; }
    }

    /// <summary>
    /// Whether a camera looks at the locked target, and how far it is. Nothing is measured here: with no lock, or with
    /// the target outside the middle of the picture, there is no range and no contact.
    /// </summary>
    public static bool LooksAtTarget(Vector3D from, Vector3D forward, float fov, out double dist)
    {
        dist = double.NaN;
        var target = LockedTarget();
        if (target?.PositionComp == null) return false;
        var vol = target.PositionComp.WorldVolume;
        var to = vol.Center - from;
        double d = to.Length();
        if (d < 1 || double.IsNaN(d)) return false;
        double off = Math.Acos(MathHelper.Clamp(Vector3D.Dot(forward, to / d), -1, 1));
        double reach = Math.Max(fov * 0.2, 0.03) + Math.Atan2(vol.Radius, d);
        if (off > reach) return false;
        dist = d;
        return true;
    }

    private static FieldInfo cameraFov;
    private static bool cameraFovSought;

    /// <summary>A camera block's field of view (radians); the game's default when it can't be read.</summary>
    public static float FovOf(MyCameraBlock camera)
    {
        try
        {
            if (!cameraFovSought) { cameraFovSought = true; cameraFov = typeof(MyCameraBlock).GetField("m_fov", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }
            if (camera != null && cameraFov?.GetValue(camera) is float f && f > 0.001f && f < 3.2f) return f;
        }
        catch { }
        return 1.05f;
    }
}
