using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Heroes.Items;
using Awaken.TG.Main.Heroes.Storage;
using Awaken.TG.Main.Locations.Shops;
using Awaken.TG.Main.Locations.Shops.Tabs;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace BlunderQOL;

// At a shop's sell page, or a stash's put page: pick qualities and kinds, look over what matches, and sell or stash it in one go the way the game does.
internal static partial class Windows
{
    internal static ConfigEntry<bool> SellOn, StashOn; internal static ConfigEntry<int> SellKey; static ConfigEntry<int> _sellGrades, _sellKinds, _stashGrades, _stashKinds;
    static ConfigEntry<int> _grades => _put != null ? _stashGrades : _sellGrades; static ConfigEntry<int> _kinds => _put != null ? _stashKinds : _sellKinds;
    static ShopSellUI _shop; static HeroStorageTabUI _put; static bool _sellOpen, _sellDraw, _sure, _sellKeyDown; static int _sellErrors, _sellScroll, _sellLast, _sold, _soldFor; static string _sellSaid; static GameObject _block;
    static List<Sale> _sales = new(); static Queue<Sale> _queue;
    static readonly Panel SellTab = new() { Name = "SellTab" }, SellPanel = new() { Name = "Sell" };
    const float SellW = 900, SellH = 730, RowH = 46; const int SellRows = 11;

    static void LoadSell(ConfigFile c, ManualLogSource l)
    {
        SellOn = c.Bind("Sell", "Enabled", true, "A Sell by Filter button on a shop's sell page.");
        SellKey = c.Bind("Sell", "Key", 0x78, "Opens it too. Windows virtual-key code, 120 = F9, 0 = none.");
        _sellGrades = c.Bind("Sell", "Qualities", 1, "The qualities last ticked."); _sellKinds = c.Bind("Sell", "Kinds", 63, "The kinds last ticked.");
        StashOn = c.Bind("Stash", "Enabled", true, "A Deposit by Filter button on your stash's put page. Ammo, meals, potions and buffs always stay with you.");
        _stashGrades = c.Bind("Stash", "Qualities", 15, "The qualities last ticked."); _stashKinds = c.Bind("Stash", "Kinds", 8, "The kinds last ticked.");
        try { new Harmony("blunderqol.stash").Patch(AccessTools.DeclaredMethod(typeof(HeroStorageTabUI), nameof(HeroStorageTabUI.AfterViewSpawned), new[] { typeof(VHeroStorageTabUI) }), postfix: new HarmonyMethod(typeof(Windows), nameof(StashOpened))); }
        catch (Exception e) { l.LogError("Deposit by Filter is off: " + e); }
        try { new Harmony("blunderqol.sell").Patch(AccessTools.DeclaredMethod(typeof(ShopSellUI), nameof(ShopSellUI.AfterViewSpawned), new[] { typeof(VShopVendorBaseUI) }), postfix: new HarmonyMethod(typeof(Windows), nameof(ShopOpened))); }
        catch (Exception e) { l.LogError("Sell by Filter is off: " + e); }
    }

    static void ShopOpened(ShopSellUI __instance) { CloseSell(); _put = null; _shop = __instance; }

    // The stash has a put page and a take page. Only the first gets the button.
    static void StashOpened(HeroStorageTabUI __instance) { CloseSell(); _shop = null; _put = __instance.TryCast<HeroStoragePutUI>(); }

    static bool Picked(Sale s) => (_grades.Value >> s.Grade & 1) == 1 && (_kinds.Value >> (int)s.Cell.Sort - 1 & 1) == 1;

    static void CloseSell()
    {
        SellTab.Clear(); SellPanel.Clear(); _sellOpen = _sure = false; _queue = null; _sales.Clear();
        if (_tip != null) UnityEngine.Object.Destroy(_tip.gameObject); _tip = null; _over = null;
        if (_canvas != null && !IsOpen) _canvas.SetActive(false);
    }

