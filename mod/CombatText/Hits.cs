using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Awaken.TG.Assets;
using Awaken.TG.Main.AI.Fights.Projectiles;
using Awaken.TG.Main.Character;
using Awaken.TG.Main.Fights.DamageInfo;
using Awaken.TG.Main.Fights.NPCs;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.Items;
using Awaken.TG.Main.Heroes.Statuses;
using Awaken.TG.Main.Heroes.Statuses.Attachments;
using Awaken.TG.Main.Skills;
using Awaken.TG.Main.Skills.Passives;
using Awaken.TG.Main.Templates;
using Awaken.TG.MVC;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace AvalonCombatText;

internal enum Kind { Weapon, Ability, Dot, Avoided }
internal enum Element { Physical, Magic, Fire, Cold, Poison, Electric, Wet, Wyrd, Bleed, Pure }

// Where a number floats: over a head, over a spot, or (for damage the player takes) at a fixed place on screen.
internal class Anchor
{
    internal Transform Head; internal Vector3 Last; internal bool OnScreen; internal string Name;
    internal Vector3 Point { get { if (Head != null) Last = Head.position + Vector3.up * .35f; return Last; } }
}

internal class Source { internal string Name, IconId; internal Element Element; internal bool Ability; }

// Turns damage reported by the game into numbers on screen.
internal static class Hits
{
    class Running { internal Damage Damage; internal PassiveDamageOverTime Dot; internal Anchor At; internal Source From; internal float Sum, Over, Start, Last; internal bool Self; }

    static readonly Dictionary<(IntPtr, IntPtr), Running> _running = new();
    static readonly List<(IntPtr, IntPtr)> _done = new();
    static float _average;
    internal static readonly List<string> SeenAbilities = new(), SeenEnemies = new();

    internal static void Landed(Damage d, float amount, bool crit, PassiveDamageOverTime dot)
    {
        if (!Plugin.Enabled.Value) return;
        var target = d.TargetPure; var hero = Hero.Current;
        if (target == null || hero == null) return;
        bool self = target.Pointer == hero.Pointer;
        if (self ? !Plugin.Personal.Value && !Plugin.PersonalOnly.Value : Plugin.PersonalOnly.Value) return;
        var dealer = d.DamageDealerPure;
        bool isDot = dot != null || d.IsDamageOverTime;
        // Status effects do not always say who caused them; those are shown.
        if (!self && !Plugin.Others.Value && (dealer == null ? !isDot && d.Type != DamageType.Status : dealer.Pointer != hero.Pointer)) return;

        // The game reports only the health a hit took away, so a killing blow looks small. The hit itself still knows its full strength.
        // Only when the target is out of health: a boss that stops at a phase also loses less than the hit was worth.
        float over = Plugin.Overkill.Value && target.Health != null && target.Health.ModifiedValue <= 0f ? Mathf.Max(0f, d.Amount - amount) : 0f;
        if (isDot)
        {
            if (!Plugin.Dots.Value) return;
            var skill = dot == null ? d.Skill : null;
            var key = (target.Pointer, dot != null ? dot.Pointer : skill != null ? skill.Pointer : d.Item != null ? d.Item.Pointer : IntPtr.Zero);
            if (!_running.TryGetValue(key, out var r))
                _running[key] = r = new Running { Damage = d, Dot = dot, At = AnchorFor(d, target, self), From = SourceOf(d, dot), Start = Time.time, Self = self };
            r.Sum += amount; r.Over += over; r.Last = Time.time;
            return;
        }
        var from = SourceOf(d, null);
        amount += over; var text = WithOver(amount, over);
        float scale = 1f;
        if (crit) { if (Plugin.BigCrits.Value) scale = Plugin.CritScale.Value; }
        else
        {
            if (Plugin.SmallHits.Value && _average > 0f && amount < _average * .5f) scale = .75f;
            _average = _average <= 0f ? amount : Mathf.Lerp(_average, amount, .1f);
        }
        Send(text, from.Ability ? Kind.Ability : Kind.Weapon, crit, self, scale, AnchorFor(d, target, self), from);
    }

    static string WithOver(float total, float over) => Format(total) + (over >= .5f ? $" <size={Mathf.RoundToInt(Plugin.Size.Value * .62f)}>({Format(over)} overkill)</size>" : "");

    internal static void Avoided(Damage d, string text)
    {
        if (!Plugin.Enabled.Value) return;
        var target = d.TargetPure; var hero = Hero.Current; if (target == null || hero == null) return;
        bool self = target.Pointer == hero.Pointer; var dealer = d.DamageDealerPure;
        if (self ? !Plugin.Personal.Value && !Plugin.PersonalOnly.Value : Plugin.PersonalOnly.Value || dealer == null || dealer.Pointer != hero.Pointer) return;
        Send(text, Kind.Avoided, false, self, .85f, AnchorFor(d, target, self), SourceOf(d, null));
    }

