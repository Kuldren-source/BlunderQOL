using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Fights.DamageInfo;
using Awaken.TG.Main.Fights.Duels;
using Awaken.TG.Main.Fights.Factions;
using Awaken.TG.Main.Fights.Factions.Crimes;
using Awaken.TG.Main.Fights.NPCs;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Memories;
using Awaken.TG.Main.Scenes;
using Awaken.TG.MVC.Domains;
using Awaken.TG.Main.Stories.Quests;
using Awaken.TG.Main.Stories.Quests.Templates;
using Awaken.TG.Main.Stories.Quests.UI;
using Awaken.TG.Main.Templates;
using Awaken.TG.MVC;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BlunderQOL;

// People who remember what you did. The points are our own and live in the save; the game's story does not know about them.
internal class Folk
{
    internal string Name, Key, Land, Icon; internal string[] Factions, Owners; internal readonly List<string> Lately = new();
    internal float Quests; internal int Done; internal float Bounty, Was = -1f; internal bool Unforgiven;

    internal float Good { get => Standing.Get(Key + ".good"); set => Standing.Set(Key + ".good", value); }
    internal float Bad { get => Standing.Get(Key + ".bad"); set => Standing.Set(Key + ".bad", value); }
    internal int Foes { get => (int)Standing.Get(Key + ".foes"); set => Standing.Set(Key + ".foes", value); }
    internal int Slain { get => (int)Standing.Get(Key + ".slain"); set => Standing.Set(Key + ".slain", value); }
    internal int Crimes { get => (int)Standing.Get(Key + ".crimes"); set => Standing.Set(Key + ".crimes", value); }
    internal float Total => Mathf.Clamp(Quests + Good - Bad, Standing.Least, Standing.Most);
}

internal static class Standing
{
    internal const float Least = -1000f, Most = 1500f;
    internal static readonly (string Name, float From)[] Ranks = { ("Hated", Least), ("Unwelcome", -500f), ("Distrusted", -150f), ("Stranger", -50f), ("Known", 75f), ("Friendly", 250f), ("Honored", 600f), ("Exalted", 1200f) };
    internal const int Middle = 3;

    // The first faction and its icon are the game's. Two camps of one people count as that people.
    internal static readonly Folk[] All =
    {
        new() { Name = "Horns of the South", Key = "st.horns", Land = "HOS", Factions = new[] { "6a06aab9db89c6f4ca09a43f064d75d8" }, Owners = new[] { "559996820e73bfb43b32f319ee885880" } },
        new() { Name = "Cuanacht", Key = "st.cuanacht", Land = "Cuanacht", Factions = new[] { "d5487ef46e7859c43b8bc08341764e72" }, Owners = new[] { "94ceec87bb560c14cb4e2081166ff4c6" } },
        new() { Name = "Dal Riata", Key = "st.dalriata", Land = "Forlorn", Factions = new[] { "c1c6f46c478db534486a3e069ca9ef07", "6d1b5e68f1d78574cbbb0d32f4e528c6" }, Owners = new[] { "dac76fde53334594d95eb1b1e0e86519", "fed6a43f16a38e14195937b648b53be2", "6b5c5ee0554903547ace5dfca340d3d2", "00e267f5a0561b04d8f248ffa25cfa34", "da1022c33571ff54fa1f97848c7913d6" } },
        new() { Name = "Common Folk", Key = "st.folk", Factions = new[] { "25f0828fdfde26e4aa52755c787ae350", "aaba69ffe4bb1804fab64ec9f3921906" }, Owners = Array.Empty<string>() },
    };

    const float Bandit = 3f, Monster = 1f, Murder = 25f, Plenty = 300f;      // past Plenty, slain foes count for a quarter
    internal static ConfigEntry<bool> On; static ManualLogSource _log; static int _errors, _told; static float _next, _nextQuests; static IntPtr _hero, _memory;
    static List<(Folk Who, TemplateReference Quest, float Worth)> _quests; static readonly List<(NpcElement Npc, Folk Kin, bool Innocent, float Foe, float At)> _dying = new(); static readonly Dictionary<IntPtr, float> _struck = new();
    internal static bool Live => Main.Rep && On.Value && _errors < 5;

    static GameplayMemory Memory => World.Services?.Get<GameplayMemory>();
    static ContextualFacts Facts => Memory?.Context("BlunderQOL");
    internal static float Get(string k) => Facts?.Get<float>(k, 0f) ?? 0f;
    internal static void Set(string k, float v) => Facts?.Set<float>(k, v, new Il2CppReferenceArray<IModel>(0));

    internal static void Load(ConfigFile c, ManualLogSource l) { _log = l; On = c.Bind("Standing", "Enabled", true, "How each faction feels about you, on the Standing page of the Skills window. Quests and slain foes raise it, crimes and killing their people lower it."); }

