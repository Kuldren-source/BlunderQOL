using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.General.StatTypes;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.Development.Talents;
using Awaken.TG.Main.Heroes.Stats;
using AvalonCombatText;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;

namespace BlunderQOL;

// One score: where it is, how high it can go (0 = no limit) and how far along the next level is.
internal class Score { internal Cell Cell; internal int Level, Most, Bonus; internal float Next; }
internal class ScoreGroup { internal string Name = ""; internal readonly List<Score> List = new(); internal int Have => List.Sum(s => s.Level); internal int Most => List.Sum(s => s.Most); }

// Reads attributes, proficiencies and talents. It only looks, nothing here spends points.
internal static class Scores
{
    static string Icon(Il2CppSystem.Func<Awaken.TG.Assets.ShareableSpriteReference> f) { try { var r = f?.Invoke(); return r != null && r.IsSet ? IconStore.Request(r) : null; } catch (Exception e) { Windows.Warn("a skill icon", e); return null; } }

    internal static List<Score> Attributes()
    {
        var list = new List<Score>(); var hero = Hero.Current; if (hero == null) return list;
        foreach (var t in new[] { HeroRPGStatType.Strength, HeroRPGStatType.Endurance, HeroRPGStatType.Dexterity, HeroRPGStatType.Spirituality, HeroRPGStatType.Perception, HeroRPGStatType.Practicality })
            try
            {
                var s = hero.Stat(t); if (s == null) continue; int now = Mathf.RoundToInt(s.ModifiedValue), own = Mathf.RoundToInt(s.BaseValue); var type = t;
                list.Add(new Score { Level = now, Bonus = now - own, Cell = new Cell { Name = Gear.Clean((string)t.DisplayName), IconId = Icon(t.icon), Tint = Color.white, Details = () => Gear.Clean((string)type.Description) + (now != own ? $"\n\n{own} of your own, {now - own:+0;-0} from gear and effects" : "") } });
            }
            catch (Exception e) { Windows.Warn("an attribute", e); }
        return list;
    }

    internal static List<ScoreGroup> Skills()
    {
        var groups = new List<ScoreGroup>(); var hero = Hero.Current; if (hero == null) return groups;
        var stats = hero.ProficiencyStats; int most = Awaken.TG.Main.Character.ProficiencyStats.MaxProficiencyLevel;
        foreach (var t in ProfStatType.HeroProficiencies)
            try
            {
                var s = hero.Stat(t); if (s == null) continue; int now = Mathf.RoundToInt(s.ModifiedValue), own = Mathf.RoundToInt(s.BaseValue); float next = own >= most ? 1f : Mathf.Clamp01(stats.GetProgressToNextLevel(t)); var type = t;
                string kind = t.Category == null ? "Other" : Gear.Clean((string)t.Category.DisplayName); var g = groups.Find(x => x.Name == kind); if (g == null) groups.Add(g = new ScoreGroup { Name = kind });
                g.List.Add(new Score { Level = own, Bonus = now - own, Most = most, Next = next, Cell = new Cell { Name = Gear.Clean((string)t.DisplayName), IconId = Icon(t.GetIcon), Tint = Color.white,
                    Details = () => $"Level {own} of {most}\n" + (own >= most ? "As high as it goes" : $"{next * 100f:0}% of the way to level {own + 1}") + (now != own ? $"\n{now - own:+0;-0} from gear and effects" : "") + "\n\n" + Gear.Clean((string)type.Description) } });
            }
            catch (Exception e) { Windows.Warn("a proficiency", e); }
        if (Gathering.Live)
            try
            {
                var g = new ScoreGroup { Name = "Gathering" }; foreach (var c in Gathering.All) { var own = c; float total = c.Total; int level = c.Level; g.List.Add(new Score { Level = level, Most = Craft.Most, Next = level >= Craft.Most ? 1f : total - level, Cell = new Cell { Name = c.Name, IconId = c.Icon(), Tint = Color.white, Details = own.About } }); }
                groups.Add(g);
            }
            catch (Exception e) { Windows.Warn("a gathering skill", e); }
        return groups;
    }

