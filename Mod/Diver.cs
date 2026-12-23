using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace SoDMods.Diving;

/// <summary>
/// Installs and undoes everything: <see cref="Dive"/> (diving and surfacing), <see cref="CameraRig"/>,
/// <see cref="Murk"/> and <see cref="Bobbing"/>. The undo is kept in the AppDomain, so a hot-reloaded build
/// (`sod reload Diving`) first takes the previous build's patches and callbacks off.
/// </summary>
public static class Diver
{
    private const string UndoKey = "Diving.undo";

    public static string Install(ConfigFile cfg)
    {
        Uninstall();
        Settings.Bind(cfg);
        var harmony = new Harmony(Plugin.Guid);
        Dive.Patch(harmony);
        DragonDive.Patch(harmony);
        CameraRig.Patch(harmony);
        harmony.Patch(AccessTools.Method(typeof(ObAvatarRespawn), nameof(ObAvatarRespawn.DoRespawn)),
            prefix: new HarmonyMethod(typeof(Diver), nameof(NoRespawnDiving)));
        harmony.Patch(AccessTools.Method(typeof(CaAvatarCam), "LateUpdate"),
            postfix: new HarmonyMethod(typeof(Diver), nameof(AfterCamera)) { priority = Priority.Low });

        Camera.CameraCallback preCull = BeforeRender;
        Camera.CameraCallback postRender = AfterRender;
        UnityAction<Scene, LoadSceneMode> loaded = (_, _) => { Bobbing.Restore(); Murk.Restore(); Sea.Forget(); };
        Camera.onPreCull += preCull;
        Camera.onPostRender += postRender;
        SceneManager.sceneLoaded += loaded;
        AppDomain.CurrentDomain.SetData(UndoKey, (Action)(() =>
        {
            harmony.UnpatchSelf();
            Camera.onPreCull -= preCull;
            Camera.onPostRender -= postRender;
            SceneManager.sceneLoaded -= loaded;
            Bobbing.Restore();
            Smooth.Restore();
            Dive.Remove();
            DragonDive.Remove();
            CameraRig.Restore();
            Murk.Restore();
            Sea.Forget();
            Seabed.Remove();
            Ambience.Remove();
            Splash.Remove();
        }));
        return "diving installed";
    }

    public static void Uninstall()
    {
        if (AppDomain.CurrentDomain.GetData(UndoKey) is not Action undo) return;
        AppDomain.CurrentDomain.SetData(UndoKey, null);
        try { undo(); }
        catch (Exception e) { Plugin.Log.LogError("undo: " + e); }
    }

    /// <summary>
    /// Just before a camera renders: the murk, and a swimmer who just came up turned upright gradually (the game's
    /// own late updates reset the body's tilt, so this goes after all of them).
    /// </summary>
    private static void BeforeRender(Camera cam)
    {
        try
        {
            Murk.BeforeRender(cam);
            if (cam != null && cam.CompareTag("MainCamera"))
            {
                Dive.EaseUpright();
                Smooth.BeforeRender();
            }
        }
        catch (Exception e) { Plugin.Log.LogError("render: " + e); }
    }

    /// <summary>
    /// The game sends anyone who falls below −17 m back to a respawn point (nobody could get there before): not
    /// someone diving.
    /// </summary>
    private static bool NoRespawnDiving(GameObject obj, ref bool __result)
    {
        if (obj == null || obj != AvAvatar.pObject) return true;
        AvAvatarController c = obj.GetComponent<AvAvatarController>();
        if (!Dive.Diving(c) && !DragonDive.Diving(c)) return true;
        __result = false;
        return false;
    }

    /// <summary>After a camera rendered: what was moved for drawing put back (waves first, they went on last).</summary>
    private static void AfterRender(Camera cam)
    {
        Bobbing.AfterRender(cam);
        if (cam != null && cam.CompareTag("MainCamera")) Smooth.Restore();
    }

    /// <summary>After the camera was placed (and glided): swimmers onto the waves for this frame's rendering.</summary>
    private static void AfterCamera()
    {
        try { Seabed.Tick(); Ambience.Tick(); Bobbing.Apply(); }
        catch (Exception e) { Plugin.Log.LogError("waves: " + e); }
    }
}
