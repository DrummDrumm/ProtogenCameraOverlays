using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using VRageMath;

namespace ProtogenCameraOverlays;

/// <summary>
/// Whether a camera looks the way its ship flies, and the ship's fixed railguns that fire that way. Only the ship's own
/// blocks are read: its seat (the main cockpit, else the seat in control, else any) for "forward", and the SDX2 fixed
/// railguns (sdx_railgun...Fixed: 1x1x6 blocks firing along their length, steering 5 degrees each way on their own).
/// A grid is looked over every few seconds, not every frame.
/// </summary>
internal static class Guns
{
    /// <summary>A camera within this of the ship's line (or the guns') counts as forward-facing.</summary>
    private static readonly double Aligned = Math.Cos(MathHelper.ToRadians(2));

    private sealed class Info
    {
        public double Next;
        public bool HasSeat;
        public Vector3 SeatForward;                                   // in the grid's frame
        public readonly List<Vector3D> GunAt = new List<Vector3D>();  // in the grid's frame
        public readonly List<Vector3> GunForward = new List<Vector3>();
        public readonly List<MyCubeBlock> GunBlock = new List<MyCubeBlock>();
        public readonly List<Live> GunLive = new List<Live>();      // as WeaponCore has each gun, read ten times a second
        public double NextLive;
        // the corner readout's lines, rebuilt twice a second for the camera last asked about
        public string[] Lines = new string[MaxLines];
        public int LineCount;
        public long LinesCam;
        public double NextLines;
    }

    private const int MaxLines = 6;

    /// <summary>A gun as WeaponCore has it: ready to fire, holding a target, and its barrel's real place and line (grid frame).</summary>
    private struct Live
    {
        public bool Has, Ready, Tracking;
        public GunState State;
        public Vector3D At;
        public Vector3 Dir;
    }

    private static readonly ConditionalWeakTable<MyCubeGrid, Info> grids = new ConditionalWeakTable<MyCubeGrid, Info>();

    public static bool IsFixedRailgun(string subtype) =>
        subtype != null && subtype.StartsWith("sdx_railgun", StringComparison.OrdinalIgnoreCase) && subtype.IndexOf("Fixed", StringComparison.OrdinalIgnoreCase) >= 0;

    private static Info Look(MyCubeGrid grid, double now)
    {
        var info = grids.GetValue(grid, g => new Info());
        if (now < info.Next) return info;
        info.Next = now + 3;
        info.GunAt.Clear(); info.GunForward.Clear(); info.GunBlock.Clear(); info.GunLive.Clear(); info.NextLive = 0; info.HasSeat = false;
        var toGrid = grid.PositionComp.WorldMatrixNormalizedInv;
        MyShipController seat = grid.MainCockpit as MyShipController;
        var controlled = MySession.Static?.ControlledEntity as MyShipController;
        if (seat == null && controlled != null && controlled.CubeGrid == grid) seat = controlled;
        foreach (var block in grid.GetFatBlocks())
        {
            if (seat == null && block is MyShipController sc && !(block is MyRemoteControl)) seat = sc;
            if (!block.IsFunctional || !IsFixedRailgun(block.BlockDefinition?.Id.SubtypeName)) continue;
            var m = block.WorldMatrix;
            info.GunAt.Add(Vector3D.Transform(m.Translation, toGrid));
            info.GunForward.Add((Vector3)Vector3D.TransformNormal(m.Forward, toGrid));
            info.GunBlock.Add(block); info.GunLive.Add(default(Live));
        }
        if (seat != null)
        {
            info.HasSeat = true;
            info.SeatForward = (Vector3)Vector3D.TransformNormal(seat.WorldMatrix.Forward, toGrid);
        }
        return info;
    }

    /// <summary>
    /// Reads each gun from WeaponCore. Its barrel also settles which way the block fires: the block's axis nearest the
    /// barrel's line (the barrel never steers more than a few degrees off it).
    /// </summary>
    private static void Poll(MyCubeGrid grid, Info info, double now)
    {
        if (now < info.NextLive) return;
        info.NextLive = now + 0.1;
        var toGrid = grid.PositionComp.WorldMatrixNormalizedInv;
        for (int i = 0; i < info.GunBlock.Count; i++)
        {
            var live = default(Live);
            var block = info.GunBlock[i];
            if (WcLink.Ready && block != null && !block.MarkedForClose && WcLink.Read(block, out bool ready, out bool tracking, out Vector3D at, out Vector3D dir))
            {
                live.Has = true; live.Ready = ready; live.Tracking = tracking;
                // not ready: loaded, reloading or empty, from WeaponCore's own weapon when it can be read
                live.State = ready ? GunState.Ready
                    : !Targeting.Load(block, out int ammo, out bool loading) ? GunState.NotReady
                    : loading ? GunState.Loading : ammo > 0 ? GunState.Loaded : GunState.Empty;
                live.At = Vector3D.Transform(at, toGrid);
                live.Dir = (Vector3)Vector3D.TransformNormal(dir, toGrid);
                var m = block.WorldMatrix;
                Vector3D best = m.Forward; double most = Vector3D.Dot(best, dir);
                foreach (var axis in new[] { m.Backward, m.Up, m.Down, m.Left, m.Right })
                {
                    double d = Vector3D.Dot(axis, dir);
                    if (d > most) { most = d; best = axis; }
                }
                info.GunForward[i] = (Vector3)Vector3D.TransformNormal(best, toGrid);
            }
            info.GunLive[i] = live;
        }
    }

