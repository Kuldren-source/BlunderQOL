using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Awaken.TG.Main.UI.HUD;
using Awaken.TG.MVC;
using Awaken.TG.MVC.UI.Handlers.States;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AvalonCombatText;

public class CombatTextBehaviour : MonoBehaviour
{
    public CombatTextBehaviour(IntPtr p) : base(p) { }
    float _next; DateTime _stamp;

    void Update() => Hooks.Safely(() =>
    {
        if (Time.unscaledTime >= _next && !Menu.IsOpen)
        {
            _next = Time.unscaledTime + 2f;
            var s = File.GetLastWriteTimeUtc(Plugin.Cfg.ConfigFilePath);
            if (_stamp != default && s != _stamp) Plugin.Cfg.Reload();
            _stamp = s;
        }
        Hits.Update(); Menu.Update();
    });

    void LateUpdate() => Hooks.Safely(() => { Menu.HoldCursor(); Numbers.Draw(); });
}

// The settings menu. Mouse and keys come from Windows directly, so it does not depend on how the game has set up its own input.
internal static class Menu
{
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RC { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out PT p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr w, ref PT p);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w, out RC r);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

    class Hot { internal Rect R; internal Action Click; internal Action<float> Drag; internal Image Glow; }

    const float W = 1240, H = 960, Left = 30, Col = 270;
    static readonly Color Gold = new(1f, .82f, 0f), Text = new(.93f, .91f, .86f), Off = new(.45f, .43f, .4f);

    internal static bool IsOpen { get; private set; }
    internal static Vector2 PreviewPoint;

    static GameObject _canvas; static RectTransform _panel, _page, _popup;
    static readonly List<Hot> _hots = new(), _popHots = new();
    static List<Hot> _into; static RectTransform _parent;
    static Hot _drag; static bool _mouseDown, _keyDown, _escDown, _filters, _dirty; static float _nextSample; static int _sample, _scrollA, _scrollB;
    static UIState _state; static CursorLockMode _oldLock; static bool _oldVisible;
    static List<string> _fonts = new();

    static bool Held(int vk) => vk > 0 && Application.isFocused && (GetAsyncKeyState(vk) & 0x8000) != 0;
    static bool Pressed(int vk, ref bool was) { bool d = Held(vk), hit = d && !was; was = d; return hit; }

    internal static void Update()
    {
        bool key = Pressed(Plugin.MenuKey.Value, ref _keyDown), esc = Pressed(0x1B, ref _escDown);
        if (key || esc && IsOpen) { if (IsOpen) Close(); else Open(); return; }
        if (!IsOpen) return;
        if (_canvas == null) { IsOpen = false; return; }
        Samples();
        bool down = Held(0x01), pressed = down && !_mouseDown, released = !down && _mouseDown; _mouseDown = down;
        if (!Mouse(out var m)) return;
        var hots = _popup != null ? _popHots : _hots; Hot over = null;
        foreach (var h in hots) { bool on = h.R.Contains(m); if (on) over = h; if (h.Glow != null) h.Glow.enabled = on; }
        if (pressed)
        {
            if (over == null) { if (_popup != null) ClosePopup(); }
            else if (over.Drag != null) _drag = over;
            else { over.Click(); _dirty = true; return; }
        }
        if (_drag != null && down) { _drag.Drag(Mathf.Clamp01((m.x - _drag.R.x) / _drag.R.width)); _dirty = true; }
        if (released) _drag = null;
    }

    internal static void Open()
    {
        if (!Numbers.Ready()) return;
        if (_canvas == null) Build();
        _fonts = Numbers.Fonts().Select(f => f.name).ToList();
        IsOpen = true; _drag = null; _mouseDown = true; _nextSample = 0f; _dirty = false;
        _oldLock = Cursor.lockState; _oldVisible = Cursor.visible;
        try
        {
            // The game's own way of saying a window is open: stops the hero attacking or turning, pauses, and frees the cursor.
            var stack = UIStateStack.Instance;
            if (stack != null) { _state = UIState.ModalState(HUDState.None).WithPauseTime(); stack.PushState(_state, stack.Cast<IModel>()); }
        }
        catch (Exception e) { _state = null; Plugin.L.LogWarning("Could not pause the game for the menu: " + e.Message); }
        _canvas.SetActive(true); Numbers.Root.GetComponent<Canvas>().sortingOrder = 30001; Refresh();
        Plugin.L.LogInfo("Menu opened");
    }

    static void Close()
    {
        IsOpen = false; ClosePopup(); _canvas.SetActive(false); Numbers.ClearPreview(); Numbers.Root.GetComponent<Canvas>().sortingOrder = 1;
        Cursor.lockState = _oldLock; Cursor.visible = _oldVisible;
        try { var stack = UIStateStack.Instance; if (_state != null && stack != null) stack.RemoveState(_state); }
        finally { _state = null; if (_dirty) Plugin.Cfg.Save(); }
    }

    internal static void HoldCursor()
    {
        if (!IsOpen) return;
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
    }

    // Mouse in panel coordinates: origin top left, y down.
    static bool Mouse(out Vector2 m)
    {
        m = default; var w = GetForegroundWindow();
        if (!Application.isFocused || !GetCursorPos(out var p) || !ScreenToClient(w, ref p) || !GetClientRect(w, out var r) || r.R <= 0 || r.B <= 0) return false;
        float width = 1080f * Screen.width / Mathf.Max(1, Screen.height);
        m = new Vector2(p.X / (float)r.R * width - (width - W) / 2f, p.Y / (float)r.B * 1080f - (1080f - H) / 2f);
        return true;
    }

    static void Build()
    {
        _canvas = new GameObject("AvalonCombatTextMenu") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_canvas);
        var c = _canvas.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 30000;
        var s = _canvas.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080);
        s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 1f;
        _canvas.AddComponent<GraphicRaycaster>();     // keeps clicks from reaching game windows underneath
        var shade = Make("shade", _canvas.transform).AddComponent<Image>(); shade.color = new Color(0, 0, 0, .35f); shade.raycastTarget = true;
        shade.rectTransform.anchorMin = Vector2.zero; shade.rectTransform.anchorMax = Vector2.one; shade.rectTransform.sizeDelta = Vector2.zero;
        var bg = Make("panel", _canvas.transform).AddComponent<Image>(); bg.sprite = Art.Box; bg.type = Image.Type.Sliced; bg.raycastTarget = false;
        _panel = bg.rectTransform; _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(.5f, .5f); _panel.sizeDelta = new Vector2(W, H);
    }

    static GameObject Make(string n, Transform p) { var g = new GameObject(n) { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(p, false); g.AddComponent<RectTransform>(); return g; }

    static RectTransform Page(string n)
    {
        var rt = Make(n, _panel).GetComponent<RectTransform>(); Place(rt, new Rect(0, 0, W, H)); return rt;
    }

    static void Place(RectTransform rt, Rect r)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1); rt.anchoredPosition = new Vector2(r.x, -r.y); rt.sizeDelta = new Vector2(r.width, r.height);
    }

    static Image Pic(Rect r, Sprite s, Color c, bool sliced = false)
    {
        var i = Make("i", _parent).AddComponent<Image>(); i.sprite = s; i.color = c; i.raycastTarget = false; if (sliced) i.type = Image.Type.Sliced; Place(i.rectTransform, r); return i;
    }

    static TextMeshProUGUI Label(Rect r, string s, Color c, float size = 18, TextAlignmentOptions a = TextAlignmentOptions.Left)
    {
        var t = Make("t", _parent).AddComponent<TextMeshProUGUI>(); t.font = s.Length > 0 && (char.IsDigit(s[0]) || s.All(c => !char.IsLetter(c))) ? Numbers.DigitFont : Numbers.MenuFont; t.fontSize = size; t.color = c; t.text = s; t.alignment = a;
        t.raycastTarget = false; t.enableWordWrapping = false; t.richText = false; t.overflowMode = TextOverflowModes.Ellipsis; 
        float h = Mathf.Max(r.height, size * 1.8f); Place(t.rectTransform, new Rect(r.x, r.center.y - h / 2f, r.width, h));   // too low a box makes the text vanish
        return t;
    }

    static void AddHot(Rect r, Action click, Action<float> drag = null)
    {
        var g = click == null ? null : Pic(r, Art.Plain, new Color(1f, .85f, .4f, .08f)); if (g != null) g.enabled = false;
        _into.Add(new Hot { R = r, Click = click, Drag = drag, Glow = g });
    }

    static void Check(float x, float y, string label, ConfigEntry<bool> e, bool on = true, Action after = null)
    {
        Pic(new Rect(x, y, 26, 26), Art.Box, on ? Color.white : new Color(.6f, .6f, .6f), true);
        if (e.Value) Pic(new Rect(x + 1, y - 3, 28, 28), Art.Check, on ? Gold : Off);
        Label(new Rect(x + 34, y - 2, Col - 40, 30), label, on ? Text : Off);
        if (on) AddHot(new Rect(x, y - 2, Col - 14, 30), () => { e.Value = !e.Value; after?.Invoke(); Refresh(); });
    }

    static void Drop(float x, float y, string label, string value, Func<List<(string, Action)>> items, bool on = true)
    {
        Label(new Rect(x + 2, y, Col - 20, 20), label, on ? Gold : Off, 15);
        var r = new Rect(x, y + 20, Col - 20, 32);
        Pic(r, Art.Box, on ? Color.white : new Color(.6f, .6f, .6f), true);
        Label(new Rect(x + 10, y + 20, Col - 62, 32), value, on ? Text : Off, 17, TextAlignmentOptions.Right);
        Pic(new Rect(x + Col - 47, y + 27, 18, 18), Art.Arrow, on ? Gold : Off);
        if (on) AddHot(r, () => Popup(r, items()));
    }

    static void EnumDrop<T>(float x, float y, string label, ConfigEntry<T> e, bool on = true) where T : struct, Enum =>
        Drop(x, y, label, Nice(e.Value), () => Enum.GetValues<T>().Select(v => (Nice(v), (Action)(() => e.Value = v))).ToList(), on);

    static string Nice<T>(T v) => v switch
    {
        Motion.VerticalUp => "Vertical Up", Motion.VerticalDown => "Vertical Down",
        NumberStyle.Full => "126307", NumberStyle.Commas => "126,307", NumberStyle.Short => "126k", _ => v.ToString()
    };

    static void Popup(Rect at, List<(string, Action)> items)
    {
        ClosePopup(); _popup = Page("popup"); _parent = _popup; _into = _popHots;
        const float h = 28; int rows = Mathf.Min(items.Count, 14), cols = (items.Count + rows - 1) / Mathf.Max(1, rows);
        float y = Mathf.Min(at.yMax + 2, H - 14 - rows * h), x = Mathf.Min(at.x, W - 12 - cols * at.width);
        Pic(new Rect(x - 4, y - 4, cols * at.width + 8, rows * h + 8), Art.Plain, new Color(.04f, .04f, .045f, 1f));
        Pic(new Rect(x - 4, y - 4, cols * at.width + 8, rows * h + 8), Art.Box, Color.white, true);
        for (int i = 0; i < items.Count; i++)
        {
            var (name, act) = items[i]; var r = new Rect(x + i / rows * at.width, y + i % rows * h, at.width, h);
            Label(new Rect(r.x + 10, r.y, r.width - 20, h), name, Text, 17); AddHot(r, () => { act(); ClosePopup(); Refresh(); });
        }
    }

    static void ClosePopup() { if (_popup != null) UnityEngine.Object.Destroy(_popup.gameObject); _popup = null; _popHots.Clear(); }

    static void Slider(float x, float y, float w, string label, ConfigEntry<float> e, float step, string format = "0.##")
    {
        var range = (AcceptableValueRange<float>)e.Description.AcceptableValues; float a = range.MinValue, b = range.MaxValue;
        var c = System.Globalization.CultureInfo.InvariantCulture;
        Label(new Rect(x, y, w, 20), label, Gold, 16, TextAlignmentOptions.Center);
        Pic(new Rect(x, y + 25, w, 8), Art.Box, Color.white, true);
        Label(new Rect(x, y + 36, 60, 20), a.ToString(format, c), Text, 14); Label(new Rect(x + w - 60, y + 36, 60, 20), b.ToString(format, c), Text, 14, TextAlignmentOptions.Right);
        Pic(new Rect(x + w / 2 - 45, y + 36, 90, 22), Art.Box, Color.white, true);
        var value = Label(new Rect(x + w / 2 - 45, y + 36, 90, 22), "0", Text, 15, TextAlignmentOptions.Center);
        var knob = Pic(new Rect(0, y + 18, 22, 22), Art.Knob, Color.white);
        void Show() { value.text = e.Value.ToString(format, c); knob.rectTransform.anchoredPosition = new Vector2(x + (e.Value - a) / (b - a) * w - 11, -(y + 18)); }
        Show();
        AddHot(new Rect(x, y + 14, w, 30), null, f => { e.Value = Mathf.Clamp(Mathf.Round(Mathf.Lerp(a, b, f) / step) * step, a, b); Show(); });
    }

    static void Group(float y, float h, string title)
    {
        Label(new Rect(Left + 14, y - 24, 400, 24), title, Gold, 17); Pic(new Rect(Left, y, W - 2 * Left, h), Art.Box, new Color(1, 1, 1, .8f), true);
    }

    static void Refresh()
    {
        if (_page != null) UnityEngine.Object.Destroy(_page.gameObject);
        _hots.Clear(); _drag = null; _page = _parent = Page("page"); _into = _hots;
        Label(new Rect(Left, 14, 500, 40), "Combat Text", Gold, 28);
        Tab(W - 420, "Options", false); Tab(W - 280, "Filters", true);
        Pic(new Rect(W - 130, 18, 100, 34), Art.Box, Color.white, true); Label(new Rect(W - 130, 18, 100, 34), "Close", Gold, 18, TextAlignmentOptions.Center); AddHot(new Rect(W - 130, 18, 100, 34), Close);
        if (_filters) FilterPage(); else OptionPage();
    }

    static void Tab(float x, string name, bool filters)
    {
        bool on = _filters == filters; Pic(new Rect(x, 18, 130, 34), Art.Box, on ? Color.white : new Color(.6f, .6f, .6f), true);
        Label(new Rect(x, 18, 130, 34), name, on ? Gold : Text, 18, TextAlignmentOptions.Center); AddHot(new Rect(x, 18, 130, 34), () => { _filters = filters; Refresh(); });
    }

    static float C(int i) => Left + 18 + i * Col;

    static void OptionPage()
    {
        // Preview, top right
        var pv = new Rect(W - 480, 66, 450, 196); Pic(pv, Art.Box, new Color(1, 1, 1, .9f), true); Label(new Rect(pv.x + 12, pv.y + 6, 200, 22), "Preview", Off, 15);
        float width = 1080f * Screen.width / Mathf.Max(1, Screen.height);
        PreviewPoint = new Vector2((width - W) / 2f + pv.center.x, 1080f - ((1080f - H) / 2f + pv.center.y + 78f));

        bool any = Plugin.Personal.Value || Plugin.PersonalOnly.Value;
        Check(C(0), 74, "Enable", Plugin.Enabled); Check(C(1), 74, "Damage Over Time", Plugin.Dots);
        Check(C(0), 108, "Display Overkill", Plugin.Overkill); Check(C(1), 108, "Others' Damage", Plugin.Others);
        Check(C(0), 142, "Personal Text", Plugin.Personal, true, () => { if (!Plugin.Personal.Value) Plugin.PersonalOnly.Value = false; });
        Check(C(1), 142, "Personal Text Only", Plugin.PersonalOnly, any);
        Slider(C(0), 188, 500, "Damage Over Time: seconds per tick", Plugin.Tick, .25f);

        Group(296, 262, "Animations");
        Slider(C(0), 304, W - 2 * Left - 36, "Animation Speed", Plugin.Speed, .05f);
        EnumDrop(C(0), 372, "Abilities", Plugin.Ability); EnumDrop(C(1), 372, "Criticals", Plugin.AbilityCrit); EnumDrop(C(2), 372, "Block/Parry", Plugin.Avoided); EnumDrop(C(3), 372, "Damage Over Time", Plugin.Dot, Plugin.Dots.Value);
        EnumDrop(C(0), 430, "Weapons", Plugin.Weapon); EnumDrop(C(1), 430, "Criticals", Plugin.WeaponCrit);
        Check(C(2), 453, "Embiggen Crits", Plugin.BigCrits); Check(C(3), 453, "Shrink Small Hits", Plugin.SmallHits);
        Slider(C(0), 492, W - 2 * Left - 36, "Crit Size", Plugin.CritScale, .1f);

        Group(590, 354, "Appearance/Offsets");
        Drop(C(0), 598, "Font", Plugin.Font.Value == "" ? "Game default" : Plugin.Font.Value,
            () => new[] { ("Game default", (Action)(() => SetFont(""))) }.Concat(_fonts.Select(f => (f, (Action)(() => SetFont(f))))).ToList());
        EnumDrop(C(1), 598, "Outline", Plugin.Edge); EnumDrop(C(2), 598, "Numbers", Plugin.Style); Check(C(3), 621, "Text Shadow", Plugin.Shadow);
        Check(C(0), 664, "Use Damage Type Color", Plugin.TypeColor);
        bool dc = !Plugin.TypeColor.Value; var sw = new Rect(C(1), 664, 26, 26);
        Pic(sw, Art.Plain, Color.white); var col = Numbers.Parse(Plugin.DefaultColor.Value); if (!dc) col *= .55f; col.a = 1f; Pic(new Rect(sw.x + 2, sw.y + 2, 22, 22), Art.Plain, col);
        Label(new Rect(C(1) + 34, 662, 200, 30), "Default Color", dc ? Text : Off);
        if (dc) AddHot(new Rect(C(1), 662, Col - 14, 30), () => Popup(new Rect(C(1), 662, Col - 20, 30), Colors.Select(x => (x.Item1, (Action)(() => Plugin.DefaultColor.Value = x.Item2))).ToList()));
        Check(C(2), 664, "Ability Icons", Plugin.Icons);
        float half = (W - 2 * Left - 36 - 40) / 2f, x2 = C(0) + half + 40;
        Slider(C(0), 704, half, "Text Size", Plugin.Size, 1f); Slider(x2, 704, half, "Icon Size", Plugin.IconSize, .05f);
        Slider(C(0), 780, half, "X Offset", Plugin.X, 1f); Slider(x2, 780, half, "Y Offset", Plugin.Y, 1f);
        Slider(C(0), 856, half, "Opacity", Plugin.Opacity, .05f);
    }

    static readonly (string, string)[] Colors = { ("Yellow", "FFEB00"), ("White", "FFFFFF"), ("Gold", "FFC23D"), ("Orange", "FF8A1F"), ("Red", "FF4040"), ("Pink", "FF85D5"), ("Purple", "C07BFF"), ("Blue", "6FA8FF"), ("Cyan", "5CF0FF"), ("Green", "6BEB4E") };

    static void SetFont(string f) { Plugin.Font.Value = f; Numbers.Ready(); }

    static void FilterPage()
    {
        PreviewPoint = new Vector2(-2000, 0);
        Check(C(0), 74, "Enable", Plugin.Filters);
        Label(new Rect(C(0), 106, W - 80, 28), "Things you have hit since starting the game appear here. Untick one to hide its numbers.", Text, 17);
        float w = (W - 2 * Left - 40) / 2f;
        ListBox(Left, w, "Abilities and weapons", Plugin.HiddenAbilities, Hits.SeenAbilities, _scrollA, d => _scrollA += d);
        ListBox(Left + w + 40, w, "Enemies", Plugin.HiddenEnemies, Hits.SeenEnemies, _scrollB, d => _scrollB += d);
    }

    static void ListBox(float x, float w, string title, ConfigEntry<string> hidden, List<string> seen, int scroll, Action<int> move)
    {
        const int rows = 20; const float top = 176, h = 34; bool on = Plugin.Filters.Value;
        Label(new Rect(x + 4, 148, w, 24), title, on ? Gold : Off, 17); Pic(new Rect(x, top, w, rows * h + 16), Art.Box, Color.white, true);
        var off = hidden.Value.Split(';').Select(s => s.Trim()).Where(s => s != "").ToList();
        var all = off.Concat(seen.Where(s => !Hits.Has(hidden.Value, s))).OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
        if (all.Count == 0) Label(new Rect(x + 14, top + 10, w - 28, h), "Nothing yet", Off);
        scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, (all.Count - 1) / rows));
        for (int i = 0; i < rows && scroll * rows + i < all.Count; i++)
        {
            var name = all[scroll * rows + i]; bool shown = !Hits.Has(hidden.Value, name); float y = top + 8 + i * h;
            Pic(new Rect(x + 12, y + 4, 26, 26), Art.Box, Color.white, true); if (shown) Pic(new Rect(x + 13, y + 1, 28, 28), Art.Check, on ? Gold : Off);
            Label(new Rect(x + 48, y, w - 60, h), name, on && shown ? Text : Off);
            if (on) AddHot(new Rect(x + 8, y, w - 16, h), () => { hidden.Value = string.Join(";", shown ? off.Append(name) : off.Where(o => !o.Equals(name, StringComparison.OrdinalIgnoreCase))); Refresh(); });
        }
        float by = top + rows * h + 24;
        if (scroll > 0) Button(x, by, "Previous", () => { move(-1); Refresh(); });
        if ((scroll + 1) * rows < all.Count) Button(x + w - 120, by, "Next", () => { move(1); Refresh(); });
    }

    static void Button(float x, float y, string s, Action a)
    {
        var r = new Rect(x, y, 120, 32); Pic(r, Art.Box, Color.white, true); Label(r, s, Gold, 17, TextAlignmentOptions.Center); AddHot(r, a);
    }

    // A rolling sample of every kind of number, so each setting shows its effect at once.
    static void Samples()
    {
        if (_filters || Time.unscaledTime < _nextSample) return;
        _nextSample = Time.unscaledTime + .55f;
        var (v, kind, crit, el) = (_sample++ % 7) switch
        {
            0 => (48f, Kind.Weapon, false, Element.Physical), 1 => (6f, Kind.Dot, false, Element.Bleed), 2 => (1263f, Kind.Ability, true, Element.Fire), 3 => (112f, Kind.Ability, false, Element.Cold),
            4 => (9f, Kind.Dot, false, Element.Poison), 5 => (214f, Kind.Weapon, true, Element.Physical), _ => (87f, Kind.Ability, false, Element.Electric)
        };
        if (kind == Kind.Dot && !Plugin.Dots.Value) return;
        Numbers.Spawn(Hits.Format(v), Hits.MotionFor(kind, crit), crit, false, crit ? Plugin.BigCrits.Value ? Plugin.CritScale.Value : 1f : kind == Kind.Dot ? .85f : 1f,
            new Anchor { OnScreen = true }, new Source { Element = el, Name = "" }, false, true);
    }
}
