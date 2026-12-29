using System;
using Awaken.TG.Main.Crafting.Slots;
using Awaken.TG.Main.Heroes.Storage;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace BlunderQOL;

// The game crafts from your bags and your stash together without saying so. This writes both counts by each ingredient.
internal static class Stock
{
    internal static ConfigEntry<bool> On; static ManualLogSource _log; static int _errors; static bool _told;

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l; On = c.Bind("Crafting", "ShowBagsAndStash", true, "Shows how much of each ingredient is in your bags and how much is in your stash.");
        try { var h = new Harmony("blunderqol.stock"); foreach (var n in new[] { nameof(VGhostItem.OnInitialize), nameof(VGhostItem.Refresh) }) h.Patch(AccessTools.DeclaredMethod(typeof(VGhostItem), n), postfix: new HarmonyMethod(typeof(Stock), nameof(Shown))); }
        catch (Exception e) { l.LogError("Ingredient counts are off: " + e); }
    }

    static void Shown(VGhostItem __instance)
    {
        if (_errors >= 3) return;
        try { Write(__instance); } catch (Exception e) { _log.LogError(e); if (++_errors >= 3) _log.LogError("Ingredient counts are off for this session."); }
    }

    static void Write(VGhostItem v)
    {
        var was = v.transform.Find("BlunderStock"); var t = was == null ? null : was.GetComponent<TextMeshProUGUI>(); int bags = 0, stash = 0; var items = On.Value ? v.Target?.similarItem?.Items : null;
        if (items != null) foreach (var it in items) { if (it == null || it.HasBeenDiscarded) continue; if (it.Owner?.TryCast<HeroStorage>() != null) stash += it.Quantity; else bags += it.Quantity; }
        if (bags + stash == 0) { if (t != null) t.text = ""; return; }
        if (t == null)
        {
            var g = new GameObject("BlunderStock"); g.transform.SetParent(v.transform, false); t = g.AddComponent<TextMeshProUGUI>(); if (Numbers.DigitFont != null) t.font = Numbers.DigitFont;
            t.raycastTarget = false; t.fontSize = 17; t.enableWordWrapping = false; t.alignment = TextAlignmentOptions.Bottom; t.color = new Color(.80f, .76f, .68f, .95f); t.overflowMode = TextOverflowModes.Overflow;
            var r = t.rectTransform; r.anchorMin = r.anchorMax = new Vector2(.5f, 1f); r.pivot = new Vector2(.5f, 0f); r.sizeDelta = new Vector2(150, 44); r.anchoredPosition = new Vector2(0, 6);      // above the slot, clear of the game's own number
        }
        t.text = $"{bags} in bags\n<color=#D9B36A>{stash} in stash</color>";
        if (!_told) { _told = true; var s = v.transform.TryCast<RectTransform>(); _log.LogInfo($"Ingredient counts: {bags} in bags, {stash} in stash, slot {(s == null ? "?" : s.rect.ToString())}, scale {v.transform.lossyScale.x:0.00}"); }
    }
}
