// Windows only, like SecondScreen.cs: on Linux the settings have no 2nd Screen tab.
#if !LINUX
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
    /// <summary>Which monitor in use the preview shows, 0 = the leader's.</summary>
    private int layoutScreen;
    private const float SecondPreviewH = 0.31f, SecondRight = 0.06f;

    private void SecondPage(OverlaySettings s, float top)
    {
        secondTop = top;
        var hub = SecondScreen.Hub;

        // ---- left: the three windows, and what Target View's shows
        Column(-W / 2 + 0.03f, -0.2f, top);
        Section("MONITOR");
        var choices = SecondScreenHub.Choices();
        var names = choices.ConvertAll(k => k.Value);
        foreach (var p in SecondScreen.All)
        {
            var panel = p;
            Combo(p.HubName, "Which monitor " + p.HubName + " opens on. Auto: with the other plugins' windows. The monitor the game is on is never used, so it isn't listed.",
                names, Math.Max(0, choices.FindIndex(k => k.Key == s.Panel(panel.Kind).Monitor)), i => panel.SetMonitor(choices[i].Key));
        }
        Check("Fill their place", "Without a border, filling their place (off: normal windows you move; double-click a window to switch). On a shared screen every window fills its place.",
            s.SecondTarget.Fill, v => { foreach (var p in SecondScreen.All) p.SetFill(v); });
        Section("HIDE UNTIL NEEDED");
        Keys(3, Array.ConvertAll(SecondScreen.All, p => (p.HubName,
            p.Kind == PanelKind.Target ? "Hidden until Target View shows a target, then up by itself, and hidden again a few seconds after the lock is gone. Its button at the top of the second screen still shows it."
                : p.Kind == PanelKind.Weapons ? "Hidden until you control a ship with WeaponCore weapons." : "Hidden until you control a ship whose weapons load ammo.",
            s.Panel(p.Kind).Auto, (Action)(() => p.SetAuto(!s.Panel(p.Kind).Auto)))));
        Section("TARGET VIEW SHOWS");
        Keys(2, Array.ConvertAll(SecondPaint.PartNames, k => (k.Name, k.Tip, (s.SecondShows & k.Part) != 0, (Action)(() => s.SecondShows ^= k.Part))));
        Slider("Picture rate", s.SecondFps, 5, 30, v => s.SecondFps = (int)Math.Round(v), v => (int)Math.Round(v) + " / s", "How many times a second the target's picture is copied from the game. Lower is cheaper.");
        string said = !SecondScreen.HasMonitor ? "The second screen needs a second monitor: these windows never cover the game."
            : secondNote ?? (Links.TargetViewFound && !Links.PictureFound ? "This version of Target View doesn't hand out its picture." : null);
        if (said != null)
        {
            Controls.Add(new MyGuiControlLabel(new Vector2(labelX, y + 0.014f), text: said, textScale: 0.65f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER));
            y += 0.032f;
        }
        EndColumn();

        // ---- right: the preview of a second screen, then every plugin's window
        Column(SecondRight, 0.18f, top + SecondPreviewH + 0.01f);
        float w = W / 2 - 0.03f - labelX;
        var previews = hub?.Previews() ?? new List<SecondScreenHub.ScreenPreview>();
        layoutScreen = Math.Max(0, Math.Min(layoutScreen, previews.Count - 1));
        if (previews.Count > 1)
        {
            var pick = new (string, string, bool, Action)[Math.Min(4, previews.Count)];
            for (int i = 0; i < pick.Length; i++)
            {
                int k = i;
                pick[i] = (previews[k].Title, "Show " + previews[k].Title + "'s windows in the preview above.", k == layoutScreen, () => layoutScreen = k);
            }
            Keys(pick.Length, pick);
        }
        AddButton("Edit on 2nd screen", "Puts the layout editor over every monitor in use, never the game's: drag each window to move it, an edge or corner to size it. Done (top right) ends it.",
            labelX + w / 4, () =>
            {
                if (!SecondScreen.HasMonitor) secondNote = "The editor needs a second monitor: it would cover the game.";
                else if (hub == null || !hub.StartEdit()) secondNote = SecondScreenHub.EditingAny ? "The layout is already being edited on the second screen." : "No second screen is on to edit.";
                else secondNote = "Editing the layout on the second screen: Done (top right) ends it.";
            }, w / 2);
        AddButton("Reset layout", "Every window back to its automatic place, sized to fit the monitor and what it shows.", labelX + w * 0.75f, () =>
        {
            SecondScreenHub.ResetLayout();
            SecondScreen.Relayout();
            secondNote = "Every window is back in its automatic place.";
        }, w / 2);
        y += 0.045f;
        Section("WINDOWS");
        if (hub != null)
            y = SecondScreenKeys.Add(Controls, hub, labelX, y + 0.0175f, w, H / 2 - 0.125f, m => { secondNote = m; SecondScreen.Relayout(); RecreateControls(false); }) - 0.0175f;
        EndColumn();
        secondShown = SecondState();
    }

    private bool ListOpen()
    {
        foreach (var ctl in Controls) if (ctl is MyGuiControlCombobox combo && combo.IsOpen) return true;
        return false;
    }

    private string secondShown;
    private int secondLook;

    /// <summary>What the page's keys tell about the windows: when it changes the page is made again.</summary>
    private static string SecondState()
    {
        var hub = SecondScreen.Hub;
        if (hub == null) return "";
        var b = new StringBuilder().Append(SecondScreen.HasMonitor).Append(hub.Previews().Count);
        foreach (var m in hub.All()) b.Append('|').Append(m.Name).Append(SecondScreenHub.StateOf(m));
        return b.ToString();
    }

    /// <summary>Rows of keys as wide as the column, lit while on; the page is made again after a press.</summary>
    private void Keys(int columns, (string Text, string Tip, bool On, Action Press)[] keys)
    {
        const float row = 0.04f, gap = 0.005f;
        float w = (controlX + SliderW + 0.06f - labelX - gap * (columns - 1)) / columns;
        for (int i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            Controls.Add(new MyGuiControlButton(new Vector2(labelX + i % columns * (w + gap) + w / 2, y + i / columns * row + 0.0175f), text: new StringBuilder(k.Text), toolTip: k.Tip,
                textScale: 0.7f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
                onButtonClick: _ => { try { k.Press(); Plugin.SaveSettings(); } catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); } RecreateControls(false); })
                { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(w, 0.035f), Checked = k.On });
        }
        y += (keys.Length + columns - 1) / columns * row;
    }

    private void AddButton(string text, string tip, float x, Action click, float width)
    {
        Controls.Add(new MyGuiControlButton(new Vector2(x, y + 0.02f), text: new StringBuilder(text), toolTip: tip,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
            onButtonClick: _ => { try { click(); } catch (Exception e) { Plugin.LogThrottled("setting failed: " + e.Message); } RecreateControls(false); })
            { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(width - 0.006f, 0.036f) });
    }

    private static string Short(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, Math.Max(1, n - 1)) + "\u2026";

    private static readonly MapColor Amber = MapColor.Rgb(0xFFB000), Blue = MapColor.Rgb(0x6EB4FF);

    /// <summary>The second screen in the preview, top right: the row of buttons, the windows as boxes (amber: these), their handles.</summary>
    private void DrawSecond()
    {
        var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(SecondRight, secondTop));
        var br = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(W / 2 - 0.03f, secondTop + SecondPreviewH));
        float bw = br.X - tl.X, bh = br.Y - tl.Y;
        if (bw < 100 || bh < 80) { layoutArea = default; return; }
        float u = Math.Max(0.6f, MyGuiManager.GetFullscreenRectangle().Height / 1080f);
        float lh = Math.Max(12, 16 * u);
        var c = previewCanvas;
        try
        {
            c.Text("Drag: move or size  \u00b7  wheel: scale  \u00b7  right-click: automatic", tl.X, tl.Y, lh * 0.8f, new MapColor(255, 190, 90, 255));
            float py = tl.Y + lh * 1.3f, ph = bh - lh * 1.3f;
            c.Rect(tl.X, py, bw, ph, new MapColor(0, 0, 0, 150));
            var hub = SecondScreen.Hub;
            var previews = hub?.Previews();
            if (previews == null || previews.Count == 0)
            {
                layoutArea = default;
                layoutEditor.Set(new List<SecondScreenHub.Editor.Item>());
                c.Text(SecondScreen.HasMonitor ? "No second screen is on (the windows open in a world)." : "Needs a second monitor.", tl.X + bw / 2, py + ph / 2 - 8 * u, 14 * u, new MapColor(200, 200, 200, 200), TextAnchor.Center);
                return;
            }
            var screen = previews[Math.Max(0, Math.Min(layoutScreen, previews.Count - 1))];
            float aspect = screen.Aspect;
            var bar = screen.Bar; var area = screen.Area; var boxes = screen.Boxes;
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
        // a window opens or closes a moment after its key is pressed, and a monitor comes into use: the keys follow
        if (++secondLook % 30 == 0 && input != null && !input.IsLeftMousePressed() && !layoutEditor.Busy && !ListOpen() && SecondState() != secondShown)
        {
            RecreateControls(false);
            return;
        }
        if (input == null || layoutArea.Width <= 0 || layoutArea.Height <= 0) { layoutHover = null; return; }
        if (ListOpen()) return;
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
#endif
