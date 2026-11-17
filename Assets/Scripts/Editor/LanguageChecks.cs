#if UNITY_EDITOR
using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class LanguageChecks
{
    [MenuItem("NumerForge/Checks/UI language")]
    public static void Run()
    {
        if(Application.isPlaying) throw new InvalidOperationException("Run outside Play Mode.");
        bool existed=PlayerPrefs.HasKey("set.language"); int old=PlayerPrefs.GetInt("set.language");
        var previous=SceneManager.GetActiveScene();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive); SceneManager.SetActiveScene(scene);
        try
        {
            var canvas=new GameObject("LanguageCheck",typeof(RectTransform),typeof(Canvas));
            var label=UiTheme.Text(canvas,"Label",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,18,Color.white,"Ayarlar");
            label.rectTransform.sizeDelta=new Vector2(400,60);
            var raw=UiTheme.Text(label.transform.parent.gameObject,"User",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,18,Color.white,"Ayarlar");
            UiTheme.PreserveContent(raw);
            GameSettings.Language=1;
            Check(GameSettings.Language==1 && PlayerPrefs.GetInt("set.language")==1,"Persisted English");
            Check(label.textPreprocessor.PreprocessText(label.text)=="Settings","Existing authored label switches");
            label.ForceMeshUpdate(true,true); Check(label.GetParsedText()=="Settings","Rendered English mesh reparsed");
            label.gameObject.SetActive(false); GameSettings.Language=0;
            Check(label.GetParsedText()=="Ayarlar","Inactive label reparsed without reopening");
            label.gameObject.SetActive(true); GameSettings.Language=1;
            Check(raw.textPreprocessor.PreprocessText(raw.text)=="Ayarlar","User prose preserved even if it matches a key");
            Check(UiText.Translate("K7M2Q")=="K7M2Q" && UiText.Translate("R")=="R","Identifiers preserved");
            Check(UiText.Format("keys.capture","Stop")=="Stop: press a new key (Esc: cancel).","English capture template");
            GameSettings.Language=0;
            Check(label.textPreprocessor.PreprocessText("Resolution")=="Çözünürlük","Turkish glyphs survive filter");
            Check(UiText.Format("keys.capture","Durdur")=="Durdur: yeni tuşa bas (Esc: vazgeç).","Turkish capture template");
            Check(UiText.Reason("requires Age 3")=="Çağ 3 gerekir","Age gate preserves canonical number");
            Check(UiText.Reason("target has no Value")==UiText.Format("reason.target.value"),"Canonical Value refusal displays the new Might name");
            var badgeMethod = typeof(WorldHealthBar).GetMethod("ValueLabel",BindingFlags.Static|BindingFlags.NonPublic);
            string unknownBadge = (string)badgeMethod.Invoke(null,new object[]{"Player2",null});
            Check(unknownBadge.Contains("Kudret") && unknownBadge.Contains("?") && !unknownBadge.Contains("Value"),"Unknown overhead Might is named without a hidden number");
            Check(UiText.Reason("needs 17 essence")=="17 Esans gerekir","Cost gate preserves live amount");
            Check(UiText.Reason("out of range (12)")=="Menzil dışında (12)","Range gate preserves live range");
            Check(UiText.Reason("[INSUFFICIENT_RESOURCES: Insufficient resources for 2x Worker. Needed: 50F each, Have: (0F, 0W, 0G)] [INSUFFICIENT_RESOURCES: Insufficient resources for 1x Scout.]")=="Kaynak yetersiz.","Validator rejection reads in Turkish, once");
            var step=new ActionData{actionType="TRAIN_UNIT",count=2,unitType="Worker"}; step.Normalize();
            Check(step.description=="2 İşçi üret","Plan step title reads in Turkish");
            Check(UiText.Reason("must target a enemy unit")=="düşman birimi hedeflenmeli","Target gate translates canonical target");
            Check(UiText.Format("op.caster",2,3,"a19f")=="Usta 2/3\na19f","Caster identity remains readable");
            Check(UiText.Reason("Barracks requires Age 2 (current: Age 1).")=="Kışla için Çağ 2 gerekir (şimdi: Çağ 1).","Construction age gate preserves both live ages");
            Check(UiText.Reason("Population cap reached (59/60)")=="Nüfus sınırına ulaşıldı (59/60)","Population gate preserves live counts");
            Check(UiText.Reason("Spearman needs 60F 20W")=="Mızrakçı için 60F 20W gerekir","Production cost presentation preserves canonical amounts");
            GameSettings.Language=1;
            Check(UiText.Reason("requires Age 3")=="Requires Age 3","English gate");
            Check(UiText.Reason("needs 17 essence")=="Needs 17 Essence","English live cost");
            Check(UiText.Reason("needs essence")=="needs essence" && UiText.Reason("must target a unit")=="must target a unit","Malformed prose remains safe");
            Check(UiText.Format("network.open","K7M2Q")=="Room 'K7M2Q' created • share this code with your friend.","Room code preserved in authored network wrapper");
            Check(UiText.Format("ai.chat.you","Ayarlar <tag>")=="<b>You:</b> Ayarlar <tag>","Translation never changes raw placeholder prose");
            Check(UiText.Format("victory.stats","Player2",3,7,"Player1").Contains("03:07"),"Victory duration preserves minutes and seconds");
            var errorLabel=typeof(AiServiceHost).GetMethod("ErrorLabel",BindingFlags.Static|BindingFlags.NonPublic);
            Check((string)errorLabel.Invoke(null,new object[]{"invalid_key","Ayarlar"})=="Invalid API key","Known provider code has authored translation");
            Check((string)errorLabel.Invoke(null,new object[]{"unknown","Ayarlar"})=="Ayarlar","Unknown provider prose remains raw even when it matches a UI alias");
            Check(UiText.Translate(AiServiceHost.ReasonLabel("budget_exhausted"))=="Insufficient AI budget","English budget health reason");
            Check((string)errorLabel.Invoke(null,new object[]{"budget_exhausted","budget_exhausted"})=="Insufficient AI budget","English budget selftest reason");
            Check(UiText.Translate(AiServiceHost.ReasonLabel("budget_unavailable"))=="AI budget record could not be verified","English unavailable budget health reason");
            Check((string)errorLabel.Invoke(null,new object[]{"budget_unavailable","budget_unavailable"})=="AI budget record could not be verified","English unavailable budget selftest reason");
            Check(AiServiceHost.ReasonLabel(null)=="" && AiServiceHost.ReasonLabel("unknown")=="unknown","Unknown health reason preserved");
            Check(AiServiceHost.ReasonLabel("no_api_key")=="API anahtarı yok" && AiServiceHost.ReasonLabel("agent_unavailable")=="ajan yüklenemedi","Existing health reasons preserved");
            GameSettings.Language=0;
            Check(UiText.Translate(AiServiceHost.ReasonLabel("budget_exhausted"))=="AI bütçesinde yeterli tutar yok","Turkish budget health reason");
            Check((string)errorLabel.Invoke(null,new object[]{"budget_exhausted","budget_exhausted"})=="AI bütçesinde yeterli tutar yok","Turkish budget selftest reason");
            Check(UiText.Translate(AiServiceHost.ReasonLabel("budget_unavailable"))=="AI bütçe kaydı doğrulanamadı","Turkish unavailable budget health reason");
            Check(UiText.Format("alert.OBELISK_TARGET",19,15)=="Obelisk hedefi: 19 • senin toplamın: 15","Local Proof alert preserves target/sum");
            foreach (string type in new[] { "UNDER_ATTACK", "BUILDING_DAMAGED", "ENEMY_NEAR_BASE", "POPULATION_CAP_NEAR", "OBELISK_TARGET", "WEATHER_SHIFT" })
            {
                string tr=UiText.Format("alert."+type,19,15);
                GameSettings.Language=1;
                string en=UiText.Format("alert."+type,19,15);
                Check(tr!=en && tr.Contains("19") && en.Contains("19"),"Authored alert bilingual values: "+type);
                GameSettings.Language=0;
            }
            Check(UiText.Entries.Count>100,"Menu catalog loaded");
            foreach(var entry in UiText.Entries)
            {
                Check(!Regex.IsMatch(entry.en,@"\bValues?\b|\bV:") && !Regex.IsMatch(entry.tr,@"Değer|DEĞER|\bV:"),
                    "Military player-facing number must use Might/Kudret: "+entry.key);
                var values=Enumerable.Repeat<object>(1,16).ToArray();
                string.Format(CultureInfo.InvariantCulture,entry.en,values); string.Format(CultureInfo.InvariantCulture,entry.tr,values);
                if(!entry.keyed) Check(UiText.Translate(entry.en)==entry.tr,"Catalog aliases: "+entry.key);
            }
            // Paket A: one word, one meaning. The Obelisk score is Mühür / Seal, achievements are Nişan / Badge, what an AI
            // answer rests on is "Bilgi kaynağı" / "Based on"; the word all three used to share is gone.
            foreach(var entry in UiText.Entries)
            {
                Check(!new[]{"kanıt","Kanıt","KANIT","ispat","İspat","İSPAT"}.Any(entry.tr.Contains),"Retired Turkish term in "+entry.key);
                Check(entry.en.IndexOf("proof",StringComparison.OrdinalIgnoreCase)<0 && entry.en.IndexOf("evidence",StringComparison.OrdinalIgnoreCase)<0,"Retired English term in "+entry.key);
                bool badge=entry.tr.IndexOf("nişan",StringComparison.OrdinalIgnoreCase)>=0 || entry.en.IndexOf("badge",StringComparison.OrdinalIgnoreCase)>=0;
                Check(!badge || entry.key.StartsWith("ach.",StringComparison.Ordinal),"Badge wording outside achievements: "+entry.key);
                bool seal=entry.tr.IndexOf("mühür",StringComparison.OrdinalIgnoreCase)>=0 || Regex.IsMatch(entry.en,@"\bseals?\b",RegexOptions.IgnoreCase);
                Check(!seal || !new[]{"ach.title","ach.button","ach.new","ach.hint"}.Contains(entry.key),"Seal wording names achievements: "+entry.key);
            }
            // Runtime literals shown through the translating TMP filter must exist in the catalog, or English mode shows Turkish.
            var shown=new Regex(@"(?:UiText\.Translate|HudOverlay\.Toast|SetState)\(\s*""([^""\\]*)""|\.text\s*=\s*""([^""\\]*)""|\.text\s*=(?!\s*\$)[^;]*\?\s*""([^""\\]*)""\s*:\s*""([^""\\]*)""");
            foreach(var file in System.IO.Directory.GetFiles("Assets/Scripts","*.cs",System.IO.SearchOption.AllDirectories))
            {
                if(file.Replace('\\','/').Contains("/Editor/")) continue;
                foreach(Match m in shown.Matches(System.IO.File.ReadAllText(file)))
                    foreach(Group g in m.Groups.Cast<Group>().Skip(1))
                        if(g.Success && g.Value.Any(char.IsLetter)) { GameSettings.Language=1; string en=UiText.Translate(g.Value); GameSettings.Language=0;
                            Check(en!=g.Value || UiText.Translate(g.Value)!=g.Value || UiText.Entries.Any(e=>e.en==g.Value),"Uncatalogued UI text in "+System.IO.Path.GetFileName(file)+": "+g.Value); }
            }
            Debug.Log("[LanguageChecks] PASS");
        }
        finally
        {
            if(existed) PlayerPrefs.SetInt("set.language",old); else PlayerPrefs.DeleteKey("set.language");
            GameSettings.ReloadPrefs();
            EditorSceneManager.CloseScene(scene,true); SceneManager.SetActiveScene(previous); UiTheme.RefreshLanguage();
        }
    }
    private static void Check(bool ok,string name) { if(!ok) throw new Exception(name); }
}
#endif
