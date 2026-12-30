// Windows only: the windows are WinForms. Pulsar defines LINUX there; see LinuxStubs.cs.
#if !LINUX
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using VRageMath;
using Rectangle = System.Drawing.Rectangle;

namespace ProtogenCameraOverlays;

/// <summary>
/// Camera Overlays on the shared Protogen second screen (<see cref="SecondScreenHub"/>, with the 3D Star Map, Damage
/// Control, Docking Solutions and Virtual Displays): three windows, each on or off on its own (the 2nd Screen tab):
///   Target View    Target View's picture of the locked target, copied from the game (<see cref="TargetGrab"/>), with the
///                  overlay's parts over it, each shown or hidden (<see cref="TargetParts"/>);
///   Weapons        the weapon icons, as large as the window;
///   Ammo on board  the ammo the weapons load and how much of it is on board.
/// Each joins the hub as a window of its own, so the second screen's row of buttons shows or hides it and its layout
/// editor moves it. Hiding one there (or with its close button) isn't saved: the setting stays on, the bar brings it back,
/// and the next world opens it again. With "Hide until needed" a window is up only while it has something to show.
/// </summary>
internal static class SecondScreen
{
    public static readonly SecondPanel Target = new SecondPanel(PanelKind.Target, "Target View", 50);
    public static readonly SecondPanel Weapons = new SecondPanel(PanelKind.Weapons, "Weapon Status", 51);
    public static readonly SecondPanel Ammo = new SecondPanel(PanelKind.Ammo, "Ammo on Board", 52);
    public static readonly SecondPanel[] All = { Target, Weapons, Ammo };

    /// <summary>The hub of the first window, for the settings tab's preview of the whole screen (null before Load).</summary>
    public static SecondScreenHub Hub => Target.Hub;

    public static void Load()
    {
        foreach (var p in All)
        {
            try { p.Load(); } catch (Exception e) { Plugin.Log("second screen hub failed: " + e.Message); }
        }
    }

    public static void Unload()
    {
        foreach (var p in All) { try { p.Unload(); } catch { } }
        TargetGrab.Wanted = false;
        TargetGrab.Free();
    }

    /// <summary>There is a monitor for them: any but the one the game is on (looked up twice a second).</summary>
    public static bool HasMonitor { get; private set; }
    private static double nextMonitors;

    /// <summary>Every frame, from Plugin.Update (in a world or not).</summary>
    public static void Update()
    {
        if (Plugin.Now >= nextMonitors || Plugin.Now < nextMonitors - 1)
        {
            nextMonitors = Plugin.Now + 0.5;
            try { HasMonitor = SecondScreenHub.Available; } catch { HasMonitor = false; }
        }
        foreach (var p in All) p.Update();
        var s = Plugin.Settings;
        TargetGrab.Fps = s.SecondFps;
        TargetGrab.Wanted = Target.IsOpen && (s.SecondShows & TargetParts.Picture) != 0 && s.Enabled;
    }

    /// <summary>Lay the shared screen out again now (a box was moved or sized in the settings).</summary>
    public static void Relayout() { foreach (var p in All) p.Replace(); }

    /// <summary>A copy of the weapons' arrays: the window paints on its own thread while the game thread refills them.</summary>
    public static TargetInfo Detach(TargetInfo v)
    {
        static T[] C<T>(T[] a) => a == null ? null : (T[])a.Clone();
        v.IconStates = C(v.IconStates); v.IconKinds = C(v.IconKinds); v.IconHeat = C(v.IconHeat); v.IconMark = C(v.IconMark);
        v.IconHot = C(v.IconHot); v.IconTextures = C(v.IconTextures); v.IconLabels = C(v.IconLabels); v.IconAmmo = C(v.IconAmmo); v.IconLoading = C(v.IconLoading);
        return v;
    }
}

