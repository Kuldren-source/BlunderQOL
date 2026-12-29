using System;
using System.Collections.Generic;
using System.Linq;
using AvalonCombatText;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// How the BlunderQOL page looks: the crest on top, the parts of the mod down the left, and the settings of the chosen one on the right.
internal static partial class Windows
{
    class Slide { internal Rect R; internal Opt Opt; internal Image Fill, Knob; internal TextMeshProUGUI Text; }

    static readonly Panel Hall = new() { Name = "BlunderQOL" }; static List<Section> _parts = new(); static readonly List<Slide> _slides = new();
    static int _part, _hallScroll, _hallLast; static bool _sureReset; static Opt _catch; static string _clash; static Vector2 _hallSize; static float _hallTop;
    const float RowTall = 50f, SideW = 330f;

    static void Medal(float x, float y, float s, string icon, bool lit)
    {
        Pic(new Rect(x, y, s, s), Art.Load("hall_medal"), lit ? Color.white : new Color(.62f, .58f, .54f)); float i = s * .64f; Pic(new Rect(x + (s - i) / 2f, y + (s - i) / 2f, i, i), Art.Load("hall_" + icon), lit ? Color.white : new Color(.72f, .68f, .62f, .9f));
    }

    static void DrawHall()
    {
        _slides.Clear(); float w = _hallSize.x, h = _hallSize.y; Begin(Hall, _hallSize, new Vector2((Wide - w) / 2f, _hallTop)); _part = Mathf.Clamp(_part, 0, Mathf.Max(0, _parts.Count - 1));
        Pic(new Rect(w / 2f - 150, -4, 300, 150), Art.Load("hall_crest"), Color.white);
        var name = Label(new Rect(w / 2f - 300, 134, 600, 44), "BlunderQOL", Gold, 34, TextAlignmentOptions.Center, title: true); name.characterSpacing = 10f; Pic(new Rect(w / 2f - 330, 176, 660, 22), Art.Load("ui_title"), Color.white);
        if (_parts.Count == 0) return; const float top = 210;

        // the parts
        float each = Mathf.Min(62f, (h - top - 30f) / _parts.Count);
        for (int i = 0; i < _parts.Count; i++)
        {
            int n = i; var p = _parts[i]; bool on = i == _part, live = !p.Main || p.Items[0].On; var r = new Rect(34, top + i * each, SideW, each - 4);
            if (on) Pic(new Rect(r.x + 6, r.y + 2, r.width + 30, r.height - 4), Art.Load("hall_row"), new Color(1f, 1f, 1f, .42f));
            Medal(r.x + 2, r.y + (r.height - each * .92f) / 2f, each * .92f, p.Icon, on); Label(new Rect(r.x + each + 10, r.y, r.width - each - 44, r.height), p.Title, on ? new Color(1f, .90f, .66f) : live ? Text : Dim, 20, title: true);
            if (p.Main) Pic(new Rect(r.xMax - 30, r.center.y - 13, 26, 26), Art.Load(live ? "hall_on" : "hall_off"), Color.white);
            AddHot(r, () => { _part = n; _hallScroll = 0; _sureReset = false; _clash = null; });
        }
        Pic(new Rect(SideW + 62, top, 1, h - top - 40), Art.Plain, new Color(.75f, .60f, .34f, .30f));

        // the chosen one
        var part = _parts[_part]; float x = SideW + 92, width = w - x - 44, y = top; Medal(x, y - 4, 92, part.Icon, true);
        Label(new Rect(x + 108, y + 2, width - 108, 40), part.Title, Gold, 30, title: true).characterSpacing = 4f; Label(new Rect(x + 108, y + 42, width - 108, 44), part.About, Dim, 17, TextAlignmentOptions.TopLeft, true);
        Pic(new Rect(x, y + 92, width, 1), Art.Plain, new Color(.75f, .60f, .34f, .45f)); y += 102;
        float foot = h - 82; int fit = Mathf.Max(1, Mathf.FloorToInt((foot - y) / RowTall)); _hallLast = Mathf.Max(0, part.Items.Count - fit); _hallScroll = Mathf.Clamp(_hallScroll, 0, _hallLast); bool awake = !part.Main || part.Items[0].On;
        for (int i = 0; i < fit && _hallScroll + i < part.Items.Count; i++)
        {
            int at = _hallScroll + i; var o = part.Items[at]; var r = new Rect(x, y + i * RowTall, width, RowTall - 4); bool lit = awake || at == 0;
            if (at % 2 == 1) Pic(r, Art.Plain, new Color(1f, .85f, .6f, .025f)); Control(o, r, lit);
        }

        // the foot
        string note = _clash ?? (_hallLast > 0 ? $"{_hallScroll + 1} to {Mathf.Min(part.Items.Count, _hallScroll + fit)} of {part.Items.Count}. Scroll for more" : "Changes are kept as you make them"); Label(new Rect(x, foot + 4, width - 290, 34), note, _clash != null ? new Color(.94f, .6f, .3f) : Dim, 16);
        var q = new Rect(x + width - 260, foot + 2, 230, 38); Pic(q, Art.Box, Color.white, true); Label(q, _sureReset ? "Click Again to Restore" : "Restore Defaults", _sureReset ? new Color(.94f, .6f, .3f) : Text, 17, TextAlignmentOptions.Center);
        AddHot(q, () => { if (!_sureReset) { _sureReset = true; return; } _sureReset = false; _clash = null; foreach (var o in part.Items) o.Reset(); });
    }

