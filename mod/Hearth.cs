using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlunderQOL;

// The stone, timber and iron of the viking hearth. The shape and pictures come from Hearth/make_hearth.mjs.
internal static class HearthBody
{
    internal const float FlameX = -1f, PotX = .95f, Bed = .27f;
    static Mesh _mesh; static Material[] _looks; static string _light;
    static readonly string[] Names = { "stone", "wood", "carving", "iron", "coal", "rune", "bone", "brick", "dark", "pale", "ember" };

    internal static GameObject Make(Transform parent, Vector3 at, Quaternion turn, ManualLogSource log)
    {
        var g = new GameObject("Viking Hearth"); g.transform.SetParent(parent, false); g.transform.SetPositionAndRotation(at, turn);
        // The beds are always solid, the walls and posts only once nobody stands in them.
        Block(g, "Bed", new(-.98f, .125f, 0f), new(1.7f, .25f, 1.3f)); Block(g, "Bed", new(.93f, .125f, 0f), new(1.9f, .25f, 1.3f)); var walls = new GameObject("Walls"); walls.transform.SetParent(g.transform, false); walls.SetActive(false);
        foreach (float z in new[] { -.61f, .61f }) Block(walls, "Wall", new(0f, .26f, z), new(3.95f, .52f, .3f)); foreach (float x in new[] { -1.81f, -.1f, 1.81f }) { Block(walls, "Wall", new(x, .26f, 0f), new(.3f, .52f, 1.3f)); Block(walls, "Post", new(x, 1.3f, 0f), new(.2f, 1.6f, .2f)); }
        try
        {
            Ready(log); var v = new GameObject("Look"); v.transform.SetParent(g.transform, false); v.AddComponent<MeshFilter>().sharedMesh = _mesh; var r = v.AddComponent<MeshRenderer>(); r.sharedMaterials = new Il2CppReferenceArray<Material>(_looks); r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true;
            log.LogInfo($"Hearth built, look taken from {_light}");
        }
        catch (Exception e) { log.LogError("The hearth has no look: " + e); }
        return g;
    }

    internal static void Solid(GameObject g, bool on) { var w = g != null ? g.transform.Find("Walls") : null; if (w != null && on && !w.gameObject.activeSelf) w.gameObject.SetActive(true); }

    static void Block(GameObject on, string name, Vector3 at, Vector3 size) { var g = new GameObject(name) { layer = 6 }; g.transform.SetParent(on.transform, false); g.transform.localPosition = at; g.AddComponent<BoxCollider>().size = size; }      // the layer the game's furniture is on

    static byte[] File(string name) { using var s = typeof(HearthBody).Assembly.GetManifestResourceStream(name) ?? throw new Exception("Missing " + name); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }

