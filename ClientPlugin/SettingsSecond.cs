using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Game;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace ProtogenCameraOverlays;

/// <summary>
/// The 2nd Screen tab: Camera Overlays' three windows on the shared Protogen second screen (Target View with each of its
/// parts shown or hidden, the weapon icons, the ammo on board), and a preview of that screen with every plugin's window
/// as a box (these in amber, the others' in blue). Drag a box to move it, an edge or corner to size it, the wheel to make
/// it bigger or smaller, right-click for its automatic place again: the same as the other plugins' 2nd Screen tabs.
/// </summary>
internal sealed partial class SettingsScreen
{
    private float secondTop;
    private readonly SecondScreenHub.Editor layoutEditor = new SecondScreenHub.Editor();
    /// <summary>The area below the row of buttons in the preview, in screen pixels (0 wide: nothing to drag).</summary>
    private RectangleF layoutArea;
    private string layoutHover;
    private static string secondNote;

    private void SecondPage(OverlaySettings s, float top)
    {
        secondTop = top;
        float leftL = -W / 2 + 0.03f, leftC = -0.2f, rightL = 0.07f;

        // ---- left: Target View's window and what it shows
        Column(leftL, leftC, top);
        Section("TARGET VIEW WINDOW");
        var t = SecondScreen.Target;
        Check("On the second screen", "Target View's picture of your locked target, with the overlay over it, in a window on another monitor shared with the other Protogen plugins' windows."
            + (Links.TargetViewFound && !Links.PictureFound ? " This version of Target View doesn't hand out its picture: the window shows the overlay over a dark box." : ""),
            s.SecondTarget.On, v => { t.SetOn(v); RecreateControls(false); });
        Check("Hide until locked", "Hidden until Target View shows a target, then up by itself, and hidden again a few seconds after the lock is gone. Its button at the top of the second screen still shows it.",
            s.SecondTarget.Auto, v => t.SetAuto(v));
        Slider("Picture rate", s.SecondFps, 5, 30, v => s.SecondFps = (int)Math.Round(v), v => (int)Math.Round(v) + " / s", "How many times a second the target's picture is copied from the game. Lower is cheaper.");
        Slider("Share", ToSharePos(s.SecondTarget.Share), 0, 1, v => t.SetShare(ShareAt(v)), v => ShareAt(v) + " %", "Its share of the second screen beside the other windows, where it is placed automatically.");
        Section("IT SHOWS");
        foreach (var (part, name, tip) in SecondPaint.PartNames)
        {
            var p = part;
            Check(name, tip, (s.SecondShows & p) != 0, v => { if (v) s.SecondShows |= p; else s.SecondShows &= ~p; });
        }
        Section("LAYOUT");
        float bw = (SliderW + 0.06f + controlX - labelX) / 2;
        var hub = SecondScreen.Hub;
        AddButton("Edit on 2nd screen", "Puts the layout editor over the second screen: drag each window to move it, an edge or corner to size it. Done (top right) ends it.",
            labelX + bw / 2, () =>
            {
                if (hub == null || !hub.StartEdit()) secondNote = SecondScreenHub.EditingAny ? "The layout is already being edited on the second screen." : "No second screen is on to edit.";
                else secondNote = "Editing the layout on the second screen: Done (top right) ends it.";
            }, bw);
        AddButton("Reset layout", "Every window back to its automatic place.", labelX + bw * 1.5f, () =>
        {
            SecondScreenHub.ResetLayout();
            SecondScreen.Relayout();
            secondNote = "Every window is back in its automatic place.";
        }, bw);
        y += 0.045f;
        EndColumn();

        // ---- right: the preview of the whole second screen, then the other two windows
        Column(rightL - 0.01f, 0.21f, top + 0.33f);
        Section("WEAPON STATUS WINDOW");
        var w = SecondScreen.Weapons;
        Check("On the second screen", "An icon per weapon, as large as the window: its state, ammo bar, heat and letters, drawn as set on the Settings tab.",
            s.SecondWeapons.On, v => { w.SetOn(v); RecreateControls(false); });
        Check("Hide until in a ship", "Hidden until you control a ship with WeaponCore weapons.", s.SecondWeapons.Auto, v => w.SetAuto(v));
        Section("AMMO ON BOARD WINDOW");
        var a = SecondScreen.Ammo;
        Check("On the second screen", "The ammo your weapons load and how much of it is on board (amber: low, red: none), as large as the window.",
            s.SecondAmmo.On, v => { a.SetOn(v); RecreateControls(false); });
        Check("Hide until in a ship", "Hidden until you control a ship whose weapons load ammo.", s.SecondAmmo.Auto, v => a.SetAuto(v));
        Section("ALL THREE");
        var names = SecondScreen.ScreenNames();
        int pick = 0;
        var devices = SecondScreen.Devices();
        for (int i = 0; i < devices.Count; i++) if (s.SecondTarget.Monitor.Length > 0 && devices[i] == s.SecondTarget.Monitor) pick = i + 1;
        Combo("Monitor", "The monitor they open on (Auto: the first one that isn't your main one). On a shared screen, the leading plugin's monitor is used.",
            names, pick, i => { string d = i == 0 || i - 1 >= devices.Count ? "" : devices[i - 1]; foreach (var p in SecondScreen.All) p.SetMonitor(d); });
        Check("Fill their place", "Without a border, filling their place (off: normal windows you move; double-click a window to switch). On a shared screen every window fills its place.",
            s.SecondTarget.Fill, v => { foreach (var p in SecondScreen.All) p.SetFill(v); });
        if (!string.IsNullOrEmpty(secondNote))
            Controls.Add(new MyGuiControlLabel(new Vector2(labelX, y + 0.01f), text: secondNote, textScale: 0.65f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));
    }