    // Damage over time arrives in slices, often one per frame. Slices close together are summed and shown once per tick;
    // one that arrives on its own is already a whole tick and is shown almost at once.
    internal static void Update()
    {
        if (_running.Count == 0) return;
        float now = Time.time;
        foreach (var kv in _running)
        {
            var r = kv.Value; bool ended = now - r.Last > .15f;
            if (!ended && now - r.Start < Plugin.Tick.Value) continue;
            if (r.Sum >= .5f) { Send(WithOver(r.Sum + r.Over, r.Over), Kind.Dot, false, r.Self, .85f, r.At, r.From); r.Sum = r.Over = 0f; }
            r.Start = now;
            if (ended) _done.Add(kv.Key);
        }
        foreach (var k in _done) _running.Remove(k);
        _done.Clear();
    }

    static void Send(string text, Kind kind, bool crit, bool self, float scale, Anchor at, Source from)
    {
        Note(SeenAbilities, from.Name); if (!self) Note(SeenEnemies, at.Name);
        if (Plugin.LogHits.Value) Plugin.L.LogInfo($"{text} {kind}{(crit ? " crit" : "")} {from.Element} by '{from.Name}' (icon {from.IconId ?? "none"}) on '{at.Name}'");
        if (Plugin.Filters.Value && (Has(Plugin.HiddenAbilities.Value, from.Name) || !self && Has(Plugin.HiddenEnemies.Value, at.Name))) return;
        Numbers.Spawn(text, MotionFor(kind, crit), crit, self, scale, at, from, kind == Kind.Avoided);
    }

    internal static Motion MotionFor(Kind k, bool crit) => k switch
    {
        Kind.Dot => Plugin.Dot.Value, Kind.Avoided => Plugin.Avoided.Value,
        Kind.Ability => crit ? Plugin.AbilityCrit.Value : Plugin.Ability.Value,
        _ => crit ? Plugin.WeaponCrit.Value : Plugin.Weapon.Value
    };

    static void Note(List<string> seen, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || seen.Contains(name)) return;
        seen.Insert(0, name); if (seen.Count > 60) seen.RemoveAt(60);
    }

    internal static bool Has(string list, string name) => !string.IsNullOrEmpty(list) && !string.IsNullOrEmpty(name) && list.Split(';').Any(x => x.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));

    static Anchor AnchorFor(Damage d, IAlive target, bool self)
    {
        if (self) return new Anchor { OnScreen = true, Name = "You" };
        var npc = target.TryCast<NpcElement>();
        if (npc != null)
        {
            var head = npc.Head; if (head == null) head = npc.ParentTransform;
            return new Anchor { Head = head, Name = Clean(npc.Name), Last = head != null ? head.position : npc.Coords };
        }
        return new Anchor { Last = d.Position, Name = "" };
    }

    static bool _warned;

    // Names and icons are extras: if the game changes and they fail, the number itself must still show.
    static Source SourceOf(Damage d, PassiveDamageOverTime dot)
    {
        try { return Lookup(d, dot); }
        catch (Exception e)
        {
            if (!_warned) { _warned = true; Plugin.L.LogWarning("Could not read what caused a hit: " + e); }
            return new Source { Name = "", Ability = d.Type == DamageType.MagicalHitSource };
        }
    }

    static Source Lookup(Damage d, PassiveDamageOverTime dot)
    {
        Skill skill = null;
        if (dot != null) { var p = dot.GenericParentModel; skill = p == null ? null : p.TryCast<Skill>(); }
        if (skill == null) skill = d.Skill;
        var s = new Source { Element = ElementOf(d) };
        ShareableSpriteReference icon = null; var item = d.Item;
        // For a shot, what hit is the arrow or thrown weapon. The game reports the bow as the item.
        if (Shot(d, out var shotName, out var shotIcon)) { s.Name = Clean(shotName); s.IconId = IconStore.Request(shotIcon); return s; }
        if (skill != null)
        {
            s.Ability = true;
            var parent = skill.GenericParentModel; var status = parent == null ? null : parent.TryCast<Status>();
            s.Name = status != null ? status.DisplayName : skill.DisplayName;
            icon = status != null ? status.Icon : skill.Icon;
            if (item == null) item = skill.SourceItem;
        }
        else s.Ability = d.Type == DamageType.MagicalHitSource || d.Type == DamageType.Status;
        if (item != null)
        {
            if (string.IsNullOrWhiteSpace(s.Name)) s.Name = item.DisplayName;
            if (icon == null || !icon.IsSet) icon = item.Icon;
        }
        if (string.IsNullOrWhiteSpace(s.Name)) s.Name = d.Type == DamageType.Status ? s.Element.ToString() : d.Type.ToString();
        s.Name = Clean(s.Name);
        // Bleeding, burning and poison that do not say which effect they came from use the game's icon for that effect.
        bool effect = d.StatusDamageType != StatusDamageType.Default || dot != null || d.Type == DamageType.Status;
        if (effect && (icon == null || !icon.IsSet || skill == null)) icon = Effects.IconFor(d.StatusDamageType, s.Element) ?? icon;
        if (icon != null && icon.IsSet) s.IconId = IconStore.Request(icon);
        return s;
    }

    static bool Shot(Damage d, out string name, out ShareableSpriteReference icon)
    {
        name = null; icon = null;
        var p = d.Projectile; var shot = p == null ? null : p.TryCast<DamageDealingProjectile>();
        if (shot == null) return false;
        var item = shot.SourceProjectile; var kind = item != null ? item.Template : null;
        if (kind == null) kind = shot.ItemTemplate;       // the arrow has already left the bag
        if (kind == null || !kind.IsArrow && !kind.IsThrowable) return false;
        name = item != null ? item.DisplayName : kind.ItemName; icon = kind.iconReference;
        return icon != null && icon.IsSet;
    }

    static string Clean(string s) => string.IsNullOrEmpty(s) ? "" : System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>", "").Replace(";", ",").Trim();

    static unsafe Element ElementOf(Damage d)
    {
        switch (d.StatusDamageType)
        {
            case StatusDamageType.Burn: return Element.Fire;
            case StatusDamageType.Poison: return Element.Poison;
            case StatusDamageType.Bleed: return Element.Bleed;
        }
        // The largest part of the damage decides. Read as raw memory because the list holds structs; every value is checked before use.
        int best = -1, type = -1; var list = d.SubTypes;
        if (list != null)
        {
            byte* p = (byte*)list.Pointer; int n = *(int*)(p + 0x10); byte* items = *(byte**)(p + 0x18);
            if (items != null && n > 0 && n <= 16 && n <= *(long*)(items + 0x18))
                for (int i = 0; i < n; i++) { int* e = (int*)(items + 0x20 + i * 0x14); if (e[0] >= 0 && e[0] <= 25 && e[1] > best) { best = e[1]; type = e[0]; } }
        }
        return type switch
        {
            1 => Element.Pure, 2 => Element.Wyrd, 21 => Element.Fire, 22 => Element.Cold, 23 => Element.Poison, 24 => Element.Electric, 25 => Element.Wet, 20 => Element.Magic,
            _ => d.Type == DamageType.MagicalHitSource ? Element.Magic : Element.Physical
        };
    }

    internal static string Format(float v)
    {
        long n = (long)Mathf.Max(1f, Mathf.Round(v)); var c = CultureInfo.InvariantCulture;
        if (Plugin.Style.Value == NumberStyle.Full) return n.ToString(c);
        if (Plugin.Style.Value == NumberStyle.Commas) return n.ToString("N0", c);
        if (n >= 1000000) return (Math.Floor(n / 100000.0) / 10).ToString("0.#", c) + "M";
        if (n >= 10000) return (n / 1000).ToString(c) + "k";
        return n >= 1000 ? (Math.Floor(n / 100.0) / 10).ToString("0.#", c) + "k" : n.ToString(c);
    }
}

