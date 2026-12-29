using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.Heroes.Items;
using Awaken.TG.Main.Locations.Shops;
using AvalonCombatText;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace BlunderQOL;

// Keeps count of the coins that come and go from when the game starts until it closes. Trades are noted item by item as they happen,
// and any other change in the purse is found by looking at it twice a second. Past sessions are kept in a small text file.
internal static class Ledger
{
    internal enum Kind { Sold, Bought, Found, Paid, Note }
    internal class Entry { internal Kind Kind; internal string What = ""; internal int Count, Coins; internal DateTime At; }
    internal class Session { internal DateTime From, To; internal int Earned, Spent, End; }

    internal static readonly List<Entry> Entries = new(); internal static readonly List<Session> Past = new(); internal static readonly Session Now = new() { From = DateTime.Now, To = DateTime.Now };
    static ManualLogSource _log; static string _file; static IntPtr _hero; static int _last, _before, _errors; static float _settle, _next, _save, _owedUntil; static bool _dirty, _trading; static Entry _owed;

    // What the purse held, noted each time it changed. Kept across sessions for the graph.
    internal static readonly List<(DateTime At, int Coins)> Money = new(); internal static int First; static string _moneyFile; static int _written;
    internal static int Total => Money.Count > 0 ? Money[^1].Coins : 0;

