using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Fights.Factions;
using Awaken.TG.Main.Heroes;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// A hunter's sense. Creatures you have laid eyes on keep a small mark over their head for a while, even behind cover, and the mark
// shows what they know about you. A faint arrow around the middle of the screen warns of the ones that are onto you from out of view.
internal static class Track
{
    internal enum Mood { Prey, Unaware, Wary, Hunting }
    class Quarry { internal Creature E; internal float Looked, SeenAt = -99f, SensedAt = -99f, Pulse, Alpha, EdgeAlpha, ClearAt = -99f, CalmAt, NewsAt = -99f; internal int Turn; internal bool Known, InSight, Near, Lost; internal Mood Mood; internal Wisp Mark, Edge; internal Vector3 At; }

    internal static ConfigEntry<bool> On, Edges, Dots, Always; internal static ConfigEntry<float> Range, Memory, Strength, Size;
    static ManualLogSource _log; static int _errors, _turn; static float _nextCheck, _said; static int _round; static GameObject _root; static CanvasGroup _group;
    static readonly Dictionary<IntPtr, Quarry> _all = new();
    const float Hearing = 16f;

    internal static bool Fighting => On.Value && _all.Values.Any(q => q.Mood == Mood.Hunting && !q.Lost && q.E.Alive);

    // For the minimap.
    internal static IEnumerable<(Vector3 at, Color colour)> Known => On.Value && Dots.Value && _errors < 3 ? _all.Values.Where(q => q.Known && q.E.Alive).Select(q => (q.At, Tint(q.Mood))) : Enumerable.Empty<(Vector3, Color)>();

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l;
        On = c.Bind("Tracking", "Enabled", true, "Creatures you spot keep a small mark over their head.");
        Edges = c.Bind("Tracking", "OffScreenWarnings", true, "A faint arrow toward creatures out of view that are suspicious of you, fighting you or very close.");
        Dots = c.Bind("Tracking", "MinimapDots", true, "Show tracked creatures on the minimap.");
        Always = c.Bind("Tracking", "AlwaysShow", false, "Keep marks up the whole time. Off, a creature that hasn't noticed you shows its mark for a few seconds and stays on the minimap only.");
        Range = c.Bind("Tracking", "Range", 60f, new ConfigDescription("How far away you can spot something, in meters.", new AcceptableValueRange<float>(15f, 120f)));
        Memory = c.Bind("Tracking", "Seconds", 20f, new ConfigDescription("How long you keep track of something after losing sight of it.", new AcceptableValueRange<float>(3f, 120f)));
        Strength = c.Bind("Tracking", "Opacity", .6f, new ConfigDescription("How strongly the marks show.", new AcceptableValueRange<float>(.15f, 1f)));
        Size = c.Bind("Tracking", "Size", 1f, new ConfigDescription("Size of the marks.", new AcceptableValueRange<float>(.5f, 2.5f)));
    }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try { Run(); }
        catch (Exception e) { _log.LogError(e); if (++_errors >= 3) { _log.LogError("Tracking is off for this session."); if (_root != null) _root.SetActive(false); } }
    }

    static Color Tint(Mood m) => m switch { Mood.Prey => new Color(.93f, .92f, .62f), Mood.Wary => new Color(1f, .70f, .24f), Mood.Hunting => new Color(1f, .50f, .20f), _ => new Color(1f, .86f, .52f) };

    static void Run()
    {
        var hero = Hero.Current; var cam = Sight.View;
        bool show = On.Value && hero != null && !hero.HasBeenDiscarded && cam != null && XPBar.HudShown();
        if (_root != null) _group.alpha = Mathf.MoveTowards(_group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 5f);
        if (!show) { if (hero == null || !On.Value) Clear(); return; }
        if (_root == null) Build();
        if (Time.time >= _nextCheck) { _nextCheck = Time.time + .1f; Check(hero, cam); }
        // The camera moves after this. Placing the marks right before the picture is made keeps them from trailing behind it.
        if (_late == null) { _late = (Canvas.WillRenderCanvases)(Action)Late; Canvas.add_preWillRenderCanvases(_late); }
        _live = Time.frameCount; if (Time.frameCount - _lateFrame > 3) Draw(cam, Time.deltaTime);
    }
    static Canvas.WillRenderCanvases _late; static int _lateFrame = -99, _live = -1;

    static void Late()
    {
        if (_errors >= 3) return; int now = Time.frameCount; bool first = now != _lateFrame; _lateFrame = now; if (_live != now) return;
        try { var cam = Sight.View; if (cam != null) Draw(cam, first ? Time.deltaTime : 0f); } catch (Exception e) { _log.LogError(e); _errors++; }
    }

    static void Check(Hero hero, Camera cam)
    {
        Sight.Scan(); _round++; var eye = cam.transform.position; var me = hero.Coords; var looks = new List<Quarry>();
        foreach (var e in Sight.Creatures)
        {
            if (!e.Alive) continue; var n = e.Npc; var at = n.Coords; float far = Vector3.Distance(at, me);
            _all.TryGetValue(n.Pointer, out var q);
            if (far > Range.Value * 1.25f || n.IsHeroSummon || n.IsUnconscious || !n.IsPreyAnimal && n.AntagonismToHero != Antagonism.Hostile) continue;
            if (q == null) _all[n.Pointer] = q = new Quarry { E = e };
            q.Turn = _round; q.Lost = false; q.E = e; var ai = n.NpcAI; var mood = n.IsPreyAnimal ? Mood.Prey : Mood.Unaware;
            if (ai != null) { if (ai.InCombat && !n.IsPreyAnimal) mood = Mood.Hunting; else if (ai.InAlert) mood = Mood.Wary; }
            // They waver between moods. Growing calmer has to last before the mark changes, growing wilder shows at once.
            if (mood >= q.Mood) q.CalmAt = Time.time; else if (Time.time - q.CalmAt < 1.5f) mood = q.Mood;
            if (mood != q.Mood) { if (mood > q.Mood) q.Pulse = 1f; if (mood >= Mood.Wary) { q.SensedAt = Time.time; if (mood > q.Mood) q.NewsAt = Time.time; } q.Mood = mood; }
            bool near = far < Hearing; if (near && !q.Near) q.SensedAt = Time.time; q.Near = near;
            var v = cam.WorldToViewportPoint(e.Middle);
            if (far <= Range.Value && v.z > 0f && v.x > .02f && v.x < .98f && v.y > .02f && v.y < .98f) looks.Add(q); else { q.InSight = false; q.Looked = 0f; }
        }
        // Line of sight is checked for a few creatures at a time.
        for (int i = 0; i < Mathf.Min(6, looks.Count); i++)
        {
            var q = looks[_turn++ % looks.Count]; q.InSight = Sight.InView(eye, q.E.Middle, q.E.Root) || Sight.InView(eye, q.E.Npc.Coords + Vector3.up * (q.E.Npc.Height * .9f), q.E.Root);
            if (q.InSight) q.ClearAt = Time.time; else { if (Time.time - q.ClearAt > .6f) q.Looked = 0f; else q.InSight = true; continue; }      // a branch in the way for a moment is not cover
            q.Looked += .1f * Mathf.Max(1f, looks.Count / 6f); if (q.Looked < .25f) continue;      // a glimpse is not enough
            q.SeenAt = Time.time; if (q.Known) continue;
            q.Known = true; q.Pulse = 1f; q.NewsAt = Time.time; if (Time.time > _said) { _said = Time.time + 5f; _log.LogInfo($"Spotted {q.E.Npc.Name}, {q.Mood}, {Vector3.Distance(me, q.E.Npc.Coords):0} m"); }
        }
        foreach (var (key, q) in _all.ToArray())
        {
            // Too far, gone, or no longer an enemy: let go of it, whatever it was up to.
            if (q.Turn != _round) { q.Lost = true; q.Known = q.InSight = q.Near = false; q.SeenAt = q.SensedAt = -99f; q.Mood = q.Mood == Mood.Prey ? Mood.Prey : Mood.Unaware; }
            if (q.Known && (Time.time - q.SeenAt > Memory.Value && q.Mood != Mood.Hunting)) q.Known = false;
            if (!q.E.Alive || !q.Known && q.Alpha <= 0f && q.EdgeAlpha <= 0f && Time.time - q.SensedAt > 6f && !q.Near && q.Mood < Mood.Wary) Drop(key, q);
        }
    }

    static void Drop(IntPtr key, Quarry q) { q.Mark?.Destroy(); q.Edge?.Destroy(); _all.Remove(key); }
    static void Clear() { foreach (var (k, q) in _all.ToArray()) Drop(k, q); }

    static void Draw(Camera cam, float dt)
    {
        float unit = 1080f / Screen.height; var middle = new Vector2(Screen.width, Screen.height) * unit / 2f; int edges = 0;
        foreach (var q in _all.Values.OrderByDescending(q => q.Mood))
        {
            if (!q.E.Alive) continue; var n = q.E.Npc; q.At = n.Coords; var head = n.Head; float top = q.At.y + n.Height; if (head != null) top = Mathf.Max(top, head.position.y + .25f);
            var over = new Vector3(q.At.x, top + .25f, q.At.z); if (head != null) { over.x = head.position.x; over.z = head.position.z; }
            var p = cam.WorldToScreenPoint(over); bool inside = p.z > 0f && p.x > 0f && p.x < Screen.width && p.y > 0f && p.y < Screen.height;
            q.Pulse = Mathf.MoveTowards(q.Pulse, 0f, dt * 1.6f); var c = Tint(q.Mood);

            float left = q.Mood == Mood.Hunting ? 1f : Mathf.Clamp01((Memory.Value - (Time.time - q.SeenAt)) / 3f), news = Always.Value || q.Mood == Mood.Hunting ? 1f : Mathf.Clamp01((5f - (Time.time - q.NewsAt)) / 1.5f), want = q.Known && inside ? news * Strength.Value * (q.InSight ? 1f : .5f) * left : 0f;
            q.Alpha = Mathf.MoveTowards(q.Alpha, want, dt * 2.5f);
            if (q.Alpha > 0f && inside)
            {
                q.Mark ??= new Wisp(_root.transform); float s = Mathf.Lerp(46f, 30f, Mathf.Clamp01(p.z / 50f)) * (q.Mood == Mood.Wary ? 1.2f : 1f) * Size.Value * (1f + .5f * q.Pulse * q.Pulse); c.a = Mathf.Min(1f, q.Alpha + .3f * q.Pulse);
                q.Mark.Draw(q.Mood switch { Mood.Hunting => Flame, Mood.Wary => Eye, Mood.Prey => Mote, _ => Chevron }, new Vector2(p.x, p.y) * unit + new Vector2(0f, 14f + 8f * q.Pulse), 0f, s, c);
            }
            else q.Mark?.Hide();

            // Out of view: only what matters. Something very close shows briefly, something that is onto you stays.
            float edge = 0f; if (Edges.Value && !inside && !q.Lost && q.Mood != Mood.Prey && edges < 5) edge = q.Mood == Mood.Hunting ? .85f : (q.Mood == Mood.Wary ? .6f : .45f) * Mathf.Clamp01((5f - (Time.time - q.SensedAt)) / 2f);
            if (edge > 0f) edges++;
            q.EdgeAlpha = Mathf.MoveTowards(q.EdgeAlpha, edge * Strength.Value, dt * 2f);
            if (q.EdgeAlpha > 0f)
            {
                q.Edge ??= new Wisp(_root.transform); var to = cam.transform.InverseTransformPoint(q.At); float a = Mathf.Atan2(to.x, to.z); c.a = Mathf.Min(1f, q.EdgeAlpha + .25f * q.Pulse);
                q.Edge.Draw(Chevron, middle + new Vector2(Mathf.Sin(a) * 320f, Mathf.Cos(a) * 250f), 180f - a * Mathf.Rad2Deg, 52f * Size.Value * (1f + .4f * q.Pulse), c);
            }
            else q.Edge?.Hide();
        }
    }

    // Each mood has its own shape as well as its own warmth, so colour is not the only clue.
    static Sprite Mote => Wisps.Shape("trackmote", (x, y) => Mathf.Sqrt(x * x + y * y) - .2f);
    static Sprite Chevron => Wisps.Shape("trackchevron", (x, y) => Art.Line(Mathf.Abs(x), y, 0f, -.36f, .62f, .24f) - .05f);
    static Sprite Eye => Wisps.Shape("trackeye", (x, y) => { float lid = Mathf.Sqrt(x * x + (Mathf.Abs(y) + .55f) * (Mathf.Abs(y) + .55f)) - .97f; return Mathf.Min(Mathf.Abs(lid) - .03f, Mathf.Sqrt(x * x + y * y) - .13f); });
    static Sprite Flame => Wisps.Shape("trackflame", (x, y) => { float ax = Mathf.Abs(x); return Mathf.Max(ax * .86f - (y + .8f) * .36f, y - .3f - ax * .6f); });

    static void Build()
    {
        _root = new GameObject("BlunderTrack") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
        var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 0;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false; _group.alpha = 0f;
    }
}

public class TrackBehaviour : MonoBehaviour
{
    public TrackBehaviour(IntPtr p) : base(p) { }
    void LateUpdate() => Track.Tick();
}
