using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Character;
using Awaken.TG.Main.General.StatTypes;
using Awaken.TG.Main.Heroes;
using AvalonCombatText;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// Under the experience bar: the skill you are using, with its icon. What it earns makes the bar glow for a moment, nothing more. The bar fades when nothing is being learned.
internal static partial class XPBar
{
    internal static ConfigEntry<bool> SkillOn; internal static ConfigEntry<float> SkillStay;

    const float SkillW = 300, SkillH = 15, SkillDrop = 24, Between = .8f, Calm = 1.8f, Turn = 4f;
    static readonly Tones Purple = new(new Color(.93f, .82f, 1f), new Color(.68f, .40f, .98f), new Color(.34f, .15f, .62f)), Golden = new(Wisps.Pale, Wisps.Gold, Wisps.Smoke);
    static readonly Color Violet = new(.50f, .24f, .86f), Lilac = new(.86f, .72f, 1f);

    internal class Tones { internal readonly Color Pale, Mid, Smoke; internal Tones(Color p, Color m, Color s) { Pale = p; Mid = m; Smoke = s; } }
    class Skill { internal ProfStatType Type; internal Craft Own; internal bool Strikes; internal float Need = 1f; internal bool Ripe(float now) => Gain > 0f && (Gain >= Need * .005f || now - Since >= 2.5f); internal string Name, Icon; internal float Total = -1f, Seen, Gain, Since; }

    static Skill[] _skills; static Skill _cur; static RectTransform _line; static CanvasGroup _lineGroup; static Image _sFill, _sGhost, _sWhite, _sBloom, _sIcon; static readonly Image[] _sSteam = new Image[3]; static TextMeshProUGUI _sName, _sShade, _sLvl;
    static float _sShown, _sGoal, _sFlash, _sBig, _sAlpha, _nextSkills, _lastLaunch = -99f, _lastGain = -99f, _curSince; static int _sText = -1, _sLevel = -1, _skillErrors; static bool _skillDemo;

    static bool SkillsWanted => SkillOn.Value && _skillErrors < 3;
    static float SkillY => Top.Value + (On.Value ? H / 2f + SkillDrop : H / 2f + 6f) * Size.Value;
    static Vector2 SkillTip => _docked ? OnStrip(_violet, Mathf.Repeat(_sShown, 1f)) : new(Wide / 2f + (-SkillW / 2f + SkillW * Mathf.Repeat(_sShown, 1f)) * Size.Value, 1080f - SkillY);

    static void ForgetSkills() { _skills = null; _cur = null; _sAlpha = 0f; _lastGain = -99f; if (_lineGroup != null) _lineGroup.alpha = 0f; }

    static void TickSkills(Hero hero, float now, float dt)
    {
        if (_line == null) return;
        if (!SkillsWanted) { if (_lineGroup.alpha > 0f) ForgetSkills(); return; }
        try
        {
            if (now >= _nextSkills) { _nextSkills = now + .2f; LookAtSkills(hero, now); Next(now); }
            DrawSkill(now, dt);
        }
        catch (Exception e) { _log.LogError(e); if (++_skillErrors >= 3) { _log.LogError("The skill bar is off for this session."); _lineGroup.alpha = 0f; } }
    }

