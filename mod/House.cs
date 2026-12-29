using System;
using System.Linq;
using System.Runtime.InteropServices;
using Awaken.TG.Assets;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Locations.Actions;
using Awaken.TG.Main.Memories;
using Awaken.TG.Main.UI.Housing.UnlockHouse;
using Awaken.TG.MVC;
using Awaken.TG.MVC.Domains;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// The empty house in the courtyard of the Horns of the South, for sale through the game's own screen for buying a home.
internal static class House
{
    internal const int Price = 25000; const string Yard = "CampaignMap_HOS", Fact = "AbandonedHouse";
    internal static readonly Vector3 Door = new(-2074.35f, 105.02f, -3685.46f);      // from the game's own door there

    internal static readonly bool Paused = true;      // the sale is put off until the hearth is done
    internal static ConfigEntry<bool> On; internal static ConfigEntry<int> Key;
    static ManualLogSource _log; static int _errors; static bool _down, _here, _owned, _greeted; static float _nextLook, _alpha, _thanks = -99f;
    static GameObject _root; static CanvasGroup _group; static RectTransform _sign; static TextMeshProUGUI _title, _line; static UnlockHousingUI _open;

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

    static ContextualFacts Facts => World.Services?.Get<GameplayMemory>()?.Context("BlunderQOL");
    internal static bool Owned { get => Facts?.Get<bool>(Fact, false) ?? false; private set => Facts?.Set<bool>(Fact, value, new Il2CppReferenceArray<IModel>(0)); }

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l; On = c.Bind("House", "ForSale", true, "The abandoned house in the Horns of the South can be bought.");
        Key = c.Bind("House", "BuyKey", 0x59, "Windows virtual-key code, 89 = Y. Opens the purchase at the door of the house.");
    }

    internal static void Tick()
    {
        if (Paused || _errors >= 3) return;
        try { Run(); } catch (Exception e) { _log.LogError(e); if (++_errors >= 3) { _log.LogError("The house is off for this session."); if (_root != null) _root.SetActive(false); } }
    }

    static void Run()
    {
        var hero = Hero.Current; bool live = On.Value && hero != null && !hero.HasBeenDiscarded && World.Services != null;
        if (_open != null) { if (_open.HasBeenDiscarded) _open = null; else Picture(); }
        if (live && Time.unscaledTime >= _nextLook) { _nextLook = Time.unscaledTime + .5f; _here = World.Services.Get<SceneService>()?.ActiveSceneRef?.Name == Yard; if (_here) _owned = Owned; }
        float far = live && _here ? Vector3.Distance(hero.Coords, Door) : 99f; var cam = Sight.View; bool hud = XPBar.HudShown() && _open == null, thanks = _owned && Time.unscaledTime - _thanks < 6f, show = far < 7f && hud && cam != null && (!_owned || thanks);
        _alpha = Mathf.MoveTowards(_alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 4f); if (_root == null) { if (!show) return; Build(); } _group.alpha = _alpha;

        bool d = Application.isFocused && (GetAsyncKeyState(Key.Value) & 0x8000) != 0, hit = d && !_down; _down = d; if (_alpha <= 0f || cam == null || !live) return;
        bool near = far < 4f; float gold = hero.Wealth == null ? 0f : hero.Wealth.ModifiedValue;
        if (!_greeted) { _greeted = true; _log.LogInfo($"At the abandoned house, {gold:0} gold"); }
        _title.text = _owned ? "Your House" : "For Sale"; _line.text = _owned ? "Welcome home" : $"{Price:N0} gold" + (gold < Price ? $"\n{Price - gold:N0} short" : near ? $"\n[{(char)Key.Value}] Buy" : ""); _line.color = !_owned && gold < Price ? new Color(.86f, .52f, .42f) : new Color(.93f, .88f, .74f);
        var v = cam.WorldToScreenPoint(Door + Vector3.up * 2.35f); _sign.gameObject.SetActive(v.z > .5f); float unit = 1080f / Screen.height; _sign.anchoredPosition = new Vector2(Mathf.Round(v.x * unit), Mathf.Round(v.y * unit));
        if (hit && near && show && !_owned) Offer(hero);
    }

    static void Offer(Hero hero)
    {
        // The screen wants one of the game's own pictures to load. Ours goes over it.
        ShareableSpriteReference any = null; var items = hero.HeroItems?.OwnedItems; if (items != null) for (int i = 0; i < items.Count && any == null; i++) if (items[i] != null && items[i].Icon != null && items[i].Icon.IsSet) any = items[i].Icon;
        if (any == null) { _log.LogWarning("No picture for the purchase screen"); return; }
        var data = new UnlockHousingData("Abandoned House", "It has stood empty for years, in the heart of the fortress. The roof holds, the hearth draws, and nobody will miss it.", Price, any);
        _open = World.Add(new UnlockHousingUI(data, (Il2CppSystem.Action)(Action)Bought)); _log.LogInfo("Purchase screen opened");
    }

    static void Bought()
    {
        try { Owned = true; _owned = true; _thanks = Time.unscaledTime + 3f; _log.LogInfo("House bought"); } catch (Exception e) { _log.LogError(e); }
    }

    static void Picture()
    {
        var view = _open.MainView?.TryCast<VUnlockHousingUI>(); if (view == null) return; var mine = Art.Load("hall_house");
        foreach (var pic in new[] { view.houseImage, view.congratulationsImage }) if (pic != null && pic.sprite != mine) { pic.sprite = mine; pic.preserveAspect = true; pic.enabled = true; }
    }

    static void Build()
    {
        Numbers.Ready(); _root = new GameObject("BlunderHouse") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_root);
        var c = _root.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 0;
        var s = _root.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false; _group.alpha = 0f;
        var board = new GameObject("sign") { hideFlags = HideFlags.HideAndDontSave }; board.transform.SetParent(_root.transform, false); var back = board.AddComponent<Image>(); back.raycastTarget = false; back.color = new Color(1f, 1f, 1f, .92f);
        back.sprite = Art.Make("housesign", 64, (x, y) =>
        {
            float e = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)); var wood = Color.Lerp(new Color(.17f, .12f, .08f), new Color(.24f, .17f, .11f), .5f + .5f * Mathf.Sin(y * 26f + Mathf.Sin(x * 5f))); var gold = new Color(.62f, .47f, .24f);
            var k = e > .84f && e < .9f ? gold : wood; k.a = Mathf.Clamp01((.97f - e) * 32f); return k;
        }, 12); back.type = Image.Type.Sliced;
        _sign = back.rectTransform; _sign.anchorMin = _sign.anchorMax = Vector2.zero; _sign.sizeDelta = new Vector2(190, 100);
        _title = Words(24f, new Color(1f, .83f, .48f), 28f, 34f); _line = Words(17f, Color.white, -14f, 50f);
    }

    static TextMeshProUGUI Words(float size, Color colour, float y, float high)
    {
        var g = new GameObject("t") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(_sign, false); var t = g.AddComponent<TextMeshProUGUI>(); t.font = Numbers.DigitFont; t.fontSize = size; t.fontStyle = FontStyles.Bold; t.color = colour; t.alignment = TextAlignmentOptions.Center; t.raycastTarget = false; t.enableWordWrapping = false;
        t.rectTransform.sizeDelta = new Vector2(180, high); t.rectTransform.anchoredPosition = new Vector2(0, y); return t;
    }
}

public class HouseBehaviour : MonoBehaviour
{
    public HouseBehaviour(IntPtr p) : base(p) { }
    void LateUpdate() => House.Tick();
}
