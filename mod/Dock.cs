using System;
using Awaken.TG.Main.Character;
using AvalonCombatText;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// Experience and the skill in use as two more lines under health, mana and stamina, worn like the game's own.
internal static partial class XPBar
{
    internal static ConfigEntry<bool> Beside;

    const float XPHigh = 26, SkillHigh = 24, Gap = 8, IconBig = 44;      // as if the screen were 2160 high
    class Strip { internal RectTransform At; internal CanvasGroup Group; internal Image Ghost, Fill, White, Bloom, Tile, Icon; internal readonly Image[] Steam = new Image[2]; internal TextMeshProUGUI Name, NameShade, Part, PartShade; internal Vector2 Mid, Size; internal string Said; internal int Tenths = -1; internal Image Edge, Sweep; internal TextMeshProUGUI Plus; internal float Age = 99f, Force, PlusAge = 99f; internal bool Up; }
    static Strip _gold, _violet; static bool _docked;

    static Vector2 OnStrip(Strip s, float part) => new(s.Mid.x + (part - .5f) * s.Size.x, s.Mid.y);

    // Takes its place under the bars. False if the bars can't be found, then everything goes above the compass as before.
    static bool Dock()
    {
        if (!Beside.Value) { if (_docked) Undock(); HudBars.Place(_hud, 0f, _log); return false; }
        float k = Size.Value, room = (On.Value ? XPHigh * k + Gap : 0f) + (SkillsWanted ? SkillHigh * k + Gap : 0f);
        if (!HudBars.Place(_hud, room, _log)) { if (_docked) Undock(); return false; }
        if (_gold == null) { _gold = BuildStrip("xp line"); _violet = BuildStrip("skill line"); }
        _docked = true; float unit = 1080f / Screen.height, u = HudBars.U * unit, y = HudBars.Foot * unit, left = HudBars.Left * unit, wide = HudBars.Long * u;
        void Put(Strip s, float high) { y -= Gap * u; s.Size = new Vector2(wide, high * k * u); s.Mid = new Vector2(left + wide / 2f, y - s.Size.y / 2f); y -= s.Size.y; s.At.anchoredPosition = s.Mid; s.At.sizeDelta = s.Size; }
        if (On.Value) Put(_gold, XPHigh); if (SkillsWanted) Put(_violet, SkillHigh);
        return true;
    }

    static void Undock() { _docked = false; if (_gold != null) { _gold.At.gameObject.SetActive(false); _violet.At.gameObject.SetActive(false); } }

    // What makes a gain feel good, in two sizes. Most of the time: a thin outline that swells and fades with one soft sweep of light, half a second in all.
    // A new level: the outline breathes twice while a brighter surge runs the whole line. Nothing flickers, and a gain never cuts a level's moment short.
    const float Small = .55f, Large = 1.7f;
    static void Surge(Strip s, float share, bool up)
    {
        if (s == null || !up && s.Up && s.Age < Large) return;
        s.Up = up; s.Age = 0f; s.Force = up ? 1f : Mathf.Lerp(.35f, .7f, Mathf.Clamp01(share * 12f));
    }
    static void Plus(Strip s, float gain) { if (s == null || gain < .5f) return; s.Plus.text = $"+{Mathf.RoundToInt(gain):#,0}"; s.PlusAge = 0f; }

    static void Pulse(Strip s, float part, Color bright, float dt)
    {
        s.Age += dt; s.PlusAge += dt; float t = s.Age / (s.Up ? Large : Small), h = s.Size.y;
        if (t >= 1f) { s.Edge.enabled = s.Sweep.enabled = false; s.At.localScale = Vector3.one; }
        else
        {
            float swell = s.Up ? Mathf.Clamp01(t * 8f) * (.62f + .38f * Mathf.Cos(t * Mathf.PI * 4f)) * Mathf.Clamp01((1f - t) * 2.2f) : Mathf.Clamp01(t * 5f) * (1f - t) * (1f - t) * 1.5f;
            var c = bright; c.a = Mathf.Clamp01(swell * s.Force * 1.15f); s.Edge.color = c; s.Edge.enabled = true;
            float run = Mathf.Clamp01(t / (s.Up ? .5f : .85f)); run = 1f - (1f - run) * (1f - run); float end = s.Up ? 1f : Mathf.Max(part, .06f);
            s.Sweep.rectTransform.anchoredPosition = new Vector2(run * end * s.Size.x, 0f); s.Sweep.rectTransform.sizeDelta = new Vector2(h * (s.Up ? 13f : 7f), h * 2.2f);
            c = Color.Lerp(bright, Color.white, .5f); c.a = Mathf.Sin(run * Mathf.PI) * s.Force * (s.Up ? .95f : .6f); s.Sweep.color = c; s.Sweep.enabled = run < 1f;
            s.At.localScale = Vector3.one * (s.Up ? 1f + .025f * Mathf.Sin(Mathf.Clamp01(t * 3f) * Mathf.PI) : 1f);
        }
        float p = s.PlusAge / 1.1f; s.Plus.alpha = p >= 1f ? 0f : Mathf.Clamp01(p * 8f) * Mathf.Clamp01((1f - p) * 2.5f) * .9f; s.Plus.rectTransform.anchoredPosition = new Vector2(-h * 4.6f - 6f * (1f - Mathf.Clamp01(p * 5f)), 0f); s.Plus.fontSize = h * .74f;
    }

