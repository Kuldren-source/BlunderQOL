using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Assets;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.CharacterSheet;
using Awaken.TG.Main.Crafting.Fireplace;
using Awaken.TG.Main.Heroes.CharacterSheet.Map;
using Awaken.TG.Main.Heroes.CharacterSheet.Map.Markers;
using Awaken.TG.Main.Heroes.Housing;
using Awaken.TG.Main.Heroes.Housing.HousingTable;
using Awaken.TG.Main.Heroes.Items;
using Awaken.TG.Main.Heroes.Storage;
using Awaken.TG.Main.Locations;
using Awaken.TG.Main.Locations.Attachments.Elements;
using Awaken.TG.Main.Locations.Setup;
using Awaken.TG.Main.Memories;
using Awaken.TG.Main.Scenes;
using Awaken.TG.Main.Templates;
using Awaken.TG.Main.UI.Housing;
using Awaken.TG.Main.UI.Housing.FurnitureSlotOverview;
using Awaken.TG.Main.UI.Popup;
using Awaken.TG.Main.UI.RoguePreloader;
using Awaken.TG.Main.UI.TitleScreen.Loading;
using Awaken.TG.MVC;
using Awaken.TG.MVC.Domains;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.VFX;

namespace BlunderQOL;

// The viking hearth. In a home of your own the game's decor mode gets one more spot, and the hearth is the piece that goes there.
// It burns the game's own upgraded bonfire, with one of its cauldrons hung over it for looks; the stone and timber around them are ours.
// The spot is never saved. Only plain numbers are: which home has a hearth, where it stands, and where that home's front door is.
// The map icon of a home you own takes you inside.
internal static class Decor
{
    const string Flame = "24ca35bcbb7064b4785b92da79015c9b", Pot = "1d380415fb6bdab41815ec57e89e0c9e", Bare = "a928563a2779fcd42a322ee1912ff9c1", Cooking = "Housing:FurnitureType:Cooking"; const int Upgraded = 2;
    internal static readonly string[] Regions = { "CampaignMap_HOS", "CampaignMap_Cuanacht", "CampaignMap_Forlorn" };

    // Homes whose front door is known from the game's files. Others are learned by walking in.
    static readonly (string Scene, int Region, Vector3 Door, string Name)[] Homes = { ("Interior_SeacoastMansion", 0, new(-2264.1f, 52.4f, -3195.86f), "Seaside Mansion"), ("Interior_HOS_HeroHome_FishingVillage", 0, new(-2401.2f, 45.2f, -3716.1f), "Home") };
    static readonly Dictionary<string, (Vector3 At, float Turn)> Places = new() { ["Interior_SeacoastMansion"] = (new(-7.5f, 500f, 7.1f), 0f) };

    internal static ConfigEntry<bool> On;
    static ManualLogSource _log; static int _errors; static float _nextLook, _entered, _told = -99f; static string _scene, _say, _wasIn, _outIn; static IntPtr _whose; static int _seenFrame; static bool _steady, _home, _hooked, _searched, _lit, _anyOut, _given; static Vector3 _out;
    static GameObject _spots, _body, _shell; static FurnitureSlot _slot; static Vector3 _at; static Quaternion _turn; static readonly HashSet<IntPtr> _hearthChoices = new(); static IntPtr _tended; static float _seenAt; static Location _pot; static bool _potSet; static readonly HashSet<IntPtr> _low = new(); static readonly List<(HDAdditionalLightData Data, float Light, float Haze)> _lights = new(); static float _shine = 1f, _shown = -1f, _nextSight; static bool _blocked;
    static int _going; static float _goUntil, _arrived; static GameObject _root; static CanvasGroup _group; static TextMeshProUGUI _text;

    static ContextualFacts Facts => World.Services?.Get<GameplayMemory>()?.Context("BlunderQOL");
    internal static float Get(string k) => Facts?.Get<float>(k, 0f) ?? 0f;
    static void Set(string k, float v) => Facts?.Set<float>(k, v, new Il2CppReferenceArray<IModel>(0));
    static int Id(string s) { unchecked { uint h = 2166136261; foreach (char c in s) h = (h ^ c) * 16777619; return (int)(h & 0x7FFFFF); } }      // fits a float exactly
    static string Here => "h" + Id(_scene) + ".";
    static LocationTemplate Template(string guid) => World.Services.Get<TemplatesProvider>().Get<LocationTemplate>(guid);
    static bool Gone(Location l) => l == null || l.HasBeenDiscarded;

