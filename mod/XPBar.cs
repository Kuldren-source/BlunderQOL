using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.Development;
using Awaken.TG.Main.Maps.Compasses;
using Awaken.TG.Main.UI.HUD;
using Awaken.TG.MVC.UI.Handlers.States;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// Experience toward the next level, above the compass. Each gain shows as a toast that turns into a soul and flies up into the bar.
internal static partial class XPBar
{
    internal static ConfigEntry<bool> On, Souls; internal static ConfigEntry<float> Size, Top;
    static ManualLogSource _log; static int _errors;

    const float W = 460, H = 17, Hold = .6f, Flight = 1.05f, Lag = .02f, Reserve = 25; const int Tail = 20, MaxSouls = 6;
    static readonly Color Bright = Wisps.Pale, Amber = new(.80f, .55f, .20f), Gold = new(.90f, .78f, .50f);

    class Soul { internal GameObject Go; internal Image[] Wisps; internal Image Core; internal TextMeshProUGUI Text, Shade; internal Vector2 From, Bend; internal float Age, Goal, Phase; internal bool Demo, Landed; internal Tones Tones = Golden; internal Skill Skill; internal Image Icon; internal float Big = 1f, Soft = 1f, Gain; }
    class Spark { internal Tones Tones; internal Image Pic; internal Vector2 At, Go; internal float Age, Life; }

    static GameObject _root; static CanvasGroup _group; static RectTransform _bar; static Image _fill, _ghost, _white, _bloom, _sheen; static readonly Image[] _steam = new Image[4]; static TextMeshProUGUI _pct, _pctShade, _lvl;
    static readonly List<Soul> _souls = new(); static readonly List<Spark> _sparks = new();
    static VHeroHUD _hud; static VMapCompass _compass; static Transform _content; static Vector3 _home; static float _compassTop = -1f; static bool _pushed;
    static IntPtr _hero; static float _settle, _nextLook, _nextPoll, _alpha, _flash, _big, _shown = -1f, _goal, _xp, _need; static int _level, _text = -1, _textLevel = -1; static bool _known, _demo;