    static void DrawDock(float now, float dt)
    {
        bool one = On.Value, two = SkillsWanted && _cur != null; if (_gold.At.gameObject.activeSelf != one) _gold.At.gameObject.SetActive(one); if (_violet.At.gameObject.activeSelf != two) _violet.At.gameObject.SetActive(two);
        float seen = HudBars.Alpha;
        if (one)
        {
            int level = Mathf.FloorToInt(_shown); _gold.Group.alpha = seen;
            Paint(_gold, Mathf.Repeat(_shown, 1f), Mathf.FloorToInt(_goal) > level ? 1f : Mathf.Repeat(_goal, 1f), _flash, _big, new Color(1f, .72f, .24f), Bright, Golden, $"Level {level}", now); Pulse(_gold, Mathf.Repeat(_shown, 1f), Bright, dt);
        }
        if (two)
        {
            int level = Mathf.FloorToInt(_sShown); bool full = level >= ProficiencyStats.MaxProficiencyLevel; _violet.Group.alpha = seen * _sAlpha;
            Paint(_violet, full ? 1f : Mathf.Repeat(_sShown, 1f), full || Mathf.FloorToInt(_sGoal) > level ? 1f : Mathf.Repeat(_sGoal, 1f), _sFlash, _sBig, new Color(.66f, .36f, 1f), Lilac, Purple, $"{_cur.Name} {level}", now); Pulse(_violet, full ? 1f : Mathf.Repeat(_sShown, 1f), Lilac, dt);
            float big = IconBig * Size.Value * HudBars.U * 1080f / Screen.height; var pic = IconStore.Get(_cur.Icon); _violet.Icon.enabled = _violet.Tile.enabled = pic != null; if (pic != null && _violet.Icon.sprite != pic) _violet.Icon.sprite = pic;
            _violet.Tile.rectTransform.anchoredPosition = _violet.Icon.rectTransform.anchoredPosition = new Vector2(big * .62f, 0f); _violet.Tile.rectTransform.sizeDelta = Vector2.one * big; _violet.Icon.rectTransform.sizeDelta = Vector2.one * big * .78f * (1f + .1f * _sFlash * _sFlash + .2f * _sBig * _sBig);
        }
    }

    static void Paint(Strip s, float part, float ahead, float flash, float big, Color body, Color bright, Tones smoke, string name, float now)
    {
        s.Fill.fillAmount = s.White.fillAmount = Inside(part); s.Ghost.fillAmount = Inside(ahead);
        s.Fill.color = Color.Lerp(body, bright, .22f * flash + .25f * big); var c = bright; c.a = .55f; s.Ghost.color = c; c.a = .12f * flash + .2f * big; s.White.color = c;
        c = Color.Lerp(smoke.Mid, smoke.Pale, big); c.a = .16f * flash + .4f * big; s.Bloom.color = c;
        for (int i = 0; i < s.Steam.Length; i++)      // a little smoke off the end of what is filled
        {
            float life = Mathf.Repeat(now * .28f + i / (float)s.Steam.Length, 1f), h = s.Size.y; var r = s.Steam[i].rectTransform; r.anchoredPosition = new Vector2(part * s.Size.x - h * 1.6f * life, Mathf.Sin(now * .8f + i * 1.9f) * h * .3f * life);
            r.sizeDelta = new Vector2(h * (2.2f + 2f * life), h * (1.3f + .9f * life)); c = Color.Lerp(smoke.Pale, smoke.Smoke, life); c.a = (.22f + .25f * flash) * Mathf.Sin(life * Mathf.PI); s.Steam[i].color = c;
        }
        float font = s.Size.y * .82f; if (Mathf.Abs(s.Name.fontSize - font) > .05f) foreach (var t in new[] { s.Name, s.NameShade, s.Part, s.PartShade }) t.fontSize = font;
        if (name != s.Said) { s.Said = name; s.Name.text = s.NameShade.text = name; }
        int tenths = Mathf.FloorToInt(part * 1000f); if (tenths != s.Tenths) { s.Tenths = tenths; s.Part.text = s.PartShade.text = tenths >= 1000 ? "max" : (tenths / 10f).ToString("0.0") + "%"; }
    }

    static float Inside(float part) => part <= 0f ? 0f : .006f + .988f * part;