    static void LoadMoney(string folder)
    {
        _moneyFile = Path.Combine(folder, "LedgerMoney.txt");
        if (File.Exists(_moneyFile))
        {
            foreach (var line in File.ReadAllLines(_moneyFile))
            {
                var p = line.Split('\t'); if (p.Length == 2 && DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var a) && int.TryParse(p[1], out var n)) Money.Add((a, n));
            }
            if (Money.Count > 6000) { Money.RemoveRange(0, Money.Count - 4000); File.WriteAllLines(_moneyFile, Money.Select(Row)); }
            _written = Money.Count;
        }
        else foreach (var s in Past) { Money.Add((s.From, Math.Max(0, s.End - s.Earned + s.Spent))); Money.Add((s.To, s.End)); }     // from before the graph existed
        First = Money.Count;
    }

    static string Row((DateTime At, int Coins) m) => m.At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\t" + m.Coins;

    static void Note() { if (Money.Count == First || Money[^1].Coins != _last) { Money.Add((DateTime.Now, _last)); _dirty = true; } }

    internal static int Sum(Kind k) => Entries.Where(e => e.Kind == k).Sum(e => e.Coins);

    internal static void Load(string folder, ManualLogSource l)
    {
        _log = l; _file = Path.Combine(folder, "Ledger.txt");
        try
        {
            if (File.Exists(_file)) foreach (var line in File.ReadAllLines(_file))
            {
                var p = line.Split('\t');
                if (p.Length >= 5 && DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var a) && DateTime.TryParse(p[1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var b) && int.TryParse(p[2], out var e) && int.TryParse(p[3], out var s) && int.TryParse(p[4], out var n))
                    Past.Add(new Session { From = a, To = b, Earned = e, Spent = s, End = n });
            }
        }
        catch (Exception e) { l.LogWarning("Could not read the past sessions: " + e.Message); }
        try { LoadMoney(folder); } catch (Exception e) { l.LogWarning("Could not read the money history: " + e.Message); First = Money.Count; _written = Money.Count; }
        try { new Harmony("blunderqol.ledger").Patch(AccessTools.Method(typeof(TradeUtils), nameof(TradeUtils.TryTrade)), new HarmonyMethod(typeof(Ledger), nameof(Before)), new HarmonyMethod(typeof(Ledger), nameof(After))); }
        catch (Exception e) { l.LogWarning("Trades will not be named in the ledger: " + e.Message); }
    }

    static int Purse(Hero h) => Mathf.RoundToInt(h.Wealth.ModifiedValue);

    static string _item;
    static void Before(Item item)
    {
        _trading = false;
        try { var h = Hero.Current; if (h == null || item == null) return; Look(h); _before = Purse(h); _item = Gear.Clean(item.DisplayName); _trading = true; } catch (Exception e) { Oops(e); }
    }

    static void After(IMerchant seller, IMerchant buyer, int itemQuantity, bool __result)
    {
        if (!_trading) return; _trading = false;
        try
        {
            var h = Hero.Current; if (!__result || h == null) return;
            bool sold = seller != null && seller.Pointer == h.Pointer; if (!sold && (buyer == null || buyer.Pointer != h.Pointer)) return;
            var e = new Entry { Kind = sold ? Kind.Sold : Kind.Bought, What = _item, Count = itemQuantity }; int now = Purse(h);
            if (now == _before) { _owed = e; _owedUntil = Time.unscaledTime + 1f; return; }      // paid a moment later
            e.Coins = now - _before; Add(e); _last = now;
        }
        catch (Exception e) { Oops(e); }
    }

    static void Add(Entry e)
    {
        e.At = DateTime.Now; if (e.Coins > 0) Now.Earned += e.Coins; else Now.Spent -= e.Coins;
        var last = Entries.Count == 0 ? null : Entries[^1];
        if (last != null && last.Kind == e.Kind && last.What == e.What && e.Kind != Kind.Note) { last.Count += e.Count; last.Coins += e.Coins; last.At = e.At; } else Entries.Add(e);
        if (Entries.Count > 2000) Trim(); _dirty = true;
    }

    // The oldest lines are folded together, so the totals still add up.
    static void Trim()
    {
        var old = Entries.Take(500).ToList(); Entries.RemoveRange(0, 500);
        Entries.InsertRange(0, old.Where(e => e.Kind != Kind.Note).GroupBy(e => e.Kind).Select(g => new Entry { Kind = g.Key, What = "Earlier", Count = 1, Coins = g.Sum(e => e.Coins), At = g.Last().At }));
    }

    static void Look(Hero h)
    {
        int now = Purse(h); if (_hero != h.Pointer || Time.unscaledTime < _settle) return;
        int d = now - _last; _last = now; if (d == 0) return;
        if (_owed != null && Time.unscaledTime < _owedUntil && d > 0 == (_owed.Kind == Kind.Sold)) { _owed.Coins = d; Add(_owed); _owed = null; return; }
        _owed = null; Add(new Entry { Kind = d > 0 ? Kind.Found : Kind.Paid, Coins = d });
    }

    internal static void Tick()
    {
        if (_errors >= 3 || Time.unscaledTime < _next) return; _next = Time.unscaledTime + .5f;
        try
        {
            var h = Hero.Current;
            if (h == null || h.HasBeenDiscarded) _hero = IntPtr.Zero;
            else if (h.Pointer != _hero)      // a save was loaded: what the purse holds now is the new starting point, not a gain or a loss
            {
                if (Entries.Count > 0 && Entries[^1].Kind != Kind.Note) Entries.Add(new Entry { Kind = Kind.Note, What = "Loaded a save", At = DateTime.Now });
                _hero = h.Pointer; _settle = Time.unscaledTime + 3f; _owed = null;
            }
            else if (Time.unscaledTime < _settle) _last = Purse(h);
            else { Look(h); Note(); }
            if (_dirty && Time.unscaledTime >= _save) { _save = Time.unscaledTime + 5f; _dirty = false; Now.To = DateTime.Now; Now.End = _last; if (Now.Earned + Now.Spent > 0) Save(); if (Money.Count > _written) { File.AppendAllLines(_moneyFile, Money.Skip(_written).Select(Row)); _written = Money.Count; } }
        }
        catch (Exception e) { Oops(e); }
    }

    static void Oops(Exception e) { if (++_errors <= 3) _log.LogError("Ledger: " + e); }

    static void Save()
    {
        string D(DateTime t) => t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        File.WriteAllLines(_file, Past.Append(Now).TakeLast(200).Select(s => $"{D(s.From)}\t{D(s.To)}\t{s.Earned}\t{s.Spent}\t{s.End}"));
    }
}

internal static partial class Windows
{
    static bool _book, _bookPast; static int _bookScroll, _bookLast;
    static readonly Color Gain = new(.48f, .84f, .42f), Loss = new(.94f, .42f, .36f);

    static string Coins(int n) => n > 0 ? "+" + n.ToString("#,0") : n.ToString("#,0");

