using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Assets;
using Awaken.TG.Graphics.MapServices;
using Awaken.TG.Main.FastTravel;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.CharacterSheet.Map;
using Awaken.TG.Main.Heroes.CharacterSheet.Map.Markers;
using Awaken.TG.Main.Scenes.SceneConstructors;
using Awaken.TG.MVC;
using Awaken.TG.MVC.Domains;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace AvalonClock;

// The game's own map picture, inside the clock's ring and centred on the hero, north up. Places not explored yet stay dark,
// and the icons are the game's own map markers, so nothing shows here that the map screen would not show.
internal static class Minimap
{
    const float Radius = 224f; const int Cells = 48;

    class Mark { internal Image Pic; internal string Icon; internal Vector3 At; internal bool Pin; }

    internal static ConfigEntry<bool> On, Icons, Caves; internal static ConfigEntry<float> Size, Meters;
    static ManualLogSource _log; static int _errors; static string _scene; static SceneReference _ref; static MapSceneData _data; static Rect _area; static SpriteReference _sprite;
    static RectTransform _root, _content; static Image _map, _arrow; static RawImage _fogPic; static Transform _marks;
    static readonly List<Mark> _pool = new(); static int _used; static readonly List<Image> _dots = new(), _veins = new();
    static FogOfWar _fog; static Texture2D _fogTex; static Color32[] _fogNew; static int _fogRow = -1; static Vector2 _fogAt, _fogDone; static float _fogSpan, _fogNext, _spanDone;