    // Streaks along the bar, dark flecks, bright edges and torn ends. White, so any colour can be laid over it.
    static Sprite Worn => Art.Make("wornbar", 256, (x, y) =>
    {
        float px = (x + 1f) * 329f, py = (y + 1f) * 13f, edge = Wisps.Noise(px * .11f, 3f) * .7f + Wisps.Noise(px * .43f, 8f) * .3f, foot = Wisps.Noise(px * .11f, 31f) * .7f + Wisps.Noise(px * .43f, 47f) * .3f;
        float top = .96f - .2f * edge * edge * edge, low = -.96f + .2f * foot * foot * foot, tear = Wisps.Noise(py * .35f, 5f) * 11f + Wisps.Noise(py * .9f, 9f) * 4f, far = 658f - tear - Mathf.Max(0f, y) * 13f, near = Wisps.Noise(py * .5f, 21f) * 5f;
        float a = Mathf.Clamp01((top - y) * 7f) * Mathf.Clamp01((y - low) * 7f) * Mathf.Clamp01((far - px) * .5f) * Mathf.Clamp01((px - near) * .5f);
        float streak = Wisps.Noise(px * .018f, py * .42f) * .6f + Wisps.Noise(px * .05f + 7f, py * .8f) * .4f, fleck = Wisps.Noise(px * .27f + 3f, py * .27f + 11f) * .62f + Wisps.Noise(px * .61f, py * .61f + 5f) * .38f, shine = Mathf.Clamp01(Wisps.Noise(px * .013f + 2f, py * .09f + 4f) * 1.5f - .6f), v = .50f + .16f * streak + .05f * y + .42f * shine * shine;
        v *= 1f - .7f * Mathf.Clamp01((fleck - .70f - .13f * px / 658f) * 9f); v = Mathf.Lerp(v, .95f, .3f * Mathf.Clamp01(1f - Mathf.Abs(y - top + .1f) * 9f)); v = Mathf.Lerp(v, 1f, .75f * Mathf.Clamp01(1f - Mathf.Abs(y - low - .1f) * 9f)); return new Color(v, v, v, a);
    });

    static Strip BuildStrip(string name)
    {
        var s = new Strip { At = Node(name, _root.transform) }; s.Group = s.At.gameObject.AddComponent<CanvasGroup>(); s.At.gameObject.SetActive(false); s.At.SetAsFirstSibling();
        Image Whole(Sprite sp, Color c, float grow) { var i = Pic(s.At, sp, c); var r = i.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = Vector2.one * -grow; r.offsetMax = Vector2.one * grow; return i; }
        Image Part(Color c) { var i = Whole(Worn, c, 0f); i.type = Image.Type.Filled; i.fillMethod = Image.FillMethod.Horizontal; i.fillOrigin = 0; i.fillAmount = 0f; return i; }
        s.Bloom = Whole(Glow, Color.clear, 22f); s.Edge = Whole(Worn, Color.clear, 3f); s.Edge.enabled = false; Whole(Worn, new Color(0f, 0f, 0f, .8f), 1.5f); Whole(Worn, new Color(.16f, .15f, .15f, .9f), 0f);
        s.Ghost = Part(Color.clear); s.Fill = Part(Color.clear); s.White = Part(Color.clear);
        var clip = Node("clip", s.At); clip.anchorMin = Vector2.zero; clip.anchorMax = Vector2.one; clip.gameObject.AddComponent<RectMask2D>(); s.Sweep = Pic(clip, Glow, Color.clear); s.Sweep.enabled = false; s.Sweep.rectTransform.anchorMin = s.Sweep.rectTransform.anchorMax = new Vector2(0f, .5f);
        for (int i = 0; i < s.Steam.Length; i++) { s.Steam[i] = Pic(s.At, Wisps.Puff(i), Color.clear); s.Steam[i].rectTransform.anchorMin = s.Steam[i].rectTransform.anchorMax = new Vector2(0f, .5f); }
        TextMeshProUGUI Say(bool right, Color c, Vector2 off)
        {
            var t = Words(s.At, "", 10, c); t.alignment = right ? TextAlignmentOptions.Right : TextAlignmentOptions.Left; var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(8f, -6f) + off; r.offsetMax = new Vector2(-12f, 6f) + off; return t;
        }
        var ink = new Color(0f, 0f, 0f, .9f); var pale = new Color(.98f, .96f, .92f); var by = new Vector2(.8f, -.9f); s.NameShade = Say(false, ink, by); s.PartShade = Say(true, ink, by); s.Name = Say(false, pale, Vector2.zero); s.Part = Say(true, pale, Vector2.zero);
        s.Plus = Words(s.At, "", 10, pale); s.Plus.alignment = TextAlignmentOptions.Right; var pr = s.Plus.rectTransform; pr.anchorMin = pr.anchorMax = new Vector2(1f, .5f); pr.pivot = new Vector2(1f, .5f); pr.sizeDelta = new Vector2(120f, 30f); s.Plus.alpha = 0f;
        s.Tile = Pic(s.At, Amethyst, Color.white); s.Icon = Pic(s.At, null, Color.white); s.Icon.preserveAspect = true; foreach (var i in new[] { s.Tile, s.Icon }) { i.enabled = false; i.rectTransform.anchorMin = i.rectTransform.anchorMax = new Vector2(1f, .5f); }
        return s;
    }
}
