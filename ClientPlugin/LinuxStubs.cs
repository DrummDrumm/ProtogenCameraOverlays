#if LINUX
namespace ProtogenCameraOverlays;

// Pulsar's native Linux build (Interim on .NET 10, LINUX defined) has no WinForms and no GDI+, so the files that need them
// (SecondScreen.cs, SettingsSecond.cs, LcdFeeds.cs, GdiCanvas.cs) are left out there and these stand in for them: no
// second-monitor windows and no overlay on Camera LCD screens. Everything drawn with the game's own sprites (camera views,
// Target View, the HUD strips, Virtual Displays' screens) works the same.

/// <summary>No overlay on Camera LCD screens on Linux.</summary>
internal static class LcdFeeds
{
    public static void Drawn(object tss) { }
    public static void Update(double now) { }
    public static void Reset() { }
}

/// <summary>No second-monitor windows on Linux.</summary>
internal static class SecondScreen
{
    public static void Load() { }
    public static void Update() { }
    public static void Unload() { }
}
#endif
