// Windows only: the LCD overlay is painted with GDI+, which isn't there on Linux. Pulsar defines LINUX there; see LinuxStubs.cs.
#if !LINUX
using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.Entities.Cube;
using VRage.Render11.Common;
using VRage.Render11.Resources;
using VRageMath;
using VRageRender;
using VRageRender.Messages;

namespace ProtogenCameraOverlays;

/// <summary>
/// The overlay on LCDs that show a camera through the Camera LCD plugin. Three threads share the work:
///   main thread    decides what each LCD's overlay says (theme, style, camera name, range) a few times a second and
///                  hands the painted picture to the renderer as a generated texture;
///   a pool thread  paints that picture with GDI+ (transparent, the size of the LCD's texture);
///   render thread  right after Camera LCD has drawn the camera into the LCD's texture, blends the overlay texture over
///                  it (the alpha channel of the LCD's texture is left as Camera LCD set it).
/// </summary>
internal static class LcdFeeds
{
    private sealed class Painted { public byte[] Data; public int W, H; }

    private sealed class State
    {
        public object Tss;
        public MyTerminalBlock Lcd;
        public MyTextPanelComponent Component;
        public string Texture;          // the overlay's generated texture
        public volatile int Drawn;      // Environment.TickCount of Camera LCD's last draw of this LCD
        public volatile bool Show;      // render thread: blend the overlay
        // main thread
        public bool Made; public int MadeW, MadeH;
        public double NextPaint;
        public string CustomData; public LcdOptions Options = LcdOptions.None;
        // painting
        public int Busy;
        public Painted Ready;
        public Bitmap Bitmap;
        public readonly byte[][] Buffers = new byte[3][];
        public int Buffer;
    }

    /// <summary>What an overlay says, decided on the main thread and painted on another (LCDs).</summary>
    internal sealed class Job
    {
        internal object Owner; public int W, H; public Box Box; public float Unit;
        public OverlayLook Look; public string Name; public double Dist, Time; public bool Contact;
        public bool Cross; public CrosshairView View; public ThemeStyle CrossStyle;
        public CameraInfo Info;
        public ReadyPopup Popup;
    }

    private static readonly ConditionalWeakTable<object, State> byTss = new ConditionalWeakTable<object, State>();
    private static readonly ConcurrentDictionary<State, byte> live = new ConcurrentDictionary<State, byte>();
    private static readonly object paintLock = new object();
    private static GdiCanvas painter;

    // ---- render thread

    /// <summary>Camera LCD has just drawn this LCD's camera picture.</summary>
    public static void Drawn(object tss)
    {
        if (!byTss.TryGetValue(tss, out var st))
        {
            st = byTss.GetValue(tss, Create);
            if (st.Lcd != null) live[st] = 0;
        }
        if (st.Lcd == null) return;
        st.Drawn = Environment.TickCount;
        if (st.Show) Blend(st);
    }

    private static State Create(object tss)
    {
        var st = new State { Tss = tss };
        try
        {
            st.Lcd = Links.LcdOf(tss) as MyTerminalBlock;
            st.Component = Links.ComponentOf(tss) as MyTextPanelComponent;
            if (st.Component == null) st.Lcd = null;
            else if (st.Lcd != null) st.Texture = "PGCO_" + st.Lcd.EntityId + "_" + st.Component.Area;
        }
        catch { st.Lcd = null; }
        return st;
    }

