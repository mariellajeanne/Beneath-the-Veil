using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    public partial class GameInterface
    {
        private readonly ManualRoutePlan routePlan=new ManualRoutePlan();
        private RectTransform routeOverlay;
        public ManualRoutePlan PlannedRoute => routePlan;

        // Horizontal positions of the planner's two scrolling rows, kept across rebuilds (negative: choose a default).
        private float plannerSelectorScroll=-1,plannerRouteScroll=-1;
        private bool plannerSlideToEnd;
        private ScrollRect plannerSelector,plannerRoute;
        public ScrollRect PlannerRouteScroll => plannerRoute;
        public ScrollRect PlannerSelectorScroll => plannerSelector;

        // Layout: two columns of about 65% / 35% of the Journal's content width, both fitting without vertical scroll.
        private const float PlannerHeight=680,BuildWidth=1100,SummaryX=1118,SummaryWidth=590;
        private const float RouteLeft=34,RouteNode=96,RoutePitch=152,SelectorNode=72,SelectorPitch=96,SlotNode=72;

        private bool RestoredOnRoute(int floor) => session.Knowledge.Visited.Contains(floor)
            && session.Tower.GetFloor(floor)!=null && session.Tower.GetFloor(floor).Sanctuary!=null
            && session.Tower.GetFloor(floor).Sanctuary.IsRestored;

        /// <summary>Floors the player may plan from: visited floors and any floor an earned connection names.</summary>
        private List<int> PlannerStartFloors()
        {
            var known=new HashSet<int>{session.CurrentFloor};
            for(int f=1;f<=21;f++)
            {
                int[] outgoing=session.Knowledge.Outgoing(f);
                if(session.Knowledge.Visited.Contains(f) || outgoing.Length>0) known.Add(f);
                foreach(int to in outgoing) if(to<=21) known.Add(to);
            }
            known.RemoveWhere(f=>f<1 || f>21);
            return known.OrderBy(f=>f).ToList();
        }

        /// <summary>Travel-only estimate. Live plans start from current Vitality; hypothetical plans assume full Vitality.</summary>
        private struct RouteEstimate {public int legs,remainingLegs,start,total,upcoming,remaining,failsBefore;public bool feasible;}

        private RouteEstimate EstimateRoute()
        {
            int cost=session.Rules.travelCost;
            var e=new RouteEstimate{legs=routePlan.Floors.Count-1};
            e.remainingLegs=routePlan.Hypothetical?e.legs:routePlan.RemainingLegs;
            e.start=routePlan.Hypothetical?session.Rules.maximumVitality:session.Vitality;
            e.total=e.legs*cost;e.upcoming=e.remainingLegs*cost;e.remaining=e.start-e.upcoming;
            // Elevator travel may never leave the player at zero or below: find the first ride that would.
            int from=routePlan.Hypothetical?0:routePlan.Position,v=e.start;e.failsBefore=0;
            for(int k=1;k<=e.remainingLegs;k++) {v-=cost;if(v<=0) {e.failsBefore=routePlan.Floors[from+k];break;}}
            e.feasible=e.failsBefore==0;
            return e;
        }

        private void RebuildPlanner(bool slideToEnd=false,bool resetRows=false)
        {
            if(plannerSelector!=null) plannerSelectorScroll=plannerSelector.horizontalNormalizedPosition;
            if(plannerRoute!=null) plannerRouteScroll=plannerRoute.horizontalNormalizedPosition;
            if(resetRows) {plannerSelectorScroll=-1;plannerRouteScroll=0;}
            plannerSlideToEnd=slideToEnd;
            RefreshRouteOverlay();Journal(4);
        }

        /// <summary>Re-anchors the graph on <paramref name="floor"/>; the selected route (and its tracking) is kept.</summary>
        private void ChooseStart(int floor)
        {
            GuideNotePlannerAnchor(floor);
            if(graphAnchor!=null && floor==graphAnchor.floor) return;
            plannerSelectorScroll=plannerSelector!=null?plannerSelector.horizontalNormalizedPosition:-1;
            ResetGraph(floor);Journal(4);
        }

        /// <summary>Vertically centred, but kept above the enlarged Floor corner widget and below the top HUD.</summary>
        private static float OverlayTop(float height) => Mathf.Max(170, Mathf.Min((1080-height)/2, CornerHudTop-16-height));

        // Fullscreen planner (graph, summary and controls over the whole Journal; state is shared).
        private bool plannerFullscreen;
        public bool PlannerFullscreen => plannerFullscreen;
        public void SetPlannerFullscreen(bool on) { plannerFullscreen=on; CloseGraphMenu(); RebuildPlanner(); }

        // two panels. Left: DISCOVERED FLOORS (scrolling list) with collapsible Route Details beneath.
        // Right: the Route Graph filling the remaining space; every control and readout floats over it.
        private const float SidebarWidth=360,SidebarGap=16,FloorRow=72,DetailsHeight=292;
        private bool plannerDetails;
        public bool PlannerDetailsShown => plannerDetails;
        private void TogglePlannerDetails() { plannerDetails=!plannerDetails; RebuildPlanner(); }

        private void BuildRoutePlanner(RectTransform content)
        {
            if(routePlan.Floors.Count==0) routePlan.Clear(session.CurrentFloor);
            routePlan.CheckPosition(session.CurrentFloor);
            // A resumed route lesson that needs the graph gets the current floor selected (never an empty, locked graph).
            if(graphAnchor==null && guideActive && guideReached>PSelectCurrent && guideReached<=PSetDest) ResetGraph(session.CurrentFloor);
            plannerSelector=null;plannerRoute=null;
            if(plannerFullscreen && overlay!=null)
            {
                content.sizeDelta=new Vector2(1708,10);
                BuildFullscreenPlanner();
                return;
            }
            var side=FramedPanel("Discovered floors panel",content,0,0,SidebarWidth,PlannerHeight,Surface).transform;
            journalAnchors["planner:left"]=(RectTransform)side;
            BuildFloorSidebar(side);
            BuildRouteGraph(content,SidebarWidth+SidebarGap,0,1708-SidebarWidth-SidebarGap,PlannerHeight,false);
            content.sizeDelta=new Vector2(1708,PlannerHeight);
        }

        // ----- Left panel: discovered floors -----

        private void BuildFloorSidebar(Transform panel)
        {
            float w=SidebarWidth;
            Text("Discovered floors heading",panel,"DISCOVERED FLOORS",22,16,w-44,36,26,true);
            List<int> floors=PlannerStartFloors();
            if(graphAnchor!=null && !floors.Contains(graphAnchor.floor)) {floors.Add(graphAnchor.floor);floors.Sort();}
            Text("Discovered floors count",panel,$"{floors.Count} / 21 discovered",22,54,w-44,28,21,true).color=Gold;
            Text("Discovered floors subtitle",panel,"Visited or revealed",22,82,w-44,26,19).color=Secondary;
            float listTop=116,listHeight=PlannerHeight-listTop-14-(plannerDetails?DetailsHeight+10:0);
            Scroll(panel,10,listTop,w-20,listHeight,out RectTransform list);
            for(int i=0;i<floors.Count;i++)
            {
                int floor=floors[i];float y=i*FloorRow;
                bool selected=graphAnchor!=null && floor==graphAnchor.floor,current=floor==session.CurrentFloor;
                if(selected)
                {
                    // only the circular ring marks the selection (no rectangular row band).
                    var ring=Panel("Selected start ring",list,6,y+3,66,66,Accent);
                    ring.sprite=KnowledgeVisuals.SolidRing();ring.raycastTarget=false;
                }
                var node=Button("Start floor "+floor.ToString("00"),list,floor.ToString("00"),11,y+8,56,56,()=>ChooseStart(floor),true,24);
                journalAnchors["startsel:"+floor]=(RectTransform)node.transform;
                KnowledgeVisuals.FloorNode(node,FloorKnowledgeOf(floor),56);
                DirectReachBadge(node.transform,floor);
                var name=Text("Discovered floor name",list,$"Floor {floor:00}",84,y+(current||selected?8:20),200,32,24,true);
                name.raycastTarget=false;
                string tag=selected&&current?"SELECTED · CURRENT":current?"CURRENT FLOOR":selected?"SELECTED":"";
                if(tag!="")
                {
                    // Current (where you stand) is gold; selected (the graph's centre) is violet.
                    var caption=Text("Start floor status",list,tag,84,y+38,230,26,17,true);
                    caption.color=current&&!selected?Gold:current?Gold:Accent;caption.raycastTarget=false;
                }
            }
            list.sizeDelta=new Vector2(w-42,Mathf.Max(10,floors.Count*FloorRow));
            if(plannerDetails) BuildRouteDetails(panel,10,PlannerHeight-DetailsHeight-12,w-20,DetailsHeight);
        }

        /// <summary>Starting HP, rides, the full floor sequence, warnings and the estimate's limits.</summary>
        private void BuildRouteDetails(Transform parent,float x,float y,float w,float h)
        {
            var e=EstimateRoute();
            var box=FramedPanel("Route details",parent,x,y,w,h,new Color(Ink.r,Ink.g,Ink.b,.92f));
            var t=box.transform;
            Text("Route details heading",t,"ROUTE DETAILS",16,10,w-32,30,21,true).color=Gold;
            void Row(string name,string label,string value,float ry)
            {
                Text(name+" label",t,label,16,ry,w-140,28,19).color=Secondary;
                var v=Text(name,t,value,w-136,ry,120,28,20,true,TextAlignmentOptions.MidlineRight);v.color=TextColor;
            }
            Row("Plan starting vitality",routePlan.Hypothetical?"Starting HP (assumed)":"Starting HP",e.start.ToString(),44);
            Row("Plan rides","Elevator rides",e.legs.ToString(),72);
            string sequence=routePlan.Floors.Count>1?string.Join(" → ",routePlan.Floors.Select(f=>f.ToString("00"))):"No route selected";
            var seq=Text("Summary journeys",t,sequence,16,104,w-32,56,19,true);seq.color=TextColor;
            float ny=164;
            if(routePlan.OffRoute || !e.feasible)
            {
                string warn=routePlan.OffRoute?$"Off route: you are on Floor {session.CurrentFloor:00}."
                    :$"The ride to Floor {e.failsBefore:00} would deplete your HP: {session.DepletionOutcome}.";
                Text("Route details warning",t,warn,16,ny,w-32,54,17,true).color=new Color(1,.65f,.72f);
                ny+=56;
            }
            string note="Travel only: elixirs and sanctuary healing are not counted.";
            if(routePlan.Hypothetical) note+=$" Assumes {session.Rules.maximumVitality} HP on Floor {routePlan.Start:00}.";
            Text("Plan estimate note",t,note,16,ny,w-32,h-ny-8,16,false,TextAlignmentOptions.TopLeft).color=Secondary;
        }

        /// <summary>The planner's state line: empty-state instruction, guidance, or a warning (red).</summary>
        private void PlannerMessage(Transform parent,float x,float y,float w)
        {
            var estimate=EstimateRoute();
            bool empty=graphAnchor==null && routePlan.Floors.Count<=1 && !routePlan.Hypothetical;
            string line=empty?"Select a floor to begin planning."
                :graphMessage ?? (routePlan.OffRoute?$"OFF ROUTE: you are on Floor {session.CurrentFloor:00}. Clear to plan from here."
                :routePlan.Hypothetical?$"Hypothetical: tracking begins when you reach Floor {routePlan.Start:00}."
                :!estimate.feasible?$"The ride to Floor {estimate.failsBefore:00} depletes your HP: {session.DepletionOutcome}."
                :(routePlan.Floors.Count>1?"Selected route highlighted. Right-click floors to change it.":"Right-click a floor: Set as Start, then Set as Destination."));
            var back=Panel("Plan message backing",parent,x,y,w,36,new Color(0,0,0,.45f));back.sprite=RoundedSprite;back.type=Image.Type.Sliced;back.raycastTarget=false;
            var caption=Text("Plan recovery warning",back.transform,line,14,0,w-28,36,19,true);
            caption.textWrappingMode=TextWrappingModes.NoWrap;caption.overflowMode=TextOverflowModes.Ellipsis;caption.raycastTarget=false;
            caption.color=!empty&&(routePlan.OffRoute||!estimate.feasible||graphMessage!=null)?new Color(1,.65f,.72f):TextColor;
            back.rectTransform.sizeDelta=new Vector2(Mathf.Min(w,caption.GetPreferredValues(line).x+32),36);
        }

        /// <summary>[Details] [Undo] [Clear] [Show route (R)], right-aligned so the row ends at <paramref name="right"/>.</summary>
        private static readonly float[] PlannerControlWidths={136,116,116,196};
        private const float PlannerControlHeight=52,PlannerControlGap=10;
        /// <summary>Mouse instructions (height, gap below them) above the route buttons; the readouts span all of it.</summary>
        private const float PlannerInstructionHeight=54,PlannerInstructionSpacing=18;
        public const float PlannerReadoutHeight=PlannerInstructionHeight+PlannerInstructionSpacing+PlannerControlHeight;
        /// <summary>Outer width of the route button row (the mouse instructions above it match it exactly).</summary>
        public static float PlannerControlsWidth => PlannerControlWidths.Sum()+PlannerControlGap*(PlannerControlWidths.Length-1);

        private void PlannerControls(Transform parent,float right,float y)
        {
            const float h=PlannerControlHeight,gap=PlannerControlGap;
            string show=routePlan.Visible?"Hide route (R)":"Show route (R)";
            float[] widths=PlannerControlWidths;
            float x=right-PlannerControlsWidth;
            var details=Button("Planner details",parent,plannerDetails?"Hide details":"Details",x,y,widths[0],h,TogglePlannerDetails,false,20);
            if(plannerDetails) details.image.color=Selected;
            x+=widths[0]+gap;
            var undo=Button("Undo route",parent,"Undo",x,y,widths[1],h,UndoGraph,false,20);
            undo.interactable=graphUndo.Count>0||routePlan.RemainingLegs>0;
            x+=widths[1]+gap;
            var clear=Button("Clear route",parent,"Clear",x,y,widths[2],h,ClearGraph,false,20);
            clear.interactable=graphAnchor!=null||routePlan.Floors.Count>1||routePlan.Hypothetical||routePlan.OffRoute||graphUndo.Count>0;
            x+=widths[2]+gap;
            var toggle=Button("Toggle route overlay",parent,show,x,y,widths[3],h,()=>
            {routePlan.Visible=!routePlan.Visible;RebuildPlanner();},false,20);
            journalAnchors["plan:toggle"]=(RectTransform)toggle.transform;
            toggle.image.color=Selected;
        }

        /// <summary>inner padding of the planner readouts and the least gap between the HP value and its status.</summary>
        public const float PlannerReadoutPad = 18f, PlannerStatusGap = 16f;
        /// <summary>TRAVEL COST and ESTIMATED HP LEFT, two compact floating panels (bottom-left of the graph).</summary>
        private void PlannerReadouts(Transform parent,float x,float bottom)
        {
            var e=EstimateRoute();int max=session.Rules.maximumVitality;
            bool known=!routePlan.OffRoute;
            // as tall as the instructions + gap + route buttons, top and bottom edges aligned with them;
            // the label and value sit as one block centred in the panel.
            // one padding on every side; the heading and value form one block centred vertically; the
            // status sits on the value row, right-aligned at the same padding and clear of the value (the panel widens
            // for a long status rather than crowding it). Both panels keep one height.
            const float h=PlannerReadoutHeight,pad=PlannerReadoutPad;float y=bottom-h;
            const float top=(h-(24+2+46))/2,valueY=top+26;
            var probe=Text("Plan readout probe",parent,"",0,0,600,40,17,true);
            float Measure(string s,float size,bool bold){probe.font=bold && (size>=34 || int.TryParse(s,out _)) && TitleFont!=null?TitleFont:BodyFont;probe.fontSize=size;probe.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;return Mathf.Ceil(probe.GetPreferredValues(s).x)+2;}
            string costText=e.upcoming>0?$"−{e.upcoming} HP":"0 HP";
            float costW=Mathf.Max(196,2*pad+Mathf.Max(Measure("TRAVEL COST",17,true),Measure(costText,34,true)));
            var cost=FramedPanel("Plan travel cost panel",parent,x,y,costW,h,new Color(Ink.r,Ink.g,Ink.b,.92f));
            Text("Plan travel cost label",cost.transform,"TRAVEL COST",pad,top,costW-2*pad,24,17,true).color=Secondary;
            var costValue=Text("Plan travel cost",cost.transform,costText,pad,valueY,costW-2*pad,46,34,true);
            costValue.color=e.upcoming>0?new Color(1,.78f,.84f):TextColor;costValue.fontStyle=FontStyles.Bold;
            int shown=Mathf.Clamp(e.remaining,0,max);
            string valueText=known?shown.ToString():"—",maxText=$"/ {max}";
            string verdict=routePlan.OffRoute?"Off route":!e.feasible?(session.HasCheckpoint
                    ? session.RemainingLives <= 1 ? $"Journey ends before Floor {e.failsBefore:00} (last life)" : $"Checkpoint recovery before Floor {e.failsBefore:00} · {session.RemainingLives - 1} lives remain"
                    :$"Journey ends before Floor {e.failsBefore:00} (no checkpoint)")
                :e.remainingLegs==0?"No rides planned":"Travel feasible";
            bool warning=!e.feasible && known;
            float vw=Measure(valueText,34,true),mw=Measure(maxText,22,false),sw=warning?0:Measure(verdict,16,true);
            float valueGroup=vw+8+mw;
            float hpW=Mathf.Max(262,2*pad+Mathf.Max(Measure("ESTIMATED HP LEFT",17,true),valueGroup+(warning?0:PlannerStatusGap+sw)));
            Destroy(probe.gameObject);
            var hp=FramedPanel("Plan vitality panel",parent,x+costW+12,y,hpW,h,new Color(Ink.r,Ink.g,Ink.b,.92f));
            if(warning) hp.GetComponent<FrameBorder>().effectColor=FalseRim;
            Text("Plan vitality heading",hp.transform,"ESTIMATED HP LEFT",pad,top,hpW-2*pad,24,17,true).color=Secondary;
            var value=Text("Plan vitality",hp.transform,valueText,pad,valueY,vw,46,34,true);
            value.color=warning?new Color(1,.65f,.72f):TextColor;value.fontStyle=FontStyles.Bold;
            Text("Plan vitality maximum",hp.transform,maxText,pad+vw+8,valueY+10,mw,32,22).color=Secondary;
            if(warning)
            {
                // A clear warning strip above both panels: the route would empty HP and trigger checkpoint recovery.
                float span=costW+12+hpW;
                var warn=FramedPanel("Plan feasibility",parent,x,y-50,span,42,FalseTint);
                warn.GetComponent<FrameBorder>().effectColor=FalseRim;
                Text("Plan feasibility label",warn.transform,verdict,pad,0,span-2*pad,42,19,true).color=new Color(1,.8f,.86f);
            }
            else
            {
                var status=Text("Plan feasibility label",hp.transform,verdict,hpW-pad-sw,valueY+10,sw,32,16,true,TextAlignmentOptions.MidlineRight);
                status.color=e.remainingLegs==0?Secondary:TrueMark;status.textWrappingMode=TextWrappingModes.NoWrap;
            }
        }

        /// <summary>Fullscreen: Journal header, tabs and the floor list are hidden; the graph keeps every overlay.</summary>
        private void BuildFullscreenPlanner()
        {
            var root=Panel("Planner fullscreen",overlay,0,0,1920,1080,new Color(.05f,.035f,.12f,1f));
            BuildRouteGraph(root.transform,20,20,1880,1040,true);
            ApplyGuideJournalLocks();
        }

        /// <summary>Applies stored horizontal row positions (kept for scrolling rows; unused by the two-panel layout).</summary>
        private IEnumerator PlaceRows(float selector,float route,bool slide)
        {
            ScrollRect s=plannerSelector,r=plannerRoute;
            float from=plannerRouteScroll>=0?plannerRouteScroll:route;
            yield return null;
            Canvas.ForceUpdateCanvases();
            if(s!=null)
            {
                if(selector<0)
                {
                    float index=-1-selector,overflow=s.content.rect.width-s.viewport.rect.width;
                    s.horizontalNormalizedPosition=overflow<=0?0:Mathf.Clamp01((40+index*SelectorPitch+SelectorNode/2-s.viewport.rect.width/2)/overflow);
                }
                else s.horizontalNormalizedPosition=selector;
            }
            if(r==null) yield break;
            if(!slide) {r.horizontalNormalizedPosition=route;yield break;}
            const float duration=.35f;
            for(float t=0;t<duration && r!=null;t+=Time.unscaledDeltaTime)
            {
                float k=Mathf.Clamp01(t/duration);
                r.horizontalNormalizedPosition=Mathf.Lerp(from,1,1-Mathf.Pow(1-k,3));
                yield return null;
            }
            if(r!=null) r.horizontalNormalizedPosition=1;
        }

        /// <summary>A sideways-scrolling row with a slim rail beneath it; the mouse wheel scrolls it horizontally.</summary>
        private static ScrollRect HorizontalScroll(Transform parent,string name,float x,float y,float w,float h,out RectTransform content)
        {
            var root=Rect(name,parent,x,y,w,h);
            var scroll=root.gameObject.AddComponent<ScrollRect>();
            var view=Panel("Viewport",root,0,0,w,h-10,new Color(0,0,0,.015f));
            view.gameObject.AddComponent<RectMask2D>();
            content=Rect("Row",view.transform,0,0,w,h-10);
            scroll.viewport=view.rectTransform;scroll.content=content;
            scroll.horizontal=true;scroll.vertical=false;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=55;
            var rail=Panel("Row rail",root,8,h-8,w-16,ScrollbarWidth,ScrollTrack);
            StyleScrollbar(rail,out var handle);
            var bar=rail.gameObject.AddComponent<Scrollbar>();
            bar.direction=Scrollbar.Direction.LeftToRight;bar.handleRect=handle.rectTransform;bar.targetGraphic=handle;
            scroll.horizontalScrollbar=bar;
            scroll.horizontalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
            root.gameObject.AddComponent<KeepSelectionVisible>();
            return scroll;
        }

        /// <summary>Keyboard and gamepad focus moving along a scrolling row brings the focused item into view.</summary>
        private sealed class KeepSelectionVisible : MonoBehaviour
        {
            private ScrollRect scroll;
            private void Awake() => scroll=GetComponent<ScrollRect>();
            private void LateUpdate()
            {
                var selected=EventSystem.current!=null?EventSystem.current.currentSelectedGameObject:null;
                if(scroll==null || selected==null || !selected.transform.IsChildOf(scroll.content)) return;
                var item=(RectTransform)selected.transform;
                var corners=new Vector3[4];item.GetWorldCorners(corners);
                Vector3 min=scroll.viewport.InverseTransformPoint(corners[0]),max=scroll.viewport.InverseTransformPoint(corners[2]);
                UnityEngine.Rect view=scroll.viewport.rect;
                float shift=min.x<view.xMin?min.x-view.xMin-12:max.x>view.xMax?max.x-view.xMax+12:0;
                float overflow=scroll.content.rect.width-view.width;
                if(Mathf.Abs(shift)<.5f || overflow<=0) return;
                scroll.horizontalNormalizedPosition=Mathf.Clamp01(scroll.horizontalNormalizedPosition+shift/overflow);
            }
        }

        // ----- Route Summary -----

        // ----- Gameplay HUD -----

        /// <summary>width and colour of the CURRENT → NEXT connector (the NEXT halo's purple over the panel).</summary>
        public const float RouteConnectorWidth = 4f;
        public static Color RouteConnectorColor { get { var c = Color.Lerp(Ink, Accent, .28f); c.a = 1; return c; } }

        private void RefreshRouteOverlay()
        {
            if(routeOverlay==null) return;
            Clear(routeOverlay);
            // Nothing planned (e.g. after Clear): no HUD route display.
            bool shown=routePlan.Visible && (routePlan.Floors.Count>1 || routePlan.Hypothetical || routePlan.OffRoute);
            routeOverlay.gameObject.SetActive(shown);
            if(!shown) {PlaceLeftHud(false,0,0);return;}
            const float disc=50,pitch=78,left=24,top=62,routeWidth=236;
            if(routePlan.Hypothetical)
            {
                // Not tracked: say where tracking begins instead of showing live progress.
                float h=top+disc+92;
                // Stacked under the Objectives panel at exactly the same width.
                float idleTop=PlaceLeftHud(true,h,routeWidth);
                var idle=FramedPanel("Route overlay backing",routeOverlay,LeftHudX,idleTop,leftHudWidth,h,Ink);
                var idleGroup=idle.gameObject.AddComponent<CanvasGroup>();idleGroup.blocksRaycasts=false;idleGroup.interactable=false;
                Text("Route overlay heading",idle.transform,"HYPOTHETICAL",18,14,208,36,21,true).color=Secondary;
                var start=Button("Planned floor start",idle.transform,routePlan.Start.ToString("00"),left,top,disc,disc,null,true,25);
                start.GetComponentInChildren<TMP_Text>().name="Planned floor number";
                KnowledgeVisuals.FloorNode(start,FloorKnowledgeOf(routePlan.Start),disc);
                Text("Overlay route status",idle.transform,"START",left+disc+18,top,140,disc,19,false).color=Secondary;
                Text("Route overlay footer",idle.transform,$"Tracking begins on Floor {routePlan.Start:00}",18,top+disc+12,204,60,18).color=Secondary;
                return;
            }
            // Long routes never push the group into the HP panel or the Floor widget: show as many stops as fit.
            int fit=Mathf.Max(2,Mathf.FloorToInt((RouteHudMaxHeight-top-56+(pitch-disc))/pitch));
            int count=Mathf.Min(Mathf.Min(5,fit),routePlan.Floors.Count-routePlan.Position);
            float height=top+Mathf.Max(1,count)*pitch-(pitch-disc)+56;
            float routeTop=PlaceLeftHud(true,height,routeWidth);
            var panel=FramedPanel("Route overlay backing",routeOverlay,LeftHudX,routeTop,leftHudWidth,height,Ink);
            var group=panel.gameObject.AddComponent<CanvasGroup>();group.blocksRaycasts=false;group.interactable=false;
            Text("Route overlay heading",panel.transform,routePlan.OffRoute?"OFF ROUTE":"PLANNED ROUTE",18,14,208,36,21,true).color=routePlan.OffRoute?new Color(1,.72f,.78f):Secondary;
            // a vertical line joins each stop to the next (it replaces the old chevron), centred on the
            // discs and drawn first so it sits behind them. CURRENT → NEXT uses the NEXT halo's purple exactly (as it
            // reads over the panel) and runs from inside the CURRENT disc to the top of the NEXT halo, so there is no gap.
            for(int i=0;i<count-1;i++)
            {
                float y0=top+i*pitch+disc/2,y1=top+(i+1)*pitch+(i==0?-9f:disc/2);
                var line=Panel("Route connector",panel.transform,left+disc/2-RouteConnectorWidth/2,y0,RouteConnectorWidth,y1-y0,
                    i==0?RouteConnectorColor:Color.Lerp(Ink,Accent,.16f));
                line.raycastTarget=false;
            }
            for(int i=0;i<count;i++)
            {
                int at=routePlan.Position+i;float y=top+i*pitch;
                int shownFloor=routePlan.OffRoute && i==0?session.CurrentFloor:routePlan.Floors[at];
                bool next=i==1;
                if(next)
                {
                    // Soft halo so the next destination reads at a glance.
                    var halo=Panel("Next destination halo",panel.transform,left-9,y-9,disc+18,disc+18,new Color(Accent.r,Accent.g,Accent.b,.28f));
                    halo.sprite=Circle;halo.raycastTarget=false;
                }
                // The same floor node as the Journal (identity colour, sanctuary outline), display only.
                var node=Button("Planned floor "+at,panel.transform,shownFloor.ToString("00"),left,y,disc,disc,null,true,25);
                node.GetComponentInChildren<TMP_Text>().name="Planned floor number";
                KnowledgeVisuals.FloorNode(node,FloorKnowledgeOf(shownFloor),disc);
                string status=i==0?"CURRENT":next?(routePlan.OffRoute?"IN PLAN":"NEXT"):"";
                var label=Text("Overlay route status",panel.transform,status,left+disc+18,y,140,disc,next?22:19,false);
                label.color=next?TextColor:Secondary;label.fontStyle=next?FontStyles.Bold:FontStyles.Normal;
            }
            int more=routePlan.Floors.Count-routePlan.Position-count;
            Text("Route overlay footer",panel.transform,more>0?$"+{more} later  /  R hide":"R hide  /  J edit",18,height-44,210,30,19).color=Secondary;
        }
    }
}