    // The last thing you hit, so the soul can rise from what you just killed.
    static Anchor _lastHit; static float _lastHitAt = -99f;
    internal static void Hit(Anchor at) { _lastHit = at; _lastHitAt = Time.unscaledTime; }

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l;
        On = c.Bind("XP Bar", "Enabled", true, "Shows your experience toward the next level above the compass.");
        Souls = c.Bind("XP Bar", "SoulAnimation", true, "New experience shows as a toast that flies into the bar as a soul. Off = the bar only flashes.");
        Size = c.Bind("XP Bar", "Size", 1f, new ConfigDescription("Size of the bar.", new AcceptableValueRange<float>(.6f, 2f)));
        Top = c.Bind("XP Bar", "DistanceFromTop", 10f, new ConfigDescription("Distance from the top of the screen. The compass moves down to make room.", new AcceptableValueRange<float>(0f, 60f)));
        Beside = c.Bind("XP Bar", "BesidePortrait", true, "Shows experience and the skill you are using as two lines under health, mana and stamina. Off = above the compass.");
        SkillOn = c.Bind("XP Bar", "SkillBar", true, "Shows the skill you are using in a purple bar under the experience bar, while it is earning experience.");
        SkillStay = c.Bind("XP Bar", "SkillBarSeconds", 6f, new ConfigDescription("How long the skill bar stays after the last gain, in seconds.", new AcceptableValueRange<float>(2f, 30f)));
    }

    internal static void Demo() { _demo = On.Value; _skillDemo = SkillsWanted; }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try { Run(); }
        catch (Exception e)
        {
            _log.LogError(e);
            if (++_errors >= 3) { _log.LogError("The XP bar is off for this session."); if (_root != null) _root.SetActive(false); try { PushCompass(false); HudBars.Back(); } catch { } }
        }
    }

    internal static bool HudShown()
    {
        if (_hud == null || !_hud.gameObject.activeInHierarchy) return false;
        var stack = UIStateStack.Instance; var state = stack == null ? null : stack.State;
        return state == null || (state.HudState & HUDState.CompassHidden) == 0;
    }

    static void Run()
    {
        float now = Time.unscaledTime, dt = Time.timeScale == 0f ? 0f : Mathf.Min(Time.unscaledDeltaTime, .05f);
        if (now >= _nextLook)
        {
            _nextLook = now + 1f;
            if (_hud == null) _hud = UnityEngine.Object.FindAnyObjectByType<VHeroHUD>();
            if (_compass == null) { _compass = UnityEngine.Object.FindAnyObjectByType<VMapCompass>(); _content = null; _compassTop = -1f; _pushed = false; }
        }
        var hero = Hero.Current;
        if (hero == null || hero.HasBeenDiscarded) { _hero = IntPtr.Zero; _known = false; ForgetSkills(); }
        else if (hero.Pointer != _hero) { _hero = hero.Pointer; _settle = now + 3f; _known = false; ClearSouls(); ForgetSkills(); }

        bool any = On.Value || SkillsWanted, show = any && _hero != IntPtr.Zero && now >= _settle && HudShown();
        if (!any) { if (_pushed) PushCompass(false); if (_docked) { HudBars.Back(); Undock(); } }
        if (_root == null) { if (!show || !Numbers.Ready()) return; Build(); }
        _alpha = Mathf.MoveTowards(_alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 4f); _group.alpha = _alpha;
        if (!show) return;      // experience from conversations is noticed once the HUD is back, so its soul is not missed

        if (now >= _nextPoll) { _nextPoll = now + .1f; Look(hero); PushCompass(!_docked); }
        if (!_known) return;
        bool docked = Dock(), above = On.Value && !docked; if (_bar.gameObject.activeSelf != above) _bar.gameObject.SetActive(above); if (_line.gameObject.activeSelf == docked) _line.gameObject.SetActive(!docked);
        TickSkills(hero, now, dt);
        if (_demo) { _demo = false; if (Souls.Value) Launch(50f, _goal, true); else Land(_goal, false); }
        for (int i = _souls.Count - 1; i >= 0; i--) if (!Fly(_souls[i], dt)) { UnityEngine.Object.Destroy(_souls[i].Go); _souls.RemoveAt(i); }
        if (On.Value) Draw(dt); if (docked) DrawDock(now, dt); Sparks(dt);
    }

    // The game sets XP back to what is left over at each new level.
    static void Look(Hero hero)
    {
        var dev = hero.Development; if (dev == null) return;
        float xp = dev.XP.ModifiedValue, need = dev.XPForNextLevel.ModifiedValue; int level = Mathf.RoundToInt(dev.Level.ModifiedValue); if (need <= 0f) return;
        float total = level + Mathf.Clamp(xp / need, 0f, .9999f);
        if (!_known) { _known = true; _shown = _goal = total; _log.LogInfo($"Level {level}, {xp:0} of {need:0} XP"); }
        else if (level != _level || Mathf.Abs(xp - _xp) >= .5f)
        {
            float gain = xp - _xp;
            if (level > _level) { gain = _need - _xp + xp; for (int l = _level + 2; l <= level; l++) gain += HeroDevelopment.RequiredExpFor(l); }
            if (level < _level || gain <= 0f) { ClearSouls(); _shown = _goal = total; }
            else if (!On.Value) _shown = _goal = total;
            else if (Souls.Value && _souls.Count < MaxSouls) Launch(gain, total, false);
            else Land(total, true);
        }
        _xp = xp; _need = need; _level = level;
    }

    // ---- the soul

    static float Wide => 1080f * Screen.width / Screen.height;
    static Vector2 Tip => _docked ? OnStrip(_gold, Mathf.Repeat(_shown, 1f)) : new(Wide / 2f + (-W / 2f + W * Mathf.Repeat(_shown, 1f)) * Size.Value, 1080f - Top.Value - H / 2f * Size.Value);

    static void Launch(float gain, float goal, bool demo, Skill skill = null)
    {
        var from = new Vector2(Wide / 2f, 1080f * .34f); var cam = Camera.main;
        if (!demo && (skill == null || skill.Strikes) && _lastHit != null && cam != null && Time.unscaledTime - _lastHitAt < 4f)
        {
            var p = cam.WorldToScreenPoint(_lastHit.Point); float k = 1080f / Screen.height;
            if (p.z > 0f) from = new Vector2(Mathf.Clamp(p.x * k, 140f, Wide - 140f), Mathf.Clamp(p.y * k, 160f, 800f));
        }
        from.y -= _souls.Count(s => s.Age < Hold) * 40f; float side = UnityEngine.Random.value < .5f ? -1f : 1f;
        var g = Node("soul", _root.transform); var soul = new Soul { Go = g.gameObject, From = from, Goal = goal, Demo = demo, Phase = UnityEngine.Random.value * 6f, Wisps = new Image[Tail], Skill = skill, Tones = skill == null ? Golden : Purple, Big = (skill == null ? 1f : .75f) * (_docked ? .62f : 1f), Soft = _docked ? skill == null ? .75f : .55f : 1f, Gain = gain };
        soul.Bend = new Vector2(Mathf.Lerp(from.x, Wide / 2f, .3f) + side * UnityEngine.Random.Range(120f, 240f), Mathf.Lerp(from.y, 1080f, .35f));
        if (_docked) { var to = skill == null ? Tip : SkillTip; soul.Bend = new Vector2(Mathf.Lerp(from.x, to.x, .25f) + UnityEngine.Random.Range(-60f, 60f), from.y + UnityEngine.Random.Range(60f, 150f)); }
        for (int i = Tail - 1; i >= 0; i--) soul.Wisps[i] = Pic(g, Wisps.Puff(i), Color.clear);
        soul.Core = Pic(g, Wisps.Puff(1), Color.clear);
        string much = Mathf.Max(1, Mathf.RoundToInt(gain)).ToString("#,0"), words = skill == null ? $"+{much} XP" : $"+{much} {skill.Name}"; int font = (skill == null ? 30 : 22) - (_docked ? 6 : 0); if (_docked && skill != null) words = "";      // a skill says what it got on its own line instead
        soul.Shade = Words(g, words, font, Color.black); soul.Text = Words(g, words, font, skill == null ? Bright : Purple.Pale);
        if (skill != null) { soul.Icon = Pic(g, null, Color.clear); soul.Icon.preserveAspect = true; soul.Icon.enabled = false; soul.Icon.rectTransform.sizeDelta = Vector2.one * (_docked ? 19f : 30f); }
        g.SetAsLastSibling(); _souls.Add(soul); Fly(soul, 0f);
    }

    static Vector2 Along(Soul s, float t, Vector2 end)
    {
        t = Mathf.Pow(Mathf.Clamp01(t), 1.7f); var p = (1 - t) * (1 - t) * s.From + 2 * t * (1 - t) * s.Bend + t * t * end;      // slow to rise, then it rushes in
        p.x += Mathf.Sin(t * 13f + s.Phase) * 16f * (1f - t) * Mathf.Min(1f, t * 6f); return p;
    }

    static bool Fly(Soul s, float dt)
    {
        s.Age += dt; float t = (s.Age - Hold) / Flight, gather = Mathf.Clamp01(s.Age / Hold), breathe = 1f + .12f * Mathf.Sin(s.Age * 11f); var end = s.Skill == null ? Tip : SkillTip;
        if (t >= 1f && !s.Landed) { s.Landed = true; if (s.Skill == null) Land(s.Goal, !s.Demo); else { LandSkill(s.Goal, !s.Demo); if (_docked) Plus(_violet, s.Gain); } }
        for (int i = 0; i < Tail; i++)
        {
            float u = t - i * Lag * (1f + i * .05f), f = 1f - i / (float)Tail; var w = s.Wisps[i];
            var at = Along(s, u, end); if (t < 0f) at += new Vector2(Mathf.Sin(s.Age * 7f + i), Mathf.Cos(s.Age * 5f + i * 1.7f)) * 9f * (1f - f);
            // Two strands curl around each other and spread out as they fall behind, stretched along the way they fly.
            var way = Along(s, u + .012f, end) - Along(s, u - .012f, end); float moving = Mathf.Clamp01(t * 4f), old = 1f - f, sway = Mathf.Sin(s.Age * 3.4f - i * .5f + s.Phase) * (4f + 24f * old) * (i % 2 == 0 ? 1f : -1f) * Mathf.Clamp01((1f - u) * 4f) * moving;
            if (way.sqrMagnitude > .0001f) at += new Vector2(-way.y, way.x).normalized * sway;
            float spin = s.Age * 22f * (i % 2 == 0 ? 1f : -1f) + i * 47f, head = way.sqrMagnitude > .0001f ? Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg : 90f;
            w.rectTransform.anchoredPosition = at; w.rectTransform.localEulerAngles = new Vector3(0f, 0f, Mathf.LerpAngle(spin, head, moving)); w.rectTransform.sizeDelta = new Vector2(Mathf.Lerp(62f, 84f + 46f * old, moving), Mathf.Lerp(62f, 34f + 30f * old, moving)) * breathe * gather * s.Big;
            var c = Color.Lerp(s.Tones.Smoke, s.Tones.Mid, f); c.a = .5f * s.Soft * Mathf.Sqrt(f) * gather * Mathf.Clamp01((1f - u) * 9f); w.color = c;
        }
        s.Core.rectTransform.anchoredPosition = Along(s, t, end); s.Core.rectTransform.sizeDelta = Vector2.one * 58f * breathe * gather * s.Big; s.Core.rectTransform.localEulerAngles = new Vector3(0f, 0f, s.Age * 60f); var heart = s.Tones.Pale; heart.a = .7f * s.Soft * gather * Mathf.Clamp01((1f - t) * 9f); s.Core.color = heart;

        float pop = s.Age < .16f ? Mathf.Lerp(.5f, 1.15f, s.Age / .16f) : Mathf.Lerp(1.15f, 1f, (s.Age - .16f) / .12f), fade = Mathf.Clamp01(s.Age / .1f) * Mathf.Clamp01(1f - t / .35f); var place = s.From + new Vector2(0, 34f + Mathf.Max(0f, t) * 60f);
        s.Text.rectTransform.anchoredPosition = place; s.Shade.rectTransform.anchoredPosition = place + new Vector2(1.5f, -2f); s.Text.rectTransform.localScale = s.Shade.rectTransform.localScale = Vector3.one * pop; s.Text.alpha = fade; s.Shade.alpha = fade * .85f;
        if (s.Icon != null)      // the skill's picture rides in the heart of the wisp
        {
            if (!s.Icon.enabled) { var pic = IconStore.Get(s.Skill.Icon); if (pic != null) { s.Icon.sprite = pic; s.Icon.enabled = true; } }
            s.Icon.rectTransform.anchoredPosition = Along(s, t, end); s.Icon.rectTransform.localScale = Vector3.one * pop * Mathf.Lerp(1f, .6f, t); s.Icon.color = new Color(1f, 1f, 1f, (_docked ? .8f : 1f) * gather * Mathf.Clamp01((1f - t) * 7f));
        }
        return t < 1f + Tail * Lag * 2f;
    }

    static void ClearSouls() { foreach (var s in _souls) if (s.Go != null) UnityEngine.Object.Destroy(s.Go); _souls.Clear(); }

    static void Land(float goal, bool real) { if (_docked) Surge(_gold, goal - _shown, false); if (real) _goal = Mathf.Max(_goal, goal); _flash = 1f; Burst(Tip, _docked ? 3 : 9, _docked ? 45f : 90f); }

    // ---- the bar

    static void Draw(float dt)
    {
        int before = Mathf.FloorToInt(_shown); _shown = Mathf.MoveTowards(_shown, _goal, dt * Mathf.Max(.12f, (_goal - _shown) * 2.5f));
        if (Mathf.FloorToInt(_shown) > before) { _big = 1f; _flash = 1f; if (_docked) Surge(_gold, 1f, true); for (int i = 0; i < 5; i++) Burst(_docked ? OnStrip(_gold, .1f + .2f * i) : new Vector2(Wide / 2f + (i - 2) * W * .22f * Size.Value, Tip.y), _docked ? 3 : 7, _docked ? 60f : 140f); }
        _flash = Mathf.MoveTowards(_flash, 0f, dt * 1.5f); _big = Mathf.MoveTowards(_big, 0f, dt * .7f);
        float part = Mathf.Repeat(_shown, 1f), ahead = Mathf.FloorToInt(_goal) > Mathf.FloorToInt(_shown) ? 1f : Mathf.Repeat(_goal, 1f), inner = W - 6f, blink = _flash * (.8f + .2f * Mathf.Sin(Time.unscaledTime * 14f));
        _bar.anchoredPosition = new Vector2(0, -Top.Value - H / 2f * Size.Value); _bar.localScale = Vector3.one * Size.Value * (1f + .05f * _flash * _flash + .08f * _big * _big);
        Span(_fill, 0f, part * inner); Span(_ghost, part * inner, Mathf.Max(0f, ahead - part) * inner); Span(_white, 0f, part * inner);
        _fill.color = Color.Lerp(Amber, Bright, .08f + .45f * _flash); _ghost.color = new Color(1f, .93f, .72f, .6f); _white.color = new Color(1f, .95f, .8f, .4f * blink);
        var glow = Color.Lerp(Amber, Gold, _big); glow.a = Mathf.Max(.45f * blink, .6f * _big); _bloom.color = glow;
        float sweep = Mathf.Repeat(Time.unscaledTime * .22f, 1.6f); _sheen.rectTransform.anchoredPosition = new Vector2(3f + sweep * part * inner, 0); _sheen.color = new Color(1f, 1f, 1f, sweep < 1f ? .3f * Mathf.Sin(sweep * Mathf.PI) * Mathf.Clamp01(part * 6f) : 0f);

        for (int i = 0; i < _steam.Length; i++)      // smoke curling off the end of the bar
        {
            float life = Mathf.Repeat(Time.unscaledTime * .28f + i / (float)_steam.Length, 1f); var r = _steam[i].rectTransform; r.anchoredPosition = new Vector2(-W / 2f + 3f + part * inner - 26f * life + Mathf.Sin(Time.unscaledTime + i * 2f) * 5f, Mathf.Sin(Time.unscaledTime * .8f + i * 1.9f) * 7f * life);
            r.sizeDelta = new Vector2(46f + 44f * life, 26f + 18f * life); var mist = Color.Lerp(Wisps.Pale, Wisps.Smoke, life); mist.a = (.5f + .4f * _flash) * Mathf.Sin(life * Mathf.PI); _steam[i].color = mist;
        }

        int tenths = Mathf.FloorToInt(part * 1000f), level = Mathf.FloorToInt(_shown);
        if (tenths != _text) { _text = tenths; _pct.text = _pctShade.text = (tenths / 10f).ToString("0.0") + "%"; }
        if (level != _textLevel) { _textLevel = level; _lvl.text = level.ToString(); }
        _pct.color = Color.Lerp(new Color(.96f, .95f, .90f), Color.white, _flash); _pct.rectTransform.localScale = _pctShade.rectTransform.localScale = Vector3.one * (1f + .25f * _flash * _flash);
        _lvl.color = Color.Lerp(Gold, Color.white, _big);
    }

    static void Span(Image i, float x, float w) { i.rectTransform.anchoredPosition = new Vector2(3f + x, 0); i.rectTransform.sizeDelta = new Vector2(w, H - 6f); }

    static void Burst(Vector2 at, int n, float speed, Tones tones = null)
    {
        for (int i = 0; i < n && _sparks.Count < 90; i++)
        {
            float a = UnityEngine.Random.value * Mathf.PI * 2f, v = speed * UnityEngine.Random.Range(.3f, 1f);
            _sparks.Add(new Spark { Tones = tones ?? Golden, Pic = Pic(_root.transform, Wisps.Puff(i), Color.clear), At = at, Go = new Vector2(Mathf.Cos(a) * v, Mathf.Sin(a) * v * .6f - 20f), Life = UnityEngine.Random.Range(.7f, 1.4f) });
        }
    }

    static void Sparks(float dt)
    {
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i]; s.Age += dt; if (s.Age >= s.Life) { UnityEngine.Object.Destroy(s.Pic.gameObject); _sparks.RemoveAt(i); continue; }
            float left = 1f - s.Age / s.Life; s.At += s.Go * dt; s.Go *= 1f - 2.8f * dt; s.Go.y += 16f * dt; s.Pic.rectTransform.anchoredPosition = s.At; s.Pic.rectTransform.sizeDelta = Vector2.one * (34f - 18f * left); s.Pic.rectTransform.localEulerAngles = new Vector3(0f, 0f, s.At.x * 3f + s.Age * 50f);
            var c = Color.Lerp(s.Tones.Smoke, s.Tones.Pale, left); c.a = .7f * left; s.Pic.color = c;
        }
    }

    // ---- making room above the compass

    static void PushCompass(bool on)
    {
        if (_compass == null) return;
        if (_content == null) { if (_compass.content == null) return; _content = _compass.content.transform; _home = _content.localPosition; }
        if (!on) { _content.localPosition = _home; _pushed = false; return; }
        if (_compassTop < 0f)
        {
            if (!_compass.gameObject.activeInHierarchy || _compass.content.alpha < .9f) return;
            float top = float.MaxValue; string what = "";
            foreach (var g in _content.GetComponentsInChildren<Graphic>(false))
            {
                if (g == null || !g.enabled || g.color.a * g.canvasRenderer.GetInheritedAlpha() < .05f) continue;
                var rt = g.rectTransform; float lo = rt.TransformPoint(new Vector3(0, rt.rect.yMin, 0)).y, hi = rt.TransformPoint(new Vector3(0, rt.rect.yMax, 0)).y;
                if (hi - lo < 3f || hi - lo > Screen.height * .15f || lo < Screen.height * .6f) continue;
                if (Screen.height - hi < top) { top = Screen.height - hi; what = g.name; }
            }
            if (top == float.MaxValue) return;
            _compassTop = Mathf.Max(0f, top); _log.LogInfo($"Compass starts {_compassTop:0} px from the top ({what}), screen {Screen.width}x{Screen.height}");
        }
        float room = (Top.Value + ((On.Value ? Reserve : 6f) + (SkillsWanted ? SkillDrop : 0f)) * Size.Value) * Screen.height / 1080f, down = Mathf.Clamp(room - _compassTop, 0f, Screen.height * .09f); var parent = _content.parent;
        _content.localPosition = _home + (parent == null ? Vector3.down * down : parent.InverseTransformVector(Vector3.down * down)); _pushed = true;
    }

    // ---- pieces

    static Sprite Glow => Art.Make("xpglow", 64, (x, y) => { float r = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)); return new Color(1f, 1f, 1f, r * r * (1.6f - .6f * r)); });
    static Sprite Liquid => Art.Make("xpfill", 32, (x, y) => { float v = y > .25f ? 1f : Mathf.Lerp(.45f, .85f, (y + 1f) / 1.25f); return new Color(v, v, v, 1f); });
    internal static Sprite Rim => Art.Make("xprim", 32, (x, y) =>
    {
        float e = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)); if (e > .94f || e > .76f && e < .82f) return new Color(.05f, .035f, .02f, .95f);
        if (e >= .82f) { var c = Color.Lerp(new Color(.43f, .32f, .17f), new Color(.93f, .82f, .56f), (y + 1f) / 2f); c.a = 1f; return c; }
        return Color.clear;
    }, 5);
    static Sprite Gem => Art.Make("xpgem", 64, (x, y) =>
    {
        float d = Mathf.Abs(x) + Mathf.Abs(y); if (d > .98f) return Color.clear; if (d > .92f || d > .74f && d < .79f) return new Color(.05f, .035f, .02f, 1f);
        var c = d >= .79f ? Color.Lerp(new Color(.43f, .32f, .17f), new Color(.93f, .82f, .56f), (y + 1f) / 2f) : Color.Lerp(new Color(.07f, .045f, .02f), new Color(.25f, .16f, .06f), (y + 1f) / 2f); c.a = 1f; return c;
    });

    static RectTransform Node(string n, Transform p) { var g = new GameObject(n) { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(p, false); var r = g.AddComponent<RectTransform>(); r.anchorMin = r.anchorMax = Vector2.zero; r.sizeDelta = Vector2.zero; return r; }
    static Image Pic(Transform p, Sprite s, Color c) { var i = Node("i", p).gameObject.AddComponent<Image>(); i.sprite = s; i.color = c; i.raycastTarget = false; return i; }
    static TextMeshProUGUI Words(Transform p, string s, float size, Color c)
    {
        var t = Node("t", p).gameObject.AddComponent<TextMeshProUGUI>(); t.font = Numbers.DigitFont; t.fontSize = size; t.fontStyle = FontStyles.Bold; t.color = c; t.text = s; t.alignment = TextAlignmentOptions.Center; t.raycastTarget = false; t.enableWordWrapping = false; t.rectTransform.sizeDelta = new Vector2(400, 60); return t;
    }
    static void Middle(Graphic g, float x, float y, float w, float h) { var r = g.rectTransform; r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h); }

    static void Build()
    {
        _root = new GameObject("BlunderXP") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
        var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 1;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false; _group.alpha = 0f;
        _bar = Node("bar", _root.transform); _bar.anchorMin = _bar.anchorMax = new Vector2(.5f, 1f); _bar.sizeDelta = new Vector2(W, H);
        _bloom = Pic(_bar, Glow, Color.clear); Middle(_bloom, 0, 0, W * 1.25f, 110);
        Middle(Pic(_bar, Art.Plain, new Color(.045f, .035f, .025f, .85f)), 0, 0, W - 4, H - 4);
        var clip = Node("clip", _bar); clip.anchorMin = Vector2.zero; clip.anchorMax = Vector2.one; clip.gameObject.AddComponent<RectMask2D>();
        Image Strip(Sprite sp) { var i = Pic(clip, sp, Color.clear); i.rectTransform.anchorMin = i.rectTransform.anchorMax = i.rectTransform.pivot = new Vector2(0, .5f); return i; }
        _fill = Strip(Liquid); _ghost = Strip(Liquid); _white = Strip(Art.Plain); _sheen = Strip(Wisps.Puff(2)); _sheen.rectTransform.pivot = new Vector2(.5f, .5f); _sheen.rectTransform.sizeDelta = new Vector2(150, H * 2.6f);
        for (int i = 1; i < 10; i++) Middle(Pic(_bar, Art.Plain, new Color(0, 0, 0, .4f)), -W / 2f + 3 + (W - 6) * i / 10f, 0, 1, H - 6);
        var rim = Pic(_bar, Rim, Color.white); rim.type = Image.Type.Sliced; rim.pixelsPerUnitMultiplier = 1.6f; Middle(rim, 0, 0, W, H);
        for (int i = 0; i < _steam.Length; i++) { _steam[i] = Pic(_bar, Wisps.Puff(i), Color.clear); Middle(_steam[i], 0, 0, 10, 10); }
        Middle(Pic(_bar, Gem, Color.white), -W / 2f - 8, 0, 33, 33); Middle(Pic(_bar, Gem, Color.white), W / 2f + 4, 0, 16, 16);
        _lvl = Words(_bar, "", 13, Gold); Middle(_lvl, -W / 2f - 8, 0, 60, 30);
        _pctShade = Words(_bar, "", 13, new Color(0, 0, 0, .9f)); Middle(_pctShade, 1, -1.2f, 100, 30); _pct = Words(_bar, "", 13, Color.white); Middle(_pct, 0, 0, 100, 30);
        BuildSkill(); _log.LogInfo("XP bar ready");
    }
}

public class XPBehaviour : MonoBehaviour
{
    public XPBehaviour(IntPtr p) : base(p) { }
    void LateUpdate() => XPBar.Tick();
}
