using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;

namespace BreastPhysics
{
    /// <summary>
    /// Her breasts move more like the real thing: weight, swing and damping by their size, hanging when she is not upright, held by
    /// clothes - and other mods (chains on her nipples) can hold them (<see cref="BreastApi"/>). Only how they look.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BasePlugin
    {
        public const string PluginGuid = "FlanderDev.SFM.BreastPhysics";
        public const string PluginName = "BreastPhysics";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource Logger;
        // public: tunable live with the bridge (game set)
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<float> Frequency, Damping, Inertia, Gravity, Support, Slide, Volume, Longest, MaxAngle, Apart;
        public static ConfigEntry<int> DebugDisable;

        public override void Load()
        {
            Logger = Log;
            Enabled = Config.Bind("General", "Enabled", true, "Breasts move by this mod instead of the game's own physics (applies live).");
            Frequency = Config.Bind("Feel", "Frequency", 2.3f, new ConfigDescription(
                "How fast large breasts swing (times a second; smaller ones faster). Lower = heavier and softer.", new AcceptableValueRange<float>(1f, 6f)));
            Damping = Config.Bind("Feel", "Damping", 0.2f, new ConfigDescription(
                "How quickly a swing dies down (0.05 = long, 0.5 = almost at once).", new AcceptableValueRange<float>(0.02f, 1.5f)));
            Inertia = Config.Bind("Feel", "Bounce", 0.8f, new ConfigDescription("How much her movements make them bounce (0 = not).", new AcceptableValueRange<float>(0f, 2f)));
            Gravity = Config.Bind("Feel", "Gravity", 0.8f, new ConfigDescription("How far they hang when she bends, crawls or lies (0 = not).", new AcceptableValueRange<float>(0f, 2f)));
            Support = Config.Bind("Feel", "ClothesSupport", 1f, new ConfigDescription("How much clothes over them hold them (0 = not).", new AcceptableValueRange<float>(0f, 1f)));
            Slide = Config.Bind("Shape", "Slide", 0.22f, new ConfigDescription(
                "How much of a movement the whole breast slides on her chest (the rest bends and stretches it).", new AcceptableValueRange<float>(0f, 0.6f)));
            Volume = Config.Bind("Shape", "KeepVolume", 0.7f, new ConfigDescription("A breast drawn out gets thinner, one pressed in wider (0 = not, 1 = keeps its volume).", new AcceptableValueRange<float>(0f, 1f)));
            Longest = Config.Bind("Shape", "Longest", 1.45f, new ConfigDescription("How far one can be drawn out (times its length).", new AcceptableValueRange<float>(1.05f, 2f)));
            MaxAngle = Config.Bind("Shape", "MaxAngle", 75f, new ConfigDescription("How far one can be turned aside (degrees).", new AcceptableValueRange<float>(20f, 85f)));
            Apart = Config.Bind("Shape", "Apart", 0.85f, new ConfigDescription("How near the nipples can come to each other (share of their distance at rest).", new AcceptableValueRange<float>(0f, 1f)));
            DebugDisable = Config.Bind("Debug", "Disable", 0, "Bit mask for tests (live): 1 = other mods' pulls.");

            ClassInjector.RegisterTypeInIl2Cpp<BreastController>();
            AddComponent<BreastController>();
            Logger.LogInfo("[SFM-ACCEPT] load: " + PluginName + " " + PluginVersion + " ready (" + (Enabled.Value ? "on" : "off") + ")");
        }
    }
}