    /// <summary>
    /// The corner readout for a camera whose view is this wide: its zoom, and with <paramref name="guns"/> a line for
    /// each fixed railgun firing its way (name, WeaponCore's ready and tracking state, and the gun's own settings).
    /// </summary>
    public static CameraInfo Details(MyCameraBlock cam, double now, float fov, bool guns, bool live)
    {
        var v = default(CameraInfo);
        var grid = cam?.CubeGrid;
        if (grid == null || grid.MarkedForClose) return v;
        v.Zoom = CameraInfo.ZoomOf(fov, PanLink.Widest(cam));
        if (!guns) return v;
        var info = Look(grid, now);
        if (info.GunBlock.Count == 0) return v;
        if (live) Poll(grid, info, now);
        if (now >= info.NextLines || info.LinesCam != cam.EntityId)
        {
            info.NextLines = now + 0.5; info.LinesCam = cam.EntityId; info.LineCount = 0;
            var world = grid.WorldMatrix;
            Vector3D look = cam.WorldMatrix.Forward;
            int facing = 0;
            for (int i = 0; i < info.GunBlock.Count; i++)
                if (Vector3D.Dot(Vector3D.TransformNormal(info.GunForward[i], world), look) >= Aligned) facing++;
            for (int i = 0, k = 0; i < info.GunBlock.Count && info.LineCount < MaxLines; i++)
            {
                if (Vector3D.Dot(Vector3D.TransformNormal(info.GunForward[i], world), look) < Aligned) continue;
                var block = info.GunBlock[i];
                var state = info.GunLive[i];
                string control = null, sub = null;
                if (live) Targeting.Overrides(block, out control, out sub);
                info.Lines[info.LineCount++] = CameraInfo.GunLine(k++, facing, live && state.Has ? state.State : GunState.None, state.Tracking, control, sub,
                    TargetInfo.LabelFrom((block as Sandbox.Game.Entities.Cube.MyTerminalBlock)?.CustomData));
            }
        }
        v.Guns = info.Lines; v.GunCount = info.LineCount;
        return v;
    }

