using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.UI.HUD;
using Awaken.TG.MVC;
using Awaken.TG.MVC.UI.Handlers.States;
using AvalonCombatText;
using BepInEx.Configuration;
using BepInEx.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// Two small windows over the game: the character with everything worn, and one bag holding every item.
internal static partial class Windows
{
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RC { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out PT p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr w, ref PT p);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w, out RC r);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

    class Hot { internal Rect R; internal Action Click; internal Image Glow; internal Cell Cell; }
    class Wait { internal Image Pic; internal string Id; }

    // One panel. Everything inside is placed from its own top left corner, so moving the panel moves it all.
    class Panel
    {
        internal string Name; internal Vector2 Pos, Size; internal RectTransform Root; internal ConfigEntry<float> X, Y; internal readonly List<Hot> Hots = new(); internal readonly List<Wait> Waits = new();
        internal bool Has(Vector2 m) => Root != null && new Rect(Pos, Size).Contains(m);
        internal void Clear() { if (Root != null) UnityEngine.Object.Destroy(Root.gameObject); Root = null; Hots.Clear(); Waits.Clear(); }
    }

    internal static ConfigEntry<bool> CharacterOn, BagsOn, Pause; internal static ConfigEntry<int> CharacterKey, BagsKey; internal static ConfigEntry<float> Size;
    static ManualLogSource _log; static readonly HashSet<string> _warned = new();

    // The self-test replaces these, so the windows can be looked at without a save.
    internal static Func<(List<Cell>, string)> ReadBag = () => { var c = Gear.Bag(out var f); return (c, f); };
    internal static Func<Sheet> ReadSheet = Gear.Doll; internal static Func<string, List<Cell>> ReadChoices = Gear.Choices;
    internal static bool NoHero;

    static bool _character, _bags, _charDown, _bagDown, _escDown, _mouseDown, _turning; static int _errors, _scroll, _lastRow, _pickScroll, _pickLast; static Sort _sort; static float _nextRead, _grow = 1f;
    static GameObject _canvas; static RectTransform _tip, _parent; static Cell _over; static Panel _in, _drag; static Vector2 _grab, _last; static string _slot; static RawImage _figure; static GameObject _stand;
    static readonly Panel Doll = new() { Name = "Character" }, Bag = new() { Name = "Backpack" }, Pick = new() { Name = "Pick" }, Book = new() { Name = "Ledger" }, Arts = new() { Name = "Skills" };
    static readonly List<Panel> _order = new() { Doll, Bag, Book, Arts };     // the last one is on top
    static UIState _state; static CursorLockMode _oldLock; static bool _oldVisible;
    static readonly Color Gold = new(.89f, .74f, .46f), Text = new(.89f, .85f, .76f), Dim = new(.60f, .55f, .46f);

    static bool _hand, _handDown;      // only the cursor, for the quest list
    internal static bool IsOpen => _character || _bags || _skills || _hand;
    static float Scale => Size.Value;
    static float Wide => 1080f * Screen.width / Mathf.Max(1, Screen.height) / Scale;
    static float High => 1080f / Scale;

    internal static void Load(ConfigFile c, ManualLogSource l)
    {
        _log = l;
        CharacterOn = c.Bind("Windows", "Character", true, "A small character window showing everything you wear.");
        BagsOn = c.Bind("Windows", "Bags", true, "All your items in one window.");
        Pause = c.Bind("Windows", "PauseWhileOpen", true, "Pause the game while a window is open.");
        Size = c.Bind("Windows", "Size", 1f, new ConfigDescription("Size of both windows.", new AcceptableValueRange<float>(.7f, 1.3f)));
        foreach (var p in new[] { Doll, Bag, Book, Arts })
        {
            p.X = c.Bind("Places", p.Name + "X", -1f, "Where the window was dragged to. -1 = the usual place."); p.Y = c.Bind("Places", p.Name + "Y", -1f, "");
        }
        LoadHall(); Mirror.Load(l); LoadSell(c, l); Stock.Load(c, l); LoadSkills(c); Ledger.Load(System.IO.Path.GetDirectoryName(c.ConfigFilePath), l);
        CharacterKey = c.Bind("Keys", "CharacterKey", 0x55, "Windows virtual-key code. 85 = U, 0 = none.");
        BagsKey = c.Bind("Keys", "BagsKey", 0x42, "Windows virtual-key code. 66 = B, 0 = none.");
    }

    internal static string KeyName(int vk) => vk is >= 0x30 and <= 0x5A ? ((char)vk).ToString() : vk is >= 0x70 and <= 0x87 ? "F" + (vk - 0x6F) : vk is >= 0x60 and <= 0x69 ? "Num " + (vk - 0x60) : vk switch
    {
        0 => "None", 5 => "Mouse 4", 6 => "Mouse 5", 4 => "Mouse 3", 9 => "Tab", 13 => "Enter", 20 => "Caps Lock", 32 => "Space", 33 => "Page Up", 34 => "Page Down", 35 => "End", 36 => "Home", 37 => "Left", 38 => "Up", 39 => "Right", 40 => "Down",
        45 => "Insert", 0x6A => "Num *", 0x6B => "Num +", 0x6D => "Num -", 0x6E => "Num .", 0x6F => "Num /", 0x91 => "Scroll Lock", 0x13 => "Pause", 0xBA => ";", 0xBB => "=", 0xBC => ",", 0xBD => "-", 0xBE => ".", 0xBF => "/", 0xC0 => "`", 0xDB => "[", 0xDC => "\\", 0xDD => "]", 0xDE => "'", _ => "Key " + vk
    };
    internal static void Tell(string s) => _log.LogInfo(s);
    internal static void Warn(string what, Exception e) { if (_warned.Add(what)) _log.LogWarning($"Could not read {what}: {e}"); }

    static bool Held(int vk) => vk > 0 && Application.isFocused && (GetAsyncKeyState(vk) & 0x8000) != 0;
    static bool Pressed(int vk, ref bool was) { bool d = Held(vk), hit = d && !was; was = d; return hit; }

    internal static void Tick()
    {
        if (_errors >= 3) return;
        try { Update(); }
        catch (Exception e) { _errors++; _log.LogError(e); try { CloseAll(); } catch { } }
    }

    static void Update()
    {
        bool c = Pressed(CharacterKey.Value, ref _charDown), b = Pressed(BagsKey.Value, ref _bagDown);
        if (c && (_character || CharacterOn.Value)) Set(!_character, _bags);
        if (b && (_bags || BagsOn.Value)) Set(_character, !_bags);
        if (Pressed(SkillsKey.Value, ref _skillsDown) && (_skills || SkillsOn.Value)) Set(_character, _bags, !_skills);
        if (Quests.On != null && Pressed(Quests.Key.Value, ref _handDown) && (_hand || Quests.On.Value)) Set(_character, _bags, null, !_hand);
        // Esc closes on release, so the same press does not also open the game's menu.
        bool esc = Held(0x1B), up = !esc && _escDown; _escDown = esc;
        if (!IsOpen)
        {
            HallTick();
            if (_sellErrors < 3) try { SellTick(up); } catch (Exception e) { _log.LogError(e); if (++_sellErrors == 3) _log.LogError("Sell by Filter is off for this session."); try { CloseSell(); } catch { } }
            return;
        }
        if (up || Hero.Current == null && !NoHero || _canvas == null) { CloseAll(); return; }
        if (Time.unscaledTime >= _nextRead) Refresh();
        foreach (var p in new[] { Doll, Bag, Book, Arts, Pick })
        {
            foreach (var w in p.Waits) { var s = IconStore.Get(w.Id); if (s != null) { w.Pic.sprite = s; w.Pic.enabled = true; w.Id = null; } }
            p.Waits.RemoveAll(w => w.Id == null);
        }
        if (_character) { Mirror.Tick(); ShowFigure(); }
        if (_grow < 1f && Pick.Root != null) { _grow = Mathf.Min(1f, _grow + Time.unscaledDeltaTime * 8f); Pick.Root.localScale = new Vector3(Scale, Scale * _grow, 1f); }

        bool down = Held(0x01), pressed = down && !_mouseDown; _mouseDown = down;
        if (!Mouse(out var m)) { _drag = null; _turning = false; return; }
        if (_drag != null)
        {
            _drag.Pos = m - _grab; Keep(_drag); _drag.Root.anchoredPosition = new Vector2(_drag.Pos.x, -_drag.Pos.y) * Scale;
            if (!down) { _drag.X.Value = _drag.Pos.x; _drag.Y.Value = _drag.Pos.y; _drag = null; }
            return;
        }
        if (_turning) { Mirror.Turn((_last.x - m.x) * .6f); _last = m; if (!down) _turning = false; return; }

        var top = Pick.Has(m) ? Pick : _order.LastOrDefault(p => p.Has(m)); Hot over = null; var at = top == null ? m : m - top.Pos;
        foreach (var p in new[] { Doll, Bag, Book, Arts, Pick }) foreach (var h in p.Hots) { bool on = p == top && h.R.Contains(at); if (on) over = h; h.Glow.enabled = on; }
        float wheel = Input.mouseScrollDelta.y; int step = wheel > 0f ? -1 : wheel < 0f ? 1 : 0;
        if (step != 0 && top == Bag) { Scroll(step); return; }
        if (step != 0 && top == Book) { int now = Mathf.Clamp(_bookScroll + step, 0, _bookLast); if (now != _bookScroll) { _bookScroll = now; Refresh(); } return; }
        if (step != 0 && top == Arts) { int now = Mathf.Clamp(_artScroll + step, 0, _artLast); if (now != _artScroll) { _artScroll = now; Refresh(); } return; }
        if (step != 0 && top == Pick) { int now = Mathf.Clamp(_pickScroll + step, 0, _pickLast); if (now != _pickScroll) { _pickScroll = now; Choose(); } return; }
        if (step != 0 && top == Doll && Body.Contains(at)) Mirror.Zoom(-step);
        if (over?.Cell != _over) { _over = over?.Cell; Tip(m); if (_tip != null) MoveTip(m); } else if (_tip != null) MoveTip(m);
        if (!pressed) return;
        var was = _slot; if (top != Pick && was != null) { ClosePick(); if (over == null) return; }
        if (over != null) { if (over.Click != null) { over.Click(); if (top == Doll && was != null && _slot == was) ClosePick(); if (IsOpen) Refresh(); } return; }    // the same slot again closes its list
        if (top == null || top == Pick) return;
        if (_order[^1] != top) { _order.Remove(top); _order.Add(top); top.Root.SetAsLastSibling(); }
        if (at.y < 56f) { _drag = top; _grab = at; _over = null; Tip(m); } else if (top == Doll && Body.Contains(at)) { _turning = true; _last = m; }
    }

    static void Keep(Panel p) { p.Pos.x = Mathf.Clamp(p.Pos.x, 80f - p.Size.x, Wide - 80f); p.Pos.y = Mathf.Clamp(p.Pos.y, 0f, High - 56f); }

    internal static void ResetPlaces() { if (Main.Tasks) Quests.ResetPlace(); foreach (var p in new[] { Doll, Bag, Book, Arts }) { p.X.Value = -1f; p.Y.Value = -1f; } if (IsOpen) Refresh(); }

    internal static void Set(bool character, bool bags, bool? skills = null, bool? hand = null)
    {
        bool was = IsOpen, arts = skills ?? _skills, only = hand ?? _hand;
        if (!was && (character || bags || arts || only))
        {
            if (!NoHero && (Hero.Current == null || AvalonCombatText.Menu.IsOpen)) return;
            var stack = UIStateStack.Instance;
            if (!NoHero && (stack == null || stack.State == null || !stack.State.IsMapInteractive)) return;     // another screen, a talk or a cutscene is up
            if (!Numbers.Ready()) return;
            if (_canvas == null) Build();
            _oldLock = Cursor.lockState; _oldVisible = Cursor.visible;
            if (stack != null) { _state = UIState.ModalState(HUDState.None); if (Pause.Value) _state = _state.WithPauseTime(); stack.PushState(_state, stack.Cast<IModel>()); }
            CloseSell(); if (_sheet != null) LeaveSheet(); _canvas.SetActive(true); _block.SetActive(true); _mouseDown = true;
        }
        if (_character && !character) { ClosePick(); Mirror.Close(); }
        _hand = only; _character = character; _bags = bags; if (arts && !_skills) { _order.Remove(Arts); _order.Add(Arts); } _skills = arts; _drag = null; _turning = false; if (_character && !NoHero) Mirror.Open();
        if (IsOpen) Refresh(); else if (was) Shut();
    }

    internal static void CloseAll() { if (IsOpen) Set(false, false, false, false); }

    static void Shut()
    {
        Clear(); if (_canvas != null) _canvas.SetActive(false);
        Cursor.lockState = _oldLock; Cursor.visible = _oldVisible;
        var state = _state; _state = null; var stack = UIStateStack.Instance; if (state != null && stack != null) stack.RemoveState(state);
    }

    internal static void HoldCursor()
    {
        if (!IsOpen) return;
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
    }

    // For the quest list, which keeps its own place on the screen: where the mouse is, from 0 to 1, and whether one of the windows is under it.
    internal static bool MouseAt(out Vector2 at, out bool down) { down = Held(0x01); bool ok = Mouse(out var m); at = new Vector2(m.x / Wide, m.y / High); return ok; }
    internal static bool Covers() => _drag != null || _turning || Mouse(out var m) && (Pick.Has(m) || _order.Any(p => p.Has(m)));

    static bool Mouse(out Vector2 m)
    {
        m = default; var w = GetForegroundWindow();
        if (!Application.isFocused || !GetCursorPos(out var p) || !ScreenToClient(w, ref p) || !GetClientRect(w, out var r) || r.R <= 0 || r.B <= 0) return false;
        m = new Vector2(p.X / (float)r.R * Wide, p.Y / (float)r.B * High); return true;
    }

    static void Scroll(int by) { int now = Mathf.Clamp(_scroll + by, 0, _lastRow); if (now != _scroll) { _scroll = now; Refresh(); } }

    // ---------- drawing ----------

    static void Build()
    {
        _canvas = new GameObject("BlunderQOLWindows") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_canvas);
        var c = _canvas.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 29000;
        var s = _canvas.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080);
        s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _canvas.AddComponent<GraphicRaycaster>();
        var block = Make("block", _canvas.transform).AddComponent<Image>(); _block = block.gameObject; block.color = Color.clear; block.raycastTarget = true;     // clicks stay out of the game
        block.rectTransform.anchorMin = Vector2.zero; block.rectTransform.anchorMax = Vector2.one; block.rectTransform.sizeDelta = Vector2.zero;
    }

    static GameObject Make(string n, Transform p) { var g = new GameObject(n) { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(p, false); g.AddComponent<RectTransform>(); return g; }

    static RectTransform Page(string n)
    {
        var rt = Make(n, _canvas.transform).GetComponent<RectTransform>(); Place(rt, new Rect(0, 0, 10, 10)); rt.localScale = Vector3.one * Scale; return rt;
    }

    static void Begin(Panel p, Vector2 size, Vector2 usual)
    {
        p.Clear(); p.Size = size; p.Pos = p.X != null && p.X.Value >= -5000f && p.Y.Value >= 0f ? new Vector2(p.X.Value, p.Y.Value) : usual; if (p != Pick) Keep(p);
        p.Root = _parent = Page(p.Name); p.Root.anchoredPosition = new Vector2(p.Pos.x, -p.Pos.y) * Scale; _in = p;
    }

    static void Place(RectTransform rt, Rect r) { rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1); rt.anchoredPosition = new Vector2(r.x, -r.y); rt.sizeDelta = new Vector2(r.width, r.height); }

    static Image Pic(Rect r, Sprite s, Color c, bool sliced = false)
    {
        var i = Make("i", _parent).AddComponent<Image>(); i.sprite = s; i.color = c; i.raycastTarget = false; if (sliced) i.type = Image.Type.Sliced; Place(i.rectTransform, r); return i;
    }

    static TextMeshProUGUI Label(Rect r, string s, Color c, float size, TextAlignmentOptions a = TextAlignmentOptions.Left, bool wrap = false, bool title = false)
    {
        var t = Make("t", _parent).AddComponent<TextMeshProUGUI>(); t.font = !title && s.Any(char.IsDigit) || wrap ? Numbers.DigitFont : Numbers.MenuFont; t.fontSize = size; t.color = c; t.text = s; t.alignment = a;
        t.raycastTarget = false; t.richText = wrap; t.enableWordWrapping = wrap; t.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
        float h = wrap ? r.height : Mathf.Max(r.height, size * 1.8f); Place(t.rectTransform, wrap ? r : new Rect(r.x, r.center.y - h / 2f, r.width, h)); return t;
    }

    static void AddHot(Rect r, Action click, Cell cell = null)
    {
        var g = Pic(r, Art.Plain, new Color(1f, .85f, .4f, .13f)); g.enabled = false; _in.Hots.Add(new Hot { R = r, Click = click, Glow = g, Cell = cell });
    }

    static void Clear()
    {
        Doll.Clear(); Bag.Clear(); Book.Clear(); Arts.Clear(); ClosePick(); if (_tip != null) UnityEngine.Object.Destroy(_tip.gameObject);
        _tip = null; _over = null; _figure = null; _stand = null;
    }

    static void ClosePick() { Pick.Clear(); _slot = null; _pickScroll = 0; }

    static void Refresh()
    {
        _nextRead = Time.unscaledTime + 1.5f; if (_drag != null || _turning) return;
        if (_tip != null) UnityEngine.Object.Destroy(_tip.gameObject); _tip = null; _over = null; _figure = null; _stand = null; Doll.Clear(); Bag.Clear(); Book.Clear(); Arts.Clear();
        foreach (var p in _order) { if (p == Doll && _character) Character(); if (p == Bag && _bags) Bags(); if (p == Book && _bags && _book) DrawBook(); if (p == Arts && _skills) DrawSkills(); }
        if (_slot != null) Choose();
    }

    static void Frame(Rect r, string title, Action close)
    {
        Pic(r, Art.Load("ui_smoke"), new Color(1, 1, 1, .97f)); Pic(new Rect(r.x - 6, r.y - 6, r.width + 12, r.height + 12), Art.Load("ui_frame", 124), Color.white, true); Pic(new Rect(r.x + 20, r.y + 40, r.width - 40, 20), Art.Load("ui_title"), Color.white);
        var t = Label(new Rect(r.x + 46, r.y + 10, 300, 34), title, Gold, 25, title: true); t.characterSpacing = 4f;
        var x = new Rect(r.xMax - 80, r.y + 11, 32, 32); Label(x, "X", Dim, 19, TextAlignmentOptions.Center); AddHot(x, close);
    }

    static string SlotArt(string slot) => "slot_" + (slot.StartsWith("Ring") ? "ring" : slot.StartsWith("Quick") ? "quick" : slot == "Main Hand" ? "main" : slot == "Off Hand" ? "off" : slot.ToLowerInvariant());

    static void Square(Rect r, Cell c, string empty)
    {
        Pic(r, Art.Box, c == null ? new Color(.7f, .7f, .7f, .8f) : Color.white, true);
        if (c == null) { if (empty != null) Pic(new Rect(r.x + 8, r.y + 8, r.width - 16, r.height - 16), Art.Load(SlotArt(empty)), new Color(1f, 1f, 1f, .6f)); return; }
        var tint = c.Tint; tint.a = .62f; Pic(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), Art.Under, tint);
        var p = Pic(new Rect(r.x + 5, r.y + 5, r.width - 10, r.height - 10), null, Color.white); p.preserveAspect = true; p.enabled = false;
        if (c.IconId != null) { var s = IconStore.Get(c.IconId); if (s != null) { p.sprite = s; p.enabled = true; } else _in.Waits.Add(new Wait { Pic = p, Id = c.IconId }); }
        else Label(new Rect(r.x + 4, r.y, r.width - 8, r.height), c.Name, Text, 11, TextAlignmentOptions.Center);
        tint.a = .9f; Pic(new Rect(r.x + 4, r.yMax - 6, r.width - 8, 2), Art.Plain, tint);
        if (c.Count > 1) { Label(new Rect(r.x + 3, r.yMax - 25, r.width - 7, 18), c.Count.ToString(), Color.black, 15, TextAlignmentOptions.Right); Label(new Rect(r.x + 2, r.yMax - 26, r.width - 7, 18), c.Count.ToString(), Color.white, 15, TextAlignmentOptions.Right); }
        AddHot(r, c.Click, c);
    }

    const float DollW = 640, DollH = 850, Cell64 = 64, Gap = 74;
    static readonly Rect Body = new(100, 64, DollW - 200, 7 * Gap + 54);

    static void Character()
    {
        Begin(Doll, new Vector2(DollW, DollH), new Vector2(50, Mathf.Max(10, (High - DollH) / 2f))); const float s = Cell64;
        Frame(new Rect(0, 0, DollW, DollH), "Character", () => Set(false, _bags)); var d = ReadSheet();
        TabButton(new Rect(DollW - 300, 11, 100, 32), "Gear", !_skills, () => Set(true, _bags, false)); TabButton(new Rect(DollW - 194, 11, 100, 32), "Skills", _skills, () => Set(true, _bags, !_skills));
        Pic(Body, Art.Box, new Color(.8f, .8f, .8f, .55f), true);
        var stand = Pic(new Rect(Body.center.x - 200, Body.y + 20, 400, 400), Figure, new Color(.62f, .56f, .45f, .35f)); _stand = stand.gameObject;
        _figure = Make("figure", _parent).AddComponent<RawImage>(); _figure.raycastTarget = false; Place(_figure.rectTransform, new Rect(Body.x + 3, Body.y + 3, Body.width - 6, Body.height - 6)); ShowFigure();
        void Slot(string n, float x, float y)
        {
            d.Worn.TryGetValue(n, out var c); var r = new Rect(x, y, s, s); Square(r, c, n); var open = (Action)(() => Open(n, r));
            if (c != null) _in.Hots[^1].Click = open; else AddHot(r, open, new Cell { Name = n, Tint = Gold, Details = () => "Empty. Click to see what fits." });
        }
        for (int i = 0; i < Gear.LeftSlots.Length; i++) Slot(Gear.LeftSlots[i], 20, Body.y + i * Gap);
        for (int i = 0; i < Gear.RightSlots.Length; i++) Slot(Gear.RightSlots[i], DollW - 20 - s, Body.y + i * Gap);
        for (int i = 0; i < 3; i++) Slot(Gear.HandSlots[i], Body.center.x - 32 + (i - 1) * Gap, Body.yMax - 10 - s);
        float y = Body.yMax + 14;
        if (d.Loadouts > 1)
        {
            Label(new Rect(24, y, 100, 30), "Loadout", Dim, 17);
            for (int i = 0; i < d.Loadouts; i++) { int n = i; var q = new Rect(110 + i * 46, y, 38, 30); Pic(q, Art.Box, i == d.Loadout ? Color.white : new Color(.6f, .6f, .6f), true); Label(q, (i + 1).ToString(), i == d.Loadout ? Gold : Text, 16, TextAlignmentOptions.Center); AddHot(q, () => d.Pick(n)); }
        }
        y += 42;
        for (int i = 0; i < d.Stats.Count; i++)
        {
            float x = 24 + i % 2 * 304, yy = y + i / 2 * 27; Label(new Rect(x, yy, 150, 28), d.Stats[i].Item1, Dim, 17); Label(new Rect(x + 140, yy, 146, 28), d.Stats[i].Item2, Text, 17, TextAlignmentOptions.Right);
        }
    }

    // The drawn figure stands in until the 3D one has loaded.
    static void ShowFigure()
    {
        if (_figure == null) return; var t = Mirror.Picture; _figure.texture = t; _figure.enabled = t != null; if (_stand != null && _stand.activeSelf != (t == null)) _stand.SetActive(t == null);
        if (t == null) return;
        float want = (Body.width - 6) / (Body.height - 6), have = t.width / (float)t.height;       // fill the frame without stretching
        _figure.uvRect = have > want ? new Rect((1f - want / have) / 2f, 0f, want / have, 1f) : new Rect(0f, (1f - have / want) / 2f, 1f, have / want);
    }

    static Rect _slotAt;
    internal static void Open(string slot, Rect at) { if (_slot == slot) { ClosePick(); return; } _slot = slot; _slotAt = at; _pickScroll = 0; _grow = .05f; }

    static void Choose()
    {
        const float w = 400, h = 50; const int most = 9; var list = ReadChoices(_slot); ReadSheet().Worn.TryGetValue(_slot, out var worn);
        int rows = Mathf.Clamp(list.Count, 1, most); _pickLast = Mathf.Max(0, list.Count - most); _pickScroll = Mathf.Clamp(_pickScroll, 0, _pickLast); float head = worn != null ? 48 + h : 48, tall = head + rows * h + (_pickLast > 0 ? 34 : 12);
        var at = Doll.Pos + new Vector2(_slotAt.xMax + 8, _slotAt.y); if (at.x + w > Wide - 8) at.x = Doll.Pos.x + _slotAt.x - w - 8; at.y = Mathf.Clamp(at.y, 8, Mathf.Max(8, High - tall - 8));
        Begin(Pick, new Vector2(w, tall), at); Pick.Root.localScale = new Vector3(Scale, Scale * _grow, 1f);
        var r = new Rect(0, 0, w, tall); Pic(r, Art.Plain, new Color(.03f, .03f, .035f, .97f)); Pic(r, Art.Box, Color.white, true); Label(new Rect(16, 8, w - 32, 32), _slot, Gold, 20, title: true);
        string name = _slot;
        if (worn != null) Row(new Rect(8, 44, w - 16, h - 4), new Cell { Name = "Take off " + worn.Name, IconId = worn.IconId, Tint = Dim, Count = 1, Details = worn.Details, Click = () => { Gear.TakeOff(name); ClosePick(); } });
        if (list.Count == 0) Label(new Rect(18, head, w - 36, h), worn != null ? "Nothing else fits here" : "Nothing in your backpack fits here", Dim, 17);
        for (int i = 0; i < rows && _pickScroll + i < list.Count; i++)
        {
            var c = list[_pickScroll + i]; var put = c.Click; var copy = new Cell { Name = c.Name, IconId = c.IconId, Tint = c.Tint, Count = c.Count, Worn = c.Worn, Details = c.Details, Versus = c.Versus, Click = () => { put?.Invoke(); ClosePick(); } };
            Row(new Rect(8, head + i * h, w - 16, h - 4), copy);
        }
        if (_pickLast > 0) Label(new Rect(16, tall - 32, w - 32, 26), $"{_pickScroll + 1} to {_pickScroll + rows} of {list.Count}, scroll for more", Dim, 14, TextAlignmentOptions.Center);
    }

    static void Row(Rect r, Cell c)
    {
        var p = Pic(new Rect(r.x + 4, r.y + 2, r.height - 4, r.height - 4), null, Color.white); p.preserveAspect = true; p.enabled = false;
        if (c.IconId != null) { var s = IconStore.Get(c.IconId); if (s != null) { p.sprite = s; p.enabled = true; } else _in.Waits.Add(new Wait { Pic = p, Id = c.IconId }); }
        Label(new Rect(r.x + r.height + 10, r.y, r.width - r.height - 60, r.height), c.Name, c.Tint, 17); if (c.Count > 1) Label(new Rect(r.xMax - 60, r.y, 52, r.height), c.Count.ToString(), Text, 16, TextAlignmentOptions.Right);
        if (c.Worn) Pic(new Rect(r.xMax - 30, r.y + 12, 20, 20), Art.Check, Gold);
        AddHot(r, c.Click, c);
    }

    static readonly (Sort, string)[] Tabs = { (Sort.All, "All"), (Sort.Weapons, "Weapons"), (Sort.Armor, "Armor"), (Sort.Supplies, "Supplies"), (Sort.Crafting, "Crafting"), (Sort.Books, "Books"), (Sort.Other, "Other") };

    static void Bags()
    {
        const int cols = 12, rows = 10; const float s = 64, gap = 68, w = cols * gap + 40, h = rows * gap + 204;
        Begin(Bag, new Vector2(w, h), new Vector2(Mathf.Max(_character ? 700 : 10, Wide - w - 50), Mathf.Max(10, (High - h) / 2f))); var r = new Rect(0, 0, w, h);
        Frame(r, "Backpack", () => Set(_character, false)); var (all, foot) = ReadBag();
        for (int i = 0; i < Tabs.Length; i++)
        {
            var (sort, name) = Tabs[i]; var q = new Rect(r.x + 20 + i * 104, r.y + 58, 98, 32); bool on = _sort == sort;
            TabButton(q, name, on, () => { _sort = sort; _scroll = 0; });
        }
        var show = _sort == Sort.All ? all : all.Where(c => c.Sort == _sort).ToList();
        _lastRow = Mathf.Max(0, (show.Count + cols - 1) / cols - rows); _scroll = Mathf.Clamp(_scroll, 0, _lastRow);
        for (int i = 0; i < cols * rows; i++)
        {
            int n = _scroll * cols + i; var c = n < show.Count ? show[n] : null; var q = new Rect(r.x + 22 + i % cols * gap, r.y + 102 + i / cols * gap, s, s);
            Square(q, c, null); if (c != null && c.Worn) Pic(new Rect(q.x + 3, q.y + 3, 20, 20), Art.Check, Gold);
        }
        float y = r.yMax - 64; Label(new Rect(r.x + 20, y, 140, 34), foot, Gold, 22, title: true);
        var (now, most, coins) = ReadLoad(); WeightBar(new Rect(r.x + 160, y + 2, 316, 30), now, most); CoinPile(new Rect(r.x + 488, r.yMax - 98, 112, 84), coins); Label(new Rect(r.x + 608, y, 140, 34), coins.ToString("#,0"), Gold, 22, title: true);
        AddHot(new Rect(r.x + 484, r.yMax - 98, 262, 86), () => { _book = !_book; if (_book) { _order.Remove(Book); _order.Add(Book); } });      // opens the ledger
        if (_lastRow > 0)
        {
            Arrow(new Rect(r.xMax - 134, y, 38, 34), true, _scroll > 0, () => Scroll(-rows)); Arrow(new Rect(r.xMax - 90, y, 38, 34), false, _scroll < _lastRow, () => Scroll(rows));
        }
    }

    internal static Func<(float, float, int)> ReadLoad = Gear.Load;

    // Loose coins, then stacks, a hoard, and at last gold bars.
    static readonly int[] Riches = { 1, 50, 150, 400, 1000, 2500, 5000, 10000, 25000, 50000 }; static readonly Sprite[] _piles = new Sprite[10];
    static void CoinPile(Rect r, int coins)
    {
        int n = Riches.Count(least => coins >= least) - 1; if (n < 0) return;
        if (_piles[n] == null) { var t = AvalonClock.ClockBehaviour.Tex($"coins{n + 1}.png"); _piles[n] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f)); _piles[n].hideFlags = HideFlags.HideAndDontSave; }
        Pic(r, _piles[n], Color.white);
    }

    // Green with room to spare, yellow when it is getting full, red at the limit.
    static void WeightBar(Rect r, float now, float most)
    {
        float full = most > 0f ? now / most : 1f; Color green = new(.27f, .62f, .25f), yellow = new(.85f, .68f, .15f), red = new(.75f, .16f, .13f);
        var c = full < .7f ? Color.Lerp(green, yellow, (full - .4f) / .3f) : Color.Lerp(yellow, red, (full - .7f) / .3f);
        Pic(new Rect(r.x, r.y + 3, 24, 24), Art.Weight, c); var bar = new Rect(r.x + 32, r.y, r.width - 32, r.height); Pic(bar, Art.Box, Color.white, true);
        float w = (bar.width - 8) * Mathf.Clamp01(full); Pic(new Rect(bar.x + 4, bar.y + 4, w, bar.height - 8), Art.Plain, c); Pic(new Rect(bar.x + 4, bar.y + 4, w, (bar.height - 8) * .4f), Art.Plain, new Color(1f, 1f, 1f, .16f));
        for (int i = 1; i < 4; i++) Pic(new Rect(bar.x + 4 + (bar.width - 8) * i / 4f, bar.y + 4, 1, bar.height - 8), Art.Plain, new Color(0, 0, 0, .45f));
        var text = $"{now:0.#} / {most:0.#}"; Label(new Rect(bar.x + 1, bar.y + 1, bar.width, bar.height), text, Color.black, 17, TextAlignmentOptions.Center); Label(bar, text, Color.white, 17, TextAlignmentOptions.Center);
    }

    static void Arrow(Rect q, bool up, bool on, Action a)
    {
        Pic(q, Art.Box, on ? Color.white : new Color(.6f, .6f, .6f), true); var i = Pic(new Rect(q.x + 10, q.y + 8, 18, 18), Art.Arrow, on ? Gold : Dim);
        if (up) { i.rectTransform.pivot = new Vector2(.5f, .5f); i.rectTransform.anchoredPosition = new Vector2(q.x + 19, -(q.y + 17)); i.rectTransform.localEulerAngles = new Vector3(0, 0, 180); }
        if (on) AddHot(q, a);
    }

    static float _tipH, _tipW; const float TipW = 360;

    // What the mouse is over, and beside it what is worn in that place now.
    static void Tip(Vector2 m)
    {
        if (_tip != null) UnityEngine.Object.Destroy(_tip.gameObject); _tip = null; if (_over == null) return;
        _tip = _parent = Page("tip"); _tipW = TipW; _tipH = Card(0, _over, null);
        var now = _over.Versus?.Invoke(); if (now == null) return;
        _tipH = Mathf.Max(_tipH, Card(TipW + 8, now, "Wearing now")); _tipW = 2 * TipW + 8;
    }

    static float Card(float x, Cell c, string head)
    {
        string text = c.Details == null ? "" : c.Details(); float y = head == null ? 0 : 22;
        var back = Pic(new Rect(x, 0, TipW, 10), Art.Plain, new Color(.03f, .03f, .035f, .97f)); var edge = Pic(new Rect(x, 0, TipW, 10), Art.Box, Color.white, true);
        if (head != null) Label(new Rect(x + 16, 8, TipW - 32, 22), head, Dim, 15);
        var tint = c.Tint; tint.a = 1f; Label(new Rect(x + 16, 10 + y, TipW - 32, 30), c.Name, tint, 20);
        var body = Label(new Rect(x + 16, 48 + y, TipW - 32, 400), text, Text, 16, TextAlignmentOptions.TopLeft, true);
        float h = 62 + y + body.GetPreferredValues(text, TipW - 32, 0).y; back.rectTransform.sizeDelta = edge.rectTransform.sizeDelta = new Vector2(TipW, h); return h;
    }

    static void MoveTip(Vector2 m)
    {
        float x = m.x + 24, y = m.y + 18; if (x + _tipW > Wide - 8) x = m.x - _tipW - 12; if (x < 8) x = 8; if (y + _tipH > High - 8) y = High - 8 - _tipH;
        _tip.anchoredPosition = new Vector2(x, -y) * Scale;
    }

    // A standing figure, drawn in code, behind the gear.
    static Sprite Figure => Art.Make("figure", 256, (x, y) =>
    {
        float ax = Mathf.Abs(x);
        float d = Mathf.Sqrt(x * x + (y - .72f) * (y - .72f) * .8f) - .115f;                                       // head
        d = Mathf.Min(d, Art.Line(ax, y, 0f, .6f, 0f, .5f) - .05f);                                                 // neck
        d = Mathf.Min(d, Mathf.Max(Mathf.Abs(y - .2f) - .3f, ax - Mathf.Lerp(.15f, .25f, Mathf.Clamp01((y + .1f) / .55f))) - .02f);   // body
        d = Mathf.Min(d, Mathf.Min(Art.Line(ax, y, .25f, .43f, .35f, .08f) - .062f, Art.Line(ax, y, .35f, .08f, .41f, -.22f) - .048f));   // arms
        d = Mathf.Min(d, Mathf.Min(Art.Line(ax, y, .1f, -.1f, .13f, -.5f) - .082f, Art.Line(ax, y, .13f, -.5f, .15f, -.9f) - .058f));     // legs
        d = Mathf.Min(d, Art.Line(ax, y, .15f, -.92f, .2f, -.94f) - .05f);
        return new Color(1f, 1f, 1f, Mathf.Clamp01(.5f - d * 90f));
    });
}

public class WindowsBehaviour : MonoBehaviour
{
    public WindowsBehaviour(IntPtr p) : base(p) { }
    void Update() { Mirror.Connect(); Windows.Tick(); Ledger.Tick(); }
    void LateUpdate() => Windows.HoldCursor();
}
