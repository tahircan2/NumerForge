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
    /// <summary>What an entity does: the SSOT description, in Turkish from the catalog's desc.&lt;name&gt; entry.</summary>
    public static string Describe(string name,string ssot)
    {
        Load(); return GameSettings.Language==0&&keys.TryGetValue("desc."+name,out var entry)?entry.tr:ssot;
    }
    /// <summary>The catalog text for a key that may not exist (optional tooltips); null when it does not.</summary>
    public static string Optional(string key)
    {
        Load(); return keys.TryGetValue(key,out var entry)?Local(entry):null;
    }
    public static string Format(string key,params object[] values)
    {
        Load(); return string.Format(CultureInfo.InvariantCulture,Local(keys[key]),values);
    }
    /// <summary>The HUD font has no emoji or symbol glyphs: text shown in it drops them instead of drawing boxes and logging a warning per frame.</summary>
    public static string Plain(string s)
    {
        if(string.IsNullOrEmpty(s)) return s;
        var sb=new System.Text.StringBuilder(s.Length);
        for(int i=0;i<s.Length;i++)
        {
            char c=s[i];
            if(char.IsHighSurrogate(c) && i+1<s.Length){ i++; continue; }
            if((c>='←' && c<='⯿') || c=='️' || c=='‍') continue;
            sb.Append(c);
        }
        return sb.ToString().Trim();
    }
    public static string Reason(string source)
    {
        if(string.IsNullOrEmpty(source)) return source;
        // GameActionValidator codes ("[INSUFFICIENT_RESOURCES: Insufficient resources for ...] [...]"): a Turkish player
        // reads each short Turkish reason once; English keeps the validator's detail.
        if(source.StartsWith("[",StringComparison.Ordinal))
        {
            var found=System.Text.RegularExpressions.Regex.Matches(source,@"\[([A-Z_]{3,})\]?:\s*([^\[\]]*)\]?");
            var parts=new List<string>();
            foreach(System.Text.RegularExpressions.Match m in found)
            {
                string key="reason.code."+m.Groups[1].Value;
                if(Optional(key)==null) return source;
                string text=Format(key,m.Groups[2].Value.Trim());
                if(!parts.Contains(text)) parts.Add(text);
            }
            if(parts.Count>0) return string.Join(" ",parts);
        }
        if(source.StartsWith("requires Age ",StringComparison.Ordinal)) return Format("reason.age",source.Substring("requires Age ".Length));
        if(source.Length>=14 && source.StartsWith("needs ",StringComparison.Ordinal) && source.EndsWith(" essence",StringComparison.Ordinal))
            return Format("reason.essence",source.Substring(6,source.Length-6-8));
        if(source.StartsWith("out of range (",StringComparison.Ordinal) && source.EndsWith(")",StringComparison.Ordinal))
            return Format("reason.range",source.Substring("out of range (".Length,source.Length-"out of range (".Length-1));
        if(source.Length>=19 && source.StartsWith("must target a ",StringComparison.Ordinal) && source.EndsWith(" unit",StringComparison.Ordinal))
            return Format("reason.target",Translate(source.Substring("must target a ".Length,source.Length-"must target a ".Length-5)));
        if(source.StartsWith("Queue full (",StringComparison.Ordinal) && source.EndsWith(")",StringComparison.Ordinal))
            return Format("reason.queue",source.Substring("Queue full (".Length,source.Length-"Queue full (".Length-1));
        if(source.StartsWith("Population cap reached (",StringComparison.Ordinal) && source.EndsWith(")",StringComparison.Ordinal))
            return Format("reason.population",source.Substring("Population cap reached (".Length,source.Length-"Population cap reached (".Length-1));
        const string ageTag=" requires Age ", currentTag=" (current: Age ";
        int split=source.IndexOf(ageTag,StringComparison.Ordinal);
        if(split>0)
        {
            string age=source.Substring(split+ageTag.Length), name=Translate(source.Substring(0,split));
            int current=age.IndexOf(currentTag,StringComparison.Ordinal);
            return current>0 && age.EndsWith(").",StringComparison.Ordinal)
                ? Format("reason.age.current",name,age.Substring(0,current),age.Substring(current+currentTag.Length,age.Length-current-currentTag.Length-2))
                : Format("reason.named.age",name,age);
        }
        const string needsTag=" needs ";
        split=source.IndexOf(needsTag,StringComparison.Ordinal);
        if(split>0) return Format("reason.named.cost",Translate(source.Substring(0,split)),source.Substring(split+needsTag.Length).TrimEnd('.'));
        const string trainTag=" cannot train ";
        split=source.IndexOf(trainTag,StringComparison.Ordinal);
        if(split>0) return Format("reason.producer",Translate(source.Substring(0,split)),Translate(source.Substring(split+trainTag.Length)));
        return Translate(source);
    }
}