    // Level and the part of the next one, as one number. Only your own levels count, not what gear adds.
    static void LookAtSkills(Hero hero, float now)
    {
        var stats = hero.ProficiencyStats; if (stats == null) return; int most = ProficiencyStats.MaxProficiencyLevel;
        if (_skills == null)
        {
            var strikes = new[] { ProfStatType.OneHanded, ProfStatType.TwoHanded, ProfStatType.Unarmed, ProfStatType.Archery, ProfStatType.Magic, ProfStatType.AnimalWeapon }.Where(t => t != null).Select(t => t.Pointer).ToHashSet(); var list = new List<Skill>(); foreach (var t in ProfStatType.HeroProficiencies) if (t != null) list.Add(new Skill { Type = t, Strikes = strikes.Contains(t.Pointer) });
            if (Main.Gather) foreach (var c in Gathering.All) list.Add(new Skill { Own = c, Name = c.Name });
            _skills = list.ToArray(); _log.LogInfo($"Watching {_skills.Length} skills, highest level {most}");
        }
        foreach (var s in _skills)
        {
            if (s.Own != null && !Gathering.Live) continue; var stat = s.Own != null ? null : hero.Stat(s.Type); if (s.Own == null && stat == null) continue; float own = s.Own?.Total ?? 0f; int level = s.Own != null ? Mathf.FloorToInt(own) : Mathf.RoundToInt(stat.BaseValue);
            float total = s.Own != null ? own : level >= most ? level : level + Mathf.Clamp(stats.GetProgressToNextLevel(s.Type), 0f, .9999f), was = s.Seen; s.Seen = total;
            if (s.Total < 0f || total < was - .0001f) { s.Total = total; s.Gain = 0f; if (s == _cur) _sShown = _sGoal = total; continue; }
            if (total - was < .00001f) continue;
            float gain = 0f; for (int l = Mathf.FloorToInt(was); l <= level && l < most; l++) gain += (Mathf.Min(total, l + 1) - Mathf.Max(was, l)) * NeedOf(s, l, stats);
            if (s.Gain <= 0f) s.Since = now; s.Need = NeedOf(s, Mathf.Min(level, most - 1), stats); s.Gain += Mathf.Max(gain, .001f); s.Total = total;
        }
    }

    static float NeedOf(Skill s, int level, ProficiencyStats stats) => s.Own != null ? Craft.Need(level) : stats.GetXPNeededForNextLevel(level);

    // One skill has the bar at a time. In a fight several learn at once, so it stays with one for a moment and what the others earn is saved up.
    static void Next(float now)
    {
        if (_skillDemo)
        {
            _skillDemo = false; var d = _cur ?? _skills?.FirstOrDefault(s => s.Strikes) ?? _skills?.FirstOrDefault();
            if (d != null && d.Total >= 0f) { Take(d, d.Total, now); LandSkill(d.Total, false); if (_docked) Plus(_violet, 12f); _lastLaunch = _lastGain = now; }
            return;
        }
        if (_docked && _cur == null && _skills != null) { var best = _skills.Where(s => s.Strikes && s.Total >= 0f).OrderByDescending(s => s.Total).FirstOrDefault(); if (best != null) Take(best, best.Gain > 0f ? Before(best) : best.Total, now); }      // the line starts out with your best weapon skill
        if (_skills == null || now - _lastLaunch < (_docked ? 2f : Between)) return;
        var other = _skills.Where(s => s != _cur && s.Ripe(now)).OrderBy(s => s.Since).FirstOrDefault(); bool mine = _cur != null && _cur.Ripe(now);
        bool swap = other != null && (_cur == null || !mine && now - _lastLaunch >= Calm || now - _curSince >= Turn && now - _lastLaunch >= Hold + Flight);
        var pick = swap ? other : mine ? _cur : null; if (pick == null) return;
        if (pick != _cur) Take(pick, Mathf.Max(0f, Before(pick)), now);
        float gain = pick.Gain; pick.Gain = 0f; pick.Total = pick.Seen; _lastLaunch = _lastGain = now;
        LandSkill(pick.Seen, true); if (_docked) Plus(_violet, gain);
    }

    // Where the bar stood before what is about to arrive, so you see it fill.
    static float Before(Skill s)
    {
        float left = s.Gain, at = s.Seen; var stats = Hero.Current.ProficiencyStats;
        for (int i = 0; i < 100 && left > 0f; i++)
        {
            int level = Mathf.CeilToInt(at) - 1; float need = level < 0 ? 0f : NeedOf(s, level, stats); if (need <= 0f) break;
            float part = Mathf.Min(at - level, left / need); at -= part; left -= part * need; if (left < .01f) break;
        }
        return at;
    }

