using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>
/// Your dragon, drawn without jumps. Between flying and swimming the game holds the dragon's skeleton differently
/// under the rider (pivoted for pitching in flight; tilted while flying, level on the water), and switches in one
/// frame: taking off, landing, diving and surfacing all made the dragon jump. Whenever its pose relative to the
/// rider's root jumps like that, it's drawn gliding from where it was shown to where it now is, over half a second
/// (only for rendering, like the wave riding: put back after each frame is drawn). This runs just before drawing,
/// and the rider is seated again on the eased saddle, as the game seats them.
/// Its animations switch as abruptly (the game snaps the wings out for flight in a hundredth of a second), so when
/// it goes between flying, swimming and diving every bone of the dragon also glides from the pose last shown to
/// what the new animation has it doing.
/// </summary>
internal static class Smooth
{
    private static float Duration => Mathf.Max(Settings.DragonGlide.Value, 0.001f);
    private const float JumpDistance = 0.2f, JumpAngle = 6f;

    private static bool have;
    private static Vector3 lastPos, shownPos, fromPos;
    private static Quaternion lastRot = Quaternion.identity, shownRot = Quaternion.identity, fromRot = Quaternion.identity;
    private static float start = -10, lastRootY;
    private static Vector3 lastRootPos, rootVel;
    private const float TeleportDistance = 8f;
    private static AvAvatarSubState lastSub;
    private static Vector3 shownWorld;
    private static Quaternion shownWorldRot = Quaternion.identity;
    private static Transform moved;
    private static Vector3 savedPos;
    private static Quaternion savedRot;

    private static float PoseDuration => Mathf.Max(Settings.AnimationBlend.Value, 0.001f);
    private static SanctuaryPet bonesOf;
    private static Transform skeleton, bodyBone;
    private static Animation statesOf;
    private static readonly List<AnimationState> states = new();
    private static float[] weights = new float[0];
    private static string fadeMode;
    private static float snapUntil;
    private static readonly List<Transform> bones = new();
    private static Quaternion[] shown = new Quaternion[0], from = new Quaternion[0], saved = new Quaternion[0];
    private static Vector3[] shownP = new Vector3[0], fromP = new Vector3[0], savedP = new Vector3[0];
    private static Quaternion[] shownBefore = new Quaternion[0];
    private static Vector3[] shownBeforeP = new Vector3[0], spin = new Vector3[0], drift = new Vector3[0];
    private static float shownDt;
    private const float CarryDecay = 10f;   // how fast the motion carried into a blend dies away (per second)
    // (a long frame, a hitch, doesn't carry it four frames on)
    private static float CarryStep => Mathf.Min(Time.deltaTime, 1f / 30f);
    private static Vector3 offset0, offsetVel0, turn0, turnVel0, shownWorldBefore;
    private static float shownWorldDt;
    // the dragon's glide, a critically damped spring settling in about the Dragon glide setting's time
    private static float Stiffness => 6f / Duration;
    private static Quaternion shownRotBefore = Quaternion.identity;
    private static float shownDtRel;
    private static bool haveShown, posed;
    private static float poseStart = -10;
    private static string lastMode;

    private static readonly AccessTools.FieldRef<SanctuaryPet, Transform> SeatBone =
        AccessTools.FieldRefAccess<SanctuaryPet, Transform>("mSeatBone");
    private static readonly AccessTools.FieldRef<SanctuaryPet, Transform> RiderBone =
        AccessTools.FieldRefAccess<SanctuaryPet, Transform>("mAvatarRootBone");
    private static readonly AccessTools.FieldRef<SanctuaryPet, Vector3> MountOffset =
        AccessTools.FieldRefAccess<SanctuaryPet, Vector3>("mAvatarMountOffset");

