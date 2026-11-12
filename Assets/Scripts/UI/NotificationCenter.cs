using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum NotificationGroup { Task, Result, General }

// Match-only history of messages the local HUD has already been allowed to show.
public sealed class NotificationHistory
{
    public sealed class Entry
    {
        public int id, count = 1;
        public NotificationGroup group;
        public string message;
        public float time;
        public bool read;
        public Vector3? position;
    }
    public const int Capacity = 120;
    public const float ReadLifetime = 300f;
    private readonly List<Entry> entries = new();
    private int nextId;
    public IReadOnlyList<Entry> Entries => entries;
    public int Unread(NotificationGroup? group = null)
    {
        int count = 0;
        foreach (var entry in entries) if (!entry.read && (!group.HasValue || entry.group == group)) count++;
        return count;
    }
    public void Add(string message, NotificationGroup group, Vector3? position, float now)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        // A repeated alert updates one card, without merging events at different places.
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var e = entries[i];
            if (now - e.time > 8f) break;
            if (e.group != group || e.message != message || e.position.HasValue != position.HasValue
                || position.HasValue && (e.position.Value - position.Value).sqrMagnitude > 64f) continue;
            e.count++; e.time = now; e.read = false;
            entries.RemoveAt(i); entries.Add(e);
            return;
        }
        if (entries.Count >= Capacity)
        {
            int old = entries.FindIndex(e => e.read && e.group == NotificationGroup.General);
            entries.RemoveAt(old >= 0 ? old : 0);
        }
        entries.Add(new Entry { id = ++nextId, group = group, message = message, position = position, time = now });
    }
    public void MarkRead(NotificationGroup group) { foreach (var e in entries) if (e.group == group) e.read = true; }
    public void Remove(int id) => entries.RemoveAll(e => e.id == id);
    public void ClearRead() => entries.RemoveAll(e => e.read);
    public void Clear() => entries.Clear();
    public bool Prune(float now) => entries.RemoveAll(e => e.read && e.group == NotificationGroup.General && now - e.time >= ReadLifetime) > 0;
}

