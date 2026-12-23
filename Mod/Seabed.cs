using System;
using HarmonyLib;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>
/// Berk's seabed, rebuilt for divers. The game's is one flat square of sand (<c>OceanBottom</c>: 300 × 300 m at
/// −6.48 m) that simply ends, which nobody saw from above the water. In its place: a round floor of the same sand,
/// out to where the game's sea ends (a solid floor at the surface starts about 355 m out), flat at the old depth near
/// the island and then dropping off steeply, along an uneven edge, into the dark. Built from numbers when the map
/// loads (no model files); the old square is hidden, collider and all, and comes back on undo.
/// </summary>
internal static class Seabed
{
    // the shape (fields, so they can be tuned live)
    internal static float Shelf = -6.48f;           // the old floor's depth
    internal static float EdgeRadius = 175f;        // where the drop-off starts, on average
    internal static float EdgeWobble = 35f;         // how far the edge wanders in and out
    internal static float DropWidth = 80f;          // how far out the drop-off reaches the deep floor
    internal static float Deep = -38f;              // the deep floor (the game's water stops at −41)
    internal static float Bumps = 1.2f;             // dunes on the shelf, beyond the old square
    internal static float Radius = 352f;            // the whole floor
    internal static int Seed = 7;

    private const int Rings = 140, Segments = 256;
    private const float UvPerMetre = 4.14f / 300f;  // the old square's texture scale
    private const float OldHalf = 150f;

    private static GameObject built, old;
    private static float nextLook;

    /// <summary>Every frame (cheap): build it once the map's seabed is there.</summary>
    internal static void Tick()
    {
        if (built != null || Time.unscaledTime < nextLook) return;
        nextLook = Time.unscaledTime + 2;
        if (!Settings.Seabed.Value) return;
        GameObject o = GameObject.Find("OceanBottom");
        if (o == null || o.GetComponent<MeshRenderer>() == null) return;
        Build(o);
    }

    internal static void Build(GameObject oceanBottom)
    {
        Remove();
        old = oceanBottom;
        MeshRenderer r = old.GetComponent<MeshRenderer>();
        built = new GameObject("Diving seabed");
        built.layer = old.layer;
        built.transform.SetParent(old.transform.parent, false);
        Mesh mesh = MakeMesh();
        built.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer nr = built.AddComponent<MeshRenderer>();
        nr.sharedMaterial = r.sharedMaterial;
        nr.receiveShadows = r.receiveShadows;
        nr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        built.AddComponent<MeshCollider>().sharedMesh = mesh;
        r.enabled = false;
        foreach (Collider c in old.GetComponents<Collider>()) c.enabled = false;
    }

    /// <summary>Rebuild with the current numbers (live tuning).</summary>
    internal static string Rebuild()
    {
        GameObject o = old != null ? old : GameObject.Find("OceanBottom");
        if (o == null) return "no seabed here";
        Build(o);
        return "seabed rebuilt";
    }

    internal static void Remove()
    {
        if (built != null) UnityEngine.Object.Destroy(built);
        built = null;
        if (old != null)
        {
            MeshRenderer r = old.GetComponent<MeshRenderer>();
            if (r != null) r.enabled = true;
            foreach (Collider c in old.GetComponents<Collider>()) c.enabled = true;
        }
        old = null;
        nextLook = 0;
        // and any an earlier build left behind
        foreach (MeshFilter f in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
            if (f != null && f.gameObject.name == "Diving seabed") UnityEngine.Object.Destroy(f.gameObject);
    }

    /// <summary>The floor's height at a point.</summary>
    internal static float Height(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float a = Mathf.Atan2(z, x);
        float edge = EdgeRadius + EdgeWobble * Wander(a);
        float drop = Mathf.SmoothStep(0, 1, Mathf.Clamp01((r - edge) / Mathf.Max(DropWidth, 1)));
        // dunes, none inside the old square (the island's own beaches meet it there)
        float outside = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) - OldHalf;
        float dunes = Bumps * Mathf.Clamp01(outside / 30f) * (Mathf.PerlinNoise(x / 37f + Seed, z / 37f) - 0.5f) * 2;
        // the deep floor isn't flat either
        float deep = Deep + 4 * (Mathf.PerlinNoise(x / 60f, z / 60f + Seed) - 0.5f);
        return Mathf.Lerp(Shelf + dunes, deep, drop);
    }

    /// <summary>−1..1 around the circle, smooth and seamless: a few slow waves with seeded phases.</summary>
    private static float Wander(float angle)
    {
        var rng = new System.Random(Seed);
        float sum = 0, total = 0;
        for (int k = 2; k <= 9; k++)
        {
            float amp = 1f / k;
            sum += amp * Mathf.Sin(k * angle + (float)rng.NextDouble() * 6.283f);
            total += amp;
        }
        return sum / total * 1.6f;
    }

    private static Mesh MakeMesh()
    {
        int n = (Rings + 1) * Segments + 1;
        var verts = new Vector3[n];
        var uvs = new Vector2[n];
        verts[0] = new Vector3(0, Height(0, 0), 0);
        uvs[0] = Uv(0, 0);
        for (int i = 1; i <= Rings; i++)
        {
            // rings packed closer where the floor drops off
            float t = (float)i / Rings;
            float r = Radius * t;
            for (int s = 0; s < Segments; s++)
            {
                float a = s * Mathf.PI * 2 / Segments;
                float x = r * Mathf.Cos(a), z = r * Mathf.Sin(a);
                int v = 1 + (i - 1) * Segments + s;
                verts[v] = new Vector3(x, Height(x, z), z);
                uvs[v] = Uv(x, z);
            }
        }
        var tris = new System.Collections.Generic.List<int>(Rings * Segments * 6);
        for (int s = 0; s < Segments; s++)
        {
            int s2 = (s + 1) % Segments;
            tris.Add(0); tris.Add(1 + s2); tris.Add(1 + s);
        }
        for (int i = 1; i < Rings; i++)
            for (int s = 0; s < Segments; s++)
            {
                int s2 = (s + 1) % Segments;
                int a = 1 + (i - 1) * Segments + s, b = 1 + (i - 1) * Segments + s2;
                int c = 1 + i * Segments + s, d = 1 + i * Segments + s2;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }
        var mesh = new Mesh { name = "Diving seabed", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector2 Uv(float x, float z) => new(0.5f - x * UvPerMetre, 0.5f - z * UvPerMetre);
}
