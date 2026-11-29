using System;
using System.Reflection;
using HarmonyLib;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Input;
using VRage.Utils;

namespace ProtogenCameraOverlays;

/// <summary>
/// The link to Digi's Camera Panning mod (806331071, on SDX2), found by name in the session's mod scripts.
/// <para>
/// Zoom: the mod pins each camera's narrowest and widest view to the view it wants, and moves that only for the mouse
/// wheel, so the game's own controller zoom (which stays inside those limits) does nothing. While a controller's zoom
/// is held, this moves the mod's zoom the same way the wheel does, a little each frame. The widest view for the zoom
/// readout is the mod's stored limit, not the pinned one.
/// </para>
/// <para>
/// Lock: with "Lock forward cameras" on, a camera that faces the way the ship flies is held straight ahead: the mod's
/// panning is skipped for it (a prefix on its per-frame update) and any pan already made is undone.
/// </para>
/// Without the mod none of this runs and the game's own zoom works as it is.
/// </summary>
internal static class PanLink
{
    private static object session;
    private static double nextLook;
    private static Type blockType, clientType;
    private static FieldInfo fClient, fBlock, fWidth, fLimits, fLimitMax, fPitch, fYaw, fRoll, fRecenter;
    private static MethodInfo mUpdateZoom, mRotate;
    private static bool patched;

    /// <summary>Each frame step of a held controller zoom: the view's width times this (in) or over it (out).</summary>
    private const float ZoomStep = 0.975f;

    public static bool Found => clientType != null;

    /// <summary>Finds the mod's types once per session (its scripts are compiled when a world loads) and patches it once.</summary>
    public static void Update(Harmony harmony, double now)
    {
        var s = MySession.Static;
        if (s != session) { session = s; blockType = clientType = null; nextLook = 0; }
        if (s == null || clientType != null || now < nextLook) return;
        nextLook = now + 2;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                if (asm.IsDynamic) continue;
                var client = asm.GetType("Digi.CameraPanning.CameraClientside", false);
                if (client == null) continue;
                var block = asm.GetType("Digi.CameraPanning.CameraBlock", false);
                if (block == null) continue;
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                fClient = block.GetField("Client", all);
                fBlock = client.GetField("Block", all);
                fWidth = client.GetField("ZoomWidth", all);
                fLimits = client.GetField("ZoomLimits", all);
                fLimitMax = fLimits?.FieldType.GetField("MaxFov", all);
                fPitch = client.GetField("CurrentPitch", all);
                fYaw = client.GetField("CurrentYaw", all);
                fRoll = client.GetField("CurrentRoll", all);
                fRecenter = client.GetField("Recenter", all);
                mUpdateZoom = client.GetMethod("UpdateZoom", all, null, Type.EmptyTypes, null);
                mRotate = client.GetMethod("RotateCamera", all, null, new[] { typeof(float), typeof(float), typeof(float), typeof(bool) }, null);
                if (fClient == null || fBlock == null) { Plugin.LogThrottled("Camera Panning found but not as expected; zoom and lock left alone"); return; }
                blockType = block; clientType = client;
                var update = client.GetMethod("Update", all, null, Type.EmptyTypes, null);
                if (harmony != null && update != null && !patched)
                {
                    harmony.Patch(update, prefix: new HarmonyMethod(typeof(PanLink), nameof(UpdatePrefix)));
                    patched = true;
                }
                Plugin.Log("linked to Camera Panning" + (patched ? "" : " (no lock: its update wasn't found)"));
                return;
            }
            catch (Exception e) { Plugin.LogThrottled("can't link to Camera Panning: " + e.Message); }
        }
    }

    /// <summary>The mod's client side for a camera block, or null.</summary>
    private static object ClientOf(MyCameraBlock cam)
    {
        if (blockType == null || cam?.GameLogic == null) return null;
        var logic = cam.GameLogic;
        if (logic is MyCompositeGameLogicComponent many)
        {
            foreach (var one in many.GetComponents())
                if (one != null && one.GetType() == blockType) return fClient.GetValue(one);
            return null;
        }
        return logic.GetType() == blockType ? fClient.GetValue(logic) : null;
    }

    /// <summary>The camera's widest view (radians): the mod's stored limit when it has pinned the definition's.</summary>
    public static float Widest(MyCameraBlock cam)
    {
        float def = (cam?.BlockDefinition as Sandbox.Definitions.MyCameraBlockDefinition)?.MaxFov ?? 0;
        try
        {
            var client = ClientOf(cam);
            var limits = client == null ? null : fLimits?.GetValue(client);
            if (limits != null && fLimitMax?.GetValue(limits) is float max && max > def) return max;
        }
        catch { }
        return def;
    }

    /// <summary>Called each update: a held controller zoom moves the mod's zoom, which the game's own doesn't.</summary>
    public static void HandleZoom()
    {
        if (clientType == null || fWidth == null || mUpdateZoom == null) return;
        if (!(MySession.Static?.CameraController is MyCameraBlock cam)) return;
        if (!(MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay) || (MyAPIGateway.Gui?.ChatEntryVisible ?? false)) return;
        var context = MySession.Static.ControlledEntity?.ControlContext ?? MyStringId.NullOrEmpty;
        int dir = MyControllerHelper.IsControl(context, MyControlsSpace.CAMERA_ZOOM_IN, MyControlStateType.PRESSED) ? -1
            : MyControllerHelper.IsControl(context, MyControlsSpace.CAMERA_ZOOM_OUT, MyControlStateType.PRESSED) ? 1 : 0;
        if (dir == 0) return;
        try
        {
            var client = ClientOf(cam);
            if (client == null) return;
            float w = (float)fWidth.GetValue(client);
            fWidth.SetValue(client, dir < 0 ? w * ZoomStep : w / ZoomStep);
            mUpdateZoom.Invoke(client, null);   // clamps to the camera's range and pins the definition to the new view
            // bring the game's target view to the new limits now: a nudge in, held under the new widest; out, over the new narrowest
            cam.ChangeZoomPrecise(dir < 0 ? 1e-6f : -1e-6f);
        }
        catch (Exception e) { Plugin.LogThrottled("controller zoom failed: " + e.Message); }
    }

    /// <summary>Skips the mod's panning for a locked camera, and puts it back straight ahead.</summary>
    private static bool UpdatePrefix(object __instance)
    {
        try
        {
            if (!Plugin.Settings.LockForward) return true;
            if (!(fBlock.GetValue(__instance) is MyCameraBlock cam) || MySession.Static?.CameraController != cam) return true;
            if (!Guns.FacesForward(cam, Plugin.Now)) return true;
            fRecenter?.SetValue(__instance, false);
            bool turned = fPitch != null && fYaw != null && fRoll != null
                && ((float)fPitch.GetValue(__instance) != 0 || (float)fYaw.GetValue(__instance) != 0 || (float)fRoll.GetValue(__instance) != 0);
            if (turned && mRotate != null)
            {
                fPitch.SetValue(__instance, 0f); fYaw.SetValue(__instance, 0f); fRoll.SetValue(__instance, 0f);
                mRotate.Invoke(__instance, new object[] { 0f, 0f, 0f, true });
            }
            return false;
        }
        catch (Exception e) { Plugin.LogThrottled("camera lock failed: " + e.Message); return true; }
    }
}