    /// <summary>
    /// Just before the main camera draws (after every late update: the game moves the dragon in several, some after
    /// its own), your dragon and you on it eased for this frame.
    /// </summary>
    internal static void BeforeRender()
    {
        SanctuaryPet __instance = SanctuaryManager.pCurPetInstance;
        if (__instance == null) return;
        try
        {
            if (moved != null) { moved.localPosition = savedPos; moved.localRotation = savedRot; }   // (not drawn)
            moved = null;
            posed = false;
            if (!Apply(__instance)) return;
            Transform seat = SeatBone(__instance), rider = RiderBone(__instance);
            if (seat != null && rider != null)
            {
                rider.position = seat.position + MountOffset(__instance);
                rider.rotation = seat.rotation;
            }
        }
        catch (System.Exception e) { Plugin.Log.LogError("smooth: " + e); }
    }

    /// <summary>The dragon's place and pose for this frame (true if it's eased).</summary>
    private static bool Apply(SanctuaryPet pet)
    {
        GameObject player = AvAvatar.pObject;
        AvAvatarController c = player != null ? player.GetComponent<AvAvatarController>() : null;
        if (c == null || pet == null || !c.pPlayerMounted || !pet.transform.IsChildOf(player.transform))
        {
            have = false;
            haveShown = false;
            return false;
        }
        if (bonesOf != pet) Collect(pet);
        // the skeleton's top, as drawn: the game raises the dragon for flight and lowers its skeleton by as much (a
        // pivot to pitch it about), so the dragon object itself jumps but what's seen only turns
        Transform root = player.transform, t = skeleton != null ? skeleton : pet.transform;
        Vector3 rp = root.InverseTransformPoint(t.position);
        Quaternion rr = Quaternion.Inverse(root.rotation) * t.rotation;
        // a respawn or teleport: show the new place at once, nothing glides or blends across it
        if (have && (root.position - lastRootPos).magnitude > TeleportDistance)
        {
            have = false;
            haveShown = false;
            start = -10;
            poseStart = -10;
            lastMode = null;
        }
        // (the rider's root jumping too: dropped to swimming depth on touching the water; only checked as the state
        // changes, since a fast dive moves it further than that every frame)
        AvAvatarSubState sub = AvAvatar.pSubState;
        // how the rider moves: not read across a change of state (it may jump then); on the water it stops going up
        // or down at once
        Vector3 rootVelBefore = rootVel;
        if (sub != lastSub)
        {
            if (sub == AvAvatarSubState.SWIMMING) rootVel.y = 0;
        }
        else if (have && Time.deltaTime > 0) rootVel = (root.position - lastRootPos) / Time.deltaTime;
        lastRootPos = root.position;
        bool rootJump = sub != lastSub && Mathf.Abs(root.position.y - lastRootY) > JumpDistance;
        lastSub = sub;
        // The game cross-fades its animations over half a second at these changes, holding the dragon up in its
        // flying pose a moment (it hangs above the water before settling); its new animation is started at once
        // instead, and the blend here (which carries on how each bone was moving) takes over.
        string mode = AvAvatar.pSubState + (DragonDive.Diving(c) ? " diving" : "");
        if (mode != fadeMode)
        {
            if (fadeMode != null) snapUntil = Time.time + 0.15f;
            fadeMode = mode;
        }
        Fades(pet, Time.time < snapUntil);
        // The body (the bone everything else hangs from, as the game animates it), root-relative: what has to move
        // on smoothly. The skeleton's top is moved so it lands where the glide wants it.
        Transform body = bodyBone != null ? bodyBone : t;
        Vector3 bp = root.InverseTransformPoint(body.position);
        Quaternion br = Quaternion.Inverse(root.rotation) * body.rotation;
        if (have && ((bp - lastPos).magnitude > JumpDistance || Quaternion.Angle(br, lastRot) > JumpAngle || rootJump))
        {
            // From what was on screen (mid-glide, if one was going), carried along with the rider; a drop of the
            // rider's own (to swimming depth) is taken in too. And moving as it was on screen: the difference dies
            // away like a damped spring, so a dragon coming down onto the water carries on down into it and settles,
            // instead of stopping dead above it.
            Vector3 from = shownPos;
            if (rootJump) from += root.InverseTransformVector(Vector3.up * (lastRootY - root.position.y));
            offset0 = from - bp;
            (shownRot * Quaternion.Inverse(br)).ToAngleAxis(out float a0, out Vector3 ax0);
            if (a0 > 180) a0 -= 360;
            turn0 = float.IsInfinity(ax0.x) || float.IsNaN(ax0.x) ? Vector3.zero : ax0 * a0;
            Vector3 worldVel = shownWorldDt > 0 ? (shownWorld - shownWorldBefore) / shownWorldDt : rootVelBefore;
            offsetVel0 = root.InverseTransformVector(worldVel - rootVel);
            (shownRot * Quaternion.Inverse(shownRotBefore)).ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180) angle -= 360;
            turnVel0 = shownDtRel > 0 && !float.IsInfinity(axis.x) && !float.IsNaN(axis.x) ? axis * (angle / shownDtRel) : Vector3.zero;
            // (the last frame shown is a frame behind: the glide starts a frame in)
            start = Time.time - Time.deltaTime;
        }
        lastPos = bp;
        lastRot = br;
        lastRootY = root.position.y;
        have = true;
        Pose(c, pet);   // (sets posed)