    static void DrawBook()
    {
        const float w = 480, b = 216, h = 632 + b, row = 34; const int rows = 9;     // b = the room for the total and its graph
        Begin(Book, new Vector2(w, h), new Vector2(Mathf.Max(10, (Wide - w) / 2f), Mathf.Max(10, (High - h) / 2f)));
        Frame(new Rect(0, 0, w, h), "Ledger", () => _book = false);
        for (int i = 0; i < 2; i++)
        {
            bool past = i == 1, on = _bookPast == past; var q = new Rect(20 + i * 222, 58, 218, 32); TabButton(q, past ? "Past Sessions" : "This Session", on, () => { _bookPast = past; _bookScroll = 0; });
        }
        Label(new Rect(24, 98, 200, 24), "Total Money", Dim, 16); Label(new Rect(24, 122, 300, 44), Ledger.Total.ToString("#,0"), Gold, 34); CoinPile(new Rect(w - 126, 96, 100, 75), Ledger.Total);
        Graph(new Rect(20, 176, w - 40, 130), _bookPast);
        void Sum(int n, string name, int coins, Color c) { var q = new Rect(20 + n * 148, 100 + b, 144, 64); Pic(q, Art.Box, new Color(.8f, .8f, .8f), true); Label(new Rect(q.x, q.y + 4, q.width, 24), name, Dim, 15, TextAlignmentOptions.Center); Label(new Rect(q.x, q.y + 28, q.width, 30), Coins(coins), c, 22, TextAlignmentOptions.Center); }
        void Line(int i, string left, string right, Color c, string small = null)
        {
            float y = 254 + b + i * row; if (i % 2 == 0) Pic(new Rect(20, y, w - 40, row), Art.Plain, new Color(1f, 1f, 1f, .035f));
            if (small != null) Label(new Rect(28, y, 60, row), small, Dim, 14); Label(new Rect(small != null ? 88 : 28, y, small != null ? 270 : 330, row), left, c == Dim ? Dim : Text, 16); Label(new Rect(w - 138, y, 110, row), right, c, 16, TextAlignmentOptions.Right);
        }
        var s = Ledger.Now; var all = Ledger.Past; int count = _bookPast ? all.Count : Ledger.Entries.Count; _bookLast = Mathf.Max(0, count - rows); _bookScroll = Mathf.Clamp(_bookScroll, 0, _bookLast);
        int earned = _bookPast ? all.Sum(p => p.Earned) : s.Earned, spent = _bookPast ? all.Sum(p => p.Spent) : s.Spent, net = earned - spent;
        Sum(0, "Earned", earned, Gain); Sum(1, "Spent", -spent, spent > 0 ? Loss : Text); Sum(2, "Profit", net, net < 0 ? Loss : Gold);
        if (_bookPast)
        {
            Label(new Rect(24, 176 + b, w - 48, 28), all.Count == 0 ? "Your finished sessions will show here" : $"{all.Count} sessions, newest first", Dim, 16);
            for (int i = 0; i < rows && _bookScroll + i < all.Count; i++) { var p = all[all.Count - 1 - _bookScroll - i]; int d = p.Earned - p.Spent; Line(i, $"{p.From:MMM d, h:mm tt}    {Long(p.To - p.From)}", Coins(d), d < 0 ? Loss : Gain); }
        }
        else
        {
            Label(new Rect(24, 170 + b, w - 48, 26), $"Sold {Coins(Ledger.Sum(Ledger.Kind.Sold))}      Loot and rewards {Coins(Ledger.Sum(Ledger.Kind.Found))}", Dim, 16);
            Label(new Rect(24, 196 + b, w - 48, 26), $"Bought {Coins(Ledger.Sum(Ledger.Kind.Bought))}      Other costs {Coins(Ledger.Sum(Ledger.Kind.Paid))}", Dim, 16);
            Label(new Rect(24, 222 + b, w - 48, 26), $"Playing for {Long(DateTime.Now - s.From)}", Dim, 16);
            for (int i = 0; i < rows && _bookScroll + i < count; i++)
            {
                var e = Ledger.Entries[count - 1 - _bookScroll - i]; var n = e.Count > 1 ? $" x{e.Count}" : "";
                var what = e.Kind switch { Ledger.Kind.Sold => "Sold " + e.What + n, Ledger.Kind.Bought => "Bought " + e.What + n, Ledger.Kind.Found => e.What == "" ? "Loot or reward" : e.What + " loot", Ledger.Kind.Paid => e.What == "" ? "Other cost" : e.What + " costs", _ => e.What };
                Line(i, what, e.Kind == Ledger.Kind.Note ? "" : Coins(e.Coins), e.Kind == Ledger.Kind.Note ? Dim : e.Coins < 0 ? Loss : Gain, $"{e.At:HH:mm}");
            }
        }
        if (_bookLast > 0) Label(new Rect(20, h - 50, w - 40, 28), $"{_bookScroll + 1} to {_bookScroll + rows} of {count}, scroll for more", Dim, 14, TextAlignmentOptions.Center);
        else if (count == 0 && !_bookPast) Label(new Rect(20, 300 + b, w - 40, 30), "No coins have changed hands yet", Dim, 17, TextAlignmentOptions.Center);
    }

