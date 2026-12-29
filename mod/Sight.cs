using System;
using System.Collections.Generic;
using Awaken.TG.Main.AI.Movement.Controllers;
using Awaken.TG.Main.Fights.NPCs;
using Awaken.TG.Main.Heroes;
using UnityEngine;

namespace BlunderQOL;

// One living creature nearby.
internal partial class Creature
{
    public NpcElement Npc; public Transform Root;
    public Vector3 Middle { get { var t = Npc.Torso; return t != null ? t.position : Npc.Coords + Vector3.up * (Npc.Height * 0.6f); } }
    public bool Alive => Root != null && Npc != null && !Npc.HasBeenDiscarded && Npc.IsAlive;
}

// What is around the hero and what they can see of it.
internal static class Sight
{
    const int Solid = 0x02006849;

    internal static readonly List<Creature> Creatures = new(); internal static string Blocked;
    static float _nextScan;

    internal static Camera View { get { var vc = Hero.Current?.VHeroController; var c = vc == null ? null : vc.MainCamera; return c != null ? c : Camera.main; } }
    internal static bool Drawing { get { var vc = Hero.Current?.VHeroController; return vc != null && vc.PullingRangedWeapon; } }      // a bow is being pulled

    internal static void Scan()
    {
        if (Time.time < _nextScan && Time.time > _nextScan - 5f) return;
        _nextScan = Time.time + 1f;
        var old = new Dictionary<IntPtr, Creature>();
        foreach (var e in Creatures) if (e.Alive) old[e.Npc.Pointer] = e;
        Creatures.Clear();
        foreach (var c in UnityEngine.Object.FindObjectsByType<NpcController>(FindObjectsSortMode.None))
        {
            var npc = c.Npc;
            if (npc == null || npc.HasBeenDiscarded || !npc.IsAlive) continue;
            var root = npc.ParentTransform; if (root == null) root = c.transform;
            Creatures.Add(old.TryGetValue(npc.Pointer, out var e) ? e : new Creature { Npc = npc, Root = root });
        }
    }

    internal static bool InView(Vector3 eye, Vector3 p, Transform owner)
    {
        var d = p - eye; float len = d.magnitude;
        if (len < 0.6f) return true;
        d /= len;
        var vc = Hero.Current?.VHeroController; var self = vc == null ? null : vc.transform; float from = 0.3f;
        for (int i = 0; i < 6; i++)
        {
            if (len - from < 0.25f || !Physics.Raycast(eye + d * from, d, out var hit, len - from, Solid, QueryTriggerInteraction.Ignore)) return true;
            var t = hit.collider.transform;
            if (len - from - hit.distance < 0.25f || t.IsChildOf(owner)) return true;
            // In third person the hero stands between the camera and the creature. That is not cover.
            if (self == null || !t.IsChildOf(self) && t.root != self.root) { Blocked = $"behind {hit.collider.name} (layer {hit.collider.gameObject.layer}) at {from + hit.distance:0.0} of {len:0.0} m"; return false; }
            from += hit.distance + 0.05f;
        }
        return true;
    }
}
