using System;
using Awaken.TG.Main.Heroes.CharacterSheet.Map;
using Awaken.TG.Main.Heroes.CharacterSheet.Map.Markers;
using Awaken.TG.Main.Locations.Discovery;
using Awaken.TG.MVC;
using AvalonCombatText;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// On the map a home you own has a warm gold glow around the game's own icon. The icon itself is left alone.
internal static class HomeMark
{
    const string Name = "BlunderHome";
    static float _next; static Image _glow, _icon; static readonly System.Collections.Generic.HashSet<int> _told = new();

    internal static void Tick(ManualLogSource log)
    {
        if (_glow != null && _icon != null)
        {
            _glow.color = new Color(1f, .72f, .26f, .85f + .15f * Mathf.Sin(Time.unscaledTime * 2.2f)); var g = _glow.transform; var t = _icon.transform; if (g.parent != t) { g.position = t.TransformPoint(_icon.rectTransform.rect.center); g.localScale = t.localScale; }
        }
        if (Time.unscaledTime < _next) return; _next = Time.unscaledTime + .2f; if (World.Any<MapUI>() == null) return; int n = (int)Decor.Get("homes"); if (n == 0) return;
        var views = UnityEngine.Object.FindObjectsByType<VPointMapMarker>(FindObjectsSortMode.None);
        for (int i = 0; i < n; i++)
        {
            int id = (int)Decor.Get("home" + i); string k = "h" + id + "."; int r = (int)Decor.Get(k + "r"); if (r < 1) continue; float x = Decor.Get(k + "x"), z = Decor.Get(k + "z"), best = 14f; VPointMapMarker mine = null;
            foreach (var v in views)
            {
                var m = v == null ? null : v.Target?.TryCast<MapMarker>(); if (m == null || m.HasBeenDiscarded || v.iconImage == null || !string.Equals(v.MapSceneUI?.Scene?.Name, Decor.Regions[r - 1], StringComparison.OrdinalIgnoreCase)) continue;
                if (m.Grounded?.TryCast<CrossSceneLocationMarker>() == null) continue; var p = m.Position; float d = new Vector2(p.x - x, p.z - z).magnitude; if (d < best) { best = d; mine = v; }      // places only, not quests or your own pin
            }
            if (mine != null) Dress(mine, id, log);
        }
    }

    static void Dress(VPointMapMarker v, int id, ManualLogSource log)
    {
        // Behind the icon where the marker has room for it. Otherwise it lies over the icon with a clear middle.
        var icon = v.iconImage; var t = icon.transform; bool over = t == v.transform; var on = over ? t : t.parent; if (on.Find(Name) != null) return;
        var g = new GameObject(Name); g.layer = icon.gameObject.layer; g.transform.SetParent(on, false); if (!over) g.transform.SetSiblingIndex(t.GetSiblingIndex());
        var size = icon.rectTransform.rect.size; float s = Mathf.Max(8f, Mathf.Max(size.x, size.y)); var i = g.AddComponent<Image>(); i.raycastTarget = false; i.rectTransform.sizeDelta = new Vector2(s, s) * 2.6f;
        i.sprite = Art.Make(over ? "homering" : "homeglow", 128, (a, b) => { float d = Mathf.Sqrt(a * a + b * b), q = Mathf.Clamp01((1f - d) / .66f); return new Color(1f, 1f, 1f, q * q * (3f - 2f * q) * (over ? Mathf.Clamp01((d - .22f) / .16f) : 1f)); });
        _glow = i; _icon = icon; if (_told.Add(id)) log.LogInfo($"Home glows on the map: {v.Target?.TryCast<MapMarker>()?.DisplayName}, icon {size.x:0}x{size.y:0}, {(over ? "around" : "behind")} it");
    }
}