        shownRotBefore = shownRot;
        shownDtRel = Time.deltaTime;
        shownWorldBefore = shownWorld;
        shownWorldDt = Time.deltaTime;
        float w = Stiffness, e = Time.time - start;
        if (e < 0 || w * e > 10)
        {
            shownPos = bp;
            shownRot = br;
            shownWorld = body.position;
            return posed;
        }
        float f = Mathf.Exp(-w * e);
        Vector3 x = (offset0 + (offsetVel0 + w * offset0) * e) * f;
        Quaternion q = Turn((turn0 + (turnVel0 + w * turn0) * e) * f);
        shownPos = bp + x;
        shownRot = q * br;
        moved = t;
        savedPos = t.localPosition;
        savedRot = t.localRotation;
        // (the whole skeleton turned about the body and moved with it)
        t.SetPositionAndRotation(root.TransformPoint(shownPos + q * (rp - bp)), root.rotation * (q * rr));
        shownWorld = root.TransformPoint(shownPos);
        return true;
    }

    /// <summary>After rendering: the dragon back where the game has it.</summary>
    internal static void Restore()
    {
        if (moved != null) { moved.localPosition = savedPos; moved.localRotation = savedRot; }
        moved = null;
        if (posed)
            for (int i = 0; i < bones.Count; i++)
                if (bones[i] != null) { bones[i].localPosition = savedP[i]; bones[i].localRotation = saved[i]; }
        posed = false;
    }

    /// <summary>
    /// The dragon's skeleton: on a change between flying, swimming and diving, eased from what was shown. The pose it
    /// eases from keeps moving the way each bone was moving (a wing mid-flap carries on), slowing to a stop, so
    /// nothing halts for an instant as the blend starts.
    /// </summary>
    private static void Pose(AvAvatarController c, SanctuaryPet pet)
    {
        string mode = AvAvatar.pSubState + (DragonDive.Diving(c) ? " diving" : "");
        float dt = Time.deltaTime;
        if (haveShown && lastMode != null && mode != lastMode)
        {
            for (int i = 0; i < bones.Count; i++)   // (mid-blend, if one was going)
            {
                from[i] = shown[i];
                fromP[i] = shownP[i];
                (shown[i] * Quaternion.Inverse(shownBefore[i])).ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180) angle -= 360;
                spin[i] = shownDt > 0 && !float.IsInfinity(axis.x) ? axis * (angle / shownDt) : Vector3.zero;
                drift[i] = shownDt > 0 ? (shownP[i] - shownBeforeP[i]) / shownDt : Vector3.zero;
            }
            poseStart = Time.time;
        }
        lastMode = mode;
        float e = (Time.time - poseStart) / PoseDuration;
        float k = e >= 1 ? 1 : Mathf.SmoothStep(0, 1, e);
        float carry = Mathf.Exp(-CarryDecay * CarryStep);
        for (int i = 0; i < bones.Count; i++)
        {
            Transform b = bones[i];
            if (b == null) continue;
            Vector3 lp = b.localPosition;
            Quaternion lr = b.localRotation;
            if (k < 1)
            {
                {   // the pose blended from, still moving (from the first frame: the last one shown is behind it)
                    float w = spin[i].magnitude;
                    if (w > 0.01f) from[i] = Quaternion.AngleAxis(w * CarryStep, spin[i] / w) * from[i];
                    fromP[i] += drift[i] * CarryStep;
                    spin[i] *= carry;
                    drift[i] *= carry;
                }
                saved[i] = lr;
                savedP[i] = lp;
                lr = Quaternion.Slerp(from[i], lr, k);
                lp = Vector3.Lerp(fromP[i], lp, k);
                b.localPosition = lp;
                b.localRotation = lr;
            }
            shownBefore[i] = shown[i];
            shownBeforeP[i] = shownP[i];
            shown[i] = lr;
            shownP[i] = lp;
        }
        shownDt = haveShown ? dt : 0;
        posed = k < 1;
        haveShown = true;
    }

    /// <summary>The dragon's own bones: the ones its meshes (body, saddle) are skinned to.</summary>
    /// <summary>Keeps up with the dragon's animation weights; <paramref name="snap"/>: one fading in plays at once.</summary>
    private static void Fades(SanctuaryPet pet, bool snap)
    {
        Animation anim = pet.animation;
        if (anim == null) return;
        if (statesOf != anim)
        {
            statesOf = anim;
            states.Clear();
            foreach (AnimationState a in anim) states.Add(a);
            weights = new float[states.Count];
        }
        for (int i = 0; i < states.Count; i++)
        {
            AnimationState a = states[i];
            if (a == null) continue;
            float w = a.enabled ? a.weight : 0;
            if (snap && a.layer == 0 && w > weights[i] + 0.001f && w < 0.999f)
            {
                anim.Play(a.name);   // (stops the rest of its layer)
                snapUntil = 0;
                snap = false;
            }
            weights[i] = w;
        }
    }

    private static Quaternion Turn(Vector3 r)
    {
        float a = r.magnitude;
        return a > 0.001f ? Quaternion.AngleAxis(a, r / a) : Quaternion.identity;
    }

    private static void Collect(SanctuaryPet pet)
    {
        bonesOf = pet;
        bones.Clear();
        var seen = new HashSet<Transform>();
        foreach (SkinnedMeshRenderer r in pet.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (Transform b in r.bones)
                if (b != null && seen.Add(b)) bones.Add(b);
        // the top of the skeleton: the bones' ancestor right under the dragon object
        skeleton = null;
        if (bones.Count > 0)
            for (Transform a = bones[0]; a != null && a != pet.transform; a = a.parent)
                if (a.parent == pet.transform) skeleton = a;
        bones.Remove(skeleton);
        // the body: the bone right under the top (moved with the skeleton, not blended on its own)
        bodyBone = null;
        foreach (Transform b in bones) if (b.parent == skeleton) { bodyBone = b; break; }
        bones.Remove(bodyBone);
        int n = bones.Count;
        shown = new Quaternion[n]; from = new Quaternion[n]; saved = new Quaternion[n]; shownBefore = new Quaternion[n];
        shownP = new Vector3[n]; fromP = new Vector3[n]; savedP = new Vector3[n]; shownBeforeP = new Vector3[n];
        spin = new Vector3[n]; drift = new Vector3[n];
        haveShown = false;
        lastMode = null;
    }
}