    static void Try(Action a) { if (!Live) return; try { a(); } catch (Exception e) { _log.LogError(e); if (++_errors >= 5) _log.LogError("Standing is off for this session."); } }

    internal static int RankOf(float points) { int r = 0; for (int i = 1; i < Ranks.Length; i++) if (points >= Ranks[i].From) r = i; return r; }
    internal static float End(int rank) => rank + 1 < Ranks.Length ? Ranks[rank + 1].From : Most;
    // Every rank takes the same room on the bar, from 0 to 1.
    internal static float Place(float points) { int r = RankOf(points); return (r + Mathf.Clamp01((points - Ranks[r].From) / (End(r) - Ranks[r].From))) / Ranks.Length; }

    internal static void Tick() => Try(Run);

    static void Run()
    {
        var hero = Hero.Current; if (hero == null || hero.HasBeenDiscarded || World.Services == null) { _dying.Clear(); _struck.Clear(); return; }
        if (_dying.Count > 0) Bury(); if (Time.unscaledTime < _next) return; _next = Time.unscaledTime + .5f;
        var memory = Memory; if (memory == null) return;
        if (hero.Pointer != _hero || memory.Pointer != _memory)      // another save: what it already holds is not news
        {
            _hero = hero.Pointer; _memory = memory.Pointer; _nextQuests = 0f; _dying.Clear(); _struck.Clear(); foreach (var f in All) { f.Was = -1f; f.Lately.Clear(); }
        }
        var scene = World.Services.Get<SceneService>()?.ActiveSceneRef?.Name;
        if (!string.IsNullOrEmpty(scene)) { int at = Array.FindIndex(All, f => f.Land != null && scene.Contains(f.Land)); if (at < 0 && scene.Contains("Sarras")) at = -2; if (at != -1 && Get("st.land") != at + 1) Set("st.land", at + 1); }
        Bounties(); if (Time.unscaledTime >= _nextQuests) Errands();
        if (_struck.Count > 200) _struck.Clear();
    }

    // ---- what they hold against you

    static void Bounties()
    {
        var all = World.Services.Get<TemplatesProvider>();
        foreach (var f in All)
        {
            float now = 0f; bool never = false; foreach (var id in f.Owners) { var o = all.Get<CrimeOwnerTemplate>(id); if (o == null) continue; now += CrimeUtils.Bounty(o); never |= CrimeUtils.HasCommittedUnforgivableCrime(o); }
            f.Bounty = now; f.Unforgiven = never; float more = f.Was < 0f ? 0f : now - f.Was; f.Was = now; if (more < 1f) continue;
            f.Crimes++; Lose(f, Mathf.Clamp(more / 20f, 2f, 60f), "A crime against them");
        }
    }

    // ---- what you did for them

    static void Errands()
    {
        _nextQuests = Time.unscaledTime + 5f;
        if (_quests == null)
        {
            var found = new List<(Folk, TemplateReference, float)>(); var list = new Il2CppSystem.Collections.Generic.List<QuestTemplate>(World.Services.Get<TemplatesProvider>().GetAllOfType<QuestTemplate>(TemplateTypeFlag.All));
            for (int i = 0; i < list.Count; i++)
            {
                var q = list[i]; var id = q?.relatedFaction?.GUID; if (string.IsNullOrEmpty(id)) continue; var f = All.FirstOrDefault(x => x.Factions.Contains(id)); if (f == null || q.TypeOfQuest == QuestType.Achievement) continue;
                found.Add((f, new TemplateReference(q.GUID), q.TypeOfQuest == QuestType.Main ? 150f : q.TypeOfQuest == QuestType.Misc ? 40f : 75f));
            }
            _quests = found; _log.LogInfo($"{found.Count} quests belong to a faction: " + string.Join(", ", All.Select(f => $"{f.Name} {found.Count(x => x.Item1 == f)}")));
        }
        var memory = Memory.Cast<IMemory>(); var sum = new Dictionary<Folk, (int, float)>();
        foreach (var (f, q, worth) in _quests) if (QuestUtils.StateOfQuestWithId(memory, q) == QuestState.Completed) { sum.TryGetValue(f, out var s); sum[f] = (s.Item1 + 1, s.Item2 + worth); }
        foreach (var f in All)
        {
            sum.TryGetValue(f, out var s); if (s.Item1 == f.Done && s.Item2 == f.Quests) continue;
            if (_told++ < 40) _log.LogInfo($"{f.Name}: {s.Item1} quests done, {s.Item2:0} points"); f.Done = s.Item1; f.Quests = s.Item2;
        }
    }

    // ---- who you kill

