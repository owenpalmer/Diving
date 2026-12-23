using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;

namespace SoDMods.Diving;

/// <summary>
/// Swimming under the sea. S or ↓ while swimming at the surface dives into the game's own underwater swimming (its
/// animation, bubbles and camera, as in Underwater Vanaheim) anywhere in the sea; the water around you turns murky,
/// the camera passes through the surface, and swimmers at the surface ride WaterShader's waves. See <see cref="Diver"/>.
/// </summary>
[BepInPlugin(Guid, Name, Version)]
public class Plugin : BaseUnityPlugin
{
    public const string Guid = "sodmods.diving";
    public const string Name = "Diving";
    public const string Version = "0.1.0";

    private static ManualLogSource log;
    /// <summary>Works in a hot-reloaded copy too (whose Awake never runs).</summary>
    internal static ManualLogSource Log => log ??= BepInEx.Logging.Logger.CreateLogSource(Name);

    private void Awake()
    {
        log = Logger;
        Diver.Install(Config);
    }

    // Mods tab switch: off puts everything back as the game had it.
    private void OnModDisable() => Diver.Uninstall();

    private void OnModEnable() => Diver.Install(Config);
}

/// <summary>`sod reload Diving`: undo the previous version (its own undo), install this one.</summary>
public static class HotReload
{
    public static string Run() => Diver.Install(Chainloader.PluginInfos.TryGetValue(Plugin.Guid, out var info) && info.Instance != null
        ? info.Instance.Config
        // not installed yet (first try-out before a restart): its own config file, as the plugin would have
        : new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, Plugin.Guid + ".cfg"), true));
}
