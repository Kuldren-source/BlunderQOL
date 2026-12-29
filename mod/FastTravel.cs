using System;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.CharacterSheet.Map;
using Awaken.TG.Main.Heroes.CharacterSheet.Map.Markers;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace BlunderQOL;

// The game only lets you fast travel from a bonfire and while not overloaded. These lift those two rules and nothing else:
// you can still only go to fast travel points you have found, and combat and water still stop you.
internal static class FastTravel
{
    static ManualLogSource L;
    internal static ConfigEntry<bool> Anywhere, Encumbered;
    static bool _choosing; static int _errors;

    internal static void Load(ConfigFile cfg, ManualLogSource log)
    {
        L = log;
        Anywhere = cfg.Bind("Fast travel", "FromAnywhere", true, "Fast travel from the map wherever you are, not only at a bonfire.");
        Encumbered = cfg.Bind("Fast travel", "WhileEncumbered", true, "Fast travel while carrying too much.");
        var h = new Harmony("blunderqol.fasttravel");
        Patch(h, typeof(MapUI), nameof(MapUI.OnFullyInitialized), null, nameof(MapOpened));
        Patch(h, typeof(MapSceneUI), nameof(MapSceneUI.TryFastTravel), nameof(Choosing), nameof(Chosen));
        Patch(h, typeof(Hero), "get_IsEncumbered", null, nameof(IsEncumbered));
    }

    static void Patch(Harmony h, Type type, string method, string pre, string post)
    {
        try
        {
            h.Patch(AccessTools.Method(type, method), pre == null ? null : new HarmonyMethod(typeof(FastTravel), pre), post == null ? null : new HarmonyMethod(typeof(FastTravel), post));
            L.LogInfo($"Hooked {type.Name}.{method}");
        }
        catch (Exception e) { L.LogError($"Could not hook {type.Name}.{method}: {e}"); }
    }

    static void MapOpened(MapUI __instance)
    {
        if (!Anywhere.Value || _errors >= 5) return;
        try { __instance.AllowFastTravel(); } catch (Exception e) { _errors++; L.LogError(e); }
    }

    // The overload rule is only lifted while the map is asking; everything else still sees the hero as overloaded.
    static bool Choosing(MapSceneUI __instance, MapMarker marker, ref bool __result)
    {
        try { if (Main.Home && Decor.Clicked(__instance, marker)) { __result = true; return false; } } catch (Exception e) { L.LogError(e); }
        _choosing = true; return true;
    }
    static void Chosen() => _choosing = false;
    static void IsEncumbered(ref bool __result) { if (_choosing && Encumbered.Value) __result = false; }
}
