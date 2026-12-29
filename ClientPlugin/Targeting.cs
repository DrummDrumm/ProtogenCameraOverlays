using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sandbox.Game.Entities;
using Sandbox.Definitions;
using Sandbox.Game.Entities.Cube;
using VRage;
using VRage.Game;
using Sandbox.Game.World;
using VRageMath;

namespace ProtogenCameraOverlays;

/// <summary>
/// How the ship's own WeaponCore weapons are set to engage, for the target window: their fire control mode and the
/// subsystem they go for (each weapon's own terminal settings), and the point the player painted on the target. These
/// aren't in WeaponCore's mod API, so they are read from its objects by name, the way Target View reads the painted
/// point. Read only, a few times a second, on the main thread; anything missing just leaves that part out.
/// </summary>
internal static class Targeting
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Dictionary<KeyValuePair<Type, string>, FieldInfo> fields = new Dictionary<KeyValuePair<Type, string>, FieldInfo>();

    private sealed class Ship
    {
        public double NextScan, NextRead;
        public readonly List<object> Weapons = new List<object>();   // WeaponCore's component on each weapon block
        public readonly List<MyCubeBlock> Blocks = new List<MyCubeBlock>();   // the block, same order
        public readonly List<int> Kinds = new List<int>();   // TargetInfo.Kind of each
        public readonly List<string> Pictures = new List<string>();   // each block's icon
        public readonly List<string> Labels = new List<string>();   // each block's short name from its Custom Data
        public string[] IconTextures = new string[MaxIcons];
        // the railguns' ready count at the last read, and the notice from the last time it went up
        public bool RailSeen;
        public int RailReady;
        public double RailStamp = double.MinValue;
        public string RailText;
        public string Control, SubSystem;
        public bool Painter;
        public readonly TargetInfo.Group[] Groups = new TargetInfo.Group[3];
        // each listed weapon's state for the row of icons, ordered by kind; rebuilt with the settings
        public GunState[] IconStates = new GunState[MaxIcons];
        public int[] IconKinds = new int[MaxIcons];
        public float[] IconHeat = new float[MaxIcons], IconMark = new float[MaxIcons];
        public bool[] IconHot = new bool[MaxIcons];
        public string[] IconLabels = new string[MaxIcons];
        public float[] IconAmmo = new float[MaxIcons];
        public bool[] IconLoading = new bool[MaxIcons];
        public int IconCount;
        // the magazine each weapon loads now (null: energy, or not known), and how many it loads at once
        public readonly List<MyAmmoMagazineDefinition> Mags = new List<MyAmmoMagazineDefinition>();
        public readonly List<int> MagsToLoad = new List<int>();
        // the ammo on board, per kind loaded, counted now and then
        public AmmoLine[] Ammo = new AmmoLine[4];
        public int AmmoCount;
        public double NextStock;
    }

    private static readonly ConditionalWeakTable<MyCubeGrid, Ship> ships = new ConditionalWeakTable<MyCubeGrid, Ship>();
    private static readonly List<string> controls = new List<string>(), subs = new List<string>();
    private static readonly List<string>[] kindControls = { new List<string>(), new List<string>(), new List<string>() };
    private static readonly List<string>[] kindSubs = { new List<string>(), new List<string>(), new List<string>() };

    // room for the biggest ship cores' weapons: a Battleship may carry 140 offensive weapons and 34 PDCs
    private const int MaxIcons = 192;
    private static GunState[] states = new GunState[64];
    private static float[] heats = new float[64], marks = new float[64], ammos = new float[64];
    private static bool[] hots = new bool[64], loadings = new bool[64];
    private static Type sessionType;
    private static double nextPaint;
    private static long paintGrid;
    private static Vector3D paintLocal;
    // the painted block's name as last seen, so it stays (marked destroyed) once the block is gone
    private static string paintName;
    private static long paintNameGrid;
    private static Vector3D paintNameAt;
    private static Vector3I paintNameCell;
    private static bool failed;

    /// <summary>A field of an object by name (its own or inherited), null when it isn't there.</summary>
    private static object F(object o, string name)
    {
        if (o == null) return null;
        var key = new KeyValuePair<Type, string>(o.GetType(), name);
        if (!fields.TryGetValue(key, out var fi))
        {
            for (var t = key.Key; t != null && fi == null; t = t.BaseType) fi = t.GetField(name, Any | BindingFlags.DeclaredOnly);
            fields[key] = fi;
        }
        return fi?.GetValue(o);
    }

    private static Ship Look(MyCubeGrid grid, double now)
    {
        var ship = ships.GetValue(grid, g => new Ship());
        if (now >= ship.NextScan)
        {
            ship.NextScan = now + 3; ship.NextRead = 0;
            ship.Weapons.Clear(); ship.Blocks.Clear(); ship.Kinds.Clear(); ship.Pictures.Clear(); ship.Labels.Clear();
            foreach (var block in grid.GetFatBlocks())
            {
                if (!(block is MyTerminalBlock) || block.Components == null) continue;
                foreach (var comp in block.Components)
                {
                    var t = comp?.GetType();
                    if (t == null || t.Name != "WeaponComponent" || t.FullName == null || !t.FullName.StartsWith("CoreSystems", StringComparison.Ordinal)) continue;
                    ship.Weapons.Add(comp); ship.Blocks.Add(block); ship.Kinds.Add(TargetInfo.Kind(block.BlockDefinition?.Id.SubtypeName));
                    var pics = block.BlockDefinition?.Icons;
                    ship.Pictures.Add(pics != null && pics.Length > 0 ? pics[0] : null);
                    ship.Labels.Add(TargetInfo.LabelFrom((block as MyTerminalBlock)?.CustomData));
                    if (sessionType == null) sessionType = t.Assembly.GetType("CoreSystems.Session", false);
                    break;
                }
            }
        }
        if (now >= ship.NextRead)
        {
            ship.NextRead = now + 0.5;
            controls.Clear(); subs.Clear(); ship.Painter = false;
            ship.Mags.Clear(); ship.MagsToLoad.Clear();
            for (int k = 0; k < 3; k++) { kindControls[k].Clear(); kindSubs[k].Clear(); ship.Groups[k] = default(TargetInfo.Group); }
            if (states.Length < ship.Weapons.Count)
            {
                int room = ship.Weapons.Count * 2;
                states = new GunState[room]; heats = new float[room]; marks = new float[room]; hots = new bool[room]; ammos = new float[room]; loadings = new bool[room];
            }
            for (int i = 0; i < ship.Weapons.Count; i++)
            {
                states[i] = GunState.None; heats[i] = marks[i] = 0; hots[i] = false; ammos[i] = -1; loadings[i] = false;
                ship.Mags.Add(MagOf(ship.Weapons[i], out int perLoad)); ship.MagsToLoad.Add(perLoad);
                var set = F(F(F(F(F(ship.Weapons[i], "Data"), "Repo"), "Values"), "Set"), "Overrides");
                string control = F(set, "Control")?.ToString(), sub = F(set, "SubSystem")?.ToString();
                controls.Add(control); subs.Add(sub);
                if (string.Equals(control, "Painter", StringComparison.OrdinalIgnoreCase)) ship.Painter = true;
                int kind = ship.Kinds[i];
                if (kind < 0) continue;
                kindControls[kind].Add(control); kindSubs[kind].Add(sub);
                ship.Groups[kind].Count++;
                // readiness is WeaponCore's own answer through its mod API (working, loaded, charged)
                var state = GunState.None;   // grey: broken, off, or WeaponCore doesn't answer
                var block = ship.Blocks[i];
                if (block.IsFunctional && WcLink.Read(block, out bool ready, out _, out _, out _))
                {
                    ship.Groups[kind].Known = true;
                    if (ready) ship.Groups[kind].Ready++;
                    bool load = LoadOf(ship.Weapons[i], out int ammo, out bool loading, out int full);
                    if (load && full > 0) { ammos[i] = Math.Min(1f, ammo / (float)full); loadings[i] = loading; }
                    state = ready ? GunState.Ready
                        : !(block is MyFunctionalBlock fb) || !fb.Enabled ? GunState.None
                        : !load ? GunState.NotReady
                        : loading ? GunState.Loading : ammo > 0 ? GunState.Loaded : GunState.Empty;
                }
                // heat counts whatever else the gun is doing: a gun switched off keeps its heat
                if (HeatOf(ship.Weapons[i], out float heat, out float mark, out bool hot, out bool over))
                {
                    heats[i] = heat; marks[i] = mark;
                    if (over) { if (state != GunState.None) state = GunState.Overheated; ship.Groups[kind].Over++; }
                    else if (hot) { hots[i] = true; ship.Groups[kind].Hot++; }
                }
                states[i] = state;
            }
            // the icons: railguns, then torpedoes, then point defence
            ship.IconCount = 0;
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < ship.Weapons.Count && ship.IconCount < MaxIcons; i++)
                    if (ship.Kinds[i] == k)
                    {
                        int at = ship.IconCount++;
                        ship.IconStates[at] = states[i]; ship.IconKinds[at] = k; ship.IconTextures[at] = ship.Pictures[i];
                        ship.IconHeat[at] = heats[i]; ship.IconMark[at] = marks[i]; ship.IconHot[at] = hots[i];
                        ship.IconLabels[at] = ship.Labels[i]; ship.IconAmmo[at] = ammos[i]; ship.IconLoading[at] = loadings[i];
                    }
            // a railgun has just become ready: a notice (none on the first read, nor while WeaponCore doesn't answer)
            var rail = ship.Groups[0];
            if (rail.Known)
            {
                if (ReadyPopup.Due(ship.RailSeen, ship.RailReady, rail.Ready)) { ship.RailStamp = now; ship.RailText = ReadyPopup.Words(rail.Ready, rail.Count); }
                ship.RailSeen = true; ship.RailReady = rail.Ready;
            }
            else ship.RailSeen = false;
            ship.Control = TargetInfo.Fold(controls); ship.SubSystem = TargetInfo.Fold(subs);
            for (int k = 0; k < 3; k++) { ship.Groups[k].Control = TargetInfo.Fold(kindControls[k]); ship.Groups[k].SubSystem = TargetInfo.Fold(kindSubs[k]); }
        }
        return ship;
    }

    /// <summary>One weapon block's own fire control mode and subsystem, as set in its terminal. False when they can't be read.</summary>
    public static bool Overrides(MyCubeBlock block, out string control, out string sub)
    {
        control = sub = null;
        if (failed || block?.Components == null || block.MarkedForClose) return false;
        try
        {
            foreach (var comp in block.Components)
            {
                var t = comp?.GetType();
                if (t == null || t.Name != "WeaponComponent" || t.FullName == null || !t.FullName.StartsWith("CoreSystems", StringComparison.Ordinal)) continue;
                var set = F(F(F(F(F(comp, "Data"), "Repo"), "Values"), "Set"), "Overrides");
                control = F(set, "Control")?.ToString(); sub = F(set, "SubSystem")?.ToString();
                return control != null || sub != null;
            }
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Log("targeting readout failed and is off until restart: " + e);
        }
        return false;
    }

    /// <summary>The same from WeaponCore's component on the block, with what a full load holds (0: not known).</summary>
    private static bool LoadOf(object comp, out int ammo, out bool loading) => LoadOf(comp, out ammo, out loading, out _);

    private static bool LoadOf(object comp, out int ammo, out bool loading, out int full)
    {
        ammo = 0; loading = false; full = 0;
        if (!(F(F(comp, "Platform"), "Weapons") is IList weapons) || weapons.Count == 0) return false;
        var weapon = weapons[0];
        if (!(F(F(weapon, "ProtoWeaponAmmo"), "CurrentAmmo") is int rounds)) return false;
        ammo = rounds; loading = F(weapon, "Loading") is bool b && b;
        // a full load: the ammo's magazine size times the magazines it loads at once
        var aConst = F(F(F(weapon, "ActiveAmmoDef"), "AmmoDef"), "Const");
        if (F(aConst, "MagazineSize") is int size && size > 0)
            full = size * (F(aConst, "MagsToLoad") is int mags && mags > 0 ? mags : 1);
        return true;
    }

    /// <summary>The magazine a weapon loads now (WeaponCore's active ammo), and how many it loads at once; null for
    /// energy ammo, or when it can't be read.</summary>
    private static MyAmmoMagazineDefinition MagOf(object comp, out int perLoad)
    {
        perLoad = 1;
        if (!(F(F(comp, "Platform"), "Weapons") is IList weapons) || weapons.Count == 0) return null;
        var aConst = F(F(F(weapons[0], "ActiveAmmoDef"), "AmmoDef"), "Const");
        if (aConst == null || F(aConst, "EnergyAmmo") is bool energy && energy) return null;
        if (F(aConst, "MagsToLoad") is int mags && mags > 0) perLoad = mags;
        return F(aConst, "MagazineDef") as MyAmmoMagazineDefinition;
    }

    /// <summary>
    /// A weapon's heat from WeaponCore's component on its block: its share of the heat at which it overheats, whether
    /// heat is slowing its fire, whether it has overheated, and the level worth marking (where the slowing starts, or
    /// where an overheated gun may fire again). False when the weapon has no heat to speak of or it can't be read.
    /// </summary>
    private static bool HeatOf(object comp, out float heat, out float mark, out bool hot, out bool over)
    {
        heat = mark = 0; hot = over = false;
        if (!(F(F(comp, "Platform"), "Weapons") is IList weapons) || weapons.Count == 0) return false;
        var weapon = weapons[0];
        object part = F(weapon, "PartState"), system = F(weapon, "System");
        if (!(F(part, "Heat") is float now) || !(F(system, "MaxHeat") is int max) || max <= 0) return false;
        heat = Math.Max(0f, Math.Min(1f, now / max));
        over = F(part, "Overheated") is bool o && o;
        bool slows = F(system, "DegRof") is bool d && d;
        float start = F(system, "HeatThresholdStart") is float st && st > 0 && st <= 1 ? st : 0.8f;
        hot = slows && (F(weapon, "CurrentlyDegrading") is bool deg ? deg : heat >= start);
        mark = over ? (F(system, "WepCoolDown") is float cool ? cool : 0) : slows ? start : 0;
        return true;
    }

    /// <summary>What one weapon block has in it: rounds loaded, and whether it is reloading. False when that can't be read.</summary>
    public static bool Load(MyCubeBlock block, out int ammo, out bool loading)
    {
        ammo = 0; loading = false;
        if (failed || block?.Components == null || block.MarkedForClose) return false;
        try
        {
            foreach (var comp in block.Components)
            {
                var t = comp?.GetType();
                if (t == null || t.Name != "WeaponComponent" || t.FullName == null || !t.FullName.StartsWith("CoreSystems", StringComparison.Ordinal)) continue;
                return LoadOf(comp, out ammo, out loading);
            }
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Log("targeting readout failed and is off until restart: " + e);
        }
        return false;
    }

    /// <summary>The railgun-ready notice for a ship, if one of its railguns became ready in the last few seconds.</summary>
    public static ReadyPopup Popup(MyCubeGrid grid, double now)
    {
        var v = default(ReadyPopup);
        if (failed || grid == null || grid.MarkedForClose) return v;
        try
        {
            var ship = Look(grid, now);
            float age = (float)(now - ship.RailStamp);
            if (ship.RailText != null && age >= 0 && age < ReadyPopup.Seconds) { v.Text = ship.RailText; v.Age = age; }
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Log("targeting readout failed and is off until restart: " + e);
        }
        return v;
    }

    /// <summary>
    /// The ship's weapons for the HUD strip: their icons, states, ammo and heat, as under the target window. False when
    /// the ship has none (or they can't be read).
    /// </summary>
    public static bool Strip(MyCubeGrid grid, double now, out TargetInfo info)
    {
        info = default(TargetInfo);
        if (failed || grid == null || grid.MarkedForClose) return false;
        try
        {
            var ship = Look(grid, now);
            if (ship.IconCount <= 0) return false;
            info.Weapons = ship.Weapons.Count;
            info.IconStates = ship.IconStates; info.IconKinds = ship.IconKinds; info.IconCount = ship.IconCount;
            info.IconHeat = ship.IconHeat; info.IconMark = ship.IconMark; info.IconHot = ship.IconHot; info.IconTextures = ship.IconTextures;
            info.IconLabels = ship.IconLabels; info.IconAmmo = ship.IconAmmo; info.IconLoading = ship.IconLoading;
            return true;
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Log("targeting readout failed and is off until restart: " + e);
        }
        return false;
    }

    private static readonly List<MyCubeGrid> linked = new List<MyCubeGrid>();
    private static readonly List<MyDefinitionId> stockIds = new List<MyDefinitionId>();

    /// <summary>
    /// The ammo the ship's weapons load now and how much of each is on board: every inventory on the ship and the grids
    /// fixed to it by rotors, pistons and hinges (not ships docked by connector), the weapons' own included. Counted once a
    /// second. False when no weapon loads anything (no weapons, or energy weapons only).
    /// </summary>
    public static bool Stock(MyCubeGrid grid, double now, out AmmoLine[] lines, out int count)
    {
        lines = null; count = 0;
        if (failed || grid == null || grid.MarkedForClose) return false;
        try
        {
            var ship = Look(grid, now);
            if (now >= ship.NextStock || now < ship.NextStock - 5)
            {
                ship.NextStock = now + 1;
                ship.AmmoCount = 0;
                stockIds.Clear();
                for (int i = 0; i < ship.Mags.Count; i++)
                {
                    var mag = ship.Mags[i];
                    if (mag == null) continue;
                    int at = stockIds.IndexOf(mag.Id);
                    if (at < 0)
                    {
                        at = stockIds.Count; stockIds.Add(mag.Id);
                        if (ship.Ammo.Length <= at) Array.Resize(ref ship.Ammo, at * 2);
                        ship.Ammo[at] = new AmmoLine { Name = mag.DisplayNameText };
                    }
                    ship.Ammo[at].Users++;
                    ship.Ammo[at].Low += ship.MagsToLoad[i];
                }
                ship.AmmoCount = stockIds.Count;
                if (ship.AmmoCount > 0)
                {
                    var counts = new MyFixedPoint[ship.AmmoCount];
                    linked.Clear();
                    MyCubeGridGroups.Static?.Mechanical.GetGroupNodes(grid, linked);
                    if (linked.Count == 0) linked.Add(grid);
                    foreach (var g in linked)
                    {
                        if (g == null || g.MarkedForClose) continue;
                        foreach (var block in g.GetFatBlocks())
                        {
                            if (block == null || !block.HasInventory) continue;
                            for (int k = 0; k < block.InventoryCount; k++)
                            {
                                var inv = block.GetInventory(k);
                                if (inv == null) continue;
                                for (int a = 0; a < ship.AmmoCount; a++) counts[a] += inv.GetItemAmount(stockIds[a]);
                            }
                        }
                    }
                    linked.Clear();
                    for (int a = 0; a < ship.AmmoCount; a++) ship.Ammo[a].Count = (int)counts[a];
                }
            }
            lines = ship.Ammo; count = ship.AmmoCount;
            return count > 0;
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Log("targeting readout failed and is off until restart: " + e);
        }
        return false;
    }

    /// <summary>The point the player painted, as WeaponCore holds it: which grid, and where on it (metres along the grid's axes).</summary>
    private static void ReadPaint(double now)
    {
        if (now < nextPaint) return;
        nextPaint = now + 0.1;
        paintGrid = 0;
        if (sessionType == null || MySession.Static == null) return;
        var session = sessionType.GetField("I", Any)?.GetValue(null);
        if (!(F(session, "PlayerDummyTargets") is IDictionary targets)) return;
        object key = MySession.Static.LocalPlayerId;
        if (!targets.Contains(key)) return;
        var painted = F(targets[key], "PaintedTarget");
        if (F(painted, "EntityId") is long id && F(painted, "LocalPosition") is Vector3D local && id != 0 && local.IsValid())
        {
            paintGrid = id; paintLocal = local;
        }
    }

    /// <summary>
    /// What to show in the target window, whose picture (back buffer pixels) is at <paramref name="shot"/>, drawn on a
    /// screen scaled by kx, ky. <paramref name="box"/>: the part of it inside its border, on the screen.
    /// </summary>
    public static TargetInfo Read(double now, Links.TargetShot shot, float kx, float ky, Box box)
    {
        var info = default(TargetInfo);
        if (failed) return info;
        try
        {
            var own = (MySession.Static?.ControlledEntity?.Entity as MyCubeBlock)?.CubeGrid;
            if (own == null || own.MarkedForClose) return info;
            var ship = Look(own, now);
            if (ship.Weapons.Count == 0) return info;
            info.Weapons = ship.Weapons.Count; info.Control = ship.Control; info.SubSystem = ship.SubSystem; info.PaintUsed = ship.Painter;
            info.Rail = ship.Groups[0]; info.Torp = ship.Groups[1]; info.Pdc = ship.Groups[2];
            info.IconStates = ship.IconStates; info.IconKinds = ship.IconKinds; info.IconCount = ship.IconCount;
            info.IconHeat = ship.IconHeat; info.IconMark = ship.IconMark; info.IconHot = ship.IconHot; info.IconTextures = ship.IconTextures;
            info.IconLabels = ship.IconLabels; info.IconAmmo = ship.IconAmmo; info.IconLoading = ship.IconLoading;

            ReadPaint(now);
            if (paintGrid == 0 || !(Links.LockedTarget() is MyCubeGrid target) || target.EntityId != paintGrid || target.PositionComp == null) return info;
            if (!Links.TargetCamera(out MatrixD view, out MatrixD proj, out Vector3D drawnAt)) return info;
            var world = target.WorldMatrix;
            // Target View draws the target where the renderer has it, a frame off where the game has it
            var point = world.Translation + Vector3D.TransformNormal(paintLocal, world) - (Vector3D.Transform(target.PositionComp.LocalVolume.Center, world) - drawnAt);
            var seen = Vector3D.Transform(point, view);
            if (seen.Z >= -0.01) return info;   // behind the window's camera
            var p = Vector3D.Transform(seen, proj);
            if (!p.IsValid() || Math.Abs(p.X) > 1 || Math.Abs(p.Y) > 1) return info;
            float x = (shot.X + (float)(p.X * 0.5 + 0.5) * shot.W) * kx, y = (shot.Y + (float)(0.5 - p.Y * 0.5) * shot.H) * ky;
            if (x < box.X || x > box.Right || y < box.Y || y > box.Bottom) return info;
            info.Paint = true; info.PaintX = x; info.PaintY = y;
            info.PaintName = PaintedName(target, paintLocal);
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Log("targeting readout failed and is off until restart: " + e);
        }
        return info;
    }

    /// <summary>
    /// The painted block's name, with DISABLED when it is too damaged to work and DESTROYED once it is gone (the name
    /// it had is kept for the same painted point).
    /// </summary>
    private static string PaintedName(MyCubeGrid grid, Vector3D local)
    {
        bool same = paintNameGrid == grid.EntityId && Vector3D.DistanceSquared(paintNameAt, local) < 0.01 && paintName != null;
        // the block found for this point before is gone (a neighbour may now be the nearest): destroyed
        if (same && grid.GetCubeBlock(paintNameCell) == null) return TargetInfo.Short(paintName, 16) + "  DESTROYED";
        var block = BlockAt(grid, local);
        if (block == null) return same ? TargetInfo.Short(paintName, 16) + "  DESTROYED" : null;
        string name = block.BlockDefinition?.DisplayNameText;
        paintName = name; paintNameGrid = grid.EntityId; paintNameAt = local; paintNameCell = block.Position;
        // a block with workings (not armour) that has been shot below the point where it works
        bool broken = block.FatBlock != null && !block.FatBlock.IsFunctional;
        return broken ? TargetInfo.Short(name, 16) + "  DISABLED" : TargetInfo.Short(name);
    }

    /// <summary>The block at a point on a grid: the point sits on a block's face, so the nearest of its cell and the cells round it.</summary>
    private static MySlimBlock BlockAt(MyCubeGrid grid, Vector3D local)
    {
        double size = grid.GridSize;
        if (size <= 0) return null;
        var cell = Vector3I.Round(local / size);
        MySlimBlock best = null; double nearest = double.MaxValue;
        for (int i = 0; i < 7; i++)
        {
            var at = cell + (i == 0 ? Vector3I.Zero : Base6Directions.IntDirections[i - 1]);
            var block = grid.GetCubeBlock(at);
            if (block == null) continue;
            double d = Vector3D.DistanceSquared((Vector3D)at * size, local);
            if (d < nearest) { nearest = d; best = block; }
        }
        return best;
    }

    public static void Reset()
    {
        sessionType = null; paintGrid = 0; paintName = null; paintNameGrid = 0; nextPaint = 0; failed = false; fields.Clear();
    }
}
