using System;
using System.Collections.Generic;
using System.Text;
using Sandbox;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Game;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace ProtogenCameraOverlays;

/// <summary>
/// The settings window: Pulsar's Config button for the plugin, or Ctrl+Alt+O in game. Changes apply at once and are
/// saved when it closes. The right side previews the chosen look over a stand-in picture.
/// </summary>
internal sealed partial class SettingsScreen : MyGuiScreenBase
{
    private const float W = 0.86f, H = 0.97f, SliderW = 0.15f, TabW = 0.1f;
    /// <summary>The same gap under every row; the height each kind of control is drawn at (a checkbox's own Size is
    /// taller than the box it draws, so the drawn heights are used).</summary>
    private const float Gap = 0.006f, ComboH = 0.035f, CheckH = 0.033f;
    private const float MinBack = 0.96f;
    private static readonly Vector4 Tint = new Vector4(0.02f, 0.03f, 0.05f, 0.82f);
    private static SettingsScreen open;
    private static readonly GameCanvas previewCanvas = new GameCanvas();
    /// <summary>The picture previewed (kept while the game runs).</summary>
    private static Feed previewFeed = Feed.Camera;
    /// <summary>The tab open: 0 the settings, 1 the second screen, 2 help (kept while the game runs).</summary>
    private static int tab;
    private const int SettingsTab = 0, SecondTabNo = 1, HelpTab = 2;
    private int columnStart;
    /// <summary>y: the top of the next row.</summary>
    private float columnTop, y, labelX, controlX;
    private Vector3? preview; // x, y (from the window's middle) and width

    public static bool IsOpen => open != null;

    public static void Open()
    {
        if (open != null) return;
        try
        {
            open = new SettingsScreen();
            open.Closed += (s, unloading) => { open = null; Plugin.SaveSettings(); };
            MyGuiSandbox.AddScreen(open);
        }
        catch (Exception e) { open = null; Plugin.Log("can't open the settings window: " + e.Message); }
    }

    private SettingsScreen() : base(new Vector2(0.5f, 0.5f), MyGuiConstants.SCREEN_BACKGROUND_COLOR, new Vector2(W, H), false, null,
        Math.Max(MinBack, MySandboxGame.Config.UIBkOpacity), Math.Max(MinBack, MySandboxGame.Config.UIOpacity))
    {
        EnabledBackgroundFade = true;
        CloseButtonEnabled = true;
        RecreateControls(true);
    }

    public override string GetFriendlyName() => "ProtogenCameraOverlaysSettings";

    private bool unfocused;

    /// <summary>The game gives the first control focus on the window's first update (a highlight on "Overlays on" before
    /// anything is touched): taken off once, so the window opens with nothing picked. Keys and the mouse still focus as usual.</summary>
    public override void HandleInput(bool receivedFocusInThisUpdate)
    {
        base.HandleInput(receivedFocusInThisUpdate);
#if LINUX
        Drag();
#else
        if (tab == SecondTabNo) SecondInput(); else Drag();
#endif
        if (unfocused || !FirstUpdateServed) return;
        unfocused = true;
        FocusedControl = null;
    }

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);
        preview = null;
        var s = Plugin.Settings;
        var caption = AddCaption("Protogen Systems Camera Overlays");
        float top = caption.Position.Y + caption.Size.Y / 2 + 0.03f;
        Tab("Settings", -W / 2 + 0.03f, caption.Position.Y, SettingsTab);
#if LINUX
        // no second screen on Linux (SecondScreen.cs is Windows only): no 2nd Screen tab
        Tab("Help", -W / 2 + 0.035f + TabW, caption.Position.Y, HelpTab);
        caption.Position = new Vector2(Math.Max(0, -W / 2 + 0.055f + 2 * TabW + caption.Size.X / 2), caption.Position.Y);
        if (tab == HelpTab) HelpPage(top); else SettingsPage(s, top);
#else
        Tab("2nd Screen", -W / 2 + 0.035f + TabW, caption.Position.Y, SecondTabNo);
        Tab("Help", -W / 2 + 0.04f + 2 * TabW, caption.Position.Y, HelpTab);
        // the title right of the tabs, in the middle while it fits there
        caption.Position = new Vector2(Math.Max(0, -W / 2 + 0.06f + 3 * TabW + caption.Size.X / 2), caption.Position.Y);
        if (tab == HelpTab) HelpPage(top); else if (tab == SecondTabNo) SecondPage(s, top); else SettingsPage(s, top);