    static void Take(Skill s, float from, float now)
    {
        if (s.Name == null)
        {
            s.Name = Gear.Clean((string)s.Type.DisplayName);
            try { var r = s.Type.GetIcon?.Invoke(); if (r != null && r.IsSet) s.Icon = IconStore.Request(r); } catch (Exception e) { _log.LogWarning($"No icon for {s.Name}: {e.Message}"); }
        }
        if (s.Own != null) s.Icon = s.Own.Icon();
        if (s == _cur) return;
        if (_violet != null) { _violet.Age = _violet.PlusAge = 99f; _violet.Up = false; } _cur = s; _curSince = now; _sShown = _sGoal = from; _sText = _sLevel = -1; _sFlash = _sBig = 0f; _sIcon.enabled = false; _sIcon.sprite = null;
    }

    static void LandSkill(float goal, bool real) { if (_docked) Surge(_violet, goal - _sShown, false); if (real) _sGoal = Mathf.Max(_sGoal, goal); _sFlash = 1f; _lastGain = Time.unscaledTime; }

    static void DrawSkill(float now, float dt)
    {
        bool up = _cur != null && now - _lastGain < Mathf.Max(SkillStay.Value, Hold + Flight + .5f); _sAlpha = Mathf.MoveTowards(_sAlpha, up ? 1f : _docked && _cur != null ? .6f : 0f, dt * (up ? 5f : 1.5f)); _lineGroup.alpha = _sAlpha;
        if (_cur == null || _sAlpha <= 0f) return;
        int before = Mathf.FloorToInt(_sShown); _sShown = Mathf.MoveTowards(_sShown, _sGoal, dt * Mathf.Max(.15f, (_sGoal - _sShown) * 2.5f));
        if (Mathf.FloorToInt(_sShown) > before) { _sBig = 1f; _sFlash = 1f; if (_docked) Surge(_violet, 1f, true); }
        _sFlash = Mathf.MoveTowards(_sFlash, 0f, dt * 1.5f); _sBig = Mathf.MoveTowards(_sBig, 0f, dt * .7f);
        int level = Mathf.FloorToInt(_sShown), most = ProficiencyStats.MaxProficiencyLevel; bool full = level >= most;
        float part = full ? 1f : Mathf.Repeat(_sShown, 1f), ahead = full || Mathf.FloorToInt(_sGoal) > level ? 1f : Mathf.Repeat(_sGoal, 1f), inner = SkillW - 6f, blink = _sFlash * (.8f + .2f * Mathf.Sin(now * 14f));
        _line.anchoredPosition = new Vector2(0, -SkillY); _line.localScale = Vector3.one * Size.Value * (1f + .05f * _sFlash * _sFlash + .08f * _sBig * _sBig);
        void Put(Image i, float x, float w) { i.rectTransform.anchoredPosition = new Vector2(3f + x, 0); i.rectTransform.sizeDelta = new Vector2(w, SkillH - 6f); }
        Put(_sFill, 0f, part * inner); Put(_sGhost, part * inner, Mathf.Max(0f, ahead - part) * inner); Put(_sWhite, 0f, part * inner);
        _sFill.color = Color.Lerp(Violet, Lilac, .06f + .45f * _sFlash); _sGhost.color = new Color(.90f, .80f, 1f, .6f); _sWhite.color = new Color(.95f, .88f, 1f, .4f * blink);
        var glow = Purple.Mid; glow.a = Mathf.Max(.45f * blink, .6f * _sBig); _sBloom.color = glow;
        for (int i = 0; i < _sSteam.Length; i++)
        {
            float life = Mathf.Repeat(now * .28f + i / (float)_sSteam.Length, 1f); var r = _sSteam[i].rectTransform; r.anchoredPosition = new Vector2(-SkillW / 2f + 3f + part * inner - 20f * life, Mathf.Sin(now * .8f + i * 1.9f) * 5f * life);
            r.sizeDelta = new Vector2(36f + 34f * life, 20f + 14f * life); var mist = Color.Lerp(Purple.Pale, Purple.Smoke, life); mist.a = (.45f + .4f * _sFlash) * Mathf.Sin(life * Mathf.PI); _sSteam[i].color = mist;
        }
        if (!_sIcon.enabled) { var pic = IconStore.Get(_cur.Icon); if (pic != null) { _sIcon.sprite = pic; _sIcon.enabled = true; } }
        _sIcon.rectTransform.localScale = Vector3.one * (1f + .2f * _sFlash * _sFlash);
        int tenths = full ? 1000 : Mathf.FloorToInt(part * 1000f); if (tenths != _sText) { _sText = tenths; _sName.text = _sShade.text = full ? $"{_cur.Name}  max" : $"{_cur.Name}  {(tenths / 10f).ToString("0.0")}%"; }
        if (level != _sLevel) { _sLevel = level; _sLvl.text = level.ToString(); }
        _sLvl.color = Color.Lerp(Lilac, Color.white, _sBig);
    }