/// <summary>One of Camera Overlays' second-screen windows and its place in the hub.</summary>
internal sealed class SecondPanel
{
    public readonly PanelKind Kind;
    public readonly string HubName;
    private readonly int order;
    private SecondScreenHub hub;
    private bool hidden, sharedNow;
    private double upUntil, nextLook, nextPlace, nextLead, lastFrame;
    private bool needed;
    private PanelWindow win;
    private volatile PanelWindow opened;
    private volatile bool opening, openFailed, unloaded;
    /// <summary>The place the hub gave it last (its monitor's name null: none yet).</summary>
    private string placeDevice;
    private Rectangle place;

    public SecondPanel(PanelKind kind, string name, int order) { Kind = kind; HubName = name; this.order = order; }

    public SecondScreenHub Hub => hub;
    private PanelScreen Cfg => Plugin.Settings.Panel(Kind);
    public bool Wanted => Cfg.On && Plugin.Settings.Enabled && SecondScreen.HasMonitor;
    public bool IsOpen => win != null && !win.Gone;
    private bool Full => IsOpen && win.Full;

    public void Load()
    {
        hub = new SecondScreenHub(HubName, order, () => Wanted && MySession.Static != null, () => IsOpen, SetShown,
            () => PanelScreen.ClampShare(Cfg.Share), PlaceFromHub, () => IsOpen && (sharedNow || Full), Get, SetKey);
        hub.Load();
    }

    public void Unload()
    {
        unloaded = true;
        try { opened?.Shut(); } catch { }
        hub?.Unload();
        Close();
    }

    // ---- settings (also from another plugin's 2nd Screen tab through the hub)

    private object Get(string key)
    {
        var c = Cfg;
        switch (key)
        {
            case "On": return c.On;
            case "Share": return PanelScreen.ClampShare(c.Share);
            case "Fill": return c.Fill;
            case "Auto": return c.Auto;
            case "Monitor": return c.Monitor ?? "";
            case "Device": return CurrentDevice();
            // its shape (width over height) and how much room it wants beside the others, where it is placed automatically
            case "Aspect": return Kind == PanelKind.Target ? 1.4f : Kind == PanelKind.Weapons ? 2.6f : 1.4f;
            case "Weight": return Kind == PanelKind.Target ? 2.5f : Kind == PanelKind.Weapons ? 1.2f : 1.3f;
            default: return null;
        }
    }

    private void SetKey(string key, object value)
    {
        switch (key)
        {
            case "On": if (value is bool on) SetOn(on); break;
            case "Share": if (value is int pct) SetShare(pct); break;
            case "Fill": if (value is bool fill) SetFill(fill); break;
            case "Auto": if (value is bool auto) SetAuto(auto); break;
            case "Monitor": if (value is string dev) SetMonitor(dev); break;
        }
    }

    public void SetOn(bool on) { hidden = false; upUntil = 0; Cfg.On = on; Plugin.SaveSettings(); if (!on) Close(); }
    public void SetShare(int pct) { Cfg.Share = PanelScreen.ClampShare(pct); Plugin.SaveSettings(); Replace(); }
    public void SetFill(bool fill) { Cfg.Fill = fill; Plugin.SaveSettings(); if (IsOpen && win.Full != fill && !sharedNow) win.SetFull(fill); Replace(); }
    public void SetAuto(bool auto) { hidden = false; upUntil = 0; Cfg.Auto = auto; Plugin.SaveSettings(); }

    public void SetMonitor(string device)
    {
        Cfg.Monitor = (device ?? "").Trim();
        Plugin.SaveSettings();
        placeDevice = null;
        if (IsOpen && !win.Full && Monitor() is SecondScreenHub.Mon m && m.Device != Screen.FromRectangle(win.Area).DeviceName) win.SendTo(Bounds(m));
        Replace();
    }

    /// <summary>The hub's button: show or hide the window (not saved).</summary>
    public void SetShown(bool on)
    {
        hidden = !on;
        if (on) upUntil = Plugin.Now + 8;   // shown by hand while it hides by itself: up for a while
        if (!on) Close();
    }

