using BepInEx.Configuration;
using UnityEngine;

namespace SoDMods.Diving;

/// <summary>The settings (Mods tab, or BepInEx/config/sodmods.diving.cfg).</summary>
internal static class Settings
{
    internal static ConfigEntry<bool> Swimming, DragonDiving, CameraThroughSurface, RideWaves, Seabed, Sounds;
    internal static ConfigEntry<float> Visibility, Murk, NightDarkness, PlungeSpeed;
    internal static ConfigEntry<float> DragonDiveAngle, DragonDiveSpeed, PlungeAngle, DragonSwimSpeed, BoostSpeed,
        BoostAccel, WaterDrag, LandingGlide, BurstSpeed, BurstAngle, TakeOffGrace;
    internal static ConfigEntry<float> SwimDiveAngle, SwimDiveSpeed, SurfaceHold;
    internal static ConfigEntry<float> DragonGlide, AnimationBlend, CameraGlide, WavesIn, WavesOut, LevelOut;
    internal static ConfigEntry<float> AmbienceVolume, SplashVolume;

    private static ConfigEntry<float> Slider(ConfigFile cfg, string section, string name, float value, float min,
        float max, string description) =>
        cfg.Bind(section, name, value, new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));

    internal static void Bind(ConfigFile cfg)
    {
        Swimming = cfg.Bind("Under water", "Swim under water", true,
            "S or the down arrow while swimming at the surface dives; under water the game's own swimming controls (W/S up and down, A/D turn, Space boost, Shift brake); hold W at the surface to come up");
        DragonDiving = cfg.Bind("Under water", "Dive on your dragon", true,
            "S or the down arrow while swimming on your dragon dives; under water it flies (its own flying controls), slowed to a swim");
        CameraThroughSurface = cfg.Bind("Under water", "Camera through the surface", true,
            "The camera can go under the water while you're above it, and above it while you're under (orbit it with the right mouse button)");
        Visibility = cfg.Bind("Under water", "Visibility", 14f, new ConfigDescription(
            "How far you can see under water (metres)", new AcceptableValueRange<float>(3f, 60f)));
        Murk = cfg.Bind("Under water", "Murk colour", 0.55f, new ConfigDescription(
            "Colour of the water around you: 0 blue, 1 green", new AcceptableValueRange<float>(0f, 1f)));
        NightDarkness = cfg.Bind("Under water", "Darker at night", 0.85f, new ConfigDescription(
            "How much darker the water gets at night (with a day/night mod such as DayNight): 0 as bright as by day, 1 nearly black", new AcceptableValueRange<float>(0f, 1f)));
        Seabed = cfg.Bind("Under water", "Bigger seabed", true,
            "Berk's seabed reaches out to the edge of the sea and drops off into the deep (the game's own is a small flat square that just ends)");
        Sounds = cfg.Bind("Under water", "Underwater sound", true,
            "Under water you hear the sea around you; the game's surf and waterfalls go quiet and everything else is muffled");
        RideWaves = cfg.Bind("Surface", "Ride the waves", true,
            "Swimming at the surface, you and your dragon rise, fall and tilt with the big waves (WaterShader's sea)");

        const string D = "Dragon", W = "Swimming", T = "Smoothing", C = "Camera", A = "Sound";
        DragonDiveAngle = Slider(cfg, D, "Dive angle", 15f, 0f, 60f,
            "How steeply your dragon goes under when you press S at the surface (degrees, nose down)");
        DragonDiveSpeed = Slider(cfg, D, "Dive speed", 3f, 0f, 10f,
            "How fast your dragon goes under when you press S at the surface (m/s)");
        PlungeSpeed = Slider(cfg, D, "Plunge speed", 20f, 5f, 30f,
            "Flying into the sea at least this fast, nose down steeply, plunges in; slower, the dragon lands on the water and swims (m/s; dragons fly at 10 to 16, faster diving)");
        PlungeAngle = Slider(cfg, D, "Plunge angle", 30f, 5f, 80f,
            "How steeply (nose down) you have to fly into the sea to plunge in (degrees)");
        DragonSwimSpeed = Slider(cfg, D, "Swim speed under water", 3.5f, 1f, 10f,
            "Your dragon's top speed under water without boosting (m/s)");
        BoostSpeed = Slider(cfg, D, "Boost speed", 8f, 2f, 20f,
            "Your dragon's top speed under water while you hold Space (m/s)");
        BoostAccel = Slider(cfg, D, "Boost acceleration", 6f, 1f, 30f,
            "How quickly holding Space under water speeds your dragon up (m/s each second)");
        WaterDrag = Slider(cfg, D, "Water drag", 5f, 0.5f, 20f,
            "How hard the water slows a dragon going faster than it swims, after a plunge or a boost (higher stops sooner)");
        LandingGlide = Slider(cfg, D, "Glide on landing", 0.35f, 0.05f, 2f,
            "Landing on the water fast, about how long the extra speed lasts before the water takes most of it (seconds)");
        BurstSpeed = Slider(cfg, D, "Burst-out speed", 6f, 1f, 15f,
            "How fast your dragon has to reach the surface to burst out flying; slower, it swims on at the surface (m/s)");
        BurstAngle = Slider(cfg, D, "Burst-out angle", 20f, 0f, 80f,
            "How steeply (nose up) your dragon has to reach the surface to burst out flying (degrees)");
        TakeOffGrace = Slider(cfg, D, "Take-off grace", 1.5f, 0f, 5f,
            "After taking off from the water, how long the dragon can touch it again without landing (seconds)");

        SwimDiveAngle = Slider(cfg, W, "Dive angle", 15f, 0f, 60f,
            "How steeply you go under when you press S at the surface (degrees, head down)");
        SwimDiveSpeed = Slider(cfg, W, "Dive speed", 3.5f, 0f, 8f,
            "How fast you go under when you press S at the surface (m/s; you then slow to the game's swimming speed)");
        SurfaceHold = Slider(cfg, W, "Hold W to come up", 0.25f, 0f, 2f,
            "Under water at the top, how long you hold W before you come up to swim at the surface (seconds)");

        DragonGlide = Slider(cfg, T, "Dragon glide", 0.5f, 0f, 2f,
            "Your dragon gliding between where the game holds it flying and swimming, instead of jumping there (seconds; 0 jumps)");
        AnimationBlend = Slider(cfg, T, "Animation blend", 0.4f, 0f, 2f,
            "Your dragon's pose easing from one animation to the next between flying, swimming and diving (seconds; 0 snaps)");
        CameraGlide = Slider(cfg, T, "Camera glide speed", 1.2f, 0.2f, 10f,
            "How quickly the camera catches up after going under, coming up, taking off or landing (higher is quicker)");
        WavesIn = Slider(cfg, T, "Wave riding fade in", 1.2f, 0f, 5f,
            "How long riding the waves takes to build up once you're swimming at the surface (seconds)");
        WavesOut = Slider(cfg, T, "Wave riding fade out", 0.4f, 0f, 3f,
            "How long riding the waves takes to die away when you leave the surface (seconds)");
        LevelOut = Slider(cfg, T, "Level out on surfacing", 0.5f, 0f, 3f,
            "Coming up on foot, how long your body takes to turn upright (seconds)");

        AmbienceVolume = Slider(cfg, A, "Ambience volume", 0.8f, 0f, 1f,
            "How loud the sound of the sea around you is under water (part of your sound-effects volume)");
        SplashVolume = Slider(cfg, A, "Splash volume", 1f, 0f, 1f,
            "How loud the splashes are going in and out of the water");
    }

    /// <summary>The colour the water goes at full night, as a multiplier (dark, the blue kept most).</summary>
    private static readonly Color NightTint = new(0.07f, 0.10f, 0.18f);

    /// <summary>
    /// The murky colour around you under water, darker the deeper you are, and darker at night: DayNight (or any mod
    /// that sets the shader global <c>_DayNight</c>, 0 day to 1 night) says how dark it is.
    /// </summary>
    internal static Color MurkColor(float depth)
    {
        Color shallow = Color.Lerp(new Color(0.10f, 0.30f, 0.42f), new Color(0.13f, 0.34f, 0.26f), Murk.Value);
        Color murk = shallow * Mathf.Lerp(0.35f, 1f, Mathf.Exp(-Mathf.Max(depth, 0) / 25f));
        float night = Mathf.Clamp01(Shader.GetGlobalFloat("_DayNight")) * NightDarkness.Value;
        return Color.Lerp(murk, murk * NightTint, night);
    }
}
