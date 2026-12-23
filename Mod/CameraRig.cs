using System;
using HarmonyLib;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>
/// The game's camera (CaAvatarCam) around diving:
/// <list type="bullet">
/// <item>Under water it sits low behind the swimmer (3° up, 5 m back) and aims at their body (0.3 m up), not 1.8 m
/// over their head (the aim point the game sets from the character's height, shared with walking, eased between the two).</item>
/// <item>Going under or coming up, it glides from where it was to where the game wants it (the game's camera
/// follows its target instantly, and holds itself under the surface with a hard clamp).</item>
/// <item>Under water, its ceiling follows the waves: always 0.45 m under the moving surface (a fixed depth put it
/// inside the waves, where neither the surface nor the murk shows). Orbiting it up lifts that ceiling away, so it
/// comes up through the surface.</item>
/// <item>Above water, the water's trigger isn't a wall: orbit low and the camera goes under (real colliders, the
/// seabed included, still are).</item>
/// </list>
/// </summary>
internal static class CameraRig
{
    private static float UnderElevation => Settings.CameraHeight.Value;
    private static float UnderDistance => Settings.CameraDistance.Value;
    private const float UnderFocus = 0.2f, UnderAim = 0.3f;
    private const float CeilingMargin = 0.45f, LiftFrom = 5f, LiftOver = 12f;
    private static float GlideRate => Settings.CameraGlide.Value;
    private static float GlideGrowth => 2.5f * Settings.CameraGlide.Value;
    private const float AimRate = 4f;

    private static readonly AccessTools.FieldRef<CaAvatarCam, CaAvatarCam.CamInterpData[]> Layers =
        AccessTools.FieldRefAccess<CaAvatarCam, CaAvatarCam.CamInterpData[]>("mCamData");
    private static readonly AccessTools.FieldRef<CaAvatarCam, CaAvatarCam.CameraLayer> Layer =
        AccessTools.FieldRefAccess<CaAvatarCam, CaAvatarCam.CameraLayer>("mCurLayer");
    private static readonly AccessTools.FieldRef<CaAvatarCam, Vector3> LookAt =
        AccessTools.FieldRefAccess<CaAvatarCam, Vector3>("mDampLookAt");
    private static readonly AccessTools.FieldRef<AvAvatarController, AvAvatarStateData[]> ModifiedStates =
        AccessTools.FieldRefAccess<AvAvatarController, AvAvatarStateData[]>("mModifiedStateData");

    // the underwater camera parameters we changed, and the game's
    private static AvAvatarController tuned;
    private static Vector3 tunedPolar;
    private static Vector3 gamePolar = new(0, 30, -5);
    private static float gameFocus = 1;
    // aim point easing
    private static float normalAim = -1;
    private static bool aiming;
    // glide
    private static Vector3 glidePos;
    private static Quaternion glideRot;
    private static bool haveGlide;
    private static float glideStart = -1;
    private static bool glideFresh;
    private static Vector3 glideOffset, glideVelocity, lastTarget;
    private const float TeleportDistance = 8f;
    private static Quaternion glideTurn = Quaternion.identity;
    private static AvAvatarSubState lastSub;
    private static bool lastDragon;