// The game's own lists of items, status effects and so on.
internal static class Templates
{
    internal static List<T> All<T>() where T : Il2CppSystem.Object
    {
        var found = new List<T>(); var services = World.Services; var provider = services == null ? null : services.Get<TemplatesProvider>();
        if (provider == null || !provider.AllLoaded) return found;
        var list = new Il2CppSystem.Collections.Generic.List<ITemplate>(provider.GetAllOfType(Il2CppType.Of<T>(), TemplateTypeFlag.All));
        for (int i = 0; i < list.Count; i++) { var t = list[i]?.TryCast<T>(); if (t != null) found.Add(t); }
        return found;
    }
}

// The game's own icons for bleeding, burning and poison, found among its status effects.
internal static class Effects
{
    static readonly Dictionary<string, ShareableSpriteReference> _icons = new(); static float _next;

    internal static ShareableSpriteReference IconFor(StatusDamageType type, Element e)
    {
        var name = type == StatusDamageType.Bleed || e == Element.Bleed ? "Bleed" : type == StatusDamageType.Burn || e == Element.Fire ? "Burn" : type == StatusDamageType.Poison || e == Element.Poison ? "Poison" : null;
        if (name == null) return null;
        if (_icons.Count == 0 && Time.unscaledTime >= _next) { _next = Time.unscaledTime + 20f; Find(); }
        return _icons.TryGetValue(name, out var i) ? i : null;
    }

    static void Find()
    {
        // Several effects build up as bleeding, salted wounds for one, so the plainest one with the effect's own name is used.
        var all = Templates.All<StatusTemplate>().Where(t => t.iconReference != null && t.iconReference.IsSet).ToList();
        foreach (var name in new[] { "Bleed", "Burn", "Poison" })
        {
            var t = all.Where(x => x.name.Contains(name, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.IsPositive).ThenBy(x => x.GetComponent<BuildupAttachment>() == null).ThenBy(x => x.name.Length).FirstOrDefault();
            if (t != null) { _icons[name] = t.iconReference; Plugin.L.LogInfo($"{name} icon comes from {t.name}"); }
        }
    }
}
