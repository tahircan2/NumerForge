using System.Collections.Generic;
using UnityEngine;

// Presentation only: one selected pending action, no orders, colliders or resource reservations.
public sealed class AiPlanPreview : MonoBehaviour
{
    private AiCommanderPanel owner;
    private ActionPlanData plan;
    private ActionData action;
    private LineRenderer outline, direction;
    private Material material;
    private float nextDraw;
    public string SelectedPlanId => plan?.plan_id;
    public bool Visible => isActiveAndEnabled && outline != null && outline.positionCount > 0;

    public void Initialize(AiCommanderPanel panel)
    {
        owner=panel;
    }
    private LineRenderer Line(string name)
    {
        var go=new GameObject(name);go.transform.SetParent(transform,false);
        var line=go.AddComponent<LineRenderer>();line.sharedMaterial=material;line.widthMultiplier=.15f;
        line.startColor=UiTheme.Gold;line.endColor=UiTheme.GoldGlow;
        line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;
        line.positionCount=0;return line;
    }
    public void Select(ActionPlanData selectedPlan,ActionData selectedAction)
    {
        plan=selectedPlan;action=selectedAction;Refresh();
        if(Visible && TryPosition(action,owner.CurrentPlayerId,out var position))
            RTSCameraController.Instance?.FocusOnPosition(position,true);
    }
    public void Clear() {plan=null;action=null;if(outline!=null)outline.positionCount=0;if(direction!=null)direction.positionCount=0;}
    private void OnDestroy(){if(material!=null)Destroy(material);}
    private void LateUpdate()
    {
        if(Time.unscaledTime<nextDraw)return;
        nextDraw=Time.unscaledTime+.25f;Refresh();
    }
    public void Refresh()
    {
        if(outline==null)
        {
            // An unopened, inactive drawer gets no material whose OnDestroy could be skipped.
            if(owner==null || plan==null || owner.PendingPlan!=plan || !owner.IsOpen)return;
            material=new Material(Shader.Find("Sprites/Default"));
            outline=Line("Target");direction=Line("Direction");
        }
        outline.positionCount=direction.positionCount=0;
        if(owner==null || plan==null || owner.PendingPlan!=plan || !owner.IsOpen
            || NotificationCenter.IsOpen || EscMenuUI.IsOpen || GameVictoryManager.Instance!=null && GameVictoryManager.Instance.IsGameEnded
            || RTSNetworkManager.Instance!=null && RTSNetworkManager.Instance.lobbyState!=NetworkLobbyState.InGame
            || BuildingPlacementManager.Instance!=null && BuildingPlacementManager.Instance.IsPlacing)return;
        if(!TryPosition(action,owner.CurrentPlayerId,out var target))return;
        if(action.actionType=="BUILD" && System.Enum.TryParse(action.buildingType,out BuildingType type))
        {
            target=BuildingPlacementManager.SnapToFootprint(type,target);
            float half=GameData.GetBuilding(type).footprintTiles*GridManager.Instance.nodeRadius;
            outline.positionCount=5;
            for(int i=0;i<5;i++){int a=(i%4)^((i%4)>>1);outline.SetPosition(i,Ground(target+new Vector3((a&1)==0?-half:half,0,(a>>1)==0?-half:half)));}
        }
        else
        {
            float radius=.85f;
            if(action.actionType=="CAST_OPERATION")radius=Mathf.Max(radius,GameData.GetOperation(action.operationType)?.radius??0);
            outline.positionCount=49;
            for(int i=0;i<49;i++){float angle=i*Mathf.PI/24;outline.SetPosition(i,Ground(target+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius)));}
        }
        if(action.actionType=="MOVE_GROUP")
        {
            // Separate spokes show membership and direction, never a computed safe route.
            var points=new List<Vector3>();
            if(action.unitIds!=null)foreach(var unit in FogOfWarManager.RegisteredUnits)
                if(unit!=null && unit.teamId==owner.CurrentPlayerId && !unit.IsDead && !unit.IsGarrisoned && action.unitIds.Contains(unit.unitId))
                {points.Add(Ground(target));points.Add(Ground(unit.transform.position));points.Add(Ground(target));}
            direction.positionCount=points.Count;for(int i=0;i<points.Count;i++)direction.SetPosition(i,points[i]);
        }
    }
    private static Vector3 Ground(Vector3 p){p.y=MapVisualBuilder.GetTerrainHeightAtWorld(p)+.25f;return p;}

    public static Unit VisibleTarget(string id,string team)
    {
        if(string.IsNullOrEmpty(team) || string.IsNullOrEmpty(id))return null;
        foreach(var unit in FogOfWarManager.RegisteredUnits)
            if(unit!=null && unit.unitId==id && !unit.IsDead && !unit.IsGarrisoned
                && (unit.teamId==team || VisibilityService.IsEnemyVisible(team,unit.transform.position)))return unit;
        return null;
    }
    public static bool TryPosition(ActionData action,string team,out Vector3 position)
    {
        position=default;if(action==null || GridManager.Instance==null)return false;
        if(action.actionType=="CAST_OPERATION")
        {
            var target=VisibleTarget(action.targetUnitId,team);if(target==null)return false;
            position=target.transform.position;return true;
        }
        if(action.actionType!="BUILD" && action.actionType!="MOVE_GROUP" && action.actionType!="TRAIN_UNIT")return false;
        var tile=action.targetTile;
        if(tile==ActionData.NoTile && !GameActionValidator.TryResolveZoneTile(action.targetZone,out tile))return false;
        var grid=GridManager.Instance;
        if(!CoordinateUtility.IsInBounds(tile,grid.gridSizeX,grid.gridSizeY))return false;
        position=CoordinateUtility.GridToWorld(tile,grid.gridSizeX,grid.gridSizeY,grid.nodeRadius*2);
        // A named zone must not reveal the generated position of an undiscovered landmark.
        return action.targetTile!=ActionData.NoTile || VisibilityService.IsPositionExplored(team,position);
    }

    public sealed class Projection
    {
        private readonly Dictionary<Unit,int> values=new();
        private readonly HashSet<Unit> conditional=new();
        private bool movedOrArea;
        public void Reset(){values.Clear();conditional.Clear();movedOrArea=false;}
        public void Note(ActionData a){if(a?.actionType=="MOVE_GROUP")movedOrArea=true;}
        public string Describe(string team,GameData.OperationDef def,Unit caster,Unit target,int n,string block)
        {
            if(def==null || caster==null || caster.teamId!=team || caster.IsDead || caster.IsGarrisoned || target==null || target.IsDead || target.IsGarrisoned
                || target.teamId!=team && !VisibilityService.IsEnemyVisible(team,target.transform.position))return UiText.Format("plan.effect.unavailable");
            block ??= OperationService.TargetBlock(caster,def,target,n);
            if(def.name=="MEASURE")return UiText.Format("preview.reveal",def.revealSeconds);
            if(target.teamId!=team && (!VisibilityService.IsEnemyVisible(team,target.transform.position) || !target.isValueRevealed))
            {
                if(def.radius>0)movedOrArea=true;
                return UiText.Format("plan.effect.unknown");
            }
            bool delayed=block!=null && block.StartsWith("out of range");
            if(block!=null || movedOrArea || conditional.Contains(target))
            {
                conditional.Add(target);
                return UiText.Format(delayed?"plan.effect.approach":"plan.effect.conditional");
            }
            int before=values.TryGetValue(target,out int projected)?projected:target.unitValue;
            // TargetBlock has checked parameter bounds, including the divisor.
            int after=OperationService.ValueAfter(def,before,n);values[target]=after;
            string result=UiText.Format("plan.effect.value",before,after);
            float duration=OperationService.EffectiveDuration(caster,def);
            if(duration>0 && after>before){conditional.Add(target);result+=" · "+UiText.Format("preview.temporary",after-before,duration);}
            if(def.radius>0){movedOrArea=true;result+=" · "+UiText.Format("preview.area",def.radius);}
            return result;
        }
    }
}