    static bool _cave;      // no map from the game here, so one is drawn while exploring
    static float Reach => _cave ? Mathf.Min(Meters.Value, Cave.Most) : Meters.Value;
    internal static bool Ready => _errors < 3 && On.Value && _map != null && (_cave ? Caves.Value : _data != null && _map.sprite != null);
    internal static string State => $"scene {_scene} map {_data != null} picture {_map != null && _map.sprite != null} area {_area} fog {_fog != null} marks {_used} errors {_errors}";

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l;
        On = c.Bind("Minimap", "Enabled", true, "Show a minimap inside the clock's ring. Where the game has no map, one is drawn as you explore.");
        Icons = c.Bind("Minimap", "Icons", true, "Show the game's map icons on it.");
        Caves = c.Bind("Minimap", "DrawCaves", true, "Draw a map while you explore in caves and dungeons, where the game has none.");
        Size = c.Bind("Minimap", "Size", .5f, new ConfigDescription("Size of the minimap.", new AcceptableValueRange<float>(.15f, 1.5f)));
        Meters = c.Bind("Minimap", "Meters", 90f, new ConfigDescription("How far from the middle to the rim, in meters.", new AcceptableValueRange<float>(30f, 400f)));
    }

    static T Child<T>(string name, Transform parent, float size) where T : Graphic
    {
        var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave }; go.transform.SetParent(parent, false);
        var g = go.AddComponent<T>(); g.raycastTarget = false; g.rectTransform.sizeDelta = new Vector2(size, size); return g;
    }

    internal static void Build(RectTransform dial, Vector2 centre)
    {
        var disc = Child<Image>("minimap", dial, Radius * 2f); disc.color = Dark; _root = disc.rectTransform;
        disc.sprite = Art.Make("mapdisc", 256, (x, y) => new Color(1f, 1f, 1f, Mathf.Clamp01((1f - Mathf.Sqrt(x * x + y * y)) * 128f)));
        _root.anchorMin = _root.anchorMax = new Vector2(0f, 1f); _root.anchoredPosition = centre;
        disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        _map = Child<Image>("map", _root, 10f); _map.enabled = false; _content = _map.rectTransform;
        _fogTex = new Texture2D(Cells, Cells, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        _fogPic = Child<RawImage>("fog", _root, 10f); _fogPic.texture = _fogTex; _fogPic.enabled = false;
        Cave.Build(Child<RawImage>("cave", _root, 10f));
        var marks = new GameObject("marks") { hideFlags = HideFlags.HideAndDontSave }; _marks = marks.AddComponent<RectTransform>(); _marks.SetParent(dial, false);
        var rt = _marks.Cast<RectTransform>(); rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.anchoredPosition = centre; rt.sizeDelta = Vector2.zero;
        _arrow = Child<Image>("hero", _marks, 46f);
        _arrow.sprite = Art.Make("heroarrow", 64, (x, y) =>
        {
            float d = Mathf.Max(Mathf.Abs(x) * 1.9f + y - .82f, -(y + .62f) + Mathf.Max(0f, .34f - Mathf.Abs(x) * .9f)), inside = Mathf.Clamp01(.5f - (d + .16f) * 20f), edge = Mathf.Clamp01(.5f - d * 20f);
            var c = Color.Lerp(new Color(.06f, .05f, .04f), new Color(1f, .93f, .72f), inside); c.a = edge; return c;
        });
        Show(false);
    }

    static readonly Color Dark = new(.045f, .042f, .04f, .94f);

    internal static void Show(bool on) { _root.gameObject.SetActive(on); _marks.gameObject.SetActive(on); }

    // Once a second: which map belongs to where the hero is, and what is on it.
    internal static void Lookup()
    {
        if (_errors >= 3 || !On.Value) return;
        try
        {
            var hero = Hero.Current; if (hero == null || World.Services == null) { Forget(); return; }
            var scene = World.Services.Get<SceneService>()?.ActiveSceneRef; if (scene == null || !scene.IsSet) { Forget(); return; }
            if (scene.Name != _scene) Enter(scene);
            if (_data == null && !_cave) return;
            _fog = null;
            if (!_cave && _data.HasFogOfWar && MapUI.FogOfWarEnabled) { var maps = World.Services.Get<MapService>(); if (maps != null && maps.TryGetFogOfWar(_ref, out var f) && f != null && f.IsValidAndInitialized) _fog = f; }
            Collect(hero.Coords);
        }
        catch (Exception e) { Oops(e); }
    }

    static void Oops(Exception e) { if (++_errors >= 3) _log.LogError("The minimap is off for this session."); _log.LogError(e); }

    static void Forget()
    {
        if (_scene == null && _sprite == null) return;
        _cave = false; Cave.Leave();
        _scene = null; _ref = null; _data = null; _fog = null; _fogRow = -1; _fogDone = new Vector2(1e9f, 0f); _fogPic.enabled = false; _map.enabled = false; _map.sprite = null;
        if (_sprite != null) { _sprite.Release(); _sprite = null; }
    }

    static void Enter(SceneReference scene)
    {
        Forget(); _scene = scene.Name; _ref = scene;
        var all = CommonReferences.Get.mapData.byScene; if (!all.ContainsKey(ref scene)) { _log.LogInfo($"No map for {_scene}, drawing one while exploring"); Alone(); return; }
        all.TryGetValue(ref scene, out _data); if (_data == null || _data.Sprite == null || !_data.Sprite.IsSet) { _data = null; Alone(); return; }
        _area = FogOfWar.GetMapBounds(_data); _sprite = _data.Sprite.Get();
        _sprite.SetSprite(_map, (Il2CppSystem.Action<Image, Sprite>)(Action<Image, Sprite>)((_, _) => { }));
        _log.LogInfo($"Map for {_scene}: {_area.width:0} by {_area.height:0} m, explored areas {_data.HasFogOfWar}");
    }

    static void Alone() { _cave = true; Cave.Enter(_scene); }

    static void Collect(Vector3 hero)
    {
        int n = 0;
        if (Icons.Value)
        {
            var all = World.All<SpriteMapMarker>().ToArraySlow(); float reach = Reach * 1.3f; bool hide = !_cave && _data.HasFogOfWar && MapUI.FogOfWarEnabled;
            foreach (var m in all.Where(m => m != null && !m.HasBeenDiscarded && !m.Rotate && m.Icon != null && m.Icon.IsSet).OrderBy(m => m.Order))
            {
                var at = m.Position; bool pin = m.Order == (int)MapMarkerOrder.TrackedQuest || m.Order == (int)MapMarkerOrder.CustomMarker;
                if (!pin && (Mathf.Abs(at.x - hero.x) > reach || Mathf.Abs(at.z - hero.z) > reach)) continue;
                if (!m.IsFromScene(_ref) || hide && !m.IsAlwaysVisible && (_fog == null || !_fog.IsPositionRevealed(at))) continue;
                if (_cave && !pin && !Cave.Seen(at)) continue;
                if (n >= 60) break;
                if (n == _pool.Count) { var pic = Child<Image>("mark", _marks, 44f); pic.preserveAspect = true; pic.transform.SetSiblingIndex(n); _pool.Add(new Mark { Pic = pic }); }
                var k = _pool[n++]; k.At = at; k.Pin = pin; var id = IconStore.Request(m.Icon); if (id != k.Icon) { k.Icon = id; k.Pic.sprite = null; k.Pic.enabled = false; }
            }
        }
        for (int i = n; i < _used; i++) _pool[i].Pic.enabled = false;
        _used = n;
    }

    internal static void Draw()
    {
        if (_errors >= 3) return;
        try
        {
            var hero = Hero.Current; if (hero == null) return;
            var at = hero.Coords; var me = new Vector2(at.x, at.z); float k = Radius / Reach;
            if (_cave) Cave.Draw(at, k);
            else
            {
            _map.enabled = true; _map.color = Color.white; _content.sizeDelta = _area.size * k; _content.anchoredPosition = (_area.center - me) * k;
            Fog(me, k);
            }
            _arrow.rectTransform.localEulerAngles = new Vector3(0f, 0f, -hero.Rotation.eulerAngles.y);
            for (int i = 0; i < _used; i++)
            {
                var m = _pool[i]; if (m.Pic.sprite == null) m.Pic.sprite = IconStore.Get(m.Icon);
                var p = (new Vector2(m.At.x, m.At.z) - me) * k; float far = p.magnitude, edge = Radius - 16f; bool show = m.Pic.sprite != null && (far <= edge || m.Pin);
                if (m.Pic.enabled != show) m.Pic.enabled = show;
                if (show) m.Pic.rectTransform.anchoredPosition = far > edge ? p * (edge / far) : p;
            }
            int n = 0;
            foreach (var (where, colour) in BlunderQOL.Track.Known)
            {
                var p = (new Vector2(where.x, where.z) - me) * k; if (p.magnitude > Radius - 12f || n >= 30) continue;
                if (n == _dots.Count) { var pic = Child<Image>("dot", _marks, 20f); pic.sprite = Art.Make("mapdot", 32, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); var c = Color.Lerp(new Color(.05f, .04f, .03f), Color.white, Mathf.Clamp01((.68f - r) * 12f)); c.a = Mathf.Clamp01((.95f - r) * 12f); return c; }); _dots.Add(pic); }
                _dots[n].color = colour; _dots[n].rectTransform.anchoredPosition = p; _dots[n++].enabled = true;
            }
            for (; n < _dots.Count; n++) _dots[n].enabled = false;
            n = 0; var pick = BlunderQOL.Gathering.Veins.Count == 0 || !BlunderQOL.Gathering.Live ? null : IconStore.Get(BlunderQOL.Gathering.Mining.Icon()) ?? Art.Make("mapvein", 32, (x, y) => { float d = Mathf.Abs(x) + Mathf.Abs(y); var c = Color.Lerp(new Color(.05f, .04f, .03f), new Color(.93f, .68f, .32f), Mathf.Clamp01((.66f - d) * 10f)); c.a = Mathf.Clamp01((.95f - d) * 10f); return c; });
            if (pick != null) foreach (var where in BlunderQOL.Gathering.Veins)
            {
                var p = (new Vector2(where.x, where.z) - me) * k; if (p.magnitude > Radius - 16f || n >= 30) continue;
                if (n == _veins.Count) { var pic = Child<Image>("vein", _marks, 34f); pic.preserveAspect = true; pic.transform.SetAsFirstSibling(); _veins.Add(pic); }
                _veins[n].sprite = pick; _veins[n].rectTransform.anchoredPosition = p; _veins[n++].enabled = true;
            }
            for (; n < _veins.Count; n++) _veins[n].enabled = false;
        }
        catch (Exception e) { Oops(e); }
    }

    // Asks the game cell by cell what has been explored, a few rows each frame, and lays the answer over the map.
    static void Fog(Vector2 me, float k)
    {
        if (!_data.HasFogOfWar || !MapUI.FogOfWarEnabled) { _fogPic.enabled = false; return; }
        float span = Meters.Value * 3f;
        if (_fogRow < 0 && _fog != null && (Time.unscaledTime >= _fogNext || (me - _fogDone).magnitude > Meters.Value * .3f)) { _fogRow = 0; _fogAt = me; _fogSpan = span; _fogNew ??= new Color32[Cells * Cells]; }
        if (_fogRow >= 0 && _fog != null)
        {
            float cell = _fogSpan / Cells; var from = _fogAt - Vector2.one * (_fogSpan * .5f - cell * .5f);
            for (int n = 0; n < 4 && _fogRow < Cells; n++, _fogRow++) for (int x = 0; x < Cells; x++)
                _fogNew[_fogRow * Cells + x] = new Color32(11, 11, 10, _fog.IsPositionRevealed(new Vector3(from.x + x * cell, 0f, from.y + _fogRow * cell)) ? (byte)0 : (byte)255);
            if (_fogRow >= Cells) { _fogTex.SetPixels32(_fogNew); _fogTex.Apply(); _fogDone = _fogAt; _spanDone = _fogSpan; _fogRow = -1; _fogNext = Time.unscaledTime + 1.5f; _fogPic.enabled = true; }
        }
        if (!_fogPic.enabled) { _map.enabled = false; return; }      // nothing is shown until it is known what has been explored
        _fogPic.rectTransform.sizeDelta = Vector2.one * (_spanDone * k); _fogPic.rectTransform.anchoredPosition = (_fogDone - me) * k;
    }
}
