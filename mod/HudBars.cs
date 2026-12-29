using System;
using System.Linq;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.HUD;
using Awaken.TG.Main.Heroes.HUD.HeroBars;
using BepInEx.Logging;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BlunderQOL;

// Moves something of the game's and remembers where the game wanted it, even if the game moves it again.
internal class Nudge
{
    readonly Transform _t; Vector3 _home, _set, _size; bool _has, _scaled;
    internal Nudge(Transform t) => _t = t;
    internal void To(float right, float up = 0f, float scale = 1f)
    {
        if (_t == null) return; if (!_has || (_t.localPosition - _set).sqrMagnitude > .01f) { _home = _t.localPosition; _has = true; }
        var p = _t.parent; var by = new Vector3(right, up, 0f); _set = _home + (p == null ? by : p.InverseTransformVector(by)); _t.localPosition = _set;
        if (scale != 1f || _scaled) { if (!_scaled) { _size = _t.localScale; _scaled = true; } _t.localScale = _size * scale; }
    }
    internal void Back()
    {
        if (_t != null) { if (_has && (_t.localPosition - _set).sqrMagnitude <= .01f) _t.localPosition = _home; if (_scaled) _t.localScale = _size; }
        _has = _scaled = false;
    }
}

// Where the game's health, mana and stamina bars are drawn, in pixels, and lifting them to make room for lines of ours underneath.
// The numbers were measured from the game at 3840x2160, where the bars' own frame is 360 pixels high.
internal static class HudBars
{
    internal const float FromLeft = 295f, Long = 658f, GreenFoot = 142f;
    static VHeroHUD _hud; static Transform _frame, _bars, _icons; static Nudge _lift, _keep, _summons; static VCWyrdSkillTranslation _slide; static float _nextLook, _room; static bool _told;

    internal static float U { get; private set; }  internal static float Left { get; private set; }  internal static float Foot { get; private set; }
    internal static float Alpha => _hud == null || _hud.heroBarsCanvasGroup == null ? 1f : _hud.heroBarsCanvasGroup.alpha;

    static readonly Il2CppStructArray<Vector3> _c = new(4);
    internal static bool Measure(VHeroHUD hud, out float x, out float y, out float u)
    {
        x = y = u = 0f; if (hud == null || hud.heroBarsTransform == null) return false; var r = hud.heroBarsTransform.TryCast<RectTransform>(); if (r == null) return false;
        r.GetWorldCorners(_c); x = _c[0].x; y = _c[0].y; u = (_c[2].y - _c[0].y) / 360f; return u > .05f;
    }

    // Without the special ability the game slides the bars over to where its diamond would be.
    internal static float Slid(VHeroHUD hud)
    {
        if (hud != _hud || _slide == null || _slide.wyrdSkillAdjustmentTarget == null || _bars == null || _slide.wyrdSkillAdjustmentTarget.Pointer != _bars.Pointer) return 0f;
        var t = _slide.wyrdSkillAdjustmentTarget; return (t.anchoredPosition.x - _slide.withWyrdSkillPosition.x) * t.lossyScale.x;
    }

    internal static bool Place(VHeroHUD hud, float room, ManualLogSource log)      // room: how much to lift the bars, as if the screen were 2160 high
    {
        if (hud == null) { Back(); return false; }
        if (hud != _hud || _bars == null) { Back(); _hud = hud; Find(log); if (_bars == null) return false; }
        if (Time.unscaledTime >= _nextLook) { _nextLook = Time.unscaledTime + .5f; Icons(); }
        if (!Measure(hud, out float x, out float y, out float u)) return false;
        U = u; _room = room * u; _lift.To(0f, _room); _keep?.To(0f, -_room); _summons?.To(0f, _room);
        Left = x + FromLeft * u + Slid(hud); Foot = y + GreenFoot * u + _room; return true;
    }

    internal static void Back() { _keep?.Back(); _summons?.Back(); _lift?.Back(); _keep = _summons = _lift = null; _hud = null; _bars = _icons = _frame = null; }

    static void Find(ManualLogSource log)
    {
        _frame = _hud.heroBarsTransform; var red = _hud.GetComponentInChildren<VCHeroBars>(true); if (_frame == null || red == null || red.transform.Pointer == _frame.Pointer || !red.transform.IsChildOf(_frame)) return;
        _bars = red.transform; _lift = new Nudge(_bars); _nextLook = 0f;
        var all = _hud.GetComponentsInChildren<VCWyrdSkillTranslation>(true); _slide = all.FirstOrDefault(s => s.wyrdSkillAdjustmentTarget != null && s.wyrdSkillAdjustmentTarget.Pointer == _bars.Pointer);
        var pets = _hud.heroSummonsParent; if (pets != null && pets.IsChildOf(_frame) && !pets.IsChildOf(_bars) && !_bars.IsChildOf(pets) && pets.position.y > _bars.position.y) _summons = new Nudge(pets);
        if (_told) return; _told = true; var r = _bars.TryCast<RectTransform>(); if (r != null) r.GetWorldCorners(_c);
        log.LogInfo($"Bars picture ({_c[0].x:0},{_c[0].y:0}) to ({_c[2].x:0},{_c[2].y:0}), summons above {_summons != null}, " + string.Join("; ", all.Select(s => $"slides {(s.wyrdSkillAdjustmentTarget == null ? "nothing" : s.wyrdSkillAdjustmentTarget.name)} {s.withWyrdSkillPosition} / {s.withoutWyrdSkillPosition}")));
    }

    // The icons of what is on you stay where they are, below our lines, also if they are a part of the bars.
    static void Icons()
    {
        if (_icons != null) return; var one = _hud.GetComponentInChildren<VHUDStatus>(false); if (one == null) return; _icons = one.transform.parent;
        if (_icons != null && _icons.Pointer != _bars.Pointer && _icons.IsChildOf(_bars)) _keep = new Nudge(_icons);
    }
}
