using System;
using System.Collections.Generic;
using System.Linq;
using Awaken.TG.Main.Heroes.CharacterSheet;
using Awaken.TG.Main.Heroes.CharacterSheet.Tabs;
using Awaken.TG.MVC;
using AvalonCombatText;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// A BlunderQOL tab beside Character, Inventory and Quests on the game's own screen, and the page it opens.
internal static partial class Windows
{
    static CharacterSheetUI _sheet; static CharacterSheetTabType _sheetOn; static RectTransform _tab, _hallBack; static TextMeshProUGUI _tabName; static TMP_Text[] _words = Array.Empty<TMP_Text>(); static Color _tabPlain = new(.72f, .66f, .55f); static float _lined; static bool _linedTold; static Image _tabGlow; static Camera _tabCam; static VCCharacterSheetTabButton[] _others = Array.Empty<VCCharacterSheetTabButton>();
    static bool _hall, _hallDraw, _hallDown; static int _hallErrors, _caught; static float _nextSheet, _tabBy, _catchUntil; static Slide _sliding; static readonly List<Wisp> _smoke = new(); static readonly Panel HallTab = new() { Name = "HallTab" };

    static void LoadHall()
    {
        // While a new key is being picked, the same press must not turn the page or close the screen.
        var h = new Harmony("blunderqol.page"); var hold = new HarmonyMethod(typeof(Windows), nameof(Free));
        foreach (var (type, name, args) in new[] { (typeof(CharacterSheetTabs), "ToggleTab", new[] { typeof(CharacterSheetTabType) }), (typeof(CharacterSheetTabs), "ChangeTab", new[] { typeof(CharacterSheetTabType) }), (typeof(CharacterSheetUI), "TryDiscard", Type.EmptyTypes), (typeof(CharacterSheetUI), "ToggleCharacterSheet", Type.EmptyTypes) })
            try { h.Patch(AccessTools.DeclaredMethod(type, name, args), prefix: hold); } catch (Exception e) { _log.LogWarning($"Picking a key can also reach {type.Name}.{name}: {e.Message}"); }
    }
    static bool Free() => _catch == null && Time.unscaledTime >= _catchUntil;

    // Runs only while none of the small windows is open.
    static void HallTick()
    {
        if (_hallErrors >= 3) return;
        try { RunHall(); }
        catch (Exception e) { _log.LogError(e); if (++_hallErrors >= 3) _log.LogError("The BlunderQOL page is off for this session. The same settings are under Settings, Other."); try { LeaveSheet(); } catch { } }
    }

