using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Awaken.TG.Main.Heroes.Items;
using Awaken.TG.Main.Heroes.Items.Tooltips.Components;
using Awaken.TG.Main.Heroes.Items.Tooltips.Descriptors;
using AvalonCombatText;
using TMPro;
using UnityEngine;

namespace BlunderQOL;

// What the game's own item card says. The game writes the numbers on labels nobody sees, and they are read from there, so they always match.
internal static class Tips
{
    static ItemTooltipStatsComponent _stats; static ItemTooltipMagicStatsComponent _magic; static readonly List<TextMeshProUGUI> _main = new(), _light = new(), _heavy = new(); static GameObject _root; static int _told, _bad;

    static GameObject Node(string n, Transform p) { var g = new GameObject(n) { hideFlags = HideFlags.HideAndDontSave }; if (p != null) g.transform.SetParent(p, false); return g; }
    static TextMeshProUGUI Words(Transform p, List<TextMeshProUGUI> list) { var t = Node("t", p).AddComponent<TextMeshProUGUI>(); t.font = Numbers.DigitFont; t.fontSize = 16; t.raycastTarget = false; t.rectTransform.sizeDelta = new Vector2(400, 60); list.Add(t); return t; }

    static void Build()
    {
        if (_root != null) return;
        _main.Clear(); _light.Clear(); _heavy.Clear(); _root = Node("BlunderTips", null); UnityEngine.Object.DontDestroyOnLoad(_root); var hide = _root.AddComponent<Canvas>(); hide.renderMode = RenderMode.ScreenSpaceOverlay; hide.sortingOrder = -100; _root.AddComponent<CanvasGroup>().alpha = 0f; var p = _root.transform;
        _stats = new ItemTooltipStatsComponent { sideStatsColor = new Color(.62f, .57f, .48f), primaryStatsText = Words(p, _main), secondaryStatsText = Words(p, _main), sideStatsText = Words(p, _main) };
        ItemTooltipMagicStatsComponent.MagicStatsSection Cast(string n, List<TextMeshProUGUI> list)
        {
            var box = Node(n, p); var t = box.transform; var s = new ItemTooltipMagicStatsComponent.MagicStatsSection { content = box, castTitleLabel = Words(t, list), castTypeLabel = Words(t, list), effectLabel = Words(t, list), costLabel = Words(t, list), descriptionLabel = Words(t, list), costAndEffectSeparator = Node("line", t) };
            s.castTypeElement = Node("e", t).AddComponent<UnityEngine.UI.LayoutElement>(); return s;
        }
        _magic = new ItemTooltipMagicStatsComponent { statsSection = Node("magic", p), sectionSeparator = Node("line", p), lightCastStats = Cast("light", _light), heavyCastStats = Cast("heavy", _heavy) };
    }

    static IEnumerable<string> Read(List<TextMeshProUGUI> from) => from.Where(t => t.gameObject.activeSelf).Select(t => Rich(t.text)).Where(t => t.Length > 0);

    // Null when the game's card cannot be read.
    internal static List<string> Lines(Item it, Item now, Func<List<string>> middle)
    {
        if (_bad >= 3) return null;
        try
        {
            Build(); var d = new ExistingItemDescriptor(it); var lines = new List<string>();
            foreach (var t in _main.Concat(_light).Concat(_heavy)) { t.text = ""; t.gameObject.SetActive(true); }
            _magic.statsSection.SetActive(true); _magic.lightCastStats.content.SetActive(true); _magic.heavyCastStats.content.SetActive(true);
            var own = d.TypeSpecificDescriptor; if (own != null) Try("item stats", () => own.SetupStatTexts(_stats, _magic, now == null ? null : new ExistingItemDescriptor(now).Cast<IItemDescriptor>()));
            lines.AddRange(Read(_main));
            if (_magic.statsSection.activeSelf) { if (_magic.lightCastStats.content.activeSelf) lines.AddRange(Read(_light)); if (_magic.heavyCastStats.content.activeSelf) lines.AddRange(Read(_heavy)); }
            Try("needs", () => { var needs = Rich(d.ItemRequirements); if (needs.Length > 0) lines.Add(Regex.IsMatch(Gear.Clean(needs), @"^\d") ? "Requires " + needs : needs); });
            Try("type", () => { var type = Rich(d.ItemType); if (type.Length > 0) lines.Add($"<color=#C9A25E>{type}</color>"); });
            lines.AddRange(middle());
            Try("effects", () => { if (d.Effects != null) foreach (var e in All(d.Effects)) Add(lines, e); });
            Try("description", () => Add(lines, d.ItemDescription));
            Try("relics", () => { if (d.Gems != null) foreach (var g in All(d.Gems)) Add(lines, $"<color=#C9A25E>{Gear.Clean(g.DisplayName)}</color>\n{g.Description(it)}"); });
            Try("buffs", () => { if (d.Buffs != null) foreach (var b in All(d.Buffs)) Add(lines, $"<color=#C9A25E>{Gear.Clean(b.DisplayName)}</color>, {b.SecondsLeft} seconds left"); });
            Try("flavor", () => { var f = Gear.Clean(d.ItemFlavor); if (f.Length > 0 && !lines.Any(l => Gear.Clean(l).Contains(f))) lines.Add($"<i><color=#998C75>{(f.Length > 300 ? f[..300] + "..." : f)}</color></i>"); });
            if (_told < 4) { _told++; Windows.Tell($"Card for {it.DisplayName}: {string.Join(" | ", lines).Replace("\n", " / ")}"); }
            return lines;
        }
        catch (Exception e) { _bad++; Windows.Warn("item card", e); return null; }
    }

    static void Try(string what, Action a) { try { a(); } catch (Exception e) { Windows.Warn("item " + what, e); } }
    static IEnumerable<T> All<T>(Il2CppSystem.Collections.Generic.IEnumerable<T> from) { var list = new Il2CppSystem.Collections.Generic.List<T>(from); for (int i = 0; i < list.Count; i++) yield return list[i]; }

    static void Add(List<string> lines, string s)
    {
        s = Rich(s); if (s.Length == 0) return; var plain = Gear.Clean(s); if (lines.Any(l => Gear.Clean(l).Contains(plain))) return;
        lines.Add(plain.Length > 700 ? plain[..700] + "..." : s);
    }

    // Keeps the game's colours and drops pictures, links and anything else this window cannot show.
    internal static string Rich(string s) => string.IsNullOrEmpty(s) ? "" : Regex.Replace(Regex.Replace(s, "<br ?/?>", "\n"), "<(?!/?(color|b|i)\\b|#[0-9A-Fa-f]{3,8}>)[^>]*>", "").Trim();
}
