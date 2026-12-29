using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AvalonClock;

// A map for places the game has none for, such as caves and dungeons. It is drawn from what the hero has been near:
// a few lines of sight each frame mark open ground and the walls they stop at. Kept for each place until the game closes.
internal static class Cave
{
    const float Cell = .5f, Sight = 24f, Eye = 1.2f; const int N = 176, Rays = 8;
    const int Solid = 1 << 0 | 1 << 3 | 1 << 6 | 1 << 13;      // default, walkable, objects and terrain, not people or creatures
    internal const float Most = 36f;      // meters to the rim at most, a cave is drawn closer up than the open world

    static readonly Dictionary<string, Dictionary<long, bool>> _places = new(); static Dictionary<long, bool> _seen;      // true = wall
    static readonly Color32[] _new = new Color32[N * N]; static Texture2D _tex; static RawImage _pic; static float _angle, _next; static int _row = -1; static Vector2Int _from, _done; static bool _drawn; static int _told;

    internal static void Build(RawImage pic) { _pic = pic; _tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; pic.texture = _tex; pic.enabled = false; }

    internal static void Enter(string place) { if (!_places.TryGetValue(place, out _seen)) _places[place] = _seen = new Dictionary<long, bool>(); _row = -1; _next = 0f; _told = 0; _drawn = false; _pic.enabled = false; }
    internal static void Leave() { _seen = null; _drawn = false; if (_pic != null) _pic.enabled = false; }

    static long Key(int x, int y) => (long)x << 32 | (uint)y;
    static int To(float m) => Mathf.FloorToInt(m / Cell);
    internal static bool Seen(Vector3 at) => _seen != null && _seen.ContainsKey(Key(To(at.x), To(at.z)));

    internal static void Draw(Vector3 hero, float k)
    {
        if (_seen == null) return;
        var eye = hero + Vector3.up * Eye;
        for (int i = 0; i < Rays; i++)
        {
            _angle = Mathf.Repeat(_angle + 137.508f, 360f); float a = _angle * Mathf.Deg2Rad; var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            bool hit = Physics.Raycast(eye, d, out var h, Sight, Solid, QueryTriggerInteraction.Ignore); float far = hit ? h.distance : Sight; bool wall = hit && h.normal.y < .6f;      // a slope is not a wall
            for (float s = 0f; s < far - Cell * .5f; s += Cell * .8f) _seen[Key(To(eye.x + d.x * s), To(eye.z + d.z * s))] = false;
            if (wall) _seen[Key(To(eye.x + d.x * (far + .1f)), To(eye.z + d.z * (far + .1f)))] = true;
        }
        if (_row < 0 && Time.unscaledTime >= _next) { _row = 0; _from = new Vector2Int(To(hero.x) - N / 2, To(hero.z) - N / 2); }
        if (_row >= 0)
        {
            for (int n = 0; n < 22 && _row < N; n++, _row++) for (int x = 0; x < N; x++)
                _new[_row * N + x] = !_seen.TryGetValue(Key(_from.x + x, _from.y + _row), out bool wall) ? new Color32(70, 58, 42, 0) : wall ? new Color32(206, 172, 112, 255) : new Color32(82, 69, 50, 255);
            if (_row >= N) { _tex.SetPixels32(_new); _tex.Apply(); _row = -1; _done = _from; _drawn = true; if (++_told == 20) Plugin.L.LogInfo($"Cave map after {_told} drawings: {_seen.Count} cells, {_seen.Values.Count(w => w)} of them wall"); _next = Time.unscaledTime + .25f; }
        }
        _pic.enabled = _drawn; if (!_drawn) return;
        _pic.rectTransform.sizeDelta = Vector2.one * (N * Cell * k); _pic.rectTransform.anchoredPosition = new Vector2((_done.x + N / 2) * Cell - hero.x, (_done.y + N / 2) * Cell - hero.z) * k;
    }
}
