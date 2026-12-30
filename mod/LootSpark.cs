using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Awaken.TG.Main.Fights.NPCs;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.Items;
using Awaken.TG.Main.Heroes.Items.LootTables;
using Awaken.TG.Main.Locations;
using Awaken.TG.Main.Locations.Actions;
using Awaken.TG.Main.Locations.Attachments.Elements;
using Awaken.TG.Main.Locations.Containers;
using Awaken.TG.MVC;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// A little coloured mist with sparks in it over bodies you have not looked through yet, in the colour of the best thing on them. Look once and it is gone for good, even if you leave things behind.
// The loot is only read: the game's own "is it empty" shuffles items about, so it is not asked.
internal static class LootSpark
{
    internal static ConfigEntry<bool> On, Chests, Junk; internal static ConfigEntry<float> Range, Strength, Size;
    class Spot { internal Location At; internal SearchAction Loot; internal NpcDummy Body; internal string Key; internal int Count = -1, Rank, Turn; internal Color Tint; internal Vector3 Pos; internal bool Clear, Told; internal float Alpha, Phase = UnityEngine.Random.value * 50f; internal Glow Glow; }
    static ManualLogSource _log; static int _errors, _round, _turn, _told; static float _next, _look; static string _file; static GameObject _root; static CanvasGroup _group; static Canvas.WillRenderCanvases _late; static int _lateFrame = -99, _live = -1;
    static readonly Dictionary<IntPtr, Spot> _all = new(); static readonly HashSet<string> _done = new(); static readonly List<string> _order = new();

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l; On = c.Bind("Sparkle", "Enabled", true, "A misty sparkle over bodies you haven't looted, in the colour of the best thing on them.");
        Chests = c.Bind("Sparkle", "Containers", false, "Also over chests and other containers that are not someone else's.");
        Junk = c.Bind("Sparkle", "Junk", true, "Also when there is nothing but junk.");
        Range = c.Bind("Sparkle", "Range", 14f, new ConfigDescription("How close you have to be, in meters.", new AcceptableValueRange<float>(4f, 40f)));
        Strength = c.Bind("Sparkle", "Opacity", .7f, new ConfigDescription("How strongly it shows.", new AcceptableValueRange<float>(.1f, 1f)));
        Size = c.Bind("Sparkle", "Size", 1f, new ConfigDescription("Size of the sparkle.", new AcceptableValueRange<float>(.4f, 2.5f)));
        _file = Path.Combine(Path.GetDirectoryName(c.ConfigFilePath), "LootedBodies.txt"); try { if (File.Exists(_file)) foreach (var s in File.ReadAllLines(_file).TakeLast(2000)) if (_done.Add(s)) _order.Add(s); } catch (Exception e) { l.LogWarning("Looted bodies not read: " + e.Message); }
    }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try { Run(); }
        catch (Exception e) { Oops(e); }
    }
    static void Oops(Exception e) { _log.LogError(e); if (++_errors >= 3) { _log.LogError("The loot sparkle is off for this session."); if (_root != null) _root.SetActive(false); } }

    static void Run()
    {
        var hero = Hero.Current; var cam = Sight.View; bool here = On.Value && hero != null && !hero.HasBeenDiscarded && cam != null; if (!here) { if (_all.Count > 0) Clear(); return; }
        if (Time.unscaledTime >= _look) { _look = Time.unscaledTime + .1f; var open = World.Any<ContainerUI>()?.ParentModel?.TryCast<Location>(); if (open != null) Done(open); }
        bool show = XPBar.HudShown(); if (_root == null) Build(); _group.alpha = Mathf.MoveTowards(_group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 5f); if (!show) return;
        if (Time.time >= _next) { _next = Time.time + .5f; Find(hero, cam); }
        if (_all.Count == 0) return;
        if (_late == null) { _late = (Canvas.WillRenderCanvases)(Action)Late; Canvas.add_preWillRenderCanvases(_late); }
        _live = Time.frameCount; if (Time.frameCount - _lateFrame > 3) Draw(cam, hero.Coords, Time.deltaTime);
    }

    // Right before the picture is made, so it sticks to the body instead of trailing the camera.
    static void Late()
    {
        if (_errors >= 3) return; int now = Time.frameCount; bool first = now != _lateFrame; _lateFrame = now; if (_live != now) return;
        try { var cam = Sight.View; var h = Hero.Current; if (cam != null && h != null && !h.HasBeenDiscarded) Draw(cam, h.Coords, first ? Time.deltaTime : 0f); } catch (Exception e) { Oops(e); }
    }

    static string KeyOf(Location l) => l.ID + "|" + l.DisplayName;

    static void Done(Location l)
    {
        var key = KeyOf(l); if (!_done.Add(key)) return; _order.Add(key);
        try { if (_order.Count > 2500) { _order.RemoveRange(0, 1000); _done.Clear(); foreach (var s in _order) _done.Add(s); File.WriteAllLines(_file, _order); } else File.AppendAllText(_file, key + "\n"); } catch (Exception e) { _log.LogWarning("Looted bodies not written: " + e.Message); }
    }

    static void Find(Hero hero, Camera cam)
    {
        _round++; var me = hero.Coords; float far = Range.Value * 1.15f;
        foreach (var a in World.All<SearchAction>().ToArraySlow())
        {
            if (a == null || a.HasBeenDiscarded || !a.SearchAvailable) continue; var l = a.ParentModel; if (l == null || l.HasBeenDiscarded) continue;
            _all.TryGetValue(a.Pointer, out var s); var at = s != null ? s.Pos : l.Coords; if ((at - me).sqrMagnitude > (far + 4f) * (far + 4f)) continue;
            if (s == null)
            {
                var key = KeyOf(l); if (_done.Contains(key)) continue; var body = l.TryGetElement<NpcDummy>(); bool dead = body != null || l.TryGetElement<Corpse>() != null; if (!dead && (!Chests.Value || a.IsIllegal)) continue;
                _all[a.Pointer] = s = new Spot { At = l, Loot = a, Body = body, Key = key };
            }
            s.Pos = Where(s); if ((s.Pos - me).sqrMagnitude > far * far) continue; if (_done.Contains(s.Key)) continue;
            int had = s.Count; Read(s); if (had > 0 && s.Count < had && (s.Pos - me).sqrMagnitude < 16f) { Done(l); continue; }      // something was taken without opening it
            if (s.Count == 0 || s.Rank == 0 && !Junk.Value) continue; s.Turn = _round;
        }
        foreach (var (k, s) in _all.ToArray()) if (s.Turn != _round && s.Alpha <= 0f) { s.Glow?.Destroy(); _all.Remove(k); }
        var near = _all.Values.Where(s => s.Turn == _round).ToList(); for (int i = 0; i < Mathf.Min(4, near.Count); i++) { var s = near[_turn++ % near.Count]; s.Clear = Sight.InView(cam.transform.position, s.Pos + Vector3.up * .45f, s.Body?.ParentTransform ?? s.At.ViewParent); }
    }

    static Vector3 Where(Spot s)
    {
        var t = s.Body != null && !s.Body.HasBeenDiscarded ? s.Body.Torso : null; if (t != null) return t.position; return s.At.Coords + Vector3.up * .3f;
    }

    static void Read(Spot s)
    {
        int count = 0, rank = -1; ItemQuality best = null; string name = null;
        void Look(ItemQuality q, int n, string what) { count += Math.Max(1, n); int r = Rank(q); if (r > rank) { rank = r; best = q; name = what; } }
        var list = s.Loot._itemsInsideContainer; if (list != null) for (int i = 0; i < list.Count; i++) { var d = list[i]; var t = d?.ItemTemplate; if (t == null || t.HiddenOnUI) continue; Look(t.Quality, d.quantity, t.ItemName); }
        var bag = s.At.Inventory; if (bag != null) { var items = new Il2CppSystem.Collections.Generic.List<Item>(bag.Items); for (int i = 0; i < items.Count; i++) { var it = items[i]; if (it == null || it.HasBeenDiscarded || it.HiddenOnUI || it.Locked) continue; Look(it.Quality, it.Quantity, it.DisplayName); } }
        s.Count = count; s.Rank = Math.Max(0, rank); if (best != null && best.NameColor != null) { var c = best.NameColor.Color; Color.RGBToHSV(c, out var h, out var sat, out var v); s.Tint = Color.HSVToRGB(h, sat, Mathf.Max(v, rank == 0 ? .55f : .85f)); } else s.Tint = Color.white;
        if (count > 0 && !s.Told) { s.Told = true; if (_told++ < 40) _log.LogInfo($"Loot on {s.At.DisplayName}: {count} things, best {name} ({(best == null ? "?" : (string)best.DisplayName)}, colour #{ColorUtility.ToHtmlStringRGB(s.Tint)})"); }
    }

    static int Rank(ItemQuality q)
    {
        if (q == null) return 1; bool Is(ItemQuality o) => o != null && o.Pointer == q.Pointer;
        return Is(ItemQuality.Garbage) ? 0 : Is(ItemQuality.Weak) || Is(ItemQuality.Tool) ? 1 : Is(ItemQuality.Normal) ? 2 : Is(ItemQuality.Magic) ? 3 : Is(ItemQuality.Quest) || Is(ItemQuality.Story) ? 4 : 2;
    }

    static void Draw(Camera cam, Vector3 me, float dt)
    {
        float unit = 1080f / Screen.height, lens = 540f / Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad);
        foreach (var s in _all.Values)
        {
            if (dt > 0f && s.Turn >= _round - 1 && !s.At.HasBeenDiscarded) s.Pos = Where(s); var p = cam.WorldToScreenPoint(s.Pos + Vector3.up * .25f); bool inside = p.z > .3f && p.x > -200f && p.x < Screen.width + 200f && p.y > -200f && p.y < Screen.height + 200f;
            float d = Vector3.Distance(me, s.Pos), want = s.Turn == _round && s.Clear && !_done.Contains(s.Key) ? Mathf.Clamp01((Range.Value - d) / (Range.Value * .25f)) * Strength.Value : 0f; s.Alpha = Mathf.MoveTowards(s.Alpha, want, dt * 1.8f);
            if (s.Alpha <= 0f || !inside) { s.Glow?.Hide(); continue; }
            s.Glow ??= new Glow(_root.transform); s.Glow.Draw(new Vector2(p.x, p.y) * unit, Mathf.Clamp(lens / p.z, 45f, 420f) * Size.Value, s.Tint, s.Alpha, s.Rank, s.Phase);
        }
    }

    static void Clear() { foreach (var s in _all.Values) s.Glow?.Destroy(); _all.Clear(); }

    static void Build()
    {
        _root = new GameObject("BlunderLoot") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root); var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 0;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false; _group.alpha = 0f;
    }

    // Low mist that breathes and drifts, and sparks that rise out of it, each in a new place every time. Better loot has more of them.
    class Glow
    {
        const int Mist = 3, Most = 9; readonly GameObject _go; readonly RectTransform _at; readonly Image[] _mist = new Image[Mist], _spark = new Image[Most];
        static Sprite Star => Art.Make("lootspark", 64, (x, y) => { float ax = Mathf.Abs(x), ay = Mathf.Abs(y), r = Mathf.Sqrt(x * x + y * y), ray = Mathf.Exp(-ax * 26f) * Mathf.Exp(-ay * 3.4f) + Mathf.Exp(-ay * 26f) * Mathf.Exp(-ax * 3.4f); return new Color(1f, 1f, 1f, Mathf.Clamp01(ray + Mathf.Exp(-r * r * 60f) + .22f * Mathf.Exp(-r * 5f)) * Mathf.Clamp01((1f - r) * 3f)); });

        internal Glow(Transform parent)
        {
            _go = new GameObject("loot") { hideFlags = HideFlags.HideAndDontSave }; _go.transform.SetParent(parent, false); _at = _go.AddComponent<RectTransform>(); _at.anchorMin = _at.anchorMax = Vector2.zero; _at.sizeDelta = Vector2.zero;
            for (int i = 0; i < Mist; i++) { _mist[i] = Pic(); _mist[i].sprite = Wisps.Puff(i); } for (int i = 0; i < Most; i++) { _spark[i] = Pic(); _spark[i].sprite = Star; }
        }
        Image Pic() { var g = new GameObject("i") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(_at, false); var i = g.AddComponent<Image>(); i.raycastTarget = false; return i; }
        internal void Hide() { if (_go.activeSelf) _go.SetActive(false); }
        internal void Destroy() => UnityEngine.Object.Destroy(_go);
        static float Rand(float n) { float s = Mathf.Sin(n * 127.1f) * 4375.85f; return s - Mathf.Floor(s); }

        internal void Draw(Vector2 at, float meter, Color c, float alpha, int rank, float phase)
        {
            if (!_go.activeSelf) _go.SetActive(true); _at.anchoredPosition = at; float now = Time.time + phase; int sparks = rank >= 3 ? 9 : rank == 2 ? 6 : 4; float rich = rank >= 3 ? 1f : rank == 0 ? .6f : .8f;
            for (int i = 0; i < Mist; i++)
            {
                float t = now * .35f + i * 2.1f; var r = _mist[i].rectTransform; r.anchoredPosition = new Vector2(Mathf.Sin(t) * .22f, .12f + .1f * Mathf.Sin(t * 1.3f + 1f)) * meter; r.sizeDelta = new Vector2(1.15f + .15f * Mathf.Sin(t * .9f), .75f + .1f * Mathf.Cos(t)) * meter; r.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * .6f) * 18f);
                var m = c; m.a = alpha * rich * (.42f + .1f * Mathf.Sin(t * 1.7f)); _mist[i].color = m;
            }
            for (int i = 0; i < Most; i++)
            {
                bool on = i < sparks; if (_spark[i].enabled != on) _spark[i].enabled = on; if (!on) continue;
                float life = now * (.42f + .1f * Rand(i + 3f)) + i * .37f, turn = Mathf.Floor(life), t = life - turn, seed = turn * 13.7f + i * 5.3f; var r = _spark[i].rectTransform;
                r.anchoredPosition = new Vector2((Rand(seed) - .5f) * 1f + Mathf.Sin(now * 1.4f + i) * .04f, -.05f + .35f * Rand(seed + 1f) + .5f * t) * meter; float glint = Mathf.Sin(t * Mathf.PI) * (.7f + .3f * Mathf.Sin(now * 9f + i * 4f)); r.sizeDelta = Vector2.one * Mathf.Max(7f, meter * (.1f + .1f * Rand(seed + 2f))) * (.6f + .6f * glint);
                var s = Color.Lerp(c, Color.white, .35f); s.a = Mathf.Clamp01(alpha * 1.3f) * glint; _spark[i].color = s;
            }
        }
    }
}
