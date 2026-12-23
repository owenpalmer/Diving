using System;
using HarmonyLib;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>
/// The game's camera (CaAvatarCam) around diving:
/// <list type="bullet">
/// <item>Under water it aims at the swimmer's body (0.3 m up), not 1.8 m over their head (the aim point the game sets
/// from the character's height, shared with walking, eased between the two). Your orbit and zoom stay as they were.</item>
/// <item>Going under or coming up, it glides from where it was to where the game wants it (the game's camera
/// follows its target instantly).</item>
/// <item>It stays wherever your orbit and zoom put it, above the water or below: the game's hard clamp holding the
/// underwater camera under the surface is off, and a diving dragon's camera keeps the orbit and zoom it had (with
/// "Camera through the surface" off, both are held just under the waves instead).</item>
/// <item>Above water, the water's trigger isn't a wall: orbit low and the camera goes under (real colliders, the
/// seabed included, still are).</item>
/// </list>
/// </summary>
internal static class CameraRig
{
    private const float UnderAim = 0.3f;
    private const float CeilingMargin = 0.45f;
    private static float GlideRate => Settings.CameraGlide.Value;
    private static float GlideGrowth => 2.5f * Settings.CameraGlide.Value;
    private const float AimRate = 4f;

    private static readonly AccessTools.FieldRef<CaAvatarCam, CaAvatarCam.CamInterpData[]> Layers =
        AccessTools.FieldRefAccess<CaAvatarCam, CaAvatarCam.CamInterpData[]>("mCamData");
    private static readonly AccessTools.FieldRef<CaAvatarCam, CaAvatarCam.CameraLayer> Layer =
        AccessTools.FieldRefAccess<CaAvatarCam, CaAvatarCam.CameraLayer>("mCurLayer");
    private static readonly AccessTools.FieldRef<CaAvatarCam, Vector3> LookAt =
        AccessTools.FieldRefAccess<CaAvatarCam, Vector3>("mDampLookAt");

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
    // the orbit and zoom in use (the current camera layer's), carried across the game's switches
    private static int lastLayer = -1;
    private static Vector3 lastOffset;
    private static bool haveOffset;
    private static bool IsOwnLayer(int l) => l == (int)CaAvatarCam.CameraLayer.LAYER_AVATAR || l == (int)CaAvatarCam.CameraLayer.LAYER_FLYING;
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
            CaAvatarCam.CamInterpData[] layers = Layers(__instance);
            int l = (int)Layer(__instance);
            if (layers == null || l < 0 || l >= layers.Length) return;
            ref CaAvatarCam.CamInterpData d = ref layers[l];
            // The game keeps one orbit and zoom for flying and another for everything else, and switches between
            // them on taking off, landing, diving and coming up (taking off even overwrites the flying one): the
            // one you were using carries on instead.
            if (l != lastLayer && haveOffset && IsOwnLayer(l) && IsOwnLayer(lastLayer)) d.offset = lastOffset;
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

            // The game holds the underwater camera under the surface: off, so it stays wherever your orbit and zoom
            // put it, above the water or below (with the setting off: just under the waves).
            if (diving)
            {
                Vector3 p = __instance.transform.position;
                Dive.Zone._CameraDistanceFromSurface = Settings.CameraThroughSurface.Value
                    ? -100000f
                    : Mathf.Max(0.1f, CeilingMargin - Sea.Height(p.x, p.z));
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
        // On a diving dragon the game's flying camera knows nothing of water: it stays where your orbit and zoom put
        // it; with the setting off, held under the waves, as the swimmer's is.
        if (dragon && !Settings.CameraThroughSurface.Value)
        {
            Vector3 p = t.position;
            float ceiling = DragonDive.Top + Sea.Height(p.x, p.z) - CeilingMargin;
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
        {
            CaAvatarCam.CamInterpData[] layers = Layers(__instance);
            int l = (int)Layer(__instance);
            if (layers != null && l >= 0 && l < layers.Length)
            {
                lastLayer = l;
                lastOffset = layers[l].offset;
                haveOffset = true;
            }
        }
        Vector3 shownAt = t.position;
        if (haveGlide && Time.deltaTime > 0) glideVelocity = (shownAt - glidePos) / Time.deltaTime;
        glidePos = shownAt;
        glideRot = t.rotation;
        haveGlide = true;
    }

    private static Transform pitchBone;   // the flying camera's, set aside while the dragon dives
    private static int pitchLayer = -1;

    /// <summary>
    /// A diving dragon's camera: the flying camera pulls its elevation towards the dragon's pitch all the time, which
    /// also pulls back any orbit; under water it stays where you put it, as the swimmer's camera does.
    /// </summary>
    private static void DragonCamera(CaAvatarCam.CamInterpData[] layers, int l, bool dragon)
    {
        if (dragon && pitchLayer < 0)
        {
            pitchLayer = l;
            pitchBone = layers[l].pitchBone;   // (none if the flight started under water)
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

    /// <summary>Undo: the game's camera parameters and aim point back.</summary>
    internal static void Restore()
    {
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
        haveOffset = false;
        lastLayer = -1;
    }
}
