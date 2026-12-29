using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Awaken.TG.Assets;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.UI.HUD;
using Awaken.TG.MVC;
using Awaken.TG.MVC.UI.Handlers.States;
using TMPro;
using UnityEngine.TextCore.Text;
using UnityEngine;
using UnityEngine.UI;

namespace AvalonCombatText;

// Loads the game's own icons once each and keeps them, so a number never waits on a load of its own.
internal static class IconStore
{
    class Entry { internal Image Holder; internal SpriteReference Ref; }
    static readonly Dictionary<string, Entry> _all = new();
    static GameObject _root;

    internal static string Request(ShareableSpriteReference icon)
    {
        var id = icon.AssetGUID;
        if (string.IsNullOrEmpty(id)) return null;
        if (_all.TryGetValue(id, out var e) && e.Holder != null) return id;
        if (_root == null)
        {
            _root = new GameObject("AvalonCombatTextIcons") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
            var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = -30000;
            var g = _root.AddComponent<CanvasGroup>(); g.alpha = 0f; g.blocksRaycasts = false; g.interactable = false;
        }
        var go = new GameObject("icon") { hideFlags = HideFlags.HideAndDontSave }; go.transform.SetParent(_root.transform, false);
        e = new Entry { Holder = go.AddComponent<Image>(), Ref = icon.Get() }; e.Holder.raycastTarget = false;
        _all[id] = e;
        e.Ref.SetSprite(e.Holder, (Il2CppSystem.Action<Image, Sprite>)(Action<Image, Sprite>)((_, _) => { }));
        return id;
    }

    internal static Sprite Get(string id) => id != null && _all.TryGetValue(id, out var e) && e.Holder != null ? e.Holder.sprite : null;
}

internal static class Numbers
{
    class Floater
    {
        internal GameObject Go; internal RectTransform Rt; internal CanvasGroup Group; internal TextMeshProUGUI[] Text; internal Image Icon, Tile;
        internal bool Live, Crit, Self, Preview; internal Motion Motion; internal Anchor At; internal Source From;
        internal float Age, Life, Dir, Jitter, Scale; internal bool GameIcon;
    }

    const int Max = 40, Copies = 10;     // 8 outline copies, 1 shadow, 1 face
    static readonly List<Floater> _pool = new();
    static GameObject _root; static Transform _layer; static FontAsset _font, _menuFont, _digits; static string _fontName;
    static readonly System.Random _rng = new();
    internal static Transform Root => _root == null ? null : _root.transform;

    internal static Color ColorOf(Element e) => e switch
    {
        Element.Fire => new Color(1f, .5f, .1f), Element.Cold => new Color(.5f, .87f, 1f), Element.Poison => new Color(.45f, .9f, .25f),
        Element.Electric => new Color(.55f, .65f, 1f), Element.Wet => new Color(.3f, .6f, 1f), Element.Wyrd => new Color(.85f, .35f, 1f),
        Element.Bleed => new Color(.95f, .2f, .2f), Element.Magic => new Color(1f, .5f, 1f), Element.Pure => Color.white, _ => new Color(1f, .92f, .2f)
    };

