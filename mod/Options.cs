using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Settings.Gameplay;
using Awaken.TG.Main.Settings.Options;
using BepInEx.Configuration;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using PrefList = Il2CppSystem.Collections.Generic.List<Awaken.TG.Main.Settings.Options.PrefOption>;
using PrefSeq = Il2CppSystem.Collections.Generic.IEnumerable<Awaken.TG.Main.Settings.Options.PrefOption>;

namespace BlunderQOL;

// Puts the mod's settings in the game's own settings screen, on the Other tab under Credits.
// They are ordinary game options handed over together with the Credits button, so the game draws, undoes and resets them itself.
internal static partial class Options
{
    static PrefList _list; static IntPtr _credits; static int _errors;
    static readonly List<Row> Rows = new();
    static readonly HashSet<ConfigFile> Unsaved = new(); static float _saveAt;

    internal static void Install() =>
        new Harmony("blunderqol.options").Patch(AccessTools.PropertyGetter(typeof(ShowCreditsSetting), nameof(ShowCreditsSetting.Options)), postfix: new HarmonyMethod(typeof(Options), nameof(Extend)));

    static void Extend(ShowCreditsSetting __instance, ref PrefSeq __result)
    {
        if (_errors >= 3) return;
        try
        {
            var button = __instance._button;
            if (button == null) return;
            if (_list == null || _credits != button.Pointer)
            {
                Rows.Clear(); var list = new PrefList(); list.Add(button);
                foreach (var o in Build()) list.Add(o);
                _list = list; _credits = button.Pointer;
                Main.L.LogInfo($"Added {Rows.Count} settings to the Other tab");
            }
            __result = new PrefSeq(_list.Pointer);
        }
        catch (Exception e) { _errors++; Main.L.LogError("Could not add settings to the Other tab: " + e); }
    }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try
        {
            foreach (var r in Rows) r.Sync();
            if (Unsaved.Count == 0 || Time.unscaledTime < _saveAt) return;
            foreach (var f in Unsaved) f.Save();
            Unsaved.Clear();
        }
        catch (Exception e) { _errors++; Main.L.LogError(e); }
    }

    // ---------- the settings ----------

    static partial void Extra(List<Section> all);

    internal static List<Section> Sections()
    {
        var all = new List<Section>();
        if (Main.Travel)
            all.Add(new("travel", "Fast Travel", "Open the map and pick any fast travel point you have found, wherever you stand and whatever you carry.", false,
                Toggle("Fast Travel from Anywhere", FastTravel.Anywhere),
                Toggle("Fast Travel while Encumbered", FastTravel.Encumbered)));
        if (Main.Bags)
        {
            all.Add(new("windows", "Windows", "Your character, backpack and skills in small windows over the world.", false,
                Toggle("Character Window", Windows.CharacterOn),
                Toggle("Backpack in One Window", Windows.BagsOn),
                Toggle("Skills Window", Windows.SkillsOn),
                Toggle("Skills Window: Standing with Factions", Standing.On),
                Toggle("Windows: Pause while Open", Windows.Pause),
                Slider("Windows: Size", Windows.Size, .05f, "{0:0.00}"),
                Button("BlunderQOL_ResetWindows", "Put Windows Back Where They Were", Windows.ResetPlaces)));
            all.Add(new("sell", "Selling and Stash", "Tick the qualities and kinds you want gone, then sell or stash them all at once. Ammo always stays with you.", false,
                Toggle("Sell by Filter at Shops", Windows.SellOn),
                Toggle("Deposit by Filter at Your Stash", Windows.StashOn),
                Toggle("Crafting: Show How Many You Can Make", Stock.On)));
        }
        if (Main.Tracking)
            all.Add(new("hunt", "Hunter's Sense", "Creatures you spot keep a wisp of golden smoke over their head, even behind cover.", true,
                Toggle("Hunter's Sense", Track.On),
                Toggle("Hunter's Sense: Warn about Threats out of View", Track.Edges),
                Toggle("Hunter's Sense: Dots on the Minimap", Track.Dots),
                Toggle("Hunter's Sense: Keep Marks Up the Whole Time", Track.Always),
                Slider("Hunter's Sense: Spotting Range in Meters", Track.Range, 5f, "{0:0}"),
                Slider("Hunter's Sense: Seconds You Keep Track", Track.Memory, 1f, "{0:0}"),
                Slider("Hunter's Sense: How Strongly Marks Show", Track.Strength, .05f, "{0:0.00}"),
                Slider("Hunter's Sense: Mark Size", Track.Size, .05f, "{0:0.00}")));
        if (Main.Home)
            all.Add(new("house", "A House of Your Own", "A viking hearth to put down in your home, and fast travel into the home by its map icon.", true,
                Toggle("Viking Hearth and Travel Home", Decor.On)));
        if (Main.Drops)
            all.Add(new("loot", "Better Loot", "Unlooted bodies sparkle in the color of the best thing on them, and rare things on a loot table drop more often, and there is more gold to find. Shops stay as they are.", true,
                Toggle("Loot Sparkle over Bodies You Haven't Looted", LootSpark.On),
                Toggle("Loot Sparkle: Chests and Containers Too", LootSpark.Chests),
                Toggle("Loot Sparkle: Also When There Is Only Junk", LootSpark.Junk),
                Slider("Loot Sparkle: How Close, in Meters", LootSpark.Range, 1f, "{0:0}"),
                Slider("Loot Sparkle: How Strongly It Shows", LootSpark.Strength, .05f, "{0:0.00}"),
                Slider("Loot Sparkle: Size", LootSpark.Size, .1f, "{0:0.0}"),
                Toggle("Rare Drops More Often", Loot.On),
                Slider("Rare Drops: How Much More Often, in Percent", Loot.More, 5f, "{0:0}"),
                Toggle("More Gold in Loot", Loot.Gold),
                Slider("More Gold: How Much More, in Percent", Loot.MoreGold, 5f, "{0:0}")));
        if (Main.Gather)
            all.Add(new("gather", "Mining and Woodcutting", "Two skills that rise as you gather, each with its own perks. Hover over them in the Skills window to see what is next.", true,
                Toggle("Mining and Woodcutting Skills", Gathering.On),
                Toggle("Mining: Show Nearby Veins on the Minimap from Level 25", Gathering.Sense),
                Slider("Mining and Woodcutting: Learning Speed", Gathering.Speed, .25f, "{0:0.00}")));
        if (Main.Bow)
            all.Add(new("bow", "Bow Ring", "A thin ring fills around your crosshair as you draw. When it turns gold, let go.", true,
                Toggle("Bow Ring", BowRing.On),
                Slider("Bow Ring: Size", BowRing.Size, .05f, "{0:0.00}"),
                Slider("Bow Ring: How Strongly It Shows", BowRing.Strength, .05f, "{0:0.00}")));
        if (Main.Tasks)
            all.Add(new("quests", "Quests and Wisp", "Your quests on the right of the screen, and a will-o'-wisp to lead you there.", false,
                Toggle("Quest List", Quests.On),
                Toggle("Quest List: Group by Region", Quests.ByRegion),
                Slider("Quest List: Quests per Group While Playing", Quests.Most),
                Slider("Quest List: Size", Quests.Size, .05f, "{0:0.00}"),
                Slider("Quest List: How Strongly It Shows", Quests.Strength, .05f, "{0:0.00}"),
                Toggle("Map: Show Hidden Quest Markers (Spoilers)", HiddenMarks.On),
                Toggle("Will-o'-Wisp Leads to Your Quest", Guide.On),
                Slider("Will-o'-Wisp: Meters Ahead of You", Guide.Lead, 1f, "{0:0}"),
                Slider("Will-o'-Wisp: How Strongly It Shows", Guide.Strength, .05f, "{0:0.00}")));
        if (Main.Face)
            all.Add(new("portrait", "Live Portrait", "Your character, filmed live beside your health.", true,
                Toggle("Live Portrait", Portrait.On),
                Slider("Live Portrait: Size", Portrait.Size, .05f, "{0:0.00}"),
                Slider("Live Portrait: Frames per Second", Portrait.Rate, 5f, "{0:0}")));
        if (Main.XP)
            all.Add(new("xp", "XP Bar", "Experience rises as a soul and feeds the line under your stamina.", true,
                Toggle("XP Bar", XPBar.On),
                Toggle("XP Bar: Beside the Portrait, under Stamina", XPBar.Beside),
                Toggle("XP Bar: Souls Fly Up to It", XPBar.Souls),
                Toggle("XP Bar: Purple Skill Bar under It", XPBar.SkillOn),
                Slider("XP Bar: Seconds the Skill Bar Stays", XPBar.SkillStay, 1f, "{0:0}"),
                Slider("XP Bar: Size", XPBar.Size, .05f, "{0:0.00}"),
                Slider("XP Bar: Distance from Top", XPBar.Top, 1f, "{0:0}"),
                Button("BlunderQOL_XPDemo", "XP Bar: Show the Animation when You Close This", XPBar.Demo)));
        if (Main.Clock)
            all.Add(new("clock", "Minimap and Clock", "The land around you, with the sun and moon on its rim.", true,
                Toggle("Minimap and Clock", AvalonClock.Plugin.Visible, Clock),
                Toggle("Minimap", AvalonClock.Minimap.On, Clock),
                Slider("Minimap: Size", AvalonClock.Minimap.Size, .01f, "{0:0.00}", Clock),
                Slider("Minimap: Meters Shown Around You", AvalonClock.Minimap.Meters, 5f, "{0:0}", Clock),
                Toggle("Minimap: Draw Caves and Dungeons", AvalonClock.Minimap.Caves, Clock),
                Toggle("Minimap: Icons", AvalonClock.Minimap.Icons, Clock),
                Choice("Clock: When to Show", AvalonClock.Plugin.Mode, Clock, "Always", "Exploring Only", "With Compass", "On Key Press"),
                Choice("Clock: Position", AvalonClock.Plugin.Position, Clock, "Top Left", "Top Center", "Top Right", "Bottom Left", "Bottom Center", "Bottom Right", "Custom (Ctrl+F7)"),
                Slider("Clock: Size without Minimap", AvalonClock.Plugin.Scale, .01f, "{0:0.00}", Clock),
                Slider("Clock: Opacity", AvalonClock.Plugin.Opacity, .05f, "{0:0.00}", Clock),
                Toggle("Clock: Show Time", AvalonClock.Plugin.ShowTime, Clock),
                Toggle("Clock: 24-Hour Time", AvalonClock.Plugin.Use24h, Clock),
                Toggle("Clock: Wyrdnight Glow", AvalonClock.Plugin.Glow, Clock),
                Slider("Clock: Warning Hours", AvalonClock.Plugin.WarnHours, .25f, "{0:0.00}", Clock)));
        if (Main.Text)
            all.Add(new("combat", "Combat Text", "Damage numbers over your foes, with the mark of whatever dealt them.", true,
                Toggle("Combat Text", AvalonCombatText.Plugin.Enabled),
                Slider("Combat Text: Size", AvalonCombatText.Plugin.Size, 1f, "{0:0}"),
                Slider("Combat Text: Opacity", AvalonCombatText.Plugin.Opacity, .05f, "{0:0.00}"),
                Slider("Combat Text: Animation Speed", AvalonCombatText.Plugin.Speed, .05f, "{0:0.00}"),
                Toggle("Combat Text: Ability Icons", AvalonCombatText.Plugin.Icons),
                Toggle("Combat Text: Damage over Time", AvalonCombatText.Plugin.Dots),
                Slider("Combat Text: Seconds per Tick", AvalonCombatText.Plugin.Tick, .25f, "{0:0.00}"),
                Toggle("Combat Text: Bigger Criticals", AvalonCombatText.Plugin.BigCrits),
                Toggle("Combat Text: Overkill on Killing Blows", AvalonCombatText.Plugin.Overkill),
                Toggle("Combat Text: Damage You Take", AvalonCombatText.Plugin.Personal),
                Toggle("Combat Text: Others' Damage", AvalonCombatText.Plugin.Others),
                Choice("Combat Text: Numbers", AvalonCombatText.Plugin.Style, null, "126307", "126,307", "126k"),
                Button("BlunderQOL_CombatTextMenu", "More Combat Text Settings", (() => AvalonCombatText.Hooks.Safely(() => { if (!AvalonCombatText.Menu.IsOpen) AvalonCombatText.Menu.Open(); })))));
        var keys = new Section("keys", "Keybinds", "Click a key, then press the new one. Backspace leaves it without a key, Esc keeps the old one.", false);
        if (Main.Bags) keys.Items.AddRange(new[] { Key("Character", Windows.CharacterKey), Key("Backpack", Windows.BagsKey), Key("Skills", Windows.SkillsKey), Key("Sell by Filter, at a Shop", Windows.SellKey) });
        if (Main.Home) keys.Items.Add(Key("Buy the Abandoned House, at Its Door", House.Key));
        if (Main.Tasks) keys.Items.Add(Key("Cursor for the Quest List", Quests.Key));
        if (Main.Clock) keys.Items.Add(Key("Minimap and Clock", AvalonClock.Plugin.Key, Clock));
        if (Main.Text) keys.Items.Add(Key("All Combat Text Settings", AvalonCombatText.Plugin.MenuKey));
        if (keys.Items.Count > 0) all.Add(keys);
        Extra(all); return all;
    }

    static IEnumerable<PrefOption> Build()
    {
        yield return new LinkOption("BlunderQOL", (Action)(() => Application.OpenURL("https://blundercats.up.railway.app")));
        foreach (var s in Sections())
        {
            var made = s.Items.Where(o => o.Kind != Kind.Key).Select(Make).ToArray(); if (made.Length == 0) continue;
            if (s.Main && made.Length > 1) yield return new DependentOption(made[0], new Il2CppReferenceArray<PrefOption>(made[1..])); else foreach (var o in made) yield return o;
        }
    }

    static void Clock() => AvalonClock.ClockBehaviour.Changed = true;

    static string Id(ConfigEntryBase e) => "BlunderQOL_" + System.IO.Path.GetFileNameWithoutExtension(e.ConfigFile.ConfigFilePath) + "_" + e.Definition.Key;

    static Opt Toggle(string name, ConfigEntry<bool> e, Action after = null) => new() { Kind = Kind.Toggle, Name = name, Id = Id(e), Entry = e, After = after };
    static Opt Key(string name, ConfigEntry<int> e, Action after = null) => new() { Kind = Kind.Key, Name = name, Id = Id(e), Entry = e, After = after };
    static Opt Button(string id, string name, Action press) => new() { Kind = Kind.Button, Name = name, Id = id, Press = press };
    static Opt Choice<T>(string name, ConfigEntry<T> e, Action after, params string[] names) where T : struct, Enum => new() { Kind = Kind.Choice, Name = name, Id = Id(e), Entry = e, After = after, Names = names };
    static Opt Slider(string name, ConfigEntry<float> e, float step, string format, Action after = null)
    {
        var r = (AcceptableValueRange<float>)e.Description.AcceptableValues; return new() { Kind = Kind.Slider, Name = name, Id = Id(e), Entry = e, After = after, Step = step, Format = format, Min = r.MinValue, Max = r.MaxValue };
    }
    static Opt Slider(string name, ConfigEntry<int> e)
    {
        var r = (AcceptableValueRange<int>)e.Description.AcceptableValues; return new() { Kind = Kind.Slider, Name = name, Id = Id(e), Entry = e, Min = r.MinValue, Max = r.MaxValue };
    }

    // ---------- the same settings as the game's own options ----------

    static PrefOption Make(Opt o)
    {
        if (o.Kind == Kind.Button) return new ButtonOption(o.Id, o.Name, o.Press);
        if (o.Kind == Kind.Toggle)
        {
            var t = new ToggleOption(o.Id, o.Name, o.Entry.DefaultValue is true, false);
            Rows.Add(new Row(o, () => t.Enabled, v => { t._value = (bool)v; t._inGameValue = (bool)v; }, v => v)); return t;
        }
        if (o.Kind == Kind.Slider)
        {
            bool whole = o.Entry.SettingType == typeof(int);
            var s = new SliderOption(o.Id, o.Name, o.Min, o.Max, whole, o.Format, Convert.ToSingle(o.Entry.DefaultValue), false, new Il2CppSystem.Nullable<float>(o.Step));
            Rows.Add(new Row(o, () => whole ? Mathf.RoundToInt(s.Value) : (object)s.Value, v => { s._value = Convert.ToSingle(v); s._inGameValue = Convert.ToSingle(v); }, v => whole ? v : Mathf.Clamp(Mathf.Round((float)v / o.Step) * o.Step, o.Min, o.Max))); return s;
        }
        var values = Enum.GetValues(o.Entry.SettingType).Cast<object>().ToArray(); int def = Array.IndexOf(values, o.Entry.DefaultValue);
        var picks = o.Names.Select((n, i) => new ToggleOption(o.Id + "_" + values[i], n, i == def, false)).ToArray();
        var c = new EnumArrowsOption(o.Id, o.Name, picks[def], false, new Il2CppReferenceArray<ToggleOption>(picks));
        Rows.Add(new Row(o, () => values[Mathf.Clamp(c.OptionInt, 0, values.Length - 1)], v =>
        {
            int n = Array.IndexOf(values, v);
            for (int i = 0; i < picks.Length; i++) { picks[i]._value = i == n; picks[i]._inGameValue = i == n; }
            c._option = picks[n]; c._inGameValue = picks[n];
        }, v => v));
        return c;
    }

    // ---------- keeping the two in step ----------

    // The game's option follows the settings file, and passes on what the player changes.
    class Row
    {
        readonly Opt _opt; readonly Func<object> _read; readonly Action<object> _write; readonly Func<object, object> _tidy; object _option, _config;

        internal Row(Opt o, Func<object> read, Action<object> write, Func<object, object> tidy) { _opt = o; _read = read; _write = write; _tidy = tidy; Show(); }

        void Show() { _config = _opt.Entry.BoxedValue; _write(_config); _option = _read(); }

        internal void Sync()
        {
            var now = _read();
            if (!now.Equals(_option)) { _option = now; _opt.Put(_tidy(now), false); _config = _opt.Entry.BoxedValue; Unsaved.Add(_opt.Entry.ConfigFile); _saveAt = Time.unscaledTime + .5f; }
            else if (!_opt.Entry.BoxedValue.Equals(_config)) Show();     // changed with a key, on a page of the mod or in the file
        }
    }
}

public class OptionsBehaviour : MonoBehaviour
{
    public OptionsBehaviour(IntPtr p) : base(p) { }
    void Update() => Options.Tick();
}
