using System.Collections.Generic;
using BeneathTheVeil.Data;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Route Planner graph (item 48): a strictly horizontal branching tree around an anchor floor. Known incoming
    /// connections grow to the left, known outgoing connections to the right, so every edge runs left to right in
    /// the direction of elevator travel. Branches expand one level per click (never recursively, the tower has
    /// cycles); a floor met again becomes a separate occurrence with a numbered badge. Right-click opens Set as
    /// Start / Set as Destination / Collapse Branch; a valid directed path between the two occurrences becomes the
    /// <see cref="ManualRoutePlan"/> the Route Summary and HUD tracking already use. Only earned edges are shown.
    /// </summary>
    public partial class GameInterface
    {
        private sealed class GraphNode
        {
            public int id, floor, side; // side: 0 anchor, -1 incoming (left), +1 outgoing (right)
            public GraphNode parent;
            public readonly List<GraphNode> children = new List<GraphNode>();
            public bool expanded;
            public int column; // 0 anchor, negative left, positive right
            public float y;    // layout slot centre
        }

        private GraphNode graphAnchor;
        private int graphNextId, graphStartId = -1, graphDestId = -1;
        private Vector2 graphPan; private float graphZoom = 1f;
        /// <summary>Checks: the planner graph's zoom and pan, kept across Journal visits.</summary>
        public float GraphZoomLevel => graphZoom;
        public Vector2 GraphPanOffset => graphPan;
        private string graphMessage;
        private readonly Stack<string> graphUndo = new Stack<string>();
        private RectTransform graphContent, graphMenu;
        private TextMeshProUGUI graphZoomLabel;

        private const float GraphNode0 = 64, GraphPitchX = 150, GraphPitchY = 92, GraphMinZoom = .4f, GraphMaxZoom = 1.8f;
        private static readonly Color GraphCanvas = new Color32(18, 14, 44, 255), DirectReachInk = new Color32(58, 26, 96, 255);

        /// <summary>For the guided lesson: an outgoing branch beyond the anchor has been expanded.</summary>
        public bool PlannerHasOutgoingExpansion => GraphNodes().Any(n => n.side > 0 && n.expanded);
        public int PlannerGraphNodeCount => GraphNodes().Count();
        /// <summary>Checks: the same as choosing Set as Start / Set as Destination on two occurrences (by id).</summary>
        public void SelectGraphRoute(int startId, int destinationId)
        {
            var nodes = GraphNodes().ToDictionary(n => n.id);
            SetGraphEnd(nodes[startId], true); SetGraphEnd(nodes[destinationId], false);
        }

        private IEnumerable<GraphNode> GraphNodes()
        {
            if (graphAnchor == null) yield break;
            var stack = new Stack<GraphNode>(); stack.Push(graphAnchor);
            while (stack.Count > 0) { var n = stack.Pop(); yield return n; foreach (var c in n.children) stack.Push(c); }
        }

        private int[] GraphNeighbours(GraphNode n, int side) => side > 0
            ? (n.floor > 20 ? new int[0] : session.Knowledge.Outgoing(n.floor).Where(f => f >= 1 && f <= 21).ToArray())
            : session.Knowledge.Incoming(n.floor).Where(f => f >= 1 && f <= 20).ToArray();

        /// <summary>Resets the graph around <paramref name="floor"/> with one level shown on each side.</summary>
        private void ResetGraph(int floor)
        {
            graphNextId = 0; graphStartId = graphDestId = -1; graphPan = Vector2.zero; graphZoom = 1f; graphMessage = null;
            graphUndo.Clear();
            graphAnchor = new GraphNode { id = graphNextId++, floor = floor, side = 0, expanded = true };
            SyncGraph();
        }

        /// <summary>Expanded nodes follow current knowledge: newly earned connections appear, existing occurrences stay.</summary>
        private void SyncGraph()
        {
            foreach (var n in GraphNodes().ToList())
            {
                if (!n.expanded) continue;
                foreach (int side in n.side == 0 ? new[] { -1, 1 } : new[] { n.side })
                    foreach (int f in GraphNeighbours(n, side))
                        if (!n.children.Any(c => c.side == side && c.floor == f))
                            n.children.Add(new GraphNode { id = graphNextId++, floor = f, side = side, parent = n });
            }
        }

        private void ToggleGraphNode(GraphNode n)
        {
            if (n.side == 0) return;
            PushGraphUndo();
            if (n.expanded) CollapseGraph(n); else { n.expanded = true; SyncGraph(); }
            graphMessage = null; RebuildPlanner();
        }

        private void CollapseGraph(GraphNode n)
        {
            var removed = new HashSet<int>(Descendants(n).Select(d => d.id));
            if (removed.Contains(graphStartId) || removed.Contains(graphDestId)) { graphStartId = graphDestId = -1; }
            n.children.Clear(); n.expanded = false;
            ApplyGraphSelection(false);
        }

        private IEnumerable<GraphNode> Descendants(GraphNode n) { foreach (var c in n.children) { yield return c; foreach (var d in Descendants(c)) yield return d; } }

        // ----- undo: a compact text snapshot of the tree and the selection -----

        private string GraphSnapshot()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(graphStartId).Append(';').Append(graphDestId).Append(';').Append(graphNextId);
            foreach (var n in GraphNodes()) sb.Append('|').Append(n.id).Append(',').Append(n.floor).Append(',').Append(n.side).Append(',').Append(n.parent != null ? n.parent.id : -1).Append(',').Append(n.expanded ? 1 : 0);
            return sb.ToString();
        }

        private void PushGraphUndo() { graphUndo.Push(GraphSnapshot()); }

        private void RestoreGraph(string snapshot)
        {
            var parts = snapshot.Split('|');
            var head = parts[0].Split(';');
            graphStartId = int.Parse(head[0]); graphDestId = int.Parse(head[1]); graphNextId = int.Parse(head[2]);
            var byId = new Dictionary<int, GraphNode>(); var parents = new List<(GraphNode, int)>();
            for (int i = 1; i < parts.Length; i++)
            {
                var v = parts[i].Split(',');
                var n = new GraphNode { id = int.Parse(v[0]), floor = int.Parse(v[1]), side = int.Parse(v[2]), expanded = v[4] == "1" };
                byId[n.id] = n; parents.Add((n, int.Parse(v[3])));
            }
            foreach (var (n, p) in parents.OrderBy(x => x.Item1.id))
                if (p < 0) graphAnchor = n; else if (byId.TryGetValue(p, out var parent)) { n.parent = parent; parent.children.Add(n); }
            ApplyGraphSelection(false);
        }

        private void UndoGraph()
        {
            if (graphUndo.Count > 0) { RestoreGraph(graphUndo.Pop()); graphMessage = null; }
            else routePlan.Undo();
            RebuildPlanner();
        }

        /// <summary>back to a completely empty planner (no selected floor, branches, ends, route, HUD
        /// display or undo history). Discoveries and Journal connections are never touched.</summary>
        private void ClearGraph()
        {
            CloseGraphMenu();
            graphAnchor = null; graphNextId = 0; graphStartId = graphDestId = -1;
            graphPan = Vector2.zero; graphZoom = 1f; graphMessage = null; graphUndo.Clear();
            routePlan.Clear(session.CurrentFloor);
            routePlan.Visible = false;
            RebuildPlanner(false, true);
        }

        // ----- selection -----

        private void SetGraphEnd(GraphNode n, bool start)
        {
            PushGraphUndo();
            if (start) graphStartId = n.id; else graphDestId = n.id;
            ApplyGraphSelection(true);
            CloseGraphMenu(); RebuildPlanner();
        }

        /// <summary>The directed path between the chosen occurrences (columns strictly increasing), or null with a reason.</summary>
        private List<GraphNode> GraphPath(out string why)
        {
            why = null;
            var nodes = GraphNodes().ToDictionary(n => n.id);
            if (!nodes.TryGetValue(graphStartId, out var s) || !nodes.TryGetValue(graphDestId, out var d)) return null;
            if (s == d) { why = "Start and destination are the same floor occurrence. Choose a destination further along a branch."; return null; }
            var up = new List<GraphNode>(); for (var a = s; a != null; a = a.parent) up.Add(a);
            var down = new List<GraphNode>(); var lca = d; while (lca != null && !up.Contains(lca)) { down.Add(lca); lca = lca.parent; }
            if (lca == null) { why = "These floors are not connected in the graph."; return null; }
            var path = up.Take(up.IndexOf(lca) + 1).ToList(); down.Reverse(); path.AddRange(down);
            for (int i = 1; i < path.Count; i++)
                if (path[i].column <= path[i - 1].column)
                {
                    why = $"No elevator route leads from Floor {s.floor:00} to Floor {d.floor:00} along these branches. Elevators only travel left to right here; expand the branches that connect them.";
                    return null;
                }
            return path;
        }

        /// <summary>Turns a valid selection into the plan the summary and HUD follow; explains an invalid one.</summary>
        private void ApplyGraphSelection(bool explain)
        {
            LayoutGraph();
            if (graphStartId < 0 || graphDestId < 0)
            {
                var start = GraphNodes().FirstOrDefault(n => n.id == graphStartId);
                routePlan.Reset(start != null ? start.floor : session.CurrentFloor, session.CurrentFloor);
                graphMessage = graphStartId >= 0 ? "Start chosen. Right-click a floor further right and choose Set as Destination." : graphDestId >= 0 ? "Destination chosen. Right-click a floor further left and choose Set as Start." : null;
                return;
            }
            var path = GraphPath(out string why);
            if (path == null) { if (explain) graphMessage = why; return; }
            graphMessage = null;
            routePlan.Reset(path[0].floor, session.CurrentFloor);
            for (int i = 1; i < path.Count; i++) routePlan.Add(path[i].floor, session.Knowledge, session.CurrentFloor);
            RefreshRouteOverlay();
        }

        // ----- layout: tidy horizontal tree, each side laid out independently -----

        private void LayoutGraph()
        {
            if (graphAnchor == null) return;
            graphAnchor.column = 0;
            float Place(GraphNode n, int side, ref float next)
            {
                var kids = n.children.Where(c => c.side == side).ToList();
                int placeholders = PlaceholderCount(n, side);
                if (kids.Count == 0 && placeholders == 0) { n.y = next; next += 1; return n.y; }
                float first = float.MaxValue, last = float.MinValue;
                foreach (var c in kids)
                {
                    c.column = n.column + side;
                    float y = Place(c, side, ref next); first = Mathf.Min(first, y); last = Mathf.Max(last, y);
                }
                for (int i = 0; i < placeholders; i++) { first = Mathf.Min(first, next); last = Mathf.Max(last, next); next += 1; }
                n.y = (first + last) / 2; return n.y;
            }
            float right = 0, left = 0;
            float ry = Place(graphAnchor, 1, ref right);
            float saved = graphAnchor.y;
            float ly = Place(graphAnchor, -1, ref left);
            // Centre each side on the anchor (slot 0).
            foreach (var n in GraphNodes()) if (n.side > 0) n.y -= ry; else if (n.side < 0) n.y -= ly;
            graphAnchor.y = 0;
            _ = saved;
        }

        /// <summary>"?" slots for undiscovered outgoing destinations (the existing convention: one if none known, else 3 - n).
        /// Incoming placeholders never show a count: one quiet note slot stands in for "none known yet".</summary>
        private int PlaceholderCount(GraphNode n, int side)
        {
            if (!n.expanded || n.floor > 20 || (n.side != 0 && n.side != side)) return 0;
            int known = GraphNeighbours(n, side).Length;
            if (side > 0) return known == 0 ? 1 : Mathf.Max(0, 3 - known);
            return known == 0 ? 1 : 0;
        }

        // ----- drawing -----

        private RectTransform graphViewport, graphTip;

        /// <summary>
        /// the graph fills its panel; toolbar, instructions, readouts and route buttons float over it and
        /// stay put while the graph pans or zooms. Fullscreen adds Exit Fullscreen and the Route Details overlay.
        /// </summary>
        private void BuildRouteGraph(Transform panel, float x, float y, float w, float h, bool fullscreen)
        {
            CloseGraphMenu();
            var viewport = Panel("Graph viewport", panel, x, y, w, h, GraphCanvas);
            viewport.gameObject.AddComponent<RectMask2D>();
            graphViewport = viewport.rectTransform; graphTip = null;
            if (graphAnchor == null)
            {
                // Empty planning state: nothing selected until the player picks a floor.
                graphContent = null; graphZoomLabel = null;
                var hint = Text("Graph empty hint", viewport.transform, "Select a floor to begin planning.", 0, h / 2 - 24, w, 48, 28, true, TextAlignmentOptions.Center);
                hint.color = Secondary; hint.raycastTarget = false;
                var sub = Text("Graph empty sub", viewport.transform, fullscreen ? "Exit fullscreen and choose a floor from Discovered Floors." : "Choose a floor from Discovered Floors on the left.", 0, h / 2 + 26, w, 36, 20, false, TextAlignmentOptions.Center);
                sub.color = Secondary; sub.raycastTarget = false;
            }
            else BuildGraphNodes(viewport, w, h);
            BuildGraphOverlays(viewport.transform, w, h, fullscreen);
            journalAnchors["graph"] = viewport.rectTransform;
        }

        private void BuildGraphNodes(Image root, float w, float h)
        {
            SyncGraph(); LayoutGraph();
            var input = root.gameObject.AddComponent<GraphInput>(); input.owner = this;
            // Faint dotted background for orientation (static; does not pan).
            for (float dy = 18; dy < h; dy += 36) for (float dx = 18; dx < w; dx += 36)
                Panel("Graph dot", root.transform, dx, dy, 2, 2, new Color(1, 1, 1, .06f)).raycastTarget = false;
            graphContent = Rect("Graph content", root.transform, w / 2, h / 2, 1, 1);
            graphContent.anchoredPosition = new Vector2(w / 2, -h / 2) + graphPan;
            graphContent.localScale = Vector3.one * graphZoom;

            var path = GraphPath(out _);
            var onPath = new HashSet<int>(path != null ? path.Select(n => n.id) : Enumerable.Empty<int>());
            // Discovered, valid elevator destinations of the player's actual floor (not the graph's selected floor).
            var counts = GraphNodes().GroupBy(n => n.floor).ToDictionary(g => g.Key, g => g.OrderBy(n => n.id).Select(n => n.id).ToList());
            Vector2 P(GraphNode n) => new Vector2(n.column * GraphPitchX, -n.y * GraphPitchY);

            // Edges first, always drawn from the left node to the right node (travel direction).
            foreach (var n in GraphNodes())
            {
                if (n.parent == null) continue;
                GraphNode from = n.side > 0 ? n.parent : n, to = n.side > 0 ? n : n.parent;
                bool lit = onPath.Contains(n.id) && onPath.Contains(n.parent.id);
                GraphEdge(P(from), P(to), lit, path != null && !lit);
            }
            // Placeholders.
            foreach (var n in GraphNodes())
                foreach (int side in new[] { -1, 1 })
                {
                    int count = PlaceholderCount(n, side);
                    if (count == 0) continue;
                    var kids = n.children.Where(c => c.side == side).ToList();
                    float slot = kids.Count > 0 ? kids.Max(c => MaxSlot(c, side)) + 1 : n.y - (count - 1) / 2f;
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 p = new Vector2((n.column + side) * GraphPitchX, -(slot + i) * GraphPitchY);
                        if (side > 0)
                        {
                            GraphEdge(P(n), p, false, true, true);
                            var unknown = Rect("Graph unknown slot", graphContent, p.x - 23, -p.y - 23, 46, 46);
                            UnknownRouteCircle(unknown, 0, 0, 46);
                        }
                        else
                        {
                            var note = Text("Graph no incoming", graphContent, n.side == 0 ? "No known incoming routes yet" : "None known yet", p.x - 140, -p.y - 16, 230, 32, 17, false, TextAlignmentOptions.Right);
                            note.color = Secondary; note.raycastTarget = false;
                        }
                    }
                }
            // Nodes.
            foreach (var n in GraphNodes())
            {
                Vector2 p = P(n);
                var node = FloorCircle(graphContent, n.floor, p.x - GraphNode0 / 2, -p.y - GraphNode0 / 2, GraphNode0);
                node.name = $"Graph node {n.floor:00} #{n.id}";
                var captured = n;
                node.onClick.RemoveAllListeners();
                node.onClick.AddListener(() => ToggleGraphNode(captured));
                var nodeMenu = node.gameObject.AddComponent<GraphNodeMenu>();
                nodeMenu.open = data =>
                {
                    if (node.IsActive() && node.IsInteractable()) OpenGraphMenu(captured, data, (RectTransform)node.transform);
                };
                nodeMenu.enter = () => ShowGraphTip(captured, (RectTransform)node.transform);
                nodeMenu.exit = HideGraphTip;
                if (n.parent != null) MarkNewCircle(node, n.side > 0 ? $"e:{n.parent.floor}:{n.floor}" : $"e:{n.floor}:{n.parent.floor}");
                var ids = counts[n.floor];
                if (ids.Count > 1)
                {
                    // Occurrence badge (top-right); the restored check keeps the bottom-right corner.
                    var badge = Panel("Occurrence badge", node.transform, GraphNode0 - 18, -4, 22, 22, new Color(.86f, .82f, 1f, 1f));
                    badge.sprite = Circle; badge.raycastTarget = false;
                    var num = Text("Occurrence number", badge.transform, (ids.IndexOf(n.id) + 1).ToString(), 0, 0, 22, 22, 13, true, TextAlignmentOptions.Center);
                    num.color = Ink;
                }
                // The direct-reach badge comes from FloorCircle (shared with every Journal tab).
                if (n.side != 0 && !n.expanded && GraphNeighbours(n, n.side).Length > 0)
                {
                    var more = Text("Graph expandable", node.transform, n.side > 0 ? "+" : "+", n.side > 0 ? GraphNode0 + 2 : -18, GraphNode0 / 2 - 12, 16, 24, 18, true, TextAlignmentOptions.Center);
                    more.color = Accent; more.raycastTarget = false;
                }
                // only the essential label, START or END, below a route endpoint.
                bool endpoint = n.id == graphStartId || n.id == graphDestId;
                if (endpoint)
                {
                    float labelTop = -p.y + GraphNode0 / 2 + EndRingGap + EndRingWidth + 4;
                    var caption = Text("Graph node status", graphContent, n.id == graphStartId ? "START" : "END", p.x - 90, labelTop, 180, 22, 15, true, TextAlignmentOptions.Center);
                    caption.textWrappingMode = TextWrappingModes.NoWrap; caption.raycastTarget = false; caption.color = Gold; caption.characterSpacing = 6;
                    // A thick yellow ring around the node, separated from the node's own outline by a small gap.
                    float outer = GraphNode0 + 2 * (EndRingGap + EndRingWidth);
                    var ring = Panel("Graph end ring", node.transform, -(EndRingGap + EndRingWidth), -(EndRingGap + EndRingWidth), outer, outer, Gold);
                    ring.sprite = EndRingSprite(); ring.raycastTarget = false; ring.transform.SetAsFirstSibling();
                }
                else if (n == graphAnchor)
                {
                    var ring = Panel("Graph anchor ring", node.transform, -7, -7, GraphNode0 + 14, GraphNode0 + 14, new Color(Accent.r, Accent.g, Accent.b, .8f));
                    ring.sprite = KnowledgeVisuals.SolidRing(); ring.raycastTarget = false; ring.transform.SetAsFirstSibling();
                }
                journalAnchors[n == graphAnchor ? "graph:anchor" : $"graph:{n.id}"] = (RectTransform)node.transform;
                if (n.parent == graphAnchor && n.side > 0) journalAnchors["graphfloor:" + n.floor] = (RectTransform)node.transform;
            }

            if (GraphNodes().Any(n => n.side < 0)) Teach("backward");
            if (counts.Values.Any(l => l.Count > 1)) Teach("occurrences");
        }

        private const float EndRingGap = 5f, EndRingWidth = 5f;
        private static Sprite endRingSprite;
        /// <summary>A crisp solid ring whose inner edge sits <see cref="EndRingGap"/> outside a graph node (exact proportions).</summary>
        private static Sprite EndRingSprite()
        {
            if (endRingSprite != null) return endRingSprite;
            const int n = 256;
            float outerR = n / 2f - 1, scale = outerR / (GraphNode0 / 2 + EndRingGap + EndRingWidth), innerR = (GraphNode0 / 2 + EndRingGap) * scale;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Graph end ring" };
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(n / 2f, n / 2f));
                tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(Mathf.Min(outerR - d, d - innerR) + .5f)));
            }
            tex.Apply();
            return endRingSprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(.5f, .5f), 100);
        }

        private float MaxSlot(GraphNode n, int side)
        {
            float m = n.y; int ph = PlaceholderCount(n, side);
            foreach (var c in n.children.Where(c => c.side == side)) m = Mathf.Max(m, MaxSlot(c, side));
            var kids = n.children.Where(c => c.side == side).ToList();
            if (ph > 0) m = Mathf.Max(m, (kids.Count > 0 ? kids.Max(c => MaxSlot(c, side)) + 1 : n.y - (ph - 1) / 2f) + ph - 1);
            return m;
        }

        /// <summary>A smooth S-curve from <paramref name="a"/> (left) to <paramref name="b"/> (right), ending in a small arrowhead.</summary>
        private void GraphEdge(Vector2 a, Vector2 b, bool lit, bool subdued, bool faint = false)
        {
            a.x += GraphNode0 / 2 + 2; b.x -= GraphNode0 / 2 + 10;
            Color c = lit ? new Color(Gold.r, Gold.g, Gold.b, .95f) : new Color(KnowledgeVisuals.Neutral.r, KnowledgeVisuals.Neutral.g, KnowledgeVisuals.Neutral.b, faint ? .22f : subdued ? .3f : .6f);
            float width = lit ? 4.5f : 2.5f;
            const int segments = 14;
            Vector2 prev = a;
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments, s = t * t * (3 - 2 * t);
                Vector2 q = new Vector2(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, s));
                var seg = Panel("Graph edge", graphContent, 0, 0, 1, 1, c); seg.raycastTarget = false;
                var r = seg.rectTransform; r.pivot = new Vector2(0, .5f);
                r.anchoredPosition = prev; r.sizeDelta = new Vector2((q - prev).magnitude + .8f, width);
                r.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(q.y - prev.y, q.x - prev.x) * Mathf.Rad2Deg);
                prev = q;
            }
            var head = Rect("Graph arrowhead", graphContent, 0, 0, 14, 14); head.pivot = new Vector2(.5f, .5f); head.anchoredPosition = b + new Vector2(4, 0);
            Icon(head, "arrow", 0, 0, 14, c);
        }

        private void ZoomGraph(float factor, Vector2 pivotLocal)
        {
            float z = Mathf.Clamp(graphZoom * factor, GraphMinZoom, GraphMaxZoom);
            if (Mathf.Approximately(z, graphZoom) || graphContent == null) return;
            // Keep the point under the cursor fixed: pan shifts by the pivot's change in scaled offset.
            graphPan -= pivotLocal * (z - graphZoom);
            graphZoom = z;
            ApplyGraphView();
        }

        private void RecenterGraph() { graphPan = Vector2.zero; graphZoom = 1f; ApplyGraphView(); }

        private void ApplyGraphView()
        {
            if (graphContent == null) return;
            var view = (RectTransform)graphContent.parent;
            graphContent.anchoredPosition = new Vector2(view.rect.width / 2, -view.rect.height / 2) + graphPan;
            graphContent.localScale = Vector3.one * graphZoom;
            if (graphZoomLabel != null) graphZoomLabel.text = Mathf.RoundToInt(graphZoom * 100) + "%";
        }

        // ----- context menu -----

        private void OpenGraphMenu(GraphNode n, PointerEventData data, RectTransform nodeRect)
        {
            CloseGraphMenu();
            if (graphContent == null || nodeRect == null) return;
            var items = new List<(string label, UnityEngine.Events.UnityAction act)>
            {
                ("Set as Start", () => SetGraphEnd(n, true)),
                ("Set as Destination", () => SetGraphEnd(n, false)),
            };
            if (n.side != 0 && n.expanded) items.Add(("Collapse Branch", () => { CloseGraphMenu(); ToggleGraphNode(n); }));
            if (n.side != 0 && !n.expanded && GraphNeighbours(n, n.side).Length > 0) items.Add(("Expand Branch", () => { CloseGraphMenu(); ToggleGraphNode(n); }));
            items.Add(("Cancel", CloseGraphMenu));
            float mw = 230, mh = items.Count * 42 + 12;
            // anchored to the selected floor circle (centred just below it, or above when there is no
            // room), drawn on its own top-sorted canvas above every Journal/Planner layer and kept fully on screen.
            var at = DesignRect(nodeRect);
            // The visible screen in design coordinates (wider or taller than 1920x1080 at other aspect ratios).
            var screenArea = DesignRect((RectTransform)design.GetComponentInParent<Canvas>().rootCanvas.transform);
            const float gap = 10, edge = 12;
            float mx = Mathf.Clamp(at.center.x - mw / 2, screenArea.xMin + edge, screenArea.xMax - mw - edge);
            float my = at.yMax + gap + mh <= screenArea.yMax - edge ? at.yMax + gap : at.yMin - gap - mh;
            my = Mathf.Clamp(my, screenArea.yMin + edge, screenArea.yMax - mh - edge);
            var menu = FramedPanel("Graph menu", design, mx, my, mw, mh, Ink);
            graphMenu = menu.rectTransform;
            var layer = menu.gameObject.AddComponent<Canvas>(); layer.overrideSorting = true; layer.sortingOrder = 400;
            menu.gameObject.AddComponent<GraphicRaycaster>();
            menu.gameObject.AddComponent<GraphMenuLifetime>().viewport = graphViewport;
            for (int i = 0; i < items.Count; i++)
                Button("Graph menu " + items[i].label, menu.transform, items[i].label, 6, 6 + i * 42, mw - 12, 38, items[i].act, false, 18);
            ApplyGuideJournalLocks();
        }

        private void CloseGraphMenu() { if (graphMenu != null) Destroy(graphMenu.gameObject); graphMenu = null; }

        /// <summary>The menu lives outside the graph (so nothing clips or covers it) and closes with the graph it belongs to.</summary>
        private sealed class GraphMenuLifetime : MonoBehaviour
        {
            public RectTransform viewport;
            private void LateUpdate() { if (viewport == null || !viewport.gameObject.activeInHierarchy) Destroy(gameObject); }
        }

        /// <summary>Pan (drag on the canvas or a node) and cursor-centred zoom (wheel); consumes these events so the
        /// Journal's own scroll view never moves, and a drag never counts as a node click.</summary>
        private sealed class GraphInput : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler, IPointerClickHandler
        {
            public GameInterface owner;
            public void OnBeginDrag(PointerEventData e) { owner.CloseGraphMenu(); }
            public void OnDrag(PointerEventData e)
            {
                float scale = owner.graphContent != null ? owner.graphContent.lossyScale.x / Mathf.Max(.0001f, owner.graphZoom) : 1;
                owner.graphPan += e.delta / Mathf.Max(.0001f, scale);
                owner.ApplyGraphView();
            }
            public void OnScroll(PointerEventData e)
            {
                if (owner.graphContent == null) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(owner.graphContent, e.position, e.pressEventCamera, out Vector2 local);
                owner.ZoomGraph(e.scrollDelta.y > 0 ? 1.12f : 1 / 1.12f, local);
            }
            public void OnPointerClick(PointerEventData e) { if (e.button != PointerEventData.InputButton.Right) owner.CloseGraphMenu(); }
        }

        private sealed class GraphNodeMenu : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
        {
            public System.Action<PointerEventData> open;
            public System.Action enter, exit;
            public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Right) open?.Invoke(e); }
            public void OnPointerEnter(PointerEventData e) => enter?.Invoke();
            public void OnPointerExit(PointerEventData e) => exit?.Invoke();
            private void OnDisable() => exit?.Invoke();
        }

        // ----- overlays (not scaled, never pan) -----

        private void BuildGraphOverlays(Transform root, float w, float h, bool fullscreen)
        {
            // Top-right toolbar: [−] [100%] [+] [Recenter] [Fullscreen], one height, widths fit their contents.
            const float bh = 44, gap = 8, top = 14;
            float fw = fullscreen ? 262 : 178;
            float total = 44 + 78 + 44 + 124 + fw + gap * 4, bx = w - 16 - total;
            Button("Graph zoom out", root, "−", bx, top, 44, bh, () => ZoomGraph(1 / 1.2f, Vector2.zero), false, 26); bx += 44 + gap;
            var pct = FramedPanel("Graph zoom percent panel", root, bx, top, 78, bh, new Color(Ink.r, Ink.g, Ink.b, .92f)); pct.raycastTarget = false;
            graphZoomLabel = Text("Graph zoom percent", pct.transform, Mathf.RoundToInt(graphZoom * 100) + "%", 0, 0, 78, bh, 19, true, TextAlignmentOptions.Center);
            bx += 78 + gap;
            Button("Graph zoom in", root, "+", bx, top, 44, bh, () => ZoomGraph(1.2f, Vector2.zero), false, 26); bx += 44 + gap;
            Button("Graph recenter", root, "Recenter", bx, top, 124, bh, RecenterGraph, false, 19); bx += 124 + gap;
            var full = Button(fullscreen ? "Planner exit fullscreen" : "Planner fullscreen", root, "", bx, top, fw, bh, () => SetPlannerFullscreen(!fullscreen), false, 19);
            Icon(full.transform, fullscreen ? "collapse" : "expand", 14, 9, 26, Gold);
            var fl = Text("Fullscreen label", full.transform, fullscreen ? "Exit Fullscreen (Esc)" : "Fullscreen", 48, 0, fw - 56, bh, 19, true, TextAlignmentOptions.MidlineLeft);
            fl.raycastTarget = false;

            // Top-left: what the footprints badge means.
            var legend = Panel("Direct reach legend", root, 16, top, 300, bh, new Color(0, 0, 0, .45f)); legend.sprite = RoundedSprite; legend.type = Image.Type.Sliced; legend.raycastTarget = false;
            var lb = Panel("Direct reach badge", legend.transform, 10, 9, 26, 26, Color.white); lb.sprite = Circle; lb.raycastTarget = false;
            Icon(lb.transform, "footprints", 4, 4, 18, DirectReachInk);
            var lt = Text("Direct reach legend label", legend.transform, $"Direct elevator from Floor {session.CurrentFloor:00}", 44, 0, 250, bh, 16, false, TextAlignmentOptions.MidlineLeft);
            lt.color = TextColor; lt.raycastTarget = false;

            if (routePlan.Hypothetical)
            {
                var tag = FramedPanel("Hypothetical tag", root, 16 + 300 + 12, top, 250, bh, new Color(Accent.r, Accent.g, Accent.b, .3f)); tag.raycastTarget = false;
                Text("Hypothetical tag label", tag.transform, "HYPOTHETICAL ROUTE", 0, 0, 250, bh, 18, true, TextAlignmentOptions.Center).color = TextColor;
            }

            // State line under the toolbar.
            float below = top + bh + 14;
            PlannerMessage(root, 16, below, w - 32);

            // Bottom-left readouts, bottom-right route buttons.
            PlannerReadouts(root, 16, h - 16);
            PlannerControls(root, w - 16, h - 16 - PlannerControlHeight);

            // compact mouse instructions side by side (Left-click, then Right-click) at the bottom right,
            // directly above [Details] [Undo] [Clear] [Show route]: together exactly as wide as that row, edges aligned.
            // They belong to the graph frame, not its content, so panning and zooming never move them.
            const float ih = PlannerInstructionHeight, spacing = PlannerInstructionSpacing, instructionGap = 12;
            float iw = (PlannerControlsWidth - instructionGap) / 2, ix = w - 16 - PlannerControlsWidth;
            float iy = h - 16 - PlannerControlHeight - spacing - ih;
            MouseInstruction(root, ix, iy, iw, ih, true, "Left-click", "Expand / collapse connections");
            MouseInstruction(root, ix + iw + instructionGap, iy, iw, ih, false, "Right-click", "Set start / destination");
            bool warning = !routePlan.OffRoute && !EstimateRoute().feasible;
            float readoutTop = h - 16 - PlannerReadoutHeight - (warning ? 50 : 0);
            if (fullscreen && plannerDetails) BuildRouteDetails(root, 16, below + 48, 420, Mathf.Min(DetailsHeight, readoutTop - below - 60));
        }

        /// <summary>A large, readable instruction: a mouse with the named button lit, the button name and its effect.</summary>
        private void MouseInstruction(Transform parent, float x, float y, float w, float h, bool left, string button, string effect)
        {
            var box = FramedPanel(button + " instruction", parent, x, y, w, h, new Color(Ink.r, Ink.g, Ink.b, .94f));
            box.raycastTarget = false; box.GetComponent<FrameBorder>().effectColor = new Color(Gold.r, Gold.g, Gold.b, .55f);
            // Compact: a small mouse (button lit) and two lines, sized from the box height.
            float mh = h - 16, mw = mh * .72f, half = mw / 2;
            var body = Panel("Mouse body", box.transform, 12, 8, mw, mh, new Color(.92f, .89f, 1f, 1f));
            body.sprite = RoundedSprite; body.type = Image.Type.Sliced; body.raycastTarget = false;
            var lit = Panel("Mouse button lit", body.transform, left ? 2 : half + 1, 2, half - 3, mh * .4f, Gold); lit.raycastTarget = false;
            Panel("Mouse split", body.transform, half - .75f, 2, 1.5f, mh * .42f, Ink).raycastTarget = false;
            Panel("Mouse seam", body.transform, 2, mh * .44f, mw - 4, 1.5f, Ink).raycastTarget = false;
            float tx = 12 + mw + 12, lh = (h - 8) / 2;
            var name = Text(button + " instruction key", box.transform, button, tx, 4, w - tx - 8, lh, 18, true); name.color = Gold; name.raycastTarget = false;
            var what = Text(button + " instruction text", box.transform, effect, tx, 4 + lh, w - tx - 8, lh, 16, true); what.color = TextColor; what.raycastTarget = false;
            what.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            what.enableAutoSizing = true; what.fontSizeMin = 13; what.fontSizeMax = 16;
        }

        // ----- hover tooltip -----

        private void ShowGraphTip(GraphNode n, RectTransform node)
        {
            HideGraphTip();
            if (graphViewport == null || node == null || graphMenu != null) return;
            var identity = session.Knowledge.Identity(n.floor);
            string idText = identity == KnowledgeState.ConfirmedNight ? "Night Floor" : identity == KnowledgeState.ConfirmedLight ? "Light Floor" : "Identity unknown";
            bool canToggle = n.side != 0 && (n.expanded || GraphNeighbours(n, n.side).Length > 0);
            const float tw = 250;
            float th = canToggle ? 128 : 100;
            Vector2 local = graphViewport.InverseTransformPoint(node.TransformPoint(node.rect.center));
            float vw = graphViewport.rect.width, vh = graphViewport.rect.height, r = GraphNode0 / 2 * graphZoom;
            float cx = local.x - graphViewport.rect.xMin, cy = graphViewport.rect.yMax - local.y; // from top-left, y down
            float tx = cx + r + 14;
            if (tx + tw > vw - 8) tx = cx - r - 14 - tw;
            float ty = Mathf.Clamp(cy - th / 2, 8, vh - th - 8);
            var tip = FramedPanel("Graph tooltip", graphViewport, Mathf.Max(8, tx), ty, tw, th, new Color(Ink.r, Ink.g, Ink.b, .97f));
            var group = tip.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;
            Text("Graph tooltip title", tip.transform, $"Floor {n.floor:00}", 14, 8, tw - 28, 30, 22, true);
            Text("Graph tooltip identity", tip.transform, idText, 14, 38, tw - 28, 26, 18).color = KnowledgeVisuals.TextOf(identity);
            float ly = 70;
            if (canToggle) { Text("Graph tooltip left", tip.transform, n.expanded ? "Left-click to collapse" : "Left-click to expand", 14, ly, tw - 28, 24, 17).color = Secondary; ly += 26; }
            Text("Graph tooltip right", tip.transform, "Right-click for actions", 14, ly, tw - 28, 24, 17, true).color = Gold;
            graphTip = tip.rectTransform;
        }

        private void HideGraphTip() { if (graphTip != null) Destroy(graphTip.gameObject); graphTip = null; }
    }
}