#endif

        // ---- bottom
        float bottom = H / 2 - 0.025f;
        if (tab == SettingsTab)
            Controls.Add(new MyGuiControlButton(new Vector2(-0.1f, bottom), text: new StringBuilder("Defaults"),
                toolTip: "Reset every setting here.", originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
                onButtonClick: b => { Plugin.ResetSettings(); RecreateControls(false); }));
        Controls.Add(new MyGuiControlButton(new Vector2(tab != SettingsTab ? 0f : 0.1f, bottom), text: new StringBuilder("Close"),
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM, onButtonClick: b => CloseScreen()));
        Controls.Add(new MyGuiControlButton(new Vector2(W / 2 - 0.03f, bottom), text: new StringBuilder("Discord"), toolTip: DiscordLink.Tip,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM, onButtonClick: b => DiscordLink.Open()));
    }

    /// <summary>A tab, on the caption's row: the settings need the window's whole height.</summary>
    private void Tab(string text, float x, float mid, int which)
    {
        Controls.Add(new MyGuiControlButton(new Vector2(x, mid), text: new StringBuilder(text), originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER,
            onButtonClick: b => { if (tab == which) return; tab = which; RecreateControls(false); })
            { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(TabW, 0.036f), Checked = tab == which, CanHaveFocus = false });
        if (tab == which)
            Controls.Add(new MyGuiControlPanel(new Vector2(x, mid + 0.018f), new Vector2(TabW, 0.005f), new Vector4(1f, 0.75f, 0.35f, 1),
                MyGuiConstants.BLANK_TEXTURE, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP));
    }

    /// <summary>The Help tab: the topics of <see cref="OverlayHelp"/> in a scrolling box.</summary>
    private void HelpPage(float top)
    {
        var at = new Vector2(-W / 2 + 0.03f, top);
        var size = new Vector2(W - 0.06f, H / 2 - 0.1f - top);
        var pad = new Vector2(0.01f, 0.01f);
        Controls.Add(new MyGuiControlPanel(at - pad, size + 2 * pad, Tint, MyGuiConstants.BLANK_TEXTURE, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP));
        var box = new MyGuiControlMultilineText(at, size, textScale: 0.75f,
            textAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP, drawScrollbarV: true, drawScrollbarH: false,
            textBoxAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
        box.OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP;
        bool first = true;
        foreach (var (title, text) in OverlayHelp.Topics)
        {
            if (!first) box.AppendLine();
            first = false;
            box.AppendText(title, "White", 0.8f, new Vector4(1f, 0.75f, 0.35f, 1));
            box.AppendLine();
            foreach (var line in text.Split('\n'))
            {
                box.AppendText(line, "Blue", 0.72f, new Vector4(0.9f, 0.9f, 0.9f, 1));
                box.AppendLine();
            }
        }
        Controls.Add(box);
    }

    /// <summary>The settings on the left, the preview on the right.</summary>
    private void SettingsPage(OverlaySettings s, float top)
    {
        float leftL = -W / 2 + 0.03f, leftC = -0.2f, rightL = 0.07f;

        // ---- left: the settings
        Column(leftL, leftC, top);
        Section("PICTURES");
        Check("Overlays on", "Everything this plugin draws.", s.Enabled, v => s.Enabled = v);
        Check("Camera view", "Over a camera block's own full-screen view.", s.CameraView, v => s.CameraView = v);
        Check(Links.CameraLcdFound ? "Camera LCDs" : "Camera LCDs (plugin not found)",
            "Over LCDs showing a camera through the Camera LCD plugin. One LCD can differ: in its Custom Data write \"overlay = off\", \"overlay = ProtoHex\" or \"overlay theme = Tachi\".",
            s.CameraLcd, v => s.CameraLcd = v);
        Check(Links.TargetViewFound ? "Target View" : "Target View (plugin not found)",
            "Over the Target View plugin's window.", s.TargetView, v => s.TargetView = v);

        Section("LOOK");
        Check("Follow the 3D Star Map", "Use the theme, overlay style and overlay colours set in the 3D Star Map plugin"
            + (Plugin.Map == null ? " (it has no settings on this PC yet)." : ". Picking a theme below turns this off."),
            s.FollowMap, v => { s.FollowMap = v; RecreateControls(false); });
        var themes = new List<string>();
        foreach (var t in MapTheme.All) themes.Add(t.Name);
        bool following = s.FollowMap && Plugin.Map != null;
        string themeNote = following ? "Theme (map's: " + Plugin.Map.Theme.Base.Name + ")" : "Theme";
        var shownTheme = following ? Plugin.Map.Theme.Base : MapTheme.Find(s.Theme);
        // Picking a theme while the map is followed used to be ignored, so the choice seemed stuck on the map's
        // theme: choosing one now stops following the map.
        Combo(themeNote, "The colours, and the style of marks where a picture below is set to the theme's own. Picking one stops following the 3D Star Map.",
            themes, Math.Max(0, Array.IndexOf(MapTheme.All, shownTheme)), i =>
            {
                s.Theme = MapTheme.All[i].Name;
                if (s.FollowMap && Plugin.Map != null) { s.FollowMap = false; RecreateControls(false); }
            });
        var styles = new List<string> { "Theme's own" };
        foreach (var st in DestOverlay.Styles) styles.Add(st.Name);
        StyleCombo("Camera view marks", Feed.Camera, styles);
        StyleCombo("Camera LCD marks", Feed.Lcd, styles);
        StyleCombo("Target View marks", Feed.Target, styles);
        Check("Screen noise", "Scan lines and flecks of static (those styles that have them).", s.Noise, v => s.Noise = v);
        Slider("Opacity", s.Opacity, 0.3f, 1f, v => s.Opacity = v, v => (int)Math.Round(v * 100) + " %", "How solid the marks are.");

        Section("CROSSHAIR");
        // each is off or a shape: one row for the switch and the style
        var cross = new List<string> { "Off", "Theme's own" };
        foreach (var t in MapTheme.All) cross.Add(t.Name);
        int Pick(bool on, string style) => !on ? 0 : string.Equals(style, OverlaySettings.OwnStyle, StringComparison.OrdinalIgnoreCase) ? 1 : Math.Max(0, Array.IndexOf(MapTheme.All, MapTheme.Find(style))) + 2;
        string StyleAt(int i) => i <= 1 ? OverlaySettings.OwnStyle : MapTheme.All[i - 2].Name;
        Combo("Crosshair", "A crosshair in the middle of cameras that look the way the ship flies (its seat's forward, or its fixed railguns' line), in a theme's shape (Theme's own: the overlay theme's). Its colours are the overlay's.",
            cross, Pick(s.Crosshair, s.CrosshairStyle), i => { s.Crosshair = i > 0; if (i > 0) s.CrosshairStyle = StyleAt(i); });
        Combo("Nose marker", "In third person in a seat: a marker where the ship's nose points (the seat's forward), since the crosshair isn't the nose there. A ring with wings and a fin, in a theme's shape, set apart from the crosshair's, in the camera overlay's colours. Not shown in first person or camera views.",
            cross, Pick(s.NoseMarker, s.NoseStyle), i => { s.NoseMarker = i > 0; if (i > 0) s.NoseStyle = StyleAt(i); });
        Check("Fixed railguns", "Tie the crosshair to the ship's fixed railguns firing the camera's way: the window they can steer inside (5 degrees each way), where their line lands at the locked target's range, and IN ARC when that target is inside the window and within 10 km.",
            s.Railguns, v => s.Railguns = v);
        Check("Live gun state", "Ask WeaponCore about those railguns: how many are ready to fire (RDY), a widget per gun under the reticle (ready, loaded, loading, empty), whether one holds a target (TRACK), and a diamond where their barrels really point. Read only; without WeaponCore the crosshair stays as it is.",
            s.LiveGuns, v => s.LiveGuns = v);
        Check("Zoom and gun details", "In the lower left of a camera's picture: how far it is zoomed in (100%: not zoomed), and a line for each fixed railgun firing its way (RAIL 1, RAIL 2...) with its state (ready, loaded, loading, empty), tracking, fire control mode and subsystem. Stays readable when zoomed in past the guns' window.",
            s.CameraDetails, v => s.CameraDetails = v);
        Check("Railgun ready notice", "A notice (RAILGUN READY) over the camera view, Camera LCD screens and the target window for a couple of seconds whenever one of the ship's railguns becomes ready to fire.",
            s.ReadyPopup, v => s.ReadyPopup = v);

        EndColumn();

        // ---- right: the preview
        float pw = W / 2 - rightL - 0.03f;
        Controls.Add(new MyGuiControlLabel(new Vector2(rightL, top + 0.012f), text: "PREVIEW", textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER)
            { ColorMask = new Vector4(1f, 0.75f, 0.35f, 1) });
        var which = new MyGuiControlCombobox(new Vector2(rightL + pw, top + 0.012f), new Vector2(0.16f, 0.04f), originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_CENTER);
        which.AddItem(0, "Camera view", sort: false); which.AddItem(1, "Camera LCD", sort: false); which.AddItem(2, "Target View", sort: false);
        which.SelectItemByKey((int)previewFeed, sendEvent: false);
        which.ItemSelected += () => previewFeed = (Feed)(int)which.GetSelectedKey();
        Controls.Add(which);
        preview = new Vector3(rightL, top + 0.045f, pw);
        Controls.Add(new MyGuiControlLabel(new Vector2(rightL, H / 2 - 0.15f), textScale: 0.7f,
            text: "Your whole screen: drag the camera frame, Target View's window\nor a HUD strip to move it, a corner to resize. Stand-in picture.",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP));

        // the last section sits under the preview: the left column is full
        Column(0.06f, 0.21f, top + 0.3f);
        Section("DATA");
        Check("Range to locked target", "Show the range when a camera looks at the ship's locked target (the lock the game or Target View already has). Without a lock there is no range.",
            s.ShowRange, v => s.ShowRange = v);
        Check("Targeting readout", "In Target View's window: your weapons' fire control mode (auto, manual, painter) and the subsystem they go for, as set in their terminals, a marker with the block's name on the point you painted, and under the window an icon per weapon, shaped by kind (railgun, torpedo, point defence) and coloured by state (green ready, amber loaded or loading, red empty, grey off). Needs WeaponCore.",
            s.FireControl, v => s.FireControl = v);
        Check("Weapon icon letters", "Under each weapon icon below the target window, its state in a few letters: RDY ready, LD loaded, RLD reloading, MT empty, NR not ready, OFF off or broken, HOT slowed by heat, OVH overheated. The icons spread out to make room.",
            s.IconText, v => s.IconText = v);
        Combo("Weapon icons", "How the weapon icons below the target window are drawn. Plain shapes: a barrel, a dart, a circle. Silhouettes: a railgun, a torpedo and a turret, like the 3D Star Map's ship icons. Block previews: each weapon's own block picture from the game, tinted by its state.",
            TargetInfo.IconStyles, Math.Max(0, Math.Min(2, s.IconStyle)), v => s.IconStyle = v);
        Check("Ammo bars", "Under each weapon icon below the target window, a bar for how full its magazine is: amber when a quarter or less is left, an amber outline while it reloads, red when empty. Give a weapon a short name over its icon (and in the camera's gun lines) with a line in its Custom Data: overlay label = RG1 (up to 4 letters).",
            s.AmmoBars, v => s.AmmoBars = v);
        Check("Railgun aim gauge", "In the target window: where the locked target sits against your fixed railguns' line, as your seat sees it. The brackets are the 5 degrees each way the guns steer on their own; IN ARC when the target is inside them and in reach. A pointer at the edge shows which way to turn when it is further off. For flying in third person.",
            s.RailGauge, v => s.RailGauge = v);
        Combo("Painted point", "The point you painted on the target, in the target window: a small crosshair and the block's name, the name only (a dot marks the spot), or nothing.",
            TargetInfo.PaintMarks, Math.Max(0, Math.Min(2, s.PaintMark)), v => s.PaintMark = v);
        Combo("HUD strips", "On the HUD while you fly the ship: a strip with an icon per weapon (drawn as set above: its state, ammo bar, heat and letters), and a panel of the ammo your weapons load with how many are on board, in the ship's inventories and the weapons' own (amber: not enough for one more load in each gun that uses it; red: NONE). Drag them in the Target View preview, or move them from Virtual Displays' HUD tab.",
            StripChoices, (s.WeaponStrip ? 1 : 0) + (s.AmmoTotals ? 2 : 0), v => { s.WeaponStrip = (v & 1) != 0; s.AmmoTotals = (v & 2) != 0; previewFeed = Feed.Target; });
        Slider("LCD redraws", s.LcdFps, 2, 20, v => s.LcdFps = (int)Math.Round(v), v => (int)Math.Round(v) + " / s", "How often an LCD's overlay is repainted. Lower is cheaper.");
    }

    private static readonly string[] StripChoices = { "Off", "Weapons", "Ammo on board", "Both" };

    private void StyleCombo(string text, Feed feed, List<string> names)
    {
        var s = Plugin.Settings;
        int sel = 0;
        if (DestOverlay.TryParse(s.StyleOf(feed), out var cur))
            for (int i = 0; i < DestOverlay.Styles.Length; i++) if (DestOverlay.Styles[i].Style == cur) sel = i + 1;
        Combo(text, "The style of marks over this picture. \"Theme's own\" follows the theme (and the 3D Star Map's choice when it is followed).",
            names, sel, i => { s.SetStyle(feed, i == 0 ? OverlaySettings.OwnStyle : DestOverlay.Styles[i - 1].Style.ToString()); previewFeed = feed; });
    }

    public override bool Draw()
    {
        if (!base.Draw()) return false;
#if !LINUX
        if (tab == SecondTabNo) { DrawSecond(); return true; }
#endif
        if (preview is Vector3 pv)
        {
            try
            {
                var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X, pv.Y));
                var sz = MyGuiManager.GetScreenSizeFromNormalizedSize(new Vector2(pv.Z, 0));
                // the whole display at the screen's own shape, no taller than the 16:9 room it has (narrower and centred then)
                var full = MyGuiManager.GetFullscreenRectangle();
                float aspect = full.Width > 0 && full.Height > 0 ? (float)full.Height / full.Width : 9f / 16f;
                float bw = sz.X, bh = bw * aspect;
                if (bh > sz.X * 9f / 16f) { bh = sz.X * 9f / 16f; bw = bh / aspect; }
                var box = new Box(tl.X + (sz.X - bw) / 2, tl.Y, bw, bh);
                // the preview is the display scaled by k: everything is drawn where and as big as in game, times k
                float k = full.Height > 0 ? bh / full.Height : 1f;
                var look = Plugin.Settings.Resolve(previewFeed, Plugin.Map);
                previewCanvas.PushClip(box.X, box.Y, box.W, box.H);
                shown = box; shownFeed = previewFeed;
                if (previewFeed == Feed.Lcd) PreviewLcd(box, look);
                else if (previewFeed == Feed.Camera) PreviewCamera(box, k, look);
                else { PreviewTarget(box, k, look); PreviewStrips(box, k); }
                // the other plugins' areas only over Target View's: a camera's full-screen view covers the HUD
                if (previewFeed == Feed.Target) OtherPanels(box);
                if (previewFeed != Feed.Lcd) Handles(box);
                previewCanvas.PopClip();
            }
            catch (Exception e) { preview = null; Plugin.LogThrottled("settings preview failed: " + e.Message); }
            finally { previewCanvas.EndClips(); }
            // the preview is drawn over the controls, so an open dropdown's list is drawn again on top of it
            foreach (var c in Controls)
                if (c is MyGuiControlCombobox combo && combo.IsOpen) combo.Draw(m_transitionAlpha, m_transitionAlpha);
        }
        return true;
    }

    /// <summary>A camera LCD: the screen's own picture fills the preview (an LCD isn't on the HUD).</summary>
    private static void PreviewLcd(Box box, OverlayLook look)
    {
        DestOverlay.Feed(previewCanvas, box);
        if (look.Style != FeedOverlay.None)
            DestOverlay.Draw(previewCanvas, box, look.Style, look.Theme, Math.Max(1f, box.H / 220f), "Bow Camera",
                Plugin.Settings.ShowRange ? 4820 : double.NaN, true, look.Noise, Plugin.Now, "CAM");
    }

    /// <summary>
    /// A camera block's full-screen view, laid out as <see cref="ScreenFeeds"/> lays it out on the display, scaled by k:
    /// the marks in the camera box, the crosshair in the middle, the gun lines in the box's lower left.
    /// </summary>
    /// <returns>The gun lines' backing (empty when there are none).</returns>
    private static Box PreviewCamera(Box box, float k, OverlayLook look)
    {
        var s = Plugin.Settings;
        float sh = box.H / k;
        var cb = Place(box, Part(Feed.Camera, out _));
        float u = ScreenFeeds.CameraUnit(sh) * k;
        DestOverlay.Feed(previewCanvas, box);   // the camera's picture fills the screen
        if (look.Style != FeedOverlay.None)
            DestOverlay.Draw(previewCanvas, cb, look.Style, look.Theme, u, "Bow Camera", s.ShowRange ? 4820 : double.NaN, true, look.Noise, Plugin.Now, "CAM");
        if (!s.Crosshair) return default;
        // a sample: two railguns, the target in their window
        float cx = box.X + box.W / 2, cy = box.Y + box.H / 2;
        var view = new CrosshairView { X = cx, Y = cy, GunX = cx + 3 * u, GunY = cy + 5 * u };
        if (s.Railguns) { view.Guns = 2; view.ArcW = view.ArcH = box.H * 0.16f; view.InArc = true; if (s.LiveGuns) { view.Live = true; view.Known = 2; view.Ready = 1; view.Tracking = true; view.States = CrosshairView.With(CrosshairView.With(0, 0, GunState.Ready), 1, GunState.Loading); view.AimX = cx + 14 * u; view.AimY = cy - 9 * u; } }
        var details = s.CameraDetails
            ? new CameraInfo { Zoom = 2.5f, GunCount = s.Railguns ? 2 : 0, Guns = new[] { "RAIL 1   RDY   TRACK   AUTO   SUB ANY", "RAIL 2   LOADING   AUTO   SUB ANY" } }
            : default;
        view.LabelFloor = CameraInfo.Top(cb, u, details);   // the window's label stays clear of the details
        Crosshair.Draw(previewCanvas, look.Theme, s.CrosshairStyleFor(look.Theme), u, view, box);
        if (!s.CameraDetails) return default;
        CameraInfo.Draw(previewCanvas, cb, look.Theme, u, details);
        return CameraInfo.Bounds(cb, u, details);
    }

    /// <summary>Target View's window where that plugin last put it (a stand-in place if it hasn't been up yet), the readout
    /// over it and the weapon icons under it, as drawn on the display, scaled by k. The rest of the screen is the game's view.</summary>
    private static void PreviewTarget(Box box, float k, OverlayLook look)
    {
        var s = Plugin.Settings;
        previewCanvas.Rect(box.X, box.Y, box.W, box.H, new MapColor(14, 20, 30, 255));
        var win = Place(box, Part(Feed.Target, out _));
        DestOverlay.Feed(previewCanvas, win);
        // the window's unit on the display, scaled
        float unit = Math.Max(1f, win.H / k / 220f) * k;
        if (look.Style == FeedOverlay.None) return;
        previewCanvas.PushClip(win.X, win.Y, win.W, win.H);
        DestOverlay.Draw(previewCanvas, win, look.Style, look.Theme, unit, "TARGET", s.ShowRange ? 4820 : double.NaN, true, look.Noise, Plugin.Now, "TGT");
        if (!s.FireControl) { previewCanvas.PopClip(); return; }
        var st = new[] { GunState.Ready, GunState.Loading, GunState.Ready, GunState.Ready, GunState.Ready, GunState.Ready, GunState.Loaded, GunState.Ready, GunState.Ready, GunState.Ready, GunState.Ready, GunState.Ready };
        var kinds = new[] { 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 2, 2 };
        var info = new TargetInfo
        {
            Weapons = 12, Control = "MIXED", SubSystem = "MIXED", Paint = true, PaintUsed = true,
            Rail = new TargetInfo.Group { Count = 2, Ready = 1, Known = true, Control = "PAINTER", SubSystem = "POWER" },
            Torp = new TargetInfo.Group { Count = 4, Ready = 4, Known = true, Control = "AUTO", SubSystem = "THRUST" },
            Pdc = new TargetInfo.Group { Count = 6, Ready = 6, Known = true, Control = "AUTO", SubSystem = "ANY" },
            PaintX = win.X + win.W * 0.42f, PaintY = win.Y + win.H * 0.58f, PaintName = "REACTOR", PaintMark = s.PaintMark,
            Aim = s.RailGauge ? new RailAim { Has = true, Guns = 2, Right = 2.4f, Up = -1.3f, InReach = true } : default,
            IconStates = st, IconKinds = kinds, IconCount = st.Length,
            IconAmmo = s.AmmoBars ? new[] { 1f, 0f, 1f, 1f, 1f, 1f, 0.3f, 0.8f, 0.8f, 0.6f, 0.9f, 1f } : null,
            IconLoading = new[] { false, true, false, false, false, false, false, false, false, false, false, false },
        };
        DestOverlay.ReadoutRoom(previewCanvas, win, look.Style, unit, out float roomBottom, out float roomRight);
        TargetInfo.Draw(previewCanvas, win, look.Theme, unit, info, roomBottom, roomRight);
        previewCanvas.PopClip();
        // a weapon each, under the window
        TargetInfo.DrawIcons(previewCanvas, win.X, win.Bottom + 2 * unit, win.W, unit, info, s.IconText, s.IconStyle);
    }

    private static readonly AmmoLine[] sampleAmmo =
    {
        new AmmoLine { Name = "Railgun Slug", Count = 6, Users = 2, Low = 2 },
        new AmmoLine { Name = "Torpedo", Count = 3, Users = 4, Low = 4 },
        new AmmoLine { Name = "PDC Box", Count = 0, Users = 6, Low = 6 },
    };

    /// <summary>The HUD strips where they go on the display, scaled by k, with stand-in weapons and ammo.</summary>
    private static void PreviewStrips(Box box, float k)
    {
        var s = Plugin.Settings;
        stripShown[0] = stripShown[1] = default;
        if (!s.Enabled) return;
        float u = ScreenFeeds.CameraUnit(box.H / k) * k;
        if (s.WeaponStrip)
        {
            var st = new[] { GunState.Ready, GunState.Loading, GunState.Ready, GunState.Empty, GunState.Ready, GunState.Ready, GunState.Loaded, GunState.Ready, GunState.Ready, GunState.Ready, GunState.Empty, GunState.Ready };
            var info = new TargetInfo
            {
                Weapons = 12, IconStates = st, IconKinds = new[] { 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 2, 2 }, IconCount = st.Length,
                IconAmmo = s.AmmoBars ? new[] { 1f, 0f, 1f, 0f, 1f, 1f, 0.3f, 0.8f, 0.8f, 0.6f, 0f, 1f } : null,
                IconLoading = new[] { false, true, false, false, false, false, false, false, false, false, false, false },
            };
            var a = Anchor(false);
            stripShown[0] = HudStrips.Weapons(previewCanvas, box.X + a.X * box.W, box.Y + a.Y * box.H, HudStrips.StripRoom * box.W, u, info, s.IconText, s.IconStyle);
        }
        if (s.AmmoTotals)
        {
            var a = Anchor(true);
            stripShown[1] = HudStrips.Ammo(previewCanvas, box.X + a.X * box.W, box.Y + a.Y * box.H, u, sampleAmmo, sampleAmmo.Length);
        }
        // the one under the mouse (or dragged) outlined
        var m = Mouse();
        for (int i = 0; i < 2; i++)
        {
            var b = stripShown[i];
            if (b.W <= 0 || !(grabStrip == i || grab == Grab.None && Inside(b, m))) continue;
            var col = new MapColor(255, 255, 255, 200);
            previewCanvas.Line(b.X, b.Y, b.Right, b.Y, 1, col); previewCanvas.Line(b.Right, b.Y, b.Right, b.Bottom, 1, col);
            previewCanvas.Line(b.Right, b.Bottom, b.X, b.Bottom, 1, col); previewCanvas.Line(b.X, b.Bottom, b.X, b.Y, 1, col);
        }
    }

    /// <summary>A strip's anchor (the middle of its bottom edge) as fractions of the display: where it is being dragged, else the setting.</summary>
    private static Vector2 Anchor(bool ammo)
    {
        if (grabStrip == (ammo ? 1 : 0)) return new Vector2(dragRect.X, dragRect.Y);
        var s = Plugin.Settings;
        return ammo ? new Vector2(s.AmmoX, s.AmmoY) : new Vector2(s.StripX, s.StripY);
    }

    private static bool Inside(Box b, Vector2 m) => m.X >= b.X && m.X <= b.Right && m.Y >= b.Y && m.Y <= b.Bottom;

    // ---- dragging the camera frame or Target View's window in the preview

    private enum Grab { None, Move, Size }
    private static Box shown;          // the preview's display box last drawn (pixels)
    private static Feed shownFeed;
    private static Grab grab;
    private static Feed grabFeed;
    private static Vector4 dragRect;   // the part's place while dragged (fractions of the display)
    private static Vector2 grabAt;     // where the mouse took it (fractions)
    private static readonly Box[] stripShown = new Box[2];   // the HUD strips in the Target View preview, last drawn (pixels)
    private static int grabStrip = -1;  // the HUD strip being dragged (0 weapons, 1 ammo), its anchor in dragRect.X, Y

    /// <summary>The draggable part of a preview, as fractions of the display: the camera frame (a setting), or Target
    /// View's window (that plugin's setting; where it was last seen, or a stand-in place, when it can't be read).</summary>
    private static Vector4 Part(Feed feed, out bool movable)
    {
        if (grab != Grab.None && grabFeed == feed && grabStrip < 0) { movable = true; return dragRect; }
        if (feed == Feed.Camera)
        {
            var s = Plugin.Settings;
            movable = true;
            return new Vector4(s.CamX, s.CamY, s.CamW, s.CamH);
        }
        movable = Links.TargetViewPlace(out var r);
        if (movable || HudAreas.LastWindow(out r)) return r;
        float ar = shown.H > 0 ? shown.W / shown.H : 16f / 9f;
        return new Vector4(0.66f, 0.08f, 0.3f, 0.3f * ar * 9f / 16f);   // a 16:9 window at the top right
    }

    private static Box Place(Box box, Vector4 r) => new Box(box.X + r.X * box.W, box.Y + r.Y * box.H, r.Z * box.W, r.W * box.H);

    /// <summary>The resize grip's size in the preview (pixels).</summary>
    private static float GripSize(Box box) => Math.Max(7f, box.H / 28f);

    private static Vector2 Mouse() => MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);

    /// <summary>Takes, moves and lets go of the part under the mouse; saved when let go.</summary>
    private void Drag()
    {
        if (preview == null || shown.W <= 0 || shownFeed == Feed.Lcd) { grab = Grab.None; grabStrip = -1; return; }
        var input = MyInput.Static;
        var m = Mouse();
        var box = shown;
        var at = new Vector2((m.X - box.X) / box.W, (m.Y - box.Y) / box.H);
        if (grab == Grab.None)
        {
            if (!input.IsNewLeftMousePressed()) return;
            foreach (var c in Controls) if (c is MyGuiControlCombobox combo && combo.IsOpen) return;   // a click on an open list over the preview
            // a HUD strip (drawn over the rest): moved by its anchor, its size is its own
            if (shownFeed == Feed.Target)
                for (int i = 1; i >= 0; i--)
                    if (stripShown[i].W > 0 && Inside(stripShown[i], m))
                    {
                        var a = Anchor(i == 1);
                        grab = Grab.Move; grabStrip = i; grabFeed = shownFeed; dragRect = new Vector4(a.X, a.Y, 0, 0); grabAt = at;
                        FocusedControl = null;
                        return;
                    }
            var r = Part(shownFeed, out bool movable);
            if (!movable) return;
            var p = Place(box, r);
            float g = GripSize(box);
            if (m.X >= p.Right - g && m.X <= p.Right + 2 && m.Y >= p.Bottom - g && m.Y <= p.Bottom + 2) grab = Grab.Size;
            else if (m.X >= p.X && m.X <= p.Right && m.Y >= p.Y && m.Y <= p.Bottom) grab = Grab.Move;
            else return;
            grabFeed = shownFeed; dragRect = r; grabAt = at;
            FocusedControl = null;
            return;
        }
        if (input.IsLeftMousePressed() && grabFeed == shownFeed)
        {
            float dx = at.X - grabAt.X, dy = at.Y - grabAt.Y;
            grabAt = at;
            if (grabStrip >= 0) { dragRect.X = Math.Max(0, Math.Min(1, dragRect.X + dx)); dragRect.Y = Math.Max(0.02f, Math.Min(1, dragRect.Y + dy)); return; }
            var r = dragRect;
            float min = grabFeed == Feed.Camera ? OverlaySettings.MinCam : 0.05f;
            if (grab == Grab.Move) { r.X = Math.Max(0, Math.Min(1 - r.Z, r.X + dx)); r.Y = Math.Max(0, Math.Min(1 - r.W, r.Y + dy)); }
            else { r.Z = Math.Max(min, Math.Min(1 - r.X, r.Z + dx)); r.W = Math.Max(min, Math.Min(1 - r.Y, r.W + dy)); }
            dragRect = r;
            return;
        }
        // let go: saved where it was put
        var done = dragRect;
        var feed = grabFeed;
        grab = Grab.None;
        if (grabStrip >= 0)
        {
            Plugin.Settings.SetStrip(grabStrip == 1, done.X, done.Y);
            grabStrip = -1;
            Plugin.SaveSettings();
            return;
        }
        HudAreas.Move(feed == Feed.Camera ? HudAreas.Frame : HudAreas.WindowName, done);
    }

    /// <summary>The draggable part's outline and its resize grip; brighter under the mouse or while dragged.</summary>
    private static void Handles(Box box)
    {
        var r = Part(shownFeed, out bool movable);
        if (!movable) return;
        var p = Place(box, r);
        var m = Mouse();
        bool hot = grab != Grab.None || (m.X >= p.X && m.X <= p.Right && m.Y >= p.Y && m.Y <= p.Bottom);
        var col = new MapColor(255, 255, 255, hot ? 200 : 90);
        if (hot)
        {
            previewCanvas.Line(p.X, p.Y, p.Right, p.Y, 1, col); previewCanvas.Line(p.Right, p.Y, p.Right, p.Bottom, 1, col);
            previewCanvas.Line(p.Right, p.Bottom, p.X, p.Bottom, 1, col); previewCanvas.Line(p.X, p.Bottom, p.X, p.Y, 1, col);
        }
        float g = GripSize(box);
        previewCanvas.Rect(p.Right - g, p.Bottom - g, g, g, new MapColor(255, 255, 255, hot ? 170 : 80));
        previewCanvas.Line(p.Right - g + 2, p.Bottom - 2, p.Right - 2, p.Bottom - g + 2, 1, new MapColor(20, 24, 30, 220));
    }

    private static readonly MapColor OtherBlue = MapColor.Rgb(0x4DA6FF), GameGrey = MapColor.Rgb(0xB4B8C0);

    /// <summary>
    /// Over the Target View preview (the whole display): the panels other plugins and the game's own HUD
    /// have on the screen, so the camera's marks can be kept clear. Plugins' panels are blue boxes labelled with their
    /// plugin, name and where to move them; the game's are grey ("Game: toolbar"); a temporary one (up only for a while,
    /// a picture in picture) is a dashed outline with no fill. Faint when not showing right now. A full-screen area isn't
    /// shown: it's only there when everything else is covered anyway.
    /// </summary>
    private static void OtherPanels(Box box)
    {
        // the other plugins' areas are asked for a few times a second, not every frame (their areas functions are
        // written on that promise); the kept list is drawn in between
        if (Plugin.Now >= nextAreas || Plugin.Now < nextAreas - 1)
        {
            nextAreas = Plugin.Now + 0.25;
            others = HudAreas.Others();
        }
        if (others == null || others.Count == 0) return;
        float t = Math.Max(8f, box.H / 34f);
        placed.Clear();
        foreach (var a in others)
        {
            var r = a.Item3;
            if (!(r.Z > 0 && r.W > 0) || r.Z * r.W > 0.9f) continue;
            float x = box.X + r.X * box.W, y = box.Y + r.Y * box.H, w = r.Z * box.W, h = r.W * box.H;
            // kept inside the preview's frame (an area at the screen's edge would draw its outline just past it)
            float x1 = Math.Min(x + w, box.Right - 1), y1 = Math.Min(y + h, box.Bottom - 1);
            x = Math.Max(x, box.X); y = Math.Max(y, box.Y); w = x1 - x; h = y1 - y;
            if (w < 2 || h < 2) continue;
            bool game = a.Item1 == HudAreasVanilla.Owner, temp = a.Item6;
            var hue = game ? GameGrey : OtherBlue;
            // outline, words and fill: hidden ones dimmer but still easy to see (as Virtual Displays draws them)
            bool on = a.Item4;
            var col = hue.WithAlpha((game ? (on ? 190 : 130) : (on ? 220 : 150)) / 255f);
            var ink = hue.WithAlpha((game ? (on ? 230 : 175) : (on ? 240 : 185)) / 255f);
            var fill = hue.WithAlpha((game ? (on ? 40 : 20) : (on ? 45 : 22)) / 255f);
            if (temp) Dashed(x, y, w, h, col);
            else
            {
                previewCanvas.Rect(x, y, w, h, fill);
                previewCanvas.Line(x, y, x + w, y, 1, col); previewCanvas.Line(x + w, y, x + w, y + h, 1, col);
                previewCanvas.Line(x + w, y + h, x, y + h, 1, col); previewCanvas.Line(x, y + h, x, y, 1, col);
            }
            string label = (game ? "Game" : a.Item1) + ": " + a.Item2;
            bool move = !game && !string.IsNullOrEmpty(a.Item5) && h > 2 * t + 4;
            string moveText = move ? "Move: " + a.Item5 : null;
            float lw = Math.Max(previewCanvas.TextWidth(label, t), move ? previewCanvas.TextWidth(moveText, t * 0.85f) : 0), lh = move ? 2.1f * t : 1.15f * t;
            // the label at the box's top left, else its bottom left, else none (the outline still shows): never over another
            float lx = Math.Max(box.X + 1, Math.Min(x + 2, box.Right - 2 - lw));
            float top = h > t + 2 ? y + 1 : Math.Max(box.Y, y - t - 1), bottom = Math.Max(box.Y, Math.Min(y + h - lh - 1, box.Bottom - lh));
            float ly;
            if (Free(lx, top, lw, lh)) ly = top;
            else if (Free(lx, bottom, lw, lh)) ly = bottom;
            else continue;
            placed.Add(new Box(lx, ly, lw, lh));
            previewCanvas.Text(label, lx, ly, t, ink);
            // where the player moves it, under the label when there is room
            if (move) previewCanvas.Text(moveText, lx, ly + t + 1, t * 0.85f, ink.WithAlpha(0.75f));
        }
    }

    private static readonly List<Box> placed = new List<Box>();
    private static List<VRage.MyTuple<string, string, VRageMath.Vector4, bool, string, bool>> others;
    private static double nextAreas;

    /// <summary>No label placed so far overlaps this one.</summary>
    private static bool Free(float x, float y, float w, float h)
    {
        foreach (var b in placed)
            if (x < b.Right && b.X < x + w && y < b.Bottom && b.Y < y + h) return false;
        return true;
    }

    /// <summary>A dashed outline (6 px dashes).</summary>
    private static void Dashed(float x, float y, float w, float h, MapColor col)
    {
        const float dash = 6, gap = 4;
        void Side(float x0, float y0, float x1, float y1)
        {
            float len = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            if (len <= 0) return;
            float ux = (x1 - x0) / len, uy = (y1 - y0) / len;
            for (float d = 0; d < len; d += dash + gap)
            {
                float e = Math.Min(len, d + dash);
                previewCanvas.Line(x0 + ux * d, y0 + uy * d, x0 + ux * e, y0 + uy * e, 1, col);
            }
        }
        Side(x, y, x + w, y); Side(x + w, y, x + w, y + h); Side(x + w, y + h, x, y + h); Side(x, y + h, x, y);
    }

    // ---- layout helpers (as in the System Map's settings window)

    private void Column(float label, float control, float top) { labelX = label; controlX = control; y = top; columnTop = top; columnStart = Controls.Count; }

    /// <summary>A dark panel behind the column just laid out, so its text reads on a bright screen.</summary>
    private void EndColumn()
    {
        float x0 = labelX - 0.012f, x1 = controlX + SliderW + 0.085f, y0 = columnTop - 0.012f, y1 = y - Gap + 0.008f;
        Controls.Add(new MyGuiControlPanel(new Vector2(x0, y0), new Vector2(x1 - x0, y1 - y0), Tint, MyGuiConstants.BLANK_TEXTURE,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP), columnStart);
    }

    private void Section(string title)
    {
        y += 0.004f;
        Controls.Add(new MyGuiControlLabel(new Vector2(labelX, y + 0.012f), text: title, textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER)
            { ColorMask = new Vector4(1f, 0.75f, 0.35f, 1) });
        var sep = new MyGuiControlSeparatorList();
        sep.AddHorizontal(new Vector2(labelX, y + 0.030f), controlX + SliderW + 0.07f - labelX);
        Controls.Add(sep);
        y += 0.030f + Gap + 0.002f;
    }

    /// <summary>Lays out a row as tall as its control: the control and its label centred in it, then the gap.</summary>
    private void Row(string text, string tip, MyGuiControlBase control, float h)
    {
        float mid = y + h / 2;
        Label(text, tip, mid);
        control.Position = new Vector2(controlX, mid);
        Controls.Add(control);
        y += h + Gap;
    }

    private void Label(string text, string tip, float mid)
    {
        var l = new MyGuiControlLabel(new Vector2(labelX + 0.01f, mid), text: text, textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        if (tip != null) l.SetToolTip(tip);
        Controls.Add(l);
    }

    private void Check(string text, string tip, bool value, Action<bool> set)
    {
        var c = new MyGuiControlCheckbox(Vector2.Zero, toolTip: tip, isChecked: value, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        c.IsCheckedChanged += cb => { try { set(cb.IsChecked); } catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); } };
        Row(text, tip, c, CheckH);
    }

    private void Slider(string text, float value, float min, float max, Action<float> set, Func<float, string> show, string tip = null)
    {
        var sl = new MyGuiControlSlider(Vector2.Zero, min, max, SliderW, value, toolTip: tip, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        sl.Value = value;
        const float h = ComboH;
        var v = new MyGuiControlLabel(new Vector2(controlX + SliderW + 0.01f, y + h / 2), text: show(value), textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        sl.ValueChanged += x => { v.Text = show(x.Value); try { set(x.Value); } catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); } };
        Controls.Add(v);
        Row(text, tip, sl, h);
    }

    private void Combo(string text, string tip, IList<string> items, int selected, Action<int> set)
    {
        var c = new MyGuiControlCombobox(Vector2.Zero, new Vector2(SliderW + 0.06f, ComboH), toolTip: tip, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        for (int i = 0; i < items.Count; i++) c.AddItem(i, items[i], sort: false);
        c.SelectItemByKey(selected, sendEvent: false);
        c.ItemSelected += () => { try { set((int)c.GetSelectedKey()); } catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); } };
        Row(text, tip, c, ComboH);
    }
}
