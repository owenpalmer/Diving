using System;
using System.IO;
using UnityEngine;


namespace SoDMods.Diving
{
    /// <summary>
    /// Splashing into the water: one of three recorded splashes (embedded in the DLL), never the same twice in a row,
    /// played through the game's own sound-effects pool (so its volume setting applies). Nothing with the game's sound
    /// effects switched off.
    /// </summary>
    internal static class Splash
    {
        private static AudioClip[] clips;
        private static int last = -1;

        private const float CameraVolume = 0.18f, CameraPitch = 1.6f;
        private static AudioSource small;

        /// <summary>
        /// The camera going in or out of the water: a small, high splash (on its own source, so the game's channel
        /// isn't left pitched up; and not muffled).
        /// </summary>
        internal static void Camera()
        {
            try
            {
                if (!Settings.Sounds.Value || SnChannel.pTurnOffSoundGroup) return;   // sound effects off in the game's settings
                if (clips == null) Load();
                if (clips.Length == 0) return;
                if (small == null)
                {
                    var go = new GameObject("Diving camera splash");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    small = go.AddComponent<AudioSource>();
                    small.spatialBlend = 0;
                    small.playOnAwake = false;
                    small.bypassListenerEffects = true;
                }
                small.pitch = CameraPitch * UnityEngine.Random.Range(0.95f, 1.05f);
                small.PlayOneShot(clips[UnityEngine.Random.Range(0, clips.Length)], CameraVolume * Settings.SplashVolume.Value * SnChannel.pSoundGroupVolume);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("splash: " + e);
            }
        }

        /// <summary>Undo: our source gone.</summary>
        internal static void Remove()
        {
            if (small != null) UnityEngine.Object.Destroy(small.gameObject);
            small = null;
            foreach (AudioSource a in UnityEngine.Object.FindObjectsOfType<AudioSource>())
                if (a != null && a.gameObject.name == "Diving camera splash") UnityEngine.Object.Destroy(a.gameObject);
        }

        /// <summary>Play one, at <paramref name="volume"/> (0..1).</summary>
        internal static void Play(float volume)
        {
            try
            {
                if (SnChannel.pTurnOffSoundGroup) return;   // the pool is off too, but don't count on it
                if (clips == null) Load();
                if (clips.Length == 0) return;
                int i = UnityEngine.Random.Range(0, clips.Length);
                if (clips.Length > 1 && i == last) i = (i + 1) % clips.Length;
                last = i;
                SnChannel ch = SnChannel.Play(clips[i], "SFX_Pool", true);
                if (ch != null) ch.pVolume = Mathf.Clamp01(volume * Settings.SplashVolume.Value);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("splash: " + e);
            }
        }

        private static void Load()
        {
            var list = new System.Collections.Generic.List<AudioClip>();
            var asm = typeof(Splash).Assembly;
            for (int n = 1; n <= 3; n++)
            {
                using Stream s = asm.GetManifestResourceStream($"splash{n}.wav");
                if (s == null) continue;
                var bytes = new byte[s.Length];
                s.Read(bytes, 0, bytes.Length);
                AudioClip clip = FromWav(bytes, $"Diving splash {n}");
                if (clip != null) list.Add(clip);
            }
            clips = list.ToArray();
        }

        /// <summary>A 16-bit PCM WAV file as a clip.</summary>
        private static AudioClip FromWav(byte[] b, string name)
        {
            int channels = BitConverter.ToInt16(b, 22), rate = BitConverter.ToInt32(b, 24), bits = BitConverter.ToInt16(b, 34);
            if (bits != 16) return null;
            int p = 12;
            while (p + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, p, 4);
                int size = BitConverter.ToInt32(b, p + 4);
                if (id == "data")
                {
                    int count = Math.Min(size, b.Length - p - 8) / 2;
                    var data = new float[count];
                    for (int i = 0; i < count; i++) data[i] = BitConverter.ToInt16(b, p + 8 + i * 2) / 32768f;
                    AudioClip clip = AudioClip.Create(name, count / channels, channels, rate, false);
                    clip.SetData(data, 0);
                    return clip;
                }
                p += 8 + size + (size & 1);
            }
            return null;
        }
    }
}
