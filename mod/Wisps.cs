using System;
using AvalonCombatText;
using UnityEngine;
using UnityEngine.UI;

namespace BlunderQOL;

// Soft golden smoke, shared by the soul, the experience bar and the hunter's marks.
internal static class Wisps
{
    internal static readonly Color Pale = new(1f, .93f, .72f), Gold = new(.96f, .74f, .34f), Smoke = new(.66f, .42f, .16f);

    static float Hash(int x, int y) { float s = Mathf.Sin(x * 12.9898f + y * 78.233f) * 4375.85f; return s - Mathf.Floor(s); }
    internal static float Noise(float x, float y)
    {
        int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y); float u = x - i, v = y - j; u = u * u * (3f - 2f * u); v = v * v * (3f - 2f * v);
        return Mathf.Lerp(Mathf.Lerp(Hash(i, j), Hash(i + 1, j), u), Mathf.Lerp(Hash(i, j + 1), Hash(i + 1, j + 1), u), v);
    }
    static float Cloud(float x, float y) => (Noise(x, y) * .5f + Noise(x * 2.1f + 7f, y * 2.1f) * .27f + Noise(x * 4.3f, y * 4.3f + 3f) * .15f) / .92f;

    // A torn puff of smoke with a few brighter strands in it.
    internal static Sprite Puff(int n) => Art.Make("wisp" + n % 4, 64, (x, y) =>
    {
        float seed = n % 4 * 11.3f, wx = x + (Cloud(x * 1.5f + seed, y * 1.5f) - .5f) * 1.1f, wy = y + (Cloud(x * 1.5f, y * 1.5f + seed + 5f) - .5f) * 1.1f;
        float body = Mathf.Clamp01(1f - Mathf.Sqrt(wx * wx + wy * wy)), strand = 1f - Mathf.Abs(2f * Cloud(wx * 1.3f + seed, wy * 3.2f) - 1f), edge = Mathf.Clamp01((1f - Mathf.Sqrt(x * x + y * y)) * 3f);
        return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Pow(body, 1.2f) * (.2f + 1.1f * strand * strand * strand) * edge));
    });

    // A shape breathed in smoke: no outline, frayed edges and a dim halo that keeps it readable against a bright sky.
    internal static Sprite Shape(string id, Func<float, float, float> shape) => Art.Make(id, 96, (x, y) =>
    {
        float wx = x + (Cloud(x * 2.2f + 3f, y * 2.2f) - .5f) * .22f, wy = y + (Cloud(x * 2.2f, y * 2.2f + 9f) - .5f) * .22f, d = Mathf.Max(0f, shape(wx * 1.25f, wy * 1.25f));
        float strand = 1f - Mathf.Abs(2f * Cloud(wx * 2.6f + 4f, wy * 1.5f) - 1f), core = Mathf.Exp(-d * d * 55f) * (.3f + .7f * strand * strand * strand), halo = .26f * Mathf.Exp(-d * 5f), edge = Mathf.Clamp01((1f - Mathf.Sqrt(x * x + y * y)) * 4f);
        float light = Mathf.Lerp(.4f, 1f, Mathf.Clamp01(core * 2.6f)); return new Color(light, light, light, Mathf.Clamp01(core + halo) * edge);
    });
}

// One mark: a smoky shape with a few puffs curling up off it.
internal class Wisp
{
    const int N = 3; readonly GameObject _go; readonly RectTransform _at; readonly Image _shape; readonly Image[] _puffs = new Image[N]; readonly float _phase = UnityEngine.Random.value * 9f;

    internal Wisp(Transform parent)
    {
        _go = new GameObject("wisp") { hideFlags = HideFlags.HideAndDontSave }; _go.transform.SetParent(parent, false); _at = _go.AddComponent<RectTransform>(); _at.anchorMin = _at.anchorMax = Vector2.zero; _at.sizeDelta = Vector2.zero;
        for (int i = 0; i < N; i++) { _puffs[i] = Pic(); _puffs[i].sprite = Wisps.Puff(i); }
        _shape = Pic();
    }

    Image Pic() { var g = new GameObject("i") { hideFlags = HideFlags.HideAndDontSave }; g.transform.SetParent(_at, false); var i = g.AddComponent<Image>(); i.raycastTarget = false; return i; }

    internal void Hide() { if (_go.activeSelf) _go.SetActive(false); }
    internal void Destroy() => UnityEngine.Object.Destroy(_go);

    // The smoke always leaves by the back of the shape, which is up for a mark over a head.
    internal void Draw(Sprite shape, Vector2 at, float turn, float size, Color c)
    {
        if (!_go.activeSelf) _go.SetActive(true); float now = Time.time + _phase, breath = Mathf.Sin(now * 1.7f);
        _at.anchoredPosition = at + new Vector2(0f, breath * size * .06f); _at.localEulerAngles = new Vector3(0f, 0f, turn);
        _shape.sprite = shape; _shape.rectTransform.sizeDelta = Vector2.one * size * (1f + .05f * breath); var tint = c; tint.a = c.a * (.88f + .12f * Mathf.Sin(now * 2.6f)); _shape.color = tint;
        for (int i = 0; i < N; i++)
        {
            float t = Mathf.Repeat(now * .33f + i / (float)N, 1f); var r = _puffs[i].rectTransform; r.anchoredPosition = new Vector2(Mathf.Sin(now * 1.3f + i * 2.1f) * size * .16f * t, size * (.05f + .6f * t));
            r.sizeDelta = new Vector2(size * (.55f + .3f * t), size * (.7f + .7f * t)); r.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(now * .7f + i * 2f) * 25f);
            var s = Color.Lerp(c, Wisps.Smoke, t * .6f); s.a = c.a * .6f * Mathf.Sin(t * Mathf.PI); _puffs[i].color = s;
        }
    }
}
