using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace BlunderQOL;

// Each part keeps its own settings file and its own error handling, so one failing does not take the others with it.
// The soft dependencies make the separate mods load first, so a part is left out when its separate version is still installed.
[BepInPlugin("blunderqol", "BlunderQOL", Version)]
[BepInDependency("avalonclock", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("avaloncombattext", BepInDependency.DependencyFlags.SoftDependency)]
public partial class Main : BasePlugin
{
    internal const string Version = "1.0.9";
    internal static ManualLogSource L;
    internal static bool Clock, Text, Travel, Bags, XP, Tracking, Face, Tasks, Bow, Gather, Home, Drops, Rep;

    partial void Extras();

    public override void Load()
    {
        L = Log;
        Clock = Part("Clock", "avalonclock", (c, l) => AvalonClock.Plugin.Load(c, l, this));
        Extras();
        Text = Part("CombatText", "avaloncombattext", (c, l) => AvalonCombatText.Plugin.Load(c, l, this));
        Travel = Part("FastTravel", null, FastTravel.Load);
        Bags = Part("Windows", null, (c, l) => { Windows.Load(c, l); AddComponent<WindowsBehaviour>(); });
        XP = Part("XPBar", null, (c, l) => { XPBar.Load(c, l); AddComponent<XPBehaviour>(); });
        Tracking = Part("Tracking", null, (c, l) => { Track.Load(c, l); AddComponent<TrackBehaviour>(); });
        Face = Part("Portrait", null, (c, l) => { Portrait.Load(c, l); AddComponent<PortraitBehaviour>(); });
        Bow = Part("BowRing", null, (c, l) => { BowRing.Load(c, l); AddComponent<BowBehaviour>(); });
        Gather = Part("Gathering", null, (c, l) => { Gathering.Load(c, l); AddComponent<GatheringBehaviour>(); });
        Home = Part("House", null, (c, l) => { House.Load(c, l); AddComponent<HouseBehaviour>(); Decor.Load(c, l); AddComponent<DecorBehaviour>(); });
        Drops = Part("Loot", null, (c, l) => { Loot.Load(c, l); LootSpark.Load(c, l); AddComponent<LootBehaviour>(); });
        Rep = Part("Standing", null, (c, l) => { Standing.Load(c, l); AddComponent<StandingBehaviour>(); });
        Tasks = Part("Quests", null, (c, l) => { Quests.Load(c, l); AddComponent<QuestsBehaviour>(); });
        try { ModList.Write(Version); } catch (Exception e) { L.LogWarning("Not listed in the game's Mod Manager: " + e.Message); }
        try { Options.Install(); AddComponent<OptionsBehaviour>(); }
        catch (Exception e) { L.LogError("Settings will not appear in the game's Other tab: " + e); }
        L.LogInfo("BlunderQOL loaded");
    }

    bool Part(string name, string old, Action<ConfigFile, ManualLogSource> load)
    {
        try
        {
            if (old != null && IL2CPPChainloader.Instance.Plugins.ContainsKey(old))
            {
                L.LogWarning($"The separate mod {old} is installed too, so {name} is left to it. Delete its folder from BepInEx/plugins to use the one in BlunderQOL.");
                return false;
            }
            var path = Path.Combine(Paths.ConfigPath, "BlunderQOL", name + ".cfg");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var before = old == null ? null : Path.Combine(Paths.ConfigPath, old + ".cfg");
            if (before != null && !File.Exists(path) && File.Exists(before)) { File.Copy(before, path); L.LogInfo($"Kept your settings from {old}"); }
            load(new ConfigFile(path, true, MetadataHelper.GetMetadata(this)), BepInEx.Logging.Logger.CreateLogSource("BlunderQOL " + name));
            return true;
        }
        catch (Exception e) { L.LogError($"{name} did not start: {e}"); return false; }
    }
}
