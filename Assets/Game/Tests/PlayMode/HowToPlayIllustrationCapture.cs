using System.Collections;
using System.Linq;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.UI;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BeneathTheVeil.Tests
{
    /// <summary>
    /// Renders the How to Play illustrations from the real game (scene, models, lighting, Journal) into
    /// Assets/Game/Resources/HowToPlay. Run explicitly whenever the art changes:
    /// -testFilter "HowToPlay_CaptureIllustrations". Shots avoid floor numbers, gemstone locations and the final chamber.
    /// </summary>
    public partial class ProductionGameplayTests
    {
        private const string IllustrationFolder = "Assets/Game/Resources/HowToPlay";

        [UnityTest, Explicit("Regenerates the How to Play illustrations"), Timeout(300000)]
        public IEnumerator HowToPlay_CaptureIllustrations()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            System.IO.Directory.CreateDirectory(IllustrationFolder);
            game.Interface.StopGuide(); game.Interface.ClearNotifications();
            yield return new WaitForSecondsRealtime(.5f);
            var tower = game.Tower;
            float Y(int floor) => tower.Layout.GetFloorHeight(floor);
            float Angle(Vector3 p) => Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg;
            Vector3 Ring(int floor, float degrees, float radius, float height) =>
                new Vector3(Mathf.Cos(degrees * Mathf.Deg2Rad) * radius, Y(floor) + height, Mathf.Sin(degrees * Mathf.Deg2Rad) * radius);

            // The starting view, the elixir and the unread inscription, before anything is read or staged.
            var cam = game.Player.ViewCamera;
            Vector3 startEye = cam.transform.position;
            WorldShot("awakening", startEye, startEye + cam.transform.forward, cam.fieldOfView);
            var numbers = Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(t => t.name.StartsWith("ShaftNumber")).ToArray();
            void Numbers(bool shown) { foreach (var n in numbers) n.enabled = shown; }
            var first = tower.GetFloor(1);
            Numbers(false);
            WorldShot("elixir", startEye, first.ElixirStand.transform.position + Vector3.up * .95f, 20);
            WorldShot("tablet", startEye, first.InscriptionTablet.transform.position + Vector3.up * .85f, 24);
            Numbers(true);

            // 07 first: the Journal before anything below is staged, so it holds early-game knowledge only.
            game.ObserveRoutes(1); game.Read(1); yield return null;
            game.Interface.ClearNotifications();
            int[] tabs = { 0, 2, 3, 4 };
            string[] names = { "journal_floors", "journal_inscriptions", "journal_identity", "journal_planner" };
            var layouts=new List<GameInterface.HelpFigureLayout>();
            for (int i = 0; i < tabs.Length; i++)
            {
                game.Interface.Journal(tabs[i]);
                yield return null; yield return null;
                if (tabs[i] == 4)
                {
                    Click("Start floor 01");yield return null;yield return null;
                    GraphMenu(GraphNode(1),"Set as Start");yield return null;
                    GraphMenu(GraphNode(game.Knowledge.Outgoing(1)[0],1),"Set as Destination");yield return null;
                    Click("Planner details");yield return null;yield return null;
                }
                yield return new WaitForSecondsRealtime(.6f);
                InterfaceShot(names[i], new RectInt(60, 130, 1800, 900));
                layouts.Add(CaptureHelpLayout(names[i],tabs[i]));
            }
            game.Interface.Close();
            yield return null;


            // 02: across the central opening, with floors above and below.
            float side = Angle(tower.GetFloor(10).WisdomArea.CenterPoint) + 90;
            WorldShot("tower", Ring(10, side, 3.0f, 1.7f), Ring(10, side + 180, 4.6f, -.2f), 78);

            // 02: the elevator controls (Floor 1's three destinations, known from the start).
            game.ObserveRoutes(1); yield return null;
            var panel = tower.GetArrivalPoint(1).parent.GetComponentInChildren<ElevatorPanel>();
            Vector3 panelCentre = panel.Buttons.Aggregate(Vector3.zero, (s, b) => s + b.transform.position) / panel.Buttons.Length;
            Vector3 panelFacing = (tower.GetArrivalPoint(1).position - panelCentre); panelFacing.y = 0;
            WorldShot("elevator", panelCentre + panelFacing.normalized * 1.25f + Vector3.up * .15f, panelCentre, 50);

            Numbers(false);

            // Sanctuary (found behind its broken veil) before and after restoration, and a chest holding a gemstone.
            var shrineFloor = tower.Floors.First(f => f.FloorNumber > 1 && f.FloorNumber <= 20 && f.HasSanctuary && f.Chest != null);
            int sf = shrineFloor.FloorNumber;
            if (shrineFloor.WisdomArea != null) shrineFloor.WisdomArea.RevealInstant();
            yield return new WaitForSeconds(1f);
            Vector3 shrine = shrineFloor.Sanctuary.transform.position;
            Vector3 shrineEye = Ring(sf, Angle(shrine) + 30, 4.4f, 1.7f);
            WorldShot("sanctuary_dormant", shrineEye, shrine + Vector3.up * 1.1f, 55);
            Vector3 chest = shrineFloor.Chest.transform.position;
            shrineFloor.Chest.Open();
            yield return new WaitForSeconds(3f);
            var ct = shrineFloor.Chest.transform;
            WorldShot("chest_gem", chest + ct.right * 1.7f - ct.forward * .5f + Vector3.up * 1.3f, chest + Vector3.up * .75f, 50);
            shrineFloor.Sanctuary.RestoreInstant();
            yield return new WaitForSeconds(1.5f);
            WorldShot("sanctuary_restored", shrineEye, shrine + Vector3.up * 1.1f, 55);

            // 05: a Wisdom Veil one floor below, seen across the opening, then broken on a floor without a sanctuary.
            var below = tower.Floors.First(f => f.FloorNumber >= 3 && f.FloorNumber <= 20 && !f.HasSanctuary && f.WisdomArea != null);
            Vector3 veil = below.WisdomArea.CenterPoint;
            Vector3 veilEye = Ring(below.FloorNumber - 1, Angle(veil) + 180, 3.1f, 1.65f);
            WorldShot("veil_intact", veilEye, veil, 62);
            below.WisdomArea.RevealInstant();
            yield return new WaitForSeconds(1f);
            WorldShot("veil_broken", veilEye, veil, 62);
            Numbers(true);

            // 08: down the central opening into darkness (stops well above the final chamber).
            WorldShot("depths", new Vector3(0, Y(7) + 1.2f, 0), new Vector3(.35f, Y(9), .2f), 72);
            System.IO.File.WriteAllText(IllustrationFolder+"/illustration_layout.json",JsonUtility.ToJson(new GameInterface.HelpFigureLayouts{figures=layouts.ToArray()},true));

#if UNITY_EDITOR
            UnityEditor.AssetDatabase.Refresh();
#endif
        }

        [UnityTest, Explicit("Refreshes only the corrected planner illustration"), Timeout(60000)]
        public IEnumerator HowToPlay_RefreshPlannerIllustration()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();game.ObserveRoutes(1);game.Read(1);yield return null;
            game.Interface.Journal(4);yield return null;yield return null;
            Click("Start floor 01");yield return null;yield return null;
            GraphMenu(GraphNode(1),"Set as Start");yield return null;
            GraphMenu(GraphNode(game.Knowledge.Outgoing(1)[0],1),"Set as Destination");yield return null;
            Click("Planner details");yield return null;yield return new WaitForSecondsRealtime(.6f);
            AssertReadoutsSpanRightRows();
            InterfaceShot("journal_planner",new RectInt(60,130,1800,900));
            var path=IllustrationFolder+"/illustration_layout.json";
            var layouts=JsonUtility.FromJson<GameInterface.HelpFigureLayouts>(System.IO.File.ReadAllText(path));
            var index=System.Array.FindIndex(layouts.figures,f=>f.image=="journal_planner");Assert.That(index,Is.GreaterThanOrEqualTo(0));
            layouts.figures[index]=CaptureHelpLayout("journal_planner",4);
            System.IO.File.WriteAllText(path,JsonUtility.ToJson(layouts,true));
#if UNITY_EDITOR
            UnityEditor.AssetDatabase.Refresh();
#endif
        }

        private GameInterface.HelpFigureLayout CaptureHelpLayout(string image,int tab)
        {
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var anchors=(Dictionary<string,RectTransform>)typeof(GameInterface).GetField("journalAnchors",flags).GetValue(game.Interface);
            RectTransform Named(string name)=>game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name==name);
            RectTransform Target(string key)
            {
                if(key.StartsWith("floorclaim:"))return (RectTransform)anchors["card:1"].GetComponentsInChildren<UnityEngine.UI.Button>().Where(b=>b.name=="Claim evidence").ElementAt(int.Parse(key.Substring(11))).transform;
                return anchors.TryGetValue(key,out var target)?target:Named(key);
            }
            UnityEngine.Rect Area(RectTransform target)
            {
                var rect=(UnityEngine.Rect)typeof(GameInterface).GetMethod("DesignRect",flags).Invoke(game.Interface,new object[]{target});
                rect.position-=new Vector2(60,130);return rect;
            }
            (string key,string label)[] items=tab==0?new[]{("conn:1","Recorded incoming and outgoing connections"),("gempanel:1","Gemstone knowledge; elixir and chest states appear alongside"),("floorclaim:0","First inscription and its verification mark"),("floorclaim:1","Second inscription and its verification mark")}
                :tab==2?new[]{("claim:1:0","Claim about gemstone presence"),("claim:1:1","Claim about a directed route")}
                :tab==3?new[]{("group:0","Confirmed Night"),("group:1","Unverified: unknown is not false"),("group:2","Confirmed Light")}
                :new[]{("planner:left","Discovered floors and optional route details"),("graph:anchor","Selected start occurrence; arrows show travel direction"),("Plan travel cost panel","Cost of the selected route"),("Plan vitality panel","Estimated HP remaining, without healing")};
            var annotations=items.Select(item=>new GameInterface.HelpAnnotation{area=Area(Target(item.key)),label=item.label,round=item.key=="graph:anchor"}).ToArray();
            var regions=annotations.Select(a=>a.area).ToList();
            if(tab==2)
                foreach(var rect in game.Interface.GetComponentsInChildren<RectTransform>().Where(r=>r.name=="Category" || r.name.StartsWith("Floor ")))
                    regions.Add(Area(rect));
            if(tab==0)regions.Add(Area(Target("card:1")));
            if(tab==4)regions.Add(Area(Target("graph")));
            float left=Mathf.Max(0,regions.Min(r=>r.xMin)-8),top=Mathf.Max(0,regions.Min(r=>r.yMin)-12);
            float right=Mathf.Min(1800,regions.Max(r=>r.xMax)+8),bottom=Mathf.Min(900,regions.Max(r=>r.yMax)+12);
            return new GameInterface.HelpFigureLayout{image=image,crop=UnityEngine.Rect.MinMaxRect(left,top,right,bottom),annotations=annotations};
        }

        /// <summary>Renders the player's camera from <paramref name="eye"/> toward <paramref name="target"/> (world only).</summary>
        private void WorldShot(string name, Vector3 eye, Vector3 target, float fov, int width = 1280, int height = 720)
        {
            var cam = game.Player.ViewCamera;
            var t = cam.transform;
            Vector3 position = t.position; Quaternion rotation = t.rotation; float previousFov = cam.fieldOfView;
            t.position = eye; t.rotation = Quaternion.LookRotation(target - eye); cam.fieldOfView = fov;
            var rt = new RenderTexture(width, height, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            t.position = position; t.rotation = rotation; cam.fieldOfView = previousFov;
            var last = RenderTexture.active; RenderTexture.active = rt;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new UnityEngine.Rect(0, 0, width, height), 0, 0); image.Apply();
            RenderTexture.active = last;
            System.IO.File.WriteAllBytes($"{IllustrationFolder}/{name}.png", image.EncodeToPNG());
            Object.Destroy(image); rt.Release(); Object.Destroy(rt);
        }

        /// <summary>Composites the world and the interface at 1920×1080 and saves the crop (design units, y down).</summary>
        private void InterfaceShot(string name, RectInt crop)
        {
            Capture(name, 1920, 1080);
            var full = new Texture2D(2, 2);
            full.LoadImage(System.IO.File.ReadAllBytes($"Logs/ProductionScreenshots/{name}_1080.png"));
            var image = new Texture2D(crop.width, crop.height, TextureFormat.RGB24, false);
            image.SetPixels(full.GetPixels(crop.x, 1080 - crop.y - crop.height, crop.width, crop.height)); image.Apply();
            System.IO.File.WriteAllBytes($"{IllustrationFolder}/{name}.png", image.EncodeToPNG());
            Object.Destroy(full); Object.Destroy(image);
        }
    }
}
