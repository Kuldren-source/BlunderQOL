using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Awaken.TG.Main.Heroes;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// A short list of the mod's keys in the top left corner, there until its own key hides it.
internal static class Hints
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    internal static ConfigEntry<bool> On; internal static ConfigEntry<int> Key;
    static ManualLogSource _log; static int _errors; static bool _was; static float _next; static string _drawn; static GameObject _root; static CanvasGroup _group; static RectTransform _page;
    static readonly Color Gold = new(.89f, .74f, .46f), Text = new(.89f, .85f, .76f), Dim = new(.70f, .65f, .55f);

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l; On = c.Bind("Hints", "Show", true, "Lists the mod's keys in the top left corner.");
        Key = c.Bind("Keys", "HintsKey", 0x75, "Shows or hides the list. Windows virtual-key code. 117 = F6, 0 = none.");
    }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try { Run(); } catch (Exception e) { _log.LogError(e); if (++_errors >= 3 && _root != null) _root.SetActive(false); }
    }

    static void Run()
    {
        bool playing = Hero.Current != null && XPBar.HudShown(), down = Key.Value > 0 && Application.isFocused && (GetAsyncKeyState(Key.Value) & 0x8000) != 0;
        if (down && !_was && playing) On.Value = !On.Value; _was = down;
        bool show = On.Value && playing; if (_root == null && (!show || !Numbers.Ready())) return; if (_root == null) Build();
        _group.alpha = Mathf.MoveTowards(_group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        if (!show || Time.unscaledTime < _next) return; _next = Time.unscaledTime + .5f;
        var keys = Options.Sections().Where(s => s.Icon == "keys").SelectMany(s => s.Items).Where(o => o.Kind == Kind.Key && o.Vk != 0 && o.Entry != Key).Select(o => (Windows.KeyName(o.Vk), o.Name)).ToList();
        var sign = string.Join("|", keys) + Key.Value; if (sign != _drawn) { _drawn = sign; Draw(keys); }
    }

    static RectTransform Node(Transform p, Rect r)
    {
        var g = new GameObject("i") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(p, false); var t = g.AddComponent<RectTransform>(); t.anchorMin = t.anchorMax = t.pivot = new Vector2(0, 1); t.anchoredPosition = new Vector2(r.x, -r.y); t.sizeDelta = r.size; return t;
    }
    static Image Pic(Rect r, Sprite s, Color c, bool sliced = false) { var i = Node(_page, r).gameObject.AddComponent<Image>(); i.sprite = s; i.color = c; i.raycastTarget = false; if (sliced) i.type = Image.Type.Sliced; return i; }
    static void Words(Rect r, string s, Color c, float size, TextAlignmentOptions a = TextAlignmentOptions.Left)
    {
        var t = Node(_page, r).gameObject.AddComponent<TextMeshProUGUI>(); t.font = s.Any(char.IsDigit) ? Numbers.DigitFont : Numbers.MenuFont; t.fontSize = size; t.color = c; t.text = s; t.alignment = a; t.raycastTarget = false; t.richText = false; t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Ellipsis;
    }

    static void Draw(List<(string key, string name)> keys)
    {
        if (_page != null) UnityEngine.Object.Destroy(_page.gameObject); const float w = 370, row = 31; float h = 54 + keys.Count * row + (Key.Value > 0 ? 48 : 12); _page = Node(_root.transform, new Rect(24, 108, w, h));      // below the game's own quest notices
        Pic(new Rect(0, 0, w, h), Art.Load("ui_smoke"), new Color(1f, 1f, 1f, .88f)); Pic(new Rect(14, 6, 38, 38), Art.Load("hall_keys"), Color.white); Words(new Rect(60, 8, w - 70, 34), "BlunderQOL Keys", Gold, 21); Pic(new Rect(16, 46, w - 32, 1), Art.Plain, new Color(.75f, .60f, .34f, .5f));
        float y = 54; foreach (var (key, name) in keys) { Cap(new Rect(16, y, 88, row - 4), key); Words(new Rect(116, y, w - 126, row - 4), name, Text, 16); y += row; }
        if (Key.Value <= 0) return;
        Pic(new Rect(16, y + 5, w - 32, 1), Art.Plain, new Color(.75f, .60f, .34f, .35f)); Cap(new Rect(16, y + 13, 88, row - 4), Windows.KeyName(Key.Value)); Words(new Rect(116, y + 13, w - 126, row - 4), "Hide This List", Dim, 16);
    }
    static void Cap(Rect r, string key) { Pic(r, Art.Box, Color.white, true); Words(r, key, Gold, 15, TextAlignmentOptions.Center); }

    static void Build()
    {
        _root = new GameObject("BlunderHints") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
        var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 2;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false; _group.alpha = 0f;
    }
}

public class HintsBehaviour : MonoBehaviour
{
    public HintsBehaviour(IntPtr p) : base(p) { }
    void Update() => Hints.Tick();
}
