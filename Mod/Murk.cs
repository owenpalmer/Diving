using System.Collections.Generic;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>
/// The murky look while the main camera is in the water (inside a water trigger, under the moving surface): thick
/// fog in the water's colour (darker the deeper), the camera's background the same colour, and WaterShader's sea
/// drawn from below (its _Underwater pass: the sky and sun through the rippled surface). Near the surface the
/// camera's near plane comes in close: at the game's 0.2 m the strip of water just in front of a camera skimming
/// the surface was cut away, showing the seabed with neither the surface nor the murk. The game's fog, background
/// and near plane come back when the camera leaves the water, or when this is undone.
/// </summary>
internal static class Murk
{
    private static bool on;
    private static Camera camera;

    /// <summary>The main camera is under the water.</summary>
    internal static bool Under => on;
    private static bool fog;
    private static FogMode mode;
    private static Color fogColor, background;
    private static float density;
    private static CameraClearFlags clear;
    private static Camera nearCamera;
    private static float gameNear = -1;
    private static readonly List<Renderer> weather = new();
    private static readonly string[] WeatherWords = { "snow", "rain" };

    internal static void BeforeRender(Camera cam)
    {
        if (cam == null || !cam.CompareTag("MainCamera")) return;
        Vector3 p = cam.transform.position;
        Collider water = Sea.VolumeAt(p, 1.5f);
        float top = water != null ? water.bounds.max.y : 0;
        float surface = top + (water != null ? Sea.Height(p.x, p.z) : 0);

        // the near plane: in close within a metre of the surface
        if (nearCamera != cam) { RestoreNear(); nearCamera = cam; gameNear = cam.nearClipPlane; }
        float gap = water != null ? Mathf.Abs(p.y - surface) : 99;
        cam.nearClipPlane = gap < 1 ? Mathf.Lerp(0.02f, gameNear, gap) : gameNear;

        bool under = water != null && p.y < surface;
        if (under && !on) { Enter(cam); Splash.Camera(); }
        else if (!under && on) { Exit(); Splash.Camera(); }
        Material sea = Sea.Material;
        if (sea != null) sea.SetFloat("_Underwater", on ? 1 : 0);
        if (!on) return;

        Color murk = Settings.MurkColor(surface - p.y);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        // exp2 fog: about 2% of the scene still shows through at the visibility distance
        RenderSettings.fogDensity = 2f / Mathf.Max(Settings.Visibility.Value, 1f);
        RenderSettings.fogColor = murk;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = murk;
    }

    private static void Enter(Camera cam)
    {
        on = true;
        camera = cam;
        fog = RenderSettings.fog;
        mode = RenderSettings.fogMode;
        fogColor = RenderSettings.fogColor;
        density = RenderSettings.fogDensity;
        clear = cam.clearFlags;
        background = cam.backgroundColor;
        HideWeather();
    }

    /// <summary>Snow and rain off (their renderers: the particles carry on, so they're there again on the way up).</summary>
    private static void HideWeather()
    {
        foreach (ParticleSystemRenderer r in Object.FindObjectsOfType<ParticleSystemRenderer>())
        {
            if (r == null || !r.enabled) continue;
            string n = r.gameObject.name.ToLowerInvariant();
            foreach (string w in WeatherWords)
                if (n.Contains(w)) { r.enabled = false; weather.Add(r); break; }
        }
    }

    private static void ShowWeather()
    {
        foreach (Renderer r in weather) if (r != null) r.enabled = true;
        weather.Clear();
    }

    /// <summary>The game's fog and background back.</summary>
    internal static void Exit()
    {
        if (!on) return;
        on = false;
        RenderSettings.fog = fog;
        RenderSettings.fogMode = mode;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogDensity = density;
        if (camera != null)
        {
            camera.clearFlags = clear;
            camera.backgroundColor = background;
        }
        camera = null;
        ShowWeather();
        Material sea = Sea.Material;
        if (sea != null) sea.SetFloat("_Underwater", 0);
    }

    private static void RestoreNear()
    {
        if (nearCamera != null && gameNear > 0) nearCamera.nearClipPlane = gameNear;
        nearCamera = null;
        gameNear = -1;
    }

    /// <summary>Undo: the game's fog, background and near plane.</summary>
    internal static void Restore()
    {
        Exit();
        RestoreNear();
    }
}
