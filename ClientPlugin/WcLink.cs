using System;
using System.Collections.Generic;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRageMath;

namespace ProtogenCameraOverlays;

/// <summary>
/// WeaponCore's own mod API, asked for the way any mod asks: a request on its message channel, answered with its
/// methods by name. Only three that read are kept: whether a weapon is ready to fire, where its barrel really points
/// and whether it holds a target. Nothing here sets, aims or fires anything. (WeaponCore's "is target aligned" writes
/// into the weapon's targeting, so it is left alone.) All on the main thread.
/// </summary>
internal static class WcLink
{
    private const long Channel = 67549756549;
    private const int MaxTries = 6;

    private static readonly Action<object> handler = OnMessage;
    private static MySession session;
    private static bool registered;
    // MyAPIGateway.Utilities is cleared when a world closes, before Unload runs here: unregister on the one we used
    private static IMyUtilities registeredOn;
    private static int tries;
    private static double next;

    private static Func<MyEntity, int, bool, bool, bool> readyToFire;
    private static Func<MyEntity, int, MyTuple<Vector3D, Vector3D>> scope;
    private static Func<MyEntity, int, MyTuple<bool, bool, bool, MyEntity>> target;

    /// <summary>WeaponCore answered in this world.</summary>
    public static bool Ready { get; private set; }

    /// <summary>Each frame: asks once the world is up (again every few seconds, a few times, in case WeaponCore loads later).</summary>
    public static void Update(double now)
    {
        var s = MySession.Static;
        if (!ReferenceEquals(s, session)) { Unload(); session = s; }
        if (s == null || !s.Ready || Ready || tries >= MaxTries || now < next) return;
        var util = MyAPIGateway.Utilities;
        if (util == null) return;
        try
        {
            if (!registered) { util.RegisterMessageHandler(Channel, handler); registered = true; registeredOn = util; }
            tries++; next = now + 5;
            util.SendModMessage(Channel, "ApiEndpointRequest");
        }
        catch (Exception e) { tries = MaxTries; Plugin.Log("WeaponCore link failed: " + e.Message); }
    }

    public static void Unload()
    {
        if (registered)
            try { registeredOn?.UnregisterMessageHandler(Channel, handler); } catch { }
        registered = false; registeredOn = null; tries = 0; next = 0; session = null;
        Clear();
    }

    private static void Clear()
    {
        Ready = false; readyToFire = null; scope = null; target = null;
    }

    private static void OnMessage(object message)
    {
        // our own request comes back here too
        if (message is string || !(message is IReadOnlyDictionary<string, Delegate> methods)) return;
        // WeaponCore sends an empty list when it unloads
        if (methods.Count == 0) { Clear(); return; }
        if (Ready) return;
        readyToFire = Get<Func<MyEntity, int, bool, bool, bool>>(methods, "IsWeaponReadyToFireBase");
        scope = Get<Func<MyEntity, int, MyTuple<Vector3D, Vector3D>>>(methods, "GetWeaponScopeBase");
        target = Get<Func<MyEntity, int, MyTuple<bool, bool, bool, MyEntity>>>(methods, "GetWeaponTargetBase");
        Ready = readyToFire != null && scope != null;
        Plugin.Log(Ready ? "WeaponCore link ready" : "WeaponCore answered without the methods needed; live gun state is off");
    }

    private static T Get<T>(IReadOnlyDictionary<string, Delegate> methods, string name) where T : class =>
        methods.TryGetValue(name, out var d) ? d as T : null;

    /// <summary>
    /// One weapon block's state as WeaponCore has it on this client. False when WeaponCore doesn't know the block (or
    /// isn't there). <paramref name="at"/>, <paramref name="dir"/>: the barrel's place and line in the world.
    /// </summary>
    public static bool Read(MyEntity weapon, out bool ready, out bool tracking, out Vector3D at, out Vector3D dir)
    {
        ready = tracking = false; at = dir = Vector3D.Zero;
        if (!Ready || weapon == null || weapon.MarkedForClose) return false;
        try
        {
            var sc = scope(weapon, 0);
            dir = sc.Item2; at = sc.Item1;
            if (dir.LengthSquared() < 0.5 || !dir.IsValid() || !at.IsValid()) return false;   // not a WeaponCore weapon, or not built up yet
            ready = readyToFire(weapon, 0, true, false);
            if (target != null) tracking = target(weapon, 0).Item1;
            return true;
        }
        catch (Exception e)
        {
            Clear(); tries = MaxTries;
            Plugin.Log("WeaponCore call failed; live gun state is off for this world: " + e.Message);
            return false;
        }
    }
}
