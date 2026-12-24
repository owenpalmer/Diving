using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace SoDMods.Diving;

/// <summary>
/// What you hear with the camera under water: a looping underwater recording (embedded in the DLL) fading in, the
/// game's own water sounds (the sea's surf, waterfalls) silenced, and everything else muffled (a low-pass filter on
/// the listener, which the recording skips). All of it back as it was when the camera comes up.
/// </summary>
internal static class Ambience
{
    private static float Volume => Settings.AmbienceVolume.Value;
    private const float FadeRate = 2.5f, Muffle = 900f;
    private static readonly string[] WaterWords = { "Sea", "Waterfall", "Water", "Wave", "Ocean", "Surf", "Beach", "River" };

    private static AudioSource loop;
    private static UnityWebRequest loading;
    private static bool failed;
    private static float level;
    private static readonly List<AudioSource> muted = new();
    private static float nextScan;
    private static AudioLowPassFilter filter;

    /// <summary>Once a frame.</summary>
    internal static void Tick()
    {
        bool under = Murk.Under && Settings.Sounds.Value;
        bool heard = !SnChannel.pTurnOffSoundGroup;   // the game's sound-effects switch (the volume slider is apart)
        if (under && loop == null && loading == null && !failed) Load();
        if (loading != null && loading.isDone) Loaded();

        level = Mathf.MoveTowards(level, under ? 1 : 0, FadeRate * Time.unscaledDeltaTime);
        if (loop != null)
        {
            loop.volume = heard ? Volume * level * SnChannel.pSoundGroupVolume : 0;
            if (level > 0 && heard && !loop.isPlaying) loop.Play();
            else if ((level <= 0 || !heard) && loop.isPlaying) loop.Pause();
        }

        if (under)
        {
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1; SilenceWater(); }
            Listen(true);
        }
        else if (muted.Count > 0 || filter != null)
        {
            Unmute();
            Listen(false);
        }
    }

    /// <summary>The game's water sounds off (mute: their volume is the game's, set every frame).</summary>
    private static void SilenceWater()
    {
        foreach (AudioSource a in UnityEngine.Object.FindObjectsOfType<AudioSource>())
        {
            if (a == null || a == loop || a.mute || a.clip == null || muted.Contains(a)) continue;
            string n = a.clip.name;
            if (n.StartsWith("Diving")) continue;
            foreach (string w in WaterWords)
                if (n.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) { a.mute = true; muted.Add(a); break; }
        }
    }

    private static void Unmute()
    {
        foreach (AudioSource a in muted) if (a != null) a.mute = false;
        muted.Clear();
    }

    /// <summary>The muffle, on whatever has the listener.</summary>
    private static void Listen(bool on)
    {
        if (!on)
        {
            if (filter != null) UnityEngine.Object.Destroy(filter);
            filter = null;
            return;
        }
        AudioListener l = filter != null ? null : UnityEngine.Object.FindObjectOfType<AudioListener>();
        if (filter == null && l != null)
        {
            filter = l.gameObject.GetComponent<AudioLowPassFilter>() ?? l.gameObject.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = Muffle;
            filter.lowpassResonanceQ = 1;
        }
    }

    private static void Load()
    {
        try
        {
            string path = Path.Combine(BepInEx.Paths.CachePath, "diving-underwater.ogg");
            using (Stream s = typeof(Ambience).Assembly.GetManifestResourceStream("underwater.ogg"))
            {
                if (s == null) { failed = true; return; }
                if (!File.Exists(path) || new FileInfo(path).Length != s.Length)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using FileStream f = File.Create(path);
                    s.CopyTo(f);
                }
            }
            loading = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.OGGVORBIS);
            ((DownloadHandlerAudioClip)loading.downloadHandler).compressed = true;   // decoded as it plays
            loading.SendWebRequest();
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Log.LogError("ambience: " + e);
        }
    }

    private static void Loaded()
    {
        try
        {
            if (loading.result != UnityWebRequest.Result.Success) { failed = true; Plugin.Log.LogError("ambience: " + loading.error); return; }
            AudioClip clip = DownloadHandlerAudioClip.GetContent(loading);
            clip.name = "Diving underwater";
            var go = new GameObject("Diving ambience");
            UnityEngine.Object.DontDestroyOnLoad(go);
            loop = go.AddComponent<AudioSource>();
            loop.clip = clip;
            loop.loop = true;
            loop.spatialBlend = 0;
            loop.playOnAwake = false;
            loop.bypassListenerEffects = true;   // not muffled: it's already the sound under water
            loop.volume = 0;
        }
        finally
        {
            loading.Dispose();
            loading = null;
        }
    }

    /// <summary>Undo: the game's sounds back, ours gone.</summary>
    internal static void Remove()
    {
        Unmute();
        Listen(false);
        if (loop != null) UnityEngine.Object.Destroy(loop.gameObject);
        loop = null;
        foreach (AudioSource a in UnityEngine.Object.FindObjectsOfType<AudioSource>())
            if (a != null && a.gameObject.name == "Diving ambience") UnityEngine.Object.Destroy(a.gameObject);
        foreach (AudioLowPassFilter f in UnityEngine.Object.FindObjectsOfType<AudioLowPassFilter>())
            if (f != null && f.cutoffFrequency == Muffle) UnityEngine.Object.Destroy(f);
        loading?.Dispose();
        loading = null;
        level = 0;
        failed = false;
    }
}
