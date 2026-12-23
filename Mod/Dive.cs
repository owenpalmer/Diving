using System;
using HarmonyLib;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>
/// Diving into the game's own underwater swimming (its UWSWIMMING sub-state, which Underwater Vanaheim uses: the
/// swim animation, bubbles, a camera kept under the surface, and other players see you swim). That state needs an
/// underwater zone (<see cref="UWSwimmingZone"/>): ours is a stand-in, an inactive object that's never touched by
/// the physics; its Enter/Exit (which hide your dragon and teleport you) and its air meter do nothing, so there's no
/// drowning. Its top is the water's surface, set at each dive.
/// <para>S or ↓ while swimming at the surface (on foot) dives: no swimming backwards at the surface. You go in
/// tipped down a little, with a small push. Holding W (nose up) at the top for a moment brings you back up.</para>
/// </summary>
internal static class Dive
{
    private static float DiveAngle => Settings.SwimDiveAngle.Value;
    private static float DiveSpeed => Settings.SwimDiveSpeed.Value;
    private static float SurfaceHold => Settings.SurfaceHold.Value;

    private static UWSwimmingZone zone;
    private static GameObject water;       // the game's water trigger the dive started in
    private static float upTime;
    private static float surfacedAt = -10, surfacedPitch;   // the body eases upright after coming up
    private static float UprightTime => Mathf.Max(Settings.LevelOut.Value, 0.001f);

    private static readonly AccessTools.FieldRef<AvAvatarController, GameObject> WaterObject =
        AccessTools.FieldRefAccess<AvAvatarController, GameObject>("mWaterObject");
    private static readonly AccessTools.FieldRef<AvAvatarController, float> SwimPitch =
        AccessTools.FieldRefAccess<AvAvatarController, float>("mUWSwimmingPitch");
    private static readonly AccessTools.FieldRef<AvAvatarController, float> SwimSpeed =
        AccessTools.FieldRefAccess<AvAvatarController, float>("mUWSwimmingSpeed");
    private static readonly AccessTools.FieldRef<AvAvatarController, float> CurSpeed =
        AccessTools.FieldRefAccess<AvAvatarController, float>("mCurSpeed");
    private static readonly AccessTools.FieldRef<AvAvatarController, Vector3> Velocity =
        AccessTools.FieldRefAccess<AvAvatarController, Vector3>("mVelocity");
    private static readonly Func<AvAvatarController, float> VerticalInput =
        AccessTools.MethodDelegate<Func<AvAvatarController, float>>(AccessTools.Method(typeof(AvAvatarController), "GetVerticalFromInput"));

    /// <summary>Ours, while the player is diving in it.</summary>
    internal static UWSwimmingZone Zone => zone;

    internal static bool Diving(AvAvatarController c) =>
        c != null && zone != null && AvAvatar.pSubState == AvAvatarSubState.UWSWIMMING && c.pUWSwimZone == zone;

    internal static void Patch(Harmony h)
    {
        foreach (string n in new[] { "Enter", "Exit" })
            h.Patch(AccessTools.Method(typeof(UWSwimmingZone), n), prefix: new HarmonyMethod(typeof(Dive), nameof(NotOurZone)));
        foreach (string n in new[] { "UpdateMeter", "SetVisibility", "AttachToToolbar", "SetMeter" })
            h.Patch(AccessTools.Method(typeof(UiUWSwimAirMeter), n), prefix: new HarmonyMethod(typeof(Dive), nameof(NotOurMeter)));
        h.Patch(AccessTools.Method(typeof(AvAvatarController), nameof(AvAvatarController.DoUpdate)),
            postfix: new HarmonyMethod(typeof(Dive), nameof(AfterUpdate)));
    }

    private static bool NotOurZone(UWSwimmingZone __instance) => zone == null || __instance != zone;

    private static bool NotOurMeter(UiUWSwimAirMeter __instance) => zone == null || __instance != zone._AirMeter;

