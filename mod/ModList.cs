using System;
using System.IO;
using UnityEngine;

namespace BlunderQOL;

// Lists BlunderQOL in the game's own Mod Manager screen. That screen shows each folder in the game's Mods folder that has an
// asset catalog, so this writes one with an empty catalog. The entry is a label: the mod itself is loaded by BepInEx.
internal static class ModList
{
    const string Catalog = "{\"m_LocatorId\":\"BlunderQOL\",\"m_InstanceProviderData\":{\"m_Id\":\"\",\"m_ObjectType\":{\"m_AssemblyName\":\"\",\"m_ClassName\":\"\"},\"m_Data\":\"\"},\"m_SceneProviderData\":{\"m_Id\":\"\",\"m_ObjectType\":{\"m_AssemblyName\":\"\",\"m_ClassName\":\"\"},\"m_Data\":\"\"},\"m_ResourceProviderData\":[],\"m_ProviderIds\":[],\"m_InternalIds\":[],\"m_KeyDataString\":\"AAAAAA==\",\"m_BucketDataString\":\"AAAAAA==\",\"m_EntryDataString\":\"AAAAAA==\",\"m_ExtraDataString\":\"\",\"m_resourceTypes\":[],\"m_InternalIdPrefixes\":[]}";

    internal static void Write(string version)
    {
        var dir = Path.Combine(Application.persistentDataPath, "Mods", "BlunderQOL"); Directory.CreateDirectory(dir);
        Put(Path.Combine(dir, "mod.meta"), $"name: BlunderQOL\nversion: {version}\nauthor: Kuldren-source\ntags: Quality of Life\n");
        Put(Path.Combine(dir, "catalog.json"), Catalog);
    }

    static void Put(string path, string text) { if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text); }
}
