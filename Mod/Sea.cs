using System.Collections.Generic;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>
/// Where the water is, and the shape of its surface. The water: the game's own water triggers (colliders on the
/// "Water" layer; the sea's is a box under the whole sea, its top at sea level). The surface: flat at the trigger's
/// top, or, with WaterShader installed, its Gerstner waves, read from its sea material (_WaveA/_WaveB, the same
/// numbers its shader moves the surface with).
/// </summary>
internal static class Sea
{
    internal const string OceanName = "WaterShader ocean";   // WaterShader's sea object

    private static readonly List<Collider> volumes = new();
    private static int scannedFrame = -1000;
    private static GameObject ocean;
    private static Material sea;
    private static Vector4[] waveA, waveB;
    private static float displace = 1;
    private static int wavesFrame = -1;

    /// <summary>WaterShader's sea material, if it's there.</summary>
    internal static Material Material => Find() ? sea : null;

    /// <summary>The water trigger at <paramref name="p"/> (inside it, or up to <paramref name="above"/> metres above it), or null.</summary>
    internal static Collider VolumeAt(Vector3 p, float above = 0)
    {
        Scan();
        foreach (Collider c in volumes)
        {
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
            Bounds b = c.bounds;
            if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z && p.y >= b.min.y && p.y <= b.max.y + above)
                return c;
        }
        return null;
    }

    /// <summary>The water triggers of the loaded scenes, looked for again every 2 s (water loads in late).</summary>
    private static void Scan()
    {
        if (Time.frameCount - scannedFrame < 120 && volumes.Count > 0 && volumes.TrueForAll(c => c != null)) return;
        scannedFrame = Time.frameCount;
        volumes.Clear();
        int water = LayerMask.NameToLayer("Water");
        foreach (Collider c in Object.FindObjectsOfType<Collider>())
            if (c.gameObject.layer == water && c.isTrigger) volumes.Add(c);
    }

    private static bool Find()
    {
        if (sea != null && ocean != null) return true;
        ocean = GameObject.Find(OceanName);
        Renderer r = ocean != null ? ocean.GetComponent<Renderer>() : null;
        sea = r != null ? r.sharedMaterial : null;
        return sea != null;
    }

    /// <summary>
    /// Height of the surface above the trigger's top at (x, z), and its normal, counting only waves at least
    /// <paramref name="minLength"/> metres long (shorter ones fade out from 1.5 times that), so something that size
    /// rides the big waves and ignores the chop. 0 and straight up without WaterShader.
    /// </summary>
    internal static float Height(float x, float z, float minLength, out Vector3 normal)
    {
        normal = Vector3.up;
        if (!Waves()) return 0;
        float t = Time.timeSinceLevelLoad;   // the shader's _Time.y
        // the waves carry the surface sideways too: find the rest-grid point that ends up over (x, z)
        float px = x, pz = z;
        for (int step = 0; step < 3; step++)
        {
            Gerstner(px, pz, t, minLength, out Vector3 d, out _);
            px = x - d.x;
            pz = z - d.z;
        }
        Gerstner(px, pz, t, minLength, out Vector3 at, out normal);
        return at.y;
    }

    internal static float Height(float x, float z) => Height(x, z, 0, out _);

    private static bool Waves()
    {
        if (!Find()) return false;
        if (wavesFrame != Time.frameCount)
        {
            wavesFrame = Time.frameCount;
            waveA = sea.GetVectorArray("_WaveA");
            waveB = sea.GetVectorArray("_WaveB");
            displace = sea.HasProperty("_DisplaceScale") ? sea.GetFloat("_DisplaceScale") : 1;
        }
        return waveA != null && waveB != null && waveA.Length == waveB.Length;
    }

    /// <summary>The waves' displacement of rest-grid point (x, z), and the surface normal there (as Water.shader).</summary>
    private static void Gerstner(float x, float z, float t, float minLength, out Vector3 d, out Vector3 normal)
    {
        d = Vector3.zero;
        Vector3 tx = new(1, 0, 0), tz = new(0, 0, 1);
        for (int i = 0; i < waveA.Length; i++)
        {
            Vector4 a = waveA[i], b = waveB[i];
            float weight = minLength > 0 ? Mathf.Clamp01((b.w / minLength - 1) * 2) : 1;
            if (weight <= 0) continue;
            float A = b.x * weight * displace, kA = a.z * A, q = b.y;
            float phase = a.z * (a.x * x + a.y * z) - a.w * t + b.z;
            float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
            d += new Vector3(q * A * a.x * c, A * s, q * A * a.y * c);
            tx += new Vector3(-q * kA * a.x * a.x * s, kA * a.x * c, -q * kA * a.x * a.y * s);
            tz += new Vector3(-q * kA * a.x * a.y * s, kA * a.y * c, -q * kA * a.y * a.y * s);
        }
        normal = Vector3.Cross(tz, tx).normalized;
    }

    internal static void Forget()
    {
        volumes.Clear();
        ocean = null;
        sea = null;
    }
}
