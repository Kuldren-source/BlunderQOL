using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Crafting;
using Awaken.TG.Main.Crafting.HandCrafting;
using Awaken.TG.Main.Heroes.Items;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// The game crafts from your bags and your stash together. A small x12 in the corner of each recipe says how many times you could make it with all of that.
internal static class Stock
{
    internal static ConfigEntry<bool> On; static ManualLogSource _log; static int _errors, _told; static float _next; static long _had = -1;
    const string Name = "BlunderCount"; static readonly List<VRecipeSlot> _slots = new();

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l; On = c.Bind("Crafting", "ShowHowManyYouCanMake", true, "Shows on each recipe how many times you can make it with what is in your bags and your stash.");
        try { new Harmony("blunderqol.stock").Patch(AccessTools.DeclaredMethod(typeof(VRecipeSlot), nameof(VRecipeSlot.OnNewTarget)), postfix: new HarmonyMethod(typeof(Stock), nameof(Shown))); }
        catch (Exception e) { l.LogError("Recipe counts are off: " + e); }
    }

    static void Shown(VRecipeSlot __instance)
    {
        if (_errors >= 3) return;
        try { Say(__instance, 0); if (!_slots.Any(s => s != null && s.Pointer == __instance.Pointer)) _slots.Add(__instance); _had = -1; _next = 0f; } catch (Exception e) { Oops(e); }
    }
    static void Oops(Exception e) { _log.LogError(e); if (++_errors >= 3) _log.LogError("Recipe counts are off for this session."); }

    // Twice a second while recipes are on screen, and only worked out again when what you own has changed.
    internal static void Tick()
    {
        if (_errors >= 3 || _slots.Count == 0 || Time.unscaledTime < _next) return; _next = Time.unscaledTime + .5f;
        try { Count(); } catch (Exception e) { Oops(e); }
    }

    static void Count()
    {
        _slots.RemoveAll(s => s == null); if (_slots.Count == 0) { _had = -1; return; }
        List<(ItemTemplate what, int many)> own = null; bool late = false;
        foreach (var v in _slots)
        {
            var slot = v.Target; if (slot == null || slot.HasBeenDiscarded || slot.Recipe == null) { Say(v, 0); continue; }
            if (own == null)
            {
                var bench = slot.ParentModel?.RecipeGridUI?.RecipeCrafting?.TryCast<ICrafting>(); if (bench == null) return;
                own = new(); long sum = _slots.Count + (On.Value ? 7 : 0); var all = bench.SimilarItemsData; if (all != null) for (int i = 0; i < all.Count; i++) { var d = all[i]; var t = d?.Template; int n = t == null ? 0 : d.Quantity; if (n <= 0) continue; own.Add((t, n)); sum = unchecked(sum * 31 + t.Pointer.ToInt64() + n); }
                if (sum == _had) return; _had = sum;
            }
            int many = On.Value && slot.IsCraftable ? Math.Max(1, Times(slot, own)) : 0; if (!Say(v, many)) late = true;
        }
        if (late) _had = -1;      // a tile had no size yet, so try again
    }

    // Makes it over and over on paper until something runs out. One stack serves one ingredient, as in the game, and the ingredient with the fewest choices picks first.
    static int Times(RecipeSlot slot, List<(ItemTemplate what, int many)> own)
    {
        var parts = slot.Recipe.Ingredients; if (parts == null || parts.Length == 0) return 0; var left = own.Select(o => o.many).ToArray(); var needs = new List<(int count, List<int> from)>();
        foreach (var p in parts) { if (p == null) continue; var from = new List<int>(); for (int i = 0; i < own.Count; i++) if (p.Match(own[i].what)) from.Add(i); needs.Add((Math.Max(1, p.GetModifiedCount()), from)); }
        needs = needs.OrderBy(n => n.from.Count).ToList(); int made = 0; var used = new HashSet<int>();
        while (made < 999)
        {
            used.Clear();
            foreach (var (count, from) in needs) { int best = -1; foreach (int i in from) if (left[i] >= count && !used.Contains(i) && (best < 0 || left[i] > left[best])) best = i; if (best < 0) return made; used.Add(best); left[best] -= count; }
            made++;
        }
        return made;
    }

    // False when the tile has not been laid out yet.
    static bool Say(VRecipeSlot v, int many)
    {
        RectTransform tile = null; foreach (var t in new[] { v.transform, v.itemSlotUI == null ? null : v.itemSlotUI.transform, v.slotButton == null ? null : v.slotButton.transform }) { var r = t == null ? null : t.TryCast<RectTransform>(); if (r == null) continue; var old = r.Find(Name); if (old != null) { Write(old, many); return true; } if (tile == null && r.rect.width > 30f && r.rect.height > 30f) tile = r; }
        if (many <= 0) return true; if (tile == null) return false;
        var g = new GameObject(Name) { layer = v.gameObject.layer }; var at = g.AddComponent<RectTransform>(); at.SetParent(tile, false); at.SetAsLastSibling(); g.AddComponent<LayoutElement>().ignoreLayout = true; at.anchorMin = at.anchorMax = at.pivot = new Vector2(1f, 0f); float size = tile.rect.height * .19f; at.sizeDelta = new Vector2(tile.rect.width, size * 1.4f); at.anchoredPosition = new Vector2(-tile.rect.width * .075f, tile.rect.height * .055f);
        foreach (var (off, c) in new[] { (new Vector2(1f, -1f), new Color(0f, 0f, 0f, .9f)), (new Vector2(-.6f, .6f), new Color(0f, 0f, 0f, .7f)), (Vector2.zero, new Color(.97f, .92f, .80f)) })
        {
            var w = new GameObject("t") { layer = g.layer }; w.transform.SetParent(at, false); var t = w.AddComponent<TextMeshProUGUI>(); if (Numbers.DigitFont != null) t.font = Numbers.DigitFont; t.fontSize = size; t.fontStyle = FontStyles.Bold; t.color = c; t.raycastTarget = false; t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow; t.alignment = TextAlignmentOptions.BottomRight;
            var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.sizeDelta = Vector2.zero; r.anchoredPosition = off * (size * .06f);
        }
        Write(at, many); if (_told++ < 3) _log.LogInfo($"Recipe count x{many} on {v.Target?.Recipe?.OutcomeName()}, tile {tile.name} {tile.rect.width:0} by {tile.rect.height:0}"); return true;
    }

    static void Write(Transform at, int many) { bool on = many > 0; if (at.gameObject.activeSelf != on) at.gameObject.SetActive(on); if (on) foreach (var t in at.GetComponentsInChildren<TextMeshProUGUI>(true)) t.text = "x" + many; }
}
