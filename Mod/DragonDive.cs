using System;
using HarmonyLib;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>
/// Diving on your dragon: under water it flies, with the game's own flight (its pitch and roll steering, the rider's
/// pose, the dragon's flying animation, and other players see it), slowed to a swim and kept under the surface.
/// <list type="bullet">
/// <item>S or ↓ while swimming on your dragon at the surface dives, tipped down a little, as on foot.</item>
/// <item>Flying into the sea fast and steep plunges in (slower or shallower still skims, as the game does).</item>
/// <item>Back at the surface it swims on, at the speed it came up with; coming up fast and steep, it bursts out of
/// the water flying.</item>
/// </list>
/// What makes the game skim instead is its water trigger (<c>CheckForSubStateChange</c>): it's skipped for the sea
/// while diving.
/// </summary>
internal static class DragonDive
{
    private static float DiveAngle => Settings.DragonDiveAngle.Value;
    private static float DiveSpeed => Settings.DragonDiveSpeed.Value;
    // Under water: the top speed, and the drag that brings anything faster (a plunge from the air at 16 m/s) down
    // to it: a fifth of a second to lose most of the difference, so it feels like a ton of water.
    private static float SwimMax => Settings.DragonSwimSpeed.Value;
    private static float Drag => Settings.WaterDrag.Value;
    private static float SurfaceDrag => Settings.LandingGlide.Value;   // seconds for extra speed on the water to fade to about a third
    private const float FloatDepth = 0.38f;   // where the game floats a swimming dragon's rider, under the surface
    // Space under water: a burst up to this speed, the only way to come out of the water flying
    private static float BoostMax => Mathf.Max(Settings.BoostSpeed.Value, SwimMax);
    private static float BoostAccel => Settings.BoostAccel.Value;
    private static float SteepAngle => Settings.PlungeAngle.Value;
    private static float BreachSpeed => Settings.BurstSpeed.Value;
    private static float BreachAngle => Settings.BurstAngle.Value;
    private const float MinDepth = 2.5f;

    private static bool diving;
    private static AvAvatarSubState lastSub;
    private static float tookOff = -10;           // when the dragon last took off from the water
    private static float TakeOffGrace => Settings.TakeOffGrace.Value;
    private static GameObject water;
    private static float top;

    private static readonly AccessTools.FieldRef<AvAvatarController, GameObject> WaterObject =
        AccessTools.FieldRefAccess<AvAvatarController, GameObject>("mWaterObject");
    private static readonly AccessTools.FieldRef<AvAvatarController, float> Pitch =
        AccessTools.FieldRefAccess<AvAvatarController, float>("mPitch");
    private static readonly AccessTools.FieldRef<AvAvatarController, float> Roll =
        AccessTools.FieldRefAccess<AvAvatarController, float>("mRoll");
    private static readonly AccessTools.FieldRef<AvAvatarController, float> FlightSpeed =
        AccessTools.FieldRefAccess<AvAvatarController, float>("mFlightSpeed");
    private static readonly AccessTools.FieldRef<AvAvatarController, float> CurSpeed =
        AccessTools.FieldRefAccess<AvAvatarController, float>("mCurSpeed");
    private static readonly AccessTools.FieldRef<AvAvatarController, FlyingState> FlyState =
        AccessTools.FieldRefAccess<AvAvatarController, FlyingState>("mFlyingState");
    private static readonly AccessTools.FieldRef<AvAvatarController, Vector3> Velocity =
        AccessTools.FieldRefAccess<AvAvatarController, Vector3>("mVelocity");
    private static readonly AccessTools.FieldRef<AvAvatarController, Vector3> PushVelocity =
        AccessTools.FieldRefAccess<AvAvatarController, Vector3>("mPushVelocity");
    private static readonly AccessTools.FieldRef<AvAvatarController, float> PushTimer =
        AccessTools.FieldRefAccess<AvAvatarController, float>("mPushTimer");

    /// <summary>The player's dragon is under water.</summary>
    internal static bool Diving(AvAvatarController c) =>
        diving && c != null && c.pPlayerMounted && AvAvatar.pSubState == AvAvatarSubState.FLYING;

    /// <summary>The surface over the dive (the water's top).</summary>
    internal static float Top => top;

