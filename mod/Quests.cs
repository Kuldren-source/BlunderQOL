using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Stories.Quests;
using Awaken.TG.Main.Stories.Quests.UI;
using Awaken.TG.MVC;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// The quest list on the right. It only shows while you play; with the cursor out (its key, or any of the mod's windows) it can be clicked.
internal static class Quests
{
    class Entry { internal Quest Quest; internal string Name, Region, Goals; internal QuestType Type; internal bool Tracked; }
    class Hot { internal Rect R; internal Action Click; internal Image Glow; internal bool Title; }

    internal static ConfigEntry<bool> On, ByRegion, Folded; internal static ConfigEntry<int> Key, Most; internal static ConfigEntry<float> Size, Strength; static ConfigEntry<float> _x, _y; static ConfigEntry<string> _shut;
    static ManualLogSource _log; static int _errors, _scroll, _last; static float _nextRead; static string _drawn; static List<Entry> _list = new();
    static GameObject _root; static CanvasGroup _group; static RectTransform _page; static readonly List<Hot> _hots = new(); static Vector2 _pos, _grab, _downAt; static float _high; static bool _was, _drag, _hand; static Hot _pressed;

    const float W = 330f; static readonly Color Gold = new(.89f, .74f, .46f), Text = new(.89f, .85f, .76f), Dim = new(.62f, .57f, .48f);
    static float Wide => 1080f * Screen.width / Mathf.Max(1, Screen.height);

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l;
        On = c.Bind("Quests", "Enabled", true, "A list of your quests on the right. Press its key to get the cursor, then click a quest to track it.");
        ByRegion = c.Bind("Quests", "GroupByRegion", false, "Group quests by region instead of main and side.");
        Most = c.Bind("Quests", "MostPerGroup", 5, new ConfigDescription("How many quests each group shows while you play. With the cursor out you always see all of them.", new AcceptableValueRange<int>(1, 20)));
        Size = c.Bind("Quests", "Size", 1f, new ConfigDescription("Size of the list.", new AcceptableValueRange<float>(.7f, 1.6f)));
        Strength = c.Bind("Quests", "Opacity", .85f, new ConfigDescription("How strongly the list shows while you play.", new AcceptableValueRange<float>(.2f, 1f)));
        Key = c.Bind("Keys", "QuestsKey", 0x4C, "Windows virtual-key code. 76 = L, 0 = none.");
        Folded = c.Bind("Places", "Folded", false, "Only the tracked quest shows."); _shut = c.Bind("Places", "ClosedGroups", "", "");
        _x = c.Bind("Places", "X", -1f, "Where the list was dragged to. -1 = the usual place."); _y = c.Bind("Places", "Y", -1f, "");
        Guide.Load(c, l); HiddenMarks.Load(c, l);
    }

    internal static void ResetPlace() { _x.Value = _y.Value = -1f; _drawn = null; }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try { Run(); }
        catch (Exception e) { _log.LogError(e); if (++_errors >= 3) { _log.LogError("The quest list is off for this session."); if (_root != null) _root.SetActive(false); } }
    }

    static void Run()
    {
        var hero = Hero.Current; bool hand = Windows.IsOpen, show = On.Value && hero != null && !hero.HasBeenDiscarded && (hand || XPBar.HudShown());
        if (_root != null) _group.alpha = Mathf.MoveTowards(_group.alpha, !show ? 0f : hand ? 1f : Strength.Value, Time.unscaledDeltaTime * 5f);
        if (hero == null) { _list.Clear(); _drawn = null; return; }
        if (Time.unscaledTime >= _nextRead) { _nextRead = Time.unscaledTime + 1f; Read(); }
        if (!show || !Numbers.Ready()) { _was = true; return; }
        if (_root == null) Build();
        if (hand != _hand) { _hand = hand; _scroll = 0; _drag = false; _pressed = null; }
        var sign = Sign(); if (sign != _drawn && !_drag) { _drawn = sign; Draw(); }
        if (hand) Hands(); else { foreach (var h in _hots) if (h.Glow != null) h.Glow.enabled = false; _was = true; }
    }

    static string Sign() => $"{_hand}{Folded.Value}{ByRegion.Value}{Most.Value}{Size.Value}{_shut.Value}{Guide.On.Value}{_scroll}{Screen.width}{Screen.height}" + string.Join("|", _list.Select(e => e.Name + e.Tracked + e.Goals + e.Region));

    // ---- what there is to do

    internal static Quest Tracked => _list.FirstOrDefault(e => e.Tracked && !e.Quest.HasBeenDiscarded)?.Quest;

    static void Read()
    {
        var list = new List<Entry>();
        foreach (var q in World.All<Quest>().ToArraySlow())
        {
            if (q == null || q.HasBeenDiscarded || q.State != QuestState.Active || !q.VisibleInQuestLog || q.QuestType == QuestType.Achievement) continue;
            var e = new Entry { Quest = q, Name = Gear.Clean(q.DisplayName), Type = q.QuestType, Tracked = q.IsTracked, Region = "", Goals = "" }; if (e.Name.Length == 0) continue;
            try
            {
                var goals = new Il2CppSystem.Collections.Generic.List<Awaken.TG.Main.Stories.Quests.Objectives.Objective>(q.ActiveObjectives); var lines = new List<string>();
                for (int i = 0; i < goals.Count; i++)
                {
                    var o = goals[i]; if (o == null) continue; if (e.Region.Length == 0) { var s = o.MainTargetOpenWorldScene; if (s != null && s.IsSet) e.Region = Region(s.Name); }
                    if (e.Tracked) { var t = Gear.Clean(o.GetQuestTrackerDescription()); if (t.Length > 0) lines.Add(t); }
                }
                e.Goals = string.Join("\n", lines.Take(4));
            }
            catch (Exception x) { Windows.Warn("quest objectives", x); }
            list.Add(e);
        }
        _list = list.OrderBy(e => e.Type).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static string Region(string scene)
    {
        if (scene.Contains("HOS")) return "Horns of the South"; if (scene.Contains("Cuanacht")) return "Cuanacht"; if (scene.Contains("Forlorn")) return "Forlorn Swords"; if (scene.Contains("Sarras")) return "Sarras";
        return Regex.Replace(Regex.Replace(scene, "^[A-Za-z]+_", "").Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ");
    }

    static string GroupOf(Entry e) => ByRegion.Value ? e.Region.Length == 0 ? "Anywhere" : e.Region : e.Type switch { QuestType.Main => "Main Quests", QuestType.Side => "Side Quests", QuestType.Challenge => "Challenges", _ => "Other" };

    static void Track(Entry e, bool lead)
    {
        if (e.Quest.HasBeenDiscarded) return; var tracker = World.Any<QuestTracker>(); if (tracker == null) return;
        if (lead) { bool stop = e.Tracked && Guide.On.Value; Guide.On.Value = !stop; if (e.Tracked) return; }
        if (e.Tracked) tracker.ToggleActiveQuest(e.Quest); else if (e.Quest.CanBeTracked) tracker.Track(e.Quest); else return;
        _log.LogInfo($"{(e.Tracked ? "Stopped tracking" : "Tracking")} {e.Name}, {e.Type}, {e.Region}"); _nextRead = 0f; Guide.Again();
    }

    // ---- the mouse

    static void Hands()
    {
        if (!Windows.MouseAt(out var at, out bool down) || Windows.Covers()) { foreach (var h in _hots) if (h.Glow != null) h.Glow.enabled = false; _was = down; if (!down) _drag = false; return; }
        var m = new Vector2(at.x * Wide, at.y * 1080f); bool pressed = down && !_was, released = !down && _was; _was = down;
        if (_drag) { if (down) { _pos = m - _grab; Keep(); Put(); } else { _drag = false; _x.Value = _pos.x; _y.Value = _pos.y; } return; }
        var local = (m - _pos) / Size.Value; var over = _hots.LastOrDefault(h => h.R.Contains(local)); foreach (var h in _hots) if (h.Glow != null) h.Glow.enabled = h == over;
        float wheel = Input.mouseScrollDelta.y; if (wheel != 0f && new Rect(0, 0, W, _high).Contains(local)) { _scroll = Mathf.Clamp(_scroll + (wheel > 0f ? -1 : 1), 0, _last); return; }
        if (pressed) { _pressed = over; _downAt = m; }
        if (down && _pressed != null && _pressed.Title && (m - _downAt).magnitude > 6f) { _drag = true; _grab = _downAt - _pos; _pressed = null; return; }      // the title drags the list, or folds it when only clicked
        if (released) { var h = _pressed; _pressed = null; if (h != null && h == over) h.Click(); }
    }

    static void Keep() { _pos.x = Mathf.Clamp(_pos.x, 0f, Wide - 60f); _pos.y = Mathf.Clamp(_pos.y, 0f, 1040f); }
    static void Put() { _page.anchoredPosition = new Vector2(_pos.x, -_pos.y); _page.localScale = Vector3.one * Size.Value; }

    // ---- drawing

    static RectTransform Node(string n, Transform p, Rect r)
    {
        var g = new GameObject(n) { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(p, false); var t = g.AddComponent<RectTransform>(); t.anchorMin = t.anchorMax = t.pivot = new Vector2(0, 1); t.anchoredPosition = new Vector2(r.x, -r.y); t.sizeDelta = r.size; return t;
    }
    static Image Pic(Rect r, Sprite s, Color c) { var i = Node("i", _page, r).gameObject.AddComponent<Image>(); i.sprite = s; i.color = c; i.raycastTarget = false; return i; }

    static float Words(float x, float y, float w, string s, Color c, float size, bool wrap)
    {
        float high = 0f;
        for (int i = 0; i < 2; i++)      // a dark copy underneath keeps it readable over the world
        {
            var t = Node("t", _page, new Rect(x + (i == 0 ? 1.2f : 0f), y + (i == 0 ? 1.4f : 0f), w, size * 1.7f)).gameObject.AddComponent<TextMeshProUGUI>(); t.font = s.Any(char.IsDigit) || wrap ? Numbers.DigitFont : Numbers.MenuFont; t.fontSize = size; t.richText = false; t.text = s;
            t.color = i == 0 ? new Color(0, 0, 0, .85f) : c; t.alignment = wrap ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Left; t.raycastTarget = false; t.enableWordWrapping = wrap; t.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            if (wrap && i == 0) high = t.GetPreferredValues(s, w, 0).y;
        }
        return high;
    }

    static void Spot(Rect r, Action a, bool title = false) { var g = Pic(r, Art.Plain, new Color(1f, .85f, .4f, .12f)); g.enabled = false; _hots.Add(new Hot { R = r, Click = a, Glow = g, Title = title }); }
    static void Arrow(float x, float y, bool open) { var a = Pic(new Rect(x, y, 11, 11), Art.Arrow, Dim); a.rectTransform.pivot = new Vector2(.5f, .5f); a.rectTransform.anchoredPosition = new Vector2(x + 5.5f, -y - 5.5f); a.rectTransform.localEulerAngles = new Vector3(0, 0, open ? 0f : 90f); }
    static Image Smoke(float x, float y, float s, Color c) => Pic(new Rect(x, y, s, s), Wisps.Puff(1), c);

    static void Draw()
    {
        if (_page != null) UnityEngine.Object.Destroy(_page.gameObject); _hots.Clear(); _page = Node("quests", _root.transform, new Rect(0, 0, W, 10));
        _pos = _x.Value >= 0f && _y.Value >= 0f ? new Vector2(_x.Value, _y.Value) : new Vector2(Wide - W * Size.Value - 26f, 352f); Keep(); Put();
        var back = Pic(new Rect(-14, -8, W + 28, 10), _hand ? Art.Load("ui_smoke") : Art.Plain, _hand ? new Color(1, 1, 1, .94f) : new Color(.02f, .018f, .015f, .28f)); float floor = (1064f - _pos.y) / Size.Value, y = 0f;

        Spot(new Rect(-6, y - 2, W - 40, 30), () => Folded.Value = !Folded.Value, true); Arrow(2, y + 8, !Folded.Value); Words(20, y, 200, "Quests", Gold, 20, false);
        bool lead = Guide.On.Value; Smoke(W - 34, y - 1, 28, lead ? Wisps.Pale : new Color(.5f, .47f, .42f, .7f)); if (lead) Smoke(W - 30, y - 9, 22, new Color(.96f, .74f, .34f, .7f)); Spot(new Rect(W - 38, y - 2, 36, 30), () => { Guide.On.Value = !Guide.On.Value; Guide.Again(); });
        y += 32; var tracked = _list.FirstOrDefault(e => e.Tracked);

        if (tracked != null)
        {
            Smoke(-4, y + 1, 22, Wisps.Gold); Spot(new Rect(-6, y - 1, W + 6, 25), () => Track(tracked, false)); Words(20, y, W - 22, tracked.Name, new Color(1f, .90f, .66f), 18, false); y += 25;
            if (tracked.Goals.Length > 0) y += Words(20, y, W - 26, tracked.Goals, Text, 15, true) + 6;
        }
        else if (_list.Count == 0) { Words(20, y, W, "Nothing to do", Dim, 16, false); y += 26; }

        if (!Folded.Value)
        {
            var shut = _shut.Value.Split(';'); var rows = new List<(string group, Entry entry, int more, int count)>();
            var groups = _list.Where(e => !e.Tracked).GroupBy(GroupOf); if (ByRegion.Value) groups = groups.OrderBy(g => g.Key == "Anywhere").ThenBy(g => g.Key);
            foreach (var g in groups)
            {
                rows.Add((g.Key, null, 0, g.Count())); if (shut.Contains(g.Key)) continue; int most = _hand ? int.MaxValue : Most.Value;
                rows.AddRange(g.Take(most).Select(e => (g.Key, e, 0, 0))); if (g.Count() > most) rows.Add((g.Key, null, g.Count() - most, 0));
            }
            int fit = Mathf.Max(3, Mathf.FloorToInt((floor - y) / 25f)); _last = Mathf.Max(0, rows.Count - fit); _scroll = Mathf.Clamp(_scroll, 0, _last);
            foreach (var (group, e, more, count) in rows.Skip(_scroll).Take(fit))
            {
                if (count > 0)
                {
                    bool open = !shut.Contains(group); Pic(new Rect(0, y + 25, W - 8, 1), Art.Plain, new Color(.75f, .60f, .34f, .35f)); Spot(new Rect(-6, y, W + 6, 25), () => _shut.Value = string.Join(";", open ? shut.Append(group) : shut.Where(s => s != group)));
                    Arrow(2, y + 7, open); Words(20, y + 1, W - 60, $"{group}", Gold, 16, false); Words(W - 34, y + 1, 30, count.ToString(), Dim, 14, false); y += 27;
                }
                else if (more > 0) { Words(20, y, W - 20, $"and {more} more", Dim, 14, false); y += 23; }
                else
                {
                    Spot(new Rect(-6, y, W - 32, 24), () => Track(e, false)); Words(20, y, W - 58, e.Name, ByRegion.Value && e.Type == QuestType.Main ? Gold : Text, 16, false);
                    if (_hand) { Smoke(W - 32, y, 24, new Color(.85f, .68f, .36f, .75f)); Spot(new Rect(W - 36, y, 34, 24), () => Track(e, true)); }
                    y += 25;
                }
            }
        }
        if (_hand) { Words(2, y + 4, W, "Click to track. The wisp leads you there.", Dim, 13, false); y += 24; }
        _high = y + 6; back.rectTransform.sizeDelta = new Vector2(W + 28, _high + 14);
    }

    static void Build()
    {
        _root = new GameObject("BlunderQuests") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
        var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 2;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false; _group.alpha = 0f;
    }
}

public class QuestsBehaviour : MonoBehaviour
{
    public QuestsBehaviour(IntPtr p) : base(p) { }
    void LateUpdate() { Quests.Tick(); Guide.Tick(); HiddenMarks.Tick(); }
}