    static Sprite Amethyst => Art.Make("skillgem", 64, (x, y) =>
    {
        float d = Mathf.Abs(x) + Mathf.Abs(y); if (d > .98f) return Color.clear; if (d > .92f || d > .78f && d < .83f) return new Color(.04f, .02f, .06f, 1f);
        var c = d >= .83f ? Color.Lerp(new Color(.43f, .32f, .17f), new Color(.93f, .82f, .56f), (y + 1f) / 2f) : Color.Lerp(new Color(.05f, .025f, .09f), new Color(.21f, .10f, .34f), (y + 1f) / 2f); c.a = 1f; return c;
    });

    static void BuildSkill()
    {
        _line = Node("skill", _root.transform); _line.anchorMin = _line.anchorMax = new Vector2(.5f, 1f); _line.sizeDelta = new Vector2(SkillW, SkillH); _lineGroup = _line.gameObject.AddComponent<CanvasGroup>(); _lineGroup.alpha = 0f;
        _sBloom = Pic(_line, Glow, Color.clear); Middle(_sBloom, 0, 0, SkillW * 1.25f, 80);
        Middle(Pic(_line, Art.Plain, new Color(.035f, .025f, .045f, .85f)), 0, 0, SkillW - 4, SkillH - 4);
        Image Strip(Sprite sp) { var i = Pic(_line, sp, Color.clear); i.rectTransform.anchorMin = i.rectTransform.anchorMax = i.rectTransform.pivot = new Vector2(0, .5f); return i; }
        _sFill = Strip(Liquid); _sGhost = Strip(Liquid); _sWhite = Strip(Art.Plain);
        var rim = Pic(_line, Rim, Color.white); rim.type = Image.Type.Sliced; rim.pixelsPerUnitMultiplier = 1.8f; Middle(rim, 0, 0, SkillW, SkillH);
        for (int i = 0; i < _sSteam.Length; i++) { _sSteam[i] = Pic(_line, Wisps.Puff(i), Color.clear); Middle(_sSteam[i], 0, 0, 10, 10); }
        Middle(Pic(_line, Amethyst, Color.white), -SkillW / 2f - 10, 0, 42, 42); _sIcon = Pic(_line, null, Color.white); _sIcon.preserveAspect = true; _sIcon.enabled = false; Middle(_sIcon, -SkillW / 2f - 10, 0, 22, 22);
        Middle(Pic(_line, Amethyst, Color.white), SkillW / 2f + 8, 0, 29, 29); _sLvl = Words(_line, "", 11, Lilac); Middle(_sLvl, SkillW / 2f + 8, 0, 60, 30);
        _sShade = Words(_line, "", 11.5f, new Color(0, 0, 0, .9f)); Middle(_sShade, 1, -1.2f, 290, 30); _sName = Words(_line, "", 11.5f, new Color(.97f, .94f, 1f)); Middle(_sName, 0, 0, 290, 30);
    }
}