    // Your total over time. This Session runs from its start to now. Past Sessions joins all play together, leaving out the time in between.
    static void Graph(Rect r, bool ever)
    {
        Pic(r, Art.Plain, new Color(0f, 0f, 0f, .35f)); Pic(r, Art.Box, new Color(.7f, .7f, .7f), true);
        var m = Ledger.Money; int first = ever ? 0 : Ledger.First; if (m.Count <= first) { Label(r, "Your total will be drawn here", Dim, 16, TextAlignmentOptions.Center); return; }
        var at = new List<double> { 0 }; const double gap = 600;
        for (int i = first + 1; i < m.Count; i++) { double d = Math.Max(0, (m[i].At - m[i - 1].At).TotalSeconds); at.Add(at[^1] + (ever ? Math.Min(d, gap) : d)); }
        double rest = Math.Max(1, (DateTime.Now - m[^1].At).TotalSeconds), end = at[^1] + (ever ? Math.Min(rest, gap) : rest);
        const int N = 140; var v = new int[N + 1];
        for (int k = 0, i = 0; k <= N; k++) { while (i + 1 < at.Count && at[i + 1] <= end * k / N) i++; v[k] = m[first + i].Coins; }
        int lo = v.Min(), hi = v.Max(); float x0 = r.x + 10, wide = r.width - 20, y0 = r.yMax - 28, tall = r.height - 54;
        float X(int k) => x0 + wide * k / N; float Y(int c) => hi == lo ? y0 - tall / 2f : y0 - tall * (c - lo) / (hi - lo);
        for (int i = 0; i < 3; i++) Pic(new Rect(x0, y0 - tall * i / 2f, wide, 1), Art.Plain, new Color(1f, 1f, 1f, .07f));
        for (int k = 0; k < N;)
        {
            int n = k + 1; if (v[n] == v[k]) while (n < N && v[n + 1] == v[k]) n++;      // a flat stretch is one piece
            float ax = X(k), ay = Y(v[k]), bx = X(n), by = Y(v[n]), top = (ay + by) / 2f; Pic(new Rect(ax, top, bx - ax, r.yMax - 24 - top), Art.Plain, new Color(.9f, .7f, .25f, .16f));
            var s = Pic(new Rect(ax, ay, Mathf.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)) + 1f, 2.6f), Art.Plain, Gold).rectTransform; s.pivot = new Vector2(0, .5f); s.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(ay - by, bx - ax) * Mathf.Rad2Deg);
            k = n;
        }
        var dot = Pic(new Rect(X(N) - 4, Y(v[N]) - 4, 8, 8), Art.Plain, Color.white).rectTransform; dot.pivot = new Vector2(.5f, .5f); dot.anchoredPosition = new Vector2(X(N), -Y(v[N])); dot.localRotation = Quaternion.Euler(0, 0, 45);
        if (hi > lo) Label(new Rect(x0, r.y + 3, 200, 20), "High " + hi.ToString("#,0"), Dim, 13);
        if (hi > lo) Label(new Rect(r.xMax - 210, r.y + 3, 200, 20), "Low " + lo.ToString("#,0"), Dim, 13, TextAlignmentOptions.Right);
        Label(new Rect(x0, r.yMax - 23, 200, 20), m[first].At.ToString(ever ? "MMM d" : "h:mm tt"), Dim, 13); Label(new Rect(r.xMax - 210, r.yMax - 23, 200, 20), "Now", Dim, 13, TextAlignmentOptions.Right);
    }

    static string Long(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{Math.Max(0, (int)t.TotalMinutes)} min";
}
