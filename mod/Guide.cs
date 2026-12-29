using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Grounds;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Scenes.SceneConstructors;
using Awaken.TG.Main.Stories.Quests.Objectives;
using Awaken.TG.MVC;
using Awaken.TG.MVC.Domains;
using BepInEx.Configuration;
using BepInEx.Logging;
using Pathfinding;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// A will-o'-wisp that leads to the tracked quest. It keeps a little ahead of the hero on the paths the game's own people walk,
// waits when the hero falls behind, and leaves a trail of golden smoke along the ground.
internal static class Guide
{
    internal static ConfigEntry<bool> On; internal static ConfigEntry<float> Strength, Lead;
    const int N = 26; const float Trail = 22f;
    static ManualLogSource _log; static int _errors, _look; static GameObject _root; static CanvasGroup _group; static readonly Image[] _puffs = new Image[N]; static readonly float[] _clear = new float[N + 1], _seen = new float[N + 1]; static Wisp _head;
    static ABPath _asked; static FunnelModifier _funnel; static float _nextTarget, _nextPath, _askedAt, _along, _at, _shown; static Vector3 _target, _pathTo, _headAt; static bool _has, _straight, _headKnown; static List<Vector3> _way = new(); static readonly List<float> _miles = new(); static string _told;

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l;
        On = c.Bind("Wisp", "Enabled", false, "A will-o'-wisp leads you to the quest you're tracking.");
        Strength = c.Bind("Wisp", "Opacity", .8f, new ConfigDescription("How strongly the wisp and its trail show.", new AcceptableValueRange<float>(.2f, 1f)));
        Lead = c.Bind("Wisp", "MetersAhead", 9f, new ConfigDescription("How far ahead of you the wisp keeps.", new AcceptableValueRange<float>(4f, 20f)));
    }

    internal static void Again() { _nextTarget = _nextPath = 0f; }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try { Run(); }
        catch (Exception e) { _log.LogError(e); if (++_errors >= 3) { _log.LogError("The wisp is off for this session."); if (_root != null) _root.SetActive(false); } }
    }

    static void Run()
    {
        var hero = Hero.Current; var cam = Sight.View; bool live = On.Value && hero != null && !hero.HasBeenDiscarded && cam != null;
        if (!live) { _has = false; Forget(); if (_root != null && _shown > 0f) { _shown = 0f; _group.alpha = 0f; } return; }
        var me = hero.Coords; float now = Time.time;
        if (now >= _nextTarget || now < _nextTarget - 5f) { _nextTarget = now + 1f; Aim(hero, me); }
        if (_has) Walk(me, now); else Forget();
        bool show = _has && _way.Count > 1 && XPBar.HudShown(); if (_root == null) { if (!show) return; Build(); }
        _shown = Mathf.MoveTowards(_shown, show ? Track.Fighting ? .3f : 1f : 0f, Time.unscaledDeltaTime * 1.5f); _group.alpha = _shown * Strength.Value; if (_way.Count > 1 && _shown > 0f) Draw(cam, me, Time.deltaTime);
    }

    static void Forget() { _way.Clear(); _miles.Clear(); _asked = null; _headKnown = false; _nextPath = 0f; }

    // The nearest place the tracked quest wants the hero. The game answers with a door when the place is somewhere else.
    static void Aim(Hero hero, Vector3 me)
    {
        bool had = _has; var old = _target; _has = false; var quest = Quests.Tracked; if (quest == null) { Tell("no quest is tracked"); return; }
        var scene = World.Services.Get<SceneService>()?.ActiveSceneRef; if (scene == null) return; var from = hero.Cast<IGrounded>(); float best = float.MaxValue;
        var goals = new Il2CppSystem.Collections.Generic.List<Objective>(quest.ActiveObjectives);
        for (int i = 0; i < goals.Count; i++)
        {
            var places = goals[i]?.GetAllActiveTargets(from, scene); if (places == null) continue;
            for (int j = 0; j < places.Count; j++) { var p = places[j]; if (p == null) continue; var at = p.Coords; float d = (at - me).sqrMagnitude; if (had && (at - old).sqrMagnitude < 4f) d *= .7f; if (d < best) { best = d; _target = at; _has = true; } }
        }
        Tell(_has ? $"leading to {Gear.Clean(quest.DisplayName)}, {Vector3.Distance(me, _target):0} m away" : $"{Gear.Clean(quest.DisplayName)} has no known place here", _has ? Gear.Clean(quest.DisplayName) + "!" : null);
        if (_has && had && (_target - old).sqrMagnitude > 25f) _nextPath = 0f;
    }

    static void Tell(string s, string once = null) { once ??= s; if (once == _told) return; _told = once; _log.LogInfo("Wisp: " + s); }

    // ---- the way there

    static void Walk(Vector3 me, float now)
    {
        if (_asked != null)
        {
            if (_asked.IsDone())
            {
                var path = _asked; _asked = null; var points = new List<Vector3>();
                if (!path.error) try { if (_funnel == null) { var g = new GameObject("BlunderFunnel") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(g); _funnel = g.AddComponent<FunnelModifier>(); } _funnel.Apply(path); } catch (Exception e) { Windows.Warn("the shortest line along a path", e); }      // cuts corners the way the game's people do
                if (!path.error && path.vectorPath != null) for (int i = 0; i < path.vectorPath.Count; i++) points.Add(path.vectorPath[i]);
                bool good = points.Count > 1 && (points[0] - me).magnitude < 25f; if (good) { Set(Smooth(points), false); _pathTo = _target; } else Beeline(me);
                Tell2(good ? $"path of {_miles[^1]:0} m, ends {Vector3.Distance(points[^1], _target):0} m from the goal" : "no path found, pointing straight at it" + (path.error ? $" ({path.errorLog})" : ""));
            }
            else if (now - _askedAt > 8f) { _asked = null; Beeline(me); Tell2("the path took too long, pointing straight at it"); }
        }
        float away = Place(me); bool lost = _way.Count < 2 || away > 7f || (_target - _pathTo).sqrMagnitude > 16f;
        if (_asked == null && (now >= _nextPath || lost && now >= _askedAt + 1.5f || now < _askedAt))
        {
            _nextPath = now + (_straight ? 2f : 12f); _askedAt = now; var star = AstarPath.active; if (star == null) { Beeline(me); return; }
            _asked = ABPath.Construct(me, _target, null); _asked.calculatePartial = true; AstarPath.StartPath(_asked);
        }
    }
    static string _toldPath; static void Tell2(string s) { var kind = s[..Mathf.Min(8, s.Length)] + _told; if (kind == _toldPath) return; _toldPath = kind; _log.LogInfo("Wisp: " + s); }

    static void Set(List<Vector3> way, bool straight)
    {
        _way = way; _straight = straight; _miles.Clear(); float m = 0f; for (int i = 0; i < way.Count; i++) { if (i > 0) m += Vector3.Distance(way[i - 1], way[i]); _miles.Add(m); } _along = 0f; var hero = Hero.Current; if (hero != null) Place(hero.Coords);
    }

    // Straight at the goal, following the ground for as far as the trail shows.
    static void Beeline(Vector3 me)
    {
        var to = _target - me; float far = Mathf.Min(to.magnitude, 40f); var dir = to.normalized; var way = new List<Vector3>(); float y = me.y;
        for (float s = 0f; s <= far; s += 2f) { var p = me + dir * s; p.y = Physics.Raycast(new Vector3(p.x, y + 2.5f, p.z), Vector3.down, out var hit, 8f, Ground, QueryTriggerInteraction.Ignore) ? hit.point.y : Mathf.Lerp(y, p.y, .3f); y = p.y; way.Add(p); }
        if (way.Count > 1) { Set(way, true); _pathTo = _target; }
    }
    const int Ground = 1 << 0 | 1 << 3 | 1 << 6 | 1 << 13;

    // Paths come as a few far corners or a zigzag. Even steps with the corners rounded off look like something drifting along.
    static List<Vector3> Smooth(List<Vector3> raw)
    {
        var even = new List<Vector3> { raw[0] }; float left = 1.5f;
        for (int i = 1; i < raw.Count; i++) { var a = raw[i - 1]; var b = raw[i]; float len = Vector3.Distance(a, b), s = left; while (s < len) { even.Add(Vector3.Lerp(a, b, s / len)); s += 1.5f; } left = s - len; }
        even.Add(raw[^1]);
        for (int pass = 0; pass < 4; pass++) { var next = new List<Vector3>(even); for (int i = 1; i < even.Count - 1; i++) next[i] = (even[i - 1] + even[i] * 2f + even[i + 1]) / 4f; even = next; }
        return even;
    }

    // How far along the way the hero is. Returns how far off it they are.
    static float Place(Vector3 me)
    {
        if (_way.Count < 2) return 0f; float best = float.MaxValue, at = _along;
        for (int i = 1; i < _way.Count; i++)
        {
            if (_miles[i] < _along - 12f || _miles[i - 1] > _along + 30f) continue; var a = _way[i - 1]; var ab = _way[i] - a; float t = Mathf.Clamp01(Vector3.Dot(me - a, ab) / Mathf.Max(.001f, ab.sqrMagnitude)), d = (a + ab * t - me).sqrMagnitude;
            if (d < best) { best = d; at = _miles[i - 1] + ab.magnitude * t; }
        }
        _along = at; return best == float.MaxValue ? 99f : Mathf.Sqrt(best);
    }

    static Vector3 Spot(float s)
    {
        s = Mathf.Clamp(s, 0f, _miles[^1]); int lo = 0, hi = _miles.Count - 1; while (hi - lo > 1) { int mid = (lo + hi) / 2; if (_miles[mid] <= s) lo = mid; else hi = mid; }
        return Vector3.Lerp(_way[lo], _way[hi], Mathf.InverseLerp(_miles[lo], _miles[hi], s));
    }

    // ---- drawing

    static void Draw(Camera cam, Vector3 me, float dt)
    {
        float now = Time.time, end = _miles[^1], left = end - _along, lens = 2f * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad); var eye = cam.transform.position; bool there = !_straight && left < Lead.Value * .8f;
        float wantAt = Mathf.Min(_along + Lead.Value + Mathf.Sin(now * .6f) * 1.2f, end); if (!_headKnown || Mathf.Abs(wantAt - _at) > 30f) _at = wantAt; _at = Mathf.Lerp(_at, wantAt, 1f - Mathf.Exp(-2.5f * dt));
        var spot = Spot(_at) + Vector3.up * (1.35f + .22f * Mathf.Sin(now * 1.3f)) + new Vector3(Mathf.Sin(now * .9f), 0f, Mathf.Cos(now * .7f)) * .35f; if (there) spot = Spot(end) + new Vector3(Mathf.Sin(now * 1.1f) * .8f, 2f + .2f * Mathf.Sin(now * 1.7f), Mathf.Cos(now * 1.1f) * .8f);      // circling the place
        _headAt = _headKnown && (_headAt - spot).sqrMagnitude < 900f ? Vector3.Lerp(_headAt, spot, 1f - Mathf.Exp(-4f * dt)) : spot; _headKnown = true;

        for (int n = 0; n < 4; n++) { _look = (_look + 1) % (N + 1); var p = _look == N ? _headAt : _spots[_look]; var d = p - eye; float len = d.magnitude; _clear[_look] = len < 1f || !Physics.Raycast(eye + d / len * .4f, d / len, len - .7f, 1 << 3 | 1 << 6 | 1 << 13, QueryTriggerInteraction.Ignore) ? 1f : .12f; }
        for (int i = 0; i < N; i++)
        {
            // Smoke drifts forward along the way, so its flow alone says which way to go.
            float t = Mathf.Repeat(i / (float)N + now * .055f, 1f), s = _along + 1.5f + t * Trail; var p = Spot(s) + Vector3.up * (.35f + .3f * Mathf.Sin(s * .8f + i) + .25f * Mathf.Sin(now * .8f + i * 1.7f)); var side = Spot(s + 1f) - Spot(s - 1f); if (side.sqrMagnitude > .001f) p += new Vector3(-side.z, 0f, side.x).normalized * Mathf.Sin(s * .55f + now * .5f) * .45f;
            _spots[i] = p; var r = _puffs[i].rectTransform; bool on = See(cam, p, out var at, out float far) && s < end + .5f; if (_puffs[i].enabled != on) _puffs[i].enabled = on; if (!on) continue;
            _seen[i] = Mathf.MoveTowards(_seen[i], _clear[i], dt * 2.5f); float size = Mathf.Min(1.5f / (far * lens) * 1080f, 260f), bright = Mathf.Sin(t * Mathf.PI) * Mathf.Clamp01((far - 1.2f) / 2f) * _seen[i];
            r.anchoredPosition = at; r.sizeDelta = new Vector2(size * 1.25f, size); r.localEulerAngles = new Vector3(0f, 0f, i * 57f + now * (i % 2 == 0 ? 9f : -9f)); var c = Color.Lerp(Wisps.Gold, Wisps.Smoke, .5f + .5f * Mathf.Sin(i * 2.3f)); c.a = .6f * bright; _puffs[i].color = c;
        }
        _seen[N] = Mathf.MoveTowards(_seen[N], Mathf.Max(.3f, _clear[N]), dt * 2.5f);
        if (See(cam, _headAt, out var h, out float away)) { var c = Wisps.Pale; c.a = _seen[N]; _head.Draw(Glow, h, 0f, Mathf.Clamp(.75f / (away * lens) * 1080f, 20f, 170f), c); } else _head.Hide();
    }
    static readonly Vector3[] _spots = new Vector3[N];
    static Sprite Glow => Wisps.Shape("guidewisp", (x, y) => Mathf.Sqrt(x * x + y * y) - .16f);

    static bool See(Camera cam, Vector3 p, out Vector2 at, out float far) { var v = cam.WorldToScreenPoint(p); far = v.z; at = new Vector2(v.x, v.y) * (1080f / Screen.height); return v.z > .4f && v.x > -200f && v.x < Screen.width + 200f && v.y > -200f && v.y < Screen.height + 200f; }

    static void Build()
    {
        _root = new GameObject("BlunderWisp") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
        var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = -1;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false; _group.alpha = 0f;
        for (int i = 0; i < N; i++) { var g = new GameObject("puff") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(_root.transform, false); var p = g.AddComponent<Image>(); p.sprite = Wisps.Puff(i); p.raycastTarget = false; p.enabled = false; p.rectTransform.anchorMin = p.rectTransform.anchorMax = Vector2.zero; _puffs[i] = p; }
        _head = new Wisp(_root.transform);
    }
}
