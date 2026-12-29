using System;
using System.Diagnostics;
using System.IO;
using HarmonyLib;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.FileSystem;
using VRage.Input;
using VRage.Plugins;
using VRage.Utils;

namespace ProtogenCameraOverlays;

/// <summary>
/// Protogen Systems Camera Overlays: the SDX2 System Map's feed overlays over a camera block's full-screen view, over
/// LCDs showing a camera (the Camera LCD plugin) and over the Target View plugin's window. Client side, drawing only.
/// </summary>
// ReSharper disable once UnusedType.Global
public class Plugin : IPlugin
{
    public const string Id = "ProtogenCameraOverlays";
    private static readonly Stopwatch clock = Stopwatch.StartNew();
    private static DateTime nextThrottled;
    private static Harmony harmony;
    private static bool inSession;

    public static double Now => clock.Elapsed.TotalSeconds;
    public static OverlaySettings Settings { get; private set; } = new OverlaySettings();
    private static string SettingsPath => Path.Combine(MyFileSystem.UserDataPath ?? "", "Storage", Id + ".ini");

    // ---- the System Map plugin's look (its settings file, re-read when it changes)
    private static string MapPath => Path.Combine(MyFileSystem.UserDataPath ?? "", "Storage", "SDX2_SystemMap.ini");
    /// <summary>The map keeps each ship's settings in its own file here, named after the ship (when PerShip is on).</summary>
    private static string MapShipsDir => Path.Combine(MyFileSystem.UserDataPath ?? "", "Storage", "SDX2_SystemMap_Ships");
    private static DateTime mapStamp, mapGlobalStamp;
    private static string mapReadPath, mapShip;
    private static bool mapPerShip = true;
    private static double nextMapCheck;
    /// <summary>The look set in the 3D Star Map plugin; null when it has no settings file.</summary>
    public static MapLook Map { get; private set; }

    /// <summary>The map's file name for a ship's own settings (the same rule the map uses).</summary>
    internal static string MapShipFile(string ship)
    {
        var sb = new System.Text.StringBuilder();
        var bad = Path.GetInvalidFileNameChars();
        foreach (char ch in ship.Trim()) sb.Append(Array.IndexOf(bad, ch) >= 0 || ch == '.' ? '_' : ch);
        string name = sb.Length == 0 ? "ship" : sb.Length > 80 ? sb.ToString(0, 80) : sb.ToString();
        return name + ".ini";
    }

