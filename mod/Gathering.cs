using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Character;
using Awaken.TG.Main.Fights.DamageInfo;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.Items;
using Awaken.TG.Main.Heroes.Items.Attachments;
using Awaken.TG.Main.Locations.Actions;
using Awaken.TG.Main.Memories;
using Awaken.TG.Main.Timing;
using Awaken.TG.MVC;
using Awaken.TG.MVC.Events;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BlunderQOL;

// A skill of our own. Its experience is one number kept in the save itself, so every character and every save has its own.
internal class Craft
{
    internal const int Most = 100; internal static readonly int[] Steps = { 25, 50, 70, 100 };
    internal string Name, Key, Gives; internal int Each = 1; internal string[] Perks; internal Func<ToolType> Tool; string _icon; float _nextIcon;

    static ContextualFacts Facts => World.Services?.Get<GameplayMemory>()?.Context("BlunderQOL");
    internal float XP { get => Facts?.Get<float>(Key, 0f) ?? 0f; private set => Facts?.Set<float>(Key, value, new Il2CppReferenceArray<IModel>(0)); }
    internal static float Need(int level) => 10f + .9f * level;

    // Level and the part of the next one, as one number.
    internal float Total { get { float left = XP; for (int l = 0; l < Most; l++) { float n = Need(l); if (left < n) return l + left / n; left -= n; } return Most; } }
    internal int Level => Mathf.FloorToInt(Total + .0001f);
    internal int Extra { get { int l = Level; return Each * Steps.Count(s => l >= s); } }

    internal void Learn(float xp) { if (Level < Most) XP += xp; }

    // Its picture is the tool's own, once you carry one.
    internal string Icon()
    {
        if (_icon != null) return IconStore.Get(_icon) != null ? _icon : _icon = Ask(); if (Time.unscaledTime < _nextIcon) return null; _nextIcon = Time.unscaledTime + 3f; return _icon = Ask();
    }
    string Ask()
    {
        var all = Hero.Current?.HeroItems?.OwnedItems; var want = Tool(); if (all == null || want == null) return null;
        for (int i = 0; i < all.Count; i++) { var it = all[i]; if (it == null || it.HasBeenDiscarded || it.IsArrow || it.IsCrafting) continue; var t = it.TryGetElement<Tool>(); if (t?.Type != null && t.Type.Pointer == want.Pointer && it.Icon != null && it.Icon.IsSet) return IconStore.Request(it.Icon); }
        return null;
    }

    internal string About()
    {
        int level = Level, next = Steps.FirstOrDefault(s => s > level); var s = $"Level {level} of {Most}\n" + (level >= Most ? "As high as it goes" : $"{(Total - level) * 100f:0}% of the way to level {level + 1}") + "\n";
        for (int i = 0; i < Steps.Length; i++) s += $"\n<color={(level >= Steps[i] ? "#7BD66B" : "#8A857A")}>{Steps[i]}: {(i + 1) * Each} extra {Gives}{Perks[i]}</color>";
        return next == 0 ? s : s + $"\n\n{next - level} levels to the next one";
    }
}

// Mining and woodcutting: what you break teaches you, and at 25, 50, 70 and 100 each vein gives one more ore and each piece of wood two more. A master miner also needs one less hit.
// Along the way a miner senses veins nearby, and a woodcutter's blocks restock faster.
internal static class Gathering
{
    internal static ConfigEntry<bool> On; internal static ConfigEntry<bool> Sense; internal static ConfigEntry<float> Speed; static ManualLogSource _log; static int _errors, _told;
    internal static readonly Craft Mining = new() { Name = "Mining", Key = "Mining", Gives = "ore", Perks = new[] { ", and veins nearby show on the minimap", "", "", ", one less hit, and a 1 in 10 chance of double" }, Tool = () => ToolType.Mining }, Wood = new() { Name = "Woodcutting", Key = "Woodcutting", Gives = "wood", Each = 2, Perks = new[] { "", "", ", and logs come back in half the time", "" }, Tool = () => ToolType.Lumbering };
    internal static readonly Craft[] All = { Mining, Wood }; internal static bool Live => Main.Gather && On.Value && _errors < 5;

