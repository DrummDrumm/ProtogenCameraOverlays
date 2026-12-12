using System;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace ProtogenCameraOverlays;

/// <summary>
/// Whether the Protogen Star Map mod has its full-screen map open. The mod says so with a mod message (true on
/// opening and twice a second while open, false on closing); two seconds without one counts as closed, so a world
/// that unloads with the map open does not leave this plugin's overlays hidden. Without the mod nothing is ever heard
/// and this is always false.
/// </summary>
internal static class StarMapSignal
{
    private const long Channel = 40718001;
    private static IMyUtilities listening;   // the utilities the handler is on (it outlives every world), unregistered there
    private static long openAt;

    public static bool MapOpen
    {
        get
        {
            try
            {
                if (listening == null)
                {
                    var u = MyAPIUtilities.Static;
                    if (u == null) return false;
                    u.RegisterMessageHandler(Channel, Heard);
                    listening = u;
                }
                return openAt != 0 && DateTime.UtcNow.Ticks - openAt < 2 * TimeSpan.TicksPerSecond;
            }
            catch { return false; }
        }
    }

    /// <summary>From the plugin's Dispose: off the utilities it was registered on (MyAPIGateway.Utilities may be null by then).</summary>
    public static void Unload()
    {
        try { listening?.UnregisterMessageHandler(Channel, Heard); } catch { }
        listening = null;
        openAt = 0;
    }

    /// <summary>
    /// The 3D Star Map plugin's full-screen map (SDX2_SystemMap, Shift+M twice) is open: a game screen of its own
    /// named "SDX2SystemMap", also while a pop-up sits over it. The plugin sends no signal; the screen is the sign.
    /// </summary>
    public static bool PluginMapOpen
    {
        get
        {
            try
            {
                foreach (var screen in MyScreenManager.Screens)
                    if (screen != null && screen.GetFriendlyName() == "SDX2SystemMap") return true;
            }
            catch { }
            return false;
        }
    }

    /// <summary>Either Star Map's full-screen map is open (the mod's or the plugin's).</summary>
    public static bool AnyMapOpen => MapOpen || PluginMapOpen;

    private static void Heard(object message)
    {
        openAt = message is bool open && open ? DateTime.UtcNow.Ticks : 0;
    }
}
