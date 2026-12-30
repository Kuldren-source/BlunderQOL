using System;
using System.Collections.Generic;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.CharacterSheet.Map.Markers;
using Awaken.TG.Main.Stories.Quests;
using Awaken.TG.Main.Stories.Quests.Objectives;
using Awaken.TG.MVC;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace BlunderQOL;

// Some quests are set to have no map markers, and some steps keep theirs back until the story gets there. With this on, a step you are on is marked whenever the game knows a place for it.
// The game's own switches are flipped only while it puts up its markers and are put back at once, so quests, compass and save stay as they are.
internal static unsafe class HiddenMarks
{
    internal static ConfigEntry<bool> On;
    class State { internal Quest Quest; internal bool Template; internal readonly List<IntPtr> Flags = new(); }
    static ManualLogSource _log; static bool _hooked, _was; static int _errors, _told, _at = -1, _size; static float _next, _settle; static IntPtr _hero;

    internal static void Load(ConfigFile c, ManualLogSource l) { _log = l; On = c.Bind("Map", "ShowHiddenQuestMarkers", false, "Mark quest steps on the map even when the game keeps their marker hidden. Can spoil things."); }

    internal static void Tick()
    {
        if (_errors >= 5 || Time.unscaledTime < _next) return; _next = Time.unscaledTime + .5f;
        try
        {
            var hero = Hero.Current; if (hero == null || hero.HasBeenDiscarded) { _hero = IntPtr.Zero; return; }
            if (hero.Pointer != _hero) { _hero = hero.Pointer; _was = false; _settle = Time.unscaledTime + 5f; }      // another save was loaded
            if (Time.unscaledTime < _settle || On.Value == _was) return;
            if (!_hooked) { _hooked = true; Sizes(); new Harmony("blunderqol.hiddenmarks").Patch(AccessTools.Method(typeof(Objective), nameof(Objective.UpdateMapMarkers)), prefix: new HarmonyMethod(typeof(HiddenMarks), nameof(Before)), finalizer: new HarmonyMethod(typeof(HiddenMarks), nameof(After))); }
            _was = On.Value; Again();
        }
        catch (Exception e) { Oops(e); }
    }

    static void Oops(Exception e) { _errors++; _log.LogError(e); }

    static void Sizes()
    {
        var k = Il2CppClassPointerStore<Objective.MarkerData>.NativeClassPtr; var f = IL2CPP.GetIl2CppField(k, "<IsMarkerRelatedToStory>k__BackingField"); if (f == IntPtr.Zero) throw new Exception("marker data looks different in this version");
        uint align = 0; _at = (int)IL2CPP.il2cpp_field_get_offset(f) - 2 * IntPtr.Size; _size = IL2CPP.il2cpp_class_value_size(k, ref align); if (_at < 0 || _size <= _at || _size > 256) throw new Exception($"marker data of size {_size} with the switch at {_at}");
    }

    // Take down the markers of every step you are on and let the game put them up again, with or without the hidden ones.
    static void Again()
    {
        int steps = 0, before = 0, after = 0;
        foreach (var q in World.All<Quest>().ToArraySlow())
        {
            if (q == null || q.HasBeenDiscarded || q.State != QuestState.Active) continue;
            foreach (var o in q.Objectives.ToArraySlow())
            {
                if (o == null || o.HasBeenDiscarded || o.State != ObjectiveState.Active) continue; steps++;
                foreach (var m in o.Elements<PointMapMarker>().ToArraySlow()) { before++; m.Discard(); } foreach (var m in o.Elements<QuestAreaMapMarker>().ToArraySlow()) { before++; m.Discard(); }
                o.UpdateMapMarkers(); foreach (var m in o.Elements<PointMapMarker>().ToArraySlow()) { after++; if (!m.IsNotSaved) m.MarkedNotSaved = true; } after += o.Elements<QuestAreaMapMarker>().ToArraySlow().Length;
            }
        }
        _log.LogInfo($"Hidden quest markers {(On.Value ? "shown" : "hidden")}: {steps} steps, {before} markers before, {after} now");
    }

    static void Before(Objective __instance, out State __state)
    {
        __state = null; if (!On.Value || _errors >= 5 || _at < 0) return;
        try
        {
            var q = __instance.ParentModel; if (q == null || q.HasBeenDiscarded || __instance.IsAchievement || !q.VisibleInQuestLog || q.State != QuestState.Active || __instance.State != ObjectiveState.Active) return;
            var all = __instance.MarkersData; if (all == null || all.Length == 0) return; bool any = false; for (int i = 0; i < all.Length && !any; i++) any = all[i].HasSetupMarker; if (!any) return;
            var s = new State { Quest = q }; __state = s; byte* first = (byte*)all.Pointer + 4 * IntPtr.Size;
            for (int i = 0; i < all.Length; i++) { var p = first + i * _size + _at; if (*p == 0) continue; if (!all[i].HasSetupMarker) continue; *p = 0; s.Flags.Add((IntPtr)p); }
            var t = q.Template; if (t != null && !t.showQuestMarkers) { t.showQuestMarkers = true; s.Template = true; }
            if (_told < 25 && (s.Template || s.Flags.Count > 0)) { _told++; _log.LogInfo($"Hidden marker: {q.DisplayName}, {(s.Template ? "a quest without markers" : "waits for the story")}, {all.Length} places"); }
        }
        catch (Exception e) { Oops(e); }
    }

    static void After(State __state)
    {
        if (__state == null) return; foreach (var p in __state.Flags) *(byte*)p = 1;
        try { if (__state.Template) __state.Quest.Template.showQuestMarkers = false; } catch (Exception e) { Oops(e); }
    }
}
