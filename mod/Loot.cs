using System;
using System.Collections.Generic;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.General.StatTypes;
using Awaken.TG.Main.Heroes.Items.Attachments;
using Awaken.TG.Main.Heroes.Items.LootTables;
using Awaken.TG.Main.Locations.Shops.Stocks;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BlunderQOL;

// The rare things on a loot table come up more often. The game decides a drop in two ways: a chance from 0 to 1, or a pick from a list where each entry has a weight.
// For the moment of the roll the rare entries get better odds, then the table is put back as it was. What a table can drop never changes, nothing is saved, and shops keep their own stock.
internal static class Loot
{
    const float Rare = .5f, Scarce = .6f; const int Fine = 100;      // rare: a chance under a half, or a weight under 60% of the list's average
    internal static ConfigEntry<bool> On, Gold; internal static ConfigEntry<float> More, MoreGold; static int _toldGold; static readonly Dictionary<IntPtr, bool> _coins = new();
    static ManualLogSource _log; static bool _hooked; static int _errors, _told, _shop;

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l; On = c.Bind("Loot", "RareMoreOften", true, "Rare entries on loot tables come up more often. Shops are not affected.");
        More = c.Bind("Loot", "HowMuchMoreOften", 10f, new ConfigDescription("How much more often, in percent. 10 turns a 10% drop into 11%, 100 doubles it.", new AcceptableValueRange<float>(0f, 300f)));
        Gold = c.Bind("Loot", "MoreGold", true, "Bodies, chests and the rest of the loot tables hold more gold. Shops, quest rewards and prices are not affected.");
        MoreGold = c.Bind("Loot", "HowMuchMoreGold", 10f, new ConfigDescription("How much more gold, in percent. 10 turns 100 into 110, 100 doubles it.", new AcceptableValueRange<float>(0f, 300f)));
    }

    // Hooked once you are in the world, never while the game starts.
    internal static void Tick()
    {
        if (_hooked || !On.Value && !Gold.Value || Hero.Current == null || Hero.Current.HasBeenDiscarded) return; _hooked = true;
        try
        {
            var h = new Harmony("blunderqol.loot"); HarmonyMethod M(string n) => new(typeof(Loot), n);
            h.Patch(AccessTools.Method(typeof(RestockableStock), nameof(RestockableStock.Restock)), prefix: M(nameof(ShopIn)), finalizer: M(nameof(ShopOut)));
            h.Patch(AccessTools.Method(typeof(LootWithDropChance), nameof(LootWithDropChance.PopLoot)), prefix: M(nameof(ChanceIn)), finalizer: M(nameof(ChanceOut)));
            h.Patch(AccessTools.Method(typeof(LootWeightArray), nameof(LootWeightArray.PopLoot)), prefix: M(nameof(PickIn)), finalizer: M(nameof(PickOut)));
            h.Patch(AccessTools.Method(typeof(ItemSpawningData), nameof(ItemSpawningData.PopLoot)), prefix: M(nameof(CoinsIn)), finalizer: M(nameof(CoinsOut))); _log.LogInfo("Loot ready");
        }
        catch (Exception e) { _log.LogError(e); }
    }

    static bool Active => On.Value && More.Value > 0f && _shop == 0 && _errors < 5;
    static void Oops(Exception e) { _errors++; _log.LogError(e); }
    static void Tell(string s) { if (_told < 12) { _told++; _log.LogInfo(s); } }

    static void ShopIn() => _shop++;
    static void ShopOut() => _shop = Math.Max(0, _shop - 1);

    static void ChanceIn(LootWithDropChance __instance, out float __state)
    {
        __state = -1f;
        try
        {
            if (!Active) return; float c = __instance.chance; if (c <= 0f || c >= Rare) return;
            float to = Mathf.Min(c * (1f + More.Value / 100f), Rare); __state = c; __instance.chance = to; Tell($"Chance {c:0.0000} rolled as {to:0.0000}");
        }
        catch (Exception e) { Oops(e); }
    }
    static void ChanceOut(LootWithDropChance __instance, float __state) { if (__state >= 0f) __instance.chance = __state; }

    static void PickIn(LootWeightArray __instance, out int[] __state)
    {
        __state = null;
        try
        {
            if (!Active) return; var all = __instance.loots; int n = all?.Length ?? 0; if (n < 2) return; var was = new int[n]; long sum = 0; int max = 0; for (int i = 0; i < n; i++) { was[i] = all[i]?.weight ?? 0; sum += was[i]; max = Math.Max(max, was[i]); }
            if (sum <= 0 || sum > 1000000) return; float line = Scarce * sum / n; bool any = false; var to = new int[n];
            for (int i = 0; i < n; i++) { bool rare = was[i] > 0 && was[i] < line && all[i].loot != null && all[i].loot.TryCast<LootEmpty>() == null; any |= rare; to[i] = was[i] * Fine; if (rare) to[i] = Mathf.RoundToInt(to[i] * (1f + More.Value / 100f)); }
            if (!any) return; __state = was; for (int i = 0; i < n; i++) if (all[i] != null) all[i].weight = to[i];
            Tell($"Pick from {n}, weights {string.Join("/", was)} rolled as {string.Join("/", to)}");
        }
        catch (Exception e) { Oops(e); }
    }
    // Gold on a loot table is an item that turns into money when taken, so a bigger pile is all it takes. What doesn't come out even is left to luck: 10% more of a single coin is a second one every tenth time.
    static void CoinsIn(ItemSpawningData __instance, out int __state)
    {
        __state = 0;
        try
        {
            if (!Gold.Value || MoreGold.Value <= 0f || _shop > 0 || _errors >= 5) return; int n = __instance.quantity; if (n <= 0 || !Coins(__instance)) return;
            float want = n * (1f + MoreGold.Value / 100f); int to = (int)want; if (UnityEngine.Random.value < want - to) to++; if (to == n) return; __state = n; __instance.quantity = to; if (_toldGold++ < 12) _log.LogInfo($"Gold {n} rolled as {to}");
        }
        catch (Exception e) { Oops(e); }
    }
    static void CoinsOut(ItemSpawningData __instance, int __state) { if (__state > 0) __instance.quantity = __state; }

    static bool Coins(ItemSpawningData d)
    {
        var t = d.ItemTemplate(null); if (t == null) return false; if (_coins.TryGetValue(t.Pointer, out bool is_)) return is_;
        var spec = t.GetComponentInChildren<ItemToCurrencySpec>(true); var kind = spec == null ? null : spec.Currency; return _coins[t.Pointer] = kind != null && kind.Pointer == CurrencyStatType.Wealth.Pointer;
    }

    static void PickOut(LootWeightArray __instance, int[] __state)
    {
        if (__state == null) return; var all = __instance.loots; for (int i = 0; i < __state.Length; i++) if (all[i] != null) all[i].weight = __state[i];
    }
}

public class LootBehaviour : MonoBehaviour
{
    public LootBehaviour(IntPtr p) : base(p) { }
    void Update() => Loot.Tick();
    void LateUpdate() { LootSpark.Tick(); Stock.Tick(); }
}