    private static void MakeZone()
    {
        var go = new GameObject("Diving zone");
        go.SetActive(false);                    // no Awake/Start, no physics: only the game's code reads it
        UnityEngine.Object.DontDestroyOnLoad(go);
        zone = go.AddComponent<UWSwimmingZone>();
        zone._CSMTriggerHeight = 0;
        zone._CameraDistanceFromSurface = 0.45f;   // CameraRig moves it with the waves
        zone._AirMeter = go.AddComponent<UiUWSwimAirMeter>();
    }

    /// <summary>After the player's own update: dive, surface, or rescue a diver whose zone or water is gone.</summary>
    private static void AfterUpdate(AvAvatarController __instance)
    {
        AvAvatarController c = __instance;
        try
        {
            if (!AvAvatar.IsCurrentPlayer(c.gameObject) || c.pPlayerMounted) return;
            AvAvatarSubState sub = AvAvatar.pSubState;
            if (sub == AvAvatarSubState.SWIMMING)
            {
                if (Settings.Swimming.Value && Typing() == false &&
                    (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)))
                    Begin(c);
            }
            else if (sub == AvAvatarSubState.UWSWIMMING && c.pUWSwimZone is object && !c.pUWSwimZone)
            {
                Surface(c, false);   // a destroyed zone (ours or the game's): don't leave them swimming in the air
            }
            else if (Diving(c))
            {
                float top = zone._TopYPosition, ceiling = top - zone._AvatarDistanceFromSurface;
                float y = c.transform.position.y;
                // The game only stops steering up at the top: a swimmer still angled up keeps rising, out of the
                // water. Reaching the top angled up surfaces, as does holding W (nose up) there for a moment, and
                // anyone above the top is put back on the surface.
                bool atTop = y >= ceiling - 0.1f;
                upTime = atTop && VerticalInput(c) > 0 ? upTime + Time.deltaTime : 0;
                if (upTime > SurfaceHold || (atTop && SwimPitch(c) < -0.5f / 360f) || y > ceiling + 0.1f) Surface(c, true);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogError("diving: " + e);
        }
    }

    /// <summary>
    /// Just before the main camera renders (the game's own updates set the body's tilt upright every frame): a
    /// swimmer who just came up turns upright from the angle they came up at, over half a second.
    /// </summary>
    internal static void EaseUpright()
    {
        float e = (Time.time - surfacedAt) / UprightTime;
        if (e >= 1 || AvAvatar.pSubState != AvAvatarSubState.SWIMMING) return;
        GameObject player = AvAvatar.pObject;
        AvAvatarController c = player != null ? player.GetComponent<AvAvatarController>() : null;
        if (c == null || c._MainRoot == null) return;
        // the game's own rotation of the root this frame: whatever's there, unless it's still what we set
        Quaternion now = c._MainRoot.localRotation;
        if (!easing || Quaternion.Angle(now, easedSet) > 0.01f) easedBase = now;
        Quaternion tilt = Quaternion.Euler(Mathf.LerpAngle(surfacedPitch, 0, Mathf.SmoothStep(0, 1, e)), 0, 0);
        easedSet = tilt * easedBase;
        easing = true;
        c._MainRoot.localRotation = easedSet;
        if (Time.time - surfacedAt + Time.deltaTime >= UprightTime) { c._MainRoot.localRotation = easedBase; easing = false; }
    }

    private static Quaternion easedBase = Quaternion.identity, easedSet = Quaternion.identity;
    private static bool easing;

    private static bool Typing() => UICamera.inputHasFocus || !AvAvatar.pInputEnabled;

    private static void Begin(AvAvatarController c)
    {
        water = WaterObject(c);
        Collider col = water != null ? water.GetComponent<Collider>() : null;
        if (water == null) return;
        if (zone == null) MakeZone();
        float top = col != null ? col.bounds.max.y : water.transform.position.y;
        zone._TopYPosition = top;
        // the swimmer starts exactly where the game floats them (no jump), and can't rise above that
        zone._AvatarDistanceFromSurface = Mathf.Max(0.2f, top - c.transform.position.y);
        c.pUWSwimZone = zone;
        AvAvatar.pSubState = AvAvatarSubState.UWSWIMMING;
        c.StopUWSwimmingImmediate();            // no boost left over from the last dive
        SwimPitch(c) = DiveAngle / 360f;
        SwimSpeed(c) = DiveSpeed;
        upTime = 0;
        Splash.Play(0.45f);
    }