    private void AddButton(string text, string tip, float x, Action click, float width)
    {
        Controls.Add(new MyGuiControlButton(new Vector2(x, y + 0.02f), text: new StringBuilder(text), toolTip: tip,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
            onButtonClick: _ => { try { click(); } catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); } RecreateControls(false); })
            { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(width - 0.006f, 0.036f) });
    }

    private static float ToSharePos(int pct) => (PanelScreen.ClampShare(pct) - 10) / 60f;
    private static int ShareAt(float pos) => (int)Math.Round(10 + Math.Max(0, Math.Min(1, pos)) * 60);

    private static string Short(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, Math.Max(1, n - 1)) + "\u2026";

    private static readonly MapColor Amber = MapColor.Rgb(0xFFB000), Blue = MapColor.Rgb(0x6EB4FF);

    /// <summary>The second screen in the preview, top right: the row of buttons, the windows as boxes (amber: these), their handles.</summary>
    private void DrawSecond()
    {
        var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(0.06f, secondTop));
        var br = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(W / 2 - 0.03f, secondTop + 0.31f));
        float bw = br.X - tl.X, bh = br.Y - tl.Y;
        if (bw < 100 || bh < 80) { layoutArea = default; return; }
        float u = Math.Max(0.6f, MyGuiManager.GetFullscreenRectangle().Height / 1080f);
        float lh = Math.Max(12, 16 * u);
        var c = previewCanvas;
        try
        {
            c.Text("THE SECOND SCREEN  -  drag a window to move it, an edge to size it; wheel: size; right-click: automatic", tl.X, tl.Y, lh * 0.8f, new MapColor(255, 190, 90, 255));
            float py = tl.Y + lh * 1.3f, ph = bh - lh * 1.3f;
            c.Rect(tl.X, py, bw, ph, new MapColor(0, 0, 0, 150));
            var hub = SecondScreen.Hub;
            if (hub == null || !hub.Preview(out float aspect, out var bar, out var area, out var boxes))
            {
                layoutArea = default;
                layoutEditor.Set(new List<SecondScreenHub.Editor.Item>());
                c.Text("No second screen is on (the windows open in a world).", tl.X + bw / 2, py + ph / 2 - 8 * u, 14 * u, new MapColor(200, 200, 200, 200), TextAnchor.Center);
                return;
            }
            float dw = Math.Min(bw - 8, (ph - 8) * aspect), dh = dw / aspect;
            float ox = (float)Math.Round(tl.X + (bw - dw) / 2), oy = (float)Math.Round(py + (ph - dh) / 2);
            c.Rect(ox, oy, dw, dh, new MapColor(10, 12, 16, 230));
            Outline(c, ox, oy, dw, dh, 1, new MapColor(255, 255, 255, 60));
            if (bar != null)
            {
                c.Rect(ox + bar.X * dw, oy + bar.Y * dh, bar.W * dw, bar.H * dh, new MapColor(30, 40, 50, 230));
                c.Text("plugin buttons  \u00b7  Edit layout", ox + bar.X * dw + 4 * u, oy + bar.Y * dh + 1 * u, Math.Max(8 * u, Math.Min(12 * u, bar.H * dh * 0.8f)), new MapColor(150, 180, 200, 200));
            }
            layoutArea = new RectangleF(ox + area.X * dw, oy + area.Y * dh, area.W * dw, area.H * dh);
            layoutEditor.Set(SecondScreenHub.EditorItems(area, boxes));
            var ar = layoutArea;
            foreach (var it in layoutEditor.Items)
            {
                float x = (float)Math.Round(ar.X + it.Box.X * ar.Width), yy = (float)Math.Round(ar.Y + it.Box.Y * ar.Height);
                float w = (float)Math.Round(it.Box.W * ar.Width), h = (float)Math.Round(it.Box.H * ar.Height);
                bool mine = Array.Exists(SecondScreen.All, p => p.HubName == it.Name), hot = it.Name == layoutHover || (layoutEditor.Busy && it.Name == layoutEditor.Picked);
                c.Rect(x, yy, w, h, mine ? new MapColor(40, 28, 8, 210) : new MapColor(30, 80, 140, 90));
                var oc = hot ? new MapColor(255, 210, 140, 255) : mine ? Amber.WithAlpha(0.86f) : Blue.WithAlpha(0.86f);
                Outline(c, x, yy, w, h, hot ? 2 : 1, oc);
                float px = Math.Max(9 * u, Math.Min(14 * u, h * 0.12f));
                int chars = Math.Max(4, (int)(w / (px * 0.5f)));
                c.Text(Short(it.Name, chars), x + w / 2, yy + h / 2 - px, px, mine ? new MapColor(255, 220, 170, 255) : new MapColor(190, 220, 255, 255), TextAnchor.Center);
                c.Text(it.Custom ? (int)Math.Round(it.Box.W * 100) + "% x " + (int)Math.Round(it.Box.H * 100) + "%" : "automatic", x + w / 2, yy + h / 2 + px * 0.2f, px * 0.75f,
                    new MapColor(170, 190, 210, 200), TextAnchor.Center);
                float hs = Math.Max(4, 6 * u);
                c.Rect(x + w - hs, yy + h - hs, hs, hs, oc);
            }
        }
        catch (Exception e) { layoutArea = default; Plugin.LogThrottled("second screen preview failed: " + e.Message); }
        finally { c.EndClips(); }
        // drawn over the controls: an open dropdown's list again on top
        foreach (var ctl in Controls)
            if (ctl is MyGuiControlCombobox combo && combo.IsOpen) combo.Draw(m_transitionAlpha, m_transitionAlpha);
    }

    private static void Outline(IMapCanvas c, float x, float y, float w, float h, float t, MapColor col)
    {
        c.Rect(x, y, w, t, col); c.Rect(x, y + h - t, w, t, col); c.Rect(x, y, t, h, col); c.Rect(x + w - t, y, t, h, col);
    }

    /// <summary>The mouse on the second screen's preview: move, size, scale or reset a window's box.</summary>
    private void SecondInput()
    {
        var input = MyInput.Static;
        if (input == null || layoutArea.Width <= 0 || layoutArea.Height <= 0) { layoutHover = null; return; }
        foreach (var ctl in Controls) if (ctl is MyGuiControlCombobox combo && combo.IsOpen) return;
        var m = Mouse();
        float fx = (m.X - layoutArea.X) / layoutArea.Width, fy = (m.Y - layoutArea.Y) / layoutArea.Height;
        float hx = 6f / layoutArea.Width, hy = 6f / layoutArea.Height;
        if (layoutEditor.Busy)
        {
            if (input.IsLeftMousePressed()) { layoutEditor.Move(fx, fy); return; }
            layoutEditor.Up();
            SecondScreen.Relayout();
            return;
        }
        layoutHover = layoutEditor.EdgesAt(fx, fy, hx, hy, out var item) != 0 ? item?.Name : null;
        if (layoutHover == null) return;
        if (input.IsNewLeftMousePressed()) { layoutEditor.Down(fx, fy, hx, hy); FocusedControl = null; return; }
        if (input.IsNewRightMousePressed())
        {
            SecondScreenHub.ClearPart(layoutHover);
            SecondScreen.Relayout();
            secondNote = layoutHover + " is back in its automatic place.";
            RecreateControls(false);
            return;
        }
        int wheel = input.DeltaMouseScrollWheelValue();
        if (wheel != 0)
        {
            layoutEditor.Picked = layoutHover;
            if (layoutEditor.Scale(wheel > 0 ? 1.1f : 1 / 1.1f)) SecondScreen.Relayout();
        }
    }
}
