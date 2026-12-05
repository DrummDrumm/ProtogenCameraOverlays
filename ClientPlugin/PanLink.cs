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
/// The link to Digi's Camera Panning mod (806331071, on SDX2), found by name in the current world's mod scripts.
/// The game compiles mod scripts afresh on every world load, so the link is made again for each world.
/// <para>
/// Zoom: the mod pins each camera's narrowest and widest view to the view it wants, and moves that only for the mouse
/// wheel, so the game's own controller zoom (which stays inside those limits) does nothing. While a controller's zoom
/// is held, this moves the mod's zoom the same way the wheel does, a little each frame. The widest view for the zoom
/// readout is the mod's stored limit, not the pinned one.
/// </para>
/// <para>
/// Panning: the mod pans any camera while the look-around key is held, and doesn't read the block's own "Enable
/// panning" (the game's panning does). A prefix on the mod's rotate makes it obey that checkbox: for a camera with
/// panning unticked, every turn becomes a turn back to straight ahead, so it can't be panned and a pan already made goes.
/// </para>
/// Without the mod none of this runs and the game's own zoom works as it is.
/// </summary>
internal static class PanLink
{
    private static object session;
    private static double nextLook;
    private static Type blockType, clientType;
    private static FieldInfo fClient, fBlock, fWidth, fLimits, fLimitMax, fPitch, fYaw, fRoll;
    private static MethodInfo mUpdateZoom, mRotate, patchedRotate;
    /// <summary>The game's "Enable panning" on camera blocks (newer builds), or null.</summary>
    private static readonly MethodInfo mCanPan = AccessTools.PropertyGetter(typeof(MyCameraBlock), "EnablePanning");
    private static readonly Func<MyCameraBlock, bool> canPan = mCanPan == null ? null : AccessTools.MethodDelegate<Func<MyCameraBlock, bool>>(mCanPan);
    /// <summary>The world has finished loading and its mod scripts were searched: no further look this world.</summary>
    private static bool lookedWhenReady;

    /// <summary>Each frame step of a held controller zoom: the view's width times this (in) or over it (out).</summary>
    private const float ZoomStep = 0.975f;

    public static bool Found => clientType != null;

    /// <summary>Finds the mod's types once per world (its scripts are compiled when the world loads).</summary>
    public static void Update(Harmony harmony, double now)
    {
        var s = MySession.Static;
        if (s != session) { session = s; blockType = clientType = null; nextLook = 0; lookedWhenReady = false; }
        if (s == null || clientType != null || lookedWhenReady || now < nextLook) return;
        nextLook = now + 2;
        lookedWhenReady = s.Ready;   // scripts are all compiled once the world is ready: one more look settles it
        var scripts = MyScriptManager.Static?.Scripts;
        if (scripts == null) return;
        foreach (var asm in scripts.Values)
        {
            try
            {
                var client = asm?.GetType("Digi.CameraPanning.CameraClientside", false);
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
                mUpdateZoom = client.GetMethod("UpdateZoom", all, null, Type.EmptyTypes, null);
                mRotate = client.GetMethod("RotateCamera", all, null, new[] { typeof(float), typeof(float), typeof(float), typeof(bool) }, null);
                if (fClient == null) { Plugin.LogThrottled("Camera Panning found but not as expected; zoom left alone"); return; }
                blockType = block; clientType = client;
                bool obeys = canPan != null && harmony != null && mRotate != null && fBlock != null && fPitch != null && fYaw != null && fRoll != null;
                if (obeys && mRotate != patchedRotate)
                {
                    harmony.Patch(mRotate, prefix: new HarmonyMethod(typeof(PanLink), nameof(RotatePrefix)));
                    patchedRotate = mRotate;
                }
                Plugin.Log("linked to Camera Panning" + (obeys ? "; it obeys each camera's \"Enable panning\"" : ""));
                return;
            }
            catch (Exception e) { Plugin.LogThrottled("can't link to Camera Panning: " + e.Message); }
        }
    }

    /// <summary>False for a camera whose "Enable panning" is unticked in the terminal.</summary>
    private static bool CanPan(MyCameraBlock cam) => canPan == null || cam == null || canPan(cam);

    /// <summary>
    /// The mod's rotate (pitch, yaw and roll are taken off its current angles). For a camera that may not pan, the
    /// change is made exactly the current angles, so it lands straight ahead; once there nothing moves, and no sound.
    /// A forced call (the mod's own, on entering the camera, which applies its view offset) still goes through.
    /// </summary>
    private static bool RotatePrefix(object __instance, ref float pitchMod, ref float yawMod, ref float rollMod, ref bool forceRecalculate)
    {
        try
        {
            if (CanPan(fBlock.GetValue(__instance) as MyCameraBlock)) return true;
            float p = (float)fPitch.GetValue(__instance), y = (float)fYaw.GetValue(__instance), r = (float)fRoll.GetValue(__instance);
            pitchMod = p; yawMod = y; rollMod = r;
            forceRecalculate |= p != 0 || y != 0 || r != 0;   // straighten quietly (a forced turn plays no sound)
            return true;   // at 0 and not forced, the mod changes nothing and plays nothing
        }
        catch (Exception e) { Plugin.LogThrottled("panning check failed: " + e.Message); return true; }
    }

    /// <summary>Called each update: a camera you look through that may not pan is put straight if the mod has it turned (a pan made before it was unticked).</summary>
    public static void HoldStraight()
    {
        if (patchedRotate == null || !(MySession.Static?.CameraController is MyCameraBlock cam) || CanPan(cam)) return;
        try
        {
            var client = ClientOf(cam);
            if (client == null) return;
            if ((float)fPitch.GetValue(client) != 0 || (float)fYaw.GetValue(client) != 0 || (float)fRoll.GetValue(client) != 0)
                mRotate.Invoke(client, new object[] { 0f, 0f, 0f, true });   // the prefix turns this into straight ahead
        }
        catch (Exception e) { Plugin.LogThrottled("panning reset failed: " + e.Message); }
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
}