    // Called for every hit that lands, right after the health is gone. The game may still save its victim (a boss between phases), so a death is only believed a moment later.
    internal static void Hit(Damage d)
    {
        if (!Live) return;
        Try(() =>
        {
            var hero = Hero.Current; var target = d.TargetPure; if (hero == null || target == null || target.Pointer == hero.Pointer) return; var dealer = d.DamageDealerPure; float now = Time.unscaledTime;
            if (dealer != null && dealer.Pointer == hero.Pointer) _struck[target.Pointer] = now; else if (dealer != null || !_struck.TryGetValue(target.Pointer, out var at) || now - at > 20f) return;      // burning and poison do not say who lit them
            if (target.Health == null || target.Health.ModifiedValue > 0f || _dying.Any(x => x.Npc.Pointer == target.Pointer)) return;
            var npc = target.TryCast<NpcElement>(); if (npc == null || npc.IsSummon) return; var side = npc.Faction; var factions = World.Services.Get<FactionService>(); if (side == null || factions == null) return;
            bool hostile = side.IsHostileTo(factions.Hero), duel = npc.TryGetElement<DuelistElement>() != null; var born = npc.Template?.Faction?.GUID; var kin = All.FirstOrDefault(f => f.Factions.Contains(born));
            float foe = !hostile || kin != null ? 0f : side.Is(factions.Bandits) ? Bandit : side.Is(factions.PreyAnimals) || side.Is(factions.HunterAnimals) || side.Is(factions.DomesticAnimals) ? 0f : Monster;
            if (foe > 0f || kin != null && !hostile && !duel) _dying.Add((npc, kin, !hostile, foe, now));
        });
    }

    static void Bury()
    {
        foreach (var x in _dying.ToArray())
        {
            bool dead = x.Npc.HasBeenDiscarded || !x.Npc.IsAlive; if (!dead && Time.unscaledTime - x.At < 2f) continue; _dying.Remove(x); _struck.Remove(x.Npc.Pointer); if (!dead) continue;
            if (x.Innocent && x.Kin != null) { x.Kin.Slain++; Lose(x.Kin, Murder, "You killed one of them"); continue; }
            int land = (int)Get("st.land") - 1; bool bandit = x.Foe >= Bandit; if (land >= 0 && land < All.Length) Gain(All[land], x.Foe, bandit); if (bandit) Gain(All[^1], 1f, true);
        }
    }

    static void Gain(Folk f, float points, bool bandit)
    {
        f.Foes++; if (f.Total >= Most) return; float good = f.Good; f.Good = good + points * (good >= Plenty ? .25f : 1f); Note(f, bandit ? "Bandits slain" : "Monsters slain", points * (good >= Plenty ? .25f : 1f));
    }

    static void Lose(Folk f, float points, string why) { points = Mathf.Min(points, f.Total - Least); if (points > 0f) f.Bad += points; Note(f, why, -points); }

    static void Note(Folk f, string what, float by)
    {
        if (_told++ < 40) _log.LogInfo($"{f.Name}: {what}, {by:+0.##;-0.##}, now {f.Total:0.##}"); f.Lately.Insert(0, $"{what}  {by:+0.##;-0.##;0}"); if (f.Lately.Count > 5) f.Lately.RemoveAt(5);
    }

    // ---- for the page

    internal static void Fresh() => Try(() => { if (Hero.Current != null && Time.unscaledTime >= _nextQuests - 4f) Errands(); });

    internal static string Picture(Folk f)
    {
        if (f.Land == null) return null;      // the game names an icon for these it does not have
        try { var r = World.Services.Get<TemplatesProvider>().Get<FactionTemplate>(f.Factions[0])?.iconReference; return r != null && r.IsSet ? IconStore.Request(r) : null; } catch (Exception e) { Windows.Warn("a faction icon", e); return null; }
    }

    internal static string About(Folk f)
    {
        float t = f.Total; int r = RankOf(t); var s = $"{Ranks[r].Name}, {t:0} points\n" + (r + 1 < Ranks.Length ? $"{Mathf.CeilToInt(Ranks[r + 1].From - t)} more to {Ranks[r + 1].Name}" : "They could not think more of you");
        s += $"\n\n<color=#7BD66B>Quests  +{f.Quests:0}\nFoes slain  +{f.Good:0}</color>\n<color=#F0605A>Crimes and killings  -{f.Bad:0}</color>";
        s += f.Land == null ? "\n\nBandits slain anywhere raise this. Killing villagers or travelers lowers it." : "\n\nTheir quests, and bandits and monsters slain in their land, raise this. Crimes against them and killing their people lower it.";
        if (f.Good >= Plenty) s += "\n\nThey have seen you fight. Slain foes count for a quarter now."; if (f.Lately.Count > 0) s += "\n\n<color=#8A857A>Lately\n" + string.Join("\n", f.Lately) + "</color>"; return s;
    }
}