    internal static void Patch(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(AvAvatarController), "CheckForSubStateChange"),
            prefix: new HarmonyMethod(typeof(DragonDive), nameof(BeforeWater)));
        h.Patch(AccessTools.Method(typeof(AvAvatarController), nameof(AvAvatarController.DoUpdate)),
            postfix: new HarmonyMethod(typeof(DragonDive), nameof(AfterUpdate)));
    }

    /// <summary>The game meeting water: ignored while diving; a fast, steep plunge from the air dives.</summary>
    private static bool BeforeWater(AvAvatarController __instance, Collider c)
    {
        try
        {
            if (c == null || c.gameObject.layer != LayerMask.NameToLayer("Water") || !AvAvatar.IsCurrentPlayer(__instance.gameObject))
                return true;
            if (Diving(__instance)) return false;
            if (Meet(__instance, c)) return false;
        }
        catch (Exception e)
        {
            Plugin.Log.LogError("dragon dive: " + e);
        }
        return true;
    }

    /// <summary>
    /// A flying dragon in the sea (<paramref name="sea"/>): fast and steep, it plunges in; anything else not climbing
    /// lands it swimming (the game would only skim, and never land a hovering one). A dragon taking off from the
    /// water, still in it, is left alone.
    /// </summary>
    private static bool Meet(AvAvatarController c, Collider sea)
    {
        if (!Settings.DragonDiving.Value || !c.pPlayerMounted || AvAvatar.pSubState != AvAvatarSubState.FLYING || diving ||
            c.pIsPlayerGliding || Sea.VolumeAt(c.transform.position, 0) != sea)
            return false;
        if (FlightSpeed(c) >= Settings.PlungeSpeed.Value && Pitch(c) * 360f >= SteepAngle)
        {
            Begin(c, sea.gameObject, fromAir: true);
            return diving;
        }
        if (FlyState(c) == FlyingState.TakeOff || FlyState(c) == FlyingState.TakeOffGliding || Velocity(c).y > 0.05f ||
            Time.time - tookOff < TakeOffGrace)
            return false;
        water = sea.gameObject;
        top = sea.bounds.max.y;
        Surface(c, 0.6f);
        return true;
    }

    private static void AfterUpdate(AvAvatarController __instance)
    {
        AvAvatarController c = __instance;
        try
        {
            if (!AvAvatar.IsCurrentPlayer(c.gameObject)) return;
            if (diving && !Diving(c)) { End(c); return; }   // the game took over (a zone change...)
            if (!c.pPlayerMounted) return;
            AvAvatarSubState sub = AvAvatar.pSubState;
            if (sub == AvAvatarSubState.FLYING && lastSub == AvAvatarSubState.SWIMMING && !diving) tookOff = Time.time;
            lastSub = sub;
            if (AvAvatar.pSubState == AvAvatarSubState.SWIMMING)
            {
                Land(c);   // (a dragon left flying on the water: swimming)
                if (Settings.DragonDiving.Value && !Typing() && (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) &&
                    WaterObject(c) != null && Sea.VolumeAt(c.transform.position, 1) != null)
                    Begin(c, WaterObject(c), fromAir: false);
            }
            else if (AvAvatar.pSubState == AvAvatarSubState.FLYING && !diving)
            {
                // (the game's trigger goes quiet for a dragon hovering still in the water: checked here as well)
                Collider sea = Sea.VolumeAt(c.transform.position, 0);
                if (sea != null && c.transform.position.y < sea.bounds.max.y) Meet(c, sea);
            }
            else if (Diving(c))
            {
                Animate(c);
                // a swim, not a flight: a plunge slows down to swimming speed
                float speed = FlightSpeed(c);
                bool boost = !Typing() && Input.GetKey(KeyCode.Space);
                if (boost) FlightSpeed(c) = speed = Mathf.Max(speed, Mathf.MoveTowards(speed, BoostMax, BoostAccel * Time.deltaTime));
                float cap = boost ? BoostMax : SwimMax;
                if (speed > cap) FlightSpeed(c) = Mathf.Lerp(speed, cap, 1 - Mathf.Exp(-Drag * Time.deltaTime));
                // back at the surface: swimming on, or out of the water flying if coming up fast (Space) and steep
                float floatY = top - c._Height * c.transform.lossyScale.y;
                if (c.transform.position.y >= floatY && Velocity(c).y > 0)
                {
                    if (FlightSpeed(c) >= BreachSpeed && -Pitch(c) * 360f >= BreachAngle) { End(c); Splash.Play(0.8f); }
                    else Surface(c);
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogError("dragon dive: " + e);
        }
    }

    private static bool Typing() => UICamera.inputHasFocus || !AvAvatar.pInputEnabled;

    private static void Begin(AvAvatarController c, GameObject w, bool fromAir)
    {
        SanctuaryPet pet = SanctuaryManager.pCurPetInstance;
        if (pet == null || pet.pTypeInfo == null || pet.pTypeInfo._Flightless) return;
        Collider col = w.GetComponent<Collider>();
        float surface = col != null ? col.bounds.max.y : w.transform.position.y;
        if (!Deep(c.transform.position, surface)) return;   // the seabed (or the sea's edge) too close: skim or stay
        water = w;
        top = surface;
        diving = true;
        // Slow on the seabed, the game would land the dragon there (below its running speed, over ground), and
        // its water then put it back at the surface: no landing while diving (the switch its arena games use).
        if (!landingOff) { landingWas = c._NoFlyingLanding; landingOff = true; }
        c._NoFlyingLanding = true;
        Splash.Play(fromAir ? 1f : 0.6f);
        Animate(c);
        if (fromAir) return;   // already flying: it just carries on, into the water
        c.BroadcastMessage("StartGliding", SendMessageOptions.DontRequireReceiver);
        AvAvatar.pState = AvAvatarState.MOVING;
        AvAvatar.pSubState = AvAvatarSubState.FLYING;
        c.SetFlyingState(FlyingState.Normal);
        Pitch(c) = DiveAngle / 360f;
        Roll(c) = 0;
        FlightSpeed(c) = DiveSpeed;
    }

    /// <summary>
    /// Room under the surface for a dragon: no seabed within a few metres (out past the island the game's sea is a
    /// solid floor just under the surface).
    /// </summary>
    private static bool Deep(Vector3 p, float surface) =>
        !Physics.Raycast(new Vector3(p.x, surface + 0.5f, p.z), Vector3.down, out RaycastHit hit, MinDepth + 0.5f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.distance > MinDepth + 0.5f;

    /// <summary>Back to swimming on the surface, at the speed it came up with.</summary>
    internal static void Surface(AvAvatarController c, float splash = 0.45f)
    {
        End(c);
        if (c == null) return;
        if (splash > 0) Splash.Play(splash);
        float glide = FlightSpeed(c) * Mathf.Cos(Pitch(c) * 2 * Mathf.PI);
        // Left where it is: the game floats a swimmer up to its depth gently. Only a dragon above the water is put
        // in it (snapping it down to a depth was a visible jump).
        Vector3 p = c.transform.position;
        if (p.y > top - FloatDepth) c.transform.position = new Vector3(p.x, top - FloatDepth, p.z);
        WaterObject(c) = water;
        Land(c);   // (before the swimming below: the game's landing sets the rider walking)
        Pitch(c) = 0;
        Roll(c) = 0;
        if (c._FlyingBone != null) c._FlyingBone.localEulerAngles = Vector3.zero;
        // as the game itself lands a dragon on water (its trigger then sets the dragon swimming on its next touch)
        WaterObject(c) = water;
        AvAvatar.pState = AvAvatarState.MOVING;
        AvAvatar.pSubState = AvAvatarSubState.SWIMMING;
        c.ApplySwimAnim(AvAvatarController.SwimAnimState.NONE);
        SanctuaryPet pet = SanctuaryManager.pCurPetInstance;
        if (pet != null && pet.pTypeInfo != null)
        {
            KAInput.pInstance.EnableInputType("Jump", InputType.UI_BUTTONS, pet.pTypeInfo._Flightless);
            KAInput.pInstance.EnableInputType("WingFlap", InputType.UI_BUTTONS, !pet.pTypeInfo._Flightless);
        }
        CurSpeed(c) = Mathf.Min(Mathf.Max(glide, 0), SwimMax);
        Vector3 f = c.transform.forward;
        f.y = 0;
        f = f.normalized * CurSpeed(c);
        Velocity(c) = new Vector3(f.x, 0, f.z);
        // Faster than it swims (skimming in, or coming up boosted): it carries on and the water's drag takes the
        // rest, as the game's own pushes fade.
        float extra = glide - CurSpeed(c);
        if (extra > 0.5f)
        {
            PushVelocity(c) = f.normalized * extra;
            PushTimer(c) = SurfaceDrag;
        }
        Bobbing.EaseIn();
    }

    /// <summary>
    /// A dragon on the water still flying (its wings out flat, no swimming): landed as the game lands a slow one,
    /// then set swimming by the water it's in.
    /// </summary>
    private static void Land(AvAvatarController c)
    {
        SanctuaryPet pet = SanctuaryManager.pCurPetInstance;
        if (pet == null || !pet.pIsFlying || !c.pPlayerMounted) return;
        AvAvatarState state = AvAvatar.pState;
        bool swimming = AvAvatar.pSubState == AvAvatarSubState.SWIMMING;
        pet.OnFlyLanding(c.gameObject);   // (sets the rider walking and the flight grounded)
        if (swimming)
        {
            AvAvatar.pState = state;
            AvAvatar.pSubState = AvAvatarSubState.SWIMMING;
        }
        GameObject w = WaterObject(c);
        Collider col = w != null ? w.GetComponent<Collider>() : null;
        if (col != null && !pet.IsSwimming()) pet.CheckSwim(col);
    }

    /// <summary>Undo: a diving dragon back on the surface.</summary>
    internal static void Remove()
    {
        GameObject player = AvAvatar.pObject;
        AvAvatarController c = player != null ? player.GetComponent<AvAvatarController>() : null;
        if (Diving(c)) Surface(c, splash: 0);
        End(c);
    }

    private static bool landingOff, landingWas;
    private static string ourAnim;   // the animation we put in the dragon's override, while it's ours

    private static readonly AccessTools.FieldRef<SanctuaryPet, int> PrevAnimState =
        AccessTools.FieldRefAccess<SanctuaryPet, int>("mPrevAnimState");

    /// <summary>
    /// Under water the dragon swims (the game's surface swimming animation, through the animation override its own
    /// scripts use), flapping (Space) included.
    /// </summary>
    private static void Animate(AvAvatarController c)
    {
        SanctuaryPet pet = SanctuaryManager.pCurPetInstance;
        if (pet == null || pet.animation == null) return;
        string want = FlightSpeed(c) > 0.5f ? pet._AnimNameSwim : pet._AnimNameSwim + "Idle";
        if (want != null && pet.animation[want] == null) want = null;
        if (want != null && ourAnim != null)
            // the flight's own layer (wings out, on top of whatever plays) faded out while swimming; the game's
            // flying sets it again when it takes back over
            foreach (AnimationState a in pet.animation)
                if (a.layer > 0 && a.enabled && a.blendMode == AnimationBlendMode.Blend && a.weight > 0)
                    pet.animation.Blend(a.name, 0, 0.3f);   // (Dive, banking, climbing...; not the additive attack)
        if (want == ourAnim) return;
        if (want != null)
        {
            if (string.IsNullOrEmpty(pet.pAnimToPlay) || pet.pAnimToPlay == ourAnim)
            {
                pet.pAnimToPlay = want;
                ourAnim = want;
            }
        }
        else ReleaseAnim(pet);
    }

    /// <summary>The override back to the game (and its flying animations faded back in from scratch).</summary>
    private static void ReleaseAnim(SanctuaryPet pet)
    {
        if (ourAnim == null) return;
        if (pet != null && pet.pAnimToPlay == ourAnim)
        {
            pet.pAnimToPlay = string.Empty;
            PrevAnimState(pet) = -1;   // so it fades out what was playing as it goes back to flying or swimming
        }
        ourAnim = null;
    }

    /// <summary>The dive over: landing back as it was.</summary>
    private static void End(AvAvatarController c)
    {
        diving = false;
        ReleaseAnim(SanctuaryManager.pCurPetInstance);
        if (landingOff && c != null) c._NoFlyingLanding = landingWas;
        landingOff = false;
    }
}