    internal static bool Ready()
    {
        if (_root == null)
        {
            _root = new GameObject("AvalonCombatText") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
            var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 1;
            var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080);
            s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
            var go = new GameObject("numbers") { hideFlags = HideFlags.HideAndDontSave }; go.transform.SetParent(_root.transform, false);
            var rt = go.AddComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero; rt.anchoredPosition = Vector2.zero; rt.sizeDelta = Vector2.zero;
            _layer = rt;
        }
        if (_font == null || _fontName != (Plugin.Font?.Value ?? ""))
        {
            _fontName = Plugin.Font?.Value ?? "";
            var all = Fonts(); _menuFont = HudFont();
            // The HUD's old-style lettering has a 1 that reads as a capital I, so numbers use the game's plain font by default.
            _digits = all.FirstOrDefault(f => f.name.StartsWith("IBMPlexSans")) ?? _menuFont;
            _font = all.FirstOrDefault(f => f.name == _fontName) ?? _digits;
            foreach (var f in _pool) if (f.Go != null) UnityEngine.Object.Destroy(f.Go);
            _pool.Clear();
        }
        return _font != null;
    }

    static FontAsset HudFont()
    {
        var hud = UnityEngine.Object.FindAnyObjectByType<VHeroHUD>(); var a = hud == null ? null : hud._arrows;
        if (a != null && a.font != null) return a.font;
        var any = UnityEngine.Object.FindAnyObjectByType<TextMeshProUGUI>();
        return any != null && any.font != null ? any.font : TMP_Settings.defaultFontAsset;
    }

    internal static FontAsset MenuFont => _menuFont != null ? _menuFont : _font;
    internal static FontAsset DigitFont => _digits != null ? _digits : _font;

    internal static List<FontAsset> Fonts()
    {
        var list = new List<FontAsset>();
        foreach (var f in Resources.FindObjectsOfTypeAll<FontAsset>())
            if (f != null && !list.Any(x => x.name == f.name) && f.HasCharacter('0', false, false) && f.HasCharacter('k', false, false)) list.Add(f);
        return list.OrderBy(f => f.name).ToList();
    }

    static Floater Take()
    {
        var f = _pool.FirstOrDefault(x => !x.Live);
        if (f == null && _pool.Count >= Max) f = _pool.OrderByDescending(x => x.Age / x.Life).First();
        if (f != null) return f;
        f = new Floater { Go = new GameObject("number") { hideFlags = HideFlags.HideAndDontSave }, Text = new TextMeshProUGUI[Copies] };
        f.Go.transform.SetParent(_layer, false);
        f.Rt = f.Go.AddComponent<RectTransform>(); f.Rt.anchorMin = f.Rt.anchorMax = Vector2.zero; f.Rt.sizeDelta = Vector2.zero;
        f.Group = f.Go.AddComponent<CanvasGroup>(); f.Group.blocksRaycasts = false; f.Group.interactable = false;
        for (int i = 0; i < Copies; i++)
        {
            var go = new GameObject("t") { hideFlags = HideFlags.HideAndDontSave }; go.transform.SetParent(f.Go.transform, false);
            var t = f.Text[i] = go.AddComponent<TextMeshProUGUI>(); t.font = _font; t.raycastTarget = false; t.enableWordWrapping = false; t.richText = false;
            t.alignment = TextAlignmentOptions.Center; t.rectTransform.sizeDelta = new Vector2(600, 100);
        }
        // A small framed tile, with the picture cropped to fill it.
        Image Part(string n, Transform p) { var g = new GameObject(n) { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(p, false); var i = g.AddComponent<Image>(); i.raycastTarget = false; return i; }
        void Fill(RectTransform rt, float inset) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.anchoredPosition = Vector2.zero; rt.sizeDelta = Vector2.one * -inset; }
        f.Tile = Part("tile", f.Go.transform);
        var window = new GameObject("window") { hideFlags = HideFlags.HideAndDontSave }; window.transform.SetParent(f.Tile.transform, false); Fill(window.AddComponent<RectTransform>(), 3f); window.AddComponent<RectMask2D>();
        f.Icon = Part("i", window.transform); f.Icon.preserveAspect = true; Fill(f.Icon.rectTransform, 0f);
        var frame = Part("frame", f.Tile.transform); frame.sprite = Art.Frame; frame.type = Image.Type.Sliced; Fill(frame.rectTransform, 0f);
        _pool.Add(f); return f;
    }

    internal static void Spawn(string text, Motion motion, bool crit, bool self, float scale, Anchor at, Source from, bool grey, bool preview = false)
    {
        if (!self && !preview) BlunderQOL.XPBar.Hit(at);
        if (motion == Motion.Disabled || !Ready()) return;
        var f = Take();
        f.Live = true; f.Motion = motion; f.Crit = crit; f.Self = self; f.At = at; f.From = from; f.Scale = scale; f.Preview = preview; f.Age = 0f; f.GameIcon = false;
        f.Life = (crit ? 1.9f : 1.5f) / Plugin.Speed.Value;
        f.Dir = (float)_rng.NextDouble() * 2f - 1f; f.Jitter = (float)_rng.NextDouble() * 2f - 1f;
        float size = Plugin.Size.Value;
        var color = grey ? new Color(.75f, .75f, .75f) : self ? new Color(1f, .25f, .2f) : Plugin.TypeColor.Value ? ColorOf(from.Element) : Parse(Plugin.DefaultColor.Value);
        int ring = Plugin.Edge.Value == Outline.None ? 0 : Plugin.Edge.Value == Outline.Thin ? 4 : 8;
        float w = Plugin.Edge.Value == Outline.Thick ? size * .07f : size * .04f;
        for (int i = 0; i < Copies; i++)
        {
            var t = f.Text[i]; bool face = i == Copies - 1, shadow = i == 0, on = face || (shadow ? Plugin.Shadow.Value : i <= ring);
            if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
            if (!on) continue;
            t.fontSize = size; t.text = text; t.color = face ? color : shadow ? new Color(0, 0, 0, .55f) : new Color(0, 0, 0, .9f);
            float a = (i - 1) * Mathf.PI * 2f / Mathf.Max(1, ring) + Mathf.PI / 4f;
            t.rectTransform.anchoredPosition = face ? Vector2.zero : shadow ? new Vector2(size * .08f, -size * .1f) : new Vector2(Mathf.Cos(a) * w, Mathf.Sin(a) * w);
        }
        bool icons = Plugin.Icons.Value && !grey; f.Tile.gameObject.SetActive(icons);
        if (icons)
        {
            float s = size * .8f * Plugin.IconSize.Value;      // about as tall as the digits
            f.Tile.rectTransform.sizeDelta = new Vector2(s, s);
            f.Tile.rectTransform.anchoredPosition = new Vector2(-f.Text[Copies - 1].preferredWidth / 2f - s / 2f - size * .08f, 0f);
            f.Tile.sprite = Art.Tile(from.Element); f.Icon.sprite = Art.Glyph(from.Element); f.Icon.rectTransform.localScale = Vector3.one * .9f;
        }
        f.Go.transform.SetAsLastSibling(); f.Group.alpha = 0f; f.Go.SetActive(true);
    }

    internal static Color Parse(string hex) => ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : new Color(1f, .92f, 0f);

    internal static void ClearPreview() { foreach (var f in _pool) if (f.Live && f.Preview) Kill(f); }
    static void Kill(Floater f) { f.Live = false; if (f.Go != null) f.Go.SetActive(false); }

    static bool HudVisible()
    {
        var stack = UIStateStack.Instance; var state = stack == null ? null : stack.State;
        return state == null || (state.HudState & HUDState.CompassHidden) == 0;
    }

    internal static void Draw()
    {
        if (_root == null || !_pool.Any(f => f.Live)) return;
        var hero = Hero.Current; var vc = hero == null ? null : hero.VHeroController; var cam = vc == null ? null : vc.MainCamera;
        bool hud = !Menu.IsOpen && HudVisible();
        float k = 1080f / Mathf.Max(1, Screen.height), width = Screen.width * k;
        if (Menu.IsOpen) _layer.SetAsLastSibling();
        foreach (var f in _pool)
        {
            if (!f.Live) continue;
            f.Age += f.Preview ? Time.unscaledDeltaTime : Time.deltaTime;
            float t = f.Age / f.Life;
            if (t >= 1f) { Kill(f); continue; }
            Vector2 at; bool show = f.Preview || hud;
            if (f.Preview) at = Menu.PreviewPoint;
            else if (f.At.OnScreen) at = new Vector2(width / 2f + f.Jitter * 60f, 380f);
            else
            {
                var p = cam == null ? new Vector3(0, 0, -1) : cam.WorldToScreenPoint(f.At.Point);
                show &= p.z > 0f;
                // The camera may render below screen resolution (upscaling), so go through its own pixel size.
                at = cam == null ? default : new Vector2(p.x / cam.pixelWidth * width, p.y / cam.pixelHeight * 1080f);
            }
            var move = f.Motion switch
            {
                Motion.VerticalUp => new Vector2(f.Jitter * 22f, 110f * t),
                Motion.VerticalDown => new Vector2(f.Jitter * 22f, -110f * t),
                Motion.Rainfall => new Vector2(f.Jitter * 70f, 40f - 150f * t * t),
                _ => new Vector2(Mathf.Sign(f.Dir) * (35f + 75f * Mathf.Abs(f.Dir)) * t, 260f * t - 290f * t * t)
            };
            f.Rt.anchoredPosition = at + move + new Vector2(Plugin.X.Value, Plugin.Y.Value);
            float pop = f.Crit ? Mathf.Lerp(1.5f, 1f, Mathf.Clamp01(f.Age / .16f)) : Mathf.Lerp(.6f, 1f, Mathf.Clamp01(f.Age / .08f));
            f.Rt.localScale = Vector3.one * (f.Scale * pop);
            f.Group.alpha = show ? Plugin.Opacity.Value * Mathf.Clamp01((1f - t) / .3f) : 0f;
            if (!f.GameIcon && f.From.IconId != null && f.Tile.gameObject.activeSelf) { var s = IconStore.Get(f.From.IconId); if (s != null) { f.Icon.sprite = s; f.Icon.rectTransform.localScale = Vector3.one * (f.From.Ability ? 1.1f : 1.4f); f.GameIcon = true; } }
        }
    }
}

