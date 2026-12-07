using System;
using System.Collections.Generic;
using System.Text;
using Sandbox;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace ProtogenCameraOverlays;

/// <summary>
/// The settings window: Pulsar's Config button for the plugin, or Ctrl+Alt+O in game. Changes apply at once and are
/// saved when it closes. The right side previews the chosen look over a stand-in picture.
/// </summary>
internal sealed class SettingsScreen : MyGuiScreenBase
{
    private const float W = 0.86f, H = 0.97f, SliderW = 0.15f;
    /// <summary>The same gap under every row; the height each kind of control is drawn at (a checkbox's own Size is
    /// taller than the box it draws, so the drawn heights are used).</summary>
    private const float Gap = 0.006f, ComboH = 0.035f, CheckH = 0.033f;
    private const float MinBack = 0.96f;
    private static readonly Vector4 Tint = new Vector4(0.02f, 0.03f, 0.05f, 0.82f);
    private static SettingsScreen open;
    private static readonly GameCanvas previewCanvas = new GameCanvas();
    /// <summary>The picture previewed (kept while the game runs).</summary>
    private static Feed previewFeed = Feed.Camera;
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

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);
        preview = null;
        var s = Plugin.Settings;
        var caption = AddCaption("Protogen Systems Camera Overlays");
        float top = caption.Position.Y + caption.Size.Y / 2 + 0.03f;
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
        Check("Follow the System Map", "Use the theme, overlay style and overlay colours set in the SDX2 System Map plugin"
            + (Plugin.Map == null ? " (it has no settings on this PC yet)." : "."), s.FollowMap, v => { s.FollowMap = v; RecreateControls(false); });
        var themes = new List<string>();
        foreach (var t in MapTheme.All) themes.Add(t.Name);
        string themeNote = s.FollowMap && Plugin.Map != null ? "Theme (map's: " + Plugin.Map.Theme.Base.Name + ")" : "Theme";
        Combo(themeNote, "The colours, and the style of marks where a picture below is set to the theme's own. Used when the System Map isn't followed.",
            themes, Math.Max(0, Array.IndexOf(MapTheme.All, MapTheme.Find(s.Theme))), i => s.Theme = MapTheme.All[i].Name);
        var styles = new List<string> { "Theme's own" };
        foreach (var st in DestOverlay.Styles) styles.Add(st.Name);
        StyleCombo("Camera view marks", Feed.Camera, styles);
        StyleCombo("Camera LCD marks", Feed.Lcd, styles);
        StyleCombo("Target View marks", Feed.Target, styles);
        Check("Screen noise", "Scan lines and flecks of static (those styles that have them).", s.Noise, v => s.Noise = v);
        Slider("Opacity", s.Opacity, 0.3f, 1f, v => s.Opacity = v, v => (int)Math.Round(v * 100) + " %", "How solid the marks are.");

        Section("CROSSHAIR");
        Check("Forward cameras", "A crosshair in the middle of cameras that look the way the ship flies (its seat's forward, or its fixed railguns' line).",
            s.Crosshair, v => s.Crosshair = v);
        var cross = new List<string> { "Theme's own" };
        foreach (var t in MapTheme.All) cross.Add(t.Name);
        int crossSel = string.Equals(s.CrosshairStyle, OverlaySettings.OwnStyle, StringComparison.OrdinalIgnoreCase) ? 0 : Array.IndexOf(MapTheme.All, MapTheme.Find(s.CrosshairStyle)) + 1;
        Combo("Crosshair style", "The crosshair's shape. Its colours are the overlay's.", cross, Math.Max(0, crossSel),
            i => s.CrosshairStyle = i == 0 ? OverlaySettings.OwnStyle : MapTheme.All[i - 1].Name);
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
        Controls.Add(new MyGuiControlLabel(new Vector2(rightL, H / 2 - 0.2f), textScale: 0.7f,
            text: "The stand-in picture is not a real feed. In game the marks are dim\nand the range reads ---- until a camera looks at a locked target.",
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
        Combo("Weapon icons", "How the weapon icons below the target window are drawn. Plain shapes: a barrel, a dart, a circle. Silhouettes: a railgun, a torpedo and a turret, like the System Map's ship icons. Block previews: each weapon's own block picture from the game, tinted by its state.",
            TargetInfo.IconStyles, Math.Max(0, Math.Min(2, s.IconStyle)), v => s.IconStyle = v);
        Slider("LCD redraws", s.LcdFps, 2, 20, v => s.LcdFps = (int)Math.Round(v), v => (int)Math.Round(v) + " / s", "How often an LCD's overlay is repainted. Lower is cheaper.");

        // ---- bottom
        float bottom = H / 2 - 0.025f;
        Controls.Add(new MyGuiControlButton(new Vector2(-0.1f, bottom), text: new StringBuilder("Defaults"),
            toolTip: "Reset every setting here.", originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: b => { Plugin.ResetSettings(); RecreateControls(false); }));
        Controls.Add(new MyGuiControlButton(new Vector2(0.1f, bottom), text: new StringBuilder("Close"),
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM, onButtonClick: b => CloseScreen()));
    }

    private void StyleCombo(string text, Feed feed, List<string> names)
    {
        var s = Plugin.Settings;
        int sel = 0;
        if (DestOverlay.TryParse(s.StyleOf(feed), out var cur))
            for (int i = 0; i < DestOverlay.Styles.Length; i++) if (DestOverlay.Styles[i].Style == cur) sel = i + 1;
        Combo(text, "The style of marks over this picture. \"Theme's own\" follows the theme (and the System Map's choice when it is followed).",
            names, sel, i => { s.SetStyle(feed, i == 0 ? OverlaySettings.OwnStyle : DestOverlay.Styles[i - 1].Style.ToString()); previewFeed = feed; });
    }

    public override bool Draw()
    {
        if (!base.Draw()) return false;
        if (preview is Vector3 pv)
        {
            try
            {
                var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X, pv.Y));
                var sz = MyGuiManager.GetScreenSizeFromNormalizedSize(new Vector2(pv.Z, 0));
                var box = new Box(tl.X, tl.Y, sz.X, sz.X * 9f / 16f);
                var look = Plugin.Settings.Resolve(previewFeed, Plugin.Map);
                previewCanvas.PushClip(box.X, box.Y, box.W, box.H);
                DestOverlay.Feed(previewCanvas, box);
                bool cam = previewFeed != Feed.Target;
                if (look.Style != FeedOverlay.None)
                    DestOverlay.Draw(previewCanvas, box, look.Style, look.Theme, Math.Max(1f, box.H / 220f), cam ? "Bow Camera" : "TARGET",
                        Plugin.Settings.ShowRange ? 4820 : double.NaN, true, look.Noise, Plugin.Now, cam ? "CAM" : "TGT");
                if (cam && Plugin.Settings.Crosshair)
                {
                    // a sample: two railguns, the target in their window
                    float bu = Math.Max(1f, box.H / 220f), cx = box.X + box.W / 2, cy = box.Y + box.H / 2;
                    var view = new CrosshairView { X = cx, Y = cy, GunX = cx + 3 * bu, GunY = cy + 5 * bu };
                    if (Plugin.Settings.Railguns) { view.Guns = 2; view.ArcW = view.ArcH = box.H * 0.3f; view.InArc = true; if (Plugin.Settings.LiveGuns) { view.Live = true; view.Known = 2; view.Ready = 1; view.Tracking = true; view.States = CrosshairView.With(CrosshairView.With(0, 0, GunState.Ready), 1, GunState.Loading); view.AimX = cx + 14 * bu; view.AimY = cy - 9 * bu; } }
                    var details = Plugin.Settings.CameraDetails
                        ? new CameraInfo { Zoom = 2.5f, GunCount = Plugin.Settings.Railguns ? 2 : 0, Guns = new[] { "RAIL 1   RDY   TRACK   AUTO   SUB ANY", "RAIL 2   LOADING   AUTO   SUB ANY" } }
                        : default;
                    view.LabelFloor = CameraInfo.Top(box, bu, details);   // the window's label stays clear of the details
                    Crosshair.Draw(previewCanvas, look.Theme, Plugin.Settings.CrosshairStyleFor(look.Theme), bu, view, box);
                    if (Plugin.Settings.CameraDetails) CameraInfo.Draw(previewCanvas, box, look.Theme, bu, details);
                }
                if (!cam && Plugin.Settings.FireControl && look.Style != FeedOverlay.None)
                    TargetInfo.Draw(previewCanvas, box, look.Theme, Math.Max(1f, box.H / 220f), new TargetInfo
                    {
                        Weapons = 12, Control = "MIXED", SubSystem = "MIXED", Paint = true, PaintUsed = true,
                        Rail = new TargetInfo.Group { Count = 2, Ready = 1, Known = true, Control = "PAINTER", SubSystem = "POWER" },
                        Torp = new TargetInfo.Group { Count = 4, Ready = 4, Known = true, Control = "AUTO", SubSystem = "THRUST" },
                        Pdc = new TargetInfo.Group { Count = 6, Ready = 6, Known = true, Control = "AUTO", SubSystem = "ANY" },
                        PaintX = box.X + box.W * 0.42f, PaintY = box.Y + box.H * 0.58f, PaintName = "REACTOR",
                    });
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
