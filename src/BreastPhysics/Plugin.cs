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
        public const string PluginVersion = "1.1.0";

        internal static ManualLogSource Logger;
        // public: tunable live with the bridge (game set)
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<float> Frequency, Damping, Inertia, Gravity, Support, Slide, Volume, Longest, MaxAngle, Apart;
        public static ConfigEntry<int> DebugDisable;
        public static ConfigEntry<bool> NippleBones, LocalPull, NormalMap;
        public static ConfigEntry<float> RestingShape, AreolaRise, NippleGive, NippleStretch, Tent, SkinDetail, EdgeMm;
        public static ConfigEntry<int> RefineLevels, TextureSize;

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
            NippleBones = Config.Bind("Nipple", "Rebuild", true,
                "Rebuild her body mesh in memory with an areola and a nipple bone on each breast and finer skin round them: needed for the nipples' own pull, " +
                "the areola's rise and the repainted areola (a second's pause when she first appears; applies live).");
            RestingShape = Config.Bind("Nipple", "RestingShape", 45f, new ConfigDescription(
                "How much her nipples stand out at least while her breasts are bare (the game's own nipple shape, 0 - 100; the game raises it further " +
                "when it wants; 0 = as the game has it; applies live).", new AcceptableValueRange<float>(0f, 100f)));
            AreolaRise = Config.Bind("Nipple", "AreolaRise", 60f, new ConfigDescription(
                "How much the areola rises a little above the breast (0 - 100; up to about 0.8 mm; applies live).", new AcceptableValueRange<float>(0f, 100f)));
            LocalPull = Config.Bind("Nipple", "LocalPull", true, "A pull at a nipple draws the nipple out and the areola into a cone before the breast follows (applies live).");
            NippleGive = Config.Bind("Nipple", "Give", 0.55f, new ConfigDescription(
                "Share of a small pull that the nipple and areola take themselves (the breast takes the rest; applies live).", new AcceptableValueRange<float>(0.1f, 1f)));
            NippleStretch = Config.Bind("Nipple", "Stretch", 1f, new ConfigDescription(
                "How far the nipple and areola can be drawn out (1 = about 6 and 9 mm for the default nipples; applies live).", new AcceptableValueRange<float>(0f, 2.5f)));
            RefineLevels = Config.Bind("Nipple", "Refine", 2, new ConfigDescription(
                "How much finer the skin is made round the nipples (0 = as modelled, 1 = round the areola, 2 = and the nipple again; rebuilds).", new AcceptableValueRange<int>(0, 2)));
            Tent = Config.Bind("Nipple", "Cone", 2.2f, new ConfigDescription(
                "How wide the cone of a pulled areola reaches, times the areola's radius (rebuilds).", new AcceptableValueRange<float>(1.4f, 3.5f)));
            SkinDetail = Config.Bind("Skin", "Detail", 0.8f, new ConfigDescription(
                "Repaints the areolas on her skin texture: a defined edge, a nipple a shade deeper with a fine grain, small bumps (0 = the game's texture; " +
                "the amount of detail; applies live, repaints).", new AcceptableValueRange<float>(0f, 1f)));
            EdgeMm = Config.Bind("Skin", "EdgeMm", 1.2f, new ConfigDescription(
                "How wide the areola's edge is (mm for the default size; the game's is about 4 - 8 mm, blurred; applies live, repaints).", new AcceptableValueRange<float>(0.3f, 6f)));
            TextureSize = Config.Bind("Skin", "TextureSize", 4096, new ConfigDescription(
                "Size of the repainted skin texture (the game's is 2048; 4096 makes the areolas sharper and takes ~85 MB of video memory instead of ~21; repaints).",
                new AcceptableValueList<int>(2048, 4096)));
            NormalMap = Config.Bind("Skin", "Bumps", true, "Small bumps on the areola catch the light (a normal map; applies live, repaints).");
            DebugDisable = Config.Bind("Debug", "Disable", 0, "Bit mask for tests (live): 1 = other mods' pulls.");

            ClassInjector.RegisterTypeInIl2Cpp<BreastController>();
            AddComponent<BreastController>();
            Logger.LogInfo("[SFM-ACCEPT] load: " + PluginName + " " + PluginVersion + " ready (" + (Enabled.Value ? "on" : "off") + ")");
        }
    }
}