    private static void Blend(State st)
    {
        if (!MyManagers.FileTextures.TryGetTexture(st.Texture, out IUserGeneratedTexture overlay) || overlay == null) return;
        string name;
        try { name = st.Component.GetRenderTextureName(); } catch { return; }
        if (!MyManagers.FileTextures.TryGetTexture(name, out IUserGeneratedTexture screen) || screen == null) return;

        var rc = MyRender11.RC;
        rc.SetBlendState(MyBlendStateManager.BlendAlphaPremultNoAlphaChannel);
        rc.SetInputLayout(null);
        rc.PixelShader.Set(MyCopyToRT.CopyPs);
        rc.SetRtv(screen);
        rc.SetDepthStencilState(MyDepthStencilStateManager.IgnoreDepthStencil);
        rc.PixelShader.SetSrv(0, overlay);
        MyScreenPass.DrawFullscreenQuad(rc, new MyViewport(screen.Size));
        rc.PixelShader.SetSrv(0, null);
        rc.SetBlendState(null);
        rc.GenerateMips(screen);
    }

    // ---- main thread

    public static void Update(double now)
    {
        if (live.IsEmpty) return;
        var s = Plugin.Settings;
        bool on = s.On(Feed.Lcd);
        int tick = Environment.TickCount;
        foreach (var kv in live)
        {
            var st = kv.Key;
            int age = tick - st.Drawn;
            if (age > 5000 || st.Lcd.MarkedForClose || st.Lcd.Closed) { Drop(st); continue; }

            string data = st.Lcd.CustomData;
            if (!string.Equals(data, st.CustomData, StringComparison.Ordinal)) { st.CustomData = data; st.Options = LcdOptions.Parse(data); }
            var look = s.Resolve(Feed.Lcd, Plugin.Map, ReferenceEquals(st.Options, LcdOptions.None) ? null : st.Options);
            // nothing to draw: switched off, off on this LCD ("overlay = off"), or no marks and no crosshair
            if (!on || st.Options.Style == FeedOverlay.None || (look.Style == FeedOverlay.None && !s.Crosshair)) { Hide(st); continue; }
            if (age > 500) continue; // out of sight or range: Camera LCD isn't drawing it, nothing to keep fresh

            var ready = Interlocked.Exchange(ref st.Ready, null);
            if (ready != null) Send(st, ready);

            if (now < st.NextPaint || Interlocked.CompareExchange(ref st.Busy, 1, 0) != 0) continue;
            st.NextPaint = now + 1.0 / Math.Max(2, Math.Min(20, s.LcdFps));
            Job job = null;
            try { job = Plan(st, s, look, now); } catch (Exception e) { Plugin.LogThrottled("LCD overlay failed: " + e.Message); }
            if (job == null) { Interlocked.Exchange(ref st.Busy, 0); continue; }
            ThreadPool.QueueUserWorkItem(Paint, job);
        }
    }

    private static Job Plan(State st, OverlaySettings s, OverlayLook look, double now)
    {
        Vector2 tex = st.Component.TextureSize, surf = st.Component.SurfaceSize;
        int w = (int)tex.X, h = (int)tex.Y;
        if (w < 32 || h < 32 || w > 4096 || h > 4096) return null;
        // the part of the texture the screen shows: its middle
        float sw = Math.Max(32, Math.Min(w, surf.X)), sh = Math.Max(32, Math.Min(h, surf.Y));
        var box = new Box((w - sw) / 2, (h - sh) / 2, sw, sh);
        var job = PlanFor(Links.CameraOf(st.Tss), s, look, w, h, box, now);
        if (job == null) { Hide(st); return null; }
        job.Owner = st;
        return job;
    }