public sealed class NotificationCenter : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    public NotificationHistory History { get; } = new();
    private GameObject drawer;
    private RectTransform canvasRect, content;
    private TMP_Text badge, live;
    private GameObject unreadPlate;
    private readonly List<TMP_Text> tabs = new();
    private readonly Dictionary<NotificationHistory.Entry,TMP_Text> timestamps = new();
    private NotificationGroup selected = NotificationGroup.Task;
    private bool dirty;
    private bool scrollToTop;
    private float nextRefresh;
    private int language = -1;
    private RTSNetworkManager network;

    public void Initialize(GameObject canvas)
    {
        canvasRect = (RectTransform)canvas.transform;
        var bell = UiTheme.Rect(canvas, "NotificationBell", Vector2.one, Vector2.one);
        // Sits in the ribbon row, left of the Tablo button, so it never covers the AI drawer or the ribbon's second row.
        var board = canvasRect.Find("AoE_TopRibbon/Scoreboard_TopBtn") as RectTransform;
        float right = board != null ? board.anchoredPosition.x - board.sizeDelta.x - 8 : -20;
        UiTheme.At(bell, Vector2.one, Vector2.one, new Vector2(right, -12), new Vector2(44, 44));
        bell.gameObject.AddComponent<CanvasRenderer>();
        var graphic = bell.gameObject.AddComponent<NotificationBellGraphic>();
        graphic.color = UiTheme.Gold;
        Button button = bell.gameObject.AddComponent<NfButton>(); button.targetGraphic = graphic;
        button.onClick.AddListener(() => SetOpen(!IsOpen));
        unreadPlate=UiTheme.Rect(bell.gameObject,"UnreadBadge",new Vector2(.45f,.45f),new Vector2(1.1f,1.1f)).gameObject;
        UiTheme.Sliced(unreadPlate,"NF_Pill",UiTheme.Reject,false);
        badge = UiTheme.Text(unreadPlate,"Unread",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,
            13,UiTheme.Ivory,"",TextAlignmentOptions.Center,true);
        badge.raycastTarget = false;
        unreadPlate.SetActive(false);

        drawer = UiTheme.Panel(canvas,"NotificationCenter",Vector2.one,Vector2.one,UiTheme.WoodDark).gameObject;
        var rect = (RectTransform)drawer.transform;
        rect.pivot = Vector2.one;
        UiTheme.Text(drawer,"Title",new Vector2(0,1),Vector2.one,new Vector2(18,-46),new Vector2(-64,-12),23,UiTheme.GoldText,UiText.Format("notifications.title"));
        UiTheme.Button(drawer,"Close",new Vector2(1,1),Vector2.one,"×",UiTheme.ButtonWood,()=>SetOpen(false));
        UiTheme.At((RectTransform)drawer.transform.Find("Close"),Vector2.one,Vector2.one,new Vector2(-12,-12),new Vector2(38,34));
        for (int i=0;i<3;i++)
        {
            var group = (NotificationGroup)i;
            var tab = UiTheme.Button(drawer,"Tab"+i,new Vector2(i/3f,1),new Vector2((i+1)/3f,1),"",UiTheme.ButtonWood,()=>Select(group),14);
            var rt=(RectTransform)tab.transform;rt.offsetMin=new Vector2(8,-92);rt.offsetMax=new Vector2(-8,-54);
            tabs.Add(tab.GetComponentInChildren<TMP_Text>());
        }
        live = UiTheme.Text(drawer,"LiveTask",new Vector2(0,1),Vector2.one,new Vector2(18,-184),new Vector2(-18,-100),15,UiTheme.GoldText,"");
        live.textWrappingMode=TextWrappingModes.Normal;live.overflowMode=TextOverflowModes.Overflow;
        var scrollRoot=UiTheme.Rect(drawer,"History",new Vector2(0,0),Vector2.one,new Vector2(14,58),new Vector2(-14,-194));
        var scroll=scrollRoot.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;
        var viewport=UiTheme.Rect(scrollRoot.gameObject,"Viewport",Vector2.zero,Vector2.one);
        viewport.gameObject.AddComponent<Image>().color=new Color(0,0,0,.12f);
        viewport.gameObject.AddComponent<RectMask2D>();scroll.viewport=viewport;
        content=UiTheme.Rect(viewport.gameObject,"Content",new Vector2(0,1),Vector2.one);content.pivot=new Vector2(.5f,1);
        var layout=content.gameObject.AddComponent<VerticalLayoutGroup>();layout.spacing=8;layout.childControlHeight=true;layout.childForceExpandHeight=false;layout.childControlWidth=true;layout.childForceExpandWidth=true;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;scroll.content=content;
        UiTheme.Button(drawer,"ClearRead",new Vector2(0,0),new Vector2(.5f,0),UiText.Format("notifications.clearRead"),UiTheme.ButtonWood,()=>{History.ClearRead();dirty=true;},14);
        UiTheme.Button(drawer,"ClearAll",new Vector2(.5f,0),new Vector2(1,0),UiText.Format("notifications.clearAll"),UiTheme.ButtonWood,()=>{History.Clear();dirty=true;},14);
        foreach(string name in new[]{"ClearRead","ClearAll"})
        {var rt=(RectTransform)drawer.transform.Find(name);rt.offsetMin=new Vector2(12,12);rt.offsetMax=new Vector2(-12,46);}
        drawer.SetActive(false);
        network=RTSNetworkManager.Instance;
        if(network!=null)network.OnMatchStarted+=ResetMatch;
    }

    public void Add(string message, NotificationGroup group, Vector3? position)
    {
        if(position.HasValue && !HudOverlay.CanLocate(position.Value))position=null;
        History.Add(message,group,position,Time.unscaledTime);dirty=true;
    }
    public void SetOpen(bool open)
    {
        IsOpen=open;drawer.SetActive(open);
        if(open){AiCommanderPanel.Instance?.HidePanel();Select(selected);drawer.transform.SetAsLastSibling();}
        UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
    }
    public void Close() => SetOpen(false);
    private void Select(NotificationGroup group)
    {
        selected=group;History.MarkRead(group);dirty=true;
        scrollToTop=true;
        var scroll=content.GetComponentInParent<ScrollRect>();scroll.verticalNormalizedPosition=1;
    }
    private void ResetMatch(){History.Clear();SetOpen(false);dirty=true;}
    private void OnDestroy() { if(network!=null)network.OnMatchStarted-=ResetMatch;IsOpen=false; }
    private void LateUpdate()
    {
        if(!scrollToTop || !IsOpen)return;
        Canvas.ForceUpdateCanvases();
        var scroll=content.GetComponentInParent<ScrollRect>();scroll.StopMovement();scroll.verticalNormalizedPosition=1;
        scrollToTop=false;
    }
    private void Update()
    {
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh=Time.unscaledTime+.25f;
        RefreshView();
    }
    public void RefreshView()
    {
        if(History.Prune(Time.unscaledTime))dirty=true;
        bool translated=language!=GameSettings.Language;language=GameSettings.Language;
        if(translated)dirty=true;
        int unread=History.Unread();badge.text=unread>0?(unread>99?"99+":unread.ToString()):"";
        unreadPlate.SetActive(unread>0);
        for(int i=0;i<tabs.Count;i++)
        {
            int count=History.Unread((NotificationGroup)i);
            tabs[i].text=UiText.Format("notifications.group"+i)+(count>0?$" ({count})":"");
            tabs[i].color=selected==(NotificationGroup)i?UiTheme.GoldText:UiTheme.Ivory;
        }
        if(!IsOpen)return;
        var net=RTSNetworkManager.Instance;
        if(EscMenuUI.IsOpen || net!=null && net.lobbyState!=NetworkLobbyState.InGame){SetOpen(false);return;}
        var rect=(RectTransform)drawer.transform;
        rect.anchoredPosition=new Vector2(-78,-132);
        rect.sizeDelta=new Vector2(Mathf.Min(560,canvasRect.rect.width-96),Mathf.Max(360,canvasRect.rect.height*.68f-132));
        var proof=ObeliskProofManager.Instance;
        string team=SelectionManager.Instance!=null?SelectionManager.Instance.playerTeam:"Player1";
        live.text=selected==NotificationGroup.Task && proof!=null
            ? (proof.Active?UiText.Format("notifications.live",proof.Target,Mathf.CeilToInt(proof.Remaining),ObeliskProofManager.ValueSum(team),proof.ProofsP1,proof.ProofsP2):UiText.Format("notifications.noTask",proof.ProofsP1,proof.ProofsP2))
            : "";
        live.gameObject.SetActive(selected==NotificationGroup.Task && proof!=null);
        var historyRect=(RectTransform)drawer.transform.Find("History");
        historyRect.offsetMax=new Vector2(-14,live.gameObject.activeSelf?-194:-100);
        if(!dirty)
        {
            foreach(var pair in timestamps)if(pair.Value!=null)
            {var text=Metadata(pair.Key);if(pair.Value.text!=text)pair.Value.text=text;}
            return;
        }
        dirty=false;
        timestamps.Clear();
        float scrollPosition=content.GetComponentInParent<ScrollRect>().verticalNormalizedPosition;
        for(int i=content.childCount-1;i>=0;i--)
        {
            var child=content.GetChild(i).gameObject;child.SetActive(false);
            if(Application.isPlaying)Destroy(child);else DestroyImmediate(child);
        }
        int rows=0;
        for(int i=History.Entries.Count-1;i>=0;i--)
        {
            var entry=History.Entries[i];if(entry.group!=selected)continue;
            AddRow(entry);rows++;
        }
        if(rows==0)UiTheme.Text(content.gameObject,"Empty",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,16,UiTheme.Muted,UiText.Format("notifications.empty")).gameObject.AddComponent<LayoutElement>().preferredHeight=50;
        Canvas.ForceUpdateCanvases();content.GetComponentInParent<ScrollRect>().verticalNormalizedPosition=scrollPosition;
    }
    private void AddRow(NotificationHistory.Entry entry)
    {
        var row=UiTheme.Panel(content.gameObject,"Notification"+entry.id,Vector2.zero,Vector2.one,UiTheme.Wood,card:true).gameObject;
        var text=UiTheme.Text(row,"Message",Vector2.zero,Vector2.one,new Vector2(12,43),new Vector2(-46,-10),16,UiTheme.Ivory,entry.message);
        text.richText=false;text.textWrappingMode=TextWrappingModes.Normal;text.overflowMode=TextOverflowModes.Overflow;
        float height=Mathf.Max(90,text.GetPreferredValues(entry.message,Mathf.Max(140,((RectTransform)drawer.transform).rect.width-100),0).y+56);
        row.AddComponent<LayoutElement>().preferredHeight=height;
        timestamps[entry]=UiTheme.Text(row,"Meta",Vector2.zero,new Vector2(1,0),new Vector2(12,6),new Vector2(-130,32),16,UiTheme.Muted,Metadata(entry));
        var remove=UiTheme.Button(row,"Remove",new Vector2(1,1),Vector2.one,"×",UiTheme.ButtonWood,()=>{History.Remove(entry.id);dirty=true;},16);
        UiTheme.At((RectTransform)remove.transform,Vector2.one,Vector2.one,new Vector2(-6,-6),new Vector2(28,28));
        if(entry.position.HasValue && HudOverlay.CanLocate(entry.position.Value))
        {
            var go=UiTheme.Button(row,"Locate",new Vector2(1,0),new Vector2(1,0),UiText.Format("notifications.locate"),UiTheme.ButtonWood,()=>
            {
                if(HudOverlay.CanLocate(entry.position.Value))RTSCameraController.Instance?.FocusOnPosition(entry.position.Value,true);
                SetOpen(false);
            },12);
            UiTheme.At((RectTransform)go.transform,Vector2.right,Vector2.right,new Vector2(-6,5),new Vector2(112,32));
        }
    }
    private static string Metadata(NotificationHistory.Entry entry) =>
        (Time.unscaledTime-entry.time<60?UiText.Format("notifications.justNow"):UiText.Format("notifications.ago",Mathf.FloorToInt((Time.unscaledTime-entry.time)/60)))+(entry.count>1?$" · ×{entry.count}":"")+(entry.read?"":" · "+UiText.Format("notifications.new"));
}

