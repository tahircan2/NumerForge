using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

/// <summary>Authored UI text only. Exact aliases preserve identifiers and avoid heuristic word replacement.</summary>
public static class UiText
{
    [Serializable] public class Entry { public string key, en, tr, source; public string[] aliases; public bool keyed; }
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
            if(entry.keyed) continue;
            foreach(var source in new[]{entry.en,entry.tr,entry.source}.Concat(entry.aliases ?? Array.Empty<string>()))
            {
                if(string.IsNullOrEmpty(source)) continue;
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
    public static string Reason(string source)
    {
        if(string.IsNullOrEmpty(source)) return source;
        if(source.StartsWith("requires Age ",StringComparison.Ordinal)) return Format("reason.age",source.Substring("requires Age ".Length));
        if(source.Length>=14 && source.StartsWith("needs ",StringComparison.Ordinal) && source.EndsWith(" essence",StringComparison.Ordinal))
            return Format("reason.essence",source.Substring(6,source.Length-6-8));
        if(source.StartsWith("out of range (",StringComparison.Ordinal) && source.EndsWith(")",StringComparison.Ordinal))
            return Format("reason.range",source.Substring("out of range (".Length,source.Length-"out of range (".Length-1));
        if(source.Length>=19 && source.StartsWith("must target a ",StringComparison.Ordinal) && source.EndsWith(" unit",StringComparison.Ordinal))
            return Format("reason.target",Translate(source.Substring("must target a ".Length,source.Length-"must target a ".Length-5)));
        return Translate(source);
    }
}
