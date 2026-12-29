using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace BlunderQOL;

internal enum Kind { Toggle, Slider, Choice, Button, Key }

// One setting, described once and shown both on the BlunderQOL page and in the game's Other tab. The mod's own settings file is the store.
internal class Opt
{
    internal Kind Kind; internal string Name, Id, Format = "{0:0}"; internal ConfigEntryBase Entry; internal float Step = 1f, Min, Max; internal string[] Names; internal Action After, Press;

    // On the page the section's title already says what "Minimap: Size" belongs to.
    internal string Short { get { int i = Name.IndexOf(": ", StringComparison.Ordinal); return i < 0 ? Name : Name[(i + 2)..]; } }

    internal bool On => Entry.BoxedValue is true;
    internal float Number => Convert.ToSingle(Entry.BoxedValue, CultureInfo.InvariantCulture);
    internal int Vk => Entry.BoxedValue is int i ? i : 0;
    internal int Index => Array.IndexOf(Enum.GetValues(Entry.SettingType), Entry.BoxedValue);
    internal string Shown => Kind switch { Kind.Toggle => On ? "On" : "Off", Kind.Slider => string.Format(CultureInfo.InvariantCulture, Format, Number), Kind.Choice => Names[Mathf.Clamp(Index, 0, Names.Length - 1)], _ => "" };

    internal void Put(object v, bool save = true)
    {
        var f = Entry.ConfigFile; bool was = f.SaveOnConfigSet; f.SaveOnConfigSet = save; try { Entry.BoxedValue = v; } finally { f.SaveOnConfigSet = was; }
        After?.Invoke();
    }
    internal void Slide(float v, bool save) { v = Mathf.Clamp(Mathf.Round(v / Step) * Step, Min, Max); Put(Entry.SettingType == typeof(int) ? Mathf.RoundToInt(v) : (object)v, save); }
    internal void Turn(int by) { var all = Enum.GetValues(Entry.SettingType); Put(all.GetValue((Index + by + all.Length) % all.Length)); }
    internal void Reset() { if (Entry != null) Put(Entry.DefaultValue); }
}

internal class Section
{
    internal string Icon, Title, About; internal bool Main; internal List<Opt> Items;      // Main: the first setting switches all the others
    internal Section(string icon, string title, string about, bool main, params Opt[] items) { Icon = icon; Title = title; About = about; Main = main; Items = items.ToList(); }
}
