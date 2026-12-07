using System;
using ProtogenVirtualDisplays.Api;
using Sandbox.Game.Entities;
using VRageMath;

namespace ProtogenCameraOverlays;

/// <summary>
/// Puts the camera overlay on the Virtual Displays plugin's camera screens (its in-cockpit virtual screens), in place of
/// their plain frame and crosshair. Optional: without Virtual Displays nothing happens.
/// </summary>
internal static class VdLink
{
    public const string Name = "Protogen Systems Camera Overlays";
    private static VirtualDisplaysApi api;
    private static readonly GameCanvas canvas = new GameCanvas();

    /// <summary>Virtual Displays took our overlay (it answered and is new enough).</summary>
    public static bool Linked { get; private set; }

    public static void Load()
    {
        if (api != null) return;
        try
        {
            api = new VirtualDisplaysApi();
            api.Load(() =>
            {
                Linked = api.SetCameraOverlay(Name, Draw);
                api.SetTargetOverlay(Name, DrawTarget);
            });
        }
        catch (Exception e) { Plugin.LogThrottled("Virtual Displays link failed: " + e.Message); api = null; }
    }

    public static void Unload()
    {
        try { api?.Unload(); } catch { }
        api = null;
        Linked = false;
    }

    /// <summary>Called by Virtual Displays every frame its target camera screen shows Target View's picture.</summary>
    private static bool DrawTarget(Vector4 rect) => ScreenFeeds.TargetScreen(rect.X, rect.Y, rect.Z, rect.W);

    /// <summary>Called by Virtual Displays every frame a camera screen shows a picture; rect is in screen pixels.</summary>
    private static bool Draw(Sandbox.ModAPI.IMyCameraBlock block, string caption, Vector4 rect, float fov)
    {
        var s = Plugin.Settings;
        if (!s.On(Feed.Camera) || !(block is MyCameraBlock cam) || rect.Z < 48 || rect.W < 36) return false;
        var look = s.Resolve(Feed.Camera, Plugin.Map);
        var box = new Box(rect.X, rect.Y, rect.Z, rect.W);
        float unit = Math.Max(0.7f, box.H / 220f);
        double now = Plugin.Now;
        canvas.PushClip(box.X, box.Y, box.W, box.H);
        try
        {
            // the camera the picture is drawn with: rolled to the seat's up, so marks are placed with its Right and Up
            var world = api.CameraView(block);
            if (look.Style != FeedOverlay.None)
            {
                bool contact = Links.LooksAtTarget(world.Translation, world.Forward, fov, out double dist);
                if (!s.ShowRange) dist = double.NaN;
                DestOverlay.Draw(canvas, box, look.Style, look.Theme, unit, string.IsNullOrWhiteSpace(caption) ? ScreenFeeds.Name(cam) : caption,
                                 dist, contact, look.Noise, now, "CAM");
            }
            var details = s.CameraDetails ? Guns.Details(cam, now, fov, s.Railguns, s.LiveGuns) : default;
            if (s.Crosshair && Guns.Crosshair(cam, now, s.Railguns, s.LiveGuns, fov, box.X + box.W / 2, box.Y + box.H / 2, box.H, out var view, world))
            {
                view.LabelFloor = CameraInfo.Top(box, unit, details);   // the window's label stays clear of the details
                Crosshair.Draw(canvas, look.Theme, s.CrosshairStyleFor(look.Theme), unit, view, box);
            }
            if (s.CameraDetails)
                CameraInfo.Draw(canvas, box, look.Theme, unit, details);
        }
        finally { canvas.EndClips(); }
        return true;
    }
}