    static void RunHall()
    {
        if (_sheet == null)
        {
            if (Time.unscaledTime < _nextSheet) return; _nextSheet = Time.unscaledTime + .1f; var s = World.Any<CharacterSheetUI>(); if (s == null || s.HasBeenDiscarded || !Numbers.Ready()) return;
            _sheet = s; _tabBy = Time.unscaledTime + 1.5f; _hallDown = true;
        }
        if (_sheet.HasBeenDiscarded) { LeaveSheet(); return; }
        if (_tab == null && HallTab.Root == null)
        {
            bool made = false; try { made = AddTab(); } catch (Exception e) { Warn("the row of tabs", e); _tabBy = 0f; }
            if (!made) { if (Time.unscaledTime < _tabBy) return; _log.LogInfo("BlunderQOL gets a button of its own on the character screen"); Ready(); SpareTab(); }
        }
        if (_hall && !Same(_sheet.CurrentType, _sheetOn)) CloseHall();
        if (_hall && _catch != null) { Listen(); if (_hallDraw) Redraw(); Drift(); return; }
        if (AvalonCombatText.Menu.IsOpen) { _hallDown = true; return; }

        bool down = Held(0x01), pressed = down && !_hallDown; _hallDown = down; if (!Mouse(out var m)) return;
        bool onTab = _tab != null ? Over(_tab, m) : HallTab.Has(m); if (_tab != null) { _tabName.color = _hall || onTab ? new Color(1f, .90f, .66f) : _tabPlain; try { LineUp(); } catch (Exception e) { _words = Array.Empty<TMP_Text>(); Warn("lining up the tab", e); } _tabGlow.enabled = _hall; }
        if (HallTab.Root != null) foreach (var h in HallTab.Hots) h.Glow.enabled = onTab;
        if (pressed && onTab) { if (_hall) CloseHall(); else OpenHall(); return; }
        if (!_hall) return;
        if (pressed && m.y < _hallTop && _others.Any(b => b != null && b.gameObject.activeInHierarchy && Over(b.transform.Cast<RectTransform>(), m))) { CloseHall(); return; }

        var at = m - Hall.Pos;
        if (_sliding != null)
        {
            float v = Mathf.Lerp(_sliding.Opt.Min, _sliding.Opt.Max, Mathf.Clamp01((at.x - _sliding.R.x) / _sliding.R.width)); _sliding.Opt.Slide(v, false); Show(_sliding);
            if (!down) { _sliding.Opt.Entry.ConfigFile.Save(); _sliding = null; _hallDraw = true; }
        }
        else
        {
            Hot over = null; foreach (var h in Hall.Hots) { bool on = h.R.Contains(at); if (on) over = h; }
            foreach (var h in Hall.Hots) h.Glow.enabled = h == over;
            float wheel = Input.mouseScrollDelta.y; if (wheel != 0f) { int now = Mathf.Clamp(_hallScroll + (wheel > 0f ? -1 : 1), 0, _hallLast); if (now != _hallScroll) { _hallScroll = now; _hallDraw = true; } }
            if (pressed)
            {
                _sliding = _slides.FirstOrDefault(s => new Rect(s.R.x - 20, s.R.y - 16, s.R.width + 40, s.R.height + 32).Contains(at));
                if (_sliding == null && over?.Click != null) { bool sure = _sureReset; over.Click(); if (sure) _sureReset = false; _hallDraw = true; }
            }
        }
        if (_hallDraw) Redraw(); Drift();
    }

    static bool Same(CharacterSheetTabType a, CharacterSheetTabType b) => a == null || b == null || a.Pointer == b.Pointer;
    static bool Over(RectTransform rt, Vector2 m) => RectTransformUtility.RectangleContainsScreenPoint(rt, new Vector2(m.x / Wide * Screen.width, (1f - m.y / High) * Screen.height), _tabCam);
    static void Ready() { if (_canvas == null) Build(); _canvas.SetActive(true); _block.SetActive(false); }

    // ---- the tab

