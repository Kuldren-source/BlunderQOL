using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Awaken.TG.Main.Character;
using Awaken.TG.Main.Fights.DamageInfo;
using Awaken.TG.Main.Skills.Passives;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Hook;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace AvalonCombatText;

public enum Motion { Disabled, VerticalUp, VerticalDown, Fountain, Rainfall }
public enum Outline { None, Thin, Thick }
public enum NumberStyle { Full, Commas, Short }

internal static class Plugin
{
    internal static ManualLogSource L;
    internal static ConfigFile Cfg;
    internal static ConfigEntry<bool> Enabled, Overkill, Personal, PersonalOnly, Others, Dots, Icons, BigCrits, SmallHits, Shadow, TypeColor, Filters, LogHits;
    internal static ConfigEntry<float> Speed, Tick, CritScale, X, Y, Size, IconSize, Opacity;
    internal static ConfigEntry<Motion> Ability, AbilityCrit, Weapon, WeaponCrit, Dot, Avoided;
    internal static ConfigEntry<Outline> Edge;
    internal static ConfigEntry<NumberStyle> Style;
    internal static ConfigEntry<string> Font, DefaultColor, HiddenAbilities, HiddenEnemies;
    internal static ConfigEntry<int> MenuKey;

    static ConfigDescription R(string d, float a, float b) => new(d, new AcceptableValueRange<float>(a, b));

    internal static void Load(ConfigFile Config, ManualLogSource Log, BasePlugin host)
    {
        L = Log; Cfg = Config;
        Config.SaveOnConfigSet = false;
        Enabled = Config.Bind("1. General", "Enabled", true, "Show floating combat text.");
        Overkill = Config.Bind("1. General", "DisplayOverkill", true, "On a killing blow, show the full damage and how much of it was more than needed.");
        Personal = Config.Bind("1. General", "PersonalText", false, "Also show damage you take.");
        PersonalOnly = Config.Bind("1. General", "PersonalTextOnly", false, "Show only damage you take.");
        Others = Config.Bind("1. General", "OthersDamage", false, "Also show damage dealt by summons, allies and enemies to each other.");
        Dots = Config.Bind("1. General", "DamageOverTime", true, "Show ticks of bleed, burn, poison and other damage over time.");
        Tick = Config.Bind("1. General", "TickSeconds", 1f, R("The game deals damage over time in tiny slices; they are added up and shown this often.", .25f, 3f));
        Speed = Config.Bind("2. Animations", "Speed", 1f, R("Animation speed.", .5f, 2f));
        Ability = Config.Bind("2. Animations", "Abilities", Motion.Fountain, "Spells and skills.");
        AbilityCrit = Config.Bind("2. Animations", "AbilityCriticals", Motion.VerticalUp, "Critical hits by spells and skills.");
        Weapon = Config.Bind("2. Animations", "Weapons", Motion.Fountain, "Weapon hits.");
        WeaponCrit = Config.Bind("2. Animations", "WeaponCriticals", Motion.VerticalUp, "Critical hits by weapons.");
        Dot = Config.Bind("2. Animations", "DamageOverTime", Motion.Rainfall, "Damage over time ticks.");
        Avoided = Config.Bind("2. Animations", "BlockParry", Motion.Disabled, "Hits that were fully blocked or parried.");
        BigCrits = Config.Bind("2. Animations", "EmbiggenCrits", true, "Critical hits are larger.");
        CritScale = Config.Bind("2. Animations", "CritScale", 1.5f, R("How much larger.", 1f, 3f));
        SmallHits = Config.Bind("2. Animations", "ShrinkSmallHits", true, "Hits well below your average are smaller.");
        Font = Config.Bind("3. Appearance", "Font", "", "Name of one of the game's fonts. Empty = a plain, easy to read one.");
        Edge = Config.Bind("3. Appearance", "Outline", Outline.Thin, "Outline around the text.");
        Shadow = Config.Bind("3. Appearance", "TextShadow", true, "Shadow behind the text.");
        TypeColor = Config.Bind("3. Appearance", "UseDamageTypeColor", true, "Colour numbers by damage type.");
        DefaultColor = Config.Bind("3. Appearance", "DefaultColor", "FFEB00", "Colour used when damage type colours are off.");
        Icons = Config.Bind("3. Appearance", "Icons", true, "Show the icon of the ability, weapon or effect that did the damage.");
        IconSize = Config.Bind("3. Appearance", "IconSize", 1f, R("Icon size compared to the text.", .5f, 2f));
        Size = Config.Bind("3. Appearance", "TextSize", 32f, R("Text size.", 14f, 72f));
        Opacity = Config.Bind("3. Appearance", "Opacity", 1f, R("Text opacity.", .2f, 1f));
        X = Config.Bind("3. Appearance", "XOffset", 0f, R("Moves the text sideways.", -75f, 75f));
        Y = Config.Bind("3. Appearance", "YOffset", 20f, R("Moves the text up or down.", -75f, 75f));
        Style = Config.Bind("3. Appearance", "Numbers", NumberStyle.Short, "Full = 126307, Commas = 126,307, Short = 126k.");
        Filters = Config.Bind("4. Filters", "Enabled", true, "Use the two lists below.");
        HiddenAbilities = Config.Bind("4. Filters", "HiddenAbilities", "", "Abilities and weapons to leave out, separated by ;");
        HiddenEnemies = Config.Bind("4. Filters", "HiddenEnemies", "", "Enemies to leave out, separated by ;");
        MenuKey = Config.Bind("5. Keys", "MenuKey", 0x79, "Windows virtual-key code of the settings menu key. 121 = F10.");
        LogHits = Config.Bind("6. Troubleshooting", "LogHits", false, "Write every number to BepInEx/LogOutput.log.");
        Config.Save();

        host.AddComponent<CombatTextBehaviour>();
        Hooks.Install();
        L.LogInfo("Combat text loaded, settings menu on key " + MenuKey.Value);
    }
}

