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
    /// <summary>Failed calls in a row before live gun state is given up for the world. One failure (a weapon or its
    /// target going away mid-call, in a fight) only leaves that weapon unknown for that read.</summary>
    private const int MaxFailures = 200;

    private static readonly Action<object> handler = OnMessage;
    private static MySession session;
    private static bool registered;
    // MyAPIGateway.Utilities is cleared when a world closes, before Unload runs here: unregister on the one we used
    private static IMyUtilities registeredOn;
    private static int tries, failures;
    private static bool failureLogged;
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
        registered = false; registeredOn = null; tries = 0; next = 0; session = null; failures = 0; failureLogged = false;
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
        // WeaponCore sends an empty list when it unloads: ask again (a few times) in case it comes back
        if (methods.Count == 0) { Clear(); tries = 0; next = 0; return; }
        if (Ready) return;
        readyToFire = Get<Func<MyEntity, int, bool, bool, bool>>(methods, "IsWeaponReadyToFireBase");
        scope = Get<Func<MyEntity, int, MyTuple<Vector3D, Vector3D>>>(methods, "GetWeaponScopeBase");
        target = Get<Func<MyEntity, int, MyTuple<bool, bool, bool, MyEntity>>>(methods, "GetWeaponTargetBase");
        Ready = readyToFire != null && scope != null;
        failures = 0;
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
        }
        catch (Exception e) { Failed(e); return false; }
        // tracking on its own: a target that has just gone away doesn't cost the weapon its state
        if (target != null)
            try { tracking = target(weapon, 0).Item1; }
            // WeaponCore's target call casts the target to an entity. While a PDC tracks a projectile it answers
            // without the cast, but on a client a projectile target that has just ended (WasProjectile) still holds
            // the projectile, and the cast throws: the target is gone, so not tracking (seen on SDX2, 2026-12-06)
            catch (InvalidCastException) { tracking = false; }
            catch (Exception e) { Failed(e); return true; }
        failures = 0;
        return true;
    }

    /// <summary>A call failed: that weapon is unknown this read; only a long run of failures turns live gun state off.</summary>
    private static void Failed(Exception e)
    {
        if (!failureLogged) { failureLogged = true; Plugin.Log("WeaponCore call failed (the weapon reads as unknown this time): " + e); }
        if (++failures < MaxFailures) return;
        Clear(); tries = MaxTries;
        Plugin.Log("WeaponCore calls keep failing; live gun state is off for this world");
    }
}