    /// <summary>
    /// Main thread: the overlay for a camera's picture of w x h pixels (the camera spread over the whole of it), drawn in
    /// box. Null when there is nothing to draw.
    /// </summary>
    internal static Job PlanFor(MyCameraBlock cam, OverlaySettings s, OverlayLook look, int w, int h, Box box, double now)
    {
        double dist = double.NaN;
        bool contact = false, cross = false;
        var view = default(CrosshairView);
        var details = default(CameraInfo);
        var popup = default(ReadyPopup);
        if (cam != null)
        {
            if (s.ReadyPopup) popup = Targeting.Popup(cam.CubeGrid, now);
            var world = cam.WorldMatrix;
            float fov = Links.FovOf(cam);
            contact = Links.LooksAtTarget(world.Translation, world.Forward, fov, out dist);
            if (!s.ShowRange) dist = double.NaN;
            cross = s.Crosshair && Guns.Crosshair(cam, now, s.Railguns, s.LiveGuns, fov, w / 2f, h / 2f, h, out view);
            if (s.CameraDetails)
            {
                details = Guns.Details(cam, now, fov, s.Railguns, s.LiveGuns);
                // the painter works on another thread: give it its own copy of the lines
                if (details.GunCount > 0) { var copy = new string[details.GunCount]; Array.Copy(details.Guns, copy, copy.Length); details.Guns = copy; }
                else details.Guns = null;
            }
        }
        if (look.Style == FeedOverlay.None && !cross) return null;
        return new Job
        {
            Cross = cross, View = view, CrossStyle = s.CrosshairStyleFor(look.Theme), Info = details, Popup = popup,
            W = w, H = h, Box = box, Unit = Math.Max(1f, box.H / 220f), Look = look,
            Name = ScreenFeeds.Name(cam), Dist = dist, Contact = contact, Time = now,
        };
    }

    /// <summary>Paints a planned overlay with a painter already bound to a picture of the job's size.</summary>
    internal static void PaintOver(GdiCanvas painter, Job job)
    {
        painter.PushClip(job.Box.X, job.Box.Y, job.Box.W, job.Box.H);
        if (job.Look.Style != FeedOverlay.None)
            DestOverlay.Draw(painter, job.Box, job.Look.Style, job.Look.Theme, job.Unit, job.Name, job.Dist, job.Contact, job.Look.Noise, job.Time, "CAM");
        if (job.Cross)
        {
            var view = job.View;
            view.LabelFloor = CameraInfo.Top(job.Box, job.Unit, job.Info);   // the window's label stays clear of the details
            Crosshair.Draw(painter, job.Look.Theme, job.CrossStyle, job.Unit, view, job.Box);
        }
        CameraInfo.Draw(painter, job.Box, job.Look.Theme, job.Unit, job.Info);
        ReadyPopup.Draw(painter, job.Box, job.Look.Theme, job.Unit, job.Popup, job.Cross ? job.View.X : float.NaN, job.Cross ? job.View.Y : float.NaN);
        painter.PopClip();
    }

    private static void Send(State st, Painted p)
    {
        if (st.Made && (st.MadeW != p.W || st.MadeH != p.H)) { MyRenderProxy.DestroyGeneratedTexture(st.Texture); st.Made = false; }
        if (!st.Made)
        {
            MyRenderProxy.CreateGeneratedTexture(st.Texture, p.W, p.H, MyGeneratedTextureType.RGBA, 1, p.Data, false, true);
            st.Made = true; st.MadeW = p.W; st.MadeH = p.H;
        }
        else MyRenderProxy.ResetGeneratedTexture(st.Texture, p.Data);
        st.Show = true;
    }

    private static void Hide(State st)
    {
        st.Show = false;
        Interlocked.Exchange(ref st.Ready, null);
        if (!st.Made) return;
        st.Made = false;
        try { MyRenderProxy.DestroyGeneratedTexture(st.Texture); } catch { }
    }

    private static void Drop(State st)
    {
        Hide(st);
        live.TryRemove(st, out _);
        try { byTss.Remove(st.Tss); } catch { }
        lock (paintLock) { st.Bitmap?.Dispose(); st.Bitmap = null; }
    }

    /// <summary>The world closed (or the plugin is going): forget every LCD and free its texture.</summary>
    public static void Reset()
    {
        foreach (var kv in live) Drop(kv.Key);
    }

    // ---- a pool thread