    const float PerHit = 7f;
    static readonly List<(ItemTemplate, int)> _got = new(); static int _oreFrame = -1, _chops; static float _chopUntil; static bool _giving;

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l; On = c.Bind("Gathering", "Enabled", true, "Mining and Woodcutting as skills. One more ore or two more wood at each of 25, 50, 70 and 100, and at 100 a vein takes one less hit.");
        Sense = c.Bind("Gathering", "OreSense", true, "From Mining level 25, veins nearby show on the minimap.");
        Speed = c.Bind("Gathering", "LearningSpeed", 1f, new ConfigDescription("How fast both skills rise.", new AcceptableValueRange<float>(.25f, 5f)));
    }

    // Not while the game starts: touching the inventory's code that early breaks it for the whole session, and then no save will load.
    static bool _hooked;
    static void Hook()
    {
        if (_hooked || _errors >= 5 || Hero.Current?.HeroItems == null) return; _hooked = true;
        try { Patches(); _log.LogInfo("Mining and Woodcutting ready"); } catch (Exception e) { _errors = 5; _log.LogError(e); }
    }

    static void Patches()
    {
        var h = new Harmony("blunderqol.gathering"); HarmonyMethod Of(string n) => new(typeof(Gathering), n);
        h.Patch(AccessTools.DeclaredMethod(typeof(ToolInteractAction), nameof(ToolInteractAction.OnTakingDamageHook)), postfix: Of(nameof(Hit)));
        h.Patch(AccessTools.DeclaredMethod(typeof(LootInteractAction), nameof(LootInteractAction.AddItemsToAttacker)), prefix: Of(nameof(Breaking)), postfix: Of(nameof(Broke)));
        h.Patch(AccessTools.DeclaredMethod(typeof(LumberingAction), nameof(LumberingAction.BeforeDeathHook)), prefix: Of(nameof(Chopped)));
        h.Patch(AccessTools.DeclaredMethod(typeof(HeroItems), nameof(HeroItems.Add), new[] { typeof(Item), typeof(bool) }), prefix: Of(nameof(Added)));
    }

    static void Try(Action a) { if (!Live) return; try { a(); } catch (Exception e) { _log.LogError(e); if (++_errors >= 5) _log.LogError("Mining and Woodcutting are off for this session."); } }

    static Craft Of(ToolInteractAction a) { var t = a.RequiredToolType; return t == null ? null : All.FirstOrDefault(c => c.Tool()?.Pointer == t.Pointer); }
    static bool Mine(ICharacterInventory inv) => inv != null && Hero.Current?.HeroItems != null && inv.Pointer == Hero.Current.HeroItems.Pointer;

    // Every swing takes one from a vein. A master's swing takes the last two together.
    static void Hit(ToolInteractAction __instance, HookResult<HealthElement, Damage> __0) => Try(() =>
    {
        var craft = Of(__instance); if (craft == null || craft.Level < Craft.Most) return; var d = __0.Value; if (d == null || !__instance.IsInteractionDamage(d) || d.DamageDealer?.TryCast<Hero>() == null) return;
        float left = __instance._alive?.Health?.ModifiedValue ?? 0f; if (left > 1.01f && left <= 2.01f) d.RawData.AddLinearModifier(1f);
    });

    static void Breaking() { _got.Clear(); _oreFrame = Time.frameCount; }

    static void Broke(LootInteractAction __instance, ICharacterInventory __0)
    {
        _oreFrame = -1;
        Try(() => { var craft = Of(__instance); if (craft == null || !Mine(__0)) return; var what = _got.Where(g => g.Item1 != null).OrderByDescending(g => g.Item1.IsCrafting).ThenByDescending(g => g.Item2).FirstOrDefault(); Give(craft, what.Item1, what.Item2); Teach(craft, 3); });
        _got.Clear();
    }

    // Wood is handed over a moment after the chop, so the bonus waits for it.
    static void Chopped(LumberingAction __instance, HookResult<HealthElement, Damage> __0) => Try(() =>
    {
        if (Of(__instance) != Wood || __0.Value?.DamageDealer?.TryCast<Hero>() == null) return;
        _chops = Time.time > _chopUntil ? 1 : _chops + 1; _chopUntil = Time.time + 5f; Teach(Wood, 3);
    });

    static void Added(Item __0)
    {
        if (_giving || __0 == null || _oreFrame != Time.frameCount && (_chops == 0 || Time.time > _chopUntil)) return;
        Try(() =>
        {
            var t = __0.Template; if (t == null) return; if (_oreFrame == Time.frameCount) { _got.Add((t, __0.Quantity)); return; }
            if (!t.IsCrafting && (t.IsEquippable || t.IsConsumable || t.IsReadable || t.IsArrow)) return; _chops--; Later.Add(t);
        });
    }
    static readonly List<ItemTemplate> Later = new();

    // Wood found by Added is answered here, once the game is done putting it away.
    internal static void Tick() { Hook(); if (!_hooked) return; if (Time.unscaledTime >= _nextLook) { _nextLook = Time.unscaledTime + 1f; Try(Look); } if (Later.Count == 0) return; var now = Later.ToArray(); Later.Clear(); foreach (var t in now) Try(() => Give(Wood, t)); }

    internal static readonly List<Vector3> Veins = new(); static float _nextLook; static bool _toldVeins; const float Near = 60f, Wait = 6f;

    // Once a second: which veins are near, and that no chopping block keeps a good woodcutter waiting long.
    static void Look()
    {
        Veins.Clear(); var hero = Hero.Current; if (hero == null || hero.HasBeenDiscarded || World.Services == null) return;
        if (Sense.Value && Mining.Level >= Craft.Steps[0])
        {
            var at = hero.Coords;
            foreach (var a in World.All<LootInteractAction>().ToArraySlow())
            {
                if (a == null || a.HasBeenDiscarded || Of(a) != Mining || a._alive == null || !a._alive.IsAlive) continue; var place = a.ParentModel; if (place == null || place.HasBeenDiscarded) continue;
                var p = place.Coords; if ((p - at).sqrMagnitude < Near * Near) Veins.Add(p);
            }
            if (!_toldVeins && Veins.Count > 0) { _toldVeins = true; _log.LogInfo($"Ore sense: {Veins.Count} veins near"); }
        }
        if (Wood.Level >= Craft.Steps[2])
        {
            var clock = World.Any<GameRealTime>(); if (clock == null) return; var latest = clock.WeatherTime + Il2CppSystem.TimeSpan.FromHours(Wait);
            foreach (var b in World.All<LumberingAction>().ToArraySlow()) if (b != null && !b.HasBeenDiscarded && b._restoreListener != null && b._nextRestoreTime > latest) { b._nextRestoreTime = latest; if (_told++ < 8) _log.LogInfo("A chopping block restocks sooner"); }
        }
    }

    static void Teach(Craft c, int hits) { int before = c.Level; c.Learn(PerHit * hits * Speed.Value); if (_told++ < 8 || c.Level != before) _log.LogInfo($"{c.Name}: level {c.Total:0.00}"); }

    static void Give(Craft c, ItemTemplate what, int had = 0)
    {
        int extra = c.Extra; if (what != null && c == Mining && c.Level >= Craft.Most && UnityEngine.Random.value < .1f) { extra += had + extra; _log.LogInfo("Motherlode"); }      // twice all of it, the bonus included
        if (what != null && extra > 0) { _giving = true; try { ItemUtils.ChangeQuantity(what, Hero.Current.HeroItems.Cast<IInventory>(), extra, null, null); } finally { _giving = false; } }
        if (_told++ < 8) _log.LogInfo($"{c.Name}: {(what == null ? "nothing dropped" : Gear.Clean((string)what.ItemName))}, {extra} extra");
    }
}

public class GatheringBehaviour : MonoBehaviour
{
    public GatheringBehaviour(IntPtr p) : base(p) { }
    void Update() => Gathering.Tick();
}
