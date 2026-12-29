using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Awaken.TG.Main.Character;
using Awaken.TG.Main.Fights.DamageInfo;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.Items;
using Awaken.TG.Main.Heroes.Items.Loadouts;
using Awaken.TG.Main.Locations.Shops;
using Awaken.TG.Main.Locations.Shops.Tabs;
using AvalonCombatText;
using UnityEngine;

namespace BlunderQOL;

internal enum Sort { All, Weapons, Armor, Supplies, Crafting, Books, Other }

// What a window needs to know about one item. Details are read only when the mouse is over it.
internal class Cell
{
    internal string Name = "", IconId; internal int Count = 1, Rank; internal bool Worn, Starred; internal Sort Sort = Sort.Other; internal Color Tint = Color.gray;
    internal Action Click; internal Func<string> Details; internal Func<Cell> Versus;
}

internal class Sale { internal Item Item; internal Cell Cell; internal int Grade, Price; internal bool Keep; }

internal class Sheet { internal readonly Dictionary<string, Cell> Worn = new(); internal readonly List<(string, string)> Stats = new(); internal int Loadout, Loadouts; internal Action<int> Pick; }

// Reads the hero's bag and gear, and uses items the way the game's own bag does.
internal static class Gear
{
    internal static readonly string[] LeftSlots = { "Helmet", "Amulet", "Back", "Cuirass", "Gauntlets", "Greaves", "Boots" }, RightSlots = { "Ring 1", "Ring 2", "Quick 1", "Quick 2", "Quick 3", "Throwable" }, HandSlots = { "Main Hand", "Off Hand", "Quiver" };

    static EquipmentSlotType Slot(string n) => n switch
    {
        "Helmet" => EquipmentSlotType.Helmet, "Amulet" => EquipmentSlotType.Amulet, "Back" => EquipmentSlotType.Back, "Cuirass" => EquipmentSlotType.Cuirass, "Gauntlets" => EquipmentSlotType.Gauntlets,
        "Greaves" => EquipmentSlotType.Greaves, "Boots" => EquipmentSlotType.Boots, "Ring 1" => EquipmentSlotType.Ring1, "Ring 2" => EquipmentSlotType.Ring2, "Quick 1" => EquipmentSlotType.FoodQuickSlot,
        "Quick 2" => EquipmentSlotType.QuickSlot2, "Quick 3" => EquipmentSlotType.QuickSlot3, "Throwable" => EquipmentSlotType.Throwable, "Main Hand" => EquipmentSlotType.MainHand, "Off Hand" => EquipmentSlotType.OffHand, _ => EquipmentSlotType.Quiver
    };