    static Texture2D Tex(string name, bool linear)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { hideFlags = HideFlags.HideAndDontSave }; if (!ImageConversion.LoadImage(t, new Il2CppStructArray<byte>(File("hearth_" + name + ".png")), true)) throw new Exception("Could not load " + name);
        t.wrapMode = TextureWrapMode.Repeat; t.filterMode = FilterMode.Trilinear; t.anisoLevel = 8; return t;
    }

    static void Ready(ManualLogSource log)
    {
        if (_mesh == null)
        {
            var b = File("hearth.bin"); int n = BitConverter.ToInt32(b, 0), mats = BitConverter.ToInt32(b, 4), o = 8; var p = new Il2CppStructArray<Vector3>(n); var q = new Il2CppStructArray<Vector3>(n); var u = new Il2CppStructArray<Vector2>(n); float F() { o += 4; return BitConverter.ToSingle(b, o - 4); }
            for (int i = 0; i < n; i++) { p[i] = new Vector3(F(), F(), F()); q[i] = new Vector3(F(), F(), F()); u[i] = new Vector2(F(), F()); }
            var m = new Mesh { name = "Viking Hearth", hideFlags = HideFlags.HideAndDontSave }; m.vertices = p; m.normals = q; m.uv = u; m.subMeshCount = mats;
            for (int k = 0; k < mats; k++) { int c = BitConverter.ToInt32(b, o); o += 4; var t = new Il2CppStructArray<int>(c); for (int i = 0; i < c; i++, o += 4) t[i] = BitConverter.ToInt32(b, o); m.SetTriangles(t, k); }
            m.RecalculateTangents(); m.RecalculateBounds(); m.UploadMeshData(true); _mesh = m;
        }
        if (_looks != null && _looks.All(x => x != null)) return;
        // A plain solid material of the game's own, so its light, fog and shadows fall on the hearth like on everything else.
        Material from = null; int best = -1; foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<Material>())) { var m = o.TryCast<Material>(); if (m == null || m.shader == null || m.shader.name != "HDRP/Lit" || m.renderQueue > 2400) continue; int s = (m.IsKeywordEnabled("_NORMALMAP") ? 4 : 0) + (m.IsKeywordEnabled("_NORMALMAP_TANGENT_SPACE") ? 2 : 0) + (m.IsKeywordEnabled("_ALPHATEST_ON") ? 0 : 8); if (s > best) { best = s; from = m; } }
        if (from != null) _light = from.name; else { var s = Shader.Find("HDRP/Lit") ?? throw new Exception("no lit material in the game right now"); from = new Material(s); _light = "the plain shader"; }
        var stone = Tex("stone", false); var stoneN = Tex("stone_n", true); var wood = Tex("wood", false); var woodN = Tex("wood_n", true); var knot = Tex("knot", false); var knotN = Tex("knot_n", true); var coal = Tex("coal", false);
        Material M(int i, Texture2D map, Texture2D bump, Color tint, float smooth, float metal = 0f)
        {
            var m = new Material(from) { name = "Hearth " + Names[i], hideFlags = HideFlags.HideAndDontSave }; m.shaderKeywords = new Il2CppStringArray(bump != null ? new[] { "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE", "_DISABLE_SSR_TRANSPARENT" } : new[] { "_NORMALMAP_TANGENT_SPACE", "_DISABLE_SSR_TRANSPARENT" }); m.renderQueue = -1;
            foreach (var k in new[] { "_MaskMap", "_DetailMap", "_HeightMap", "_EmissiveColorMap", "_BentNormalMap", "_SpecularColorMap", "_ThicknessMap" }) if (m.HasProperty(k)) m.SetTexture(k, null);
            m.SetTexture("_BaseColorMap", map); m.SetTextureScale("_BaseColorMap", Vector2.one); m.SetTextureOffset("_BaseColorMap", Vector2.zero); m.SetTexture("_NormalMap", bump); m.SetFloat("_NormalScale", 1f); m.SetColor("_BaseColor", tint); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            m.SetColor("_EmissiveColor", Color.black); m.SetFloat("_UVBase", 0f); m.SetVector("_UVMappingMask", new Vector4(1f, 0f, 0f, 0f)); return m;
        }
        void Glow(Material m, Color c) { m.SetColor("_EmissiveColor", c); m.SetFloat("_EmissiveExposureWeight", 0f); m.SetFloat("_UseEmissiveIntensity", 0f); }
        var a = new[] { M(0, stone, stoneN, new(.82f, .82f, .82f), .18f), M(1, wood, woodN, new(.85f, .82f, .78f), .22f), M(2, knot, knotN, new(.85f, .82f, .78f), .25f), M(3, null, null, new(.09f, .09f, .1f), .5f, .8f), M(4, coal, null, Color.white, .1f), M(5, null, null, new(.1f, .3f, .4f), .3f), M(6, wood, woodN, new(1f, .97f, .86f), .3f), M(7, stone, stoneN, new(.8f, .42f, .3f), .12f), M(8, stone, null, new(.13f, .13f, .13f), .1f), M(9, wood, woodN, Color.white, .3f), M(10, null, null, new(.12f, .03f, .01f), .1f) };
        Glow(a[5], new Color(.25f, 1.3f, 2.1f)); Glow(a[10], new Color(.95f, .2f, .025f)); _looks = a;
    }
}
