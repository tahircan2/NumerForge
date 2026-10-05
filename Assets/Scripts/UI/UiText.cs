using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>Authored UI text only. Exact aliases preserve identifiers and avoid heuristic word replacement.</summary>
public static class UiText
{
    [Serializable] public class Entry { public string key, en, tr; }
    [Serializable] private class Catalog { public Entry[] entries; }
    private static Dictionary<string,Entry> aliases, keys;
    public static IReadOnlyCollection<Entry> Entries { get { Load(); return keys.Values; } }

    private static void Load()
    {
        if(keys != null) return;
        var asset=Resources.Load<TextAsset>("UI/Strings");
        if(asset == null) throw new InvalidOperationException("Missing UI/Strings catalog.");
        var entries=JsonUtility.FromJson<Catalog>(asset.text).entries;
        var loadedKeys=new Dictionary<string,Entry>(StringComparer.Ordinal);
        var loadedAliases=new Dictionary<string,Entry>(StringComparer.Ordinal);
        foreach(var entry in entries)
        {
            if(string.IsNullOrEmpty(entry.key)||string.IsNullOrEmpty(entry.en)||string.IsNullOrEmpty(entry.tr))
                throw new InvalidOperationException("Incomplete UI string entry.");
            loadedKeys.Add(entry.key,entry);
            foreach(var source in new[]{entry.en,entry.tr})
            {
                if(loadedAliases.TryGetValue(source,out var previous) && (previous.en!=entry.en || previous.tr!=entry.tr))
                    throw new InvalidOperationException("Ambiguous UI text: "+source);
                loadedAliases[source]=entry;
            }
        }
        keys=loadedKeys; aliases=loadedAliases;
    }
    private static string Local(Entry entry)=>GameSettings.Language==0?entry.tr:entry.en;
    public static string Translate(string source)
    {
        if(string.IsNullOrEmpty(source)) return source;
        Load(); return aliases.TryGetValue(source,out var entry)?Local(entry):source;
    }
    public static string Format(string key,params object[] values)
    {
        Load(); return string.Format(CultureInfo.InvariantCulture,Local(keys[key]),values);
    }
}