    internal static List<Cell> Bag(out string foot)
    {
        var hero = Hero.Current; var cells = new List<Cell>(); foot = "";
        if (hero == null) return cells;
        var all = new Il2CppSystem.Collections.Generic.List<Item>(hero.HeroItems.Items);
        for (int i = 0; i < all.Count; i++)
        {
            var it = all[i];
            if (it == null || it.HasBeenDiscarded || it.HiddenOnUI || it.IsDefaultFists || it.IsStashed) continue;
            cells.Add(Of(it));
        }
        foot = $"{cells.Count} Items";
        return cells.OrderBy(c => c.Sort).ThenByDescending(c => c.Rank).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static (float now, float most, int coins) Load()
    {
        var hero = Hero.Current; return hero == null ? (0f, 1f, 0) : (hero.HeroItems.CurrentWeight, hero.HeroStats.EncumbranceLimit.ModifiedValue, Mathf.RoundToInt(hero.Wealth.ModifiedValue));
    }

    // What the open shop buys and you could spare. Anything worn, in a loadout, starred, locked, stolen, unidentified or for a quest is left out.
    internal static List<Sale> ForSale(ShopSellUI shop)
    {
        var list = new List<Sale>(); var all = new Il2CppSystem.Collections.Generic.List<Item>(shop.Items);
        for (int i = 0; i < all.Count; i++)
        {
            var it = all[i]; if (!CanSell(it)) continue;
            int grade = Array.FindIndex(Grades(), g => it.Quality != null && g.Pointer == it.Quality.Pointer); if (grade < 0) continue;
            var c = Of(it); c.Worn = false; c.Details = () => About(it, null, false, false); list.Add(new Sale { Item = it, Cell = c, Grade = grade, Price = TradeUtils.Price(shop.Seller, shop.Buyer, it, it.Quantity) });
        }
        return list.OrderByDescending(s => s.Price).ToList();
    }

    internal static bool CanSell(Item it) =>
        it != null && !it.HasBeenDiscarded && it.IsSellable && !IsAmmo(it) && !it.IsEquipped && !it.Favourite && !it.Locked && !it.HiddenOnUI && !it.IsQuestItem && !it.IsQualityQuest && !it.IsStolen && !it.IsUnidentified && !it.IsKey && !it.IsDefaultFists && !ItemUtils.IsUsedInLoadout(it);

    // Arrows and things you throw are never swept up in bulk, whatever is ticked.
    internal static bool IsAmmo(Item it) => it.IsArrow || it.IsThrowable;

    // What you take into a fight stays with you: meals, potions, oils and the like. Raw food that is cooked with can still go.
    static bool IsForFights(Item it) => it.IsDish || it.IsPotion || it.IsBuffApplier || (it.IsConsumable || it.IsEdible) && !it.IsCrafting && !it.IsCookingComponent && !it.IsAlchemyComponent && !it.IsReadable && !it.IsRecipe;

    internal static bool CanStash(Item it) =>
        it != null && !it.HasBeenDiscarded && it.IsStashable && !IsAmmo(it) && !IsForFights(it) && !it.IsEquipped && !it.Favourite && !it.Locked && !it.HiddenOnUI && !it.IsQuestItem && !it.IsQualityQuest && !it.IsKey && !it.IsDefaultFists && !ItemUtils.IsUsedInLoadout(it);

    internal static List<Sale> ForStash(Awaken.TG.Main.Heroes.Storage.HeroStorageTabUI put)
    {
        var list = new List<Sale>(); var all = new Il2CppSystem.Collections.Generic.List<Item>(put.Items);
        foreach (var it in all)
        {
            if (!CanStash(it)) continue; int grade = Array.FindIndex(Grades(), g => it.Quality != null && g.Pointer == it.Quality.Pointer); if (grade < 0) continue;
            var c = Of(it); c.Worn = false; c.Details = () => About(it, null, false, false); list.Add(new Sale { Item = it, Cell = c, Grade = grade });
        }
        return list.OrderBy(s => s.Cell.Sort).ThenBy(s => s.Cell.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static ItemQuality[] Grades() => new[] { ItemQuality.Garbage, ItemQuality.Weak, ItemQuality.Normal, ItemQuality.Magic };
    internal static string GradeName(ItemQuality q) => Clean((string)q.DisplayName);

    internal static Sheet Doll()
    {
        var s = new Sheet(); var hero = Hero.Current; if (hero == null) return s;
        var inv = hero.Inventory;
        foreach (var n in LeftSlots.Concat(RightSlots).Concat(HandSlots))
        {
            var it = CharacterInventoryExtension.EquippedItem(inv, Slot(n));
            if (it != null && !it.HasBeenDiscarded && !it.IsDefaultFists) { var c = Of(it); c.Versus = null; s.Worn[n] = c; }
        }
        void Pool(string n, float now, float max) => s.Stats.Add((n, $"{Mathf.CeilToInt(now)} / {Mathf.RoundToInt(max)}"));
        s.Stats.Add(("Level", $"{hero.Level.ModifiedValue:0}"));
        Pool("Health", hero.Health.ModifiedValue, hero.MaxHealth.ModifiedValue); Pool("Mana", hero.Mana.ModifiedValue, hero.MaxMana.ModifiedValue); Pool("Stamina", hero.Stamina.ModifiedValue, hero.MaxStamina.ModifiedValue);
        s.Stats.Add(("Armor", $"{hero.ArmorValue():0}"));
        var hand = hero.MainHandItem; string hits = "-";
        try { if (hand != null && hand.IsWeapon && !hand.IsShield) { var d = Damage.PreCalculateDealtDamage(hero.Cast<ICharacter>(), hand); hits = $"{d.min:0} - {d.max:0}"; } } catch (Exception e) { Windows.Warn("hero damage", e); }
        s.Stats.Add(("Damage", hits));
        s.Stats.Add(("Critical Chance", $"{hero.HeroStats.CriticalChance.ModifiedValue * 100f:0.#}%"));
        s.Stats.Add(("Critical Damage", $"x{hero.HeroStats.CriticalDamageMultiplier.ModifiedValue:0.##}"));
        s.Stats.Add(("Weight", $"{hero.HeroItems.CurrentWeight:0.#} / {hero.HeroStats.EncumbranceLimit.ModifiedValue:0.#}"));
        s.Stats.Add(("Coins", $"{hero.Wealth.ModifiedValue:0}"));
        s.Loadout = hero.HeroItems.CurrentLoadoutIndex; s.Loadouts = Mathf.Min(HeroLoadout.Count, 8);
        if (HeroLoadout.HiddenLoadoutIndex == s.Loadouts - 1) s.Loadouts--;
        s.Pick = i => Hero.Current?.HeroItems.ActivateLoadout(i, true);
        return s;
    }

    // Everything in the backpack that the game lets you put in this slot.
    internal static List<Cell> Choices(string name)
    {
        var hero = Hero.Current; var cells = new List<Cell>(); if (hero == null) return cells;
        var slot = Slot(name); var loadout = hero.HeroItems.CurrentLoadout?.TryCast<HeroLoadout>(); var worn = Worn(slot);
        var all = new Il2CppSystem.Collections.Generic.List<Item>(hero.HeroItems.Items);
        for (int i = 0; i < all.Count; i++)
        {
            var it = all[i];
            if (it == null || it.HasBeenDiscarded || it.HiddenOnUI || it.IsDefaultFists || it.IsStashed || worn != null && worn.Pointer == it.Pointer || !it.IsEquippable || !slot.Accept(it, loadout)) continue;
            var c = Of(it, slot); c.Click = () => Put(it, slot); cells.Add(c);
        }
        return cells.OrderByDescending(c => c.Rank).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static Item Worn(EquipmentSlotType slot)
    {
        var it = slot == null ? null : CharacterInventoryExtension.EquippedItem(Hero.Current.Inventory, slot); return it == null || it.HasBeenDiscarded || it.IsDefaultFists ? null : it;
    }

    static void Put(Item it, EquipmentSlotType slot)
    {
        var hero = Hero.Current; if (hero == null || it == null || it.HasBeenDiscarded || it.Locked || !hero.HeroItems.AllowEquipping) return;
        var loadout = hero.HeroItems.CurrentLoadout?.TryCast<HeroLoadout>(); bool hands = loadout != null && CharacterInventoryExtension.IsLoadoutItem(it);
        if (it.IsEquipped) { if (hands) loadout.Unequip(it); else CharacterInventoryExtension.Unequip(hero.Inventory, it, null); }      // moving it from another slot
        if (hands) loadout.EquipItem(slot, it); else CharacterInventoryExtension.Equip(hero.Inventory, it, slot, null);
    }

    internal static void TakeOff(string name)
    {
        var hero = Hero.Current; if (hero == null || !hero.HeroItems.AllowEquipping) return;
        var slot = Slot(name); var it = Worn(slot); if (it == null || it.Locked) return;
        var loadout = hero.HeroItems.CurrentLoadout?.TryCast<HeroLoadout>();
        if (loadout != null && CharacterInventoryExtension.IsLoadoutItem(it)) loadout.Unequip(it); else CharacterInventoryExtension.Unequip(hero.Inventory, slot, null);
    }

    static Cell Of(Item it, EquipmentSlotType slot = null)
    {
        var q = it.Quality; var icon = it.Icon;
        var c = new Cell { Name = Clean(it.DisplayName), Count = it.Quantity, Worn = it.IsEquipped, Starred = it.Favourite, Sort = Kind(it), Rank = q == null ? 0 : q.Priority };
        if (q != null && q.NameColor != null) c.Tint = q.NameColor.Color;
        if (icon != null && icon.IsSet) c.IconId = IconStore.Request(icon);
        c.Click = () => Use(it);
        Item Now() { if (!it.IsEquippable) return null; var w = Worn(slot ?? it.EquipmentType?.MainSlotType); return w == null || w.Pointer == it.Pointer ? null : w; }
        c.Details = () => About(it, Now(), slot != null); c.Versus = () => { var w = Now(); if (w == null) return null; var x = Of(w); x.Versus = null; x.Details = () => About(w, null, false, false); return x; };
        return c;
    }

    static Sort Kind(Item i) =>
        i.IsArmor || i.IsJewelry ? Sort.Armor : i.IsWeapon || i.IsMagic || i.IsArrow || i.IsThrowable || i.IsShield ? Sort.Weapons : i.IsReadable || i.IsRecipe ? Sort.Books :
        i.IsConsumable || i.IsPotion || i.IsEdible ? Sort.Supplies : i.IsCrafting ? Sort.Crafting : Sort.Other;

    static void Use(Item it)
    {
        if (it == null || it.HasBeenDiscarded || it.Locked) return;
        if (it.IsEquippable) { if (!Hero.Current.HeroItems.AllowEquipping) return; }
        else if (!it.IsEdible && !it.IsUsable && !it.IsConsumable && !it.IsReadable) return;
        if (it.IsReadable || it.IsRecipe) Windows.CloseAll();      // reading opens a page of the game's own
        it.Use();
    }

    // The numbers worth comparing, and whether more is better.
    static List<(string, float, bool)> Numbers(Item it)
    {
        var n = new List<(string, float, bool)>();
        try
        {
            if (it.IsWeapon && !it.IsShield) { var d = Damage.PreCalculateDealtDamage(Hero.Current.Cast<ICharacter>(), it); n.Add(("Damage", (d.min + d.max) / 2f, true)); }
            if (it.ItemStats != null)
            {
                if (it.IsArmor) n.Add(("Armor", it.ItemStats.Armor.ModifiedValue, true));
                if (it.IsShield) n.Add(("Block", it.ItemStats.Block.ModifiedValue, true));
            }
        }
        catch (Exception e) { Windows.Warn("item numbers", e); }
        n.Add(("Weight", it.Weight, false)); n.Add(("Worth", it.Price, true)); return n;
    }

    static string About(Item it, Item now, bool picking, bool hint = true)
    {
        if (it == null || it.HasBeenDiscarded) return "";
        var old = now == null ? null : Numbers(now); var mine = Numbers(it);
        string Row(string name, float v, bool more, bool all)
        {
            int k = old == null ? -1 : old.FindIndex(o => o.Item1 == name); float d = k < 0 ? 0f : v - old[k].Item2; bool differs = Mathf.Abs(d) >= .01f; if (!all && !differs) return null;
            return (all ? $"{name} {v:0.##}" : name) + (differs ? $"  <color=#{(d > 0f == more ? "7BD66B" : "F0605A")}>({(d > 0f ? "+" : "")}{d:0.##})</color>" : "") + (all ? "" : " against what you wear");
        }
        List<string> Rows(bool all) => mine.Select(n => Row(n.Item1, n.Item2, n.Item3, all || n.Item1 is "Weight" or "Worth")).Where(r => r != null).ToList();
        var lines = Tips.Lines(it, now, () => Rows(false));
        if (lines == null)
        {
            lines = Rows(true);
            try { var t = Clean(it.DescriptionFor(Hero.Current.Cast<ICharacter>())); if (t.Length > 0) lines.Add(t.Length > 420 ? t[..420] + "..." : t); }
            catch (Exception e) { Windows.Warn("item description", e); }
        }
        if (it.IsStolen) lines.Add("Stolen");
        if (!hint) { }
        else if (it.IsEquippable) lines.Add(it.IsEquipped && !picking ? "Click to take off" : "Click to equip");
        else if (it.IsReadable) lines.Add("Click to read");
        else if (it.IsEdible || it.IsUsable || it.IsConsumable) lines.Add("Click to use");
        return string.Join("\n", lines);
    }

    internal static string Clean(string s) => string.IsNullOrEmpty(s) ? "" : Regex.Replace(Regex.Replace(s, "<br ?/?>", "\n"), "<[^>]*>", "").Replace("<", "").Trim();
}