    internal static List<ScoreGroup> Talents()
    {
        var groups = new List<ScoreGroup>(); var all = Hero.Current?.Talents; if (all == null) return groups;
        void Table(TalentTable t, bool always)
        {
            if (t == null) return;
            try
            {
                var g = new ScoreGroup { Name = Gear.Clean(t.TreeTemplate.Name) }; var list = t.talents;
                for (int i = 0; i < list.Count; i++)
                {
                    var a = list[i]; if (a == null || a.HasBeenDiscarded) continue; int now = a.Level, most = a.MaxLevel;                     g.List.Add(new Score { Level = now, Most = most, Cell = new Cell { Name = Gear.Clean(a.TalentName), IconId = IconOf(a), Tint = now >= most ? new Color(1f, .82f, 0f) : now > 0 ? new Color(.48f, .84f, .42f) : Color.gray, Details = () => About(a) } });
                }
                if (g.List.Count > 0 && (always || g.Have > 0)) groups.Add(g);      // special trees stay hidden until you have something in them
            }
            catch (Exception e) { Windows.Warn("a talent tree", e); }
        }
        var trees = all.BaseTalentTables; for (int i = 0; trees != null && i < trees.Count; i++) Table(trees[i], true);
        Table(all.WyrdTalentTable, false); Table(all.SarrasTalentTable, false); return groups;
    }

    // A talent's picture is the one of the first skill it gives. Looked up once for each.
    static readonly Dictionary<string, string> _pics = new();
    static string IconOf(Talent a)
    {
        var key = a.Template.GUID ?? a.TalentName; if (_pics.TryGetValue(key, out var id)) return id == null ? null : IconStore.Request(_refs[key]);
        Awaken.TG.Assets.ShareableSpriteReference pic = null;
        try
        {
            var levels = a.Template.levels; var skills = levels != null && levels.Length > 0 ? levels[0].Skills : null;
            for (int i = 0; skills != null && i < skills.Count && pic == null; i++) { var k = skills[i]; var graph = k != null && k.IsSet ? k.SkillGraph(null) : null; var r = graph == null ? null : graph.Icon; if (r != null && r.IsSet) pic = r; }
        }
        catch (Exception e) { Windows.Warn("a talent icon", e); }
        try { if (pic == null) { var r = Talent.DefaultIconReference; if (r != null && r.IsSet) pic = r; } } catch (Exception e) { Windows.Warn("the talent icon", e); }
        _refs[key] = pic; return _pics[key] = pic == null ? null : IconStore.Request(pic);
    }
    static readonly Dictionary<string, Awaken.TG.Assets.ShareableSpriteReference> _refs = new();

    static string About(Talent a)
    {
        if (a == null || a.HasBeenDiscarded) return ""; int now = a.Level, most = a.MaxLevel; var s = $"Level {now} of {most}";
        try
        {
            if (now > 0) s += "\n\n" + Gear.Clean(a.CurrentLevelDescription);
            if (now < most) { s += $"\n\n<color=#7BD66B>{(now > 0 ? "Next level" : "When learned")}</color>\n" + Gear.Clean(a.NextLevelDescription); if (a.RequiredTreeLevelToUnlock > a.Table.CurrentTreeLevel) s += $"\n\n<color=#F0605A>Needs tree level {a.RequiredTreeLevelToUnlock}, you have {a.Table.CurrentTreeLevel}</color>"; }
        }
        catch (Exception e) { Windows.Warn("a talent description", e); }
        return s;
    }

    internal static (int attribute, int talent) Unspent() { var d = Hero.Current?.Development; return d == null ? (0, 0) : (Mathf.RoundToInt(d.BaseStatPoints.ModifiedValue), Mathf.RoundToInt(d.TalentPoints.ModifiedValue)); }
}

internal static partial class Windows
{
    internal static ConfigEntry<bool> SkillsOn; internal static ConfigEntry<int> SkillsKey;
    static bool _skills, _skillsDown, _abilities; static int _artScroll, _artLast, _tree; const float ArtW = 780, ArtH = 850;

    static void LoadSkills(ConfigFile c)
    {
        SkillsOn = c.Bind("Windows", "Skills", true, "A window with every skill, attribute and talent, and how high each can go.");
        SkillsKey = c.Bind("Keys", "SkillsKey", 0x4B, "Windows virtual-key code. 75 = K, 0 = none.");
    }

    static void TabButton(Rect q, string name, bool on, Action click)
    {
        if (on) Pic(q, Art.Load("ui_tab"), Color.white); Label(q, name, on ? new Color(1f, .88f, .62f) : Dim, 17, TextAlignmentOptions.Center); AddHot(q, click);
    }