    static void SellTick(bool esc)
    {
        bool key = Pressed(SellKey.Value, ref _sellKeyDown);
        if (_shop == null && _put == null) return;
        bool gone = _put != null ? _put.HasBeenDiscarded : _shop.HasBeenDiscarded;
        if (gone || !(_put != null ? StashOn : SellOn).Value) { if (SellTab.Root != null || SellPanel.Root != null) CloseSell(); if (gone) { _shop = null; _put = null; } return; }
        if (!Numbers.Ready()) return;
        if (_canvas == null) Build();
        if (!_canvas.activeSelf) _canvas.SetActive(true);
        if (key || esc && _sellOpen) { Toggle(!_sellOpen && key); _sellDraw = true; }
        if (_queue != null) { if (_put != null) StashSome(); else SellSome(); }
        if (_sellDraw || (_sellOpen ? SellPanel.Root : SellTab.Root) == null) { _sellDraw = false; if (_sellOpen) DrawSell(); else DrawTab(); }
        foreach (var w in SellPanel.Waits) { var s = IconStore.Get(w.Id); if (s != null) { w.Pic.sprite = s; w.Pic.enabled = true; w.Id = null; } }
        SellPanel.Waits.RemoveAll(w => w.Id == null);

        bool down = Held(0x01), pressed = down && !_mouseDown; _mouseDown = down; if (!Mouse(out var m)) return;
        var top = _sellOpen ? SellPanel : SellTab; var at = m - top.Pos; Hot over = null;
        foreach (var h in top.Hots) { bool on = h.R.Contains(at); if (on) over = h; h.Glow.enabled = on; }
        float wheel = Input.mouseScrollDelta.y; int step = wheel > 0f ? -1 : wheel < 0f ? 1 : 0;
        if (_sellOpen && step != 0) { int now = Mathf.Clamp(_sellScroll + step, 0, _sellLast); if (now != _sellScroll) { _sellScroll = now; _sellDraw = true; } }
        if (over?.Cell != _over) { _over = over?.Cell; Tip(m); }
        if (_tip != null) MoveTip(m);
        if (pressed && over?.Click != null && _queue == null) { over.Click(); _sellDraw = true; }
    }

    static void Toggle(bool open)
    {
        CloseSell(); _canvas.SetActive(true); _sellOpen = open; _sellSaid = null; _sellScroll = 0; _block.SetActive(open);
        if (open) _sales = _put != null ? Gear.ForStash(_put) : Gear.ForSale(_shop);
    }

    static void DrawTab()
    {
        _block.SetActive(false); var size = new Vector2(230, 44); Begin(SellTab, size, new Vector2(Wide - size.x - 24, 90)); var r = new Rect(Vector2.zero, size);
        Pic(r, Art.Plain, new Color(.035f, .035f, .04f, .9f)).raycastTarget = true; Pic(r, Art.Box, Color.white, true); Label(r, _put != null ? "Deposit by Filter" : "Sell by Filter", Gold, 20, TextAlignmentOptions.Center, title: true); AddHot(r, () => Toggle(true));
    }

    static void Tick(Rect r, string name, Color c, bool on, Action a)
    {
        Pic(new Rect(r.x, r.y + 5, 24, 24), Art.Box, Color.white, true); if (on) Pic(new Rect(r.x + 3, r.y + 8, 18, 18), Art.Check, Gold); Label(new Rect(r.x + 34, r.y, r.width - 34, r.height), name, on ? c : Dim, 18); AddHot(r, a);
    }