    internal static void Load(ConfigFile c, ManualLogSource l) { _log = l; On = c.Bind("Decorating", "On", true, "The viking hearth in decor mode, and fast travel into your own home from its map icon."); }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try { Run(); } catch (Exception e) { _log.LogError(e); if (++_errors >= 3) { _log.LogError("The hearth is off for this session."); if (_root != null) _root.SetActive(false); } }
    }

    static void Run()
    {
        var hero = Hero.Current; bool live = On.Value && hero != null && !hero.HasBeenDiscarded && hero.HeroItems != null && World.Services != null;
        if (!live) { _home = false; _scene = null; } else if (Time.unscaledTime >= _nextLook) { _nextLook = Time.unscaledTime + (_home && _given && Time.unscaledTime - _entered < 15f && !_steady ? .05f : .25f); Look(hero); if (_home) Tend(hero); }
        var f = _slot?._spawnedFurniture; if (f != null && !f.HasBeenDiscarded && !f.MarkedNotSaved) f.MarkedNotSaved = true;
        if (live && _home) Shine(hero);
        Travelling(hero, live); if (live) HomeMark.Tick(_log);
        bool news = live && Time.unscaledTime - _told < 7f && XPBar.HudShown(); if (!news) { if (_group != null) _group.alpha = 0f; return; }
        if (_root == null) Build(); _group.alpha = 1f; _text.text = _say;
    }

    static void Say(string s) { _say = s; _told = Time.unscaledTime; _log.LogInfo(s); }

    static void Look(Hero hero)
    {
        var s = World.Services.Get<SceneService>(); var name = s?.ActiveSceneRef?.Name; if (string.IsNullOrEmpty(name)) return;
        // A hearth you already put down goes up while the loading screen still covers the house, once the game says the house is ready.
        bool loading = World.Any<LoadingScreenUI>() != null, down = s.IsAdditiveScene && Get("h" + Id(name) + ".on") > 0f && Get("h" + Id(name) + ".p") > 0f && Settled(); if (loading && !down) return;
        if (name != _scene || hero.Pointer != _whose)
        {
            if (_whose != hero.Pointer) { _anyOut = false; _wasIn = null; } else if (_home) { _wasIn = _scene; if (_given && !_lit) Say("The hearth stays behind. It will be here when you come back"); }
            _scene = name; _whose = hero.Pointer; _entered = Time.unscaledTime; _low.Clear(); _lights.Clear(); _home = _searched = _lit = _given = _potSet = _steady = false; _slot = null; _pot = null; _tended = IntPtr.Zero; _body = null; if (_spots != null) UnityEngine.Object.Destroy(_spots); _spots = null;
        }
        float here = Time.unscaledTime - _entered; if (here < 1f && !down) return;
        if (!s.IsAdditiveScene)
        {
            _anyOut = true; _out = hero.Coords; _outIn = name; if (_wasIn != null) { if (Get("h" + Id(_wasIn) + ".r") == 0f) Learn(_wasIn, name, _out); _wasIn = null; }
            return;
        }
        if (!_home && Mine()) { _home = true; if (Get(Here + "r") == 0f) { int k = Array.FindIndex(Homes, h => h.Scene == name); if (k >= 0) Learn(name, Regions[Homes[k].Region], Homes[k].Door); else if (_anyOut) Learn(name, _outIn, _out); } }
        if (_home && !loading) Hook();
        if (_home && !_searched && (down || here > 2f && World.Any<FurnitureSlotOverviewUI>() == null)) { _searched = true; Spot(s); if (down) _log.LogInfo(loading ? "Hearth set up behind the loading screen" : "Hearth set up after the loading screen"); }
    }

    static bool Settled() { var e = SceneLifetimeEvents.Get; return e != null && e.ValidAdditiveSceneState && e.AdditiveSceneFullyInitialized && e.EverythingInitialized; }

    // A home is yours when its decor table can be used.
    static HousingDecorModeAction Table() { foreach (var a in World.All<HousingDecorModeAction>().ToArraySlow()) { var l = a?.ParentModel?.TryCast<Location>(); if (l != null && !l.HasBeenDiscarded && l.Interactability != null && l.Interactability.interactable) return a; } return null; }
    static bool Mine() => Table() != null;

    static void Learn(string home, string region, Vector3 door)
    {
        int r = Array.FindIndex(Regions, x => string.Equals(x, region, StringComparison.OrdinalIgnoreCase)); if (r < 0) return; string k = "h" + Id(home) + ".";
        Set(k + "x", door.x); Set(k + "y", door.y); Set(k + "z", door.z); Set(k + "r", r + 1); int n = (int)Get("homes"); for (int i = 0; i < n; i++) if (Get("home" + i) == Id(home)) return; Set("home" + n, Id(home)); Set("homes", n + 1); _log.LogInfo($"{home} is a home of yours, its door at {door} in {region}");
    }

    // ---- The spot in decor mode ----

    static void Spot(SceneService s)
    {
        if (Get(Here + "p") > 0f) { _at = new(Get(Here + "px"), Get(Here + "py"), Get(Here + "pz")); _turn = Quaternion.Euler(0f, Get(Here + "pr"), 0f); }
        else if (!Find()) { _log.LogWarning($"No room for the hearth in {_scene}"); return; }
        else { Set(Here + "px", _at.x); Set(Here + "py", _at.y); Set(Here + "pz", _at.z); Set(Here + "pr", _turn.eulerAngles.y); Set(Here + "p", 1f); }

        _spots = new GameObject("BlunderHearth"); _spots.SetActive(false); var scene = s.ActiveSceneRef.LoadedScene; if (scene.IsValid()) SceneManager.MoveGameObjectToScene(_spots, scene);
        var g = new GameObject("Hearth Spot"); g.transform.SetParent(_spots.transform, false); g.transform.SetPositionAndRotation(_at, _turn); var spec = g.AddComponent<LocationSpec>(); var t = g.AddComponent<LocationTemplate>();
        spec.tags = new Il2CppStringArray(0); spec.snapToGround = false; spec.displayName ??= new(); spec.prefabReference = new ARAssetReference(""); spec.startInteractabilityReference ??= new(""); spec.conditionalPrefabReferences ??= new();
        var h = new GameObject("Hearth"); h.transform.SetParent(g.transform, false); h.transform.localPosition = new Vector3(HearthBody.FlameX, HearthBody.Bed - .5f, 0f);      // the bonfire is made half a meter above its spot
        var a = h.AddComponent<FurnitureSlotAttachment>(); a.tags = new Il2CppStringArray(new[] { Cooking }); a.furniturePlaceholder = new TemplateReference(Bare); a.displayName ??= new();
        _spots.SetActive(true); var place = Put(t, _at, _turn);
        var all = place.AllElements(); for (int i = 0; i < all.Count; i++) { var q = all[i]?.TryCast<FurnitureSlot>(); if (q != null) _slot = q; }
        if (_slot == null) { _log.LogWarning("The hearth's spot did not come up"); return; }
        _given = true; _log.LogInfo($"Hearth spot at {_at}, turned {_turn.eulerAngles.y:0}");
        if (Get(Here + "on") > 0f) { Raise(); _slot.TryToSpawnFurnitureVariant(Template(Flame), false); } else Say("You have a Viking Hearth to put down. Use the decor table");
    }

    static Location Put(LocationTemplate t, Vector3 at, Quaternion turn)
    {
        var l = t.SpawnLocation(at, new Il2CppSystem.Nullable<Quaternion>(turn), new Il2CppSystem.Nullable<Vector3>(Vector3.one), null, null, new Il2CppSystem.Nullable<Scene>(), -1); l.MarkedNotSaved = true; return l;
    }

    // Where a hearth of 2.1 by 1.6 meters fits: the picked place first, otherwise the nearest open floor around the decor table.
    static bool Find()
    {
        if (Places.TryGetValue(_scene, out var p) && Room(p.At, p.Turn)) { _at = p.At; _turn = Quaternion.Euler(0f, p.Turn, 0f); return true; }
        var table = Table()?.ParentModel?.TryCast<Location>(); if (table == null) return false; var o = table.Coords; float best = 99f; bool found = false;
        for (float x = -9f; x <= 9f; x += .5f) for (float z = -9f; z <= 9f; z += .5f)
        {
            float far = Mathf.Sqrt(x * x + z * z); if (far < 2.2f || far >= best) continue; var c = o + new Vector3(x, 0f, z);
            if (!Physics.Raycast(c + Vector3.up * 1.2f, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.point.y - o.y) > .2f || Physics.Linecast(o + Vector3.up * 1.9f, c + Vector3.up * 1.9f, ~0, QueryTriggerInteraction.Ignore)) continue;
            foreach (float turn in new[] { 0f, 90f, 180f, 270f }) if (Room(hit.point, turn)) { best = far; found = true; _at = hit.point; _turn = Quaternion.Euler(0f, turn, 0f); break; }
        }
        return found;
    }

    static bool Room(Vector3 at, float turn)
    {
        var r = Quaternion.Euler(0f, turn, 0f); var hits = Physics.OverlapBox(at + Vector3.up * 1.2f, new Vector3(1.18f, .95f, .88f), r, ~0, QueryTriggerInteraction.Ignore); int n = 0;
        foreach (var h in hits) { if (h == null || h.transform.root == Hero.Current?.ParentTransform?.root) continue; n++; if (n <= 3 && _scene != null && Places.ContainsKey(_scene)) _log.LogInfo($"In the way of the hearth: {h.name} on layer {h.gameObject.layer}"); }
        if (n > 0) return false;
        foreach (var q in new[] { new Vector3(-1f, .6f, -1.3f), new(1f, .6f, -1.3f), new(0f, .6f, -1.3f), new(-1f, .6f, .7f), new(1f, .6f, .7f) }) { if (!Physics.Raycast(at + r * q, Vector3.down, out var hit, 1f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.point.y - at.y) > .15f) return false; }
        return true;
    }

    // Not before there is a hero in a home: some of these classes break the game's loading when they are touched too early.
    static void Hook()
    {
        if (_hooked) return; _hooked = true; var h = new Harmony("blunderqol.decor");
        h.Patch(AccessTools.Method(typeof(FurnitureSlotOverviewUI), nameof(FurnitureSlotOverviewUI.PrepareChoices)), postfix: new HarmonyMethod(typeof(Decor), nameof(Offer)));
        h.Patch(AccessTools.Method(typeof(VFurnitureSlotOverviewUI), nameof(VFurnitureSlotOverviewUI.Refresh)), postfix: new HarmonyMethod(typeof(Decor), nameof(Name)));
        h.Patch(AccessTools.Method(typeof(FurnitureChoiceUI), nameof(FurnitureChoiceUI.Use)), prefix: new HarmonyMethod(typeof(Decor), nameof(Using)));
        h.Patch(AccessTools.Method(typeof(WyrdRepellingFireplaceUI), nameof(WyrdRepellingFireplaceUI.SpawnForedweller)), prefix: new HarmonyMethod(typeof(Decor), nameof(Alone)));
        h.Patch(AccessTools.Method(typeof(VWyrdRepellingFireplaceUI), nameof(VWyrdRepellingFireplaceUI.RefreshActions)), postfix: new HarmonyMethod(typeof(Decor), nameof(Buttons)));
        h.Patch(AccessTools.Method(typeof(MapUI), nameof(MapUI.IsOnSceneWithMap)), postfix: new HarmonyMethod(typeof(Decor), nameof(HasMap)));
        h.Patch(AccessTools.Method(typeof(MapUI), nameof(MapUI.AfterViewSpawned), new[] { typeof(VMapUI) }), prefix: new HarmonyMethod(typeof(Decor), nameof(Outdoors)), finalizer: new HarmonyMethod(typeof(Decor), nameof(Indoors)));
        h.Patch(AccessTools.Method(typeof(MapSceneUI), nameof(MapSceneUI.AfterViewSpawned)), postfix: new HarmonyMethod(typeof(Decor), nameof(Centre))); _log.LogInfo("Decor mode ready");
    }

    static void Offer(FurnitureSlotOverviewUI __instance)
    {
        try
        {
            _hearthChoices.Clear(); var slot = __instance.FurnitureSlot; if (slot == null || _slot == null || slot.Pointer != _slot.Pointer) return;
            var view = __instance.MainView?.TryCast<VFurnitureSlotOverviewUI>() ?? UnityEngine.Object.FindAnyObjectByType<VFurnitureSlotOverviewUI>(); if (view == null) { _log.LogWarning("Decor mode has no list to add the hearth to"); return; }
            var item = Bonfire(); if (item == null) { _log.LogWarning("No item to show the hearth with"); return; }
            int n = 0; var all = __instance.AllElements(); for (int i = 0; i < all.Count; i++) if (all[i]?.TryCast<FurnitureChoiceUI>() != null) n++;
            var hearth = new FurnitureVariant { _itemTemplate = item, _furnitureTemplate = Template(Flame) };
            var c = __instance.AddElement(new FurnitureChoiceUI(slot, hearth, n, Il2CppType.Of<VFurnitureChoiceContextUI>(), view.FurnitureChoicesHost)); _hearthChoices.Add(c.Pointer); _log.LogInfo($"Hearth offered after {n} others");
        }
        catch (Exception e) { _log.LogError(e); }
    }

    static ItemTemplate Bonfire()
    {
        var list = new Il2CppSystem.Collections.Generic.List<ItemTemplate>(World.Services.Get<TemplatesProvider>().GetAllOfType<ItemTemplate>(TemplateTypeFlag.All)); for (int i = 0; i < list.Count; i++) if (list[i] != null && list[i].name == "ItemTemplate_Special_Bonfire") return list[i]; return null;
    }

    static void Name(VFurnitureSlotOverviewUI __instance, FurnitureChoiceUI choice)
    {
        try { if (_slot != null && __instance.furnitureSlotText != null && _hearthChoices.Count > 0) __instance.furnitureSlotText.text = "Hearth"; if (choice != null && _hearthChoices.Contains(choice.Pointer) && __instance.furnitureChoiceText != null) __instance.furnitureChoiceText.text = "Viking Hearth"; } catch (Exception e) { _log.LogError(e); }
    }

    // At the hearth nobody comes to talk, and the flame takes you travelling. Bonfires out in the world stay as they are.
    static bool AtHome => _home && _lit;
    static bool Alone() => !AtHome;
    static void Buttons(VWyrdRepellingFireplaceUI __instance)
    {
        try { if (!AtHome) return; __instance.talkWithForedweller?.SetActive(false); __instance.boostBonfire?.SetActive(false); __instance.fastTravel?.SetActive(true); } catch (Exception e) { _log.LogError(e); }
    }

    // The game has no map page indoors. While the hearth's menu is open, your home counts as part of the region it stands in.
    static bool Mapping => AtHome && World.Any<FireplaceUI>() != null;
    static SceneReference _inside;
    static void HasMap(ref bool __result) { try { if (!__result && Mapping) __result = true; } catch (Exception e) { _log.LogError(e); } }
    static void Outdoors() { try { if (!Mapping) return; var s = World.Services.Get<SceneService>(); _inside = s._AdditiveSceneRef_k__BackingField; s._AdditiveSceneRef_k__BackingField = null; } catch (Exception e) { _log.LogError(e); } }
    static void Indoors() { if (_inside == null) return; World.Services.Get<SceneService>()._AdditiveSceneRef_k__BackingField = _inside; _inside = null; _log.LogInfo("Map opened from the hearth"); }
    static void Centre(MapSceneUI __instance)
    {
        try { if (!Mapping) return; int r = (int)Get(Here + "r"); if (r < 1 || !string.Equals(__instance.Scene?.Name, Regions[r - 1], StringComparison.OrdinalIgnoreCase)) return; var p = __instance.WorldPosition; __instance.WorldPosition = new Vector3(Get(Here + "x"), p.y, Get(Here + "z")); } catch (Exception e) { _log.LogError(e); }
    }

    // The stone goes up first, so the flame lands on its bed.
    static void Using(FurnitureChoiceUI __instance) { try { if (_hearthChoices.Contains(__instance.Pointer)) Raise(); } catch (Exception e) { _log.LogError(e); } }

    static void Raise() { if (_body == null) _body = HearthBody.Make(_spots.transform, _at, _turn, _log); }

    // ---- The hearth itself ----

    static void Tend(Hero hero)
    {
        if (_slot == null || _slot.HasBeenDiscarded) return; var t = _slot.CurrentFurnitureTemplate; bool on = t != null && t.GUID == Flame; var fire = _slot._spawnedFurniture;
        if (!on)
        {
            if (_lit) { _lit = false; Set(Here + "on", 0f); _log.LogInfo("Hearth taken down"); }
            if (World.Any<FurnitureSlotOverviewUI>() == null) { if (_body != null) UnityEngine.Object.Destroy(_body); _body = null; if (!Gone(_pot)) _pot.Discard(); _pot = null; } return;
        }
        Raise(); if (!_lit) { _lit = true; if (Get(Here + "on") == 0f) { Set(Here + "on", 1f); Say("Fast travel, rest and cook at the flame"); } }
        var from = Quaternion.Inverse(_turn) * (hero.Coords - _at); HearthBody.Solid(_body, Mathf.Abs(from.x) > 1.4f || Mathf.Abs(from.z) > 1.15f);      // not while you stand where it goes up

        if (Gone(fire)) return; if (fire.Pointer != _tended) { _tended = fire.Pointer; _seenAt = 0f; _low.Clear(); _lights.Clear(); }
        if (_seenAt == 0f && fire.IsVisualLoaded) { _seenAt = Time.unscaledTime; _seenFrame = Time.frameCount; }
        if (fire.IsVisualLoaded && _seenAt > 0f && Time.unscaledTime - _seenAt > .1f && Time.frameCount - _seenFrame > 4)
        {
            var states = fire.TryGetElement<LocationStatesElement>();
            if (states != null && states._state != Upgraded)
            {
                states.ChangeState(Upgraded, true); var want = _at + _turn * new Vector3(HearthBody.FlameX, HearthBody.Bed, 0f); _log.LogInfo($"Hearth lit at {fire.Coords}, wanted {want}, state {states._state}, {(World.Any<LoadingScreenUI>() != null ? "behind the loading screen" : $"{Time.unscaledTime - _entered:0.0} s after arriving")}");
                if (Vector3.Distance(fire.Coords, want) > .12f) { fire.MoveAndRotateTo(want, _turn, true); _log.LogInfo($"Moved the flame to {fire.Coords}"); }
                Reach(fire, new Vector3(HearthBody.FlameX, .95f, 0f), new Vector3(2.1f, 1.8f, 1.9f));
            }
            Low(fire);
            // The glowing shell that keeps the night's creatures off. Nothing gets in here.
            if (_shell == null || !_shell) { _shell = null; foreach (var c in fire.ViewParent.GetComponentsInChildren<Transform>(true)) if (c.name == "RepellerScale") { _shell = c.gameObject; break; } }
            if (_shell != null && _shell.activeSelf) { _shell.SetActive(false); _steady = true; _log.LogInfo("Shell around the hearth off"); }
            for (int i = 0; i < 4; i++) { var burn = fire.TryGetElement<LocationStateChangeElement>(); if (burn == null || burn.HasBeenDiscarded) break; burn.Discard(); }      // a bonfire burns out after some hours, a hearth doesn't
        }
        if (Gone(_pot)) { _pot = Put(Template(Pot), _at + _turn * PotFrom, _turn); _potSet = false; }
        else if (!_potSet && _pot.IsVisualLoaded)
        {
            // Only the cauldron stays of the game's cooking spot. You cook at the flame, so there is nothing to touch on the pot.
            _potSet = true; Transform pot = null; foreach (var c in _pot.ViewParent.GetComponentsInChildren<Transform>(true)) if (c.name.StartsWith("Prefab_Prop_Cauldron")) { pot = c; break; }
            if (pot == null) { _log.LogWarning("No pot over the flame"); return; }
            for (int i = 0; i < pot.parent.childCount; i++) { var c = pot.parent.GetChild(i); if (c != pot) c.gameObject.SetActive(false); }
            foreach (var c in _pot.ViewParent.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            var want = _at + _turn * PotFrom; if (Vector3.Distance(_pot.Coords, want) > .03f) { _log.LogInfo($"Pot came up at {_pot.Coords}, moved to {want}"); _pot.MoveAndRotateTo(want, _turn, true); }
            _log.LogInfo($"Pot hangs at {Quaternion.Inverse(_turn) * (pot.position - _at)}, wanted ({HearthBody.PotX}, {HearthBody.PotY}, -0.02)");
        }
    }

    static Vector3 PotFrom => new(HearthBody.PotX - .21f, HearthBody.PotY - .95f, .32f);      // from the hearth's middle to the corner the game's cooking spot is measured from

    // The game's fire lights shine through floors and make a thick haze. These are dimmer, with little haze, and fade out while a floor is between you and the hearth.
    static void Shine(Hero hero)
    {
        if (_lights.Count == 0) return; float up = hero.Coords.y - _at.y;
        if (Time.unscaledTime > _nextSight) { _nextSight = Time.unscaledTime + .25f; _blocked = up > 2f && Physics.Linecast(_at + Vector3.up * 1.9f, hero.Coords + Vector3.up * 1.7f, ~((1 << 2) | (1 << 5) | (1 << hero.ParentTransform.gameObject.layer)), QueryTriggerInteraction.Ignore); }
        float want = up < 0f ? Mathf.Clamp01((up + 2f) / 1.4f) : _blocked ? 0f : 1f; _shine = Mathf.MoveTowards(_shine, want, Time.unscaledDeltaTime * 2.5f); if (Mathf.Approximately(_shine, _shown)) return; _shown = _shine;
        foreach (var l in _lights) { if (l.Data == null) continue; l.Data.lightDimmer = l.Light * .5f * _shine; l.Data.volumetricDimmer = l.Haze * _shine; }
    }

    // Keeps the fire below the pot. The game's own fires are sized with these same settings. The bed is at .27 and the pot's bottom at 1.13, and this fire's whole picture is .85 tall.
    static void Low(Location fire)
    {
        if (_lights.Count == 0) { foreach (var l in fire.ViewParent.GetComponentsInChildren<HDAdditionalLightData>(true)) if (l.lightDimmer > 0f) _lights.Add((l, l.lightDimmer, Mathf.Min(l.volumetricDimmer, .3f))); _shown = -1f; if (_lights.Count > 0) _log.LogInfo($"{_lights.Count} fire lights dimmed"); }
        foreach (var v in fire.ViewParent.GetComponentsInChildren<VisualEffect>(true))
        {
            if (v == null || !v.HasFloat("FireSize") || !_low.Add(v.Pointer)) continue; float was = v.GetFloat("FireSize");
            v.SetFloat("FireSize", .55f); if (v.HasVector2("FireScale")) v.SetVector2("FireScale", new Vector2(1.35f, 1.2f));
            if (v.HasFloat("SmokeSpawnRate")) v.SetFloat("SmokeSpawnRate", 0f); if (v.HasVector2("Lifetime Min/Max")) v.SetVector2("Lifetime Min/Max", new Vector2(.2f, .5f));      // no smoke or sparks through the pot
            if (v.HasFloat("DistortionSize")) v.SetFloat("DistortionSize", .5f); if (v.HasVector3("DistortionSpawn Position")) v.SetVector3("DistortionSpawn Position", new Vector3(0f, .3f, 0f));
            // The fire's colours are far over white. Half as strong it keeps its colour instead of burning out.
            foreach (var k in new[] { "FireMultiColor", "ColorLerp", "BottomFireColor" }) if (v.HasVector4(k)) { var q = v.GetVector4(k); v.SetVector4(k, new Vector4(q.x * .5f, q.y * .5f, q.z * .5f, q.w)); _log.LogInfo($"{k} was {q}"); }
            _log.LogInfo($"Flame {v.name} in {v.transform.parent?.name} set from {was} to {v.GetFloat("FireSize")}, scale {v.transform.lossyScale.y:0.00}");
        }
    }

    // The game's own touch boxes end inside the stone. Stretched, they reach a hand past it.
    static void Reach(Location l, Vector3 middle, Vector3 size)
    {
        foreach (var b in l.ViewParent.GetComponentsInChildren<BoxCollider>(true)) if (b.name == "InteractionCollider") { var t = b.transform; b.center = t.InverseTransformPoint(_at + _turn * middle); var k = t.lossyScale; b.size = new Vector3(size.x / k.x, size.y / k.y, size.z / k.z); t.rotation = _turn; b.center = t.InverseTransformPoint(_at + _turn * middle); return; }
        _log.LogWarning($"Nothing to touch on {l.DisplayName}");
    }

    // ---- Fast travel into your home by its map icon ----

    // True when the click was on a home of yours, and the map should do nothing more with it.
    internal static bool Clicked(MapSceneUI map, MapMarker marker)
    {
        if (!On.Value || _errors >= 3 || marker == null || map == null || _going != 0) return false; int n = (int)Get("homes"), hit = 0; float best = 14f; var p = marker.Position;
        for (int i = 0; i < n; i++) { int id = (int)Get("home" + i); string k = "h" + id + "."; int r = (int)Get(k + "r"); if (r < 1 || !string.Equals(map.Scene?.Name, Regions[r - 1], StringComparison.OrdinalIgnoreCase)) continue; float d = new Vector2(p.x - Get(k + "x"), p.z - Get(k + "z")).magnitude; if (d < best) { best = d; hit = id; } }
        if (hit == 0) return false; var ui = World.Any<MapUI>(); if (ui == null || !ui._fastTravelAllowed && World.Any<FireplaceUI>() == null) return false; if (World.Any<PopupUI>() != null) return true;
        var hero = Hero.Current; if (hero == null || hero.HeroCombat != null && hero.HeroCombat.IsHeroInFight || hero.IsEncumbered && !FastTravel.Encumbered.Value) return false;      // the game says why not
        int at = Array.FindIndex(Homes, h => Id(h.Scene) == hit); string name = at >= 0 ? Homes[at].Name : "Home"; if (_scene != null && Id(_scene) == hit) { Say("You are already home"); return true; }
        PopupUI.SpawnSimplePopup(Il2CppType.Of<VSmallPopupUI>(), "Travel home?", (Il2CppSystem.Action)(Action)(() => { _going = hit; _goUntil = Time.unscaledTime + 180f; _arrived = -1f; }), name, null); _log.LogInfo($"Asked about travelling to {name}"); return true;
    }

    // First the region, then through its front door, the same way you would walk in.
    static void Travelling(Hero hero, bool live)
    {
        if (_going == 0) return; if (Time.unscaledTime > _goUntil) { _log.LogWarning("Never got home"); _going = 0; return; } string k = "h" + _going + ".", region = Regions[(int)Get(k + "r") - 1];
        if (_arrived < 0f)
        {
            World.Any<PopupUI>()?.Discard(); World.Any<CharacterSheetUI>()?.Discard(); World.Any<FireplaceUI>()?.Discard(); _arrived = Time.unscaledTime; if (string.Equals(_scene, region, StringComparison.OrdinalIgnoreCase)) return;
            _log.LogInfo($"Going home by way of {region}"); ScenePreloader.ChangeMap(SceneReference.ByName(region)); return;
        }
        if (!live || World.Any<LoadingScreenUI>() != null || !string.Equals(_scene, region, StringComparison.OrdinalIgnoreCase)) { _arrived = Time.unscaledTime; return; }
        if (Time.unscaledTime - _arrived < .6f) return; int home = _going; _going = 0; var door = new Vector3(Get(k + "x"), Get(k + "y"), Get(k + "z")); Portal best = null; float near = 40f;
        foreach (var p in World.All<Portal>().ToArraySlow()) { if (p == null || p.HasBeenDiscarded || !p.IsTo || !p.IsFrom || p._targetScene == null || !p._targetScene.IsSet || Id(p._targetScene.Name) != home) continue; var l = p.ParentModel?.TryCast<Location>(); if (l == null) continue; float d = Vector3.Distance(l.Coords, door); if (d < near) { near = d; best = p; } }
        if (best != null) { _log.LogInfo("Through the front door"); best.Execute(hero); } else { _log.LogWarning("Front door not found, stopping in front of it"); Portal.FastTravel.To(hero, door, new Il2CppSystem.Nullable<Quaternion>(hero.Rotation), true, false); }
    }

    static void Build()
    {
        Numbers.Ready(); _root = new GameObject("BlunderDecor") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
        var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 30000;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false;
        var g = new GameObject("t") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(_root.transform, false); _text = g.AddComponent<TextMeshProUGUI>(); _text.font = Numbers.DigitFont; _text.fontSize = 22f; _text.color = new Color(1f, .83f, .48f); _text.alignment = TextAlignmentOptions.Center; _text.raycastTarget = false;
        _text.rectTransform.sizeDelta = new Vector2(900, 40); _text.rectTransform.anchoredPosition = new Vector2(0, -400);
    }
}

public class DecorBehaviour : MonoBehaviour
{
    public DecorBehaviour(IntPtr p) : base(p) { }
    void LateUpdate() => Decor.Tick();
}