    private static void Paint(object o)
    {
        var job = (Job)o;
        var st = (State)job.Owner;
        try
        {
            Painted done;
            lock (paintLock)
            {
                if (!live.ContainsKey(st)) return;
                if (st.Bitmap == null || st.Bitmap.Width != job.W || st.Bitmap.Height != job.H)
                {
                    st.Bitmap?.Dispose();
                    st.Bitmap = new Bitmap(job.W, job.H, PixelFormat.Format32bppPArgb);
                }
                painter = painter ?? new GdiCanvas();
                using (var g = Graphics.FromImage(st.Bitmap))
                {
                    g.Clear(System.Drawing.Color.Transparent);
                    painter.Bind(g, job.W, job.H);
                    PaintOver(painter, job);
                }
                // three buffers in turn: the renderer may still be reading the one sent last
                int n = job.W * job.H * 4;
                st.Buffer = (st.Buffer + 1) % st.Buffers.Length;
                var buf = st.Buffers[st.Buffer];
                if (buf == null || buf.Length != n) st.Buffers[st.Buffer] = buf = new byte[n];
                var bits = st.Bitmap.LockBits(new System.Drawing.Rectangle(0, 0, job.W, job.H), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try { TexturePixels.FromGdi(bits.Scan0, bits.Stride, job.W, job.H, buf); }
                finally { st.Bitmap.UnlockBits(bits); }
                done = new Painted { Data = buf, W = job.W, H = job.H };
            }
            Interlocked.Exchange(ref st.Ready, done);
        }
        catch (Exception e) { Plugin.LogThrottled("LCD overlay painting failed: " + e); }
        finally { Interlocked.Exchange(ref st.Busy, 0); }
    }
}

/// <summary>
/// Turns GDI+'s picture (BGRA, colour times alpha in screen gamma) into the texture's (RGBA, sRGB: the renderer reads it
/// back as linear light). For the renderer's "colour + what's under it x (1 - alpha)" blend the linear colour has to be
/// the one multiplied by alpha, so each colour is un-multiplied, made linear, multiplied again and stored in sRGB.
/// </summary>
internal static class TexturePixels
{
    private static byte[] table; // [alpha, colour] -> stored byte

    private static byte[] Table()
    {
        if (table != null) return table;
        var lin = new double[256];
        for (int i = 0; i < 256; i++) { double c = i / 255.0; lin[i] = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        var t = new byte[65536];
        for (int a = 0; a < 256; a++)
            for (int c = 0; c < 256; c++)
            {
                double l = lin[c] * a / 255.0;
                double e = l <= 0.0031308 ? l * 12.92 : 1.055 * Math.Pow(l, 1 / 2.4) - 0.055;
                t[(a << 8) | c] = (byte)Math.Max(0, Math.Min(255, Math.Round(e * 255)));
            }
        return table = t;
    }

    public static void FromGdi(IntPtr scan0, int stride, int w, int h, byte[] rgba)
    {
        var t = Table();
        var row = new byte[w * 4];
        int o = 0;
        for (int y = 0; y < h; y++)
        {
            Marshal.Copy(scan0 + y * stride, row, 0, row.Length);
            for (int x = 0; x < row.Length; x += 4, o += 4)
            {
                int a = row[x + 3];
                if (a == 0) { rgba[o] = 0; rgba[o + 1] = 0; rgba[o + 2] = 0; rgba[o + 3] = 0; continue; }
                if (a == 255) { rgba[o] = row[x + 2]; rgba[o + 1] = row[x + 1]; rgba[o + 2] = row[x]; rgba[o + 3] = 255; continue; }
                int k = a << 8, half = a >> 1;
                rgba[o] = t[k | Math.Min(255, (row[x + 2] * 255 + half) / a)];
                rgba[o + 1] = t[k | Math.Min(255, (row[x + 1] * 255 + half) / a)];
                rgba[o + 2] = t[k | Math.Min(255, (row[x] * 255 + half) / a)];
                rgba[o + 3] = (byte)a;
            }
        }
    }
}
#endif