    internal static void Patch(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(CaAvatarCam), "LateUpdate"),
            prefix: new HarmonyMethod(typeof(CameraRig), nameof(Before)),
            postfix: new HarmonyMethod(typeof(CameraRig), nameof(After)));
        h.Patch(AccessTools.Method(typeof(CaAvatarCam), "CollisionCheck"),
            prefix: new HarmonyMethod(typeof(CameraRig), nameof(Collide)));
    }

    private static void Before(CaAvatarCam __instance)
    {
        try
        {
            GameObject player = AvAvatar.pObject;
            AvAvatarController c = player != null ? player.GetComponent<AvAvatarController>() : null;
            if (c == null) return;
            if (c != tuned || tunedPolar != new Vector3(0, UnderElevation, -UnderDistance)) Tune(c);   // (or settings changed)
            CaAvatarCam.CamInterpData[] layers = Layers(__instance);
            int l = (int)Layer(__instance);
            if (layers == null || l < 0 || l >= layers.Length) return;
            ref CaAvatarCam.CamInterpData d = ref layers[l];
            bool diving = Dive.Diving(c);
            DragonCamera(layers, l, DragonDive.Diving(c));

            // the aim point: low on the swimmer's body under water, the game's own otherwise
            if (diving && !aiming) { aiming = true; if (normalAim < 0) normalAim = d.lookAtHeight; }
            if (aiming)
            {
                float target = diving ? UnderAim : normalAim;
                float next = Mathf.Lerp(d.lookAtHeight, target, 1 - Mathf.Exp(-AimRate * Time.deltaTime));
                if (!diving && Mathf.Abs(next - target) < 0.01f) { next = target; aiming = false; normalAim = -1; }
                d.lookAtHeight = next;
            }

            // the ceiling: just under the waves, lifting away as the camera is orbited up
            if (diving)
            {
                Vector3 p = __instance.transform.position;
                float wave = Sea.Height(p.x, p.z);
                float lift = 0;
                if (Settings.CameraThroughSurface.Value)
                    lift = Mathf.Clamp01((d.offset.y - UnderElevation - LiftFrom) / LiftOver);
                Dive.Zone._CameraDistanceFromSurface = Mathf.Max(0.1f, CeilingMargin - wave) - lift * lift * 30f;
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogError("camera: " + e);
        }
    }

    /// <summary>After the game placed the camera: glide it there after going under or coming up.</summary>
    private static void After(CaAvatarCam __instance)
    {
        Transform t = __instance.transform;
        AvAvatarSubState sub = AvAvatar.pSubState;
        GameObject player = AvAvatar.pObject;
        AvAvatarController c = player != null ? player.GetComponent<AvAvatarController>() : null;
        bool dragon = DragonDive.Diving(c);
        // (and a dragon taking off from the water or landing on it: the game's flying camera sits higher and further)
        bool swimFly = c != null && c.pPlayerMounted && sub != lastSub
            && (sub == AvAvatarSubState.FLYING || lastSub == AvAvatarSubState.FLYING)
            && (sub == AvAvatarSubState.SWIMMING || lastSub == AvAvatarSubState.SWIMMING);
        if (haveGlide && ((sub != lastSub && (sub == AvAvatarSubState.UWSWIMMING || lastSub == AvAvatarSubState.UWSWIMMING)) || dragon != lastDragon || swimFly))
        {
            glideStart = Time.time;
            glideFresh = true;
        }
        lastSub = sub;
        lastDragon = dragon;
        // On a diving dragon the game's flying camera knows nothing of water: held under the waves, as the
        // swimmer's is (orbiting it up lifts it out).
        if (dragon)
        {
            CaAvatarCam.CamInterpData[] layers = Layers(__instance);
            int l = (int)Layer(__instance);
            float lift = 0;
            if (Settings.CameraThroughSurface.Value && layers != null && l >= 0 && l < layers.Length)
            {
                // orbited up from where it started under water (it no longer follows the dragon's pitch there)
                lift = Mathf.Clamp01((Mathf.DeltaAngle(DragonElevation, layers[l].offset.y) - LiftFrom) / LiftOver);
            }
            Vector3 p = t.position;
            float ceiling = DragonDive.Top + Sea.Height(p.x, p.z) - CeilingMargin + lift * lift * 30f;
            if (p.y > ceiling)
            {
                // moved down, and turned to look at the dragon again (the game aimed it from where it was)
                t.position = new Vector3(p.x, ceiling, p.z);
                t.LookAt(LookAt(__instance), Vector3.up);
            }
        }
        if (haveGlide && glideStart >= 0)
        {
            if (glideFresh)
            {
                glideOffset = glidePos + glideVelocity * Time.deltaTime - t.position;
                glideTurn = glideRot * Quaternion.Inverse(t.rotation);
                glideFresh = false;
            }
            // (a respawn or teleport: cut straight there, never glide across the map)
            if (glideOffset.magnitude > TeleportDistance || (t.position - lastTarget).magnitude > TeleportDistance)
                glideStart = -1;
            else
            {
                float e = Time.time - glideStart;
                float f = 1 - Mathf.Exp(-(GlideRate + GlideGrowth * e * e) * Time.deltaTime);
                glideOffset = Vector3.Lerp(glideOffset, Vector3.zero, f);
                glideTurn = Quaternion.Slerp(glideTurn, Quaternion.identity, f);
                if (glideOffset.sqrMagnitude < 0.0004f && Quaternion.Angle(glideTurn, Quaternion.identity) < 0.2f) glideStart = -1;
                lastTarget = t.position;
                t.SetPositionAndRotation(t.position + glideOffset, glideTurn * t.rotation);
            }
        }
        if (glideStart < 0) lastTarget = t.position;
        glideFresh = false;
        Vector3 shownAt = t.position;
        if (haveGlide && Time.deltaTime > 0) glideVelocity = (shownAt - glidePos) / Time.deltaTime;
        glidePos = shownAt;
        glideRot = t.rotation;
        haveGlide = true;
    }

    private static float DragonElevation => Settings.DragonCameraHeight.Value;
    private static Transform pitchBone;   // the flying camera's, set aside while the dragon dives
    private static int pitchLayer = -1;

    /// <summary>
    /// A diving dragon's camera: the flying camera pulls its elevation towards the dragon's pitch all the time, which
    /// also pulls back any orbit; under water it stays where you put it (starting low behind the dragon), as the
    /// swimmer's camera does, so orbiting up can take it out of the water.
    /// </summary>
    private static void DragonCamera(CaAvatarCam.CamInterpData[] layers, int l, bool dragon)
    {
        if (dragon && pitchLayer < 0)
        {
            pitchLayer = l;
            pitchBone = layers[l].pitchBone;   // (none if the flight started under water)
            layers[l].offset.y = DragonElevation;
        }
        if (dragon && pitchLayer == l) layers[l].pitchBone = null;   // (the game may set it again mid-dive)
        else if (!dragon && pitchLayer >= 0)
        {
            if (pitchLayer < layers.Length && layers[pitchLayer].pitchBone == null && pitchBone != null)
                layers[pitchLayer].pitchBone = pitchBone;
            pitchLayer = -1;
            pitchBone = null;
        }
    }

    private static int collisionMask;

    /// <summary>The game's camera collision, with the water's trigger no longer a wall (when the setting is on).</summary>
    private static bool Collide(CaAvatarCam __instance, Vector3 start, ref Vector3 end, ref bool __result)
    {
        if (!Settings.CameraThroughSurface.Value || __instance._IgnoreCollision) return true;
        if (collisionMask == 0)
        {
            int ignore = 0;
            foreach (string n in new[] { "Avatar", "MMOAvatar", "Collectibles", "Ignore Raycast", "IgnoreGroundRay", "DraggedObject", "Marker", "Furniture", "2DNGUI", "3DNGUI" })
            {
                int l = LayerMask.NameToLayer(n);
                if (l >= 0) ignore |= 1 << l;
            }
            collisionMask = ~ignore;
        }
        Vector3 dir = (end - start).normalized;
        __result = false;
        if (Physics.SphereCast(start, __instance._CollisionRadius, dir, out RaycastHit hit, (end - start).magnitude, collisionMask, QueryTriggerInteraction.Ignore))
        {
            end = start + dir * hit.distance;
            __result = true;
        }
        return false;
    }

    /// <summary>The underwater camera: low behind the swimmer.</summary>
    private static void Tune(AvAvatarController c)
    {
        Untune();
        tuned = c;
        foreach (AvAvatarStateData s in States(c))
        {
            if (s._State != AvAvatarSubState.UWSWIMMING) continue;
            AvAvatarCamParams p = s._AvatarCameraParams;
            // (an earlier build may have tuned it already: then keep the game's known defaults)
            if (p._FocusHeight != UnderFocus) { gamePolar = p._Polar; gameFocus = p._FocusHeight; }
            p._Polar = tunedPolar = new Vector3(0, UnderElevation, -UnderDistance);
            p._FocusHeight = UnderFocus;
        }
    }

    private static void Untune()
    {
        if (tuned != null)
            foreach (AvAvatarStateData s in States(tuned))
                if (s._State == AvAvatarSubState.UWSWIMMING)
                {
                    s._AvatarCameraParams._Polar = gamePolar;
                    s._AvatarCameraParams._FocusHeight = gameFocus;
                }
        tuned = null;
    }

    private static System.Collections.Generic.IEnumerable<AvAvatarStateData> States(AvAvatarController c)
    {
        if (c._StateData != null) foreach (AvAvatarStateData s in c._StateData) if (s?._AvatarCameraParams != null) yield return s;
        AvAvatarStateData[] modified = ModifiedStates(c);
        if (modified != null) foreach (AvAvatarStateData s in modified) if (s?._AvatarCameraParams != null) yield return s;
    }

    /// <summary>Undo: the game's camera parameters and aim point back.</summary>
    internal static void Restore()
    {
        Untune();
        if (pitchLayer >= 0 && AvAvatar.pAvatarCam != null)
        {
            CaAvatarCam cam = AvAvatar.pAvatarCam.GetComponent<CaAvatarCam>();
            CaAvatarCam.CamInterpData[] layers = cam != null ? Layers(cam) : null;
            if (layers != null) DragonCamera(layers, pitchLayer, false);
        }
        pitchLayer = -1;
        if (aiming && normalAim > 0 && AvAvatar.pAvatarCam != null)
        {
            CaAvatarCam cam = AvAvatar.pAvatarCam.GetComponent<CaAvatarCam>();
            CaAvatarCam.CamInterpData[] layers = cam != null ? Layers(cam) : null;
            int l = cam != null ? (int)Layer(cam) : -1;
            if (layers != null && l >= 0 && l < layers.Length) layers[l].lookAtHeight = normalAim;
        }
        aiming = false;
        normalAim = -1;
        glideStart = -1;
        haveGlide = false;
    }
}