    /// <summary>Back to the game's surface swimming (or walking, if <paramref name="atSurface"/> is false).</summary>
    internal static void Surface(AvAvatarController c, bool atSurface, bool sound = true)
    {
        upTime = 0;
        if (c == null) return;
        if (sound && atSurface) Splash.Play(0.35f);
        float top = zone != null ? zone._TopYPosition : c.transform.position.y;
        // the speed along the surface they come up with (the pitch is nose-down positive, a turn of 1 = 360°)
        float glide = SwimSpeed(c) * Mathf.Cos(SwimPitch(c) * 2 * Mathf.PI);
        c.StopUWSwimmingImmediate();
        c.pUWSwimZone = null;
        surfacedPitch = c._MainRoot != null ? c._MainRoot.localEulerAngles.x : 0;
        surfacedAt = atSurface ? Time.time : -10;
        easing = false;
        AvAvatar.pState = atSurface ? AvAvatarState.MOVING : AvAvatarState.IDLE;
        AvAvatar.pSubState = atSurface ? AvAvatarSubState.SWIMMING : AvAvatarSubState.NORMAL;
        if (!atSurface)   // (at the surface the body eases upright: AfterUpdate)
        {
            if (c._MainRoot != null) c._MainRoot.localEulerAngles = Vector3.zero;
            if (c._FlyingBone != null) c._FlyingBone.localEulerAngles = Vector3.zero;
        }
        if (atSurface)
        {
            // The game's surface swimming needs its water object (forgotten during the dive): without it, it drops
            // the swimmer to walking, they fall (the fall looks like a jump) and splash back in. Left at their
            // height, the game floats them up to its own swimming depth gently; only someone above the water is
            // put back at the surface.
            WaterObject(c) = water != null ? water : WaterObject(c);
            Vector3 p = c.transform.position;
            float floatY = top - zone._AvatarDistanceFromSurface;
            if (p.y > floatY) c.transform.position = new Vector3(p.x, floatY, p.z);
            Bobbing.EaseIn();
            // Swimming on at the speed they came up with: the game's surface swim slows it down by itself (or
            // keeps it with W held), and the stroke starts at once, not after a moment of the standing idle the
            // animator passes through on its way from the underwater swim.
            CurSpeed(c) = Mathf.Max(glide, 0);
            Vector3 f = c.transform.forward;
            f.y = 0;
            f = f.normalized * CurSpeed(c);
            Velocity(c) = new Vector3(f.x, 0, f.z);
            Animator anim = c._MainRoot != null ? c._MainRoot.GetComponent<Animator>() : null;
            if (anim != null && anim.HasState(0, SwimState)) anim.CrossFadeInFixedTime(SwimState, 0.3f, 0);
        }
    }

    private static readonly int SwimState = Animator.StringToHash("Swim");

    /// <summary>Undo: a diver back to the surface, the zone gone.</summary>
    internal static void Remove()
    {
        GameObject player = AvAvatar.pObject;
        AvAvatarController c = player != null ? player.GetComponent<AvAvatarController>() : null;
        if (Diving(c)) Surface(c, true, sound: false);
        if (c != null && Time.time - surfacedAt < UprightTime)   // no easing after this: upright now
        {
            if (c._MainRoot != null) c._MainRoot.localEulerAngles = Vector3.zero;
            if (c._FlyingBone != null) c._FlyingBone.localEulerAngles = Vector3.zero;
        }
        surfacedAt = -10;
        if (zone != null) UnityEngine.Object.Destroy(zone.gameObject);
        zone = null;
        // and any zone an earlier build left behind
        foreach (UWSwimmingZone z in Resources.FindObjectsOfTypeAll<UWSwimmingZone>())
            if (z != null && z.gameObject.name == "Diving zone") UnityEngine.Object.Destroy(z.gameObject);
    }
}