// Native UI geometry keeps the bell crisp at any HUD scale without a font/emoji dependency.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class NotificationBellGraphic : MaskableGraphic, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
{
    public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData data) => HudOverlay.ShowTip(UiText.Format("notifications.title"));
    public void OnPointerExit(UnityEngine.EventSystems.PointerEventData data) => HudOverlay.HideTip();
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();Rect r=rectTransform.rect;Vector2 c=r.center;float radius=Mathf.Min(r.width,r.height)*.48f;
        Disc(vh,c,radius,new Color(.035f,.055f,.09f,.98f));
        for(int i=0;i<64;i++)
        {
            float a=i*Mathf.PI/32,b=(i+1)*Mathf.PI/32;
            Quad(vh,c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius,c+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*radius,
                c+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*(radius-2),c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(radius-2),color);
        }
        Vector2[] bell={new(-.52f,-.3f),new(-.38f,-.12f),new(-.31f,.38f),new(-.16f,.56f),new(.16f,.56f),new(.31f,.38f),new(.38f,-.12f),new(.52f,-.3f)};
        for(int i=0;i<bell.Length;i++)Triangle(vh,c,c+bell[i]*radius*.85f,c+bell[(i+1)%bell.Length]*radius*.85f,color);
        Disc(vh,c+Vector2.down*radius*.42f,radius*.11f,color);Disc(vh,c+Vector2.up*radius*.56f,radius*.08f,color);
    }
    private static void Disc(VertexHelper vh,Vector2 center,float radius,Color col)
    {for(int i=0;i<48;i++)Triangle(vh,center,center+new Vector2(Mathf.Cos(i*Mathf.PI/24),Mathf.Sin(i*Mathf.PI/24))*radius,center+new Vector2(Mathf.Cos((i+1)*Mathf.PI/24),Mathf.Sin((i+1)*Mathf.PI/24))*radius,col);}
    private static void Triangle(VertexHelper vh,Vector2 a,Vector2 b,Vector2 c,Color col)
    {int n=vh.currentVertCount;vh.AddVert(a,col,Vector2.zero);vh.AddVert(b,col,Vector2.zero);vh.AddVert(c,col,Vector2.zero);vh.AddTriangle(n,n+1,n+2);}
    private static void Quad(VertexHelper vh,Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color col)
    {Triangle(vh,a,b,c,col);Triangle(vh,a,c,d,col);}
}