    /// <summary>Place it again at once (its monitor or the layout changed).</summary>
    public void Replace() { hub?.Replaced(); nextPlace = 0; nextLead = 0; }

    private string CurrentDevice()
    {
        try
        {
            if (IsOpen) { var d = Screen.FromRectangle(win.Area).DeviceName; if (!string.IsNullOrEmpty(d) && d != SecondScreenHub.GameDevice) return d; }
            return Monitor()?.Device ?? "";
        }
        catch { return ""; }
    }

    /// <summary>The monitor it goes on: the setting's, else the first there is; never the game's. Null: none.</summary>
    private SecondScreenHub.Mon Monitor() => SecondScreenHub.Pick(Cfg.Monitor);
    private static Rectangle Bounds(SecondScreenHub.Mon m) => new Rectangle(m.Bounds.X, m.Bounds.Y, m.Bounds.W, m.Bounds.H);

    // ---- the window

    private void Open()
    {
        if (opening || openFailed || unloaded) return;
        var mon = Monitor();
        if (mon == null) return;
        opening = true;
        try
        {
            bool fill = sharedNow || Cfg.Fill;
            var at = fill && hub.Placed && placeDevice != null ? place : Bounds(mon);   // in its place from the start when it has one
            string title = "Camera Overlays - " + HubName;
            var kind = Kind;
            var t = new Thread(() =>
            {
                try
                {
                    var made = new PanelWindow(kind, title, fill, at);
                    made.Shown += (s, e) => { if (unloaded) made.Close(); else opened = made; };
                    Application.Run(made);
                }
                catch (Exception e) { openFailed = true; opening = false; Plugin.LogThrottled("second screen window failed: " + e.Message); }
            }) { IsBackground = true, Name = "Camera Overlays second screen: " + HubName };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
        catch (Exception e) { openFailed = true; opening = false; Plugin.LogThrottled("second screen opening failed: " + e.Message); }
    }

    private void Close()
    {
        var w = win;
        win = null;
        try { w?.Shut(); } catch { }
    }

    private void PlaceFromHub(string device, int x, int y, int w, int h)
    {
        placeDevice = device;
        place = new Rectangle(x, y, w, h);
        if (IsOpen && (win.Full || sharedNow)) win.Place(place);
    }

    /// <summary>Whether it has something to show now: a target in Target View, or a ship with weapons under you.</summary>
    private bool Needed(double now)
    {
        if (now < nextLook) return needed;
        nextLook = now + 0.25;
        if (Kind == PanelKind.Target)
        {
            var shot = Links.Shot;
            needed = shot != null && Stopwatch.GetTimestamp() - shot.Tick < Stopwatch.Frequency / 2;
        }
        else
        {
            var grid = (MySession.Static?.ControlledEntity?.Entity as MyCubeBlock)?.CubeGrid;
            needed = grid != null && (Kind == PanelKind.Weapons ? Targeting.Strip(grid, now, out _) : Targeting.Stock(grid, now, out _, out _));
        }
        if (needed) upUntil = Math.Max(upUntil, now + 4);   // stays up a few seconds after
        return needed;
    }

    private bool ShouldShow(double now)
    {
        if (hidden) return false;
        if (!Cfg.Auto) return true;
        Needed(now);
        return now < upUntil || SecondScreenHub.EditingAny;
    }

    /// <summary>Every frame (also outside a world: the window closes there).</summary>
    public void Update()
    {
        if (hub == null) return;
        try
        {
            hub.Tick();
            bool inWorld = MySession.Static != null;
            if (opened != null) { win = opened; opened = null; opening = false; hub.Replaced(); nextPlace = 0; }
            if (!Wanted || !inWorld)
            {
                openFailed = false;
                if (!inWorld) { hidden = false; upUntil = 0; placeDevice = null; }
                if (win != null) Close();
                Lead();
                return;
            }
            if (win != null && win.Gone) { win = null; SetShown(false); }   // its close button: hidden, the bar brings it back
            double now = Plugin.Now;
            bool show = ShouldShow(now);
            if (!show && win != null) Close();
            if (win == null)
            {
                if (show) Open();
                Lead();
                return;
            }
            // a double-click is kept as the Fill setting, except on a shared screen, where every window fills its place
            if (win.TakeToggled() && !sharedNow && Cfg.Fill != win.Full) { Cfg.Fill = win.Full; Plugin.SaveSettings(); Replace(); }
            Lead();
            if (now >= nextPlace) { nextPlace = now + 0.5; KeepPlace(); }
            double every = Kind == PanelKind.Target ? 1.0 / Math.Max(5, Math.Min(30, Plugin.Settings.SecondFps)) : 0.25;
            if (now - lastFrame < every) return;
            lastFrame = now;
            win.Show(Plan(now));
        }
        catch (Exception e) { Plugin.LogThrottled("second screen failed: " + e.Message); }
    }

    /// <summary>
    /// Twice a second: the window where it belongs. The hub passes an unchanged place on only once, and it can come before
    /// the window is ready, so it is given again. A normal window dragged onto the game's monitor goes back once let go.
    /// </summary>
    private void KeepPlace()
    {
        if (win.Full)
        {
            if (hub.Placed) { if (placeDevice != null) win.Place(place); }
            else if (Monitor() is SecondScreenHub.Mon m) win.Place(Bounds(m));
        }
        else if (Control.MouseButtons == MouseButtons.None && Screen.FromRectangle(win.Area).DeviceName == SecondScreenHub.GameDevice && Monitor() is SecondScreenHub.Mon back)
            win.SendTo(Bounds(back));
    }

    /// <summary>When one of these windows leads the second screen (no other plugin's there): lay it out twice a second.</summary>
    private void Lead()
    {
        double now = Plugin.Now;
        if (now < nextLead) return;
        nextLead = now + 0.5;
        sharedNow = Wanted && hub.Shared;
        if (IsOpen)
        {
            bool fill = sharedNow || Cfg.Fill;
            if (win.Full != fill) win.SetFull(fill);
        }
        var mon = Wanted && hub.Leads() ? Monitor() : null;
        if (mon == null) { hub.EndLead(); return; }
        hub.Lead(mon.Device, mon.Bounds.X, mon.Bounds.Y, mon.Bounds.W, mon.Bounds.H, "right", false);
    }

    private static readonly Links.TargetShot unitShot = new Links.TargetShot { X = 0, Y = 0, W = 1, H = 1 };

    /// <summary>What to paint next (game thread): everything copied, so the window's thread reads it alone.</summary>
    private PanelFrame Plan(double now)
    {
        var s = Plugin.Settings;
        var look = s.Resolve(Feed.Target, Plugin.Map);
        var f = new PanelFrame { Kind = Kind, Theme = look.Theme, Style = look.Style, Noise = look.Noise, Time = now, Parts = s.SecondShows, Labels = s.IconText, IconStyle = s.IconStyle };
        var grid = (MySession.Static?.ControlledEntity?.Entity as MyCubeBlock)?.CubeGrid;
        switch (Kind)
        {
            case PanelKind.Target:
            {
                var shot = Links.Shot;
                f.Locked = shot != null && Stopwatch.GetTimestamp() - shot.Tick < Stopwatch.Frequency / 2;
                var pic = TargetGrab.Latest;
                f.Aspect = pic != null ? (float)pic.W / pic.H : shot != null && shot.H > 0 ? shot.W / shot.H : 4f / 3f;
                var target = Links.LockedTarget();
                var own = MySession.Static?.ControlledEntity?.Entity;
                if ((f.Parts & TargetParts.Range) != 0 && target?.PositionComp != null && own?.PositionComp != null)
                    f.Dist = Vector3D.Distance(own.PositionComp.WorldVolume.Center, target.PositionComp.WorldVolume.Center);
                f.Held = !f.Locked && target != null;
                if (!f.Locked)
                    f.Note = !Links.TargetViewFound ? "TARGET VIEW NOT FOUND" : target == null ? "NO TARGET"
                        : Links.TooCloseForPicture(grid, target) ? "TOO CLOSE\nFOR A PICTURE" : "TARGET LOCKED\nNO PICTURE";
                if ((f.Parts & (TargetParts.Readout | TargetParts.Paint | TargetParts.Icons | TargetParts.Gauge)) != 0)
                {
                    // the painted point comes back in fractions of the picture
                    var info = Targeting.Read(now, unitShot, 1, 1, new Box(0, 0, 1, 1));
                    info.PaintMark = s.PaintMark;
                    if (!s.AmmoBars) info.IconAmmo = null;
                    if ((f.Parts & TargetParts.Gauge) != 0 && f.Locked) info.Aim = Guns.Aim(grid, now);
                    f.Info = SecondScreen.Detach(info);
                }
                if ((f.Parts & TargetParts.Popup) != 0) f.Popup = Targeting.Popup(grid, now);
                break;
            }
            case PanelKind.Weapons:
                if (grid != null && Targeting.Strip(grid, now, out var strip))
                {
                    if (!s.AmmoBars) strip.IconAmmo = null;
                    f.Info = SecondScreen.Detach(strip);
                }
                else f.Note = grid == null ? "NOT IN A SHIP" : "NO WEAPONS";
                break;
            case PanelKind.Ammo:
                if (grid != null && Targeting.Stock(grid, now, out var lines, out int count))
                {
                    f.Ammo = (AmmoLine[])lines.Clone(); f.AmmoCount = count;
                }
                else f.Note = grid == null ? "NOT IN A SHIP" : "NO AMMO TO COUNT";
                break;
        }
        return f;
    }
}

/// <summary>The window, on its own thread: paints the last frame it was given (and the newest picture).</summary>
internal sealed class PanelWindow : Form
{
    private readonly PanelKind kind;
    private volatile PanelFrame shown;
    private volatile bool gone, full, toggled;
    private Rectangle place, area;
    private bool placing;
    private Rectangle wantedPlace;
    private readonly object placeLock = new object();
    private readonly GdiCanvas canvas = new GdiCanvas();
    private Bitmap picture;
    private long pictureTick;

