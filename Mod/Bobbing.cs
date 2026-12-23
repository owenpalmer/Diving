using System.Collections.Generic;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>
/// The player and their dragon ride WaterShader's waves while swimming at the surface. The game holds swimmers at
/// the sea's flat level; after the camera is placed each frame (CaAvatarCam.LateUpdate) they're lifted to the
/// surface of the big waves under them (waves shorter than about their own size are ignored) and tilted with its
/// slope around the waterline, and after the main camera rendered they're put back. Every camera of that frame
/// (WaterShader's reflection too) sees them riding; the game's movement, collisions, camera and what other players
/// are sent all see the flat sea. Mounted, the dragon hangs from the avatar, so moving the avatar moves both.
/// </summary>
internal static class Bobbing
{
    private const float MaxTilt = 25f;   // degrees

    private struct Moved
    {
        public Transform transform;
        public Vector3 position;
        public Quaternion rotation;
    }

    private static readonly List<Moved> moved = new();
    private static float FadeIn => Mathf.Max(Settings.WavesIn.Value, 0.001f);   // seconds
    private static float FadeOut => Mathf.Max(Settings.WavesOut.Value, 0.001f);
    private static float weight;   // how much the player rides the waves: fades in on the water, out leaving it

    /// <summary>Fade the riding in from nothing (a swimmer who just came up isn't thrown onto a crest).</summary>
    internal static void EaseIn() => weight = 0;
    private static Pet sizedPet;
    private static float petSize = 4;

    /// <summary>After the camera was placed: lift and tilt whoever is swimming at the surface.</summary>
    internal static void Apply()
    {
        Restore();
        if (!Settings.RideWaves.Value || Sea.Material == null) return;
        GameObject player = AvAvatar.pObject;
        AvAvatarController c = player != null ? player.GetComponent<AvAvatarController>() : null;
        if (c == null) return;
        SanctuaryPet pet = SanctuaryManager.pCurPetInstance;
        // (faded out too, not dropped: a dragon taking off from a crest rises from it)
        bool swimming = AvAvatar.pSubState == AvAvatarSubState.SWIMMING;
        weight = Mathf.MoveTowards(weight, swimming ? 1 : 0, Time.deltaTime / (swimming ? FadeIn : FadeOut));
        if (weight > 0)
            Lift(player.transform, c.pPlayerMounted && pet != null ? PetSize(pet) : 1.5f, Mathf.SmoothStep(0, 1, weight));
        if (pet != null && pet.IsSwimming() && !c.pPlayerMounted)
            Lift(pet.transform, PetSize(pet), 1);
    }

    private static void Lift(Transform body, float size, float ease)
    {
        foreach (Moved m in moved) if (body.IsChildOf(m.transform)) return;   // a mounted dragon in its rider
        Vector3 p = body.position;
        Collider water = Sea.VolumeAt(p, 2);
        if (water == null) return;
        float level = water.bounds.max.y;
        float h = Sea.Height(p.x, p.z, size, out Vector3 n) * ease;
        Quaternion tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, n), ease);
        float angle = Quaternion.Angle(Quaternion.identity, tilt);
        if (angle > MaxTilt) tilt = Quaternion.Slerp(Quaternion.identity, tilt, MaxTilt / angle);
        moved.Add(new Moved { transform = body, position = p, rotation = body.rotation });
        // around the waterline: the body turns about the point where it meets the water, then rises with it
        Vector3 pivot = new(p.x, level, p.z);
        body.SetPositionAndRotation(pivot + tilt * (p - pivot) + Vector3.up * h, tilt * body.rotation);
    }

    /// <summary>After the main camera rendered: everything back where the game had it.</summary>
    internal static void AfterRender(Camera cam)
    {
        if (cam != null && cam.CompareTag("MainCamera")) Restore();
    }

    internal static void Restore()
    {
        for (int i = moved.Count - 1; i >= 0; i--)
        {
            Moved m = moved[i];
            if (m.transform != null) m.transform.SetPositionAndRotation(m.position, m.rotation);
        }
        moved.Clear();
    }

    /// <summary>The dragon's length or width, whichever is larger (measured once per dragon).</summary>
    private static float PetSize(Pet pet)
    {
        if (pet == sizedPet) return petSize;
        sizedPet = pet;
        var bounds = new Bounds(pet.transform.position, Vector3.zero);
        foreach (Renderer r in pet.GetComponentsInChildren<Renderer>())
            if (r is SkinnedMeshRenderer || r is MeshRenderer) bounds.Encapsulate(r.bounds);
        petSize = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.z), 1.5f, 12f);
        return petSize;
    }
}