    static void Control(Opt o, Rect r, bool lit)
    {
        const float wide = 430; float left = r.xMax - wide, mid = r.center.y; var bright = lit ? new Color(1f, .90f, .66f) : Dim;
        Label(new Rect(r.x + 14, r.y, r.width - wide - 24, r.height), o.Short, lit ? Text : Dim, 19);
        switch (o.Kind)
        {
            case Kind.Toggle:
                AddHot(r, () => o.Put(!o.On)); Pic(new Rect(r.xMax - 62, mid - 23, 46, 46), Art.Load(o.On ? "hall_on" : "hall_off"), lit ? Color.white : new Color(.6f, .6f, .6f)); Label(new Rect(r.xMax - 150, r.y, 80, r.height), o.Shown, o.On ? bright : Dim, 18, TextAlignmentOptions.Right); break;
            case Kind.Slider:
                var t = new Rect(left, mid - 7, wide - 110, 14); Pic(new Rect(t.x - 5, t.y - 5, t.width + 10, 24), Art.Box, lit ? Color.white : new Color(.6f, .6f, .6f), true);
                var s = new Slide { R = t, Opt = o, Fill = Pic(t, Art.Load("hall_fill"), lit ? Color.white : new Color(.55f, .55f, .55f)), Knob = Pic(new Rect(0, 0, 44, 44), Art.Load("hall_knob"), lit ? Color.white : new Color(.7f, .7f, .7f)), Text = Label(new Rect(r.xMax - 90, r.y, 74, r.height), "0", bright, 19, TextAlignmentOptions.Right) };
                _slides.Add(s); Show(s); break;
            case Kind.Choice:
                var c = new Rect(left, r.y + 3, wide - 16, r.height - 6); Pic(c, Art.Box, lit ? Color.white : new Color(.6f, .6f, .6f), true); Label(new Rect(c.x + 50, c.y, c.width - 100, c.height), o.Shown, bright, 18, TextAlignmentOptions.Center);
                Point(new Rect(c.x + 4, c.y + 2, 42, c.height - 4), true, () => o.Turn(-1)); Point(new Rect(c.xMax - 46, c.y + 2, 42, c.height - 4), false, () => o.Turn(1)); break;
            case Kind.Button:
                var b = new Rect(r.xMax - 176, r.y + 3, 160, r.height - 6); Pic(b, Art.Box, Color.white, true); Label(b, "Do It", bright, 18, TextAlignmentOptions.Center); AddHot(b, () => o.Press()); break;
            case Kind.Key:
                bool now = _catch == o; var k = new Rect(r.xMax - 226, r.y + 2, 210, r.height - 4); if (now) Pic(new Rect(k.x - 20, k.y - 6, k.width + 40, k.height + 12), Art.Load("hall_row"), new Color(1f, 1f, 1f, .5f));
                Pic(k, Art.Box, Color.white, true); Label(k, now ? "Press a Key" : KeyName(o.Vk), now ? new Color(1f, .9f, .66f) : o.Vk == 0 ? Dim : Gold, now ? 18 : 20, TextAlignmentOptions.Center); AddHot(r, () => { _clash = null; Catch(o); }); break;
        }
    }

    static void Show(Slide s)
    {
        float part = s.Opt.Max > s.Opt.Min ? Mathf.Clamp01((s.Opt.Number - s.Opt.Min) / (s.Opt.Max - s.Opt.Min)) : 0f; Place(s.Fill.rectTransform, new Rect(s.R.x, s.R.y, s.R.width * part, s.R.height));
        Place(s.Knob.rectTransform, new Rect(s.R.x + s.R.width * part - 22, s.R.center.y - 22, 44, 44)); s.Text.text = s.Opt.Shown;
    }

    static void Point(Rect q, bool left, Action a)
    {
        var i = Pic(new Rect(0, 0, 18, 18), Art.Arrow, Gold).rectTransform; i.pivot = new Vector2(.5f, .5f); i.anchoredPosition = new Vector2(q.center.x, -q.center.y); i.localEulerAngles = new Vector3(0, 0, left ? -90f : 90f); AddHot(q, a);
    }
}
