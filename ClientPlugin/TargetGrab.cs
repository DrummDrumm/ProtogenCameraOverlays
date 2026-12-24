using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using VRage.Render11.Resources;
using VRageRender;

namespace ProtogenCameraOverlays;

/// <summary>
/// Copies Target View's picture out of the game for the second screen's Target View window. Render thread only: right
/// after Target View has drawn the target into its own texture (<see cref="Links"/>' postfix), the picture is copied into
/// one of three staging textures, and the one copied two grabs earlier (the GPU is long done with it) is read back into
/// memory. Nothing is copied unless that window is up and shows the picture, and no more often than the picture rate.
/// </summary>
internal static class TargetGrab
{
    /// <summary>A picture: BGRA bytes, top row first, alpha 255.</summary>
    public sealed class Frame { public byte[] Bgra; public int W, H; public long Tick; }

    /// <summary>Game thread: copy pictures (the window is up and shows the picture).</summary>
    public static volatile bool Wanted;
    /// <summary>Game thread: pictures a second (5 to 30).</summary>
    public static volatile int Fps = 15;

    private static volatile Frame latest;
    /// <summary>The newest picture read back (null: none yet). Any thread.</summary>
    public static Frame Latest => latest;

    /// <summary>Not a picture format this knows (an HDR back buffer): no picture, said once.</summary>
    public static volatile string Problem;

    private const int Ring = 3;
    private static readonly Texture2D[] ring = new Texture2D[Ring];
    private static readonly bool[] full = new bool[Ring];
    private static readonly int[] ringW = new int[Ring], ringH = new int[Ring];
    private static readonly Frame[] frames = new Frame[Ring];
    private static Format ringFormat;
    private static int next, nextFrame;
    private static long lastGrab;
    private static readonly WeakReference lastTarget = new WeakReference(null);
    private static bool failed;

    /// <summary>Render thread, from the Target View postfix: <paramref name="texture"/> holds the picture of <paramref name="target"/> at its top left.</summary>
    public static void Grab(object texture, MyViewport vp, object target)
    {
        if (!Wanted || failed) { if (!Wanted) Free(); return; }
        long now = Stopwatch.GetTimestamp();
        if (now - lastGrab < Stopwatch.Frequency / Math.Max(5, Math.Min(30, Fps))) return;
        if (!(texture is IResource res) || !(res.Resource is Texture2D src)) return;
        int w = (int)vp.Width, h = (int)vp.Height;
        if (w < 16 || h < 16 || w > 8192 || h > 8192) return;
        // another target, or the first picture after a pause: those copied before it are of what was locked then
        if (now - lastGrab > Stopwatch.Frequency / 2 || !ReferenceEquals(lastTarget.Target, target))
        {
            Array.Clear(full, 0, Ring);
            latest = null;
            lastTarget.Target = target;
        }
        lastGrab = now;
        try
        {
            var fmt = src.Description.Format;
            if (!Known(fmt)) { if (Problem == null) { Problem = "the game's picture format (" + fmt + ") can't be copied"; Plugin.Log("second screen: " + Problem); } return; }
            if (fmt != ringFormat) { Free(); ringFormat = fmt; }
            var rc = MyRender11.RC;

            // into this slot
            int i = next;
            if (ring[i] == null || ringW[i] != w || ringH[i] != h)
            {
                ring[i]?.Dispose();
                ring[i] = new Texture2D(MyRender11.DeviceInstance, new Texture2DDescription
                {
                    Width = w, Height = h, MipLevels = 1, ArraySize = 1, Format = fmt,
                    Usage = ResourceUsage.Staging, SampleDescription = new SampleDescription(1, 0),
                    BindFlags = BindFlags.None, CpuAccessFlags = CpuAccessFlags.Read, OptionFlags = ResourceOptionFlags.None,
                });
                ringW[i] = w; ringH[i] = h;
            }
            rc.CopySubresourceRegion(res, 0, new SharpDX.Direct3D11.ResourceRegion(0, 0, 0, w, h, 1), ring[i], 0);
            full[i] = true;
            next = (next + 1) % Ring;

            // read the slot copied two grabs ago
            int r = next;
            if (!full[r] || ring[r] == null) return;
            full[r] = false;
            Read(rc, r, fmt);
        }
        catch (Exception e)
        {
            failed = true;
            Free();
            Plugin.Log("second screen: copying Target View's picture failed and is off until restart: " + e.Message);
        }
    }