    // A plain label in the game's own row, dressed like its neighbours, so the row makes room for it.
    static bool AddTab()
    {
        var host = _sheet.TabButtonsHost; if (host == null) return false;
        _others = host.GetComponentsInChildren<VCCharacterSheetTabButton>(false).ToArray(); if (_others.Length == 0) return false;
        var last = _others.OrderBy(b => b.transform.position.x).Last(); var from = last.transform.Cast<RectTransform>(); TMP_Text like = null; try { like = last.buttonConfig?.Label; } catch { }
        if (like == null) like = last.GetComponentInChildren<TMP_Text>(); if (like == null || from.rect.width < 1f) return false;
        var canvas = last.GetComponentInParent<Canvas>().rootCanvas; _tabCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        var go = new GameObject("BlunderQOL") { layer = last.gameObject.layer }; var rt = go.AddComponent<RectTransform>(); rt.SetParent(from.parent, false); rt.SetSiblingIndex(from.GetSiblingIndex() + 1);
        rt.anchorMin = from.anchorMin; rt.anchorMax = from.anchorMax; rt.pivot = from.pivot; rt.localScale = from.localScale;
        var glow = new GameObject("glow") { layer = go.layer }; glow.transform.SetParent(rt, false); _tabGlow = glow.AddComponent<Image>(); _tabGlow.sprite = Wisps.Puff(1); _tabGlow.color = new Color(.96f, .74f, .34f, .4f); _tabGlow.raycastTarget = false; _tabGlow.enabled = false; Fill(_tabGlow.rectTransform, 26f);
        var word = new GameObject("name") { layer = go.layer }; word.transform.SetParent(rt, false); var t = word.AddComponent<TextMeshProUGUI>(); t.font = like.font; t.fontSharedMaterial = like.fontSharedMaterial; t.fontSize = like.fontSize; t.fontStyle = like.fontStyle; t.characterSpacing = like.characterSpacing;
        t.alignment = TextAlignmentOptions.Center; t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow; t.raycastTarget = false; t.text = "BlunderQOL"; Fill(t.rectTransform, 0f); _tabName = t;
        float pad = Mathf.Max(20f, from.rect.width - like.GetPreferredValues().x), wide = t.GetPreferredValues("BlunderQOL").x + pad; rt.sizeDelta = new Vector2(wide, from.rect.height); var room = go.AddComponent<LayoutElement>(); room.preferredWidth = room.minWidth = wide; room.preferredHeight = from.rect.height;
        if (from.parent.GetComponent<HorizontalOrVerticalLayoutGroup>() == null) rt.anchoredPosition = from.anchoredPosition + new Vector2(from.rect.width * (1f - from.pivot.x) + wide * from.pivot.x, 0f);
        _others = _others.OrderBy(b => b.transform.position.x).ToArray(); _words = _others.Select(b => { TMP_Text w = null; try { w = b.buttonConfig?.Label; } catch { } return w != null ? w : b.GetComponentInChildren<TMP_Text>(); }).ToArray(); _lined = Time.unscaledTime + 1.5f; _linedTold = false;
        _tab = rt; _log.LogInfo($"BlunderQOL tab added after {last.name}, {_others.Length} tabs"); return true;
    }
    // The game's words don't sit in the middle of their buttons, so ours goes by the words: the same line, the same gap and the same colour as its neighbours.
    static void LineUp()
    {
        if (_words.Length < 2) return; TMP_Text a = _words[^2], b = _words[^1]; if (a == null || b == null || _tabName == null) return;
        if (_sheet != null) for (int i = 0; i < _words.Length && i < _others.Length; i++) if (_words[i] != null && _others[i] != null && !Same(_others[i].Type, _sheet.CurrentType)) { var c = _words[i].color; if (c.a > .3f) { _tabPlain = c; break; } }
        if (Time.unscaledTime > _lined && Time.frameCount % 20 != 0) return;
        var way = _tabName.transform.parent; Vector3 In(TMP_Text t, float x, float y) => way.InverseTransformPoint(t.transform.TransformPoint(new Vector3(x, y, 0f)));
        if (a.textInfo == null || b.textInfo == null || _tabName.textInfo == null || a.textInfo.lineCount < 1 || b.textInfo.lineCount < 1 || _tabName.textInfo.lineCount < 1) return;
        Bounds ab = a.textBounds, bb = b.textBounds, mb = _tabName.textBounds; float gap = In(b, bb.min.x, 0f).x - In(a, ab.max.x, 0f).x; if (gap < 5f || gap > 600f) return;
        float dx = In(b, bb.max.x, 0f).x + gap - In(_tabName, mb.min.x, 0f).x, dy = In(b, 0f, b.textInfo.lineInfo[0].baseline).y - In(_tabName, 0f, _tabName.textInfo.lineInfo[0].baseline).y; if (Mathf.Abs(dx) < .3f && Mathf.Abs(dy) < .3f || Mathf.Abs(dx) > 400f || Mathf.Abs(dy) > 100f) return;
        _tabName.rectTransform.anchoredPosition += new Vector2(dx, dy); _tabGlow.rectTransform.anchoredPosition = _tabName.rectTransform.anchoredPosition; if (!_linedTold) { _linedTold = true; _log.LogInfo($"BlunderQOL tab lined up, moved {dx:0.0}, {dy:0.0}, gap {gap:0}"); }
    }
    static void Fill(RectTransform r, float more) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(-more, -more); r.offsetMax = new Vector2(more, more); }

    // If the game's row can't be read, a button in the corner does the same.
    static void SpareTab()
    {
        var size = new Vector2(200, 44); Begin(HallTab, size, new Vector2(Wide - size.x - 24, 90)); var r = new Rect(Vector2.zero, size);
        Pic(r, Art.Plain, new Color(.035f, .035f, .04f, .9f)).raycastTarget = true; Pic(r, Art.Box, Color.white, true); Label(r, "BlunderQOL", Gold, 20, TextAlignmentOptions.Center, title: true); AddHot(r, null);
    }

    // ---- the page

    static void OpenHall()
    {
        Ready(); _parts = Options.Sections(); _sheetOn = _sheet.CurrentType; _hall = true; _hallScroll = 0; _sureReset = false; _clash = null; _sliding = null;
        float low = 96f / Scale; if (_tab != null) { var c = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4); _tab.GetWorldCorners(c); low = (1f - RectTransformUtility.WorldToScreenPoint(_tabCam, c[0]).y / Screen.height) * High + 10f; } else low = 140f / Scale;
        _hallTop = Mathf.Clamp(low, 50f / Scale, High * .2f); _hallSize = new Vector2(Mathf.Min(1500f, Wide - 60f), High - _hallTop - 14f);

        _hallBack = _parent = Page("back"); var all = new Rect(0, _hallTop - 6f, Wide, High - _hallTop + 6f); Pic(all, Art.Plain, new Color(.022f, .019f, .016f, 1f)).raycastTarget = true; Pic(all, Art.Load("ui_smoke"), new Color(1f, 1f, 1f, .75f));
        float x = (Wide - _hallSize.x) / 2f; Pic(new Rect(x - 6, _hallTop - 2, _hallSize.x + 12, _hallSize.y + 8), Art.Load("ui_frame", 124), Color.white, true);
        _smoke.Clear(); for (int i = 0; i < 4; i++) _smoke.Add(new Wisp(_hallBack));
        Redraw(); _log.LogInfo($"BlunderQOL page opened, {_parts.Count} parts, {_hallSize.x:0} by {_hallSize.y:0}, {_hallTop:0} from the top");
    }

    static void Redraw() { _hallDraw = false; _sliding = null; DrawHall(); }

    // Golden smoke curling off the wings of the crest.
    static void Drift()
    {
        for (int i = 0; i < _smoke.Count; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f, out_ = i < 2 ? 175f : 95f; var c = Wisps.Gold; c.a = i < 2 ? .5f : .7f; _smoke[i].Draw(Wisps.Puff(i), new Vector2(Wide / 2f + side * out_, 10f - (_hallTop + (i < 2 ? 40f : 70f))), 0f, i < 2 ? 74f : 96f, c);
        }
    }

    static void CloseHall()
    {
        _hall = false; _catch = null; _sliding = null; _slides.Clear(); _smoke.Clear(); Hall.Clear(); if (_hallBack != null) UnityEngine.Object.Destroy(_hallBack.gameObject); _hallBack = null;
        if (_canvas != null && !IsOpen && HallTab.Root == null) _canvas.SetActive(false);
    }

    static void LeaveSheet()
    {
        HallTab.Clear(); CloseHall(); if (_tab != null) UnityEngine.Object.Destroy(_tab.gameObject);
        _tab = null; _tabName = null; _tabGlow = null; _sheet = null; _sheetOn = null; _others = Array.Empty<VCCharacterSheetTabButton>();
    }

    // ---- picking a key

    static void Catch(Opt o) { _catch = o; _caught = -1; _sureReset = false; }

    // The new key counts when it is let go, so the press that picks it doesn't also use it.
    static void Listen()
    {
        if (_caught < 0) { for (int k = 1; k < 255; k++) if (Held(k)) return; _caught = 0; _hallDraw = true; return; }      // the click that started this
        if (_caught == 0)
        {
            if (Held(0x01) || Held(0x02)) { Done(); return; }
            for (int k = 4; k < 255; k++) if (k is not (>= 0x10 and <= 0x12) and not (>= 0xA0 and <= 0xA5) and not 0x5B and not 0x5C && Held(k)) { _caught = k; return; }
            return;
        }
        if (Held(_caught)) return;
        if (_caught != 0x1B)
        {
            var o = _catch; int vk = _caught is 0x08 or 0x2E ? 0 : _caught; o.Put(vk); var twin = vk == 0 ? null : _parts.SelectMany(p => p.Items).FirstOrDefault(i => i.Kind == Kind.Key && i != o && i.Vk == vk);
            _clash = twin == null ? null : $"{KeyName(vk)} is also used for {twin.Name}"; _log.LogInfo($"{o.Name} is now on {KeyName(vk)}");
        }
        Done();
    }
    static void Done() { _catch = null; _catchUntil = Time.unscaledTime + .3f; _hallDown = true; _hallDraw = true; }
}