    static void PicOf(Rect r, Cell c, float alpha = 1f)
    {
        var p = Pic(r, null, new Color(1, 1, 1, alpha)); p.preserveAspect = true; p.enabled = false; if (c.IconId == null) return;
        var s = IconStore.Get(c.IconId); if (s != null) { p.sprite = s; p.enabled = true; } else _in.Waits.Add(new Wait { Pic = p, Id = c.IconId });
    }

    static void Meter(Rect r, float part, Color c)
    {
        Pic(r, Art.Plain, new Color(0f, 0f, 0f, .6f)); part = Mathf.Clamp01(part); if (part <= 0f) return;
        Pic(new Rect(r.x, r.y, r.width * part, r.height), Art.Plain, c); Pic(new Rect(r.x, r.y, r.width * part, r.height * .4f), Art.Plain, new Color(1f, 1f, 1f, .18f));
    }

    static void DrawSkills()
    {
        Begin(Arts, new Vector2(ArtW, ArtH), new Vector2(_character ? 50 + DollW + 10 : Mathf.Max(10, (Wide - ArtW) / 2f), Mathf.Max(10, (High - ArtH) / 2f)));
        Frame(new Rect(0, 0, ArtW, ArtH), "Skills", () => Set(_character, _bags, false));
        bool stand = _standing && Main.Rep && Standing.On.Value; void Page(float x, string name, bool on, bool abilities, bool standing) => TabButton(new Rect(x, 11, 104, 32), name, on, () => { _abilities = abilities; _standing = standing; _artScroll = 0; });
        Page(148, "Skills", !_abilities && !stand, false, false); Page(254, "Abilities", _abilities && !stand, true, false); if (Main.Rep && Standing.On.Value) Page(360, "Standing", stand, false, true); if (stand) { DrawStanding(); return; }
        var (points, talents) = Scores.Unspent(); string free = _abilities ? talents > 0 ? $"{talents} talent points to spend" : "" : points > 0 ? $"{points} attribute points to spend" : "";
        if (free != "") Label(new Rect(466, 11, ArtW - 552, 32), free, Gain, 16, TextAlignmentOptions.Right);
        if (_abilities) DrawAbilities(); else DrawScores();
    }

    static void DrawScores()
    {
        _artLast = 0; var own = Scores.Attributes(); float w = (ArtW - 40) / Mathf.Max(1, own.Count);
        for (int i = 0; i < own.Count; i++)
        {
            var s = own[i]; var q = new Rect(20 + i * w, 62, w - 6, 84); Pic(q, Art.Box, new Color(.8f, .8f, .8f), true); PicOf(new Rect(q.x + 10, q.y + 12, 34, 34), s.Cell);
            Label(new Rect(q.x + 48, q.y + 10, q.width - 54, 38), s.Level.ToString(), s.Bonus > 0 ? Gain : s.Bonus < 0 ? Loss : Gold, 28); Label(new Rect(q.x + 4, q.y + 54, q.width - 8, 22), s.Cell.Name, Text, 14, TextAlignmentOptions.Center); AddHot(q, null, s.Cell);
        }
        var groups = Scores.Skills(); int have = groups.Sum(g => g.Have), most = groups.Sum(g => g.Most);
        Label(new Rect(24, 154, 400, 28), "Proficiencies", Gold, 20, title: true); Label(new Rect(ArtW - 324, 154, 300, 28), $"{have:#,0} of {most:#,0} levels in all", Dim, 16, TextAlignmentOptions.Right);
        const float col = (ArtW - 60) / 2f, row = 47; var y = new float[] { 188, 188 };
        foreach (var g in groups.OrderByDescending(g => g.List.Count))
        {
            int c = y[0] <= y[1] ? 0 : 1; float x = 20 + c * (col + 20); Label(new Rect(x + 2, y[c], 200, 28), g.Name, Gold, 17, title: true); Label(new Rect(x + col - 160, y[c], 156, 28), $"{g.Have} of {g.Most}", Dim, 14, TextAlignmentOptions.Right); y[c] += 30;
            foreach (var s in g.List)
            {
                var q = new Rect(x, y[c], col, row - 4); Pic(q, Art.Plain, new Color(1f, 1f, 1f, .04f)); PicOf(new Rect(x + 4, q.y + 3, 38, 38), s.Cell); bool full = s.Level >= s.Most;
                Label(new Rect(x + 50, q.y + 1, 190, 26), s.Cell.Name, Text, 16); Label(new Rect(x + col - 116, q.y + 1, 110, 26), $"{s.Level} / {s.Most}", full ? Gold : Text, 16, TextAlignmentOptions.Right);
                Meter(new Rect(x + 50, q.y + 28, col - 56, 9), s.Most > 0 ? s.Level / (float)s.Most : 0f, new Color(.88f, .66f, .18f)); if (!full) Meter(new Rect(x + 50, q.y + 39, col - 56, 4), s.Next, new Color(.25f, .75f, .77f));
                AddHot(q, null, s.Cell); y[c] += row;
            }
            y[c] += 8;
        }
        float f = ArtH - 34; Pic(new Rect(54, f + 6, 26, 9), Art.Plain, new Color(.88f, .66f, .18f)); Label(new Rect(88, f, 160, 22), "Level out of the most", Dim, 14); Pic(new Rect(254, f + 8, 26, 4), Art.Plain, new Color(.25f, .75f, .77f)); Label(new Rect(288, f, 220, 22), "Progress to the next level", Dim, 14);
    }