// Small pictures drawn in code: fallback icons for damage without one, and the pieces of the menu.
internal static class Art
{
    static readonly Dictionary<string, Sprite> _made = new();

    internal static Sprite Make(string id, int n, Func<float, float, Color> pixel, int border = 0)
    {
        if (_made.TryGetValue(id, out var s) && s != null) return s;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) tex.SetPixel(x, y, pixel((x + .5f) / n * 2f - 1f, (y + .5f) / n * 2f - 1f));
        tex.Apply();
        s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        s.hideFlags = HideFlags.HideAndDontSave; return _made[id] = s;
    }

    internal static float Line(float x, float y, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay, t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
        return Mathf.Sqrt((x - ax - t * dx) * (x - ax - t * dx) + (y - ay - t * dy) * (y - ay - t * dy));
    }

    static float Drop(float x, float y)     // round below, pointed above
    {
        float cy = y + .25f; if (cy < 0f) return Mathf.Sqrt(x * x + cy * cy) - .48f;
        return Mathf.Abs(x) - .48f * Mathf.Pow(Mathf.Clamp01(1f - cy / 1.05f), .8f);
    }

    static float Shape(Element e, float x, float y)
    {
        switch (e)
        {
            case Element.Bleed: case Element.Poison: case Element.Wet: return Drop(x, y);
            case Element.Fire:     // a tall tongue with a shorter one each side
                return Mathf.Min(Drop((x - .1f * Mathf.Sin(y * 3.5f)) * 1.25f, y), Mathf.Min(Drop((x - .36f) * 1.9f - (y + .3f) * .25f, (y + .22f) * 1.5f), Drop((x + .36f) * 1.9f + (y + .3f) * .25f, (y + .12f) * 1.35f)));
            case Element.Electric: return Mathf.Min(Line(x, y, .25f, .75f, -.3f, .02f), Mathf.Min(Line(x, y, -.3f, .02f, .3f, .08f), Line(x, y, .3f, .08f, -.2f, -.75f))) - .1f;
            case Element.Cold:
            {
                float d = 9f; for (int i = 0; i < 3; i++) { float a = i * Mathf.PI / 3f + Mathf.PI / 6f, c = Mathf.Cos(a) * .72f, s = Mathf.Sin(a) * .72f; d = Mathf.Min(d, Line(x, y, -c, -s, c, s)); }
                return d - .08f;
            }
            case Element.Magic: case Element.Wyrd: case Element.Pure: return (Mathf.Sqrt(Mathf.Abs(x)) + Mathf.Sqrt(Mathf.Abs(y)) - .88f) * .5f;
            default: return Mathf.Min(Line(x, y, -.55f, -.55f, .6f, .6f) - .09f, Line(x, y, -.55f, -.1f, -.1f, -.55f) - .07f);   // a blade and its guard
        }
    }

    internal static Sprite Glyph(Element e) => Make("glyph" + e, 64, (x, y) =>
    {
        float d = Shape(e, x, y), inside = Mathf.Clamp01(.5f - d * 32f), edge = Mathf.Clamp01(.5f - (d - .12f) * 32f);
        var c = Numbers.ColorOf(e) * (1f + .25f * y); c.a = 1f;
        if (e == Element.Fire) c = Color.Lerp(c, new Color(1f, .88f, .35f), Mathf.Clamp01(.5f - Drop(x * 2f, (y + .3f) * 2f) * 8f));
        var o = Color.Lerp(new Color(.05f, .04f, .04f), c, inside); o.a = edge; return o;
    });

    internal static Sprite Check => Make("check", 32, (x, y) => new Color(1f, 1f, 1f, Mathf.Clamp01(.5f - (Mathf.Min(Line(x, y, -.6f, .05f, -.15f, -.5f), Line(x, y, -.15f, -.5f, .7f, .65f)) - .13f) * 16f)));
    internal static Sprite Arrow => Make("arrow", 32, (x, y) => new Color(1f, 1f, 1f, Mathf.Clamp01(.5f - Mathf.Max(Mathf.Abs(x) - (y + .5f) * .75f, y - .45f) * 16f)));
    internal static Sprite Knob => Make("knob", 32, (x, y) => { float d = Mathf.Abs(x) * 1.6f + Mathf.Abs(y); var c = d < .62f ? new Color(.95f, .85f, .55f) : new Color(.12f, .1f, .08f); c.a = Mathf.Clamp01(.5f - (d - .92f) * 16f); return c; });

    // Behind an ability icon: dark, lit from the middle in the colour of the damage.
    internal static Sprite Tile(Element e) => Make("tile" + e, 48, (x, y) =>
    {
        var c = Color.Lerp(new Color(.05f, .045f, .05f), Numbers.ColorOf(e) * .55f, Mathf.Clamp01(1f - Mathf.Sqrt(x * x + (y + .1f) * (y + .1f)) * .8f)); c.a = 1f; return c;
    });
    internal static Sprite Frame => Make("frame", 32, (x, y) =>
    {
        float e = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)); return e > .87f ? new Color(.02f, .02f, .02f, 1f) : e > .76f ? new Color(1f, 1f, 1f, .16f + .12f * y) : Color.clear;
    }, 5);
    internal static Sprite Weight => Make("weight", 48, (x, y) =>      // an iron weight with a ring on top
    {
        float body = Mathf.Max(Mathf.Abs(x) - Mathf.Lerp(.8f, .5f, (y + .85f) / 1.15f), Mathf.Abs(y + .28f) - .57f), ring = Mathf.Abs(Mathf.Sqrt(x * x + (y - .52f) * (y - .52f)) - .27f) - .09f;
        return new Color(1f, 1f, 1f, Mathf.Clamp01(.5f - Mathf.Min(body, ring) * 20f));
    });

    // Drawn art from Windows/art, at twice its size on screen.
    internal static Sprite Load(string name, int border = 0)
    {
        if (_made.TryGetValue(name, out var s) && s != null) return s;
        var t = AvalonClock.ClockBehaviour.Tex(name + ".png");
        s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f), 200f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border)); s.hideFlags = HideFlags.HideAndDontSave; return _made[name] = s;
    }

    internal static Sprite Box => Load("ui_slot", 30);        // a dark recess with a thin bronze edge, stretched to any size
    internal static Sprite Under => Make("under", 32, (_, y) => new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01((1f - y) / 2f), 1.8f)));      // light rising from below
    internal static Sprite Plain => Make("plain", 4, (_, _) => Color.white);
}