    public bool Gone => gone;
    public bool Full => full;
    public Rectangle Area => area;
    public bool TakeToggled() { if (!toggled) return false; toggled = false; return true; }

    public PanelWindow(PanelKind kind, string title, bool fill, Rectangle monitor)
    {
        this.kind = kind;
        Text = title;
        BackColor = System.Drawing.Color.Black;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        full = fill;
        HandleCreated += (s, e) => SecondScreenHub.TouchReady(this);
        MinimumSize = new Size(200, 120);
        if (fill) { FormBorderStyle = FormBorderStyle.None; Bounds = monitor; }
        else { FormBorderStyle = FormBorderStyle.Sizable; Bounds = new Rectangle(monitor.X + 60, monitor.Y + 60, Math.Min(800, monitor.Width - 120), Math.Min(560, monitor.Height - 120)); }
        FormClosed += (s, e) => { gone = true; picture?.Dispose(); picture = null; canvas.Dispose(); };
        Resize += (s, e) => { area = Bounds; Invalidate(); };
        Move += (s, e) => area = Bounds;
        area = Bounds;
        DoubleClick += (s, e) => { Toggle(); toggled = true; };
    }

    protected override bool ShowWithoutActivation => true;

    /// <summary>A click here never takes the focus from the game (only a normal window has its own taskbar button).</summary>
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle = SecondScreenHub.Listed(cp.ExStyle, full); return cp; }
    }

    /// <summary>Touches stay here: made into mouse input by Windows, they would steer the ship.</summary>
    protected override void WndProc(ref Message m)
    {
        if (SecondScreenHub.PointerMessage(this, ref m, null)) return;
        base.WndProc(ref m);
    }

    /// <summary>A normal window onto this monitor, at its size.</summary>
    public void SendTo(Rectangle monitor)
    {
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (full) return;
                int w = Math.Min(Width, monitor.Width - 40), h = Math.Min(Height, monitor.Height - 40);
                Bounds = new Rectangle(monitor.X + (monitor.Width - w) / 2, monitor.Y + (monitor.Height - h) / 2, w, h);
            }));
        }
        catch { }
    }

    public void SetFull(bool on)
    {
        try { BeginInvoke(new Action(() => { if (full != on) Toggle(); })); } catch { }
    }

    private void Toggle()
    {
        full = !full;
        if (full) { FormBorderStyle = FormBorderStyle.None; if (place.Width > 0) Bounds = place; }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            var b = Bounds;
            Bounds = new Rectangle(b.X + b.Width / 8, b.Y + b.Height / 8, b.Width * 3 / 4, b.Height * 3 / 4);
        }
        SecondScreenHub.Relist(this);
    }

    public void Place(Rectangle r)
    {
        // Keep the newest rectangle even while an earlier move is queued: the hub sends an unchanged
        // place only once, so dropping it would leave the window on the wrong monitor.
        lock (placeLock)
        {
            wantedPlace = r;
            if (placing) return;
            placing = true;
        }
        try
        {
            BeginInvoke(new Action(() =>
            {
                Rectangle latest;
                lock (placeLock) { placing = false; latest = wantedPlace; }
                place = latest;
                if (full && Bounds != latest) Bounds = latest;
            }));
        }
        catch { lock (placeLock) placing = false; }
    }

    public void Show(PanelFrame f)
    {
        shown = f;
        try { BeginInvoke(new Action(Invalidate)); } catch { }
    }

    public void Shut()
    {
        gone = true;
        try { BeginInvoke(new Action(Close)); } catch { }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int w = ClientSize.Width, h = ClientSize.Height;
        g.Clear(System.Drawing.Color.Black);
        var f = shown;
        if (f != null && w > 40 && h > 40)
        {
            try
            {
                canvas.Bind(g, w, h);
                switch (kind)
                {
                    case PanelKind.Target:
                        bool drawn = (f.Parts & TargetParts.Picture) != 0 && f.Locked && DrawPicture(g, SecondPaint.PictureBox(w, h, f.Aspect));
                        SecondPaint.Target(canvas, w, h, f, drawn);
                        break;
                    case PanelKind.Weapons: SecondPaint.Weapons(canvas, w, h, f); break;
                    default: SecondPaint.Ammo(canvas, w, h, f); break;
                }
            }
            catch { }
        }
        g.ResetTransform();
        g.ResetClip();
        SecondScreenHub.DrawFrame(g, new Rectangle(0, 0, w, h));
    }

    /// <summary>The newest picture of the target, fitted into its box. False when there is none recent enough.</summary>
    private bool DrawPicture(Graphics g, Box box)
    {
        var p = TargetGrab.Latest;
        if (p == null || box.W < 8 || box.H < 8 || Stopwatch.GetTimestamp() - p.Tick > Stopwatch.Frequency) return false;
        if (picture == null || picture.Width != p.W || picture.Height != p.H)
        {
            picture?.Dispose();
            picture = new Bitmap(p.W, p.H, PixelFormat.Format32bppRgb);
            pictureTick = 0;
        }
        if (pictureTick != p.Tick)
        {
            pictureTick = p.Tick;
            var bits = picture.LockBits(new Rectangle(0, 0, p.W, p.H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                int n = p.W * 4;
                for (int y = 0; y < p.H; y++) System.Runtime.InteropServices.Marshal.Copy(p.Bgra, y * n, bits.Scan0 + y * bits.Stride, n);
            }
            finally { picture.UnlockBits(bits); }
        }
        var old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.DrawImage(picture, new System.Drawing.RectangleF(box.X, box.Y, box.W, box.H));
        g.InterpolationMode = old;
        return true;
    }
}
#endif