internal static partial class Windows
{
    static bool _standing;

    static void DrawStanding()
    {
        _artLast = 0; Standing.Fresh(); if (!Standing.Live) { Label(new Rect(20, 200, ArtW - 40, 30), "Standing is off for this session", Dim, 17, TMPro.TextAlignmentOptions.Center); return; }
        const float row = 180; Color good = new(.88f, .66f, .18f), bad = new(.75f, .22f, .18f); int parts = Standing.Ranks.Length;
        for (int i = 0; i < Standing.All.Length; i++)
        {
            var f = Standing.All[i]; float points = f.Total; int rank = Standing.RankOf(points); var tint = rank > Standing.Middle ? Gold : rank < Standing.Middle ? Loss : Text;
            var cell = new Cell { Name = f.Name, IconId = Standing.Picture(f), Tint = Color.white, Details = () => Standing.About(f) }; var q = new Rect(20, 62 + i * row, ArtW - 40, row - 10); Pic(q, Art.Box, new Color(.8f, .8f, .8f), true);
            var face = new Rect(q.x + 14, q.y + 14, 60, 60); if (cell.IconId != null) PicOf(face, cell); else Pic(new Rect(face.x + 6, face.y + 6, 48, 48), Figure, new Color(.75f, .68f, .52f, .8f)).preserveAspect = true;
            Label(new Rect(q.x + 90, q.y + 12, 330, 32), f.Name, Text, 21, title: true); Label(new Rect(q.xMax - 220, q.y + 12, 200, 32), Standing.Ranks[rank].Name, tint, 21, TMPro.TextAlignmentOptions.Right, title: true);
            Label(new Rect(q.x + 90, q.y + 46, 330, 24), f.Unforgiven ? "They will never forgive what you did" : f.Bounty >= 1f ? $"Bounty on you: {f.Bounty:#,0}" : f.Land == null ? "They set no bounties" : "No bounty", f.Unforgiven || f.Bounty >= 1f ? Loss : Dim, 15);
            Label(new Rect(q.xMax - 270, q.y + 46, 250, 24), rank + 1 < parts ? $"{points:0} of {Standing.End(rank):0}" : $"{points:0}", Dim, 15, TMPro.TextAlignmentOptions.Right);

            // One stretch for each rank. It fills from the middle, gold to the right and red to the left.
            var bar = new Rect(q.x + 16, q.y + 88, q.width - 32, 14); Pic(bar, Art.Plain, new Color(0f, 0f, 0f, .6f)); float zero = Standing.Place(0f), at = Standing.Place(points), a = Mathf.Min(zero, at), b = Mathf.Max(zero, at);
            if (b > a) { var fill = new Rect(bar.x + a * bar.width, bar.y, (b - a) * bar.width, bar.height); Pic(fill, Art.Plain, at >= zero ? good : bad); Pic(new Rect(fill.x, fill.y, fill.width, fill.height * .4f), Art.Plain, new Color(1f, 1f, 1f, .18f)); }
            for (int k = 0; k < parts; k++)
            {
                float w = bar.width / parts, x = bar.x + k * w; if (k > 0) Pic(new Rect(x - 1, bar.y, 2, bar.height), Art.Plain, new Color(0f, 0f, 0f, .75f));
                Label(new Rect(x, bar.yMax + 3, w, 20), Standing.Ranks[k].Name, k == rank ? tint : new Color(.60f, .55f, .46f, .7f), 13, TMPro.TextAlignmentOptions.Center);
            }
            Pic(new Rect(bar.x + at * bar.width - 2, bar.y - 4, 4, bar.height + 8), Art.Plain, new Color(1f, .95f, .82f));
            var said = new List<string>(); if (f.Land != null) said.Add($"{f.Done} quests done"); said.Add($"{f.Foes:#,0} foes slain"); said.Add($"{f.Slain} of theirs killed"); if (f.Land != null) said.Add($"{f.Crimes} crimes"); float each = (q.width - 32) / said.Count;
            for (int k = 0; k < said.Count; k++) Label(new Rect(bar.x + k * each, q.yMax - 32, each, 22), said[k], Dim, 14, TMPro.TextAlignmentOptions.Center);
            AddHot(q, null, cell);
        }
        Label(new Rect(20, ArtH - 58, ArtW - 40, 24), "Hover to see what moved it", Dim, 14, TMPro.TextAlignmentOptions.Center);
    }
}

public class StandingBehaviour : MonoBehaviour
{
    public StandingBehaviour(IntPtr p) : base(p) { }
    void Update() => Standing.Tick();
}