    /// <summary>
    /// The crosshair for a camera whose picture is w by h pixels at cx, cy (its middle) with this vertical field of
    /// view. False when the camera doesn't face forward. With <paramref name="railguns"/> the ship's fixed railguns
    /// firing the camera's way are tied in: their window, and where their line lands at the locked target's range. With
    /// <paramref name="live"/> WeaponCore's state for those guns is added: how many are ready, and where they really aim.
    /// </summary>
    public static bool Crosshair(MyCameraBlock cam, double now, bool railguns, bool live, float fov, float cx, float cy, float h, out CrosshairView view, MatrixD? picture = null)
    {
        view = new CrosshairView { X = cx, Y = cy, GunX = cx, GunY = cy };
        var grid = cam?.CubeGrid;
        if (grid == null || grid.MarkedForClose) return false;
        var info = Look(grid, now);
        if (railguns && live && info.GunBlock.Count > 0) Poll(grid, info, now);
        var world = grid.WorldMatrix;
        // the camera the picture is seen through, when it isn't the block's own (a virtual screen rolls it to the seat)
        var camWorld = picture ?? cam.WorldMatrix;
        Vector3D look = camWorld.Forward;

        Vector3D gunAt = Vector3D.Zero, gunDir = Vector3D.Zero, aimAt = Vector3D.Zero, aimDir = Vector3D.Zero;
        int guns = 0, known = 0, ready = 0;
        uint states = 0;
        bool tracking = false;
        if (railguns)
            for (int i = 0; i < info.GunAt.Count; i++)
            {
                var dir = Vector3D.TransformNormal(info.GunForward[i], world);
                if (Vector3D.Dot(dir, look) < Aligned) continue;
                gunAt += Vector3D.Transform(info.GunAt[i], world); gunDir += dir; guns++;
                var state = info.GunLive[i];
                if (!live || !state.Has) continue;
                states = CrosshairView.With(states, known, state.State);
                known++; if (state.Ready) ready++; tracking |= state.Tracking;
                aimAt += Vector3D.Transform(state.At, world); aimDir += Vector3D.TransformNormal(state.Dir, world);
            }
        bool forward = guns > 0 || (info.HasSeat && Vector3D.Dot(Vector3D.TransformNormal(info.SeatForward, world), look) >= Aligned);
        if (!forward) return false;
        if (guns == 0) return true;

        gunAt /= guns; gunDir = Vector3D.Normalize(gunDir);
        view.Guns = guns;
        view.ArcW = view.ArcH = ProtogenCameraOverlays.Crosshair.Span(ProtogenCameraOverlays.Crosshair.GimbalDeg, fov, h);

        // where the guns' line lands: at the locked target's range when there is one, else far off (the middle)
        var target = Links.LockedTarget();
        double range = 0;
        Vector3D targetAt = Vector3D.Zero;
        if (target?.PositionComp != null)
        {
            targetAt = target.PositionComp.WorldVolume.Center;
            range = Vector3D.Distance(gunAt, targetAt);
        }
        var from = camWorld.Translation;
        if (range > 1)
        {
            var hit = gunAt + gunDir * range - from;
            ProtogenCameraOverlays.Crosshair.Project(Vector3D.Dot(hit, camWorld.Right), Vector3D.Dot(hit, camWorld.Up), Vector3D.Dot(hit, look), fov, cx, cy, h, out view.GunX, out view.GunY);
            // in the window: within the guns' steering of their line, and in reach
            var to = targetAt - gunAt;
            double along = Vector3D.Dot(to, gunDir);
            if (along > 1 && range <= ProtogenCameraOverlays.Crosshair.ReachM)
            {
                var m = MatrixD.CreateWorld(gunAt, gunDir, Vector3D.Normalize(Vector3D.Reject(camWorld.Up, gunDir)));
                double side = Math.Abs(Vector3D.Dot(to, m.Right)), up = Math.Abs(Vector3D.Dot(to, m.Up));
                double limit = Math.Tan(MathHelper.ToRadians((float)ProtogenCameraOverlays.Crosshair.GimbalDeg)) * along;
                view.InArc = side <= limit && up <= limit;
            }
        }
        if (known > 0 && aimDir.LengthSquared() > 0.01)
        {
            // where the barrels really point: at the target's range, else at the end of their reach
            aimAt /= known; aimDir = Vector3D.Normalize(aimDir);
            var hit = aimAt + aimDir * (range > 1 ? range : ProtogenCameraOverlays.Crosshair.ReachM) - from;
            view.Live = ProtogenCameraOverlays.Crosshair.Project(Vector3D.Dot(hit, camWorld.Right), Vector3D.Dot(hit, camWorld.Up), Vector3D.Dot(hit, look), fov, cx, cy, h, out view.AimX, out view.AimY);
            view.Known = known; view.Ready = ready; view.Tracking = tracking; view.States = states;
        }
        return true;
    }

    /// <summary>
    /// The ship's fixed railguns' aim at the locked target, for the target window's gauge: the target's angle off the
    /// guns' line, right and up as the ship's seat sits. The guns used are those facing the way most of them face.
    /// </summary>
    public static RailAim Aim(MyCubeGrid grid, double now)
    {
        var a = default(RailAim);
        if (grid == null || grid.MarkedForClose) return a;
        var target = Links.LockedTarget();
        if (target?.PositionComp == null) return a;
        var info = Look(grid, now);
        int n = info.GunForward.Count;
        if (n == 0) return a;
        // the way most guns face
        int best = -1, most = 0;
        for (int i = 0; i < n; i++)
        {
            int count = 0;
            for (int j = 0; j < n; j++) if (Vector3.Dot(info.GunForward[i], info.GunForward[j]) >= Aligned) count++;
            if (count > most) { most = count; best = i; }
        }
        var world = grid.WorldMatrix;
        Vector3D dir = Vector3D.Zero, at = Vector3D.Zero;
        int guns = 0;
        for (int j = 0; j < n; j++)
        {
            if (Vector3.Dot(info.GunForward[best], info.GunForward[j]) < Aligned) continue;
            dir += Vector3D.TransformNormal(info.GunForward[j], world); at += Vector3D.Transform(info.GunAt[j], world); guns++;
        }
        dir = Vector3D.Normalize(dir); at /= guns;
        var to = target.PositionComp.WorldVolume.Center - at;
        double along = Vector3D.Dot(to, dir);
        if (along <= 1) return a;   // behind the guns: no gauge
        // up as the pilot sits: the seat's, else the grid's, kept square to the guns' line
        Vector3D up = world.Up;
        var seat = (MySession.Static?.ControlledEntity as MyShipController);
        if (seat != null && seat.CubeGrid == grid) up = seat.WorldMatrix.Up;
        up = Vector3D.Reject(up, dir);
        if (up.LengthSquared() < 1e-6) up = Vector3D.CalculatePerpendicularVector(dir);
        up = Vector3D.Normalize(up);
        var right = Vector3D.Cross(dir, up);
        a.Has = true; a.Guns = guns;
        a.Right = (float)MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(to, right), along));
        a.Up = (float)MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(to, up), along));
        a.InReach = to.Length() <= ProtogenCameraOverlays.Crosshair.ReachM;
        return a;
    }
}
