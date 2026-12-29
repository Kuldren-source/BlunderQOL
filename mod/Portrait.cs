using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Cameras;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.HUD;
using Awaken.TG.Main.Heroes.HUD.HeroBars;
using Awaken.TG.MVC;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace BlunderQOL;

// A live square portrait between the special ability's diamond and the health, mana and stamina bars. In third person a small camera
// films the hero's own body, so it shows what they are doing. In first person there is no whole body, so the dressed figure stands in.
internal static class Portrait
{
    // Moves something of the game's and remembers where the game wanted it, even if the game moves it again.
    class Nudge
    {
        readonly Transform _t; Vector3 _home, _set; bool _has;
        internal Nudge(Transform t) => _t = t;
        internal void To(float right)
        {
            if (_t == null) return; if (!_has || (_t.localPosition - _set).sqrMagnitude > .01f) { _home = _t.localPosition; _has = true; }
            var p = _t.parent; var by = new Vector3(right, 0f, 0f); _set = _home + (p == null ? by : p.InverseTransformVector(by)); _t.localPosition = _set;
        }
        internal void Back() { if (_has && _t != null && (_t.localPosition - _set).sqrMagnitude <= .01f) _t.localPosition = _home; _has = false; }
    }

    internal static ConfigEntry<bool> On; internal static ConfigEntry<float> Size, Rate;
    static ManualLogSource _log; static int _errors; static GameObject _root, _camGo; static CanvasGroup _group; static RectTransform _box; static RawImage _pic; static Image _hurt, _rim;
    static Camera _cam; static RenderTexture _tex; static bool _mine, _ready, _world; static Transform _body, _head; static IntPtr _bodyId;
    static VHeroHUD _hud; static Nudge _bars, _diamond; static CanvasGroup _skill; static RectTransform _gem; static float _nextLook, _nextShot, _nextLayers, _wide, _pain, _life = 1f, _madeAt; static Vector3 _aim; static bool _aimed, _told;

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l;
        On = c.Bind("Portrait", "Enabled", true, "A live portrait of your character beside the health, mana and stamina bars.");
        Size = c.Bind("Portrait", "Size", 1f, new ConfigDescription("Size of the portrait.", new AcceptableValueRange<float>(.6f, 1.8f)));
        Rate = c.Bind("Portrait", "FramesPerSecond", 30f, new ConfigDescription("How often the picture is updated. Lower is easier on your PC.", new AcceptableValueRange<float>(5f, 60f)));
    }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try { Run(); }
        catch (Exception e) { _log.LogError(e); Off(); if (++_errors >= 3) _log.LogError("The portrait is off for this session."); }
    }

    static void Run()
    {
        float now = Time.unscaledTime, dt = Time.unscaledDeltaTime; var hero = Hero.Current;
        if (now >= _nextLook) { _nextLook = now + 1f; if (_hud == null) Find(); }
        bool want = On.Value && hero != null && !hero.HasBeenDiscarded && _hud != null && XPBar.HudShown();
        if (!want) { if (_camGo != null || _bars != null) Off(); return; }
        if (_bars == null) { Find(); if (_bars == null) return; }
        if (_root == null) Build();
        Film(hero, now, dt); if (_ready) _lastReady = now;
        if (now - _lastReady < 1.5f) Lay(hero, dt); else { _bars.Back(); _diamond?.Back(); _group.alpha = 0f; }      // nothing to show, so the bars stay where the game puts them
    }

    static void Find()
    {
        _hud = UnityEngine.Object.FindAnyObjectByType<VHeroHUD>(); _bars = _diamond = null; _skill = null; _gem = null; if (_hud == null || _hud.heroBarsTransform == null) return;
        var bars = _hud.heroBarsTransform; _bars = new Nudge(bars);
        var see = UnityEngine.Object.FindAnyObjectByType<VCWyrdSkillVisibility>(); if (see != null) _skill = see.wyrdSkillBarCanvasGroup;
        var skill = _hud.GetComponentInChildren<VCHeroWyrdSkillBar>(true); if (skill != null && skill.Bar != null) _gem = skill.Bar.transform.TryCast<RectTransform>();
        // The bars move right and the diamond is moved back, so it has to be a part of its own.
        var part = _skill != null ? _skill.transform : skill == null ? null : skill.transform; var red = _hud.GetComponentInChildren<VCHeroBars>(true);
        if (part != null && part != bars && part.IsChildOf(bars) && (red == null || !red.transform.IsChildOf(part))) _diamond = new Nudge(part);
        if (!_told) { _told = true; _log.LogInfo($"Bars {Path(bars)}, health image {(red == null ? "none" : Path(red.transform))}, ability {(part == null ? "none" : Path(part))}, moves on its own {_diamond != null}"); }
    }

    static string Path(Transform t) { var s = t.name; for (int i = 0; i < 5 && t.parent != null; i++) { t = t.parent; s = t.name + "/" + s; } return s; }

    // ---- the picture

    static void Film(Hero hero, float now, float dt)
    {
        var vc = hero.VHeroController; var own = Hero.TppActive && vc != null && !vc.InBodyLoading && !vc.PerspectiveChangeInProgress ? vc._heroBodyInstance : null; bool mine = own != null;
        Mirror.Hold(!Hero.TppActive); if (!mine) Mirror.Tick();
        var body = mine ? own.transform : Hero.TppActive ? null : Mirror.Body;
        if (body == null) { Drop(); return; }
        if (_camGo == null || body.Pointer != _bodyId || mine != _mine) { Drop(); Rig(body, mine); if (_camGo == null) return; }
        if (mine && now >= _nextLayers) { _nextLayers = now + 2f; _cam.cullingMask = Layers(body); }

        bool action = Sight.Drawing || Track.Fighting || _pain > 0f; _wide = Mathf.MoveTowards(_wide, action ? 1f : 0f, dt * 1.4f); float w = Mathf.SmoothStep(0f, 1f, _wide);
        var feet = body.position; var head = _head != null ? _head.position : mine && hero.Head != null ? hero.Head.position : feet + Vector3.up * 1.65f;
        // The view follows the body at once but the head with a little delay, so ducking, swinging and flinching can be seen.
        var off = head - feet; if (!_aimed || (off - _aim).sqrMagnitude > 1f) { _aim = off; _aimed = true; } _aim = Vector3.Lerp(_aim, off, 1f - Mathf.Exp(-5f * dt));
        var front = mine ? vc.Transform.forward : Mirror.Front; front.y = 0f; front = front.sqrMagnitude > .01f ? front.normalized : Vector3.forward;
        float side = Mathf.Lerp(20f, 36f, w) + Mathf.Sin(now * .45f) * 4f, far = Mathf.Lerp(.64f, 1.05f, w) * .5f / Mathf.Tan(12f * Mathf.Deg2Rad) * (1f - .06f * _pain); var dir = Quaternion.AngleAxis(side, Vector3.up) * front;
        var look = feet + _aim + Vector3.down * Mathf.Lerp(.05f, .22f, w) + UnityEngine.Random.insideUnitSphere * (.05f * _pain);
        if (_world && Physics.Raycast(look, dir, out var wall, far, 1 << 0 | 1 << 3 | 1 << 6 | 1 << 13, QueryTriggerInteraction.Ignore) && !wall.collider.transform.IsChildOf(vc.Transform)) far = Mathf.Max(.5f, wall.distance - .1f);
        _camGo.transform.position = look + dir * far + Vector3.up * .05f; _camGo.transform.LookAt(look);
        bool due = now >= _nextShot; if (due) _nextShot = now + 1f / Rate.Value; _cam.enabled = due; if (due && now - _madeAt > .3f) _ready = true;
    }

    // Only what the hero is made of is filmed, which keeps this cheap. If the body shares a layer with the scenery, the scenery comes along.
    static int Layers(Transform body)
    {
        const int Scenery = 1 << 0 | 1 << 3 | 1 << 6 | 1 << 13 | 1 << 14, Never = 1 << 2 | 1 << 9 | 1 << 10 | 1 << 24 | 1 << 26 | 1 << 27 | 1 << 29; int all = 0;
        foreach (var t in body.GetComponentsInChildren<Transform>(false)) all |= 1 << t.gameObject.layer;
        int alone = all & ~Scenery & ~Never; var part = body.GetComponentsInChildren<Renderer>(false); int drawn = 0; foreach (var r in part) drawn |= 1 << r.gameObject.layer;
        int mask = drawn != 0 && (drawn & Scenery) == 0 ? drawn | alone : alone != 0 && drawn == 0 ? alone : all & ~Never; bool world = (mask & Scenery) != 0;
        if (!_ready && _nextLayers - _madeAt < 3f) _log.LogInfo($"Portrait layers: all {all:X}, drawn {drawn:X}, used {mask:X}"); _world = world; return mask;
    }

    static void Rig(Transform body, bool mine)
    {
        var from = mine ? World.Only<GameCamera>().MainCamera : Mirror.Cam; if (from == null) return;
        _mine = mine; _body = body; _bodyId = body.Pointer; _madeAt = Time.unscaledTime; _ready = false; _aimed = false; _nextLayers = 0f; _world = false;
        _head = body.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => { var n = t.name.ToLowerInvariant(); return n == "head" || n.EndsWith(":head") || n.EndsWith("_head"); });
        if (_tex == null) { _tex = new RenderTexture(384, 384, 24, RenderTextureFormat.ARGB32) { name = "BlunderPortrait", hideFlags = HideFlags.HideAndDontSave }; _tex.Create(); }
        _camGo = new GameObject("BlunderQOLPortrait") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_camGo);
        _cam = _camGo.AddComponent<Camera>(); _cam.enabled = false; int mask = from.cullingMask; _cam.CopyFrom(from); _cam.enabled = false; var hd = from.GetComponent<HDAdditionalCameraData>(); var data = _camGo.AddComponent<HDAdditionalCameraData>(); hd.CopyTo(data);
        try { Mirror.Plain(data); } catch (Exception e) { Windows.Warn("the small camera's settings", e); } data.allowDynamicResolution = false; data.allowDeepLearningSuperSampling = false; data.allowFidelityFX2SuperResolution = false; data.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color; data.backgroundColorHDR = new Color(.02f, .017f, .014f, 1f);
        _cam.allowDynamicResolution = false; _cam.usePhysicalProperties = false; _cam.fieldOfView = 24f; _cam.nearClipPlane = .1f; _cam.farClipPlane = 25f; _cam.rect = new Rect(0, 0, 1, 1); _cam.targetTexture = _tex; _cam.aspect = 1f; _cam.cullingMask = mask;
        _log.LogInfo($"Portrait films {(mine ? "the hero" : "the figure")}, head {(_head == null ? "not found" : _head.name)}");
    }

    static void Drop()
    {
        if (_camGo != null) { if (_cam != null) { _cam.enabled = false; _cam.targetTexture = null; } UnityEngine.Object.Destroy(_camGo); }
        _camGo = null; _cam = null; _body = _head = null; _bodyId = IntPtr.Zero; _ready = false;
    }

    static void Off() { try { Drop(); Mirror.Hold(false); } catch { } _bars?.Back(); _diamond?.Back(); _bars = _diamond = null; _hud = null; if (_group != null) _group.alpha = 0f; }

    // ---- its place on screen

    static void Lay(Hero hero, float dt)
    {
        float k = Screen.height / 2160f, size = 208f * k * Size.Value, shift = size + 12f * k; bool gem = _skill == null || _skill.alpha > .05f; if (!gem) shift = size * .6f;
        _bars.To(shift); _diamond?.To(-shift);
        var corners = new Il2CppStructArray<Vector3>(4); float left, middle, half = 104f * k;
        if (_gem != null && _gem.gameObject.activeInHierarchy)
        {
            _gem.GetWorldCorners(corners); float x0 = corners.Min(c => c.x), x1 = corners.Max(c => c.x), y0 = corners.Min(c => c.y), y1 = corners.Max(c => c.y); half = Mathf.Clamp((x1 - x0) / 2f, 60f * k, 110f * k); left = (x0 + x1) / 2f; middle = (y0 + y1) / 2f;
            if (_diamond == null && _gem.IsChildOf(_hud.heroBarsTransform)) left -= shift;
        }
        else { _hud.heroBarsTransform.Cast<RectTransform>().GetWorldCorners(corners); left = corners[0].x - shift + 150f * k; middle = Mathf.Lerp(corners[0].y, corners[2].y, .62f); }
        left = gem ? left + half + 6f * k : left - half; var at = new Vector2(left + size / 2f, Mathf.Max(size / 2f + 8f * k, middle + 6f * k));
        if (_ready && !_placed) { _placed = true; _log.LogInfo($"Portrait at ({at.x:0},{at.y:0}), {size:0} px, diamond half width {half:0}, bars moved {shift:0}"); }
        float unit = 1080f / Screen.height; _box.anchoredPosition = at * unit; _box.sizeDelta = Vector2.one * size * unit;

        float max = hero.MaxHealth.ModifiedValue, life = max <= 0f ? 1f : Mathf.Clamp01(hero.Health.ModifiedValue / max); if (life < _life - .01f) _pain = 1f; _life = life; _pain = Mathf.MoveTowards(_pain, 0f, dt * 1.8f);
        float low = life < .3f ? (1f - life / .3f) * (.45f + .2f * Mathf.Sin(Time.unscaledTime * 4f)) : 0f; _hurt.color = new Color(.75f, .06f, .03f, Mathf.Max(low, .85f * _pain));
        _pic.enabled = _ready; float show = _hud.heroBarsCanvasGroup == null ? 1f : _hud.heroBarsCanvasGroup.alpha; _group.alpha = show;
        _rim.color = Color.Lerp(Color.white, new Color(1f, .45f, .35f), _pain);
    }
    static bool _placed; static float _lastReady = -99f;

    static Image Pic(Sprite s, Color c, float grow) { var g = new GameObject("i") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(_box, false); var i = g.AddComponent<Image>(); i.sprite = s; i.color = c; i.raycastTarget = false; Fill(i.rectTransform, grow); return i; }
    static void Fill(RectTransform r, float grow) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = Vector2.one * -grow; r.offsetMax = Vector2.one * grow; }

    static void Build()
    {
        _root = new GameObject("BlunderPortrait") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
        var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 1;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false; _group.alpha = 0f;
        var box = new GameObject("box") { hideFlags = HideFlags.HideAndDontSave }; box.transform.SetParent(_root.transform, false); _box = box.AddComponent<RectTransform>(); _box.anchorMin = _box.anchorMax = Vector2.zero;
        Pic(Wisps.Puff(1), new Color(0f, 0f, 0f, .75f), 22f); Pic(Art.Plain, new Color(.04f, .034f, .028f, 1f), 0f);
        var g = new GameObject("live") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(_box, false); _pic = g.AddComponent<RawImage>(); _pic.raycastTarget = false; if (_tex == null) { _tex = new RenderTexture(384, 384, 24, RenderTextureFormat.ARGB32) { name = "BlunderPortrait", hideFlags = HideFlags.HideAndDontSave }; _tex.Create(); } _pic.texture = _tex; _pic.enabled = false; Fill(_pic.rectTransform, -2f);
        var edge = Art.Make("portraitshade", 96, (x, y) => new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) * .6f + Mathf.Sqrt(x * x + y * y) * .4f), 3.5f)));
        Pic(edge, new Color(.02f, .015f, .01f, .8f), -2f); _hurt = Pic(edge, Color.clear, -2f); _rim = Pic(XPBar.Rim, Color.white, 1f); _rim.type = Image.Type.Sliced; _rim.pixelsPerUnitMultiplier = 1.3f;
    }
}

public class PortraitBehaviour : MonoBehaviour
{
    public PortraitBehaviour(IntPtr p) : base(p) { }
    void LateUpdate() => Portrait.Tick();
}