    private static void Read(VRage.Render11.RenderContext.MyRenderContext rc, int r, Format fmt)
    {
        int w = ringW[r], h = ringH[r];
        var f = frames[nextFrame];
        if (f == null || f.Bgra.Length != w * h * 4) frames[nextFrame] = f = new Frame { Bgra = new byte[w * h * 4] };
        f.W = w; f.H = h;
        var box = rc.MapSubresource(ring[r], 0, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None, out SharpDX.DataStream stream);
        try { Convert(box.DataPointer, box.RowPitch, w, h, fmt, f.Bgra); }
        finally { rc.UnmapSubresource(ring[r], 0); stream?.Dispose(); }
        f.Tick = Stopwatch.GetTimestamp();
        latest = f;
        nextFrame = (nextFrame + 1) % frames.Length;
    }

    private static bool Known(Format f) =>
        f == Format.R8G8B8A8_UNorm || f == Format.R8G8B8A8_UNorm_SRgb || f == Format.R8G8B8A8_Typeless
        || f == Format.B8G8R8A8_UNorm || f == Format.B8G8R8A8_UNorm_SRgb || f == Format.B8G8R8A8_Typeless
        || f == Format.B8G8R8X8_UNorm || f == Format.B8G8R8X8_UNorm_SRgb || f == Format.B8G8R8X8_Typeless
        || f == Format.R10G10B10A2_UNorm || f == Format.R10G10B10A2_Typeless;

    [ThreadStatic] private static byte[] rowBuf;

    /// <summary>Any of the known formats into BGRA, alpha 255.</summary>
    internal static void Convert(IntPtr data, int pitch, int w, int h, Format fmt, byte[] bgra)
    {
        int n = w * 4;
        var row = rowBuf != null && rowBuf.Length >= n ? rowBuf : rowBuf = new byte[n];
        bool rgba = fmt == Format.R8G8B8A8_UNorm || fmt == Format.R8G8B8A8_UNorm_SRgb || fmt == Format.R8G8B8A8_Typeless;
        bool ten = fmt == Format.R10G10B10A2_UNorm || fmt == Format.R10G10B10A2_Typeless;
        int o = 0;
        for (int y = 0; y < h; y++)
        {
            Marshal.Copy(data + y * pitch, row, 0, n);
            if (ten)
                for (int x = 0; x < n; x += 4, o += 4)
                {
                    uint p = (uint)(row[x] | row[x + 1] << 8 | row[x + 2] << 16 | row[x + 3] << 24);
                    bgra[o] = (byte)(((p >> 20) & 0x3FF) >> 2); bgra[o + 1] = (byte)(((p >> 10) & 0x3FF) >> 2); bgra[o + 2] = (byte)((p & 0x3FF) >> 2); bgra[o + 3] = 255;
                }
            else if (rgba)
                for (int x = 0; x < n; x += 4, o += 4) { bgra[o] = row[x + 2]; bgra[o + 1] = row[x + 1]; bgra[o + 2] = row[x]; bgra[o + 3] = 255; }
            else
                for (int x = 0; x < n; x += 4, o += 4) { bgra[o] = row[x]; bgra[o + 1] = row[x + 1]; bgra[o + 2] = row[x + 2]; bgra[o + 3] = 255; }
        }
    }

    /// <summary>Lets go of the staging textures (render thread, or the plugin going).</summary>
    public static void Free()
    {
        for (int i = 0; i < Ring; i++)
        {
            if (ring[i] == null) continue;
            try { ring[i].Dispose(); } catch { }
            ring[i] = null; full[i] = false; ringW[i] = ringH[i] = 0;
        }
    }

    /// <summary>The world closed: forget the last picture.</summary>
    public static void Reset() { latest = null; }
}