    /// <summary>
    /// Every 2 s: the map's look. The map keeps a theme per ship by default (PerShip), saved in that ship's own file,
    /// so read the file of the ship last sat in when it has one, else the set for all ships.
    /// </summary>
    private static void CheckMap()
    {
        if (Now < nextMapCheck) return;
        nextMapCheck = Now + 2;
        try
        {
            string global = MapPath;
            if (!File.Exists(global)) { Map = null; mapStamp = default; mapReadPath = null; return; }
            var gStamp = File.GetLastWriteTimeUtc(global);
            if (gStamp != mapGlobalStamp)
            {
                mapGlobalStamp = gStamp;
                mapPerShip = MapLook.PerShipOf(File.ReadAllText(global));
            }
            var seat = Sandbox.Game.World.MySession.Static?.ControlledEntity as Sandbox.Game.Entities.MyShipController;
            string ship = seat?.CubeGrid?.DisplayName;
            if (!string.IsNullOrWhiteSpace(ship)) mapShip = ship;
            string path = global;
            if (mapPerShip && mapShip != null)
            {
                string own = Path.Combine(MapShipsDir, MapShipFile(mapShip));
                if (File.Exists(own)) path = own;
            }
            var stamp = File.GetLastWriteTimeUtc(path);
            if (stamp == mapStamp && path == mapReadPath) return;
            mapStamp = stamp; mapReadPath = path;
            Map = MapLook.Parse(File.ReadAllText(path));
        }
        catch (Exception e) { LogThrottled("can't read the 3D Star Map's settings: " + e.Message); }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void Init(object gameInstance)
    {
        Settings = OverlaySettings.Load(SettingsPath);
        try
        {
            harmony = new Harmony(Id);
        }
        catch (Exception e) { Log("patching failed, no overlay will draw: " + e); }
        HudAreas.Load();
        try { HudAreasVanilla.Load(); } catch (Exception e) { Log("game HUD areas failed: " + e.Message); }
        SecondScreen.Load();
    }

    public void Update()
    {
        try
        {
            GamePlayDrawPatch.Apply(harmony);
            Links.Hook(harmony, Now);
            CheckMap();
            WcLink.Update(Now);
            SecondScreen.Update();
            if (MySession.Static == null)
            {
                if (inSession) { inSession = false; LcdFeeds.Reset(); Targeting.Reset(); VdLink.Unload(); TargetGrab.Reset(); }
                return;
            }
            if (MyAPIGateway.Utilities != null) VdLink.Load();
            inSession = true;
            PanLink.Update(harmony, Now);
            PanLink.HandleZoom();
            PanLink.HoldStraight();
            CheckHotkey();
            LcdFeeds.Update(Now);
        }
        catch (Exception e) { LogThrottled("update failed: " + e); }
    }

    /// <summary>Ctrl+Alt+O opens the settings in game (Pulsar's Config button works from the main menu).</summary>
    private static void CheckHotkey()
    {
        var input = MyInput.Static;
        if (input == null || SettingsScreen.IsOpen || !input.IsNewKeyPressed(MyKeys.O) || !input.IsAnyCtrlKeyPressed() || !input.IsAnyAltKeyPressed()) return;
        if (MyAPIGateway.Gui?.ChatEntryVisible ?? false) return;
        if (!(MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay)) return;
        SettingsScreen.Open();
    }

    public void Dispose()
    {
        try { LcdFeeds.Reset(); } catch { }
        try { VdLink.Unload(); } catch { }
        try { WcLink.Unload(); } catch { }
        try { HudAreas.Unload(); } catch { }
        try { SecondScreen.Unload(); } catch { }
        StarMapSignal.Unload();
        try { harmony?.UnpatchAll(Id); } catch { }
    }

    /// <summary>Pulsar's "Config" button.</summary>
    public void OpenConfigDialog() => SettingsScreen.Open();

    public static void SaveSettings()
    {
        try { Settings.Save(SettingsPath); } catch (Exception e) { Log("can't save settings: " + e.Message); }
    }

    public static void ResetSettings() => Settings = new OverlaySettings();

    public static void Log(string msg)
    {
        try { MyLog.Default?.WriteLineAndConsole(Id + ": " + msg); } catch { }
    }

    public static void LogThrottled(string msg)
    {
        if (DateTime.UtcNow < nextThrottled) return;
        nextThrottled = DateTime.UtcNow.AddSeconds(10);
        Log(msg);
    }
}

/// <summary>
/// Draws the on-screen overlays after the game screen, on the main thread. Patched on the first Update, after every
/// plugin's Init, not in Init: on .NET 10 Harmony compiles the patched Draw straight away, and the JIT copies small
/// methods it calls into it, such as MyRenderProxy.UpdateRenderEnvironment. A plugin that patches one of those later
/// in its own Init (Drydock swaps the sky there) would then never run from Draw, the sky stuck on the world's.
/// Patching after them lets Harmony mark their methods as not to be copied first.
/// </summary>
internal static class GamePlayDrawPatch
{
    private static bool applied;

    public static void Apply(Harmony harmony)
    {
        if (applied || harmony == null) return;
        applied = true;
        try
        {
            harmony.Patch(AccessTools.Method(typeof(MyGuiScreenGamePlay), nameof(MyGuiScreenGamePlay.Draw)),
                postfix: new HarmonyMethod(typeof(GamePlayDrawPatch), nameof(Postfix)));
        }
        catch (Exception e) { Plugin.Log("patching failed, no overlay will draw: " + e); }
    }

    private static void Postfix(bool __result)
    {
        if (!__result) return;
        try { ScreenFeeds.Draw(); } catch (Exception e) { Plugin.LogThrottled("overlay draw failed: " + e); }
    }
}
