using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Local command-grid key capture; one mapping per physical slot across unit contexts.</summary>
public class CommandBindingsPanel : MonoBehaviour
{
    private static CommandBindingsPanel active;
    public static bool IsOpen => active != null && active.gameObject.activeInHierarchy;
    /// <summary>True only for the stand-alone modal; the Settings tab copy lets Esc close the Settings screen.</summary>
    public static bool IsModalOpen => IsOpen && !active.inline;
    private bool inline;
    public static bool IsCapturing => IsOpen && active.capture >= 0;
    private int capture = -1;
    private TMP_Text hint;
    private readonly TMP_Text[] keys = new TMP_Text[Labels.Length];
    private static int Grid => GameSettings.CommandDefaults.Length; // slots past the grid: alert, then army select
    private static readonly string[] Labels = { "Durdur", "Saldır", "Konumu koru", "Topla / Kaynak", "Çıkar / Dikilitaş", "Ölç / Yük bırak",
        "Çarp / Kışla", "Böl / Okçuluk", "Kare / Ahır", "Sıfırla / Kuşatma", "Gözlemevi", "Akademi", "Ev", "Toplama kampı",
        "Hat düzeni", "Kutu düzeni", "Savaş düzeni", "Kanat düzeni", "Son saldırıya git", "Tüm ordu (Ctrl+)" };

    public static GameObject Build(GameObject parent)
    {
        var overlay = UiTheme.ModalBackdrop(parent, "CommandBindings", .92f);
        var panel = UiTheme.Panel(overlay, "Box", new Vector2(.12f,.12f),new Vector2(.88f,.88f),UiTheme.Wood).gameObject;
        var control = overlay.AddComponent<CommandBindingsPanel>();
        Populate(panel, control);
        UiTheme.Button(panel,"Close",new Vector2(.52f,.04f),new Vector2(.84f,.14f),"Kapat",UiTheme.ButtonWood,()=>overlay.SetActive(false),16);
        overlay.SetActive(false);
        return overlay;
    }

    /// <summary>The same capture grid inside a Settings page (C8): no title, no close button.</summary>
    public static void BuildInline(RectTransform page)
    {
        var host = UiTheme.Rect(page.gameObject, "CommandBindingsInline", Vector2.zero, Vector2.one);
        host.gameObject.AddComponent<LayoutElement>().minHeight = 560f;
        var control = host.gameObject.AddComponent<CommandBindingsPanel>();
        control.inline = true;
        Populate(host.gameObject, control);
        host.Find("Title").gameObject.SetActive(false);
    }

    private static void Populate(GameObject panel, CommandBindingsPanel control)
    {
        UiTheme.Text(panel,"Title",new Vector2(0,.89f),Vector2.one,new Vector2(24,0),new Vector2(-24,-8),26,UiTheme.GoldText,
            "Komut kısayolları",TextAlignmentOptions.Center,true);
        control.hint = UiTheme.Text(panel,"Hint",new Vector2(0,.78f),new Vector2(1,.89f),new Vector2(24,0),new Vector2(-24,0),16,
            UiTheme.Ivory,"Komut seç, yeni tuşa bas. Kullanılan tuşlar yer değiştirir; Esc iptal eder.",TextAlignmentOptions.Center);
        for(int i=0;i<Labels.Length;i++)
        {
            int slot=i; int col=i%3; int row=i/3;
            var btn=UiTheme.Button(panel,"Slot_"+i,new Vector2(.04f+col*.31f,.68f-row*.088f),new Vector2(.34f+col*.31f,.76f-row*.088f),
                Labels[i],UiTheme.ButtonWood,()=>control.BeginCapture(slot),16);
            var label=(RectTransform)btn.transform.Find("Label"); label.offsetMax=new Vector2(-52,-3);
            control.keys[i]=UiTheme.Text(btn.gameObject,"Key",new Vector2(1,0),Vector2.one,new Vector2(-48,0),new Vector2(-6,0),20,
                UiTheme.GoldText,"",TextAlignmentOptions.Center);
        }
        UiTheme.Button(panel,"Reset",new Vector2(.16f,.04f),new Vector2(.48f,.14f),"Varsayılanlar",UiTheme.ButtonWood,()=>
        { control.capture=-1; GameSettings.ResetCommandKeys(); control.Refresh(); control.hint.text="Varsayılan komut tuşları geri yüklendi."; },16);
    }

    private void OnEnable() { active=this; capture=-1; if(!inline) transform.SetAsLastSibling(); Refresh(); }
    private void OnDisable() { capture=-1; if(active==this) active=null; PlayerPrefs.Save(); }
    private void BeginCapture(int slot)
    {
        capture=slot;
        hint.text=UiText.Format("keys.capture",UiText.Translate(Labels[slot]));
        Refresh();
    }
    private void Refresh()
    {
        for(int i=0;i<keys.Length;i++) if(keys[i]!=null) keys[i].text=capture==i?"…":i<Grid?GameSettings.CommandKeyLabel(GameSettings.CommandKey(GameSettings.CommandDefaults[i]))
            :i==Grid?GameSettings.AlertKey.ToString():"Ctrl+"+GameSettings.ArmyKey;
    }
    private void Update()
    {
        var keyboard=Keyboard.current;
        if(keyboard==null) return;
        if(keyboard.escapeKey.wasPressedThisFrame)
        {
            if(capture<0) { if(!inline) gameObject.SetActive(false); }
            else { capture=-1; hint.text="Tuş değişikliği iptal edildi."; Refresh(); }
            return;
        }
        if(capture<0) return;
        foreach(var key in keyboard.allKeys)
        {
            if(!key.wasPressedThisFrame) continue;
            if(key.keyCode==Key.LeftCtrl||key.keyCode==Key.RightCtrl) continue; // Ctrl alone is the army select's modifier
            bool bound=capture<Grid?GameSettings.TryBindCommand(GameSettings.CommandDefaults[capture],key.keyCode,out string why)
                :GameSettings.TryBindShortcut(capture-Grid,key.keyCode,out why);
            if(!bound) { hint.text=why; return; }
            capture=-1; hint.text="Tuşlar kaydedildi. Yeni etiketler komut panelinde görünür."; Refresh(); return;
        }
    }
}