    static void DrawAbilities()
    {
        var trees = Scores.Talents(); if (trees.Count == 0) { Label(new Rect(20, 200, ArtW - 40, 30), "No talents found", Dim, 17, TextAlignmentOptions.Center); return; }
        _tree = Mathf.Clamp(_tree, 0, trees.Count - 1); const float left = 210, x0 = 20 + left + 14, col = (ArtW - x0 - 20) / 2f, row = 60; const int rows = 11;
        for (int i = 0; i < trees.Count; i++)
        {
            int n = i; var t = trees[i]; var q = new Rect(20, 66 + i * 62, left, 56); Pic(q, Art.Box, i == _tree ? Color.white : new Color(.6f, .6f, .6f), true);
            Label(new Rect(q.x + 12, q.y + 4, 130, 26), t.Name, i == _tree ? Gold : Text, 16); Label(new Rect(q.xMax - 82, q.y + 4, 70, 26), $"{t.Have} / {t.Most}", Dim, 14, TextAlignmentOptions.Right);
            Meter(new Rect(q.x + 12, q.y + 34, left - 24, 9), t.Most > 0 ? t.Have / (float)t.Most : 0f, new Color(.88f, .66f, .18f)); AddHot(q, () => { _tree = n; _artScroll = 0; });
        }
        var list = trees[_tree].List; _artLast = Mathf.Max(0, (list.Count + 1) / 2 - rows); _artScroll = Mathf.Clamp(_artScroll, 0, _artLast);
        for (int i = 0; i < rows * 2 && _artScroll * 2 + i < list.Count; i++)
        {
            var s = list[_artScroll * 2 + i]; var q = new Rect(x0 + i % 2 * col, 66 + i / 2 * row, col - 6, row - 6); bool known = s.Level > 0; Pic(q, Art.Plain, new Color(1f, 1f, 1f, known ? .08f : .03f));
            Pic(new Rect(q.x + 4, q.y + 4, 46, 46), Art.Box, known ? Color.white : new Color(.5f, .5f, .5f), true); PicOf(new Rect(q.x + 8, q.y + 8, 38, 38), s.Cell, known ? 1f : .4f);
            Label(new Rect(q.x + 58, q.y + 3, q.width - 64, 26), s.Cell.Name, known ? Text : Dim, 15);
            for (int k = 0; k < s.Most && k < 8; k++) { var pip = new Rect(q.x + 58 + k * 18, q.y + 34, 14, 9); Pic(pip, Art.Plain, k < s.Level ? new Color(.88f, .66f, .18f) : new Color(0f, 0f, 0f, .6f)); }
            Label(new Rect(q.xMax - 64, q.y + 27, 58, 22), $"{s.Level} / {s.Most}", s.Level >= s.Most ? Gold : Dim, 14, TextAlignmentOptions.Right); AddHot(q, null, s.Cell);
        }
        Label(new Rect(x0, ArtH - 40, ArtW - x0 - 24, 24), _artLast > 0 ? "Scroll for more. Hover to see what each one does" : "Hover to see what each one does", Dim, 14, TextAlignmentOptions.Center);
    }
}
