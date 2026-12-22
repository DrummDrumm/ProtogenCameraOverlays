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
    private static DateTime mapStamp;
    private static double nextMapCheck;
    /// <summary>The look set in the SDX2 System Map plugin; null when it has no settings file.</summary>
    public static MapLook Map { get; private set; }

    private static void CheckMap()
    {
        if (Now < nextMapCheck) return;
        nextMapCheck = Now + 2;
        try
        {
            string path = MapPath;
            if (!File.Exists(path)) { Map = null; mapStamp = default; return; }
            var stamp = File.GetLastWriteTimeUtc(path);
            if (stamp == mapStamp) return;
            mapStamp = stamp;
            Map = MapLook.Parse(File.ReadAllText(path));
        }
        catch (Exception e) { LogThrottled("can't read the System Map's settings: " + e.Message); }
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
