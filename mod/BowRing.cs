using System;
using Awaken.TG.Main.Animations.FSM.Heroes.Base;
using Awaken.TG.Main.Animations.FSM.Heroes.Machines;
using Awaken.TG.Main.Heroes;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// A small thin ring around the crosshair while a bow is drawn. It fills with the draw and turns gold when the bow is at full strength: let go. Nothing else moves or glows.
internal static class BowRing
{
    internal static ConfigEntry<bool> On; internal static ConfigEntry<float> Size, Strength;
    static ManualLogSource _log; static int _errors, _logged;

    const float Across = 46, Go = .14f;
    static GameObject _root; static RectTransform _at; static Image _shade, _arc;
    static VHeroHUD _hud; static float _nextLook;

    // What the bow last told us, and what is on screen.
    static float _heard = -1f, _draw, _most = 1f, _began; static bool _pulling, _full;
    static float _seen, _shownDraw, _fullAge, _goneAge = 99f, _last; static Color _tint; static bool _live;

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l;
        On = c.Bind("Bow Ring", "Enabled", true, "A ring around the crosshair that fills while you draw a bow and turns gold when it is fully drawn.");
        Size = c.Bind("Bow Ring", "Size", 1f, new ConfigDescription("Size of the ring.", new AcceptableValueRange<float>(.5f, 2.5f)));
        Strength = c.Bind("Bow Ring", "Strength", .85f, new ConfigDescription("How strongly the ring shows.", new AcceptableValueRange<float>(.2f, 1f)));
        new Harmony("blunderqol.bow").Patch(AccessTools.DeclaredMethod(typeof(BowFSM), nameof(BowFSM.OnUpdate)), postfix: new HarmonyMethod(typeof(BowRing), nameof(Heard)));
    }

    // The bow's own state: pulling with a growing strength, then held at full.
    static void Heard(BowFSM __instance)
    {
        if (_errors >= 3 || !On.Value) return;
        try
        {
            var state = __instance.CurrentStateType; bool pull = state == HeroStateType.BowPull, hold = state == HeroStateType.BowHold; float now = Time.unscaledTime;
            if (!pull && !hold) { if (_pulling) { _pulling = false; if (_logged < 3) { _logged++; _log.LogInfo($"Bow let go at {_draw:0.00}, full {_full}"); } } return; }
            float force = __instance.FireStrength, part = force / _most; if (hold && force > .05f) _most = force;
            if (pull && force <= .001f) { var s = __instance.CurrentAnimatorState; part = s == null ? 0f : s.TimeElapsedNormalized; }
            if (!_pulling) { _pulling = true; _began = now; _full = false; _draw = 0f; }
            _heard = now; if (hold && !_full) { _full = true; if (_logged < 3) _log.LogInfo($"Bow full after {now - _began:0.00}s, last seen {_draw:0.00}, strength {force:0.00}"); }
            _draw = hold ? 1f : Mathf.Clamp(part, _draw, .999f);
        }
        catch (Exception e) { Fail(e); }
    }

    static void Fail(Exception e) { _log.LogError(e); if (++_errors >= 3) { _log.LogError("The bow ring is off for this session."); if (_root != null) _root.SetActive(false); } }

    internal static void Tick() { if (_errors >= 3) return; try { Run(); } catch (Exception e) { Fail(e); } }

    static void Run()
    {
        float now = Time.unscaledTime, dt = Time.timeScale == 0f ? 0f : Mathf.Min(Time.unscaledDeltaTime, .05f); if (_pulling && dt > 0f && now - _heard > .25f) _pulling = false;
        bool draw = On.Value && _pulling && Hero.Current != null && XPBar.HudShown();
        if (draw && !_live) { _live = true; _shownDraw = 0f; _fullAge = -1f; _goneAge = 99f; }
        if (!draw && _live) { _live = false; _goneAge = 0f; }
        if (!_live && _goneAge > Go) { _seen = 0f; if (_root != null && _root.activeSelf) _root.SetActive(false); return; }
        if (_root == null) Build(); if (!_root.activeSelf) _root.SetActive(true);
        if (now >= _nextLook) { _nextLook = now + 1f; if (_hud == null) _hud = UnityEngine.Object.FindAnyObjectByType<VHeroHUD>(); }
        float unit = 1080f / Screen.height; var mid = new Vector2(Screen.width, Screen.height) / 2f; var cross = _hud == null ? null : _hud.crosshairParent;
        if (cross != null) { var p = cross.position; if (Mathf.Abs(p.x - mid.x) < Screen.width * .2f && Mathf.Abs(p.y - mid.y) < Screen.height * .2f) mid = p; }
        _at.anchoredPosition = mid * unit; _at.sizeDelta = Vector2.one * Across * Size.Value; Color pale = new(.92f, .90f, .84f), gold = new(1f, .80f, .34f);

        if (!_live) { _goneAge += dt; Lay(_shownDraw, _tint, _last * Mathf.Clamp01(1f - _goneAge / Go)); return; }
        _seen = Mathf.MoveTowards(_seen, 1f, dt * 6f); _shownDraw = _full ? 1f : Mathf.Lerp(_shownDraw, _draw, 1f - Mathf.Exp(-22f * dt));
        if (!_full) { _tint = pale; _last = .38f * _seen * Strength.Value; }
        else { if (_fullAge < 0f) _fullAge = 0f; _fullAge += dt; _tint = Color.Lerp(pale, gold, _fullAge * 14f); _last = Mathf.Lerp(1f, .6f, Mathf.Clamp01((_fullAge - .15f) / .5f)) * Strength.Value; }      // gold at once, then it settles
        Lay(_shownDraw, _tint, _last);
    }

    static void Lay(float part, Color c, float a) { _shade.fillAmount = _arc.fillAmount = part; _shade.color = new Color(0f, 0f, 0f, a * .35f); c.a = a; _arc.color = c; }

    static Sprite Ring(string id, float half, float soft) => Art.Make(id, 256, (x, y) => { float d = Mathf.Abs(Mathf.Sqrt(x * x + y * y) - .86f); return new Color(1f, 1f, 1f, Mathf.Clamp01((half + soft - d) / soft)); });

    static Image Pic(Sprite s)
    {
        var g = new GameObject("i") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(_at, false); var i = g.AddComponent<Image>(); i.sprite = s; i.raycastTarget = false; i.color = Color.clear; var r = i.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        i.type = Image.Type.Filled; i.fillMethod = Image.FillMethod.Radial360; i.fillOrigin = 2; i.fillClockwise = true; return i;
    }

    static void Build()
    {
        _root = new GameObject("BlunderBow") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
        var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 1;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        var g = new GameObject("ring") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(_root.transform, false); _at = g.AddComponent<RectTransform>(); _at.anchorMin = _at.anchorMax = Vector2.zero;
        _shade = Pic(Ring("bowshade", .045f, .03f)); _arc = Pic(Ring("bowarc", .022f, .02f));
    }
}

public class BowBehaviour : MonoBehaviour
{
    public BowBehaviour(IntPtr p) : base(p) { }
    void LateUpdate() => BowRing.Tick();
}