// Every hook swallows and counts its own exceptions: one escaping into the game's code could break it.
internal static unsafe class Hooks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void AfterDamage(IntPtr self, IntPtr outcome, IntPtr method);
    static AfterDamage _mine, _original;          // static so they are never collected
    static INativeDetour _detour;
    static int _offDamage, _offAmount, _offMods, _errors;
    static PassiveDamageOverTime _ticking;
    static bool _landed;

    internal static bool Broken => _errors >= 10;

    internal static void Safely(Action a)
    {
        if (Broken) return;
        try { a(); }
        catch (Exception e) { Plugin.L.LogError(e); if (++_errors == 10) Plugin.L.LogError("Too many errors, combat text is off for this session."); }
    }

    internal static void Install()
    {
        // The result of a hit is a struct holding object references. It is read straight from the game's memory rather than converted.
        try
        {
            var info = Il2CppClassPointerStore<DamageOutcome>.NativeClassPtr;
            int Off(string f)
            {
                var p = IL2CPP.GetIl2CppField(info, $"<{f}>k__BackingField");
                if (p == IntPtr.Zero) throw new Exception("DamageOutcome has no " + f);
                return (int)IL2CPP.il2cpp_field_get_offset(p) - 2 * IntPtr.Size;   // offsets count the header of a boxed struct
            }
            _offDamage = Off("Damage"); _offAmount = Off("FinalAmount"); _offMods = Off("DamageModifiersInfo");
            var mi = AccessTools.Method(typeof(HealthElement), nameof(HealthElement.AfterHealthDecreaseEvents));
            var ptr = *(IntPtr*)(IntPtr)Il2CppInterop.Common.Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(mi).GetValue(null);
            _mine = OnAfterDamage;
            _detour = INativeDetour.CreateAndApply(ptr, _mine, out _original);
            Plugin.L.LogInfo($"Hooked damage results ({_offDamage:X}, {_offAmount:X}, {_offMods:X})");
        }
        catch (Exception e) { Plugin.L.LogError("Could not hook damage results: " + e); }
        var h = new Harmony("avaloncombattext");
        Patch(h, typeof(PassiveDamageOverTime), nameof(PassiveDamageOverTime.ChangeStatValue), nameof(TickStart), nameof(TickEnd));
        Patch(h, typeof(HealthElement), nameof(HealthElement.OnDamage), nameof(HitStart), nameof(HitEnd));
    }

    static void Patch(Harmony h, Type type, string method, string pre, string post)
    {
        try
        {
            h.Patch(AccessTools.Method(type, method), new HarmonyMethod(typeof(Hooks), pre), new HarmonyMethod(typeof(Hooks), post));
            Plugin.L.LogInfo($"Hooked {type.Name}.{method}");
        }
        catch (Exception e) { Plugin.L.LogError($"Could not hook {type.Name}.{method}: {e}"); }
    }

    static void OnAfterDamage(IntPtr self, IntPtr outcome, IntPtr method)
    {
        _landed = true;
        if (!Broken && outcome != IntPtr.Zero)
            try
            {
                var damage = *(IntPtr*)(outcome + _offDamage);
                var amount = *(float*)(outcome + _offAmount);
                var mods = (byte*)(outcome + _offMods);     // finisher, critical, ... sneak at 8, weakspot at 10, backstab at 18
                bool crit = mods[1] != 0 || mods[0x10] != 0 || mods[8] != 0 || mods[0x18] != 0;
                if (damage != IntPtr.Zero && amount > 0f) { var d = new Damage(damage); BlunderQOL.Standing.Hit(d); Hits.Landed(d, amount, crit, _ticking); }
            }
            catch (Exception e) { Safely(() => throw new Exception("hit", e)); }
        _original(self, outcome, method);
    }

    internal static void TickStart(PassiveDamageOverTime __instance) => _ticking = __instance;
    internal static void TickEnd() => _ticking = null;
    internal static void HitStart() => _landed = false;
    internal static void HitEnd(Damage damage)
    {
        if (_landed || damage == null || Plugin.Avoided.Value == Motion.Disabled) return;
        Safely(() => { if (damage.IsParried) Hits.Avoided(damage, "Parried"); else if (damage.IsBlocked) Hits.Avoided(damage, "Blocked"); });
    }
}