    static void DrawSell()
    {
        if (_tip != null) UnityEngine.Object.Destroy(_tip.gameObject); _tip = null; _over = null;
        Begin(SellPanel, new Vector2(SellW, SellH), new Vector2((Wide - SellW) / 2f, Mathf.Max(10, (High - SellH) / 2f)));
        Pic(new Rect(0, 0, SellW, SellH), Art.Plain, new Color(.03f, .03f, .035f, .97f)); Frame(new Rect(0, 0, SellW, SellH), _put != null ? "Deposit by Filter" : "Sell by Filter", () => Toggle(false));
        float y = 66; Label(new Rect(22, y, 180, 28), "Quality", Gold, 19, title: true); y += 32; var grades = Gear.Grades();
        for (int i = 0; i < grades.Length; i++, y += 36) { int bit = 1 << i; Tick(new Rect(22, y, 190, 34), Gear.GradeName(grades[i]), grades[i].NameColor.Color, (_grades.Value & bit) != 0, () => Flip(_grades, bit)); }
        y += 16; Label(new Rect(22, y, 180, 28), "Kind", Gold, 19, title: true); y += 32;
        for (int i = 1; i < Tabs.Length; i++, y += 36) { int bit = 1 << i - 1; Tick(new Rect(22, y, 190, 34), Tabs[i].Item2, Text, (_kinds.Value & bit) != 0, () => Flip(_kinds, bit)); }

        const float x = 236, w = SellW - x - 20; var show = _sales.Where(Picked).ToList(); _sellLast = Mathf.Max(0, show.Count - SellRows); _sellScroll = Mathf.Clamp(_sellScroll, 0, _sellLast);
        Label(new Rect(x, 66, w, 28), show.Count == 0 ? "Nothing matches" : _sellLast > 0 ? $"{_sellScroll + 1} to {_sellScroll + SellRows} of {show.Count}. Click one to keep it" : "Click an item to keep it", Dim, 17);
        for (int i = 0; i < SellRows && _sellScroll + i < show.Count; i++)
        {
            var s = show[_sellScroll + i]; var c = s.Cell; var r = new Rect(x, 98 + i * RowH, w, RowH - 4); if (s.Keep) Pic(r, Art.Plain, new Color(1f, 1f, 1f, .05f));
            var p = Pic(new Rect(r.x + 4, r.y + 2, 38, 38), null, s.Keep ? new Color(1, 1, 1, .35f) : Color.white); p.preserveAspect = true; p.enabled = false;
            if (c.IconId != null) { var pic = IconStore.Get(c.IconId); if (pic != null) { p.sprite = pic; p.enabled = true; } else _in.Waits.Add(new Wait { Pic = p, Id = c.IconId }); }
            Label(new Rect(r.x + 52, r.y, w - 190, r.height), c.Count > 1 ? $"{c.Name} x{c.Count}" : c.Name, s.Keep ? Dim : c.Tint, 17); Label(new Rect(r.xMax - 130, r.y, 122, r.height), s.Keep ? "Keep" : _put != null ? "" : s.Price.ToString(), s.Keep ? Dim : Gold, 17, TextAlignmentOptions.Right);
            AddHot(r, () => { s.Keep = !s.Keep; _sure = false; }, c);
        }

        if (_put != null)
        {
            var put = show.Where(s => !s.Keep).ToList(); float py = SellH - 100; Label(new Rect(x, py, w, 28), _sellSaid ?? "Ammo, meals, potions, buffs, favorites and worn gear stay with you", Dim, 17);
            var b = new Rect(x, py + 34, w, 46); bool can = put.Count > 0 && _queue == null; Pic(b, Art.Box, can ? Color.white : new Color(.6f, .6f, .6f), true); Label(b, _queue != null ? "Depositing..." : put.Count == 0 ? "Nothing to deposit" : $"Deposit {put.Count}", can ? Gold : Dim, 20, TextAlignmentOptions.Center);
            if (can) AddHot(b, () => { _sold = 0; _sellSaid = null; _queue = new Queue<Sale>(put); }); return;
        }
        var sell = show.Where(s => !s.Keep).ToList(); int total = sell.Sum(s => s.Price), purse = Mathf.FloorToInt(_shop.Buyer.Wealth.ModifiedValue); float fy = SellH - 100;
        Label(new Rect(x, fy, w, 28), _sellSaid ?? (total > purse && sell.Count > 0 ? $"The shop has {purse} coins, so it can't buy everything" : $"The shop has {purse} coins"), total > purse && _sellSaid == null ? new Color(.94f, .6f, .3f) : Dim, 17);
        var go = new Rect(x, fy + 34, w, 46); bool ready = sell.Count > 0 && _queue == null; Pic(go, Art.Box, ready ? Color.white : new Color(.6f, .6f, .6f), true);
        Label(go, _queue != null ? "Selling..." : sell.Count == 0 ? "Nothing to sell" : _sure ? $"Click again to sell {sell.Count} for {total}" : $"Sell {sell.Count} for {total}", ready ? Gold : Dim, 20, TextAlignmentOptions.Center);
        if (ready) AddHot(go, () => { if (!_sure) { _sure = true; _sellSaid = null; return; } _sure = false; _sold = _soldFor = 0; _queue = new Queue<Sale>(sell); });
    }

    static void Flip(ConfigEntry<int> e, int bit) { e.Value ^= bit; _sure = false; _sellSaid = null; _sellScroll = 0; }

    static void StashSome()
    {
        for (int i = 0; i < 3 && _queue.Count > 0; i++) { var it = _queue.Dequeue().Item; if (!Gear.CanStash(it)) continue; ItemUtils.MoveTo(it, _put.InventoryTo); _sold++; }
        if (_queue.Count > 0) return;
        _queue = null; _sellDraw = true; _put.ItemsUI?.FullRefresh(); _sales = Gear.ForStash(_put); _sellSaid = _sold == 0 ? "Nothing was moved" : $"Deposited {_sold}"; _log.LogInfo($"Deposit by Filter: {_sellSaid}");
    }

    // A few each frame, so a full backpack does not freeze the game. Every item is checked again just before it goes.
    static void SellSome()
    {
        for (int i = 0; i < 3 && _queue.Count > 0; i++)
        {
            var it = _queue.Dequeue().Item; if (!Gear.CanSell(it)) continue;
            int n = Mathf.Min(it.Quantity, TradeUtils.AffordableItemsAmount(_shop.Seller, _shop.Buyer, it)); if (n <= 0) continue;
            int price = TradeUtils.Price(_shop.Seller, _shop.Buyer, it, n); if (_shop.TryTrade(it, n, false)) { _sold += n; _soldFor += price; }
        }
        if (_queue.Count > 0) return;
        _queue = null; _sellDraw = true; _shop.ItemsUI?.FullRefresh(); _sales = Gear.ForSale(_shop);
        _sellSaid = _sold == 0 ? "The shop couldn't buy any of it" : $"Sold {_sold} for {_soldFor} coins"; _log.LogInfo($"Sell by Filter: {_sellSaid}");
    }
}
