using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BeneathTheVeil.Tests
{
    // Headless editors do not reliably schedule native input updates while a paused menu
    // is open. Pump the isolated test runtime once before gameplay, exactly like a player loop.
    // This changes only event delivery; all movement, holds, prices and progression remain real.
    [DefaultExecutionOrder(-200)]
    /// <summary>measures the real mixed output at the AudioListener (audio thread), in short windows.</summary>
    public sealed class AudioOutputProbe : MonoBehaviour
    {
        private volatile float maxWindowRms;private volatile int callbacks;
        public float MaxWindowRms => maxWindowRms;public int Callbacks => callbacks;
        public void ResetPeak(){maxWindowRms=0;callbacks=0;}
        private void OnAudioFilterRead(float[] data,int channels)
        {
            double sum=0;for(int i=0;i<data.Length;i++) sum+=data[i]*data[i];
            float rms=(float)Math.Sqrt(sum/Math.Max(1,data.Length));
            if(rms>maxWindowRms) maxWindowRms=rms;callbacks++;
        }
    }

    /// <summary>
    /// Pumps the isolated test input once per frame before any game script reads it, so every script sees this
    /// frame's player-side update (an editor-side update between frames has no previous-frame state to compare).
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class ProductionInputPump : MonoBehaviour
    {
        private void Update() => InputSystem.Update();
    }

    /// <summary>Production tests use the real interaction holds, input actions, collisions, graph, prices and animation events.</summary>
    public partial class ProductionGameplayTests
    {
        private GameSession game;
        private Keyboard keyboard;
        private Mouse mouse;
        private float started;
        private readonly HashSet<Key> drivenKeys=new HashSet<Key>();
        private ProductionInputPump inputPump;
        private readonly InputTestFixture input=new InputTestFixture();

        [UnitySetUp]
        public IEnumerator StartGame()
        {
            // UnitySetUp runs before NUnit SetUp, so initialize the embedded fixture here,
            // before loading/enabling the scene's InputActionReferences.
            input.Setup();
            // Each test uses its own empty save slot, so no run ever touches a real save.
            SaveGame.PathOverride=System.IO.Path.Combine(Application.temporaryCachePath,"test_progress.json");
            GameInterface.OpeningReadingDelay=.2f; // the opening test checks the real 3 s delay explicitly
            SaveGame.Delete();
            SceneManager.LoadScene("BeneathTheVeil_Tower");
            yield return null; yield return null;
            game = GameSession.Active;
            Assert.That(game, Is.Not.Null);
            Assert.That(game.Interface.CurrentScreen, Is.EqualTo("main"));
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            // Batch runs have no focused Game view: route every device to play mode regardless of editor focus.
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            keyboard = InputSystem.AddDevice<Keyboard>(); keyboard.MakeCurrent();
            mouse = InputSystem.AddDevice<Mouse>(); mouse.MakeCurrent();
            InputSystem.EnableDevice(keyboard);InputSystem.EnableDevice(mouse);
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            inputPump=new GameObject("Isolated test input pump").AddComponent<ProductionInputPump>();
            Keys();
            yield return new WaitForSecondsRealtime(.25f);
            Click("New game");
            yield return null; yield return null;
            for (int i=0;i<40 && game.Interface.CurrentScreen=="starting";i++) yield return new WaitForSecondsRealtime(.05f);
            if(game.Interface.CurrentScreen=="opening") yield return FinishOpening();
            if(game.Interface.CurrentScreen=="entry") yield return new WaitForSecondsRealtime(1.6f);
            yield return null; yield return null;
            Assert.That(game.Interface.IsModal, Is.False, $"Opening ends in gameplay with a nonblocking hint (screen '{game.Interface.CurrentScreen}', page {game.Interface.OpeningPageIndex}, ready {game.Interface.OpeningReady}).");
            game.Interface.StopGuide();
            yield return null; yield return null; yield return null;
            Assert.That(game.Interface.IsModal, Is.False);
            started = Time.realtimeSinceStartup;
        }

        [UnityTearDown]
        public IEnumerator Finish()
        {
            Time.timeScale = 1;
            if(inputPump!=null) Object.Destroy(inputPump.gameObject);
            if (keyboard != null) InputSystem.RemoveDevice(keyboard);
            if (mouse != null) InputSystem.RemoveDevice(mouse);
            yield return null;
            input.TearDown();
            SaveGame.Delete();SaveGame.PathOverride=null;GameInterface.OpeningReadingDelay=GameInterface.ReadingTimeMax;GameInterface.GuideReadingDelay=GameInterface.ReadingTimeMax;
        }

        private void Click(string name)
        {
            Button button = game.Interface.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name==name);
            Assert.That(button, Is.Not.Null, "Visible UI button: " + name);
            button.onClick.Invoke();
        }

        private void Keys(params Key[] keys)
        {
            // Submit simultaneous movement/sprint keys atomically, like the mouse-button helper.
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys),InputState.currentTime);
            drivenKeys.Clear(); foreach(Key key in keys) drivenKeys.Add(key);
        }
        private IEnumerator Press(Key key, float seconds)
        {
            Keys(key); yield return new WaitForSecondsRealtime(seconds);
            Keys(); yield return new WaitForSecondsRealtime(.08f);
        }
        private void MouseButtons(bool left, bool right=false)
        {
            // Mouse buttons share a state byte: queue them atomically so a second delta
            // cannot overwrite a left-button press that has not been processed yet.
            MouseState state=new MouseState {position=mouse.position.ReadValue()};
            state=state.WithButton(MouseButton.Left,left).WithButton(MouseButton.Right,right);
            InputSystem.QueueStateEvent(mouse,state,InputState.currentTime);
        }
        private TowerFloor Floor => game.Tower.GetFloor(game.CurrentFloor);

        /// <summary>Escape to the closing quote, wait for it to be ready, then hold Enter to begin.</summary>
        private IEnumerator FinishOpening()
        {
            for(int i=0;i<40 && game.Interface.OpeningPageIndex<2;i++)
            {
                yield return new WaitForSecondsRealtime(.25f);
                if(game.Interface.CurrentScreen=="opening") yield return Press(Key.Escape,.08f);
            }
            for(int i=0;i<200 && !(game.Interface.CurrentScreen=="opening" && game.Interface.OpeningReady);i++) yield return new WaitForSecondsRealtime(.05f);
            yield return Press(Key.E,GameInterface.OpeningHoldDuration+.4f);
            for(int i=0;i<60 && game.Interface.CurrentScreen!="";i++) yield return new WaitForSecondsRealtime(.05f);
        }

        private void Aim(Vector3 point)
        {
            Vector3 direction=point-game.Player.ViewCamera.transform.position;
            game.Player.Controller.transform.rotation=Quaternion.Euler(0,Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg,0);
            game.Player.Controller.SetPitch(-Mathf.Atan2(direction.y,new Vector2(direction.x,direction.z).magnitude)*Mathf.Rad2Deg);
        }
        private IEnumerator Use(Interactable target)
        {
            Aim(target.GetComponent<Collider>().bounds.center);
            yield return null; yield return null;
            Assert.That(game.Player.Current,Is.SameAs(target),$"Target {target.name} in reach from {game.Player.transform.position}");
            yield return Press(Key.E,Mathf.Max(.1f,target.GetPrimaryHoldDuration(game.Player)+.15f));
        }
        private void Stage(Vector3 position) => game.Player.Controller.Teleport(position,game.Player.transform.eulerAngles.y);

        private void SetVitalityForTest(int value) =>
            typeof(GameSession).GetProperty("Vitality").GetSetMethod(true).Invoke(game, new object[] { value });

        private IEnumerator DepleteAtCurrentCheckpoint()
        {
            int livesBefore = game.RemainingLives;
            SetVitalityForTest(5);
            Stage(game.Tower.GetArrivalPoint(game.CurrentFloor).position + Vector3.up * .05f);
            yield return null;
            Assert.That(game.RequestTravel(game.Rules.Floor(game.CurrentFloor).destinations[0]), Is.False);
            Assert.That(game.Interface.CurrentScreen, Is.EqualTo("confirm"));
            Click("Confirm");
            for (float t = 0; t < 8 &&
                (game.RemainingLives == livesBefore || game.Recovering || game.Interface.CurrentScreen == "collapse"); t += Time.unscaledDeltaTime)
                yield return null;
        }

        private IEnumerator Ride(int destination)
        {
            ElevatorPanel panel = game.Tower.GetArrivalPoint(game.CurrentFloor).parent.GetComponentInChildren<ElevatorPanel>();
            ElevatorButton button=panel.Buttons.First(b=>b.Destination==destination);
            int before=game.Vitality;
            Assert.That(button.Available,Is.True,$"Directed edge {game.CurrentFloor}->{destination}");
            yield return Use(button);
            for(float wait=0;(game.Travelling || wait<.3f) && wait<12f;wait+=Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(game.CurrentFloor,Is.EqualTo(destination));
            Assert.That(game.Vitality,Is.EqualTo(before-game.Rules.travelCost));
        }

        [UnityTest,Timeout(60000)] public IEnumerator Elevator_DestinationCardShowsKnownStatusHpPreviewAndStaysPut()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            var prompt=game.Player.PromptUI;
            ElevatorPanel panel=game.Tower.GetArrivalPoint(game.CurrentFloor).parent.GetComponentInChildren<ElevatorPanel>();
            var buttons=panel.Buttons.Where(b=>b.Available && b.Destination>0).ToArray();
            Assert.That(buttons.Length,Is.GreaterThanOrEqualTo(2));
            Aim(buttons[0].GetComponent<Collider>().bounds.center);
            for(int i=0;i<12;i++) yield return null;
            Assert.That(prompt.DestinationFloor,Is.EqualTo(buttons[0].Destination),"Card shown for the aimed destination.");
            var card=prompt.DestinationCardRect;
            TMP_Text T(string name)=>card.GetComponentsInChildren<TMP_Text>().First(t=>t.name==name);
            string Plain(string s)=>System.Text.RegularExpressions.Regex.Replace(s,"<.*?>","");
            Assert.That(card.GetComponentsInChildren<Button>().Any(b=>b.name==$"Floor {buttons[0].Destination:00}"),Is.True,"Floor circle shows the number.");
            Assert.That(prompt.GetComponentsInChildren<TMP_Text>().Any(t=>t.enabled && t.text.Contains($"Floor {buttons[0].Destination:00}")),Is.False,"No separate Floor heading.");
            Assert.That(Plain(T("Destination identity").text),Is.EqualTo("Unknown Identity · Unvisited"));
            Assert.That(T("Destination sanctuary").text,Is.EqualTo("Sanctuary unknown"));
            Assert.That(T("Gemstone state").text,Is.EqualTo("Unknown"));Assert.That(T("Chest state").text,Is.EqualTo("Unknown"));Assert.That(T("Elixir state").text,Is.EqualTo("Unknown"));
            Assert.That(Plain(T("HP transition").text),Is.EqualTo("100 → 80 / 100 HP"));
            Assert.That(T("Travel cost").text,Is.EqualTo("−20 HP"));
            Assert.That(card.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Checkpoint warning"),Is.False);
            Assert.That(prompt.PrimaryHint.gameObject.activeSelf,Is.True,"HOLD [E] Travel stays below the card.");
            var expectedWash=DestinationCard.Wash(game,buttons[0].Destination);expectedWash.a*=InteractionPromptUI.DestinationBackingAlpha;
            Assert.That(prompt.GetComponentsInChildren<Image>().First(i=>i.name=="Destination wash").color,Is.EqualTo(expectedWash));
            AssertDestinationFrame(prompt,"unknown");
            var root=prompt.PromptRect;string side=prompt.PromptPlacement;
            var canvas=(RectTransform)prompt.transform;Vector2 half=canvas.rect.size/2;
            Rect r=new Rect(root.anchoredPosition.x,root.anchoredPosition.y-root.sizeDelta.y,root.sizeDelta.x,root.sizeDelta.y);
            Assert.That(r.xMin>=-half.x && r.xMax<=half.x && r.yMin>=-half.y && r.yMax<=half.y,Is.True,"Inside the screen.");
            Assert.That(r.Overlaps(new Rect(-30,-30,60,60)),Is.False,"Never over the crosshair.");
            Capture("ElevatorDestinationCard",1280,720);
            Aim(buttons[1].GetComponent<Collider>().bounds.center);
            for(int i=0;i<12;i++) yield return null;
            Assert.That(prompt.DestinationFloor,Is.EqualTo(buttons[1].Destination));
            Assert.That(prompt.PromptPlacement,Is.EqualTo(side),"Same side of the elevator panel for every destination button (no flipping).");
            Vector2 settled=root.anchoredPosition;for(int i=0;i<10;i++) yield return null;
            Assert.That(Vector2.Distance(root.anchoredPosition,settled),Is.LessThan(1f),"Stationary while aiming at one destination.");
            // Low HP: clamped preview and the checkpoint warning.
            typeof(GameSession).GetProperty("Vitality").SetValue(game,15);
            for(int i=0;i<4;i++) yield return null;
            Assert.That(Plain(T("HP transition").text),Is.EqualTo("15 → 0 / 100 HP"));
            Assert.That(card.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Checkpoint warning"),Is.True);
            Assert.That(card.GetComponentsInChildren<Image>().Any(i=>i.name=="HP preview remaining"),Is.False,"Nothing remains after travel.");
            Capture("ElevatorDestinationCardLowHp",1280,720);
            // A visited Light floor with known resources, as the Journal shows them too.
            typeof(GameSession).GetProperty("Vitality").SetValue(game,80);
            int known=buttons[1].Destination;game.Knowledge.Visit(known);game.Knowledge.Observe("i:"+known,true,"Test: established Light.");
            game.Knowledge.Observe("g:"+known,false,"Test: no gemstone.");
            for(int i=0;i<4;i++) yield return null;
            Assert.That(Plain(T("Destination identity").text),Is.EqualTo("Light Floor · Visited"));
            Assert.That(T("Destination sanctuary").text,Is.EqualTo("No sanctuary"));
            Assert.That(T("Gemstone state").text,Is.EqualTo("Absent"));Assert.That(T("Chest state").text,Is.EqualTo("Unopened"));Assert.That(T("Elixir state").text,Is.EqualTo("Available"));
            float Col(string n)=>((RectTransform)card.GetComponentsInChildren<RectTransform>().First(r=>r.name==n+" column")).anchoredPosition.x;
            Assert.That(Col("Gemstone")<Col("Elixir") && Col("Elixir")<Col("Chest"),Is.True,"Card order: gemstone, elixir, chest.");
            AssertDestinationFrame(prompt,"Light");Capture("ElevatorDestinationCardKnown",1280,720);
            game.Knowledge.Observe("i:"+buttons[0].Destination,false,"Test: established Night.");
            Aim(buttons[0].GetComponent<Collider>().bounds.center);for(int i=0;i<12;i++) yield return null;
            AssertDestinationFrame(prompt,"Night");Capture("ElevatorDestinationCardNight",1280,720);
            game.Interface.Journal(0,known);yield return null;yield return null;
            var cardPanel=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Floor card "+known);
            Assert.That(cardPanel.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Chest state").text,Is.EqualTo("Unopened"));
            Assert.That(cardPanel.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Known gemstone").text,Is.EqualTo("Absent"));
            var gemR=(RectTransform)cardPanel.transform.Find("Gem status");var chestR=(RectTransform)cardPanel.transform.Find("Chest status");var elixirR=(RectTransform)cardPanel.transform.Find("Elixir status");
            Assert.That(gemR.anchoredPosition.x<elixirR.anchoredPosition.x && elixirR.anchoredPosition.x<chestR.anchoredPosition.x,Is.True,"Order: gemstone, elixir, chest.");
            Assert.That(chestR.sizeDelta,Is.EqualTo(elixirR.sizeDelta),"Elixir and chest indicators share one size.");
            Assert.That(chestR.sizeDelta.y,Is.EqualTo(gemR.sizeDelta.y).And.EqualTo(elixirR.sizeDelta.y));
            Capture("JournalChestIndicator",1280,720);
            game.Interface.Close();
        }

        /// <summary>the border shares the background's exact geometry; the background is lighter, content opaque.</summary>
        private static void AssertDestinationFrame(InteractionPromptUI prompt,string state)
        {
            var backing=prompt.PromptBacking;var edge=backing.GetComponent<FrameBorder>();
            var ring=backing.transform.Find("Border frame").GetComponent<Image>();
            Assert.That(edge.RingRadius,Is.EqualTo(14f).Within(.01f),$"{state}: ring radius = the panel's 14-unit corner.");
            Assert.That(((RectTransform)ring.transform).rect.size,Is.EqualTo(backing.rectTransform.rect.size),$"{state}: same bounds.");
            Assert.That(ring.sprite.border.x,Is.GreaterThanOrEqualTo(28f),$"{state}: whole corner inside the slice.");
            Assert.That(backing.color.a,Is.EqualTo(InteractionPromptUI.DestinationBackingAlpha).Within(.001f),$"{state}: lighter background.");
            Assert.That(ring.color.a,Is.EqualTo(edge.effectColor.a).Within(.001f),$"{state}: border strength unchanged.");
            // The content is not under the background (a sibling, not a parent): nothing it shows is faded by it.
            var card=prompt.DestinationCardRect;
            Assert.That(card.IsChildOf(backing.transform),Is.False,$"{state}: content independent of the background.");
            Assert.That(card.GetComponentsInChildren<CanvasGroup>(true).All(c=>c.alpha>.99f),Is.True,$"{state}: no faded groups.");
        }

        [UnityTest] public IEnumerator Travel_CostsOnce_PreservesViewAndPosition_AndDoesNotVisitIntermediateFloors()
        {
            Vector3 source=game.Player.transform.position;
            game.Player.Controller.transform.rotation=Quaternion.Euler(0,131,0);
            game.Player.Controller.SetPitch(31);
            Assert.That(game.RequestTravel(16),Is.True);
            Assert.That(game.RequestTravel(11),Is.False);
            Assert.That(game.Vitality,Is.EqualTo(100),"The elevator cost is applied on arrival, not departure.");
            Assert.That(game.Player.Fader.EdgeOpacity,Is.EqualTo(0),"Routine travel has no damage vignette.");
            for(float wait=0;game.Travelling && wait<12f;wait+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Vitality,Is.EqualTo(80),"Charged exactly once.");
            var feedback=game.Interface.GetComponent<VitalityFeedback>();
            Assert.That(feedback.LastChange.Kind,Is.EqualTo(VitalityChangeKind.Travel));
            Assert.That(feedback.LastChange.Amount,Is.EqualTo(-20));
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(game.CurrentFloor,Is.EqualTo(16));
            Assert.That(game.Knowledge.Visited.OrderBy(f=>f),Is.EqualTo(new[]{1,16}));
            Assert.That(Mathf.DeltaAngle(131,game.Player.transform.eulerAngles.y),Is.EqualTo(0).Within(.05f));
            Assert.That(game.Player.Controller.Pitch,Is.EqualTo(31).Within(.05f));
            Assert.That(game.Player.transform.position.x,Is.EqualTo(source.x).Within(.1f));
            Assert.That(game.Player.transform.position.z,Is.EqualTo(source.z).Within(.1f));
            Assert.That(game.Travelling,Is.False);
            Assert.That(game.Tower.GetFloor(16).ElevatorDoors.IsOpen,Is.True);
        }

        [UnityTest] public IEnumerator Elixir_CancelPickupReturnAndHeldDrink_CommitExactlyOnce()
        {
            Stage(new Vector3(0,.05f,-5.35f));
            var stand=Floor.ElixirStand;
            Aim(stand.GetComponent<Collider>().bounds.center);
            yield return null; yield return null;
            yield return Press(Key.E,.25f);
            Assert.That(stand.IsAvailable,Is.True,"Early release does not consume.");
            yield return Press(Key.F,.1f);
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.True);
            Assert.That(game.RequestTravel(16),Is.False);
            yield return Press(Key.F,.1f);
            Assert.That(stand.IsAvailable,Is.True);
            yield return Press(Key.F,.1f);
            Aim(new Vector3(0,3,-4)); yield return null; yield return null;
            yield return Press(Key.E,3f);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(game.Vitality,Is.EqualTo(70));
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.False);
            Assert.That(stand.IsConsumed,Is.True);
            Assert.That(game.Knowledge.Value("i:1"),Is.False);
            yield return Press(Key.E,1.5f);
            Assert.That(game.Vitality,Is.EqualTo(70),"No duplicate drink after consumption.");
        }

        [UnityTest] public IEnumerator GuidedThrow_CancelIsFree_CommitRevealsOnlyTheSelectedAdjacentPresence()
        {
            Stage(new Vector3(0,.05f,-5.35f));
            Aim(Floor.ElixirStand.GetComponent<Collider>().bounds.center);
            yield return null; yield return Press(Key.F,.1f);
            var target=game.Tower.GetFloor(2).WisdomArea;
            Stage(new Vector3(Mathf.Sin(135*Mathf.Deg2Rad)*3.3f,.05f,Mathf.Cos(135*Mathf.Deg2Rad)*3.3f));
            Aim(target.CenterPoint);
            yield return null; yield return null;
            Assert.That(game.Player.ElixirTargeting.CurrentTarget,Is.SameAs(target));
            Assert.That(game.Player.ElixirTargeting.IsValidTarget(game.Tower.GetFloor(3).WisdomArea,1),Is.False);
            MouseButtons(true); yield return new WaitForSecondsRealtime(.18f);
            MouseButtons(false); yield return new WaitForSecondsRealtime(.15f);
            Assert.That(Floor.ElixirStand.IsConsumed,Is.False);
            MouseButtons(true); yield return new WaitForSecondsRealtime(.18f);
            MouseButtons(true,true); yield return new WaitForSecondsRealtime(.65f);
            Assert.That(Floor.ElixirStand.IsConsumed,Is.False,"Right mouse cancels even while left remains down.");
            MouseButtons(false); yield return new WaitForSecondsRealtime(.15f);
            MouseButtons(true); yield return new WaitForSecondsRealtime(.7f);
            MouseButtons(false); yield return new WaitForSecondsRealtime(1.3f);
            Assert.That(Floor.ElixirStand.IsConsumed,Is.True);
            Assert.That(target.IsRevealed,Is.True);
            Assert.That(game.Knowledge.Value("g:2"),Is.False);
            Assert.That(game.Knowledge.Value("i:1"),Is.Null,"Throw does not identify source.");
            Assert.That(game.Knowledge.Value("i:2"),Is.Null,"Throw does not identify target.");
            Assert.That(game.Knowledge.Visited.Contains(2),Is.False);
            Assert.That(game.Tower.GetFloor(3).WisdomArea.IsRevealed,Is.False);
            Assert.That(Object.FindFirstObjectByType<RevealResultMarker>(),Is.Not.Null);
            yield return new WaitForSecondsRealtime(5.5f);
            Assert.That(game.Tower.GetFloor(2).SectorGates.IsOpen,Is.True,"Revealed empty areas unlock.");
        }

        [UnityTest] public IEnumerator FatalHeldDrink_RestoresInitialPhysicalState_AndRetainsKnowledge()
        {
            game.SetCheckpointForTesting(); // a checkpoint (here the start) is needed to respawn
            Stage(new Vector3(0,.05f,-5.35f)); yield return DrinkHere();
            yield return new WaitForSecondsRealtime(1.5f);
            Stage(game.Tower.GetArrivalPoint(1).position);
            yield return Ride(11); yield return Ride(9);
            Assert.That(game.Vitality,Is.EqualTo(30));
            Stage(new Vector3(0,Floor.transform.position.y+.05f,-5.35f));
            Aim(Floor.ElixirStand.GetComponent<Collider>().bounds.center);
            yield return null; yield return Press(Key.F,.1f);
            Aim(game.Player.transform.position+new Vector3(5,1.62f,0));
            yield return null; yield return null;
            yield return Press(Key.E,2.5f); yield return new WaitForSecondsRealtime(2f);
            // the collapse runs 0.5 s in, 1.5 s hold, 0.5 s out before the checkpoint return completes.
            for(float t=0;t<6 && game.Recovering;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.CurrentFloor,Is.EqualTo(1));
            Assert.That(game.Vitality,Is.EqualTo(100));
            Assert.That(game.Knowledge.Value("i:9"),Is.False,"Fatal drink identity retained.");
            Assert.That(game.Knowledge.Visited.Contains(9),Is.True);
            Assert.That(game.Tower.GetFloor(9).ElixirStand.IsAvailable,Is.True);
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.False);
            Assert.That(Floor.Chest.IsOpen,Is.False);
            Assert.That(game.Recovering,Is.False);
            // Notices wait for the fatal drink's identity reveal to finish.
            for(float t=0;t<6 && !game.Interface.GetComponentsInChildren<TMP_Text>().Any(x=>x.name=="Notice title");t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Notice title" && t.text=="Returned to your checkpoint"),Is.True,"Reset feedback takes priority over stale pre-reset damage notices.");
        }

        /// <summary>
        /// only restored sanctuaries are checkpoints; chest, gemstone and placement are single
        /// presses that never carry over; resting sets the checkpoint even at full HP; zero HP without one is final.
        /// </summary>
        [UnityTest,Timeout(240000)] public IEnumerator Checkpoint_OnlySanctuaries_SinglePresses_AndPermanentDeath()
        {
            Assert.That(game.HasCheckpoint,Is.False,"A new journey has no checkpoint.");
            game.Interface.Pause();yield return null;
            var restart=game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Checkpoint");
            Assert.That(restart.interactable,Is.False,"Restart from Checkpoint disabled without one.");
            Assert.That(restart.GetComponentInChildren<TMP_Text>().text,Does.Contain("No checkpoint yet"));
            Capture("PauseNoCheckpoint",1280,720);
            game.Interface.Close();yield return null;yield return null;
            // Single presses, never carried over: a long press opens the chest only.
            yield return WalkTo(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            yield return ReadHere();
            Assert.That(Floor.Chest.GetPrimaryHoldDuration(game.Player),Is.Zero);
            Aim(Floor.Chest.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            Keys(Key.E);yield return new WaitForSecondsRealtime(3f);
            Assert.That(Floor.Chest.IsOpen,Is.True,"Opened on the press.");
            Assert.That(Floor.Chest.Contents.IsRevealed,Is.True);
            Assert.That(game.Player.GemCarrier.Carried,Is.Null,"The same press never takes the gemstone.");
            Keys();yield return new WaitForSecondsRealtime(.1f);
            Assert.That(Floor.Chest.Contents.GetPrimaryHoldDuration(game.Player),Is.Zero);
            yield return Press(Key.E,.1f);
            Assert.That(game.Player.GemCarrier.Carried,Is.Not.Null,"A second, separate press takes it.");
            Assert.That(game.HasCheckpoint,Is.False);
            foreach(float angle in new[]{125f,100f,75f,50f,25f})
                yield return WalkTo(Floor.transform.position+new Vector3(Mathf.Sin(angle*Mathf.Deg2Rad)*4.55f,.05f,Mathf.Cos(angle*Mathf.Deg2Rad)*4.55f));
            yield return WalkTo(Floor.Sanctuary.ApproachPoint.position+Vector3.up*.05f);
            Assert.That(Floor.Sanctuary.GetPrimaryHoldDuration(game.Player),Is.Zero,"Placing is a single press.");
            yield return Use(Floor.Sanctuary);
            yield return new WaitForSecondsRealtime(7);
            Assert.That(Floor.Sanctuary.IsRestored,Is.True);
            Assert.That(game.HasCheckpoint,Is.True,"Restoring sets the checkpoint.");
            // Resting at the restored sanctuary sets it again, even at full HP, with a notice.
            Assert.That(game.Vitality,Is.EqualTo(game.Rules.maximumVitality));
            Assert.That(Floor.Sanctuary.GetPrimaryPrompt(game.Player),Is.EqualTo("Recover HP & Set Checkpoint"));
            game.Interface.ClearNotifications();
            yield return Use(Floor.Sanctuary);
            for(float t=0;t<4 && !game.Interface.GetComponentsInChildren<TMP_Text>().Any(x=>x.name=="Notice title" && x.text.StartsWith("Checkpoint set"));t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(x=>x.name=="Notice title" && x.text.StartsWith("Checkpoint set")),Is.True,"Confirmation notice.");
            game.Interface.Pause();yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Checkpoint").interactable,Is.True);
            game.Interface.Close();yield return null;
        }

        /// <summary>zero HP with no checkpoint ends the run: Game Over, no save to continue.</summary>
        [UnityTest,Timeout(60000)] public IEnumerator Checkpoint_ZeroHpWithoutCheckpointIsGameOver()
        {
            game.Interface.StopGuide();
            Assert.That(game.SaveProgress(),Is.True);Assert.That(SaveGame.HasFile,Is.True);
            typeof(GameSession).GetProperty("Vitality").GetSetMethod(true).Invoke(game,new object[]{5});
            Stage(game.Tower.GetArrivalPoint(1).position+Vector3.up*.05f);yield return null;
            game.RequestTravel(game.Rules.Floor(1).destinations[0]);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("confirm"));
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Consequence" && t.text.Contains("end permanently")),Is.True);
            Click("Confirm");
            for(float t=0;t<6 && game.Interface.CurrentScreen!="gameover";t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("gameover"));
            Assert.That(game.PermanentlyDead,Is.True);Assert.That(game.HasStarted,Is.False);
            Assert.That(game.RemainingLives,Is.EqualTo(2),"Even a first fall without a checkpoint consumes one life.");
            Assert.That(SaveGame.HasFile,Is.False,"Continue cannot revive the run.");
            var buttons=game.Interface.GetComponentsInChildren<Button>().Select(b=>b.name).ToArray();
            Assert.That(buttons,Does.Contain("Game over new game"));Assert.That(buttons,Does.Contain("Game over main menu"));
            Assert.That(buttons.Length,Is.EqualTo(2),"Only New Game and Main Menu.");
            game.RestoreCheckpointForTesting();yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("gameover"),"Nothing revives it.");
            Capture("GameOver",1280,720);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Checkpoint_FirstAndSecondDeathsConsumeLivesAndRecoverWithFullHp()
        {
            game.Interface.StopGuide();
            game.SetCheckpointForTesting();
            for (int death = 1; death <= 2; death++)
            {
                yield return DepleteAtCurrentCheckpoint();
                Assert.That(game.RemainingLives, Is.EqualTo(3 - death));
                Assert.That(game.HasStarted, Is.True);
                Assert.That(game.PermanentlyDead, Is.False);
                Assert.That(game.Vitality, Is.EqualTo(game.Rules.maximumVitality));
                Assert.That(SaveGame.Read(out string error).remainingLives, Is.EqualTo(3 - death), error);
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Checkpoint_ThirdDeathShowsGameOverAndExactMessage()
        {
            game.Interface.StopGuide();
            game.SetCheckpointForTesting();
            yield return DepleteAtCurrentCheckpoint();
            yield return DepleteAtCurrentCheckpoint();
            Assert.That(game.RemainingLives, Is.EqualTo(1));
            yield return DepleteAtCurrentCheckpoint();
            Assert.That(game.Interface.CurrentScreen, Is.EqualTo("gameover"));
            Assert.That(game.RemainingLives, Is.Zero);
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t =>
                t.name == "Game over body" && t.text == "You have died three times. Your journey ends here."), Is.True);
            Assert.That(SaveGame.HasFile, Is.False);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Checkpoint_ManualRestartConsumesLifeAndSaveContinuePreserveIt()
        {
            game.Interface.StopGuide();
            game.SetCheckpointForTesting();
            var title = game.Interface.GetComponentsInChildren<RectTransform>().First(r => r.name == "Vitality title");
            var amount = game.Interface.GetComponentsInChildren<RectTransform>().First(r => r.name == "Vitality amount");
            var originalHearts = game.Interface.GetComponentsInChildren<RectTransform>()
                .Where(r => r.name.StartsWith("Life heart ")).OrderBy(r => r.name)
                .ToArray();
            Assert.That(originalHearts.Length, Is.EqualTo(3));
            Assert.That(originalHearts.All(r => r.sizeDelta == new Vector2(30, 30)), Is.True);
            Capture("LifeHearts_Full",1280,720);
            float titleRight = title.anchoredPosition.x + title.rect.width;
            float valueLeft = amount.anchoredPosition.x;
            float[] heartGaps = new float[originalHearts.Length + 1];
            heartGaps[0] = originalHearts[0].anchoredPosition.x - titleRight;
            for (int i = 1; i < originalHearts.Length; i++)
                heartGaps[i] = originalHearts[i].anchoredPosition.x -
                    (originalHearts[i - 1].anchoredPosition.x + originalHearts[i - 1].rect.width);
            heartGaps[heartGaps.Length - 1] = valueLeft -
                (originalHearts[originalHearts.Length - 1].anchoredPosition.x + originalHearts[originalHearts.Length - 1].rect.width);
            foreach (float gap in heartGaps) Assert.That(gap, Is.EqualTo(heartGaps[0]).Within(.01f));
            float textCenterY = -title.anchoredPosition.y + title.rect.height / 2;
            foreach (RectTransform heart in originalHearts)
                Assert.That(-heart.anchoredPosition.y + heart.rect.height / 2, Is.EqualTo(textCenterY).Within(.01f));
            Assert.That(originalHearts.All(r => r.Find("heartFilled icon").gameObject.activeSelf), Is.True);
            string[] originalPositions = originalHearts.Select(r => r.anchoredPosition.ToString()).ToArray();

            game.Interface.Pause(); yield return null; Click("Checkpoint");
            var warning = game.Interface.GetComponentsInChildren<TMP_Text>().First(t => t.name == "Consequence");
            Assert.That(warning.text, Does.Contain("consumes one life").And.Contain("2 will remain"));
            Click("Confirm");
            Assert.That(game.RemainingLives, Is.EqualTo(2));
            Assert.That(game.Vitality, Is.EqualTo(game.Rules.maximumVitality));
            var hearts = game.Interface.GetComponentsInChildren<RectTransform>()
                .Where(r => r.name.StartsWith("Life heart ")).OrderBy(r => r.name).ToArray();
            Assert.That(hearts.Select(r => r.anchoredPosition.ToString()), Is.EqualTo(originalPositions));
            Assert.That(hearts.Count(r => r.Find("heartFilled icon").gameObject.activeSelf), Is.EqualTo(2));
            Assert.That(hearts[2].Find("heart icon").gameObject.activeSelf, Is.True, "The rightmost lost life is outlined.");
            Capture("LifeHearts_OneUsed",1280,720);

            game.Interface.Pause(); yield return null; Click("Save and exit"); yield return null; Click("Confirm"); yield return null;
            Assert.That(game.Interface.CurrentScreen, Is.EqualTo("main"));
            Assert.That(SaveGame.Read(out string error).remainingLives, Is.EqualTo(2), error);
            typeof(GameSession).GetProperty("RemainingLives").GetSetMethod(true).Invoke(game, new object[] { 1 });
            Click("Continue"); yield return null;
            Assert.That(game.RemainingLives, Is.EqualTo(2), "Continue restores lives independently of the checkpoint snapshot.");
            Assert.That(game.Vitality, Is.EqualTo(game.Rules.maximumVitality));

            game.Interface.Pause(); yield return null; Click("Checkpoint"); Click("Confirm"); yield return null;
            Assert.That(game.RemainingLives, Is.EqualTo(1));
            game.Interface.Pause(); yield return null; Click("Checkpoint");
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().First(t => t.name == "Consequence").text,
                Does.Contain("last life").And.Contain("end the run permanently"));
            Click("Confirm");
            Assert.That(game.RemainingLives, Is.Zero);
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t =>
                t.name == "Game over body" && t.text == "Your lives were exhausted through checkpoint restarts. Your journey ends here."), Is.True);
        }

        [UnityTest] public IEnumerator GuidedThrow_UpwardGemPresenceHasNeutralMarkerWithoutCollectingOrNamingIt()
        {
            yield return Ride(16);
            yield return Ride(4);
            yield return Ride(2);
            Stage(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            Aim(Floor.ElixirStand.GetComponent<Collider>().bounds.center);
            yield return null;yield return Press(Key.F,.1f);
            var target=game.Tower.GetFloor(1).WisdomArea;
            Stage(Floor.transform.position+new Vector3(Mathf.Sin(135*Mathf.Deg2Rad)*3.3f,.05f,Mathf.Cos(135*Mathf.Deg2Rad)*3.3f));
            Aim(target.CenterPoint);yield return null;yield return null;
            Assert.That(game.Player.ElixirTargeting.CurrentTarget,Is.SameAs(target));
            int before=game.Vitality;
            MouseButtons(true);yield return new WaitForSecondsRealtime(.7f);MouseButtons(false);
            yield return new WaitForSecondsRealtime(1.4f);
            Assert.That(game.Knowledge.Value("g:1"),Is.True);
            Assert.That(game.Knowledge.KnownGem(1),Is.Null);
            Assert.That(game.Knowledge.Identity(1),Is.EqualTo(KnowledgeState.Unknown));
            Assert.That(game.Tower.GetFloor(1).Chest.IsOpen,Is.False);
            Assert.That(game.Tower.GetFloor(1).Sanctuary.IsRestored,Is.False);
            Assert.That(game.Tower.GetFloor(1).SectorGates.IsOpen,Is.False);
            Assert.That(game.Vitality,Is.EqualTo(before));
            var marker=Object.FindFirstObjectByType<RevealResultMarker>();
            Assert.That(marker,Is.Not.Null);
            Assert.That(marker.GetComponentsInChildren<TMP_Text>().All(t=>!t.text.Contains("Amber")),Is.True);
            Capture("ThrowUpwardSanctuaryFound",1280,720);
        }

        [UnityTest] public IEnumerator InferredRemoteIdentity_ChangesAppearanceWithoutPhysicalProgressOrUnreadClues()
        {
            game.Knowledge.Read(1,game.Rules.Floor(1).claims);
            game.Knowledge.Observe("g:2",false,"Test: physically observed absence.");
            Assert.That(game.Knowledge.Identity(1),Is.EqualTo(KnowledgeState.ConfirmedNight));
            Assert.That(game.Knowledge.Value("e:16:4"),Is.True);
            game.Knowledge.Read(4,new[]{new InscriptionClaim{fact="i:17",polarity=true,text="Floor 17 tells the truth."}});
            game.Knowledge.Observe("i:4",true,"Test: direct drink evidence.");
            TowerFloor remote=game.Tower.GetFloor(17);
            Assert.That(remote.KnowledgeView.CurrentState,Is.EqualTo(KnowledgeState.ConfirmedLight));
            Assert.That(remote.WisdomArea.IsRevealed,Is.False);
            Assert.That(remote.Chest.IsOpen,Is.False);
            Assert.That(game.Knowledge.Visited.Contains(17),Is.False);
            Assert.That(game.Knowledge.Inscriptions.ContainsKey(17),Is.False);
            // An unread tablet shows only faint glyphs, never its statements.
            foreach(var claim in game.Rules.Floor(17).claims) Assert.That(remote.InscriptionTablet.Inscription.text,Does.Not.Contain(claim.text));
            Assert.That(remote.ElixirStand.GetDisplayName(game.Player).Contains("Restorative"),Is.True);
            game.RestoreCheckpointForTesting();
            Assert.That(remote.KnowledgeView.CurrentState,Is.EqualTo(KnowledgeState.ConfirmedLight));
            Assert.That(remote.WisdomArea.IsRevealed,Is.False);
            yield return null;
        }

        [UnityTest,Timeout(180000)] public IEnumerator Checkpoint_RestoresHeldElixirSanctuaryAndWorld_WhileKeepingEvidenceAndNotes()
        {
            yield return RestoreHere();
            Stage(new Vector3(0,.05f,-5.35f));
            Aim(Floor.ElixirStand.GetComponent<Collider>().bounds.center);
            yield return null; yield return Press(Key.F,.1f);
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.True);
            Stage(Floor.Sanctuary.ApproachPoint.position+Vector3.up*.05f);
            yield return Use(Floor.Sanctuary);
            game.Knowledge.Notes[1]="The sanctuary is a safe return point.";
            Aim(game.Player.transform.position+new Vector3(5,1.62f,0));
            yield return null; yield return null;
            yield return Press(Key.E,2.5f);
            Assert.That(game.Vitality,Is.EqualTo(70));
            Assert.That(Floor.ElixirStand.IsConsumed,Is.True);
            game.Interface.Pause(); Click("Checkpoint"); Click("Confirm");
            yield return null; yield return null;
            Assert.That(game.Vitality,Is.EqualTo(100));
            Assert.That(game.RestoredCount,Is.EqualTo(1));
            Assert.That(Floor.Chest.Contents.IsCollected,Is.True);
            Assert.That(Floor.SectorGates.IsOpen,Is.True);
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.True,"Held-object snapshot restored.");
            Assert.That(Floor.ElixirStand.IsConsumed,Is.False);
            Assert.That(game.Knowledge.Value("i:1"),Is.False);
            Assert.That(game.Knowledge.Notes[1],Is.EqualTo("The sanctuary is a safe return point."));
            Assert.That(Floor.KnowledgeView.CurrentState,Is.EqualTo(KnowledgeState.ConfirmedNight));
            Aim(game.Player.transform.position+new Vector3(5,1.62f,0));
            yield return null; yield return null;
            yield return Press(Key.E,2.5f);
            Assert.That(game.Vitality,Is.EqualTo(70));
            yield return Use(Floor.Sanctuary);
            yield return new WaitForSecondsRealtime(.2f);
            var feedback=game.Interface.GetComponent<VitalityFeedback>();
            Assert.That(feedback.LastChange.Kind,Is.EqualTo(VitalityChangeKind.Sanctuary));
            Assert.That(feedback.LastChange.Amount,Is.EqualTo(30));
            Assert.That(feedback.EventCount,Is.EqualTo(6),"One feedback event for each committed change or recovery.");
            Capture("SanctuaryRecoveryFeedback",1280,720);
        }

        [UnityTest] public IEnumerator VitalityFeedback_AnimatesTravelCappedHealingPoisonAndPersistentLowWarning()
        {
            Assert.That(game.RequestTravel(16),Is.True);
            var bar=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Vitality fill");
            yield return new WaitForSecondsRealtime(.2f);
            Assert.That(bar.rectTransform.sizeDelta.x,Is.EqualTo(356).Within(.5f),"Nothing is deducted at departure.");
            while(!game.Interface.TravelSicknessActive) { Assert.That(bar.rectTransform.sizeDelta.x,Is.EqualTo(356).Within(.5f));yield return null; }
            yield return new WaitForSeconds(.3f);
            Assert.That(bar.rectTransform.sizeDelta.x,Is.GreaterThan(356*.8f).And.LessThan(356),"Travel bar interpolates instead of jumping.");
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Vitality change").text,Does.StartWith("−20"));
            Capture("TravelVitalityFeedback",1280,720);
            while(game.Travelling) yield return null;
            yield return new WaitForSecondsRealtime(1.2f);
            Stage(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            float edgePeak=0;bool sampling=true;
            IEnumerator SampleEdges(){while(sampling){edgePeak=Mathf.Max(edgePeak,game.Player.Fader.EdgeOpacity);yield return null;}}
            game.Interface.StartCoroutine(SampleEdges()); // the drink commits mid-hold, so watch from the start
            yield return DrinkHere();
            yield return new WaitForSecondsRealtime(1.25f);sampling=false;
            var feedback=game.Interface.GetComponent<VitalityFeedback>();
            Assert.That(feedback.LastChange.Kind,Is.EqualTo(VitalityChangeKind.Restorative));
            Assert.That(feedback.LastChange.Amount,Is.EqualTo(20),"Capped healing reports actual recovered amount.");
            Assert.That(edgePeak,Is.GreaterThan(0),"Restorative edge glow pulsed.");
            Capture("RestorativeVitalityFeedback",1280,720);
            Stage(game.Tower.GetArrivalPoint(16).position);
            yield return Ride(4); yield return Ride(2); yield return Ride(18);
            Assert.That(game.Vitality,Is.EqualTo(40));
            Stage(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            edgePeak=0;sampling=true;game.Interface.StartCoroutine(SampleEdges());
            yield return DrinkHere();
            yield return new WaitForSecondsRealtime(1.25f);sampling=false;
            Assert.That(game.Vitality,Is.EqualTo(10));
            Assert.That(feedback.LastChange.Kind,Is.EqualTo(VitalityChangeKind.Poison));
            Assert.That(feedback.LastChange.Amount,Is.EqualTo(-30));
            Assert.That(edgePeak,Is.GreaterThan(0),"Poison edge glow pulsed.");
            Assert.That(game.Player.Fader.EdgeColor.r,Is.GreaterThan(game.Player.Fader.EdgeColor.g));
            // no checkpoint yet, so the warnings say the journey would end.
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Travel unavailable warning" && t.text.Contains("No checkpoint")),Is.True);
            Assert.That(game.TravelDepletes,Is.True,"Low HP: the next ride would deplete HP...");
            Assert.That(feedback.EventCount,Is.EqualTo(6));
            Capture("PoisonLowVitalityFeedback",1280,720);
            // ...but travel is still offered: a confirmation first; Cancel changes nothing.
            int floorBefore=game.CurrentFloor;
            Stage(game.Tower.GetArrivalPoint(game.CurrentFloor).position+Vector3.up*.05f);yield return null;
            game.RequestTravel(game.Rules.Floor(game.CurrentFloor).destinations[0]);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("confirm"));
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="Insufficient HP"),Is.True);
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Consequence" && t.text.Contains("end permanently")),Is.True,"No-checkpoint warning.");
            Click("Cancel");
            Assert.That(game.Vitality,Is.EqualTo(10));Assert.That(game.CurrentFloor,Is.EqualTo(floorBefore));Assert.That(game.Travelling,Is.False);
            game.SetCheckpointForTesting();yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Travel unavailable warning" && t.text.Contains("returns you to your checkpoint")),Is.True);
            // Proceed Anyway: the cost is taken, then the existing checkpoint recovery restores full HP (no journey).
            int restored=game.RestoredCount;
            game.RequestTravel(game.Rules.Floor(game.CurrentFloor).destinations[0]);
            Click("Confirm");
            Assert.That(game.Travelling,Is.False,"No elevator journey plays.");
            for(float t=0;t<6 && (game.Recovering || game.Vitality<game.Rules.maximumVitality);t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Vitality,Is.EqualTo(game.Rules.maximumVitality));
            Assert.That(game.RestoredCount,Is.EqualTo(restored),"Restored sanctuaries are kept.");
        }

        [UnityTest] public IEnumerator PauseJournalSettingsAndConfirmation_OwnInput_AndActuallyApplySettings()
        {
            yield return Press(Key.E,.1f);
            yield return Press(Key.E,.1f);
            yield return Press(Key.E,.1f);
            yield return Press(Key.E,.1f);
            yield return Press(Key.J,.1f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("journal"));
            Assert.That(Time.timeScale,Is.EqualTo(0));
            Assert.That(game.Player.Controller.ControlsEnabled,Is.False);
            Assert.That(game.Player.Hold.IsHolding,Is.False);
            yield return Press(Key.E,1.3f);
            Assert.That(Floor.Chest.IsOpen,Is.False);
            game.Interface.Pause(); Click("Settings");
            GameSettings settings=game.Interface.GetComponent<GameSettings>();
            float master=settings.Master,sensitivity=settings.Sensitivity,brightness=settings.Brightness;
            float music=settings.Music,ambience=settings.Ambience,effects=settings.Effects;
            game.Interface.GetComponentsInChildren<Slider>().First(s=>s.name=="Master volume slider").value=.31f;
            game.Interface.GetComponentsInChildren<Slider>().First(s=>s.name=="Mouse sensitivity slider").value=.19f;
            game.Interface.GetComponentsInChildren<Slider>().First(s=>s.name=="Brightness slider").value=.55f;
            game.Interface.GetComponentsInChildren<Slider>().First(s=>s.name=="Music slider").value=.23f;
            game.Interface.GetComponentsInChildren<Slider>().First(s=>s.name=="Ambience slider").value=.17f;
            game.Interface.GetComponentsInChildren<Slider>().First(s=>s.name=="Sound effects slider").value=.29f;
            Assert.That(AudioListener.volume,Is.EqualTo(.31f).Within(.001));
            Assert.That(game.Player.Controller.MouseSensitivity,Is.EqualTo(.19f).Within(.001));
            Assert.That(AudioRouting.IsRoutedTo(game.Tower.FinalChamber.AscentDirector.GetComponent<AudioSource>(), AudioBus.Music), Is.True);
            var drone = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).First(s => s.clip != null && s.clip.name == "amb_tower_drone");
            Assert.That(AudioRouting.IsRoutedTo(drone, AudioBus.Ambience), Is.True);
            Assert.That(drone.volume, Is.EqualTo(.35f).Within(.001));
            Assert.That(AudioRouting.IsRoutedTo(game.Interface.GetComponent<AudioSource>(), AudioBus.Effects), Is.True);
            AssertMixerGain("MusicVolume", .23f);
            AssertMixerGain("AmbienceVolume", .17f);
            AssertMixerGain("EffectsVolume", .29f);
            // A local fade must survive both a settings change and the former periodic refresh interval.
            drone.volume = .12f;
            settings.Set("ambience", .18f);
            yield return new WaitForSecondsRealtime(.65f);
            Assert.That(drone.volume, Is.EqualTo(.12f).Within(.001));
            AssertMixerGain("AmbienceVolume", .18f);
            drone.volume = .35f;
            settings.Load(); Assert.That(settings.Brightness,Is.EqualTo(.55f).Within(.001));
            settings.Set("master",master); settings.Set("sensitivity",sensitivity); settings.Set("brightness",brightness);
            settings.Set("music",music);settings.Set("ambience",ambience);settings.Set("effects",effects);
            Click("Back"); game.SetCheckpointForTesting(); game.Interface.Pause(); yield return null; Click("Checkpoint");
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("confirm"));
            Click("Cancel"); Assert.That(game.Interface.CurrentScreen,Is.EqualTo("pause"));
            Click("Resume"); yield return null; yield return null; yield return null;
            Assert.That(Time.timeScale,Is.EqualTo(1));
            Assert.That(game.Player.Controller.ControlsEnabled,Is.True);
        }

        private static void AssertMixerGain(string parameter, float expectedLinearGain)
        {
            Assert.That(AudioRouting.Mixer, Is.Not.Null);
            Assert.That(AudioRouting.Mixer.GetFloat(parameter, out float actual), Is.True);
            Assert.That(actual, Is.EqualTo(AudioRouting.ToDecibels(expectedLinearGain)).Within(.01f));
        }

        private IEnumerator DrinkHere()
        {
            Aim(Floor.ElixirStand.GetComponent<Collider>().bounds.center);
            yield return null;yield return null;
            yield return Press(Key.F,.1f);
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.True);
            yield return Press(Key.E,game.Player.ElixirTargeting.DrinkHoldDuration+Floor.ElixirStand.DrinkDuration+.25f);
        }

        [UnityTest] public IEnumerator Palette_CoolOverlayCompactGemsAndAllJournalTabs()
        {
            Assert.That(game.Interface.GetComponent<Canvas>().renderMode,Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            var backing=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Vitality backing");
            Assert.That(backing.color,Is.EqualTo(InterfaceElements.Surface));
            Capture("FinalPassCoolHUD",1280,720);
            game.Knowledge.Observe("g:1",true,"Targeted compact gemstone-location header.");
            for(int tab=0;tab<5;tab++)
            {
                game.Interface.Journal(tab);yield return null;
                var dim=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Veil backdrop");
                Assert.That(dim.color.a,Is.GreaterThan(.98f));
                Capture("FinalPassCoolJournal"+tab,1280,720);Capture("FinalPassCoolJournal"+tab,960,540);
                if(tab==1)
                {
                    var rows=game.Interface.GetComponentsInChildren<Image>().Where(i=>i.name.StartsWith("Gemstone ")).ToArray();
                    Assert.That(rows.Length,Is.EqualTo(6));
                    Assert.That(rows.All(i=>-i.rectTransform.anchoredPosition.y+i.rectTransform.rect.height<690),Is.True,"All six gemstones fit with the unresolved-location header.");
                }
            }
            game.Interface.Teach("elixir");game.Interface.TutorialLog();yield return null;
            Capture("FinalPassCoolTutorialLog",1280,720);
            game.Interface.MainMenu();yield return null;Capture("FinalPassCoolMainMenu",1280,720);
            game.Interface.Close();yield return null;yield return null;yield return null;
            game.Interface.Pause();yield return null;Capture("FinalPassCoolPause",1280,720);
            game.Interface.Settings("pause");yield return null;Capture("FinalPassCoolSettings",1280,720);
        }

        /// <summary>[HOLD X] Skip Cutscene appears once the cinematic has faded in; a 1 s hold fades to black and starts the ending.</summary>
        [UnityTest,Timeout(90000)] public IEnumerator Outro_HoldXSkipsTheCutsceneToTheEnding()
        {
            game.Interface.ClearNotifications();
            foreach(var f in game.Tower.Floors) if(f.Sanctuary!=null) f.Sanctuary.RestoreInstant();
            typeof(GameSession).GetProperty("CurrentFloor").SetValue(game,21);
            var activator=game.Tower.FinalChamber.GetComponentInChildren<AscensionActivator>();
            var director=game.Tower.FinalChamber.AscentDirector;
            activator.Activate(game.Player);
            for(float t=0;activator.FadeOpacity<1f && t<2f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.CutsceneSkipRect,Is.Null,"Not during the fade into the cutscene.");
            for(float t=0;director.state!=UnityEngine.Playables.PlayState.Playing && t<4f;t+=Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(GameInterface.CutsceneSkipAppear+.2f);
            var skip=game.Interface.CutsceneSkipRect;
            Assert.That(skip,Is.Not.Null);Assert.That(skip.GetComponent<CanvasGroup>().alpha,Is.EqualTo(1f).Within(.01f),"Faded in.");
            var labels=skip.GetComponentsInChildren<TMP_Text>().Select(t=>System.Text.RegularExpressions.Regex.Replace(t.text,"<[^>]*>","")).ToArray();
            Assert.That(labels,Does.Contain("HOLDX"));Assert.That(labels,Does.Contain("Skip Cutscene"));
            Assert.That(skip.anchoredPosition.x+skip.sizeDelta.x,Is.EqualTo(1920-GameInterface.CutsceneSkipMargin).Within(.5f),"Bottom right.");
            Assert.That(-skip.anchoredPosition.y+skip.sizeDelta.y,Is.EqualTo(1080-GameInterface.CutsceneSkipMargin).Within(.5f));
            Capture("CutsceneSkip",1280,720);
            // A short hold fills part way and drains; it never skips.
            Keys(Key.X);yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.Interface.CutsceneSkipProgress,Is.InRange(.35f,.7f),"One-second hold.");
            Keys();yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.Interface.CutsceneSkipProgress,Is.Zero);Assert.That(game.Cinematic,Is.True);
            Keys(Key.X);yield return new WaitForSecondsRealtime(1.15f);Keys();
            Assert.That(game.Interface.CutsceneSkipping,Is.True,"Fading to black.");
            for(float t=0;t<3 && game.Interface.CurrentScreen!="ending";t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("ending"),"The ending narrative is not skipped.");
            Assert.That(game.Cinematic,Is.False);
            Assert.That(director.state,Is.Not.EqualTo(UnityEngine.Playables.PlayState.Playing),"The Timeline stopped.");
            Assert.That(game.Tower.FinalChamber.Heart.Active,Is.False,"The Heart's effects stopped.");
            Assert.That(game.Tower.FinalChamber.Heart.DebrisParticles,Is.Zero,"No particles left.");
            var audio=director.GetComponent<AudioSource>();Assert.That(audio==null || !audio.isPlaying,Is.True);
            yield return new WaitForSecondsRealtime(.7f);
            Assert.That(game.Interface.CutsceneSkipRect,Is.Null);Assert.That(game.Interface.CutsceneSkipping,Is.False);
            Capture("CutsceneSkippedEnding",1280,720);
            yield return Press(Key.E,.1f);yield return null;
            Assert.That(game.Interface.EndingRevealComplete,Is.True,"The ending narrative plays normally.");
        }

        /// <summary>The outro reached the real way (platform activation, then the ascent Timeline), driven only by E.</summary>
        [UnityTest,Timeout(90000)] public IEnumerator Outro_AfterRealAscentEProgressesEveryPage()
        {
            game.Interface.ClearNotifications();
            foreach(var f in game.Tower.Floors) if(f.Sanctuary!=null) f.Sanctuary.RestoreInstant();
            typeof(GameSession).GetProperty("CurrentFloor").SetValue(game,21);
            var activator=game.Tower.FinalChamber.GetComponentInChildren<AscensionActivator>();
            activator.Activate(game.Player);
            Assert.That(game.Cinematic,Is.True);
            var director=game.Tower.FinalChamber.AscentDirector;
            // the cutscene starts after a brief fade to black.
            // the cut to the cinematic camera happens under full black, before the fade-out begins.
            for(float t=0;activator.FadeOpacity<1f && t<2f;t+=Time.unscaledDeltaTime) yield return null;
            yield return null;yield return null;
            Assert.That(activator.FadeOpacity,Is.EqualTo(1f).Within(.001f),"Still fully black.");
            Assert.That(activator.CutscenePrepared,Is.True,"Prepared during the black hold.");
            var cinematicCamera=Object.FindObjectsByType<Camera>(FindObjectsInactive.Include,FindObjectsSortMode.None).First(c=>c.name.Contains("Cinematic"));
            Assert.That(cinematicCamera.gameObject.activeInHierarchy,Is.True,"The camera switch is concealed by black.");
            Assert.That(director.state,Is.Not.EqualTo(UnityEngine.Playables.PlayState.Playing),"Nothing plays unseen.");
            double prepared=director.time;Assert.That(prepared,Is.LessThan(.1));
            for(float t=0;activator.FadeOpacity>=.999f && t<2f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(activator.FadeTransitionActive,Is.True);
            Assert.That(cinematicCamera.gameObject.activeInHierarchy,Is.True,"The fade-out reveals the prepared cutscene view.");
            Assert.That(director.time,Is.EqualTo(prepared).Within(.001),"The opening frame holds until the fade-out ends.");
            yield return new WaitForSecondsRealtime(.1f);
            Assert.That(game.Player.GetComponentInChildren<CanvasGroup>()!=null,Is.True);
            for(float t=0;director.state!=UnityEngine.Playables.PlayState.Playing && t<3f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(director.state,Is.EqualTo(UnityEngine.Playables.PlayState.Playing),"The Timeline plays once the screen is black.");
            yield return new WaitForSecondsRealtime(.3f);
#if UNITY_EDITOR
            var cinema=game.Tower.FinalChamber.GetComponentsInChildren<Camera>(true).First(c=>c.name=="CinematicCamera");
            var listeners=Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            var enabledListeners=listeners.Where(x=>x.enabled).ToArray();foreach(var listener in listeners)listener.enabled=false;
            var recordingHost=new GameObject("Persistent transition recorder");recordingHost.transform.position=cinema.transform.position;
            var persistent=recordingHost.AddComponent<AudioListener>();
            var transitionAV=recordingHost.AddComponent<CinematicPlaybackRecorder>();transitionAV.Begin(cinema,"Logs/FinalQueued/NarrativeTransition.mp4",true);
#endif
            try
            {
                var heart=game.Tower.FinalChamber.Heart;
                int silentFrames=0;
                var hums=game.Tower.FinalChamber.GetComponentsInChildren<AudioSource>(true).Where(a=>a.name.StartsWith("Heart rotation ")).ToArray();
                Assert.That(hums.Length,Is.EqualTo(2));
                var timeline=(UnityEngine.Timeline.TimelineAsset)director.playableAsset;
                Assert.That(timeline.GetOutputTracks().SelectMany(track=>track.GetClips()).Any(clip=>clip.asset is UnityEngine.Timeline.AudioPlayableAsset audio && audio.clip!=null && audio.clip.name=="sfx_ascent_swell"),Is.False,"No independent legacy swell may outlive the hum envelope.");
                for(float t=0;t<40 && game.Interface.CurrentScreen!="ending";t+=Time.unscaledDeltaTime)
                {
                    if(director.time>heart.HumFadeEnd+.1f)
                    {
                        Assert.That(hums.All(a=>a.mute && !a.isPlaying),Is.True,"The completed hum stays stopped, including its resonance.");silentFrames++;
                    }
                    yield return null;
                }
                Assert.That(silentFrames,Is.GreaterThan(0),"Observed terminal silence before transition.");
                Assert.That(game.Interface.CurrentScreen,Is.EqualTo("ending"));
                Assert.That(game.Interface.EndingTransitionActive,Is.True,"Narrative prepared under white, animation deferred.");
                float previousAlpha=game.Interface.CutsceneSkipAlpha;bool intermediate=false;
                for(float elapsed=0;elapsed<.55f;elapsed+=Time.unscaledDeltaTime)
                {
                    float alpha=game.Interface.CutsceneSkipAlpha;
                    Assert.That(alpha,Is.LessThanOrEqualTo(previousAlpha+.001f),"Retired skip indicator never reappears.");
                    if(alpha>0 && alpha<.95f)intermediate=true;
                    if(game.Interface.CutsceneSkipRect!=null)Assert.That(game.Interface.CutsceneSkipRect.GetComponent<CanvasGroup>().interactable,Is.False);
                    previousAlpha=alpha;yield return null;
                }
                Assert.That(intermediate,Is.True,"Whole skip card fades through intermediate opacity.");
                Assert.That(game.Interface.CutsceneSkipRect,Is.Null);
                Canvas.ForceUpdateCanvases();
                var coverRect=GameObject.Find("White transition").GetComponent<RectTransform>();
                var coverRoot=(RectTransform)coverRect.GetComponentInParent<Canvas>().rootCanvas.transform;
                Assert.That(coverRect.rect.width,Is.GreaterThanOrEqualTo(coverRoot.rect.width));
                Assert.That(coverRect.rect.height,Is.GreaterThanOrEqualTo(coverRoot.rect.height));
                double fullWhite=game.Tower.FinalChamber.Heart.FullWhiteDsp;
                Assert.That(game.Interface.EndingPreparedDsp-fullWhite,Is.InRange(0,1.9));
                var numbers=game.Interface.GetComponentsInChildren<TMP_Text>().Where(x=>x.name.StartsWith("Nightmare number ")).ToArray();
                for(float t=0;t<3 && game.Interface.EndingTransitionActive;t+=Time.unscaledDeltaTime)
                {
                    Assert.That(numbers.All(n=>n.color.a<.001f),Is.True,"Numbers must remain hidden throughout the white fade.");
                    yield return null;
                }
                Assert.That(game.Interface.EndingTransitionActive,Is.False);
                Assert.That(game.Interface.EndingPreparedDsp,Is.LessThanOrEqualTo(game.Interface.EndingFadeStartedDsp));
                Assert.That(game.Interface.EndingFadeStartedDsp-fullWhite,Is.InRange(1.98,2.25));
                Assert.That(game.Interface.EndingFadeFinishedDsp-game.Interface.EndingFadeStartedDsp,Is.InRange(.99,1.15));
                Assert.That(game.Interface.EndingAnimationStartedDsp,Is.GreaterThanOrEqualTo(game.Interface.EndingFadeFinishedDsp));
                Assert.That(game.Tower.FinalChamber.Heart.Active,Is.False);
                Assert.That(game.Tower.FinalChamber.GetComponentsInChildren<AudioSource>(true)
                    .Where(x=>x.name.StartsWith("Heart ")||x.name.StartsWith("Recorded rock ")).All(x=>!x.isPlaying),Is.True);
                yield return new WaitForSecondsRealtime(1.1f);
                Assert.That(numbers.Any(n=>n.color.a>.01f),Is.True,"Opening numbers animate after the cover is gone.");
                Capture("FinalNarrativeAfterWhite",1280,720);
            }
            finally
            {
#if UNITY_EDITOR
                transitionAV.Finish();persistent.enabled=false;Object.Destroy(recordingHost);
                foreach(var listener in enabledListeners)if(listener!=null)listener.enabled=true;
#endif
            }
            Assert.That(game.Interface.EndingRevealComplete,Is.False);
            yield return Press(Key.E,.1f);yield return null;
            Assert.That(game.Interface.EndingRevealComplete,Is.True,"E completes the reveal.");
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(0),"...without advancing.");
            // A press during the 0.3 s fade between passages (impatient players) must not stall the outro.
            yield return Press(Key.E,.05f);yield return Press(Key.E,.05f);yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(1),"A separate E advances; a press mid-fade is ignored.");
            Assert.That(game.Interface.EndingRevealComplete,Is.False,"The new passage plays its reveal.");
            yield return Press(Key.E,.1f);yield return null;
            Assert.That(game.Interface.EndingRevealComplete,Is.True);
            yield return Press(Key.E,.1f);yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(2));
            yield return Press(Key.E,.1f);yield return null;yield return null;yield return null;
            Assert.That(game.Interface.EndingRevealComplete,Is.True);
            Assert.That(game.Interface.GetComponentsInChildren<Button>().Any(b=>b.name=="Main menu"),Is.True,"Final page reaches the ending controls.");
        }

        [UnityTest] public IEnumerator Revelation_NightmaresSentenceFadesInWhole()
        {
            game.Interface.Ending();yield return new WaitForSecondsRealtime(.15f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("ending"));
            // the closing Nightmares sentence fades in whole (every glyph at the same opacity mid-fade).
            var passageGroup=game.Interface.GetComponentsInChildren<CanvasGroup>(true).First(g=>g.name=="Ending passage group");
            for(float t=0;t<14 && passageGroup.alpha<.3f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(passageGroup.alpha,Is.InRange(.3f,.95f),"Caught mid-fade.");
            var closing=passageGroup.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Ending passage");
            var info=closing.textInfo;
            var alphas=info.characterInfo.Take(info.characterCount).Where(c=>c.isVisible)
                .Select(c=>info.meshInfo[c.materialReferenceIndex].colors32[c.vertexIndex].a).Distinct().ToArray();
            Assert.That(alphas.Length,Is.EqualTo(1),"No word-by-word or letter-by-letter reveal.");
            Capture("FinalPassEndingNightmaresSentence",1280,720);
        }

        [UnityTest] public IEnumerator Revelation_ExactSymbolsSequentialFadesAndFinalControls()
        {
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Alphabet key"),Is.False);
            int facts=game.Knowledge.Facts.Count;
            game.Interface.Ending();yield return new WaitForSecondsRealtime(.15f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("ending"));
            var numbers=game.Interface.GetComponentsInChildren<TMP_Text>().Where(t=>t.name.StartsWith("Nightmare number ")).ToArray();
            Assert.That(numbers.Select(t=>t.text),Is.EqualTo(new[]{"14","09","07","08","20","13","01","18","05","19"}));
            game.Interface.AdvanceRevelation();yield return null;
            Assert.That(string.Concat(numbers.Select(t=>t.text)),Is.EqualTo("NIGHTMARES"));
            Capture("FinalPassEndingNightmares",1280,720);
            game.Interface.AdvanceRevelation();yield return new WaitForSecondsRealtime(.55f);
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(1));
            var initial=game.Interface.GetComponentsInChildren<TMP_Text>().Where(t=>t.name.StartsWith("Dream initial ")).ToArray();
            var tails=game.Interface.GetComponentsInChildren<TMP_Text>().Where(t=>t.name.StartsWith("Dream name ")).ToArray();
            Assert.That(initial.Select((t,i)=>t.text+tails[i].text),Is.EqualTo(new[]{"Diamond","Ruby","Emerald","Amber","Malachite","Sapphire"}));
            var icons=game.Interface.GetComponentsInChildren<EndingGemIcon>();
            Assert.That(icons.Length,Is.EqualTo(6));Canvas.ForceUpdateCanvases();
            Assert.That(icons.All(i=>i.canvasRenderer.GetMesh().vertexCount>0),Is.True,"All six original gemstone icons actually render.");
            Capture("FinalPassEndingGemstones",1280,720);
            game.Interface.AdvanceRevelation();yield return null;
            Assert.That(string.Concat(initial.Select(t=>t.text)),Is.EqualTo("DREAMS"));
            Assert.That(tails.All(t=>t.color.a>.9f),Is.True,"Full gemstone names remain visible beneath DREAMS.");Capture("FinalPassEndingDreams",1280,720);
            // Q returns to the previous passage (shown complete); E plays the next one, and a second E completes it.
            yield return Press(Key.Q,.1f);yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(0));Assert.That(game.Interface.EndingRevealComplete,Is.True);
            yield return Press(Key.E,.1f);yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(1));
            yield return Press(Key.E,.1f);yield return null;
            Assert.That(game.Interface.EndingRevealComplete,Is.True,"E first completes the reveal.");
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(1),"...without also advancing.");
            game.Interface.AdvanceRevelation();yield return new WaitForSecondsRealtime(2.0f);
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(2));
            var endingTitle=game.Interface.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Ending title");
            Assert.That(endingTitle.text,Is.EqualTo("BEYOND\nTHE VEIL"));
            // the genuinely heavy Cinzel Black face, with no artificial dilation.
            Assert.That(endingTitle.font.name,Is.EqualTo("Cinzel Black SDF"));
            Assert.That(endingTitle.fontMaterial.GetFloat("_FaceDilate"),Is.LessThan(.01f),"No artificial thickening.");
            Assert.That(endingTitle.enableVertexGradient,Is.True,"Purple-to-gold gradient kept.");
            Capture("FinalPassEndingAwakeningEarly",1280,720);
            game.Interface.AdvanceRevelation();yield return null;yield return null;yield return null;
            Assert.That(game.Interface.EndingRevealComplete,Is.True,"The awakening reveal can be skipped.");
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(2),"Skipping never leaves the awakening.");
            Assert.That(game.Interface.GetComponentsInChildren<Button>().Any(b=>b.name=="Replay"),Is.True);
            Assert.That(game.Interface.GetComponentsInChildren<Button>().Any(b=>b.name=="Main menu"),Is.True);
            // New Game and Main Menu are styled identically (also at rest while New Game has focus),
            // with the main menu's readable sans lettering in bright gold.
            var replay=game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Replay");
            var menuButton=game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Main menu");
            Assert.That(replay.colors.selectedColor,Is.EqualTo(replay.colors.normalColor),"Focus never brightens one at rest.");
            Assert.That(menuButton.colors,Is.EqualTo(replay.colors));
            Assert.That(menuButton.image.sprite,Is.SameAs(replay.image.sprite));Assert.That(menuButton.image.color,Is.EqualTo(replay.image.color));
            var gr=replay.GetComponent<VerticalGradient>();var gm=menuButton.GetComponent<VerticalGradient>();
            Assert.That(gm.Top,Is.EqualTo(gr.Top));Assert.That(gm.Bottom,Is.EqualTo(gr.Bottom));
            // the title's own purple-to-gold gradient, a white outline, a soft purple drop shadow.
            var titleGradient=game.Interface.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Ending title").colorGradient;
            Assert.That(gr.Top,Is.EqualTo(titleGradient.topLeft),"Button gradient top = the title's purple.");
            Assert.That(gr.Bottom,Is.EqualTo(titleGradient.bottomLeft),"Button gradient bottom = the title's gold.");
            Assert.That(replay.GetComponent<Outline>().effectColor,Is.EqualTo(Color.white),"Clean white outline.");
            Assert.That(replay.GetComponent<Outline>(),Is.InstanceOf<FrameBorder>(),"The outline follows the rounded shape.");
            foreach(var b in new[]{replay,menuButton})
            {
                var shadowImage=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name==b.name+" shadow");
                Assert.That(shadowImage.color,Is.EqualTo(GameInterface.EndingButtonShadow));
                Assert.That(shadowImage.transform.GetSiblingIndex(),Is.LessThan(b.transform.GetSiblingIndex()),"Shadow behind the button.");
            }
            Assert.That(menuButton.GetComponent<Outline>().effectColor,Is.EqualTo(replay.GetComponent<Outline>().effectColor));
            Assert.That(((RectTransform)menuButton.transform).sizeDelta,Is.EqualTo(((RectTransform)replay.transform).sizeDelta));
            var lr=replay.GetComponentInChildren<TMP_Text>();var lm=menuButton.GetComponentInChildren<TMP_Text>();
            Assert.That(lr.font.name,Is.EqualTo("Source Sans 3 SDF"),"The main menu's button font.");
            Assert.That(lm.font,Is.SameAs(lr.font));Assert.That(lm.fontSharedMaterial,Is.SameAs(lr.fontSharedMaterial));
            Assert.That(lm.fontSize,Is.EqualTo(lr.fontSize));Assert.That(lm.fontStyle,Is.EqualTo(lr.fontStyle));
            Assert.That(lr.color,Is.EqualTo(Color.white),"Fully white lettering.");Assert.That(lm.color,Is.EqualTo(lr.color));
            Assert.That(lr.fontSharedMaterial.IsKeywordEnabled("UNDERLAY_ON"),Is.True,"A subtle letter shadow.");
            Assert.That(lr.fontSharedMaterial.GetFloat("_UnderlaySoftness"),Is.LessThanOrEqualTo(.4f));
            Assert.That(Mathf.Abs(lr.fontSharedMaterial.GetFloat("_UnderlayOffsetY")),Is.LessThanOrEqualTo(.6f),"Small distance.");
            // no ring at rest; a thin golden outline on the focused button only after keyboard navigation.
            var rings=new[]{replay.GetComponent<KeyboardFocusRing>(),menuButton.GetComponent<KeyboardFocusRing>()};
            yield return null;
            Assert.That(rings.All(r=>!r.Showing),Is.True,"Identical at rest, even with New Game focused.");
            Assert.That(replay.GetComponent<Outline>().effectColor,Is.EqualTo(menuButton.GetComponent<Outline>().effectColor));
            yield return Press(Key.RightArrow,.05f);yield return null;
            Assert.That(rings.Count(r=>r.Showing),Is.EqualTo(1),"Exactly the focused button shows the ring.");
            var focused=rings.First(r=>r.Showing);
            Assert.That((Color32)focused.GetComponent<Outline>().effectColor,Is.EqualTo((Color32)GameInterface.EndingButtonFocus));
            Assert.That(Mathf.Abs(focused.GetComponent<Outline>().effectDistance.x),Is.GreaterThan(1.5f),"Focus thickens the ring.");
            Capture("FinalPassEndingKeyboardFocus",1280,720);
            KeyboardFocusRing.ResetMode();yield return null;
            Assert.That(rings.All(r=>!r.Showing),Is.True,"Leaving keyboard mode removes the ring.");
            Assert.That(game.Knowledge.Facts.Count,Is.EqualTo(facts),"Ending symbolism never changes evidence or adds a password gate.");
            Capture("FinalPassEndingAwakening",1280,720);Capture("FinalPassEndingAwakening",960,540);
        }

        [UnityTest,Timeout(240000)] public IEnumerator Playtest_MenusHudJournalTabletChestElevatorAndTravel()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            // Elevator entrance and cabin from player positions: close, upward and oblique, both sides.
            Transform unit=game.Tower.GetArrivalPoint(1).parent;
            Assert.That(unit.Find("Door arch backing")==null || !unit.Find("Door arch backing").gameObject.activeInHierarchy,Is.True,"Duplicate header slab removed.");
            var views=new (string name,Vector3 stand,Vector3 look)[]
            {
                ("RightJambClose",new Vector3(.55f,.05f,-5.25f),new Vector3(1.08f,2.5f,-6.05f)),
                ("LeftJambClose",new Vector3(-.55f,.05f,-5.25f),new Vector3(-1.08f,2.5f,-6.05f)),
                ("RightObliqueUp",new Vector3(-.4f,.05f,-5.7f),new Vector3(1.1f,3.0f,-6.05f)),
                ("LeftObliqueUp",new Vector3(.4f,.05f,-5.7f),new Vector3(-1.1f,3.0f,-6.05f)),
                ("RightFromRoom",new Vector3(-1.9f,.05f,-4.3f),new Vector3(1.1f,2.4f,-6.0f)),
                ("LeftFromRoom",new Vector3(1.9f,.05f,-4.3f),new Vector3(-1.1f,2.4f,-6.0f)),
                ("DoorwayUp",new Vector3(0,.05f,-6.05f),new Vector3(0,3.4f,-6.2f)),
                ("CabRightOut",new Vector3(-.5f,.05f,-6.9f),new Vector3(1.05f,2.6f,-6.0f)),
                ("CabLeftOut",new Vector3(.5f,.05f,-6.9f),new Vector3(-1.05f,2.6f,-6.0f)),
                ("CabHeader",new Vector3(0,.05f,-7.3f),new Vector3(0,3.0f,-6.2f)),
                ("CabPanel",new Vector3(.3f,.05f,-6.75f),new Vector3(1.09f,1.95f,-6.78f)),
            };
            foreach(var view in views)
            {
                Stage(unit.TransformPoint(view.stand));Aim(unit.TransformPoint(view.look));
                yield return null;yield return null;Capture("PlaytestElevator"+view.name,1280,720);
            }

            // Physical tablet (unread, then read), chest and keycap prompt.
            var tablet=Floor.InscriptionTablet;
            Stage(tablet.transform.position+tablet.transform.rotation*new Vector3(0,.05f,-1.25f));
            Aim(tablet.transform.Find("Slab").position);yield return null;yield return null;
            Capture("PlaytestTabletUnread",1280,720);Capture("PlaytestPromptHold",1280,720);
            game.Player.PromptUI.SetHoldProgress(0,.55f);yield return null;Capture("PlaytestPromptHoldProgress",1280,720);
            game.Player.PromptUI.SetHoldProgress(-1,0);
            yield return Use(tablet);yield return new WaitForSecondsRealtime(.6f);
            game.Player.PromptUI.HideReading();yield return new WaitForSecondsRealtime(.4f);
            Aim(tablet.transform.Find("Slab").position);yield return null;yield return null;
            Capture("PlaytestTabletRead",1280,720);
            var chest=Floor.Chest;
            Stage(chest.transform.position+chest.transform.rotation*new Vector3(0,.05f,-1.9f));
            Aim(chest.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            Capture("PlaytestChest",1280,720);
            Stage(chest.transform.position+chest.transform.rotation*new Vector3(1.5f,.05f,-4.5f));
            Aim(chest.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            Capture("PlaytestChestFar",1280,720);

            // the passive hint pop-up is discontinued; a lesson is only logged for the Tutorial Log.
            game.Interface.Teach("elevator");
            yield return new WaitForSecondsRealtime(.5f);Capture("PlaytestTopShortcuts",1280,720);
            Assert.That(game.Interface.EncounteredTutorials,Does.Contain("elevator"));
            Assert.That(game.Interface.GetComponentsInChildren<RectTransform>(true).Any(r=>r.name=="Tutorial hint"||r.name=="Tutorial hints"),Is.False,"No passive hint layer.");
            var shortcut=game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Tutorial log shortcut");
            var pauseShortcut=game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Pause shortcut");
            Assert.That(pauseShortcut.anchoredPosition.y,Is.EqualTo(shortcut.anchoredPosition.y).Within(.01f));
            Assert.That(pauseShortcut.rect.height,Is.EqualTo(shortcut.rect.height).Within(.01f));
            Assert.That(pauseShortcut.anchoredPosition.x+pauseShortcut.rect.width,Is.LessThan(shortcut.anchoredPosition.x),"Esc — Pause left of the Tutorial Log.");
            // The top group is Esc PAUSE · T TUTORIALS · G ACTIONS · R ROUTE PLAN.
            var actionShortcut=game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Action log shortcut");
            Assert.That(actionShortcut.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="G"),Is.True,"Actions shows G.");
            var routeShortcut=game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Route plan shortcut");
            Assert.That(routeShortcut.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="R"),Is.True,"Route Plan shows R.");
            float groupCentre=(pauseShortcut.anchoredPosition.x+routeShortcut.anchoredPosition.x+routeShortcut.rect.width)/2;
            Assert.That(groupCentre,Is.EqualTo(960).Within(.5f),"Shortcuts centred as a group.");
            game.Interface.StopGuide();
            pauseShortcut.GetComponent<Button>().onClick.Invoke();yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("pause"));
            Click("Settings");yield return null;Click("Back");yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("pause"),"Settings returns to the pause menu.");
            game.Interface.Close();yield return null;
            game.Interface.StopGuide();

            // Menus: pause, settings, journal tabs, title with Continue.
            game.Interface.Pause();yield return null;Capture("PlaytestPause",1280,720);
            game.Interface.Settings("pause");yield return null;Capture("PlaytestSettings",1280,720);Capture("PlaytestSettings",1920,1080);
            game.Interface.Close();yield return null;
            game.Knowledge.Observe("g:1",true,"Targeted gemstone state check.");
            for(int tab=0;tab<5;tab++){game.Interface.Journal(tab);yield return null;Capture("PlaytestJournal"+tab,1280,720);}
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Current floor number"),Is.True);
            game.Interface.Close();yield return null;yield return null;yield return null;
            Vector3 before=game.Player.transform.position;float yawBefore=game.Player.transform.eulerAngles.y;
            game.Interface.MainMenu();yield return new WaitForSecondsRealtime(.7f);Capture("PlaytestTitle",1280,720);
            var resume=game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Continue");
            Assert.That(resume.interactable,Is.True,"Continue available for a started session.");
            Click("Continue");yield return null;yield return null;
            Assert.That(Vector3.Distance(game.Player.transform.position,before),Is.LessThan(.01f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(game.Player.transform.eulerAngles.y,yawBefore)),Is.LessThan(.5f));
            Assert.That(game.Interface.IsModal,Is.False);

            // Travel: the reel covers repositioning, and the latest look direction survives the ride.
            yield return new WaitForSecondsRealtime(.2f);
            Stage(game.Tower.GetArrivalPoint(1).position);yield return null;
            Assert.That(game.RequestTravel(16),Is.True);
            yield return new WaitForSeconds(game.Rules.travelDuration*.15f);
            game.Player.Controller.transform.rotation=Quaternion.Euler(0,game.Player.transform.eulerAngles.y+70,0);
            game.Player.Controller.SetPitch(12);
            float lateYaw=game.Player.transform.eulerAngles.y;
            Transform from=game.Tower.GetArrivalPoint(1),to=game.Tower.GetArrivalPoint(16);
            float expected=Mathf.DeltaAngle(from.eulerAngles.y,lateYaw)+to.eulerAngles.y;
            yield return new WaitForSeconds(game.Rules.travelDuration*.31f);
            Assert.That(game.Interface.TravelReelVisible,Is.True);Capture("PlaytestTravelReel",1280,720);
            yield return new WaitForSeconds(game.Rules.travelDuration*.2f);Capture("PlaytestTravelReelLate",1280,720);
            while(game.Travelling) yield return null;
            Assert.That(game.CurrentFloor,Is.EqualTo(16));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(game.Player.transform.eulerAngles.y,expected)),Is.LessThan(.5f),"Latest yaw preserved.");
            Assert.That(game.Player.Controller.Pitch,Is.EqualTo(12).Within(.5f),"Latest pitch preserved.");
            yield return new WaitForSecondsRealtime(.6f);
            Assert.That(game.Interface.TravelReelVisible,Is.False);
            var panelHeader=game.Tower.GetFloor(16).GetComponentInChildren<ElevatorPanel>(true).transform.Find("TravelIndicator").GetComponent<TMP_Text>();
            Assert.That(panelHeader.text,Does.StartWith("<cspace=").And.Contain("FLOOR</cspace>"));
        }

        /// <summary>every elevator: no ceiling rectangle, a seamless plate, a centred sign and a centred, flush panel.</summary>
        [UnityTest,Timeout(60000)] public IEnumerator Elevator_InteriorPanelCentredFlushAndCeilingClear()
        {
            yield return null;
            var panels=game.Tower.GetComponentsInChildren<ElevatorPanel>(true);
            Assert.That(panels.Length,Is.EqualTo(21),"All elevators.");
            const float signCentre=((.215f+.006f)+.35f)*.5f*2.5f,wallCentre=(-7.95f+-6.19f)*.5f;
            foreach(var panel in panels)
            {
                string at=panel.GetComponentInParent<TowerFloor>(true)?.name??"final chamber";
                var unit=panel.transform.parent;
                var ceiling=unit.Find("Cab/CeilingGlow");
                Assert.That(ceiling==null || !ceiling.gameObject.activeInHierarchy,Is.True,$"{at}: no ceiling rectangle.");
                Assert.That(unit.GetComponentsInChildren<Light>(true).Any(l=>l.name=="CabLight"),Is.True,$"{at}: cab lighting kept.");
                Assert.That(panel.transform.localPosition.z,Is.EqualTo(wallCentre).Within(.005f),$"{at}: centred along the side wall.");
                Assert.That(panel.transform.localPosition.x,Is.EqualTo(1.09f).Within(.001f),$"{at}: flush with the wall.");
                Assert.That(panel.transform.localPosition.y,Is.EqualTo(1.32f).Within(.001f),$"{at}: same height.");
                var plate=panel.transform.Find("Plate");
                var mesh=plate.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.subMeshCount,Is.EqualTo(3),$"{at}: dark plate, divider and gold cap.");
                Assert.That(mesh.bounds.max.y,Is.EqualTo(.366f).Within(.002f),$"{at}: shallow cap above the unchanged dark header.");
                Assert.That(mesh.bounds.min.z,Is.GreaterThanOrEqualTo(-.008f),$"{at}: cap stays close to the panel face.");
                var capVertices=mesh.GetTriangles(2).Select(i=>mesh.vertices[i]).ToArray();
                Assert.That(capVertices.Min(v=>v.y),Is.EqualTo(.35f).Within(.001f),$"{at}: cap touches the main plate.");
                Assert.That((capVertices.Min(v=>v.x)+capVertices.Max(v=>v.x))*.5f,Is.EqualTo(0f).Within(.001f),$"{at}: cap centred horizontally.");
                var capMaterial=plate.GetComponent<MeshRenderer>().sharedMaterials[2];
                Assert.That(capMaterial,Is.SameAs(plate.GetComponent<MeshRenderer>().sharedMaterials[1]),$"{at}: same lavender material as the divider.");
                var sign=panel.transform.Find("TravelIndicator").GetComponent<TMP_Text>();sign.ForceMeshUpdate(true,true);
                Assert.That(sign.color,Is.EqualTo(new Color(1,.88f,.65f)),"Header text stays gold.");
                var visible=sign.textInfo.characterInfo.Take(sign.textInfo.characterCount).Where(c=>c.isVisible && !char.IsControl(c.character)).ToArray();
                Assert.That(visible.Length,Is.GreaterThan(0),$"{at}: header glyphs rendered.");
                var visibleBounds=new Bounds();bool hasInk=false;
                foreach(var glyph in visible)
                {
                    var metrics=glyph.textElement.glyph.metrics;
                    float left=glyph.origin+metrics.horizontalBearingX*glyph.scale,topY=glyph.baseLine+metrics.horizontalBearingY*glyph.scale;
                    var min=new Vector3(left,topY-metrics.height*glyph.scale,0);
                    if(!hasInk){visibleBounds=new Bounds(min,Vector3.zero);hasInk=true;}
                    visibleBounds.Encapsulate(min);visibleBounds.Encapsulate(new Vector3(left+metrics.width*glyph.scale,topY,0));
                }
                Vector3 glyphs=panel.transform.InverseTransformPoint(sign.transform.TransformPoint(visibleBounds.center));
                Assert.That(glyphs.y,Is.EqualTo(signCentre).Within(.012f),$"{at}: FLOOR group centred between the divider and the top.");
                Assert.That(glyphs.x,Is.EqualTo(0f).Within(.01f),$"{at}: centred horizontally.");
                Vector3 top=panel.transform.InverseTransformPoint(sign.transform.TransformPoint(visibleBounds.max));
                Assert.That(top.y,Is.LessThan(.35f*2.5f),$"{at}: inside the plate.");
            }
            var first=panels.First(p=>p.GetComponentInParent<TowerFloor>(true)!=null && p.GetComponentInParent<TowerFloor>(true).FloorNumber==1);
            Stage(game.Tower.GetArrivalPoint(1).position);Aim(first.transform.position);yield return null;yield return null;
            Capture("ElevatorInteriorPanel",1280,720);
            Aim(first.transform.TransformPoint(new Vector3(0f,.7f,0f)));yield return null;yield return null;
            Capture("ElevatorHeader",1280,720);
        }

        /// <summary>on every floor the decor clears walls, pilasters, ribs, windows, braziers, railing, elevator and
        /// interactables; ground pieces stand on the floor outside the walkway; floating and hanging pieces stay above head height.</summary>
        [UnityTest,Timeout(60000)] public IEnumerator Decor_ClearOfArchitectureOnAllFloors()
        {
            yield return null;
            const float wallInner=6f,wallGap=.2f,pathEdge=4.8f,headClear=1.85f,ceiling=3.6f,margin=.03f;
            int floors=0,pieces=0;var problems=new List<string>();
            var directions=new List<Vector3>();
            for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++) if(x!=0||y!=0||z!=0) directions.Add(new Vector3(x,y,z).normalized);
            // Static batching swaps architecture meshes for a combined mesh: check those against the original mesh asset
            // (exact local bounds); anything unresolved falls back to its larger, conservative world bounds.
            Mesh Original(MeshFilter f)
            {
                if(!f.sharedMesh.name.StartsWith("Combined Mesh")) return f.sharedMesh;
                string n=f.name,asset=n.StartsWith("Pilaster_")?"Architecture/Mesh_Pilaster":n.StartsWith("Rib_")?"Architecture/Mesh_CeilingRib"
                    :n.StartsWith("Window_")?"Architecture/Mesh_BlindWindow":n.StartsWith("Brazier_")?"Props/Mesh_Brazier":n=="Railing"?"Architecture/Mesh_ShaftRailing":null;
#if UNITY_EDITOR
                return asset==null?null:UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Game/Art/Models/{asset}.asset");
#else
                return null;
#endif
            }
            foreach(var floor in game.Tower.GetComponentsInChildren<TowerFloor>(true))
            {
                var decor=floor.transform.Find("Decor");
                if(decor==null||decor.GetComponentsInChildren<MeshFilter>(true).Length==0) continue;
                floors++;
                var obstacles=new List<(string name,Transform t,Bounds b)>();
                foreach(var filter in floor.GetComponentsInChildren<MeshFilter>(true))
                {
                    var t=filter.transform;if(t.IsChildOf(decor)||filter.sharedMesh==null) continue;
                    string parent=t.parent!=null?t.parent.name:"";
                    bool solid=parent=="Pilasters"||parent=="CeilingRibs"||parent=="BlindWindows"||t.name.StartsWith("Brazier_")||t.name=="Railing"||t.name=="ChestPedestal"
                        ||t.GetComponentInParent<ElevatorPanel>(true)!=null||t.GetComponentInParent<ElevatorDoors>(true)!=null
                        ||(floor.transform.Find("Interactables") is Transform it && t.IsChildOf(it));
                    if(!solid) continue;
                    var original=Original(filter);
                    if(original==null){var w=filter.GetComponent<Renderer>().bounds;w.Expand(margin*2f);obstacles.Add((t.name,null,w));continue;}
                    var b=original.bounds;b.Expand(margin*2f);obstacles.Add((t.name,t,b));
                }
                Assert.That(obstacles.Count(o=>o.t!=null && o.name.StartsWith("Pilaster_")),Is.EqualTo(10),$"{floor.name}: pilasters checked against their own mesh.");
                foreach(var filter in decor.GetComponentsInChildren<MeshFilter>(true))
                {
                    pieces++;
                    var t=filter.transform;var mesh=filter.sharedMesh;string at=$"{floor.name}/{t.name}";
                    bool floating=t.GetComponent<BeneathTheVeil.Presentation.Floater>()!=null,flat=mesh.bounds.size.y<.05f;
                    var points=new List<Vector3>();
                    if(floating)
                    {
                        // Spinning, bobbing pieces are checked by the sphere they sweep.
                        float reach=mesh.vertices.Max(v=>v.magnitude)*t.lossyScale.x;
                        Vector3 rest=floor.transform.InverseTransformPoint(t.position);
                        foreach(float bob in new[]{-.05f,.05f}) foreach(var d in directions) points.Add(rest+Vector3.up*bob+d*reach);
                    }
                    else foreach(var v in mesh.vertices) points.Add(floor.transform.InverseTransformPoint(t.TransformPoint(v)));
                    float outer=points.Max(p=>new Vector2(p.x,p.z).magnitude),inner=points.Min(p=>new Vector2(p.x,p.z).magnitude);
                    float bottom=points.Min(p=>p.y),top=points.Max(p=>p.y);
                    if(outer>wallInner-wallGap) problems.Add($"{at}: reaches {outer:0.00} m, into the wall or window sills.");
                    bool hanging=t.localPosition.y>ceiling-.1f;
                    if(top>ceiling+(hanging?.06f:.01f)) problems.Add($"{at}: pokes through the ceiling ({top:0.00}).");
                    if(floating||hanging){ if(bottom<headClear) problems.Add($"{at}: hangs into head height ({bottom:0.00} m)."); }
                    else
                    {
                        if(bottom>.03f||bottom<-.2f) problems.Add($"{at}: not grounded (bottom {bottom:0.00} m).");
                        if(!flat && inner<pathEdge) problems.Add($"{at}: intrudes on the walkway (inner edge {inner:0.00} m).");
                    }
                    foreach(var o in obstacles)
                    {
                        var hit=points.FirstOrDefault(p=>o.b.Contains(o.t==null?floor.transform.TransformPoint(p):o.t.InverseTransformPoint(floor.transform.TransformPoint(p))));
                        if(hit!=default) problems.Add($"{at}: clips {o.name} at {hit}.");
                    }
                }
            }
            Debug.Log($"[Decor] Checked {pieces} decor pieces on {floors} floors.");
            Assert.That(floors,Is.EqualTo(20),"Every ordinary floor carries decor.");
            Assert.That(problems,Is.Empty,string.Join("\n",problems.Take(30)));
            foreach(int f in new[]{9,17})
            {
                var floor=game.Tower.GetFloor(f).transform;
                Stage(floor.TransformPoint(new Vector3(-1.6f,0f,-4.2f)));Aim(floor.TransformPoint(new Vector3(4.6f,1.2f,1.2f)));
                yield return null;yield return null;Capture($"DecorFloor{f:00}",1280,720);
            }
        }

        /// <summary>the Journal reopens on the same tab, selection and scroll; the planner keeps its view; New Game resets.</summary>
        [UnityTest,Timeout(60000)] public IEnumerator Journal_ReopensWhereItWasLeft()
        {
            var ui=game.Interface;ui.StopGuide();ui.ClearNotifications();
            for(int f=1;f<=21;f++) game.Knowledge.Visit(f);
            game.ObserveRoutes(1);
            ui.Journal(0);yield return null;yield return null;
            var scroll=ui.GetComponentInChildren<ScrollRect>();
            Assert.That(scroll.content.rect.height,Is.GreaterThan(scroll.viewport.rect.height),"Floors list scrolls.");
            scroll.verticalNormalizedPosition=.42f;yield return null;
            Click("Tab Inscriptions");yield return null;
            Click("Tab Floors");yield return null;
            Assert.That(ui.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition,Is.EqualTo(.42f).Within(.01f),"Each tab keeps its scroll.");
            ui.Journal(4);yield return null;yield return null;
            Click("Start floor 01");yield return null;yield return null;
            Click("Graph zoom out");yield return null;
            float zoom=ui.GraphZoomLevel;Assert.That(zoom,Is.LessThan(1f));
            ui.Close();yield return null;yield return null;
            yield return Press(Key.J,.1f);yield return null;
            Assert.That(ui.CurrentScreen,Is.EqualTo("journal"));
            Assert.That(ui.JournalTab,Is.EqualTo(4),"Reopens on the Route Planner.");
            Assert.That(ui.GraphZoomLevel,Is.EqualTo(zoom).Within(.0001f),"Planner zoom kept.");
            Click("Tab Floors");yield return null;
            ui.Close();yield return null;yield return null;
            game.Knowledge.Observe("g:2",false,"Test: a discovery while the Journal is closed.");yield return null;
            Click("Open journal");yield return null;yield return null;
            Assert.That(ui.JournalTab,Is.EqualTo(0),"A discovery never switches tabs.");
            Assert.That(ui.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition,Is.EqualTo(.42f).Within(.01f),"Scroll kept across close and reopen.");
            ui.Close();yield return null;
            ui.BeginOpening();yield return null;
            Assert.That(ui.JournalTab,Is.EqualTo(0));Assert.That(ui.JournalRememberedScroll(0),Is.Null,"New Game resets the Journal.");
            Assert.That(ui.GraphZoomLevel,Is.EqualTo(1f));
        }

        /// <summary>a nausea effect still playing survives the next ride (fade, floor reel) and blends into the renewed one.</summary>
        [UnityTest,Timeout(120000)] public IEnumerator Travel_NauseaContinuesThroughTheNextElevatorRide()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            Stage(game.Tower.GetArrivalPoint(1).position);yield return null;
            Assert.That(game.RequestTravel(16),Is.True);
            while(!game.Interface.TravelSicknessActive) yield return null;
            while(game.Travelling) yield return null; // ~0.7 s into the 4.9 s nausea: board the next ride at once
            Assert.That(game.Interface.TravelSicknessActive,Is.True);
            var edgeImage=game.Interface.GetComponentsInChildren<Image>(true).Single(i=>i.name=="Travel sickness edges");
            int renewals=game.Interface.TravelSicknessRenewals;
            Stage(game.Tower.GetArrivalPoint(game.CurrentFloor).position+Vector3.up*.05f);yield return null;
            float rippleBefore=game.Interface.TravelRippleStrength,edgeBefore=edgeImage.color.a;
            Assert.That(rippleBefore,Is.GreaterThan(.05f));
            Assert.That(game.RequestTravel(game.Rules.Floor(game.CurrentFloor).destinations[0]),Is.True);
            float minRipple=1,minEdge=1,minWeight=1,worstRippleDrop=0,lastRipple=rippleBefore,lastEdge=edgeBefore,worstEdgeDrop=0;
            bool sawReel=false,aboveReel=true,captured=false;int frames=0;
            while(game.Interface.TravelSicknessRenewals==renewals && frames<2000)
            {
                yield return null;frames++;
                Assert.That(game.Interface.TravelSicknessActive,Is.True,"The running effect is never cleared by the ride.");
                Assert.That(game.Interface.GetComponentsInChildren<Image>(true).Count(i=>i.name=="Travel sickness edges"),Is.EqualTo(1),"One overlay, never stacked.");
                Assert.That(edgeImage!=null,Is.True,"The same overlay keeps running.");
                float r=game.Interface.TravelRippleStrength,e=edgeImage.color.a;
                minRipple=Mathf.Min(minRipple,r);minEdge=Mathf.Min(minEdge,e);minWeight=Mathf.Min(minWeight,game.Interface.TravelSensesWeight);
                worstRippleDrop=Mathf.Max(worstRippleDrop,lastRipple-r);worstEdgeDrop=Mathf.Max(worstEdgeDrop,lastEdge-e);lastRipple=r;lastEdge=e;
                if(game.Interface.TravelReelVisible){sawReel=true;aboveReel&=game.Interface.TravelSicknessAboveReel;if(!captured && game.Interface.TravelReelValue>0){captured=true;Capture("TravelNauseaOverReel",1280,720);}}
            }
            Debug.Log($"[Nausea182] before ripple {rippleBefore:F3} edge {edgeBefore:F3}; during ride min ripple {minRipple:F3}, min edge {minEdge:F3}, min senses {minWeight:F3}; worst per-frame drop ripple {worstRippleDrop:F3}, edge {worstEdgeDrop:F3}");
            Assert.That(game.Interface.TravelSicknessRenewals,Is.EqualTo(renewals+1),"The new arrival renews the running effect.");
            Assert.That(sawReel,Is.True);Assert.That(aboveReel,Is.True,"The nausea edges draw above the travel black during the floor reel.");
            Assert.That(minRipple,Is.GreaterThan(0f),"The ripple never switches off during the ride.");
            Assert.That(minEdge,Is.GreaterThan(0f),"The edges never vanish during the ride.");
            Assert.That(worstRippleDrop,Is.LessThan(.05f),"No abrupt drop.");Assert.That(worstEdgeDrop,Is.LessThan(.02f),"No abrupt drop.");
            // The renewal blends smoothly up to full strength (no flash to zero, no stacking).
            float last=game.Interface.TravelRippleStrength,drop=0;
            for(float t=0;t<.6f;t+=Time.deltaTime){yield return null;float r=game.Interface.TravelRippleStrength;drop=Mathf.Max(drop,last-r);last=r;}
            Assert.That(drop,Is.LessThan(.05f));Assert.That(game.Interface.TravelSensesWeight,Is.GreaterThan(.9f),"Renewed at full strength.");
            Assert.That(game.Interface.GetComponentsInChildren<Image>(true).Count(i=>i.name=="Travel sickness edges"),Is.EqualTo(1));
            while(game.Interface.TravelSicknessActive) yield return null;
            Assert.That(game.Interface.TravelRippleStrength,Is.Zero);Assert.That(game.Interface.TravelSensesWeight,Is.LessThan(.01f));
            Assert.That(game.Interface.GetComponentsInChildren<Image>(true).Any(i=>i.name=="Travel sickness edges"),Is.False,"Cleaned up afterwards.");
        }

        [UnityTest,Timeout(120000)] public IEnumerator Final_ElevatorDrainGatesWispAndElixirKey()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            // F is the elixir pick-up/return key and nothing else uses it.
            var asset=Resources.FindObjectsOfTypeAll<InputActionAsset>().First(a=>a.FindAction("Secondary")!=null);
            Assert.That(asset.FindAction("Secondary").bindings.Any(b=>b.path=="<Keyboard>/f"),Is.True);
            Assert.That(asset.SelectMany(a=>a.bindings.Where(b=>b.path=="<Keyboard>/f").Select(_=>a.name)).Distinct(),Is.EqualTo(new[]{"Secondary"}));
            Assert.That(asset.SelectMany(a=>a.bindings).Any(b=>b.path=="<Keyboard>/q"),Is.False);

            // Reel pacing: adjacent floors roll almost at once; long journeys grow gently, never linearly.
            Assert.That(GameInterface.TravelRollDuration(1),Is.LessThan(.35f));
            Assert.That(GameInterface.TravelRollDuration(5),Is.GreaterThan(GameInterface.TravelRollDuration(2)));
            Assert.That(GameInterface.TravelRollDuration(20),Is.LessThan(2.4f),"Long journeys are not excessively slow.");
            // Gradual ramps: the reel moves only a little in its first and last tenth, and cruises fastest mid-way.
            Assert.That(GameInterface.TravelRollEase(.1f,10),Is.LessThan(.02f));Assert.That(1-GameInterface.TravelRollEase(.9f,10),Is.LessThan(.02f));
            Assert.That(GameInterface.TravelRollEase(.5f,10),Is.EqualTo(.5f).Within(.001f));
            for(float k=0;k<1;k+=.01f) Assert.That(GameInterface.TravelRollEase(k+.01f,10),Is.GreaterThanOrEqualTo(GameInterface.TravelRollEase(k,10)));
            Assert.That(GameInterface.TravelRollDuration(20)/20f,Is.LessThan(GameInterface.TravelRollDuration(2)/2f),"Faster scrolling for longer journeys.");

            // Elevator drain: exactly one deduction, applied on arrival together with the motion-sickness effect.
            Stage(game.Tower.GetArrivalPoint(1).position);yield return null;
            var feedback=game.Interface.GetComponent<VitalityFeedback>();int events=feedback.EventCount,before=game.Vitality;
            var visitedBefore=game.Knowledge.Visited.ToList();
            Assert.That(game.RequestTravel(16),Is.True);
            Assert.That(game.Vitality,Is.EqualTo(before),"Nothing is deducted at departure.");
            yield return new WaitForSeconds(game.Rules.travelDuration*.2f);
            Assert.That(game.Interface.TravelSensesWeight,Is.GreaterThan(.2f),"Departure dulls vision.");
            Assert.That(game.Interface.TravelLowPassCutoff,Is.LessThan(15000f),"Departure muffles audio.");
            Capture("FinalDrainDeparture",1280,720);
            float closing=game.Rules.travelDuration*.31f;
            yield return new WaitForSeconds(closing+GameInterface.TravelHoldStart*.6f-game.Rules.travelDuration*.2f);
            Assert.That(game.Interface.VitalityAboveTransition,Is.True);
            Assert.That(game.Interface.TravelReelValue,Is.EqualTo(1f),"The starting number holds before the reel moves.");
            Capture("FinalDrainReel",1280,720);
            // The reel only moves forward from 01 towards 16 (descending), with no intermediate visits.
            float lastReel=1;bool monotonic=true;
            while(!game.Interface.TravelSicknessActive)
            {
                monotonic&=game.Interface.TravelReelValue>=lastReel-.001f;lastReel=game.Interface.TravelReelValue;
                Assert.That(game.Vitality,Is.EqualTo(before));yield return null;
            }
            Assert.That(monotonic,Is.True);Assert.That(lastReel,Is.EqualTo(16f));
            Assert.That(game.Knowledge.Visited.Except(visitedBefore).Where(f=>f!=16),Is.Empty,"Intermediate numbers are not visits.");
            Assert.That(feedback.EventCount,Is.EqualTo(events+1),"Exactly one Vitality event per journey.");
            Assert.That(game.Vitality,Is.EqualTo(before-game.Rules.travelCost),"Deducted exactly once, on arrival.");
            var texts=game.Interface.GetComponentsInChildren<TMP_Text>(true);
            Assert.That(texts.First(t=>t.name=="Travel drain message").text,Is.EqualTo(GameInterface.TravelDrainMessage));
            Assert.That(texts.First(t=>t.name=="Travel drain message").color,Is.EqualTo(Color.white));
            Assert.That(game.Interface.TravelSensesWeight,Is.GreaterThan(.9f),"Arrival effect starts at full strength.");
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(game.Interface.TravelRippleStrength,Is.GreaterThan(.85f),"The world ripples strongest on arrival.");
            var edges=game.Interface.GetComponentsInChildren<Image>(true).First(i=>i.name=="Travel sickness edges");
            Assert.That(edges.color.a,Is.LessThanOrEqualTo(GameInterface.SicknessEdgeAlpha+.001f).And.LessThan(.3f),"The crimson edge is only a faint hint.");
            // The HUD canvas is a screen-space overlay, drawn after the world camera's ripple pass.
            Assert.That(game.Interface.GetComponentInParent<Canvas>().renderMode,Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            yield return new WaitForSecondsRealtime(.4f);Capture("FinalDrainArrival",1280,720);
            float earlyRipple=game.Interface.TravelRippleStrength;
            yield return new WaitForSecondsRealtime(2.4f);
            var message=game.Interface.GetComponentsInChildren<CanvasGroup>(true).First(g=>g.name=="Travel sickness message");
            var drain=texts.First(t=>t.name=="Travel drain message");
            Assert.That(drain.fontStyle&FontStyles.Bold,Is.EqualTo(FontStyles.Bold),"Thick, readable notice.");
            Assert.That(game.Interface.GetComponentsInChildren<Image>(true).First(i=>i.name=="Travel message backing").rectTransform.sizeDelta.y,Is.LessThanOrEqualTo(80f),"Compact.");
            Assert.That(new Vector3(edges.color.r,edges.color.g,edges.color.b),Is.EqualTo(new Vector3(0xA8/255f,0x3B/255f,0x70/255f)).Using(UnityEngine.TestTools.Utils.Vector3EqualityComparer.Instance),"Muted rose-pink vignette (#A83B70).");
            Assert.That(message.alpha,Is.EqualTo(1f).Within(.01f),"Message still fully readable three seconds after arrival.");
            Assert.That(game.Interface.TravelSensesWeight,Is.GreaterThan(.05f).And.LessThan(.9f),"The effect eases away gradually.");
            Assert.That(game.Interface.TravelRippleStrength,Is.GreaterThan(0f).And.LessThan(earlyRipple),"The ripple weakens gradually.");
            Capture("FinalDrainRecovery",1280,720);
            Assert.That(feedback.EventCount,Is.EqualTo(events+1),"Still a single deduction.");
            while(game.Interface.TravelSicknessActive) yield return null;
            Assert.That(game.Interface.TravelSensesWeight,Is.LessThan(.01f),"Vision restored.");
            Assert.That(game.Interface.TravelRippleStrength,Is.Zero,"Normal vision: no ripple left.");
            // The elevator panel's floor sign: Cinzel serif, spaced "FLOOR", much larger number.
            var sign=game.Tower.GetArrivalPoint(16).parent.GetComponentInChildren<ElevatorPanel>().GetComponentsInChildren<TMP_Text>(true).First(t=>t.name=="TravelIndicator");
            Assert.That(sign.font.name,Does.Contain("Cinzel"));
            Assert.That(sign.text,Does.Contain("<cspace=").And.Contain("FLOOR").And.Contain("<size=215%>16</size>"));
            Assert.That(sign.fontSharedMaterial.GetFloat("_FaceDilate"),Is.GreaterThan(.1f),"Semibold weight.");
            Assert.That(game.Interface.TravelLowPassCutoff,Is.GreaterThan(21000f),"Audio restored.");
            Assert.That(game.Interface.VitalityAboveTransition,Is.False);
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Vitality amount").text,Is.EqualTo($"{game.Vitality} / {game.Rules.maximumVitality}"));

            // Gates: barrier until the opening admits the controller, released before the clip ends; leaves solid.
            var gemFloor=game.Tower.Floors.First(f=>f.Gemstone!=null);
            var gates=gemFloor.GetComponentInChildren<SectorGates>(true);
            Assert.That(gates.BarrierActive(0) && gates.BarrierActive(1),Is.True);
            Assert.That(gates.ClearWidth(0),Is.LessThan(.2f),"Closed leaves meet.");
            Assert.That(gates.GetComponentsInChildren<BoxCollider>(true).Count(c=>c.name=="Leaf collider"),Is.EqualTo(4));
            gates.Open();float released=-1,widthAtRelease=0,start=Time.time;
            while(gates.IsOpening && Time.time-start<4f)
            {
                if(released<0 && !gates.BarrierActive(0)){released=Time.time-start;widthAtRelease=gates.ClearWidth(0);}
                if(gates.BarrierActive(0)) Assert.That(Time.time-start,Is.LessThan(2.6f));
                yield return null;
            }
            Debug.Log($"[Gates] barrier released at {released:F2}s with {widthAtRelease:F2} m clear");
            Assert.That(released,Is.InRange(.8f,2.5f),"Passable mid-animation, not only at the end.");
            Assert.That(widthAtRelease,Is.GreaterThanOrEqualTo(.79f),"Released only once the controller fits.");
            Assert.That(gates.ClearWidth(0),Is.GreaterThan(2f));

            // Guidance wisp: a level, continuous path that ends at the socket and disperses; local glow meanwhile.
            var guidance=gemFloor.GemGuidance;var anchor=new GameObject("Test gem anchor").transform;
            anchor.position=game.Tower.GetArrivalPoint(gemFloor.FloorNumber).position+Vector3.up*1.3f;
            guidance.Begin(anchor);
            Vector3 last=guidance.WispPosition;float maxJump=0,maxY=float.MinValue,closest=float.MaxValue;bool sawRest=false;
            for(float t=0;t<12f && !sawRest;t+=Time.deltaTime)
            {
                yield return null;
                if(guidance.WispVisible){maxJump=Mathf.Max(maxJump,Vector3.Distance(last,guidance.WispPosition));maxY=Mathf.Max(maxY,guidance.WispPosition.y);closest=Mathf.Min(closest,Vector3.Distance(guidance.WispPosition,guidance.Destination));}
                else if(closest<.5f) sawRest=true;
                last=guidance.WispPosition;
            }
            Debug.Log($"[Wisp] max step {maxJump:F3} m, max height {maxY-guidance.Destination.y:F2} m above socket, closest {closest:F2} m, glow {guidance.PlacementGlow:F2}");
            Assert.That(sawRest,Is.True,"Reaches the placement point and disperses.");
            Assert.That(closest,Is.LessThan(.1f));
            Assert.That(maxJump,Is.LessThan(.25f),"No visible teleport.");
            Assert.That(maxY-guidance.Destination.y,Is.LessThan(.6f),"No upward float.");
            Assert.That(guidance.PlacementGlow,Is.GreaterThan(.3f),"Placement point glows while carried.");
            guidance.Stop();yield return new WaitForSeconds(1f);
            Assert.That(guidance.PlacementGlow,Is.LessThan(.01f));
            Object.Destroy(anchor.gameObject);
        }

        [UnityTest,Timeout(60000)] public IEnumerator Playtest_HeadBobFollowsFootstepsAndSetting()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            var bob=game.Player.Controller.GetComponent<BeneathTheVeil.Player.HeadBob>();var steps=game.Player.Controller.GetComponent<BeneathTheVeil.Player.StoneFootsteps>();
            var settings=game.Interface.GetComponent<GameSettings>();
            Assert.That(bob,Is.Not.Null);Assert.That(settings.HeadBob,Is.True,"Enabled by default.");
            game.Player.Controller.SetPitch(8);float yaw=game.Player.transform.eulerAngles.y;
            float walkPeak=0,sprintPeak=0,firstStepDelay=-1;int footfalls=0,lowFootfalls=0,sideFlips=0,sideChecks=0;
            float lastSide=0,maxX=0,maxY=0,lowAtStep=0,lowAny=0;
            IEnumerator Walk(float seconds,bool sprinting,System.Action<float> peak)
            {
                if(sprinting) Keys(Key.W,Key.LeftShift); else Keys(Key.W);
                int last=steps.PlayedCount;float start=Time.realtimeSinceStartup,end=start+seconds;
                lastSide=0;
                while(Time.realtimeSinceStartup<end)
                {
                    yield return null;peak(bob.Offset.magnitude);
                    maxX=Mathf.Max(maxX,Mathf.Abs(bob.Offset.x));maxY=Mathf.Max(maxY,Mathf.Abs(bob.Offset.y));lowAny=Mathf.Min(lowAny,bob.Offset.y);
                    if(steps.PlayedCount!=last)
                    {
                        if(firstStepDelay<0) firstStepDelay=Time.realtimeSinceStartup-start;
                        last=steps.PlayedCount;footfalls++;
                        // The bob's own phase is the footstep counter: the target is at the landing low point now.
                        if(Mathf.Abs(bob.Phase-Mathf.Round(bob.Phase))<.15f) lowFootfalls++;
                        lowAtStep=Mathf.Min(lowAtStep,bob.Offset.y);
                    }
                    float side=BeneathTheVeil.Player.HeadBob.Gait(bob.Phase).x;
                    if(Mathf.Abs(side)>.9f && bob.Offset.x*side>0){if(lastSide!=0 && Mathf.Sign(side)!=lastSide) sideFlips++;if(Mathf.Sign(side)!=lastSide) sideChecks++;lastSide=Mathf.Sign(side);}
                }
                Keys();
            }
            yield return Walk(1.6f,false,m=>walkPeak=Mathf.Max(walkPeak,m));
            yield return new WaitForSecondsRealtime(.8f);
            Assert.That(bob.Offset.magnitude,Is.LessThan(.002f),"Returns to rest when stationary.");
            game.Player.Controller.Teleport(game.Tower.GetArrivalPoint(1).position,yaw,true);
            yield return Walk(1.2f,true,m=>sprintPeak=Mathf.Max(sprintPeak,m));
            Debug.Log($"[HeadBob] walk peak {walkPeak:F4} m, sprint peak {sprintPeak:F4} m, footfalls {footfalls}, low at footfall {lowFootfalls}, side flips {sideFlips}/{sideChecks}, first step {firstStepDelay:F3} s");
            Assert.That(firstStepDelay,Is.InRange(0f,.12f),"the first footstep plays as soon as movement starts.");
            Assert.That(walkPeak,Is.InRange(.015f,.035f),"a subtle, natural walking bob.");
            Assert.That(sprintPeak,Is.GreaterThan(walkPeak),"Sprinting is slightly stronger.");
            Assert.That(sprintPeak,Is.LessThan(.04f),"Heavier, still comfortable.");
            Assert.That(footfalls,Is.GreaterThan(1));Assert.That(lowFootfalls,Is.EqualTo(footfalls),"Every audible footfall is the landing low point.");
            Assert.That(sideFlips,Is.GreaterThanOrEqualTo(1),"The sway alternates between left and right."); 
            Debug.Log($"[HeadBob190] max |x| {maxX:F4} m, max |y| {maxY:F4} m, lowest {lowAny:F4}, lowest at a footstep {lowAtStep:F4}");
            Assert.That(maxX,Is.LessThan(maxY*.7f),"sideways travel stays well under the vertical.");
            Assert.That(lowAtStep,Is.LessThan(lowAny*.85f),"The deepest dips coincide with the footstep sounds.");
            // The unit path: a smooth figure-eight, lowest exactly at footfalls, alternating sides, crossing between steps.
            var g0=BeneathTheVeil.Player.HeadBob.Gait(0);var g1=BeneathTheVeil.Player.HeadBob.Gait(1);
            Assert.That(g0.y,Is.EqualTo(-1).Within(.001f));Assert.That(g1.y,Is.EqualTo(-1).Within(.001f));
            Assert.That(g0.x*g1.x,Is.LessThan(0),"Alternating feet.");
            Assert.That(BeneathTheVeil.Player.HeadBob.Gait(.75f).x,Is.EqualTo(0).Within(.001f));
            Assert.That(Enumerable.Range(0,200).All(i=>BeneathTheVeil.Player.HeadBob.Gait(i/100f).y>=-1.0001f),Is.True);
            Assert.That(game.Player.Controller.Pitch,Is.EqualTo(8).Within(.01f),"Mouse-look pitch untouched.");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(game.Player.transform.eulerAngles.y,yaw)),Is.LessThan(.01f),"Yaw untouched.");
            yield return new WaitForSecondsRealtime(.8f);
            settings.SetHeadBob(false);Assert.That(PlayerPrefs.GetInt("btv.headbob",1),Is.EqualTo(0),"Saved.");
            game.Player.Controller.Teleport(game.Tower.GetArrivalPoint(1).position,yaw,true);
            float offPeak=0;yield return Walk(1f,false,m=>offPeak=Mathf.Max(offPeak,m));
            Assert.That(offPeak,Is.LessThan(.001f),"Off setting disables the bob.");
            game.Interface.Settings("pause");yield return null;
            var bobSwitch=game.Interface.GetComponentsInChildren<Toggle>().First(t=>t.name=="Head bob");
            Assert.That(bobSwitch.isOn,Is.False);
            bobSwitch.isOn=true;yield return null;Assert.That(settings.HeadBob,Is.True);Assert.That(PlayerPrefs.GetInt("btv.headbob",0),Is.EqualTo(1));
            // Motion sensitivity: the nausea distortion can be reduced or switched off, and is saved.
            var nausea=game.Interface.GetComponentsInChildren<TMP_Dropdown>().First(d=>d.name=="Nausea distortion");
            Assert.That(nausea.options.Select(o=>o.text),Is.EqualTo(new[]{"Full","Reduced","Off"}));
            nausea.value=2;yield return null;Assert.That(settings.NauseaScale,Is.Zero);Assert.That(PlayerPrefs.GetInt("btv.nausea",0),Is.EqualTo(2));
            nausea.value=1;yield return null;Assert.That(settings.NauseaScale,Is.EqualTo(.4f).Within(.001f));
            nausea.value=0;yield return null;Assert.That(settings.NauseaScale,Is.EqualTo(1f));
            // Settings refinement: dropdown selectors, switches, full-length tracks with centred circular handles.
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Dropdown>().Select(d=>d.name),Is.EquivalentTo(new[]{"Display mode","Resolution","Nausea distortion","Quality","Render scale","Background blur","Frame limit"}));
            Assert.That(game.Interface.GetComponentsInChildren<Toggle>().Any(t=>t.name=="Invert mouse"),Is.True);
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Display hint"||t.text.Contains("Music / ascent")),Is.False);
            foreach(var slider in game.Interface.GetComponentsInChildren<Slider>())
            {
                var track=slider.transform.Find("Track") as RectTransform;
                Assert.That(track.rect.width,Is.EqualTo(SettingsControls.ControlWidth).Within(.1f),slider.name+" full track");
                Vector3 handleCentre=slider.handleRect.TransformPoint(slider.handleRect.rect.center),trackCentre=track.TransformPoint(track.rect.center);
                Assert.That(Mathf.Abs(handleCentre.y-trackCentre.y),Is.LessThan(.5f*track.lossyScale.y),slider.name+" handle centred");
                Assert.That(slider.handleRect.rect.height,Is.EqualTo(SettingsControls.HandleSize).Within(.1f));
            }
            Capture("PlaytestSettingsHeadBob",1280,720);game.Interface.Close();
        }

        [UnityTest,Timeout(90000)] public IEnumerator Playtest_OpeningStaysBlackBetweenPassages()
        {
            GameInterface.OpeningReadingDelay=GameInterface.ReadingTimeMax;
            // the new narrative, one statement per line, nothing about gameplay.
            Assert.That(GameInterface.OpeningPageCount,Is.EqualTo(3));
            Assert.That(GameInterface.OpeningLines(0),Is.EqualTo(new[]{"You awaken...","In an unfamiliar place.","How did you get here?","Why can't you remember?"}));
            Assert.That(GameInterface.OpeningLines(1),Is.EqualTo(new[]{"Then, a voice...","Breaks the silence."}));
            Assert.That(string.Join(" ",GameInterface.OpeningLines(2)),Is.EqualTo("\u201CIn the tower's deepest depths, the way beyond the veil shall reveal itself.\u201D"));
            foreach(var word in new[]{"gem","sanctuar","Floor","floor 21"}) for(int p=0;p<3;p++) Assert.That(string.Join(" ",GameInterface.OpeningLines(p)),Does.Not.Contain(word));
            Assert.That(GameInterface.OpeningLineFade,Is.EqualTo(.7f/1.7f).Within(.001f),"each statement fades in 1.7× faster (about 0.41 s).");
            foreach(var line in Enumerable.Range(0,GameInterface.OpeningPageCount).SelectMany(GameInterface.OpeningLines))
                Assert.That(GameInterface.OpeningLinePause(line),Is.GreaterThanOrEqualTo(.2f+.022f*line.Length-.001f),"Long statements keep their reading time.");
            // Pauses follow the statement: a trailing "..." lingers longer than a plain line of similar length.
            Assert.That(GameInterface.OpeningLinePause("You awaken..."),Is.GreaterThan(GameInterface.OpeningLinePause("Breaks the silence.")));
            Assert.That(GameInterface.OpeningReadingTime(0),Is.GreaterThan(GameInterface.OpeningReadingTime(1)+1f).And.LessThan(10f),"Paced, never unnecessarily slow.");
            game.Interface.MainMenu();yield return new WaitForSecondsRealtime(.7f);
            // Cinzel Black lettering (no dilation) with a soft zero-offset deep-purple shadow,
            // in front of the unchanged radial glow; the title fits its box.
            var gameTitle=game.Interface.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Game title");
            Assert.That(gameTitle.font.name,Is.EqualTo("Cinzel Black SDF"));
            var tm=gameTitle.fontMaterial;
            Assert.That(tm.GetFloat("_FaceDilate"),Is.LessThan(.01f),"A real heavy weight, not thickening.");
            Assert.That(tm.IsKeywordEnabled("UNDERLAY_ON"),Is.True);
            Assert.That((Color32)tm.GetColor("_UnderlayColor"),Is.EqualTo((Color32)GameInterface.MenuTitleShadow));
            Assert.That(tm.GetFloat("_UnderlayOffsetX"),Is.EqualTo(0));Assert.That(tm.GetFloat("_UnderlayOffsetY"),Is.EqualTo(0));
            Assert.That(tm.GetFloat("_UnderlayDilate"),Is.EqualTo(0));Assert.That(tm.GetFloat("_UnderlaySoftness"),Is.GreaterThan(.9f));
            Assert.That(game.Interface.GetComponentsInChildren<Image>().Any(i=>i.name=="Title glow"),Is.False,"The title uses typography and a soft shadow, without a halo.");
            Assert.That(gameTitle.preferredWidth,Is.LessThanOrEqualTo(gameTitle.rectTransform.rect.width),"No clipping.");
            Capture("MenuComposition",1280,720);Capture("MenuComposition",1920,1080);
            var menuButtons=game.Interface.GetComponentsInChildren<Button>().OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).Select(b=>b.name).ToArray();
            Assert.That(menuButtons,Is.EqualTo(new[]{"New game","Continue","Settings","How to play","Exit"}));
            var menuLabels=game.Interface.GetComponentsInChildren<TMP_Text>(true).Select(t=>t.name).ToArray();
            Assert.That(menuLabels.Intersect(new[]{"Continue unavailable","Series","Objective","Session notice"}),Is.Empty);
            var continueButton=game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Continue");
            if(!continueButton.interactable) Assert.That(continueButton.colors.disabledColor.a*((Image)continueButton.targetGraphic).color.a,Is.InRange(.5f,.7f),"Disabled Continue keeps the same translucent surface family.");
            // Let the capture frames settle so the unscaled starting fade is not shortened by one long frame.
            yield return null;yield return null;yield return new WaitForSecondsRealtime(.1f);
            game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="New game").onClick.Invoke();
            if(game.Interface.CurrentScreen=="confirm") game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Confirm").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("starting"));Capture("PlaytestOpeningMenuToBlack",1280,720);
            yield return new WaitForSecondsRealtime(.6f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("opening"));
            var backdrop=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Veil backdrop");
            Assert.That(backdrop.color,Is.EqualTo(Color.black));
            yield return new WaitForSecondsRealtime(.8f);Capture("PlaytestOpeningPassage",1280,720);
            // Statements fade in one by one, each whole; the rest wait, already in their final places.
            Assert.That(game.Interface.OpeningReady,Is.False);
            Assert.That(game.Interface.OpeningRevealing,Is.True);
            var alphas=game.Interface.OpeningLineAlphas;
            Assert.That(alphas.Length,Is.EqualTo(4));Assert.That(alphas[0],Is.GreaterThan(.3f));Assert.That(alphas[3],Is.EqualTo(0f));
            var lineRects=game.Interface.GetComponentsInChildren<TMP_Text>().Where(t=>t.name=="Narrative").Select(t=>t.rectTransform).ToArray();
            var placed=lineRects.Select(r=>r.anchoredPosition).ToArray();
            Assert.That(placed.Select(p=>p.y).Distinct().Count(),Is.EqualTo(4),"One statement per line.");
            yield return new WaitForSecondsRealtime(1.6f);
            alphas=game.Interface.OpeningLineAlphas;
            Assert.That(alphas[0],Is.EqualTo(1f),"Revealed statements stay.");Assert.That(alphas[1],Is.GreaterThan(0f));
            Capture("PlaytestOpeningLines",1280,720);
            Assert.That(game.Interface.GetComponentsInChildren<Button>().Any(b=>b.name=="Opening back"),Is.False);
            // E reveals the rest of the page at once (without advancing); a separate press continues.
            yield return Press(Key.E,.1f);
            Assert.That(game.Interface.OpeningPageIndex,Is.EqualTo(0),"The first press only reveals.");
            Assert.That(game.Interface.OpeningLineAlphas.All(a=>a==1f),Is.True,"Every statement shown.");
            Assert.That(lineRects.Select(r=>r.anchoredPosition),Is.EqualTo(placed),"Nothing shifted.");
            Assert.That(game.Interface.OpeningReady,Is.True);
            Capture("PlaytestOpeningPage1",1280,720);
            yield return Press(Key.E,.1f);yield return new WaitForSecondsRealtime(.15f);
            Assert.That(game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Veil backdrop").color,Is.EqualTo(Color.black),"Black holds between passages.");
            Capture("PlaytestOpeningBetween",1280,720);
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(game.Interface.OpeningPageIndex,Is.EqualTo(1));
            Assert.That(game.Interface.GetComponentsInChildren<Button>().Any(b=>b.name=="Opening back"),Is.True,"Back appears after the first page.");
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Key"&&t.text=="Q"),Is.True,"Q keycap for Previous.");
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Continue label"&&t.text=="Next"),Is.True);
            // Holding Enter through the delay cannot skip: a fresh press is required.
            Keys(Key.E);yield return new WaitForSecondsRealtime(4f);Keys();yield return null;
            Assert.That(game.Interface.OpeningPageIndex,Is.EqualTo(1),"Held Enter does not advance.");
            // Back revisits without a delay.
            yield return Press(Key.Q,.1f);yield return new WaitForSecondsRealtime(.9f);
            Assert.That(game.Interface.OpeningPageIndex,Is.EqualTo(0));Assert.That(game.Interface.OpeningReady,Is.True,"No delay on a revisited page.");
            yield return Press(Key.E,.1f);yield return new WaitForSecondsRealtime(.9f);
            Assert.That(game.Interface.OpeningPageIndex,Is.EqualTo(1));
            yield return Press(Key.E,.1f);yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.Interface.OpeningPageIndex,Is.EqualTo(2));
            var quote=game.Interface.GetComponentsInChildren<TMP_Text>().Where(t=>t.name=="Narrative").OrderBy(t=>-t.rectTransform.anchoredPosition.y).ToArray();
            Assert.That(quote.Length,Is.EqualTo(2));
            Assert.That(quote[0].text,Does.StartWith("\u201C"));Assert.That(quote[1].text,Does.EndWith("\u201D"),"The voice's words in quotation marks.");
            Assert.That(quote.All(q=>q.font!=null && q.font.name.ToLowerInvariant().Contains("italic")),Is.True,"Italic.");
            Assert.That(game.Interface.GetComponentsInChildren<Image>().Count(i=>i.name.StartsWith("Quote rule")),Is.EqualTo(2),"Decorative rules kept.");
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="to Begin"),Is.True,"Hold [Enter] to Begin.");
            while(!game.Interface.OpeningReady) yield return null;
            Capture("PlaytestOpeningQuote",1280,720);
            // Releasing early cancels the hold.
            Assert.That(GameInterface.OpeningHoldDuration,Is.EqualTo(.5f).Within(.01f),"A brief, deliberate hold.");
            yield return Press(Key.E,.2f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("opening"));Assert.That(game.Interface.OpeningHoldProgress,Is.EqualTo(0),"Early release cancels.");
            Keys(Key.E);yield return new WaitForSecondsRealtime(.25f);Capture("PlaytestOpeningHold",1280,720);
            Assert.That(game.Interface.OpeningHoldProgress,Is.GreaterThan(.2f).And.LessThan(1f),"Visible hold progress.");
            yield return new WaitForSecondsRealtime(.6f);Keys();yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("entry"));Capture("PlaytestOpeningReveal",1280,720);
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.That(game.Interface.IsModal,Is.False);
            // Revisiting from the Tutorial Log ends with Hold [Enter] to Resume and returns to play.
            game.Interface.TutorialLog();yield return null;Click("Replay introduction");yield return new WaitForSecondsRealtime(.7f);
            Assert.That(game.Interface.OpeningReady,Is.True,"Replayed pages were already read.");
            yield return Press(Key.Escape,.1f);yield return null;yield return null;
            Assert.That(game.Interface.IsModal,Is.False,"Escape leaves a replay.");
        }

        [UnityTest,Timeout(180000)] public IEnumerator Presentation_HudJournalChamberAscentAndEnding()
        {
            // Gameplay HUD, planned-route overlay, notification and prompt, composited as in the player.
            game.ObserveRoutes(1);var plan=game.Interface.PlannedRoute;Assert.That(plan.Add(16,game.Knowledge,1),Is.True);
            int last=16;foreach(int next in new[]{4,17,11}) {game.ObserveRoutes(last);Assert.That(plan.Add(next,game.Knowledge,1),Is.True);last=next;}
            game.Interface.Journal(4);yield return null;Click("Toggle route overlay");game.Interface.Close();
            yield return null;yield return null;yield return null;Assert.That(plan.Visible,Is.True);
            // vertical connector lines (no chevrons), centred, behind the discs, with no gaps.
            Assert.That(game.Interface.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Down route arrow"),Is.False,"Arrow replaced.");
            var lines=game.Interface.GetComponentsInChildren<Image>().Where(i=>i.name=="Route connector").Select(i=>i.rectTransform).ToArray();
            var discs=game.Interface.GetComponentsInChildren<Image>().Where(i=>i.name.StartsWith("Planned floor ")).Select(i=>i.rectTransform).ToArray();
            var halo=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Next destination halo").rectTransform;
            Assert.That(lines.Length,Is.EqualTo(discs.Length-1));
            for(int i=0;i<lines.Length;i++)
            {
                float centreX=discs[i].anchoredPosition.x+discs[i].rect.width/2;
                Assert.That(lines[i].anchoredPosition.x+lines[i].rect.width/2,Is.EqualTo(centreX).Within(.01f),"Line centred on the floor circles.");
                Assert.That(lines[i].GetSiblingIndex(),Is.LessThan(discs[i].GetSiblingIndex()),"Behind the circles.");
                float lineTop=-lines[i].anchoredPosition.y,lineBottom=lineTop+lines[i].rect.height;
                Assert.That(lineTop,Is.LessThanOrEqualTo(-discs[i].anchoredPosition.y+discs[i].rect.height),"Starts inside the upper circle.");
                float nextTop=i==0?-halo.anchoredPosition.y:-discs[i+1].anchoredPosition.y;
                Assert.That(lineBottom,Is.GreaterThanOrEqualTo(nextTop-.01f),"Reaches the lower circle.");
            }
            Assert.That(lines[0].GetComponent<Image>().color,Is.EqualTo(GameInterface.RouteConnectorColor),"The NEXT halo's purple.");
            Assert.That(lines[0].GetSiblingIndex(),Is.LessThan(halo.GetSiblingIndex()));
            Stage(new Vector3(0,.05f,-5.35f));Aim(Floor.Chest.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            Capture("PresentationHUDRoutePrompt",1280,720);Capture("PresentationHUDRoutePrompt",960,540);
            game.Interface.Notify("Evidence recorded","Your journal contains the new discovery.","discovery");
            yield return new WaitForSecondsRealtime(.4f);Capture("PresentationNotification",1280,720);
            game.Interface.ClearNotifications();
            yield return Use(Floor.InscriptionTablet);yield return new WaitForSecondsRealtime(.45f);
            Capture("PresentationInscription",1280,720);game.Player.PromptUI.HideReading();yield return new WaitForSecondsRealtime(.3f);
            for(int tab=0;tab<5;tab++) {game.Interface.Journal(tab);yield return null;Capture("PresentationJournal"+tab,1280,720);}
            Capture("PresentationJournal4",960,540);game.Interface.TutorialLog();yield return null;Capture("PresentationTutorialLog",1280,720);
            game.Interface.Close();yield return null;yield return null;yield return null;

            // Floor 21: one circular "21" medallion on the pilaster opposite the elevator, and a graduated void above.
            game.Interface.ClearNotifications();
            var final=game.Tower.FinalChamber;
            var medallion=final.transform.Find("Architecture/Floor 21 medallion");
            Assert.That(medallion,Is.Not.Null);Assert.That(medallion.gameObject.activeInHierarchy,Is.True);
            Assert.That(Mathf.Abs(medallion.localPosition.x),Is.LessThan(.01f),"Centred from the entrance.");
            var label=final.transform.Find("Architecture/PlaqueText").GetComponent<TMP_Text>();
            Assert.That(label.text,Is.EqualTo("21"));
            Assert.That(final.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains("Floor 21")),Is.False,"No misplaced FLOOR text remains.");
            Assert.That(final.transform.Find("Architecture/Floor 21 engraved lintel"),Is.Null);
            Stage(final.transform.position+new Vector3(0,.05f,-4.5f));Aim(final.transform.position+new Vector3(0,3.55f,5.6f));
            yield return null;yield return null;Capture("PresentationChamberMedallion",1280,720);
            Aim(final.transform.position+new Vector3(0,6.2f,3.5f));yield return null;yield return null;Capture("PresentationChamberVoid",1280,720);

            // Ascent: the 26-second Timeline keeps the 7.5 s convergence, then the Tower's Heart buildup and burst
            // ; the lift (from 10.5 s) rises along the same S-curve and never slows.
            var director=final.AscentDirector;Assert.That(director.duration,Is.EqualTo(BeneathTheVeil.Presentation.AscentTiming.Duration).Within(.01f));
            float liftAt=BeneathTheVeil.Presentation.AscentTiming.LiftStart;
            var lift=final.transform.Find("AscensionPlatform/Lift");
            var cinematic=final.GetComponentsInChildren<Camera>(true).First(c=>c.name=="CinematicCamera");
            game.Interface.CinematicStarted();director.Play();director.Pause();
            float Height(double time) {director.time=time;director.Evaluate();return lift.localPosition.y;}
            const float step=.25f;int n=Mathf.FloorToInt((BeneathTheVeil.Presentation.AscentTiming.Duration-liftAt)/step);
            float[] samples=Enumerable.Range(0,n+1).Select(i=>Height(liftAt+i*step)).ToArray();
            float[] speed=Enumerable.Range(1,n).Select(i=>(samples[i]-samples[i-1])/step).ToArray();
            for(int i=1;i<speed.Length;i++) Assert.That(speed[i],Is.GreaterThanOrEqualTo(speed[i-1]-.05f),$"Never decelerates ({liftAt+i*step:0.00}s)");
            float top=speed.Max(),mid=speed[speed.Length/2];
            Debug.Log($"[Ascent] crown height {samples[Mathf.RoundToInt(9.5f/step)]:F1} m at +9.5 s, mid speed {mid:F1} m/s, top {top:F1} m/s");
            Assert.That(mid/top,Is.InRange(.8f,.95f),"Upper bend at the midpoint near 85-90 % of top speed.");
            Assert.That(speed[0],Is.LessThan(top*.05f),"Gentle start.");
            Assert.That(top/4f,Is.GreaterThan(2.5f),"Several floors pass every second in the latter half.");
            Assert.That(samples[Mathf.RoundToInt(9.5f/step)],Is.EqualTo(96f).Within(1.5f),"Clears the crown about three times sooner.");
            foreach(float time in new[]{12f,15f,17.5f,19.5f,20.5f,22f,23.5f})
            {
                director.time=time;director.Evaluate();yield return null;director.time=time;director.Evaluate();
                Capture($"PresentationAscent_{time:00.0}s",1280,720,cinematic);
            }
            director.Stop();

            // Ending passages: cool violet, lavender with gemstone light, then luminous dawn.
            game.Interface.Ending();yield return new WaitForSecondsRealtime(.7f);Capture("PresentationEndingFromLight",1280,720);
            game.Interface.AdvanceRevelation();yield return null;
            var floors=game.Interface.GetComponentsInChildren<CanvasGroup>().Where(g=>g.name.StartsWith("Nightmare floor ")).ToArray();
            Assert.That(floors.Length,Is.EqualTo(10));Assert.That(floors.All(g=>g.alpha>.99f),Is.True,"Original floor numbers stay beneath the letters.");
            Assert.That(floors.Select(g=>g.GetComponentInChildren<TMP_Text>().text),Is.EqualTo(new[]{"14","09","07","08","20","13","01","18","05","19"}));
            Capture("PresentationEndingNightmares",1280,720);Capture("PresentationEndingNightmares",960,540);
            game.Interface.AdvanceRevelation();yield return new WaitForSecondsRealtime(.4f);game.Interface.AdvanceRevelation();yield return null;
            Capture("PresentationEndingDreams",1280,720);Capture("PresentationEndingDreams",960,540);
            game.Interface.AdvanceRevelation();yield return new WaitForSecondsRealtime(2.2f);
            Assert.That(game.Interface.EndingPassage,Is.EqualTo(2));
            Capture("PresentationEndingAwakening",1280,720);Capture("PresentationEndingAwakening",960,540);
        }

        [UnityTest] public IEnumerator Planner_ConfirmedEdgesOverlayTravelAndDeviation()
        {
            var plan=game.Interface.PlannedRoute;
            Assert.That(plan.Floors,Is.EqualTo(new[]{1}));
            Assert.That(plan.Add(16,game.Knowledge,1),Is.False,"Uninspected graph assets never supply planner choices.");
            game.ObserveRoutes(1);Assert.That(plan.Add(16,game.Knowledge,1),Is.True);
            Assert.That(plan.Add(4,game.Knowledge,1),Is.False,"Only earned edges can extend the current tail.");
            int[] tail={4,17,11,14,13};int last=16;
            foreach(int next in tail) {game.ObserveRoutes(last);Assert.That(plan.Add(next,game.Knowledge,1),Is.True);last=next;}
            var original=plan.Floors.ToArray();
            game.Interface.Journal(4);yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Plan recovery warning" && t.text.Contains(game.DepletionOutcome)),Is.True);
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Plan feasibility label" && t.text.StartsWith(game.HasCheckpoint?"Checkpoint recovery":"Journey ends")),Is.True);
            Capture("FinalPassRoutePlanner",1280,720);Capture("FinalPassRoutePlanner",960,540);
            Click("Toggle route overlay");game.Interface.Close();yield return null;yield return null;yield return null;
            Assert.That(plan.Visible,Is.True);yield return Press(Key.R,.1f);Assert.That(plan.Visible,Is.False);
            yield return Press(Key.R,.1f);Assert.That(plan.Visible,Is.True);
            Stage(game.Tower.GetArrivalPoint(1).position);
            var panel=Floor.GetComponentInChildren<ElevatorPanel>();var button=panel.Buttons.First(b=>b.Destination==16);
            Aim(button.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            var renderer=button.transform.Find("Button").GetComponent<Renderer>();
            Assert.That(renderer.sharedMaterials.All(m=>m.shader.name=="Universal Render Pipeline/Unlit"),Is.True);
            var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block,1);
            Assert.That(block.GetColor("_BaseColor").r,Is.GreaterThan(.8f));Assert.That(button.NumberLabel.color.r,Is.LessThan(.3f));
            Capture("FinalPassElevatorUnlitHover",1280,720);
            Keys(Key.E);yield return new WaitForSecondsRealtime(.18f);
            Assert.That(game.Player.Hold.Progress,Is.GreaterThan(0).And.LessThan(1));Keys();yield return new WaitForSecondsRealtime(.1f);
            yield return Ride(16);Assert.That(plan.Position,Is.EqualTo(1));Assert.That(plan.OffRoute,Is.False);
            Capture("FinalPassRouteOverlay",1280,720);
            int alternative=game.Rules.Floor(16).destinations.First(d=>d!=4);
            yield return Ride(alternative);Assert.That(plan.OffRoute,Is.True);
            Assert.That(plan.Floors,Is.EqualTo(original),"Deviation does not solve or rewrite the route.");
            game.Interface.Journal(4);yield return null;Capture("FinalPassRouteOffPlan",1280,720);
            Click("Clear route");Assert.That(plan.Floors,Is.EqualTo(new[]{game.CurrentFloor}));Assert.That(plan.OffRoute,Is.False);
            game.ObserveRoutes(game.CurrentFloor);int target=game.Knowledge.Outgoing(game.CurrentFloor)[0];
            Assert.That(plan.Add(target,game.Knowledge,game.CurrentFloor),Is.True);plan.Undo();Assert.That(plan.RemainingLegs,Is.EqualTo(0));
        }

        private Button GraphNode(int floor, int column=0)
        {
            return game.Interface.GetComponentsInChildren<Button>().First(b=>b.name.StartsWith($"Graph node {floor:00} #")
                && Mathf.RoundToInt((((RectTransform)b.transform).anchoredPosition.x+32)/150)==column);
        }
        private void GraphMenuOpen(Button node)
        {
            var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Right,
                position=RectTransformUtility.WorldToScreenPoint(null,node.transform.position)};
            ExecuteEvents.Execute(node.gameObject,data,ExecuteEvents.pointerClickHandler);
        }
        /// <summary>the readout panels' top meets the mouse instructions' top, their bottom the route buttons' bottom.</summary>
        private void AssertReadoutsSpanRightRows()
        {
            RectTransform Live(string n)=>game.Interface.GetComponentsInChildren<RectTransform>().Last(r=>r.name==n);
            var instruction=Live("Left-click instruction");var button=Live("Planner details");
            foreach(string panel in new[]{"Plan travel cost panel","Plan vitality panel"})
            {
                var p=Live(panel);
                Assert.That(p.anchoredPosition.y,Is.EqualTo(instruction.anchoredPosition.y).Within(.5f),panel+" top aligned with the instructions.");
                Assert.That(-p.anchoredPosition.y+p.rect.height,Is.EqualTo(-button.anchoredPosition.y+button.rect.height).Within(.5f),panel+" bottom aligned with the buttons.");
                // the same padding on every side; heading and value balanced vertically.
                var texts=p.GetComponentsInChildren<TMP_Text>().Select(t=>t.rectTransform).ToArray();
                float pad=GameInterface.PlannerReadoutPad;
                foreach(var t in texts)
                {
                    Assert.That(t.anchoredPosition.x,Is.GreaterThanOrEqualTo(pad-.5f),$"{panel}: {t.name} left padding.");
                    Assert.That(t.anchoredPosition.x+t.rect.width,Is.LessThanOrEqualTo(p.rect.width-pad+.5f),$"{panel}: {t.name} right padding.");
                }
                float blockTop=texts.Min(t=>-t.anchoredPosition.y),blockBottom=texts.Max(t=>-t.anchoredPosition.y+t.rect.height);
                Assert.That(blockTop,Is.EqualTo(p.rect.height-blockBottom).Within(1f),$"{panel}: vertically balanced.");
            }
            foreach(var label in Live("Plan vitality panel").GetComponentsInChildren<TMP_Text>())
            {
                label.ForceMeshUpdate();Assert.That(label.isTextOverflowing,Is.False,label.name+": readout fits its actual font.");
                Assert.That(label.textInfo.lineCount,Is.EqualTo(1),label.name+": compact readout stays on one line.");
            }
            var status=Live("Plan vitality panel").GetComponentsInChildren<TMP_Text>().FirstOrDefault(t=>t.name=="Plan feasibility label");
            if(status!=null)
            {
                var maximum=Live("Plan vitality panel").GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Plan vitality maximum").rectTransform;
                Assert.That(status.rectTransform.anchoredPosition.x,Is.GreaterThanOrEqualTo(maximum.anchoredPosition.x+maximum.rect.width+GameInterface.PlannerStatusGap-.5f),"Status clear of the HP value.");
                Assert.That(status.GetPreferredValues(status.text).x,Is.LessThanOrEqualTo(status.rectTransform.rect.width+.5f),"Status fits.");
            }
        }
        private void OpenMenuAction(string action)
        {
            var button=game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Graph menu "+action);
            Assert.That(button.enabled && button.interactable,Is.True,"The actual context-menu action is allowed.");
            button.onClick.Invoke();
        }
        private void GraphMenu(Button node,string action)
        {
            Assert.That(node.enabled && node.interactable,Is.True,"The graph occurrence accepts input.");
            var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Right,
                position=RectTransformUtility.WorldToScreenPoint(null,node.transform.position)};
            ExecuteEvents.Execute(node.gameObject,data,ExecuteEvents.pointerClickHandler);
            var button=game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Graph menu "+action);
            Assert.That(button.enabled && button.interactable,Is.True,"The actual context-menu action is allowed.");
            // anchored at the selected circle, on its own top-sorted canvas, fully on screen.
            var menu=(RectTransform)button.transform.parent;
            Assert.That(menu.GetComponent<Canvas>().overrideSorting,Is.True,"The menu renders above everything.");
            var mc=new Vector3[4];menu.GetWorldCorners(mc);var nc=new Vector3[4];((RectTransform)node.transform).GetWorldCorners(nc);
            Assert.That(Mathf.Abs((mc[0].x+mc[2].x)/2-(nc[0].x+nc[2].x)/2)<2f || mc[0].x<=20f || mc[2].x>=Screen.width-20f,Is.True,"Centred on the floor circle unless clamped on screen.");
            Assert.That(mc[0].x>=0 && mc[2].x<=Screen.width && mc[0].y>=0 && mc[2].y<=Screen.height,Is.True,"Kept on screen.");
            button.onClick.Invoke();
        }

        [UnityTest] public IEnumerator Planner_GraphSelectionHypotheticalStartAndTravelOnlyEstimates()
        {
            var plan=game.Interface.PlannedRoute;
            game.ObserveRoutes(1);int first=game.Knowledge.Outgoing(1)[0];game.ObserveRoutes(first);
            game.Interface.Journal(4);yield return null;yield return null;
            Assert.That(game.Interface.PlannerGraphNodeCount,Is.Zero,"The planner starts empty.");
            Click("Start floor 01");yield return null;yield return null;
            RectTransform R(string n)=>game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name==n);
            string T(string n)=>game.Interface.GetComponentsInChildren<TMP_Text>().First(t=>t.name==n).text;
            // two panels; the graph takes all the remaining width and the full height.
            float side=R("Discovered floors panel").rect.width,graph=R("Graph viewport").rect.width;
            Assert.That(side,Is.LessThan(400));Assert.That(graph,Is.GreaterThan(1300),"The graph takes the remaining space.");
            Assert.That(T("Discovered floors count"),Does.EndWith("/ 21 discovered"));
            Assert.That(game.Interface.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Route summary panel"),Is.False,"No separate summary panel.");
            foreach(string control in new[]{"Graph zoom out","Graph zoom percent panel","Graph zoom in","Graph recenter","Planner fullscreen"})
                Assert.That(R(control).rect.height,Is.EqualTo(44),control+" shares the toolbar height.");
            Assert.That(R("Graph zoom out").anchoredPosition.x,Is.LessThan(R("Graph zoom in").anchoredPosition.x));
            Assert.That(R("Graph recenter").anchoredPosition.x,Is.LessThan(R("Planner fullscreen").anchoredPosition.x),"Order: − % + Recenter Fullscreen.");
            Assert.That(T("Left-click instruction key"),Is.EqualTo("Left-click"));Assert.That(T("Right-click instruction key"),Is.EqualTo("Right-click"));
            // the instructions sit directly above the route buttons, exactly as wide, edges aligned.
            var leftBox=R("Left-click instruction");var rightBox=R("Right-click instruction");
            var firstButton=R("Planner details");var lastButton=R("Toggle route overlay");
            Assert.That(leftBox.anchoredPosition.x,Is.EqualTo(firstButton.anchoredPosition.x).Within(.5f),"Left edges aligned.");
            Assert.That(rightBox.anchoredPosition.x+rightBox.rect.width,Is.EqualTo(lastButton.anchoredPosition.x+lastButton.rect.width).Within(.5f),"Right edges aligned.");
            Assert.That(-leftBox.anchoredPosition.y+leftBox.rect.height,Is.LessThan(-firstButton.anchoredPosition.y-12),"A clear gap above the buttons.");
            Assert.That(leftBox.anchoredPosition.y,Is.EqualTo(rightBox.anchoredPosition.y).Within(.5f),"Side by side.");
            AssertReadoutsSpanRightRows();
            Assert.That(game.Interface.PlannerDetailsShown,Is.False);
            Click("Planner details");yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Start floor status" && t.text.Contains("CURRENT")),Is.True);
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains("White rim")),Is.False);
            Assert.That(R("Undo route").GetComponent<Button>().interactable,Is.False);
            Assert.That(game.Interface.PlannerGraphNodeCount,Is.EqualTo(4),"Only the anchor and its discovered destinations appear initially.");
            GraphMenu(GraphNode(1),"Set as Start");yield return null;
            GraphMenu(GraphNode(first,1),"Set as Destination");yield return null;
            Assert.That(plan.Floors,Is.EqualTo(new[]{1,first}));
            GraphNode(first,1).onClick.Invoke();yield return null;
            Assert.That(game.Interface.PlannerGraphNodeCount,Is.EqualTo(7),"One click expands just one discovered level.");
            Assert.That(T("Plan starting vitality"),Is.EqualTo(game.Vitality.ToString()));
            Assert.That(T("Plan vitality"),Is.EqualTo((game.Vitality-game.Rules.travelCost).ToString()));
            Assert.That(R("Undo route").GetComponent<Button>().interactable,Is.True);
            Capture("PlannerTwoColumn",1280,720);
            Click("Start floor "+first.ToString("00"));yield return null;yield return null;
            Assert.That(plan.Floors,Is.EqualTo(new[]{1,first}),"Re-anchoring preserves the selected route.");
            int next=game.Knowledge.Outgoing(first)[0];
            GraphMenu(GraphNode(first),"Set as Start");yield return null;
            GraphMenu(GraphNode(next,1),"Set as Destination");yield return null;
            Assert.That(plan.Hypothetical,Is.True);Assert.That(plan.Floors,Is.EqualTo(new[]{first,next}));
            Assert.That(T("Hypothetical tag label"),Is.EqualTo("HYPOTHETICAL ROUTE"));
            Assert.That(T("Plan starting vitality label"),Does.Contain("assumed"));
            Assert.That(T("Plan starting vitality"),Is.EqualTo(game.Rules.maximumVitality.ToString()));
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Start floor status" && t.text=="CURRENT FLOOR"),Is.True,"The real floor stays labelled, distinct from the selected one.");
            Capture("PlannerHypothetical",1280,720);
            plan.CheckPosition(1);Assert.That(plan.Hypothetical,Is.True,"Not tracked away from its start.");
            plan.Arrive(1,first);Assert.That(plan.Hypothetical,Is.False,"Tracking begins on reaching the start.");
            Assert.That(plan.OffRoute,Is.False);
            game.ObserveRoutes(17);game.Interface.Journal(4);yield return null;
            Click("Start floor 21");yield return null;yield return null;
            Assert.That(GraphNode(21),Is.Not.Null,"A discovered final chamber can also anchor backward planning.");
            Assert.That(GraphNode(17,-1),Is.Not.Null);
            var recenter=R("Graph recenter").GetComponentInChildren<TMP_Text>();recenter.ForceMeshUpdate();
            Assert.That(recenter.textInfo.lineCount,Is.EqualTo(1),"Recenter fits on one line at the design size.");
            Capture("PlannerFinalChamberAnchor",1280,720);
        }

        [UnityTest] public IEnumerator Planner_BackwardCyclesPanZoomUndoAndInvalidDirections()
        {
            // Earn a real directed cycle: 1 -> 7 -> 8 -> 3 -> 6 -> 1.
            foreach(int f in new[]{1,7,8,3,6}) game.ObserveRoutes(f);
            game.Interface.Journal(4);yield return null;yield return null;
            Click("Start floor 01");yield return null;yield return null;
            var ui=game.Interface;var plan=ui.PlannedRoute;
            int hp=game.Vitality;var visits=game.Knowledge.Visited.ToArray();
            GraphMenu(GraphNode(6,-1),"Set as Start");yield return null;
            GraphMenu(GraphNode(7,1),"Set as Destination");yield return null;
            Assert.That(plan.Floors,Is.EqualTo(new[]{6,1,7}),"Incoming branches travel toward the anchor, then outgoing branches travel away.");
            Assert.That(plan.Hypothetical,Is.True);
            GraphMenu(GraphNode(7,1),"Set as Start");yield return null;
            GraphMenu(GraphNode(6,-1),"Set as Destination");yield return null;
            Assert.That(ui.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Plan recovery warning" && t.text.Contains("No elevator route")),Is.True,"Invalid direction has a visible explanation.");
            Click("Clear route");yield return null;
            Assert.That(ui.PlannerGraphNodeCount,Is.Zero,"Clear empties the planner completely.");
            Assert.That(plan.Floors.Count,Is.EqualTo(1));Assert.That(plan.Visible,Is.False,"No route HUD after Clear.");
            Assert.That(ui.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="Select a floor to begin planning."),Is.True);
            Assert.That(game.Knowledge.Outgoing(1).Length,Is.GreaterThan(0),"Clearing never erases discoveries.");
            Click("Start floor 01");yield return null;
            // Direct-reach badges: Floor 01's discovered destinations (7) carry the footprints badge; legend explains it.
            Assert.That(GraphNode(7,1).transform.Find("Direct reach badge"),Is.Not.Null);
            Assert.That(GraphNode(1).transform.Find("Direct reach badge"),Is.Null);
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Direct reach legend"),Is.True);
            // Fullscreen keeps the graph state and returns without loss.
            int nodes=ui.PlannerGraphNodeCount;
            Click("Planner fullscreen");yield return null;
            Assert.That(ui.PlannerFullscreen,Is.True);Assert.That(ui.PlannerGraphNodeCount,Is.EqualTo(nodes));
            AssertReadoutsSpanRightRows();
            Capture("PlannerFullscreen",1280,720);
            yield return Press(Key.Escape,.1f);
            Assert.That(ui.PlannerFullscreen,Is.False);Assert.That(ui.CurrentScreen,Is.EqualTo("journal"));
            GraphNode(7,1).onClick.Invoke();yield return null;
            GraphNode(8,2).onClick.Invoke();yield return null;
            GraphNode(3,3).onClick.Invoke();yield return null;
            GraphNode(6,4).onClick.Invoke();yield return null;
            var duplicate=GraphNode(1,5);
            Assert.That(GraphNode(1).GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Occurrence number" && t.text=="1"),Is.True);
            Assert.That(duplicate.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Occurrence number" && t.text=="2"),Is.True);
            GraphMenu(GraphNode(1),"Set as Start");yield return null;
            GraphMenu(GraphNode(1,5),"Set as Destination");yield return null;
            Assert.That(plan.Floors,Is.EqualTo(new[]{1,7,8,3,6,1}),"Repeated floor occurrences remain a valid cycle.");
            Assert.That(ui.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Plan vitality").text,Is.EqualTo("0"));
            Assert.That(ui.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Plan feasibility label").text,Does.StartWith(game.HasCheckpoint?"Checkpoint recovery":"Journey ends"),"Exactly zero HP is infeasible; no healing is assumed.");
            Click("Graph zoom out");yield return null;
            var content=ui.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Graph content");
            var view=(RectTransform)content.parent;var journalScroll=view.GetComponentInParent<ScrollRect>();
            Vector2 scrollBefore=journalScroll.content.anchoredPosition;
            Vector2 cursor=RectTransformUtility.WorldToScreenPoint(null,content.TransformPoint(new Vector3(65,-20,0)));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(content,cursor,null,out Vector2 before);
            var data=new PointerEventData(EventSystem.current){position=cursor,scrollDelta=Vector2.up};
            ExecuteEvents.Execute(view.gameObject,data,ExecuteEvents.scrollHandler);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(content,cursor,null,out Vector2 after);
            Assert.That(Vector2.Distance(before,after),Is.LessThan(.1f),"Wheel zoom keeps the graph point beneath the cursor fixed.");
            Assert.That(journalScroll.content.anchoredPosition,Is.EqualTo(scrollBefore),"Graph zoom does not scroll the Journal.");
            Vector2 old=content.anchoredPosition;data.delta=new Vector2(60,25);
            ExecuteEvents.Execute(view.gameObject,data,ExecuteEvents.beginDragHandler);
            ExecuteEvents.Execute(view.gameObject,data,ExecuteEvents.dragHandler);
            Assert.That(Vector2.Distance(old,content.anchoredPosition),Is.GreaterThan(20));
            Click("Graph recenter");yield return null;
            Assert.That(content.localScale.x,Is.EqualTo(1));
            Assert.That(content.anchoredPosition,Is.EqualTo(new Vector2(view.rect.width/2,-view.rect.height/2)));
            Capture("PlannerBranchingCycles",1280,720);
            GraphMenu(GraphNode(6,4),"Collapse Branch");yield return null;
            Assert.That(ui.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("Graph node 01 #") && b.name!="Graph node 01 #0"),Is.False);
            Assert.That(plan.Floors,Is.EqualTo(new[]{1}),"Collapsing a selected endpoint clears the disconnected selection and summary.");
            Click("Undo route");yield return null;
            Assert.That(plan.Floors,Is.EqualTo(new[]{1,7,8,3,6,1}),"Undo restores the graph and selected route together.");
            Assert.That(game.Vitality,Is.EqualTo(hp));Assert.That(game.CurrentFloor,Is.EqualTo(1));
            Assert.That(game.Knowledge.Visited,Is.EquivalentTo(visits),"Planning never travels or visits a floor.");
        }

        [UnityTest] public IEnumerator Chest_OpenBodyCollectsAfterANewHold_AndEmptyChestsHaveNoAction()
        {
            Stage(new Vector3(0,.05f,-5.35f));var chest=Floor.Chest;
            Aim(chest.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            Keys(Key.E);yield return new WaitForSecondsRealtime(4.2f);
            Assert.That(chest.IsOpen,Is.True);Assert.That(chest.Contents.IsRevealed,Is.True);
            Assert.That(chest.Contents.IsCollected,Is.False,"A continuous E hold cannot open and collect.");
            Keys();yield return new WaitForSecondsRealtime(.12f);
            Assert.That(game.Player.Current,Is.SameAs(chest));Assert.That(chest.GetPrimaryPrompt(game.Player),Is.EqualTo("Collect gemstone"));
            Capture("FinalPassChestCollection",1280,720);
            yield return Press(Key.E,chest.Contents.GetPrimaryHoldDuration(game.Player)+.2f);
            Assert.That(game.Player.GemCarrier.Carried,Is.SameAs(chest.Contents));Assert.That(Floor.GemGuidance.IsGuiding,Is.True);
            Assert.That(chest.CanInteract(game.Player),Is.False);
            var empty=game.Tower.GetFloor(2).Chest;empty.RestoreState(true,false);
            Assert.That(empty.CanInteract(game.Player),Is.False);
        }

        [UnityTest] public IEnumerator FinalPass_InscriptionNotificationsAndUnknownGemLinks()
        {
            Stage(new Vector3(0,.05f,-5.35f));yield return Use(Floor.InscriptionTablet);
            yield return new WaitForSecondsRealtime(.4f);
            var reading=game.Player.PromptUI.GetComponentsInChildren<CanvasGroup>().First(g=>g.name=="ReadingPanel");
            Assert.That(reading.GetComponent<RectTransform>().rect.size,Is.EqualTo(new Vector2(1000,510)));
            Assert.That(game.Player.PromptUI.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Inscription source" && t.text=="Floor 01"),Is.True);
            Assert.That(game.Player.PromptUI.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Recorded in journal"),Is.True);
            Capture("FinalPassInscriptionUnknown",1280,720);Capture("FinalPassInscriptionUnknown",960,540);
            game.Knowledge.Observe("i:1",false,"Targeted popup identity verification.");yield return null;
            Assert.That(game.Player.PromptUI.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Established identity" && t.text=="Night"),Is.True);
            Capture("FinalPassInscriptionVerified",1280,720);
            // A frame after the capture, so its render time does not count toward the fade.
            yield return null;
            game.Player.PromptUI.HideReading();yield return new WaitForSecondsRealtime(.08f);
            Assert.That(reading.alpha,Is.GreaterThan(0).And.LessThan(1));
            yield return new WaitForSecondsRealtime(.2f);Assert.That(reading.alpha,Is.EqualTo(0));
            game.Interface.ClearNotifications();game.Interface.Notify("Evidence recorded","Your journal contains the new discovery.","discovery");
            game.Interface.Notify("Evidence recorded","Your journal contains the new discovery.","discovery");
            // notices wait while the current floor's identity reveal (started by the verification above) plays.
            for(float t=0;t<6 && !game.Interface.GetComponentsInChildren<CanvasGroup>().Any(g=>g.name=="Notification discovery" && g.alpha>.99f);t+=Time.unscaledDeltaTime) yield return null;
            var notices=game.Interface.GetComponentsInChildren<CanvasGroup>().Where(g=>g.name=="Notification discovery").ToArray();
            Assert.That(notices.Length,Is.EqualTo(1));Assert.That(notices[0].alpha,Is.EqualTo(1).Within(.01f));
            Capture("FinalPassNotification",1280,720);
            yield return new WaitForSecondsRealtime(3.85f);
            Assert.That(notices[0].alpha,Is.GreaterThan(.4f).And.LessThan(.95f));
            yield return new WaitForSecondsRealtime(1.0f);
            Assert.That(game.Interface.GetComponentsInChildren<CanvasGroup>().Any(g=>g.name=="Notification discovery"),Is.False,"No duplicate notice remains queued.");
            game.Knowledge.Observe("g:1",true,"Confirmed presence; gemstone identity not yet known.");
            game.Interface.Journal(1);yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Unresolved gemstone locations"),Is.True);
            Capture("FinalPassUnknownGemLocations",1280,720);
            Click("Floor 01");yield return new WaitForSecondsRealtime(.4f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("journal"));Assert.That(game.CurrentFloor,Is.EqualTo(1));
        }

        [UnityTest,Timeout(60000)] public IEnumerator Planner_IntroductionFocusBackAndReplay()
        {
            var ui=game.Interface;GameInterface.GuideReadingDelay=.2f;
            game.Read(1);game.ObserveRoutes(1);ui.ClearNotifications();
            ui.RestoreGuide(GameInterface.PSelectCurrent+1);yield return null;yield return null;
            yield return Press(Key.J,.1f);yield return null;yield return null;
            Assert.That(ui.JournalTab,Is.EqualTo(4));
            if(ui.GuideTyping) yield return Press(Key.E,.04f);
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(ui.GuideStep,Is.Zero,"The left display is introduced before selecting a floor.");
            Assert.That(ui.GuideHighlightName,Is.EqualTo("Discovered floors panel"));
            Assert.That(ui.GuideSpotlightAlpha,Is.EqualTo(GameInterface.GuideSpotlightDim).Within(.015f));
            Assert.That(ui.GuideAttentionTarget,Is.EqualTo("Guide key E"),"The manual observation points to E while its highlighted panel stays visible.");
            Capture("GuideRouteFirstFocus",1280,720);
            yield return Press(Key.Q,.08f);
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PPlannerOpen));
            yield return GuideContinue(GameInterface.PSelectCurrent);
            if(ui.GuideStep==0) yield return GuideObserve("Route introduction after going Back");
            Assert.That(ui.GuideStep,Is.EqualTo(1));
            Assert.That(ui.GuideAttentionTarget,Is.Empty,"No arrow above Left-click.");
            Capture("GuideRouteSelectAfterIntro",1280,720);
            ui.StopGuide();yield return null;
            Assert.That(ui.GuideSpotlightAlpha,Is.Zero,"Stopping or skipping restores normal brightness.");
            ui.RestoreGuide(GameInterface.PSelectCurrent+1);yield return null;yield return null;
            Assert.That(ui.GuideStep,Is.Zero,"Replaying begins with the explanation again.");
            ui.StopGuide();ui.Close();
        }

        [UnityTest,Timeout(60000)] public IEnumerator Input_PressFeedbackRetriggersAndLeavesHoldFillsAlone()
        {
            var cap=InterfaceElements.FramedPanel("Test press key",game.Interface.transform,20,20,70,42,InterfaceElements.Surface);
            KeyPressFeedback.Bind(cap,"H");
            var feedback=cap.GetComponent<KeyPressFeedback>();
            for(int i=0;i<3;i++)
            {
                yield return Press(Key.H,.035f);
                Assert.That(feedback.Illumination,Is.GreaterThan(0),"A fresh press lights the whole cap.");
                yield return new WaitForSecondsRealtime(.18f);
                Assert.That(feedback.Illumination,Is.Zero,"No stuck illumination, including after repeats.");
            }
            KeyPressFeedback.Bind(cap,"H",true);
            Assert.That(feedback.enabled,Is.False,"Held actions keep their progressive fill.");
            Assert.That(cap.transform.Find("Press feedback").GetComponent<Image>().enabled,Is.False);
            Object.Destroy(cap.gameObject);
        }

        [UnityTest,Timeout(60000)] public IEnumerator Architecture_SignsAndPillarJointsAcrossFloors()
        {
            foreach(int number in new[]{1,5,9,17,20})
            {
                var floor=game.Tower.GetFloor(number);
                var sign=floor.transform.Find("ElevatorUnit/Tympanum/FloorNumber")?.GetComponent<TMP_Text>();
                if(sign==null) sign=floor.GetComponentsInChildren<TMP_Text>(true).First(t=>t.name=="FloorNumber" && t.transform.parent.name=="Tympanum");
                sign.ForceMeshUpdate(true,true);
                var localTop=floor.transform.InverseTransformPoint(sign.transform.TransformPoint(sign.textBounds.max));
                Assert.That(localTop.y,Is.LessThan(3.4f),$"Floor {number}: clear of the ceiling.");
                Stage(floor.transform.position+new Vector3(0,.05f,-5.1f));Aim(sign.transform.position);yield return null;yield return null;
                Capture("RefinedSign"+number,1280,720);
                Stage(floor.transform.position+new Vector3(3.5f,.05f,0));Aim(floor.transform.TransformPoint(new Vector3(5.6f,2.3f,0)));yield return null;yield return null;
                Capture("RefinedPillars"+number,1280,720);
            }
#if UNITY_EDITOR
            var pilaster=UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Game/Art/Models/Architecture/Mesh_Pilaster.asset");
            var sector=UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Game/Art/Models/Architecture/Mesh_SectorPillar.asset");
            foreach(var mesh in new[]{pilaster,sector})
            {
                Assert.That(mesh.bounds.min.y,Is.LessThanOrEqualTo(-.4f),"A joint passes through the slab.");
                Assert.That(mesh.bounds.max.y-mesh.bounds.min.y,Is.GreaterThanOrEqualTo(4f-.002f),"Consecutive floor columns meet.");
            }
#endif
        }

        [UnityTest] public IEnumerator TitleScreen_SanctuaryRightMenuPreservesNavigationAndResume()
        {
            var ui=game.Interface;var pose=game.Player.transform.position;
            int restored=game.RestoredCount;
            ui.MainMenu();yield return new WaitForSecondsRealtime(.8f);
            var title=ui.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Game title");
            Assert.That(title.rectTransform.anchoredPosition.x+title.rectTransform.rect.width/2,Is.EqualTo(1450).Within(1));
            foreach(var button in ui.GetComponentsInChildren<Button>())
            {
                var r=(RectTransform)button.transform;
                Assert.That(r.anchoredPosition.x+r.rect.width/2,Is.EqualTo(1450).Within(1),button.name+": right-side aligned stack.");
            }
            var backdrop=ui.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Dedicated title background");
            var selected=ui.GetComponentsInChildren<Button>().First(b=>b.name=="New game");
            Assert.That(selected.image.color.a*selected.image.canvasRenderer.GetColor().a,Is.InRange(.5f,.7f),"Visible translucency survives button state transitions.");
            Assert.That((Color32)selected.GetComponentInChildren<TMP_Text>().color,Is.EqualTo((Color32)Color.white),"Selected text renders white.");
            Assert.That(selected.transform.Find("Button focus glow").GetComponent<Image>().color.a,Is.LessThan(.015f));
            Assert.That(ui.transform.Find("Title glow"),Is.Null);
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Title glow"),Is.False,"No title halo.");
            Assert.That(selected.transform.Find("Button curved sheen"),Is.Null,"Clean selected surface has no decorative swoosh.");
            Assert.That(selected.transform.Find("Button focus glow").GetComponent<Image>().color.a,Is.GreaterThan(0));
            Assert.That(backdrop.GetComponent<CanvasGroup>().blocksRaycasts,Is.False);
            Assert.That(ui.GetComponentsInChildren<RawImage>().Length,Is.Zero,"No embedded sanctuary picture.");
            Assert.That(ui.TitleSceneCamera,Is.Not.Null);Assert.That(ui.TitleSceneCamera.enabled,Is.True);
            Assert.That(game.RestoredCount,Is.EqualTo(restored),"The visual preview never restores a gameplay sanctuary.");
            var source=game.Tower.Floors.First(f=>f.Sanctuary!=null && f.Sanctuary.Gemstone.DisplayName.Contains("Diamond")).Sanctuary;
            Assert.That(source.transform.InverseTransformPoint(ui.TitleSceneCamera.transform.position).x,Is.LessThan(0),"Actual camera uses the opposite three-quarter side, without flipping an image.");
            Assert.That(ui.TitleSceneCamera.fieldOfView,Is.EqualTo(48).Within(.01f),"Preserved zoom.");
            Capture("MenuUiPolish",1280,720,ui.TitleSceneCamera);Capture("MenuUiPolish",1920,1200,ui.TitleSceneCamera);Capture("MenuUiPolish",960,540,ui.TitleSceneCamera);
            var stars=backdrop.GetComponentsInChildren<RectTransform>().Where(r=>r.name=="Title star").ToArray();
            var positions=stars.Select(r=>r.anchoredPosition).ToArray();
            Assert.That(stars.Length,Is.EqualTo(48));
#if UNITY_EDITOR
            var listener=Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).First(a=>a.isActiveAndEnabled);
            var menuRecording=listener.gameObject.AddComponent<CinematicPlaybackRecorder>();
            menuRecording.Begin(ui.TitleSceneCamera,"Logs/MenuUiPolish/MenuMotion.mp4",true);
            try{yield return new WaitForSecondsRealtime(3);}
            finally{menuRecording.Finish();Object.Destroy(menuRecording);}
#else
            yield return new WaitForSecondsRealtime(3);
#endif
            Assert.That(Time.timeScale,Is.Zero);
            Assert.That(stars.Select((r,i)=>Vector2.Distance(r.anchoredPosition,positions[i])).Min(),Is.GreaterThan(35),"Ambient motion remains clearly visible while gameplay is paused.");
            Capture("MenuUiPolishMotion",1280,720,ui.TitleSceneCamera);
            var menuTitlePosition=title.rectTransform.anchoredPosition;
            Rect RenderedBounds(RectTransform rect)
            {
                Canvas.ForceUpdateCanvases();
                var canvas=rect.GetComponentInParent<Canvas>().rootCanvas;var corners=new Vector3[4];rect.GetWorldCorners(corners);
                Vector2 View(Vector3 point)=>canvas.renderMode==RenderMode.ScreenSpaceOverlay?(Vector2)point/new Vector2(Screen.width,Screen.height):(Vector2)canvas.worldCamera.WorldToViewportPoint(point);
                var lo=View(corners[0]);var hi=View(corners[2]);return Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
            }
            var titleBounds=RenderedBounds(title.rectTransform);var buttonBounds=RenderedBounds((RectTransform)selected.transform);
            int originalMenuLayer=selected.gameObject.layer;
            var originalTint=selected.image.canvasRenderer.GetColor();
            var originalLabel=selected.GetComponentInChildren<TMP_Text>().color;
            var originalRim=selected.GetComponent<FrameBorder>().effectColor;
#if UNITY_EDITOR
            var modalRecording=listener.gameObject.AddComponent<CinematicPlaybackRecorder>();
            modalRecording.Begin(ui.TitleSceneCamera,"Logs/MenuUiPolish/MenuModals.mp4",true);
#endif
            try
            {
            foreach(string modalButton in new[]{"Exit","New game"})
            {
                Click(modalButton);yield return new WaitForSecondsRealtime(.4f);
                Assert.That(ui.CurrentScreen,Is.EqualTo("confirm"));Assert.That(ui.TitleModalBackgroundActive,Is.True);
                Assert.That(title.gameObject.activeInHierarchy,Is.True,"The same menu objects remain alive behind the modal.");
                Assert.That(selected.IsInteractable(),Is.False,"Background navigation is disabled.");
                Assert.That((Color32)selected.image.canvasRenderer.GetColor(),Is.EqualTo((Color32)originalTint),"The existing button tint is preserved beneath the overlay.");
                Assert.That((Color32)selected.GetComponentInChildren<TMP_Text>().color,Is.EqualTo((Color32)originalLabel),"Text colors remain unchanged.");
                Assert.That((Color32)selected.GetComponent<FrameBorder>().effectColor,Is.EqualTo((Color32)originalRim),"Selection styling remains unchanged.");
                Capture("MenuUiPolishModal"+modalButton.Replace(" ",""),1280,720,ui.TitleSceneCamera);
                foreach(var pair in new[]{(title.rectTransform,titleBounds),((RectTransform)selected.transform,buttonBounds)})
                {
                    var actual=RenderedBounds(pair.Item1);Debug.Log($"[Title modal bounds] {pair.Item1.name}: screen {pair.Item2}, captured {actual}; screen pixels {Screen.width}x{Screen.height}");Assert.That(Vector2.Distance(actual.center,pair.Item2.center),Is.LessThan(.0001f),"Blur preserves the actual rendered position.");
                    Assert.That(Vector2.Distance(actual.size,pair.Item2.size),Is.LessThan(.0001f),"Blur preserves the actual rendered dimensions.");
                }
                Capture("MenuUiPolishModal"+modalButton.Replace(" ",""),1280,720,ui.TitleSceneCamera);
                var during=stars[0].anchoredPosition;yield return new WaitForSecondsRealtime(.7f);
                Assert.That(Vector2.Distance(stars[0].anchoredPosition,during),Is.GreaterThan(10),"Modal blur does not freeze the background.");
                Click("Cancel");yield return null;Assert.That(ui.TitleModalBackgroundClosing,Is.True,"Blur and dim leave smoothly.");
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(ui.TitleModalBackgroundActive,Is.False);Assert.That(ui.MenuBlurActive,Is.False);
                Assert.That(selected.IsInteractable(),Is.True);
                Assert.That(title.rectTransform.anchoredPosition,Is.EqualTo(menuTitlePosition),"Menu is restored without rebuilding or repositioning.");
                Assert.That(ui.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Game title"),Is.SameAs(title));
            }
            }
            finally
            {
#if UNITY_EDITOR
                modalRecording.Finish();Object.Destroy(modalRecording);
#endif
            }
            Assert.That(selected.gameObject.layer,Is.EqualTo(originalMenuLayer),"Temporary UI capture restores the menu's original layers.");
            Assert.That(EventSystem.current.currentSelectedGameObject.name,Is.EqualTo("New game"));
            yield return Press(Key.DownArrow,.12f);
            Assert.That(EventSystem.current.currentSelectedGameObject.name,Is.EqualTo("Continue"));
            yield return Press(Key.Enter,.12f);yield return null;
            Assert.That(ui.CurrentScreen,Is.EqualTo(""));Assert.That(backdrop.gameObject.activeSelf,Is.False);Assert.That(ui.TitleSceneCamera.enabled,Is.False);
            Assert.That(Vector3.Distance(game.Player.transform.position,pose),Is.LessThan(.1f));
            ui.MainMenu();yield return null;Click("Settings");yield return null;
            Assert.That(backdrop.gameObject.activeSelf,Is.True,"Settings opened from title screen keeps the spoiler-free background.");
            yield return Press(Key.Escape,.1f);Assert.That(ui.CurrentScreen,Is.EqualTo("main"));
            Click("How to play");yield return null;Assert.That(backdrop.gameObject.activeSelf,Is.True);
        }

        [UnityTest,Timeout(60000)] public IEnumerator Audio_FootstepsAreClearlyAudibleInTheMixedOutput()
        {
            var settings=game.Interface.GetComponent<GameSettings>();
            var saved=new[]{settings.Master,settings.Music,settings.Ambience,settings.Effects};
            // The game's default audio settings.
            settings.Set("master",.8f);settings.Set("music",.8f);settings.Set("ambience",.75f);settings.Set("effects",.85f);
            var feet=game.Player.GetComponent<BeneathTheVeil.Player.StoneFootsteps>();
            var listener=Object.FindFirstObjectByType<AudioListener>();Assert.That(listener,Is.Not.Null);Assert.That(listener.enabled,Is.True);
            Assert.That(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l=>l.isActiveAndEnabled),Is.EqualTo(1),"Exactly one active listener.");
            Assert.That(AudioListener.pause,Is.False);Assert.That(AudioListener.volume,Is.EqualTo(.8f).Within(.01f));
            var source=game.Player.GetComponentsInChildren<AudioSource>().First(a=>a.name=="Stone footsteps SFX");
            Assert.That(source.spatialBlend,Is.EqualTo(0),"2D: no distance attenuation.");Assert.That(source.mute,Is.False);Assert.That(source.enabled,Is.True);
            Assert.That(source.volume, Is.EqualTo(BeneathTheVeil.Player.StoneFootsteps.BaseVolume).Within(.01f));
            Assert.That(AudioRouting.IsRoutedTo(source, AudioBus.Effects), Is.True);
            AssertMixerGain("EffectsVolume", .85f);
            Assert.That(20*Mathf.Log10(BeneathTheVeil.Player.StoneFootsteps.BaseVolume/.7f),Is.EqualTo(-5).Within(.001f),"Same -5 dB mix trim for every walk/run variation.");
            Assert.That(feet.UsesRecordedClips,Is.True);
            // a gentle low-pass on the footsteps alone.
            Assert.That(feet.Softener,Is.Not.Null);Assert.That(feet.Softener.cutoffFrequency,Is.EqualTo(BeneathTheVeil.Player.StoneFootsteps.SoftenCutoff).Within(.5f));
            Assert.That(feet.Softener.name,Is.EqualTo("Stone footsteps SFX"),"Only the footstep source is filtered (its own object).");
            var probe=listener.gameObject.AddComponent<AudioOutputProbe>();
            try
            {
                Stage(new Vector3(-4.6f,.05f,-1.8f));Aim(new Vector3(-4.6f,1.67f,4));yield return new WaitForSecondsRealtime(.4f);
                probe.ResetPeak();yield return new WaitForSecondsRealtime(1.2f);
                float idle=probe.MaxWindowRms;int idleCallbacks=probe.Callbacks;
                if(idleCallbacks==0) Assert.Inconclusive("The audio system is not running in this session (no DSP callbacks).");
                int before=feet.PlayedCount;probe.ResetPeak();
                Keys(Key.W);yield return new WaitForSecondsRealtime(1f);Keys();yield return new WaitForSecondsRealtime(.35f);
                float walk=probe.MaxWindowRms;int walkSteps=feet.PlayedCount-before;
                Stage(new Vector3(-4.6f,.05f,-1.8f));yield return new WaitForSecondsRealtime(.6f);
                before=feet.PlayedCount;probe.ResetPeak();
                Keys(Key.W,Key.LeftShift);yield return new WaitForSecondsRealtime(.8f);Keys();yield return new WaitForSecondsRealtime(.35f);
                float run=probe.MaxWindowRms;int runSteps=feet.PlayedCount-before;
                float Db(float x)=>20*Mathf.Log10(Mathf.Max(1e-6f,x));
                Debug.Log($"[Footsteps audio] idle {Db(idle):0.0} dB, walking {Db(walk):0.0} dB ({walkSteps} steps), sprinting {Db(run):0.0} dB ({runSteps} steps); callbacks {idleCallbacks}.");
                Assert.That(walkSteps,Is.GreaterThan(0));Assert.That(runSteps,Is.GreaterThan(0));
                Assert.That(Db(walk)-Db(idle),Is.GreaterThanOrEqualTo(3f),"Quieter footsteps still add clearly measurable energy above the atmosphere at default settings.");
                // This is mixed listener output: changing music/ambience phases can reverse its walk/run ranking.
                // Both gaits must remain audible; the same exact source trim preserves their original relative gains.
                Assert.That(Db(run)-Db(idle),Is.GreaterThanOrEqualTo(3f),"Quieter sprint steps remain audible over the atmosphere.");
                Assert.That(run,Is.LessThan(1f),"No clipping.");
            }
            finally
            {
                Object.Destroy(probe);
                settings.Set("master",saved[0]);settings.Set("music",saved[1]);settings.Set("ambience",saved[2]);settings.Set("effects",saved[3]);
            }
        }

        [UnityTest] public IEnumerator FinalPass_CabinChamberAndGroundedFootsteps()
        {
            var feet=game.Player.GetComponent<BeneathTheVeil.Player.StoneFootsteps>();Assert.That(feet,Is.Not.Null);
            Stage(new Vector3(-4.6f,.05f,-1.8f));Aim(new Vector3(-4.6f,1.67f,4));yield return new WaitForSecondsRealtime(.15f);
            int initial=feet.PlayedCount;
            yield return Press(Key.W,.85f);int walking=feet.PlayedCount-initial;Assert.That(walking,Is.GreaterThan(0));
            // the recorded tile clips (walk set while walking).
            Assert.That(feet.UsesRecordedClips,Is.True,"Footsteps - Essentials tile clips in use.");
            Assert.That(feet.LastWasSprint,Is.False);Assert.That(feet.LastClip.name,Does.StartWith("Footsteps_Tile_Walk_"));
            Stage(new Vector3(-4.6f,.05f,-1.8f));int before=feet.PlayedCount;yield return new WaitForSecondsRealtime(.15f);
            Assert.That(feet.PlayedCount,Is.EqualTo(before),"Teleporting produces no steps.");
            Keys(Key.W,Key.LeftShift);yield return new WaitForSecondsRealtime(.65f);Keys();yield return new WaitForSecondsRealtime(.1f);
            Assert.That(feet.PlayedCount-before,Is.GreaterThanOrEqualTo(2),"Sprinting uses a faster cadence.");
            Assert.That(feet.LastWasSprint,Is.True);Assert.That(feet.LastClip.name,Does.StartWith("Footsteps_Tile_Run_"));
            before=feet.PlayedCount;yield return new WaitForSecondsRealtime(.5f);Assert.That(feet.PlayedCount,Is.EqualTo(before));
            game.Interface.Pause();yield return Press(Key.W,.5f);Assert.That(feet.PlayedCount,Is.EqualTo(before));
            game.Interface.Close();yield return null;yield return null;yield return null;
            var settings=game.Interface.GetComponent<GameSettings>();float effects=settings.Effects;settings.Set("effects",0);
            var source=game.Player.GetComponentsInChildren<AudioSource>().First(a=>a.name=="Stone footsteps SFX");
            Assert.That(source.volume, Is.EqualTo(BeneathTheVeil.Player.StoneFootsteps.BaseVolume).Within(.01f));
            AssertMixerGain("EffectsVolume", 0f); settings.Set("effects", effects);
            Stage(new Vector3(0,.05f,-7.15f));Aim(new Vector3(0,2.6f,-6.1f));yield return null;yield return null;
            Capture("FinalPassCabDoorArch",1280,720);
            Stage(new Vector3(0,.05f,-6.45f));Aim(new Vector3(0,1.9f,-7.95f));yield return null;yield return null;
            Capture("FinalPassCabInterior",1280,720);
            Stage(new Vector3(0,.05f,-4.6f));Aim(new Vector3(0,2.55f,-6.1f));yield return null;yield return null;
            Capture("FinalPassCabExterior",1280,720);
            foreach(var panel in game.Tower.GetComponentsInChildren<ElevatorPanel>(true))
            {
                Assert.That(panel.Buttons.Length,Is.EqualTo(21));
                Assert.That(panel.Buttons.All(b=>b.transform.Find("Button").GetComponent<Renderer>().sharedMaterials.All(m=>m.shader.name=="Universal Render Pipeline/Unlit")),Is.True);
                var cab=panel.transform.parent.Find("Cab");Assert.That(cab.GetComponents<BoxCollider>().Length,Is.EqualTo(4));
                Assert.That(cab.GetComponent<MeshRenderer>().sharedMaterials[0].GetTexture("_BaseMap"),Is.Not.Null);
            }
            // The faster ascent, after the Tower's Heart buildup (AscentTiming.Duration = 26 s, applied by ApplyTowersHeartAscent).
            var final=game.Tower.FinalChamber;Assert.That(final.AscentDirector.duration,Is.EqualTo(BeneathTheVeil.Presentation.AscentTiming.Duration).Within(.01f));
            Stage(final.transform.position+new Vector3(0,.05f,-4.5f));Aim(final.transform.position+new Vector3(1.1f,3.3f,4.5f));yield return null;yield return null;
            Capture("FinalPassChamber",1280,720);
            var monument=final.Monuments[0];Stage(monument.transform.TransformPoint(new Vector3(0,.05f,-2.4f)));
            Aim(monument.transform.TransformPoint(new Vector3(0,.8f,-.4f)));yield return null;yield return null;
            Capture("FinalPassMonumentPlaque",1280,720);
            Assert.That(final.Monuments.Count,Is.EqualTo(6));Assert.That(final.AscentDirector.playableAsset,Is.Not.Null);
        }

        [UnityTest] public IEnumerator Usability_SanctuaryParticlesReplaceCompletedGuidanceLoop()
        {
            Stage(new Vector3(0,.05f,-5.35f));yield return Use(Floor.Chest);
            yield return new WaitForSecondsRealtime(2.6f);yield return Use(Floor.Chest.Contents);
            Assert.That(Floor.GemGuidance.IsGuiding,Is.True,"The original navigation wisp is preserved before placement.");
            Stage(Floor.Sanctuary.ApproachPoint.position+Vector3.up*.05f);
            yield return Use(Floor.Sanctuary);yield return new WaitForSecondsRealtime(1.3f);
            Assert.That(Floor.GemGuidance.IsGuiding,Is.False,"Completed guidance no longer resets above the socket.");
            var ps=Floor.Sanctuary.transform.Find("Socket/SocketGem/Gemstone spiral").GetComponent<ParticleSystem>();
            Assert.That(Floor.Sanctuary.GetComponentsInChildren<ParticleSystem>(true).Count(p=>p.name=="Gemstone spiral"),Is.EqualTo(1));
            Assert.That(ps.gameObject.activeInHierarchy,Is.True);Assert.That(ps.main.loop,Is.True);
            Assert.That(ps.main.maxParticles,Is.LessThanOrEqualTo(32));
            Assert.That(ps.particleCount,Is.GreaterThan(0));
            var before=new ParticleSystem.Particle[32];int count=ps.GetParticles(before);
            game.Interface.ClearNotifications();Aim(Floor.Sanctuary.transform.position+Vector3.up*1.8f);yield return null;
            Capture("UsabilitySanctuarySpiral",1280,720);
            yield return new WaitForSecondsRealtime(.35f);
            var after=new ParticleSystem.Particle[32];int next=ps.GetParticles(after);
            int survivors=0;float rise=0;
            for(int i=0;i<count;i++) for(int j=0;j<next;j++)
                if(before[i].randomSeed==after[j].randomSeed)
                {survivors++;rise+=after[j].position.y-before[i].position.y;}
            Assert.That(survivors,Is.GreaterThan(0));Assert.That(rise/survivors,Is.GreaterThan(.02f),"Surviving particles rise continuously rather than restarting their position.");
            yield return new WaitForSecondsRealtime(6);
            Assert.That(Floor.Sanctuary.IsRestored,Is.True);Assert.That(game.Vitality,Is.EqualTo(100));
        }

        [UnityTest] public IEnumerator Usability_PickupFirstDrinking_AndTargetCancellation()
        {
            Stage(new Vector3(0,.05f,-5.35f));
            var stand=Floor.ElixirStand;Aim(stand.GetComponent<Collider>().bounds.center);
            yield return null;yield return null;
            Assert.That(stand.GetPrimaryPrompt(game.Player),Is.Null);
            Assert.That(game.Player.PromptUI.PrimaryHint.gameObject.activeSelf,Is.False);
            Assert.That(game.Player.PromptUI.SecondaryHint.gameObject.activeSelf,Is.True);
            Capture("UsabilityElixirPedestal",1280,720);
            yield return Press(Key.E,1.3f);
            Assert.That(stand.IsAvailable,Is.True);Assert.That(game.Vitality,Is.EqualTo(100));
            yield return Press(Key.F,.1f);
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.True);
            yield return Press(Key.F,.1f);Assert.That(stand.IsAvailable,Is.True);
            yield return Press(Key.F,.1f);
            Stage(new Vector3(Mathf.Sin(135*Mathf.Deg2Rad)*3.3f,.05f,Mathf.Cos(135*Mathf.Deg2Rad)*3.3f));
            Aim(game.Tower.GetFloor(2).WisdomArea.CenterPoint);yield return null;yield return null;
            Assert.That(game.Player.ElixirTargeting.CurrentTarget,Is.Not.Null);
            Capture("UsabilityValidTarget",1280,720);
            MouseButtons(false,true);yield return null;MouseButtons(false);yield return null;yield return null;
            Assert.That(game.Player.ElixirTargeting.CurrentTarget,Is.Null,"RMB clears targeting until retargeting or a new throw press.");
            var label=game.Player.PromptUI.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="TargetLabel");
            Assert.That(label.enabled,Is.False);
            Stage(new Vector3(0,.05f,-5.35f));Aim(stand.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            Assert.That(label.enabled,Is.False,"Unrelated interaction never retains the Wisdom label.");
            yield return Press(Key.E,.2f);Assert.That(stand.IsConsumed,Is.False);
            MouseButtons(false,true);yield return null;MouseButtons(false);
            yield return Press(Key.E,game.Player.ElixirTargeting.DrinkHoldDuration+stand.DrinkDuration+.3f);
            Assert.That(stand.IsConsumed,Is.True);Assert.That(game.Vitality,Is.EqualTo(70));
            yield return Press(Key.E,1f);Assert.That(game.Vitality,Is.EqualTo(70));
        }

        [UnityTest] public IEnumerator Usability_TabletShortPress_RevealAndRetainedReading()
        {
            Stage(new Vector3(0,.05f,-5.35f));var tablet=Floor.InscriptionTablet;
            Aim(tablet.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            Assert.That(tablet.HasBeenRead,Is.False);
            Assert.That(tablet.GetPrimaryHoldDuration(game.Player),Is.Zero);
            Assert.That(tablet.Inscription.text,Does.Not.Contain(game.Rules.Floor(1).claims[0].text));
            yield return Press(Key.E,.05f);
            Assert.That(game.Knowledge.Inscriptions.ContainsKey(1),Is.True,"A short first press records both claims.");
            Assert.That(game.Player.PromptUI.IsReading,Is.True,"Opening press never closes the tablet on the same frame.");
            Assert.That(game.Player.Hold.IsHolding,Is.False,"No hold progress for inscriptions.");
            yield return new WaitForSecondsRealtime(.5f);
            yield return Press(Key.E,.05f);Assert.That(game.Player.PromptUI.IsReading,Is.False);
            yield return Press(Key.E,.05f);Assert.That(game.Player.PromptUI.IsReading,Is.True);
            yield return Press(Key.Escape,.05f);Assert.That(game.Player.PromptUI.IsReading,Is.False);
            yield return Press(Key.E,.05f);
            Assert.That(tablet.HasBeenRead,Is.True);Assert.That(game.Player.PromptUI.IsReading,Is.True);
            // Compare the visible words: the tablet keeps "Floor NN" together and balances lines with soft breaks.
            string visible=System.Text.RegularExpressions.Regex.Replace(tablet.Inscription.text,"<.*?>","").Replace('\v',' ');
            foreach(var claim in game.Rules.Floor(1).claims) Assert.That(visible,Does.Contain(claim.text));
            Assert.That(tablet.Inscription.text,Does.Not.Contain("[TRUE]").And.Not.Contain("[?]").And.Not.Contain("[FALSE]"));
            Assert.That(Object.FindObjectsByType<BeneathTheVeil.Presentation.ParticleAttractor>(FindObjectsSortMode.None).Any(p=>p.Target==game.Player.ViewCamera.transform),Is.False,"No deduction motes travel to the player.");
            Assert.That(Floor.WisdomArea.IsRevealed,Is.False,"Reading particles never unveil a Wisdom Area.");
            Capture("UsabilityTabletReading",1280,720);Capture("UsabilityTabletReading",960,540);
            game.Knowledge.Observe("i:1",false,"Targeted verification update.");
            yield return null;
            // Contradicted statements carry the false badge with its bold cross.
            Assert.That(game.Player.PromptUI.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="False badge" && t.Find("crossBold icon")!=null),Is.True);
            game.Player.PromptUI.HideReading();game.RestoreCheckpointForTesting();yield return null;yield return null;
            Assert.That(tablet.HasBeenRead,Is.True);Assert.That(tablet.GetPrimaryHoldDuration(game.Player),Is.EqualTo(0));
            Assert.That(System.Text.RegularExpressions.Regex.Replace(tablet.Inscription.text,"<.*?>","").Replace('\v',' '),Does.Contain(game.Rules.Floor(1).claims[0].text));
            Stage(new Vector3(0,.05f,-5.35f));Aim(tablet.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            yield return Press(Key.E,.1f);Assert.That(game.Player.PromptUI.IsReading,Is.True);
        }

        [UnityTest] public IEnumerator Usability_DiscoveryMarkers_AndSmoothJournalNavigation()
        {
            var area=game.Tower.GetFloor(2).WisdomArea;
            Stage(new Vector3(Mathf.Sin(135*Mathf.Deg2Rad)*3.3f,.05f,Mathf.Cos(135*Mathf.Deg2Rad)*3.3f));
            Aim(area.CenterPoint);
            foreach(bool present in new[]{true,false})
            {
                RevealResultMarker.Show(area,present,game.Player.ViewCamera);yield return null;
                var marker=Object.FindFirstObjectByType<RevealResultMarker>();
                Assert.That(marker.transform.position,Is.EqualTo(area.CenterPoint+Vector3.up*.2f-Vector3.forward*.5f));
                var graphic=marker.GetComponentInChildren<DiscoveryGemGraphic>();
                graphic.SetVerticesDirty();Canvas.ForceUpdateCanvases();
                var mesh=graphic.canvasRenderer.GetMesh();
                Assert.That(mesh.vertexCount,Is.GreaterThan(0),"The generic gemstone actually has rendered geometry.");
                Assert.That(graphic.Facets,Is.EqualTo(present));
                Assert.That(marker.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="crossOutline icon"),Is.EqualTo(!present));
                Capture(present?"UsabilitySanctuaryPresent":"UsabilitySanctuaryAbsent",1280,720);
                Object.Destroy(marker.gameObject);yield return null;
            }
            game.Interface.RecordArrival(16,4);
            game.Knowledge.ObserveRoutes(16,game.Rules.Floor(16).destinations);
            game.Interface.Journal(0,4);yield return new WaitForSecondsRealtime(.4f);
            Capture("UsabilityCompactRoutes",1280,720);
            game.Interface.Journal(0,11);yield return new WaitForSecondsRealtime(.08f);
            var scroll=game.Interface.GetComponentInChildren<ScrollRect>();
            Assert.That(scroll.verticalNormalizedPosition,Is.LessThan(1).And.GreaterThan(.35f));
            yield return new WaitForSecondsRealtime(.3f);
            float expected=1-((10*252+119-345)/(21*252f-690));
            Assert.That(scroll.verticalNormalizedPosition,Is.EqualTo(expected).Within(.002f));
            game.Interface.Journal(0,21);yield return new WaitForSecondsRealtime(.06f);
            scroll=game.Interface.GetComponentInChildren<ScrollRect>();
            scroll.GetComponent<JournalScrollInput>().OnScroll(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current));
            scroll.verticalNormalizedPosition=.7f;yield return new WaitForSecondsRealtime(.4f);
            Assert.That(scroll.verticalNormalizedPosition,Is.EqualTo(.7f).Within(.002f));
            game.Interface.Journal(0,1);yield return new WaitForSecondsRealtime(.4f);
            Assert.That(game.Interface.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition,Is.EqualTo(1).Within(.002f));
            var identity=game.Interface.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Identity");
            Assert.That(identity.GetComponent<Button>(),Is.Null,"Identity is informational, never a manual toggle.");
            Capture("UsabilityJournal4x3",1024,768);
        }

        [UnityTest] public IEnumerator Usability_TutorialTopicsKeepInputActive_AndLogOnlyEncounteredTopics()
        {
            Stage(new Vector3(0,.05f,-5.35f));
            Aim(Floor.ElixirStand.GetComponent<Collider>().bounds.center);
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(game.Interface.EncounteredTutorials,Does.Contain("elixir"));
            Assert.That(game.Interface.EncounteredTutorials,Does.Not.Contain("throw"));
            Assert.That(game.Interface.IsModal,Is.False);
            Assert.That(Time.timeScale,Is.EqualTo(1));
            Assert.That(game.Player.Controller.ControlsEnabled,Is.True);
            Assert.That(game.Interface.GetComponentsInChildren<RectTransform>(true).Any(r=>r.name=="Tutorial hint"||r.name=="Tutorial hints"),Is.False,"No passive pop-ups; lessons are only logged.");
            Capture("UsabilityHint",1280,720);
            Vector3 before=game.Player.transform.position;
            yield return Press(Key.S,.25f);
            Assert.That(Vector3.Distance(before,game.Player.transform.position),Is.GreaterThan(.15f),"Movement remains active under a hint.");
            Stage(new Vector3(0,.05f,-5.35f));Aim(Floor.ElixirStand.GetComponent<Collider>().bounds.center);
            yield return null;yield return null;
            yield return Press(Key.F,.1f);
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.True,"Real interaction commits without dismissing the hint.");
            yield return null;
            Assert.That(game.Interface.EncounteredTutorials[0],Is.EqualTo("pickup"));
            yield return Press(Key.Enter,.1f);
            Assert.That(game.Interface.IsModal,Is.False,"Dismissal does not pause play.");
            yield return Press(Key.T,.1f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("tutorialLog"));
            Assert.That(Cursor.lockState,Is.EqualTo(CursorLockMode.None));
            Assert.That(Cursor.visible,Is.True);
            var entries=game.Interface.GetComponentsInChildren<Image>().Where(i=>i.name.StartsWith("Tutorial entry ")).Select(i=>i.name).ToArray();
            Assert.That(entries,Does.Contain("Tutorial entry pickup"));
            Assert.That(entries.Any(e=>e.EndsWith("throw")),Is.False);
            Capture("UsabilityTutorialLog",1280,720);
            Capture("UsabilityTutorialLog",960,540);
            // the general Tutorial Log lists A–Z by heading, under the new subtitle.
            game.Interface.TutorialLog();yield return null;
            var headings=game.Interface.GetComponentsInChildren<TMP_Text>().Where(t=>t.name=="Tutorial title" && t.transform.parent.name.StartsWith("Tutorial entry "))
                .Select(t=>System.Text.RegularExpressions.Regex.Replace(t.text,"<[^>]*>","").Trim()).ToArray();
            Assert.That(headings.Length,Is.GreaterThan(0));
            Assert.That(headings,Is.EqualTo(headings.OrderBy(h=>h,System.StringComparer.OrdinalIgnoreCase).ToArray()),"Alphabetical.");
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="A quick reference for your journey."),Is.True);
            yield return Press(Key.T,.1f);
            Assert.That(game.Interface.IsModal,Is.False);Assert.That(game.Player.Controller.ControlsEnabled,Is.True);
            game.Interface.Teach("chest");
            Assert.That(game.Interface.EncounteredTutorials[0],Is.EqualTo("chest"),"Encountered guidance is logged.");
            game.Interface.Teach("chest");
            Assert.That(game.Interface.EncounteredTutorials.Count(t=>t=="chest"),Is.EqualTo(1),"Each topic once.");
            yield return null;yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<RectTransform>(true).Any(r=>r.name=="Tutorial hint"),Is.False,"Logging never shows a pop-up.");
            game.Interface.BeginOpening();
            Assert.That(game.Interface.EncounteredTutorials,Is.Empty,"New-game opening clears the prior tutorial history.");
        }

        [UnityTest] public IEnumerator Usability_HudAndJournalLayouts_PreserveNavigationAndNotes()
        {
            game.Interface.ClearNotifications();
            Stage(game.Tower.GetArrivalPoint(1).position);
            Aim(Floor.GetComponentInChildren<ElevatorPanel>().transform.position);
            yield return new WaitForSecondsRealtime(.15f);
            Floor.InscriptionTablet.Interact(game.Player);game.Player.PromptUI.HideReading();
            game.Knowledge.Observe("g:2",false,"Targeted journal layout fixture.");
            Capture("UsabilityHUD",1280,720);Capture("UsabilityHUD",960,540);
            var backgrounds=game.Interface.GetComponentsInChildren<Image>();
            var vitality=backgrounds.First(i=>i.name=="Vitality backing");
            // Objectives in the upper-right corner, top-aligned and styled like the HP panel.
            Assert.That(backgrounds.Any(i=>i.name=="Sanctuaries backing"),Is.False);
            var objectives=game.Interface.ObjectivesPanel;
            float objTop=-objectives.anchoredPosition.y,objBottom=objTop+objectives.rect.height;
            Assert.That(objTop,Is.EqualTo(-vitality.rectTransform.anchoredPosition.y).Within(.01f),"Top edge aligned with HP.");
            Assert.That(1920-(objectives.anchoredPosition.x+objectives.rect.width),Is.EqualTo(vitality.rectTransform.anchoredPosition.x).Within(.01f),"Same outer margin as HP.");
            Assert.That(objectives.GetComponent<Image>().color,Is.EqualTo(vitality.color),"Same background.");
            Assert.That(objBottom,Is.LessThan(GameInterface.CornerHudTop),"Above the Journal widget.");
            // HP, the Esc / T / L header and Objectives share one top margin; the header matches the tutorial panel width.
            var header=game.Interface.TopHeaderRect;
            Assert.That(header.y,Is.EqualTo(objTop).Within(.01f));
            Assert.That(header.center.x,Is.EqualTo(960f).Within(1f),"Centred header.");
            // four content-hugging shortcuts, equal gaps, no icon on ACTIONS, clear of HP and Objectives.
            var row=new[]{"Pause shortcut","Tutorial log shortcut","Action log shortcut","Route plan shortcut"}
                .Select(n=>game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name==n)).ToArray();
            string[] labels={"PAUSE","TUTORIALS","ACTIONS","ROUTE PLAN"};
            for(int i=0;i<4;i++)
            {
                var caption=row[i].GetComponentsInChildren<TMP_Text>().First(t=>t.text==labels[i]);
                Assert.That(caption.rectTransform.anchoredPosition.x+caption.GetPreferredValues(labels[i]).x+20,Is.EqualTo(row[i].rect.width).Within(1.5f),labels[i]+" hugs its content.");
                if(i>0) Assert.That(row[i].anchoredPosition.x-(row[i-1].anchoredPosition.x+row[i-1].rect.width),Is.EqualTo(GameInterface.ShortcutGap).Within(.01f),"Equal gaps.");
            }
            Assert.That(row[2].GetComponentsInChildren<Image>().Length,Is.EqualTo(row[1].GetComponentsInChildren<Image>().Length),"No document icon on ACTIONS.");
            Assert.That(header.x,Is.EqualTo(row[0].anchoredPosition.x).Within(.01f));
            Assert.That(header.xMax,Is.EqualTo(row[3].anchoredPosition.x+row[3].rect.width).Within(.01f));
            Assert.That(header.x,Is.GreaterThan(vitality.rectTransform.anchoredPosition.x+vitality.rectTransform.rect.width+16),"Clear of HP.");
            Assert.That(header.xMax,Is.LessThan(objectives.anchoredPosition.x-16),"Clear of Objectives.");
            Assert.That(objectives.rect.width,Is.LessThan(420),"Content-fitted, not stretched.");
            Assert.That(game.Interface.ObjectiveState(0),Is.EqualTo(GameInterface.ObjectiveActive));
            Assert.That(game.Interface.ObjectiveState(1),Is.EqualTo(GameInterface.ObjectiveUpcoming));
            Assert.That(game.Interface.ObjectiveState(2),Is.EqualTo(GameInterface.ObjectiveUpcoming));
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Restored count").text,Is.EqualTo("0 / 6"));
            Assert.That(Enumerable.Range(0,6).All(i=>backgrounds.Any(b=>b.name=="Sanctuary "+i)),Is.True,"Six sanctuary diamonds.");
            // the Route Tracker is independent: middle left, vertically centred, its own width.
            game.ObserveRoutes(1);
            game.Interface.Journal(4);yield return null;
            var plan=game.Interface.PlannedRoute;Assert.That(plan.Add(game.Knowledge.Outgoing(1)[0],game.Knowledge,1),Is.True);plan.Visible=false;
            Click("Toggle route overlay");yield return null;game.Interface.Close();yield return null;yield return null;
            Assert.That(plan.Visible,Is.True);
            var route=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Route overlay backing").rectTransform;
            for(int i=0;i<40;i++) yield return null;
            Assert.That(route.anchoredPosition.x,Is.EqualTo(GameInterface.LeftHudX).Within(.01f),"Middle left.");
            Assert.That(-route.anchoredPosition.y+route.rect.height/2,Is.EqualTo(540f).Within(2f),"Vertically centred.");
            Assert.That(-objectives.anchoredPosition.y,Is.EqualTo(objTop).Within(.01f),"Objectives stay in their corner.");
            Assert.That(route.rect.width,Is.LessThan(300f),"Hugs its own content.");
            Capture("ObjectivesWithRoute",1280,720);
            plan.Visible=false;game.Interface.Journal(4);game.Interface.Close();yield return null;
            int floor=game.CurrentFloor;var visits=game.Knowledge.Visited.ToArray();
            for(int tab=0;tab<4;tab++)
            {
                game.Interface.Journal(tab);yield return null;
                Capture("UsabilityJournal"+tab,1280,720);Capture("UsabilityJournal"+tab,960,540);
                Assert.That(game.Interface.GetComponentsInChildren<Button>().Count(b=>b.name.StartsWith("Tab ")),Is.EqualTo(5));
            }
            game.Interface.Journal();yield return null;
            var card=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Floor card 1");
            var circles=card.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Floor ")).ToArray();
            float centre=((RectTransform)circles.First(b=>b.name=="Floor 01").transform).anchoredPosition.y-42;
            foreach(var circle in circles)
            {
                var rect=(RectTransform)circle.transform;
                Assert.That(rect.anchoredPosition.y-rect.rect.height/2,Is.EqualTo(centre).Within(.1f));
            }
            Click("Floor 11");yield return new WaitForSecondsRealtime(.4f);
            Assert.That(game.CurrentFloor,Is.EqualTo(floor));Assert.That(game.Knowledge.Visited,Is.EquivalentTo(visits));
            var scroll=game.Interface.GetComponentInChildren<ScrollRect>();
            Assert.That(scroll.verticalNormalizedPosition,Is.EqualTo(1-((10*252+119-345)/(21*252f-690))).Within(.002f));
            // The same central-circle detail action still owns the original editable note field.
            game.Interface.Journal();yield return null;
            var central=game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Floor 01" && b.GetComponent<RectTransform>().rect.width==84);
            central.onClick.Invoke();yield return null;
            var notes=game.Interface.GetComponentInChildren<TMP_InputField>();
            notes.text="Keep this evidence note.";
            Assert.That(game.Knowledge.Notes[1],Is.EqualTo("Keep this evidence note."));
            notes.ActivateInputField();yield return null;
            yield return Press(Key.T,.1f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("detail"),"Typing T in a note does not open the log.");
        }

        [UnityTest] public IEnumerator Presentation_CapturesRuntimeMenusHudAndAllJournalViews_At720And1080()
        {
            game.Interface.BeginOpening();yield return new WaitForSecondsRealtime(.2f);
            var fade=game.Interface.GetComponentsInChildren<CanvasGroup>().First(g=>g.name=="Opening text");
            Assert.That(fade.alpha,Is.GreaterThan(0).And.LessThan(1));
            Assert.That(game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Veil backdrop").color,Is.EqualTo(Color.black),"Narrative backdrop stays opaque while text fades.");
            Capture("OpeningFade",1280,720);
            yield return FinishOpening();
            Assert.That(game.Interface.IsModal,Is.False);
            game.Interface.StopGuide();yield return null;yield return null;yield return null;
            Stage(new Vector3(0,.05f,-5.35f));
            Aim(new Vector3(0,1.8f,3));yield return null;
            Capture("VisibilityUnknown",1280,720);
            Floor.WisdomArea.RevealInstant();
            Floor.InscriptionTablet.Interact(game.Player);game.Player.PromptUI.HideReading();
            Floor.KnowledgeView.SetState(KnowledgeState.ConfirmedNight,false);yield return null;
            Capture("VisibilityNightDormant",1280,720);
            Floor.KnowledgeView.SetState(KnowledgeState.ConfirmedLight,false);yield return null;
            Capture("VisibilityLight",1280,720);
            var labels=game.Interface.GetComponentsInChildren<TMP_Text>();
            Assert.That(labels.Any(t=>t.name=="Journal key"),Is.False,"Old standalone J removed.");
            var shortcut=labels.First(t=>t.name=="Journal shortcut");
            Assert.That(shortcut.transform.parent.name,Is.EqualTo("Journal key outline"));
            Assert.That(shortcut.transform.parent.GetComponent<Outline>(),Is.Not.Null);
            game.Interface.MainMenu(); yield return new WaitForSecondsRealtime(.65f);
            Capture("MainMenu",1280,720); Capture("MainMenu",1920,1080);
            game.Interface.Close(); yield return null; yield return null;
            Capture("HUD",1280,720); Capture("HUD",1920,1080);
            Stage(game.Tower.GetArrivalPoint(1).position);
            Aim(Floor.GetComponentInChildren<ElevatorPanel>().transform.position);
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(game.Knowledge.Outgoing(1).Length,Is.EqualTo(3),"Actually inspect local controls to populate the journal graph.");
            Floor.InscriptionTablet.Interact(game.Player);
            game.Player.PromptUI.HideReading();
            game.Knowledge.Observe("g:2",false,"Visual test: reveal evidence.");
            for(int i=0;i<4;i++)
            {
                game.Interface.Journal(i); yield return null;
                Capture("Journal"+i,1280,720); Capture("Journal"+i,1920,1080);
            }
            game.Interface.Journal();yield return null;
            game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Floor 11").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(game.Interface.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition,Is.EqualTo(1-((10*252+119-345)/(21*252f-690))).Within(.002f));
            Assert.That(game.CurrentFloor,Is.EqualTo(1));
            Assert.That(game.Knowledge.Visited.Contains(11),Is.False,"Journal navigation never counts as a physical visit.");
            game.Interface.Pause(); Click("Settings"); yield return null;
            Capture("Settings",1280,720); Capture("Settings",1920,1080);
            Debug.Log("[Production verification] Runtime UI screenshots captured at both requested resolutions.");
        }

        /// <summary>
        /// Native-like capture: the world is rendered with its post-processing, while overlay canvases are drawn by a
        /// separate camera without post-processing and composited on top, as overlay UI is in the player.
        /// </summary>
        /// <summary>Restores one sanctuary instantly and establishes the checkpoint through the real recovery path.</summary>
        private TowerFloor RestoreFirstSanctuary()
        {
            var floor=game.Tower.Floors.First(f=>f.HasSanctuary && f.Sanctuary!=null);
            floor.Sanctuary.RestoreInstant();
            game.Recover(floor.Sanctuary,true);
            return floor;
        }

        [UnityTest,Timeout(120000)] public IEnumerator Sanctuary_EmptyRevealWallsOpeningAndCheckpointRestoresIt()
        {
            game.SetCheckpointForTesting();
            var empty=game.Tower.Floors.First(f=>!f.HasSanctuary && f.FloorNumber!=game.CurrentFloor);
            var gemFloor=game.Tower.Floors.First(f=>f.HasSanctuary);
            Transform Arch(TowerFloor f,string name)=>f.transform.Find("Architecture/"+name);
            Transform Gate(TowerFloor f,string name)=>f.SectorGates.transform.Find(name);
            Assert.That(Arch(empty,"OuterWallSealed"),Is.Not.Null,"Entrance-free ordinary wall migrated onto the floor.");
            Assert.That(Arch(empty,"OuterWallSealed").gameObject.activeSelf,Is.False,"Undiscovered sectors look like every other.");
            Assert.That(Arch(empty,"OuterWall").gameObject.activeSelf,Is.True);
            Assert.That(Arch(empty,"WisdomAlcove").gameObject.activeSelf,Is.True);
            empty.WisdomArea.Reveal();yield return null;
            Assert.That(empty.SanctuaryWalled,Is.True,"Walled as the veil starts dissolving, while it still hides the swap.");
            Assert.That(Gate(empty,"Gate_Left").gameObject.activeSelf && Gate(empty,"Gate_Right").gameObject.activeSelf,Is.True);
            yield return new WaitForSecondsRealtime(.8f);
            Assert.That(Gate(empty,"Gate_Left").gameObject.activeSelf && Gate(empty,"Gate_Right").gameObject.activeSelf,Is.True,"The shared withdrawal timing is still in progress.");
            yield return new WaitForSecondsRealtime(2f);
            Assert.That(Gate(empty,"Gate_Left").gameObject.activeSelf || Gate(empty,"Gate_Right").gameObject.activeSelf,Is.False,"Both gate groups dissolve during the 2.6-second opening animation.");
            yield return new WaitForSecondsRealtime(1.7f);
            var sealedWall=Arch(empty,"OuterWallSealed");
            Assert.That(sealedWall.gameObject.activeSelf,Is.True,"The whole ordinary wall replaces the one with the entrance.");
            Assert.That(sealedWall.GetComponent<MeshCollider>().enabled,Is.True,"The new wall is solid.");
            Assert.That(Arch(empty,"OuterWall").gameObject.activeSelf,Is.False,"No arch, soffit or jambs remain.");
            Assert.That(Arch(empty,"WisdomInfill")==null || !Arch(empty,"WisdomInfill").gameObject.activeSelf,Is.True,"No patch geometry.");
            Assert.That(sealedWall.GetComponent<MeshRenderer>().sharedMaterials,Is.EqualTo(Arch(empty,"OuterWall").GetComponent<MeshRenderer>().sharedMaterials),"Same wall and trim materials.");
            // Continuous wall: a ray at head and knee height into the former opening meets the wall face at the ordinary radius.
            foreach(float height in new[]{.4f,1.7f,2.6f})
            {
                Vector3 from=empty.transform.TransformPoint(new Vector3(0,height,4.5f));
                Assert.That(Physics.Raycast(from,empty.transform.forward,out RaycastHit hit,3f,~0,QueryTriggerInteraction.Ignore),Is.True);
                Assert.That(hit.collider.transform,Is.SameAs(sealedWall));
                Assert.That(hit.distance,Is.EqualTo(1.5f).Within(.03f),"Flush with the ordinary wall radius.");
            }
            Assert.That(Arch(empty,"WisdomAlcove").gameObject.activeSelf,Is.False);
            Assert.That(Arch(empty,"WisdomAlcove").GetComponent<MeshCollider>().enabled,Is.False,"No invisible alcove collision left behind.");
            Assert.That(Arch(empty,"WisdomOpeningFrame").gameObject.activeSelf,Is.False);
            Assert.That(empty.SectorGates.IsWithdrawn,Is.True);Assert.That(empty.SectorGates.IsOpen,Is.True);
            Assert.That(empty.SectorGates.BarrierActive(0)||empty.SectorGates.BarrierActive(1),Is.False,"No invisible gate barriers remain.");
            Assert.That(Gate(empty,"Gate_Left").gameObject.activeSelf || Gate(empty,"Gate_Right").gameObject.activeSelf,Is.False,"No gate or handle geometry remains visible.");
            Assert.That(gemFloor.SanctuaryWalled,Is.False);
            var cameraObject=new GameObject("Wall capture camera");
            var camera=cameraObject.AddComponent<Camera>();
            cameraObject.transform.position=empty.transform.TransformPoint(new Vector3(-.8f,1.7f,3.4f));
            cameraObject.transform.LookAt(empty.transform.TransformPoint(new Vector3(0f,1.8f,6f)));
            yield return null;Capture("SanctuaryWalledOpening",1280,720,camera);Object.Destroy(cameraObject);
            // The New Game checkpoint predates the reveal: restoring it reopens the alcove, the journal keeps the deduction.
            game.RestoreCheckpointForTesting();yield return null;
            Assert.That(empty.SanctuaryWalled,Is.False);
            Assert.That(Arch(empty,"OuterWallSealed").gameObject.activeSelf,Is.False);Assert.That(Arch(empty,"OuterWall").gameObject.activeSelf,Is.True);
            Assert.That(Arch(empty,"WisdomAlcove").GetComponent<MeshCollider>().enabled,Is.True);
            Assert.That(empty.SectorGates.IsWithdrawn,Is.False);Assert.That(empty.SectorGates.BarrierActive(0),Is.True);
            Assert.That(game.Knowledge.Value($"g:{empty.FloorNumber}"),Is.False,"Journal deductions are kept separately.");
            // A checkpoint taken after the reveal restores the wall instantly.
            empty.WisdomArea.Reveal();yield return new WaitForSecondsRealtime(3.5f);
            RestoreFirstSanctuary();
            yield return new WaitUntil(()=>!game.Recovering && !game.Interface.IsModal);
            game.RestoreCheckpointForTesting();yield return null;
            Assert.That(empty.SanctuaryWalled,Is.True);
            Assert.That(Arch(empty,"OuterWallSealed").gameObject.activeSelf,Is.True);
            Assert.That(empty.SectorGates.IsWithdrawn,Is.True);
            Assert.That(Gate(gemFloor,"Gate_Left").gameObject.activeSelf || Gate(gemFloor,"Gate_Right").gameObject.activeSelf,Is.False,"Restored sanctuaries keep their gates withdrawn across checkpoint recovery.");
        }

        [UnityTest,Timeout(90000)] public IEnumerator Discovery_WisdomBatchesAndJournalAcknowledgesAfterViewing()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            int announcements=game.Interface.WisdomAnnouncements;
            Assert.That(game.Discoveries.UnseenCount,Is.EqualTo(0));
            // One chain of reasoning, two discoveries, far down the Floors tab.
            game.Knowledge.Observe("i:16",true,"Test: identity.");
            game.Knowledge.Observe("g:17",false,"Test: empty sector.");
            for(float t=0;!game.Interface.WisdomVisible && t<4f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.WisdomAnnouncements,Is.EqualTo(announcements+1),"Batched into one notification.");
            Assert.That(game.Interface.LastWisdomCount,Is.EqualTo(2));
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.text==GameInterface.WisdomMessage),Is.True);
            yield return new WaitForSecondsRealtime(.4f);Capture("DiscoveryWisdom",1280,720);
            Assert.That(game.Player.Fader.EdgeOpacity,Is.LessThan(.01f),"Discoveries pulse the Journal icon, not a screen vignette.");
            Assert.That(game.Interface.JournalGlowAlpha,Is.GreaterThan(.05f).And.LessThan(.2f),"Unread discoveries retain a subtle reminder glow.");
            // Repeating known evidence is not a discovery.
            game.Knowledge.Observe("g:17",false,"Test: repeat.");
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.That(game.Discoveries.UnseenCount,Is.EqualTo(2));
            // Persisted with the save.
            Assert.That(game.SaveProgress(),Is.True);
            Assert.That(SaveGame.Read(out _).unseenDiscoveries,Is.EquivalentTo(new[]{"i:16","g:17"}));

            game.Interface.Journal(0);yield return null;yield return null;
            Assert.That(game.Interface.TabDiscoveryCount(0),Is.EqualTo(2));
            Assert.That(game.Interface.TabDiscoveryCount(3),Is.EqualTo(1),"Night vs. Light counts only the identity.");
            Assert.That(game.Interface.TabDiscoveryCount(2),Is.EqualTo(0));
            var counter=game.Interface.GetComponentsInChildren<TMP_Text>().Where(t=>t.name=="Tab discovery count").Select(t=>t.text).ToList();
            Assert.That(counter,Does.Contain("2"));Assert.That(counter,Does.Contain("1"));
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(game.Discoveries.UnseenCount,Is.EqualTo(2),"Opening a tab does not acknowledge what is off-screen.");
            var down=game.Interface.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name=="New down");
            Assert.That(down,Is.Not.Null,"Off-screen discoveries below are signposted.");
            // NEW (left), then the count and a solid triangle grouped on the right, all centred vertically.
            var downTexts=down.GetComponentsInChildren<TMP_Text>();
            var newCaption=downTexts.First(t=>t.name=="New caption");var newCount=downTexts.First(t=>t.name=="New count");
            Assert.That(newCaption.text,Is.EqualTo("NEW"));Assert.That(newCount.text,Is.EqualTo("2"));
            var triangle=down.transform.Find("New arrow/New triangle") as RectTransform;Assert.That(triangle,Is.Not.Null);
            var pillRect=(RectTransform)down.transform;var tri=triangle.parent as RectTransform;
            Assert.That(newCaption.rectTransform.anchoredPosition.x,Is.LessThan(newCount.rectTransform.anchoredPosition.x),"NEW first.");
            Assert.That(newCount.rectTransform.anchoredPosition.x+newCount.rectTransform.sizeDelta.x,Is.LessThan(tri.anchoredPosition.x-tri.sizeDelta.x/2),"Count just left of the triangle.");
            Assert.That(tri.anchoredPosition.y,Is.EqualTo(-pillRect.sizeDelta.y/2).Within(.01f),"Triangle centred.");
            Assert.That(tri.sizeDelta.y,Is.GreaterThan(10f),"Larger triangle.");
            Assert.That(pillRect.sizeDelta,Is.EqualTo(new Vector2(140,36)),"Pill dimensions kept.");
            Assert.That(down.transform.Find("New arrow").GetComponentsInChildren<Image>().Length,Is.EqualTo(1),"A single solid triangle, no tail.");
            Capture("DiscoveryJournalPill",1280,720);
            Click("New down");
            yield return new WaitForSecondsRealtime(.5f);Capture("DiscoveryJournalNew",1280,720);
            for(float t=0;game.Discoveries.UnseenCount>0 && t<6f;t+=Time.unscaledDeltaTime)
            {
                var more=game.Interface.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name=="New down"||b.name=="New up");
                if(more!=null && game.Interface.VisibleNewMarkers>0 && t>2.5f) { more.onClick.Invoke(); t=0; }
                yield return null;
            }
            Assert.That(game.Discoveries.UnseenCount,Is.EqualTo(0),"Viewed discoveries are acknowledged.");
            yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Tab discovery count"),Is.False,"Counters hidden.");
            // Acknowledged in one tab means acknowledged in every tab.
            game.Interface.Journal(3);yield return null;
            Assert.That(game.Interface.VisibleNewMarkers,Is.EqualTo(0));
            game.Interface.Close();
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(game.Interface.JournalGlowAlpha,Is.LessThan(.05f));
        }

        [UnityTest] public IEnumerator Journal_QuotesStatementsStrikesFalseOnesAndGreysUnvisitedCards()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            game.Knowledge.Read(1,game.Rules.Floor(1).claims);
            game.Knowledge.Read(4,new[]{new InscriptionClaim{fact="i:17",polarity=true,text="Floor 17 tells the truth."},new InscriptionClaim{fact="g:9",polarity=true,text="Floor 09 holds a gemstone."}});
            game.Knowledge.Observe("i:4",false,"Test: direct drink evidence.");
            Assert.That(game.Knowledge.Visited.Contains(17),Is.False);
            game.Interface.Journal(2);yield return null;yield return null;
            var rows=game.Interface.GetComponentsInChildren<Button>().Where(b=>b.name=="Claim evidence").ToList();
            Assert.That(rows.Count,Is.GreaterThanOrEqualTo(4));
            var all=game.Knowledge.Inscriptions.Values.SelectMany(c=>c).ToList();
            Assert.That(all.Any(c=>game.Knowledge.Verification(c)!=false),Is.True,"Fixture includes a claim that is not false.");
            foreach(var row in rows)
            {
                var text=row.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Statement");
                Assert.That(text.text,Does.StartWith("\u201C").And.EndWith("\u201D"),"Statements are quoted.");
                var strike=text.transform.Find("Strikethrough");
                var claim=all.First(c=>text.text=="\u201C"+c.text+"\u201D");
                bool isFalse=game.Knowledge.Verification(claim)==false;
                Assert.That(strike,Is.Null,"no statement is struck through.");
                Assert.That(text.fontStyle&FontStyles.Bold,Is.EqualTo(FontStyles.Bold),"Thick, readable statement text.");
                // Status marks are standalone: no circular backing, ring or glow.
                foreach(var img in row.GetComponentsInChildren<Image>().Where(i=>i.name=="True badge"||i.name=="False badge"||i.name=="Unverified badge"))
                {
                    Assert.That(img.color.a,Is.Zero,img.name+": no backing disc.");
                    Assert.That(img.GetComponent<FrameBorder>(),Is.Null,img.name+": no outline.");
                }
                Assert.That(row.GetComponentsInChildren<Image>().Any(i=>i.name=="False glow"),Is.False);
                if(isFalse) Assert.That(row.GetComponentsInChildren<Image>().Any(i=>i.name=="False badge"),Is.True,"False statements keep the cross.");
            }
            Capture("JournalStruckStatement",1280,720);
            game.Interface.Journal(0);yield return null;yield return null;
            Image Card(int f)=>game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Floor card "+f);
            Assert.That(game.Knowledge.Identity(17),Is.EqualTo(KnowledgeState.ConfirmedNight));
            Assert.That(Card(17).color,Is.EqualTo(KnowledgeVisuals.Slate),"Unvisited floor keeps the neutral backdrop.");
            Assert.That(Card(17).transform.Find("Identity gradient"),Is.Null);
            Assert.That(Card(17).GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Identity").text,Does.Contain("NIGHT").IgnoreCase,"Deduced identity still shown.");
            Assert.That(Card(17).GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Visited").text,Is.EqualTo("UNVISITED"));
            game.Knowledge.Visit(17);
            game.Interface.Journal(0);yield return null;yield return null;
            Assert.That(Card(17).transform.Find("Identity gradient"),Is.Not.Null,"Visited: full identity background.");
            Assert.That(Card(17).GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Visited").text,Is.EqualTo("VISITED"));
        }

        [UnityTest] public IEnumerator Journal_InscriptionPanelsHugTextWithStatusInside()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            foreach(var f in game.Tower.Floors.Take(8)) game.Read(f.FloorNumber);
            game.Interface.Journal(2);yield return null;yield return null;
            var rows=game.Interface.GetComponentsInChildren<Button>().Where(b=>b.name=="Claim evidence").Select(b=>b.GetComponent<RectTransform>()).ToList();
            Assert.That(rows.Count,Is.GreaterThanOrEqualTo(8));
            foreach(var row in rows)
            {
                var text=row.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Statement");
                var mark=row.Cast<RectTransform>().First(r=>r.name.EndsWith("badge"));
                Assert.That(-text.rectTransform.anchoredPosition.y,Is.EqualTo(row.sizeDelta.y-(-text.rectTransform.anchoredPosition.y+text.rectTransform.sizeDelta.y)).Within(1f),"Equal padding: the panel hugs its text.");
                Assert.That(mark.anchoredPosition.x+mark.sizeDelta.x,Is.LessThan(text.rectTransform.anchoredPosition.x),"Status mark inside, left of the text.");
                Assert.That(-mark.anchoredPosition.y,Is.LessThan(-text.rectTransform.anchoredPosition.y+text.GetPreferredValues("Ag",text.rectTransform.sizeDelta.x,0).y),"Mark beside the first line.");
                var circle=row.parent.Cast<RectTransform>().FirstOrDefault(r=>r.name.StartsWith("Floor ") && Mathf.Abs(r.anchoredPosition.y-row.anchoredPosition.y)<.5f && r.anchoredPosition.x<row.anchoredPosition.x);
                Assert.That(circle,Is.Not.Null,"Floor circle outside on the left, tops aligned.");
            }
            // Consistent spacing within each column.
            foreach(var column in rows.GroupBy(r=>Mathf.RoundToInt(r.anchoredPosition.x)))
            {
                var ordered=column.OrderByDescending(r=>r.anchoredPosition.y).ToList();
                for(int i=1;i<ordered.Count;i++)
                    Assert.That(-ordered[i].anchoredPosition.y-(-ordered[i-1].anchoredPosition.y+Mathf.Max(48,ordered[i-1].sizeDelta.y)),Is.EqualTo(12f).Within(.5f));
            }
            Capture("JournalInscriptionsCompact",1280,720);
            game.Interface.Journal(0);yield return null;Capture("JournalFloorsStatements",1280,720);
        }

        [UnityTest,Timeout(60000)] public IEnumerator Prompt_SitsBesideTargetedObjectAndFades()
        {
            game.Interface.StopGuide();
            Stage(new Vector3(0,.05f,-5.35f));var tablet=Floor.InscriptionTablet;
            Aim(tablet.GetComponent<Collider>().bounds.center);yield return null;
            var prompt=game.Player.PromptUI;
            Assert.That(prompt.PromptAnchor,Is.SameAs(tablet));
            Assert.That(prompt.PromptAlpha,Is.LessThan(.6f),"Fades in rather than popping.");
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(prompt.PromptAlpha,Is.EqualTo(1f).Within(.01f));
            Assert.That(prompt.PromptRect.localScale.x,Is.EqualTo(1f).Within(.001f));
            Assert.That(new[]{"right","left","above","below","fallback"},Does.Contain(prompt.PromptPlacement));
            var canvas=(RectTransform)prompt.transform;
            Rect r=new Rect(prompt.PromptRect.anchoredPosition.x,prompt.PromptRect.anchoredPosition.y-prompt.PromptRect.sizeDelta.y,prompt.PromptRect.sizeDelta.x,prompt.PromptRect.sizeDelta.y);
            Assert.That(r.xMin>=-canvas.rect.width/2 && r.xMax<=canvas.rect.width/2 && r.yMin>=-canvas.rect.height/2 && r.yMax<=canvas.rect.height/2,Is.True,"Inside the screen.");
            Assert.That(r.Overlaps(new Rect(-20,-20,40,40)),Is.False,"Crosshair stays clear.");
            Assert.That(prompt.TutorialShortcutVisible,Is.True);
            string side=prompt.PromptPlacement;Vector2 before=prompt.PromptRect.anchoredPosition;
            for(int i=0;i<20;i++) yield return null;
            Assert.That(prompt.PromptPlacement,Is.EqualTo(side),"No flip-flopping while the view is still.");
            Assert.That(Vector2.Distance(before,prompt.PromptRect.anchoredPosition),Is.LessThan(2f),"No jitter.");
            Capture("PromptBesideTablet",1280,720);
            // The chest uses the same object-relative prompt.
            Aim(Floor.Chest.GetComponent<Collider>().bounds.center);yield return new WaitForSecondsRealtime(.35f);
            if(game.Player.Current==Floor.Chest) { Assert.That(prompt.PromptAnchor,Is.SameAs(Floor.Chest));Capture("PromptBesideChest",1280,720); }
            Aim(game.Player.transform.position+Vector3.up*8);yield return null;yield return null;
            Assert.That(prompt.HasActions,Is.False);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(prompt.PromptRect.gameObject.activeSelf,Is.False,"Faded out once nothing is targeted.");
        }

        [UnityTest] public IEnumerator Reveal_MarkerFadesInHoldsAndFadesOutSmoothly()
        {
            var area=game.Tower.Floors.First(f=>!f.HasSanctuary && f.FloorNumber!=game.CurrentFloor).WisdomArea;
            var marker=RevealResultMarker.Show(area,false,game.Player.ViewCamera);
            yield return null;
            Assert.That(marker.SymbolAlpha,Is.LessThan(.1f),"Motes gather before the symbol appears.");
            yield return new WaitForSeconds(RevealResultMarker.GatherTime+RevealResultMarker.SymbolFade*.4f);
            Assert.That(marker.SymbolAlpha,Is.InRange(.05f,.95f));Assert.That(marker.SymbolScale,Is.InRange(.85f,1f));
            Assert.That(marker.LabelAlpha,Is.LessThan(marker.SymbolAlpha),"Text follows the symbol.");
            while(marker.LabelAlpha<.9999f) yield return null;
            float holdStart=Time.time;
            while(Time.time-holdStart<2.5f)
            {
                Assert.That(marker.SymbolAlpha,Is.EqualTo(1f).Within(.001f));Assert.That(marker.LabelAlpha,Is.EqualTo(1f).Within(.001f));
                Assert.That(marker.SymbolScale,Is.EqualTo(1f).Within(.001f));
                yield return null;
            }
            Capture("RevealMarkerHold",1280,720);
            Assert.That(marker.ResultText.canvas.renderMode,Is.EqualTo(RenderMode.ScreenSpaceOverlay),"Lettering is never processed by the world camera.");
            Assert.That(marker.ResultText.color.grayscale,Is.GreaterThan(.9f),"Nearly white lettering.");
            Assert.That(marker.ResultText.fontStyle&FontStyles.Bold,Is.EqualTo(FontStyles.Bold));
            yield return new WaitForSeconds(RevealResultMarker.Duration-RevealResultMarker.FadeOut*.5f-RevealResultMarker.HoldStart-(Time.time-holdStart));
            Assert.That(marker!=null,Is.True,"Still fading out.");Assert.That(marker.LabelAlpha,Is.InRange(.01f,.99f));
            yield return new WaitForSeconds(1.2f);
            Assert.That(marker==null,Is.True,"Removed after fading out.");
        }

        [UnityTest] public IEnumerator Visuals_FloorNodesShowIdentityAndSanctuaryKnowledge()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            game.Knowledge.Observe("i:3",true,"Test.");game.Knowledge.Observe("g:3",false,"Test.");
            game.Knowledge.Observe("i:6",false,"Test.");game.Knowledge.Observe("n:5:Emerald",true,"Test.");
            game.Interface.Journal(3);yield return null;yield return null;
            Button Node(string name)=>game.Interface.GetComponentsInChildren<Button>().First(b=>b.name==name);
            Assert.That(Node("Floor 03").image.color,Is.EqualTo(KnowledgeVisuals.LightFill));
            Assert.That(Node("Floor 03").transform.Find("Sanctuary none ring"),Is.Not.Null,"Confirmed no sanctuary: solid outline.");
            Assert.That(Node("Floor 06").image.color,Is.EqualTo(KnowledgeVisuals.NightFill));
            Assert.That(Node("Floor 06").transform.Find("Sanctuary unverified ring"),Is.Not.Null,"Unverified: dashed outline.");
            Assert.That(Node("Floor 05").image.color,Is.EqualTo(KnowledgeVisuals.UnknownFill),"Identity unknown: slate.");
            Assert.That(Node("Floor 05").transform.Find("Sanctuary facets"),Is.Not.Null,"Confirmed sanctuary: faceted ring.");
            Capture("VisualsIdentities",1280,720);
            game.Interface.Journal(0);yield return null;yield return null;
            Capture("VisualsFloors",1280,720);
            var gem=game.Interface.GetComponentsInChildren<Image>(true).Where(i=>i.name=="Gem status").ToList();
            Assert.That(gem.Count,Is.EqualTo(20),"Floors 01-20 carry resource indicators; the final chamber has none.");
            game.Interface.Journal(1);yield return null;Capture("VisualsGemstones",1280,720);
            game.Interface.Journal(2);yield return null;Capture("VisualsInscriptions",1280,720);
            game.Interface.Journal(4);yield return null;Capture("VisualsRoutePlanner",1280,720);
            game.Interface.Close();
        }

        [UnityTest] public IEnumerator Display_FullScreenModesNeverUseAStretchedAspect()
        {
            Vector2Int native=GameSettings.NativeResolution;
            // A size with a different shape from the panel (4:3 vs 16:9/16:10, or 16:9 vs 4:3) falls back to native.
            Vector2Int other=GameSettings.MatchesNativeAspect(new Vector2Int(1600,1200))?new Vector2Int(1920,1080):new Vector2Int(1600,1200);
            foreach(int mode in new[]{0,1})
            {
                Assert.That(GameSettings.ResolveDisplay(native.x,native.y,mode),Is.EqualTo(native));
                Assert.That(GameSettings.ResolveDisplay(other.x,other.y,mode),Is.EqualTo(native),"Mismatched aspect is never stretched to fill.");
                Assert.That(GameSettings.ResolveDisplay(native.x*2,native.y*2,mode),Is.EqualTo(native),"Larger than the panel is rejected.");
                Assert.That(GameSettings.ResolveDisplay(0,0,mode),Is.EqualTo(native),"Invalid saved values recover.");
            }
            Vector2Int windowed=GameSettings.ResolveDisplay(1280,720,2);
            Assert.That((float)windowed.x/windowed.y,Is.EqualTo(16f/9f).Within(.01f),"Windowed keeps its own shape.");
            Vector2Int huge=GameSettings.ResolveDisplay(native.x*2,native.x*2*9/16,2);
            Assert.That(huge.x<=native.x && huge.y<=native.y,Is.True,"Windowed sizes fit the desktop.");
            yield break;
        }

        [UnityTest] public IEnumerator Notice_PanelHugsTextAndAlignsIconWithFirstLine()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            RectTransform Panel()=>game.Interface.GetComponentsInChildren<RectTransform>().FirstOrDefault(r=>r.name.StartsWith("Notification "));
            void Check(string label)
            {
                var panel=Panel();Assert.That(panel,Is.Not.Null,label);
                var texts=panel.GetComponentsInChildren<TMP_Text>().Where(t=>t.name.StartsWith("Notice")).ToArray();
                float top=texts.Min(t=>-t.rectTransform.anchoredPosition.y),bottom=texts.Max(t=>-t.rectTransform.anchoredPosition.y+t.rectTransform.sizeDelta.y);
                Assert.That(top,Is.EqualTo(panel.sizeDelta.y-bottom).Within(1f),$"{label}: equal top and bottom padding.");
                var title=texts.First(t=>t.name=="Notice title");
                Assert.That(title.textInfo.lineCount>=1,Is.True);
                float firstLineCentre=-title.rectTransform.anchoredPosition.y+title.GetPreferredValues("Ag",title.rectTransform.sizeDelta.x,0).y/2;
                var icon=panel.Cast<RectTransform>().First(r=>r.name.EndsWith(" icon"));
                float iconCentre=-icon.anchoredPosition.y+GameInterface.NoticeIcon/2;
                Assert.That(Mathf.Abs(iconCentre-firstLineCentre),Is.LessThan(6f),$"{label}: icon on the first line.");
            }
            game.Interface.Notify("Short notice","", "discovery");
            yield return null;yield return null;Check("single line");Capture("NoticeSingleLine",1280,720);
            float single=Panel().sizeDelta.y;
            AssertTopRow(Panel(),"discovery notice");
            game.Interface.ClearNotifications();
            game.Interface.Notify("A considerably longer notification title that has to wrap onto a second line within the panel",
                "And a detail line that is long enough to wrap naturally as well, without overlapping the Vitality or Sanctuaries panels.","deduction");
            yield return null;yield return null;Check("multiline");Capture("NoticeMultiline",1280,720);
            Assert.That(Panel().sizeDelta.y,Is.GreaterThan(single+40),"Height follows content.");
            AssertTopRow(Panel(),"long deduction notice");
            // every kind, short or long, spans exactly the shortcut row.
            foreach(var kind in new[]{"warning","deduction","gem","checkpoint","milestone","heal","poison"})
            {
                game.Interface.ClearNotifications();game.Interface.Notify("Hi","",kind);yield return null;yield return null;
                AssertTopRow(Panel(),kind);
            }
            game.Interface.ClearNotifications();game.Player.PromptUI.ShowToast("The elixir returned to its stand.");yield return null;yield return null;
            AssertTopRow(Panel(),"toast");Capture("NoticeTopRowToast",1280,720);Capture("NoticeTopRowToast",1920,1200);
        }

        /// <summary>left edge on Pause's, right edge on the Action Log's (the shared top-row reference).</summary>
        private void AssertTopRow(RectTransform panel,string label)
        {
            var row=game.Interface.TopRow;
            var pause=game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Pause shortcut");
            var log=game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Route plan shortcut");
            Assert.That(row.x,Is.EqualTo(pause.anchoredPosition.x).Within(.01f));
            Assert.That(row.xMax,Is.EqualTo(log.anchoredPosition.x+log.sizeDelta.x).Within(.01f));
            Assert.That(panel.parent.GetComponent<RectTransform>().rect.width,Is.EqualTo(pause.parent.GetComponent<RectTransform>().rect.width).Within(.01f),$"{label}: same design space.");
            Assert.That(panel.anchoredPosition.x,Is.EqualTo(row.x).Within(.01f),$"{label}: left edge on Pause.");
            Assert.That(panel.sizeDelta.x,Is.EqualTo(row.width).Within(.01f),$"{label}: right edge on Route Plan.");
            // Same screen pixels, too (resolution / aspect / UI scale independent).
            var corners=new Vector3[4];var a=new Vector3[4];var b=new Vector3[4];
            panel.GetWorldCorners(corners);pause.GetWorldCorners(a);log.GetWorldCorners(b);
            Assert.That(corners[0].x,Is.EqualTo(a[0].x).Within(.5f),$"{label}: left edge (world).");
            Assert.That(corners[2].x,Is.EqualTo(b[2].x).Within(.5f),$"{label}: right edge (world).");
        }

        /// <summary>the Skip control sits a fixed gap from the panel, flush with the panel's edge on its side.</summary>
        private void AssertSkipBeside(string label,bool journal)
        {
            var ui=game.Interface;var panel=ui.GuidePanelRect;var skip=ui.GuideSkipRect;
            Assert.That(skip,Is.Not.Null,$"{label}: Skip control exists.");Assert.That(skip.gameObject.activeInHierarchy,Is.True,$"{label}: Skip control visible.");
            // Skip sits in the panel's own footer row: [Q] Back, a modest gap, Skip; the action on the right.
            Assert.That(skip.parent,Is.SameAs(panel),$"{label}: part of the panel.");
            var action=panel.Find("Guide action") as RectTransform;var back=panel.Find("Guide back") as RectTransform;
            Assert.That(skip.anchoredPosition.y,Is.EqualTo(action.anchoredPosition.y).Within(.01f),$"{label}: same row as the action.");
            Assert.That(skip.sizeDelta.y,Is.EqualTo(action.sizeDelta.y).Within(.01f));
            float expectX=back.anchoredPosition.x+(back.childCount>0?GameInterface.GuideBackWidth+GameInterface.GuideSkipInlineGap:0);
            Assert.That(skip.anchoredPosition.x,Is.EqualTo(expectX).Within(.01f),$"{label}: right of Back with a modest gap.");
            Assert.That(skip.anchoredPosition.x+skip.sizeDelta.x+GameInterface.GuideFooterMinGap,Is.LessThanOrEqualTo(action.anchoredPosition.x+.5f),$"{label}: clear of the action.");
            Assert.That(action.anchoredPosition.x+action.sizeDelta.x,Is.LessThanOrEqualTo(panel.sizeDelta.x-20),$"{label}: inside the panel.");
            var counter=panel.Find("Guide counter")?.GetComponent<TMP_Text>();
            if(counter!=null && counter.gameObject.activeSelf)
            {
                var c=counter.rectTransform;
                Assert.That(c.anchoredPosition.x,Is.GreaterThanOrEqualTo(skip.anchoredPosition.x+skip.sizeDelta.x+8),$"{label}: counter clear of Skip.");
                Assert.That(c.anchoredPosition.x+c.sizeDelta.x+8,Is.LessThanOrEqualTo(action.anchoredPosition.x),$"{label}: counter clear of the action.");
                Assert.That(counter.fontSize,Is.LessThan(19),$"{label}: de-emphasised counter.");
            }
            var tex=panel.GetComponent<Image>().sprite.texture;
            Assert.That(tex.GetPixel(tex.width/2,tex.height/2).a,Is.EqualTo(1f).Within(.001f),$"{label}: opaque panel.");

            if(journal)
            {
                var section=ui.GuideSectionRect();
                Assert.That(section.yMax,Is.LessThanOrEqualTo(GameInterface.JournalContentBottom+.5f),$"{label}: inside the content area.");
                Assert.That(section.yMin,Is.GreaterThanOrEqualTo(GameInterface.JournalContentTop-.5f),$"{label}: inside the content area.");
                Assert.That(section.xMin,Is.GreaterThanOrEqualTo(GameInterface.JournalContentLeft-.5f));
                Assert.That(section.xMax,Is.LessThanOrEqualTo(GameInterface.JournalContentRight+.5f));
            }
        }

        [UnityTest,Timeout(300000)] public IEnumerator Guide_SkipControlStaysBesideThePanelOnEveryPage()
        {
            var ui=game.Interface;GameInterface.GuideReadingDelay=.05f;ui.ClearNotifications();
            int hudPages=0,journalPages=0;
            for(int page=0;page<GameInterface.GuidePageCount;page++)
            {
                ui.RestoreGuide(page+1);yield return null;yield return null;
                if(ui.CurrentScreen=="" && ui.GuidePanelVisible) {yield return null;AssertSkipBeside($"HUD page {page+1}",false);hudPages++;}
                ui.Journal();yield return null;yield return null;yield return null;
                if(ui.CurrentScreen=="journal" && ui.GuidePanelVisible) {AssertSkipBeside($"Journal page {page+1}",true);journalPages++;}
                if(page==1||page==12) {Capture($"GuideSkipJournal{page+1}",1280,720);Capture($"GuideSkipJournal{page+1}",1920,1200);}
                ui.Close();yield return null;yield return null;
                if(page==0||page==1||page==12||page==GameInterface.GuidePageCount-1) {Capture($"GuideSkipHud{page+1}",1280,720);Capture($"GuideSkipHud{page+1}",2560,1080);}
            }
            Debug.Log($"[Guide skip] HUD pages {hudPages}, Journal pages {journalPages}.");
            Assert.That(hudPages,Is.EqualTo(GameInterface.GuidePageCount),"Visible on every page.");
            Assert.That(journalPages,Is.GreaterThan(5));
        }

        [UnityTest,Timeout(60000)] public IEnumerator Guide_HoldXSkipsTheTutorialWithoutAPopup()
        {
            var ui=game.Interface;GameInterface.GuideReadingDelay=.05f;ui.ClearNotifications();
            int facts=game.Knowledge.Facts.Count;
            ui.RestoreGuide(10);yield return null;yield return null;yield return null;
            // The pause menu option stays.
            ui.Pause();yield return null;
            Assert.That(ui.GetComponentsInChildren<Button>().Any(b=>b.name=="Skip tutorial"),Is.True,"Pause menu keeps Skip Tutorial.");
            ui.Close();yield return null;yield return null;
            var label=ui.GuideSkipRect.GetComponentsInChildren<TMP_Text>().Select(t=>System.Text.RegularExpressions.Regex.Replace(t.text,"<[^>]*>","")).ToArray();
            Assert.That(label,Does.Contain("HOLDX"),"[HOLD X] keycap (HOLD set small above X).");Assert.That(label,Does.Contain("Skip Tutorial"));
            // A short hold fills part way, left to right in the control's own rounded shape, then drains smoothly.
            Keys(Key.X);yield return new WaitForSecondsRealtime(.5f);
            float mid=ui.GuideSkipProgress;
            Assert.That(mid,Is.InRange(.35f,.65f),"One-second hold.");
            // only the HOLD X keycap fills (its own rounded fill); the outer panel stays a stable card.
            var fills=ui.GuideSkipRect.GetComponentsInChildren<Image>(true).Where(i=>i.GetComponent<RoundedFill>()!=null).ToArray();
            Assert.That(fills.Length,Is.EqualTo(1),"One fill only.");
            var fill=fills[0];var cap=fill.transform.parent.GetComponent<Image>();
            Assert.That(cap.name,Is.EqualTo("Guide key X"),"The fill lives inside the HOLD X keycap.");
            Assert.That(fill.sprite,Is.SameAs(cap.sprite));Assert.That(fill.rectTransform.sizeDelta,Is.EqualTo(cap.rectTransform.sizeDelta));
            Assert.That(fill.fillAmount,Is.EqualTo(ui.GuideSkipProgress).Within(.05f));
            Assert.That(ui.GuideSkipRect.parent,Is.SameAs(ui.GuidePanelRect),"part of the panel's footer.");
            Capture("GuideSkipHalfHeld",1280,720);
            Keys();yield return new WaitForSecondsRealtime(.1f);
            Assert.That(ui.GuideSkipProgress,Is.GreaterThan(0f).And.LessThan(mid),"Released: drains smoothly, not at once.");
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(ui.GuideSkipProgress,Is.EqualTo(0f));
            Assert.That(ui.GuideActive,Is.True,"An early release never skips.");
            // A full continuous hold skips with no confirmation.
            Keys(Key.X);yield return new WaitForSecondsRealtime(1.15f);Keys();
            Assert.That(ui.CurrentScreen,Is.EqualTo(""),"No confirmation popup.");
            yield return new WaitForSecondsRealtime(.7f);
            Assert.That(ui.GuideActive,Is.False);Assert.That(ui.GuidePanelVisible,Is.False);
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Guide skip"||r.name=="Guided tutorial"||r.name=="Guide marker"),Is.False,"Everything dismissed.");
            Assert.That(game.Player.Controller.WalkingLocked,Is.False,"Restrictions lifted.");
            Assert.That(game.Knowledge.Facts.Count,Is.EqualTo(facts),"Progress kept.");
            ui.TutorialLog();yield return null;
            Assert.That(ui.CurrentScreen,Is.EqualTo("tutorialLog"),"Tutorial Log stays available.");
            ui.Close();
        }

        /// <summary>the Wisdom Veil gets the elixir-aim surface glow plus a golden outline traced from its own surface.</summary>
        [UnityTest,Timeout(60000)] public IEnumerator Guide_WisdomVeilLessonHighlightsTheVeilItself()
        {
            var ui=game.Interface;GameInterface.GuideReadingDelay=.05f;ui.ClearNotifications();
            var veil=game.Tower.GetFloor(2).WisdomArea;
            Assert.That(veil.IsRevealed,Is.False);
            ui.RestoreGuide(GameInterface.PSigil+1);
            var cam=game.Player.ViewCamera;
            for(float t=0;t<3 && ui.GuideHighlightedVeil==null;t+=Time.unscaledDeltaTime){Aim(veil.VeilRenderer.bounds.center);yield return null;}
            Assert.That(ui.GuideHighlightedVeil,Is.SameAs(veil),"The lesson highlights the veil.");
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.False,"Without holding an elixir.");
            Assert.That(veil.GuideHighlighted && veil.HighlightShown,Is.True,"The elixir-aim surface glow is on.");
            Assert.That(ui.GuideGlowTargets.Count,Is.EqualTo(1));Assert.That(ui.GuideGlowTargets[0],Is.SameAs(veil.VeilRenderer),"The outline traces the veil surface only, never its pillars.");
            yield return new WaitForSecondsRealtime(.6f);
            Assert.That(veil.HighlightAmount,Is.EqualTo(1f).Within(.01f));
            Capture("GuideVeilHighlight",1280,720);Capture("GuideVeilHighlight",1920,1080);
            var on=Shot(cam,640,360);float keep=Presentation.GuideSilhouetteFeature.Strength;
            Presentation.GuideSilhouetteFeature.Strength=0;var off=Shot(cam,640,360);Presentation.GuideSilhouetteFeature.Strength=keep;
            if(on!=null)
            {
                int gold=0;for(int i=0;i<on.Length;i++){float dr=on[i].r-off[i].r,db=on[i].b-off[i].b;if(dr>.06f && dr>=db) gold++;}
                Assert.That(gold,Is.GreaterThan(150),$"A golden outline around the veil ({gold} px).");
            }
            // Aiming shares the same highlight: never doubled, and letting go of the aim keeps the lesson's.
            veil.SetHighlighted(true);yield return null;
            Assert.That(veil.HighlightAmount,Is.LessThanOrEqualTo(1f));
            veil.SetHighlighted(false);yield return new WaitForSecondsRealtime(.3f);
            Assert.That(veil.HighlightShown,Is.True,"The lesson's highlight stays when the aim moves away.");
            Assert.That(veil.HighlightAmount,Is.EqualTo(1f).Within(.01f),"No dip or flicker.");
            ui.StopGuide();yield return null;
            Assert.That(veil.GuideHighlighted || veil.HighlightShown,Is.False,"Removed with the tutorial.");
        }

        [UnityTest,Timeout(240000)] public IEnumerator Guide_HudPanelSpansTheShortcutRowOnEveryPage()
        {
            var ui=game.Interface;GameInterface.GuideReadingDelay=.05f;ui.ClearNotifications();
            int checkedPages=0,shifted=0;
            for(int page=0;page<GameInterface.GuidePageCount;page++)
            {
                ui.RestoreGuide(page+1);yield return null;yield return null;
                if(ui.CurrentScreen!="" || !ui.GuidePanelVisible) continue;
                if(ui.GuideTyping) {Keys(Key.E);yield return null;yield return null;}
                var panel=ui.GuidePanelRect;
                // always the shortcut row's width; at the top centre unless it sits beside a HUD element.
                if(Mathf.Abs(-panel.anchoredPosition.y-GameInterface.GuidePanelTopPublic)<.5f) AssertTopRow(panel,$"guide page {page+1}");
                else Assert.That(panel.sizeDelta.x,Is.EqualTo(ui.TopRow.width).Within(.01f),$"guide page {page+1}: shared width beside its target.");
                // compact spacing; the chevron (centre 17 above the footer, 30 high, bob 3) can cross the
                // divider but never reaches the text.
                var text=panel.Find("Guide text") as RectTransform;var divider=panel.Find("Guide separator") as RectTransform;var footer=panel.Find("Guide action") as RectTransform;
                float textBottom=-text.anchoredPosition.y+text.sizeDelta.y,line=-divider.anchoredPosition.y,footerTop=-footer.anchoredPosition.y;
                Assert.That(line-textBottom,Is.LessThanOrEqualTo(16f),$"page {page+1}: text close to the divider.");
                Assert.That(footerTop-line,Is.LessThanOrEqualTo(26f),$"page {page+1}: footer close to the divider.");
                Assert.That(footerTop-textBottom,Is.GreaterThanOrEqualTo(17+15+3),$"page {page+1}: chevron clear of the text.");
                Assert.That(panel.sizeDelta.y-(footerTop+footer.sizeDelta.y),Is.EqualTo(12f).Within(.5f),$"page {page+1}: hugging bottom padding.");
                // The footer never overlaps: Back | Skip | (counter) | action keep clear gaps.
                var counter=panel.Find("Guide counter")?.GetComponent<TMP_Text>();
                if(counter!=null && !counter.gameObject.activeSelf) shifted++;
                AssertSkipBeside($"page {page+1}",false);
                if(Mathf.Abs(-panel.anchoredPosition.y-GameInterface.GuidePanelTopPublic)<.5f)
                {
                    Vector2 fixedAt=panel.anchoredPosition;var camera=game.Player.GetComponentInChildren<Camera>();
                    var rotation=camera.transform.rotation;camera.transform.rotation=Quaternion.Euler(0,135,0);
                    yield return null;yield return null;
                    Assert.That(Vector2.Distance(panel.anchoredPosition,fixedAt),Is.LessThan(.1f),"World/general instruction stays fixed while looking around.");
                    camera.transform.rotation=rotation;
                }
                checkedPages++;
            }
            Debug.Log($"[Guide width] HUD pages checked: {checkedPages}, counter hidden on {shifted}.");
            Assert.That(checkedPages,Is.GreaterThan(20));
        }

        /// <summary>the wait for, and the start of, the identity reveal never stalls gameplay.</summary>
        [UnityTest,Timeout(60000)] public IEnumerator Identity_RevealStartsWithoutAFrameHitch()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            for(int i=0;i<30;i++) yield return null;
            Assert.That(GameInterface.IdentityArtReady,Is.True,"The reveal art is prepared off the main thread while loading.");
            int here=game.CurrentFloor;
            var watch=System.Diagnostics.Stopwatch.StartNew();double last=0,worst=0,worstAt=0;
            game.Knowledge.Observe($"i:{here}",false,"Test: established by deduction.");
            bool started=false;float after=0;
            while(after<.6f)
            {
                yield return null;
                double now=watch.Elapsed.TotalMilliseconds,frame=now-last;last=now;
                if(frame>worst){worst=frame;worstAt=now;}
                if(game.Interface.IdentityRevealActive) started=true;
                if(started) after+=Time.unscaledDeltaTime;
                if(now>6000) break;
            }
            Debug.Log($"[Hitch180] worst frame {worst:F1} ms at {worstAt:F0} ms (started {started})");
            Assert.That(started,Is.True);
            // Before the fix (measured): a 560 ms stall here; cold generation took ring 307, disc 99, moon 91, sun 959 ms.
            Assert.That(worst,Is.LessThan(60),"No visible stall while the reveal waits or starts.");
        }

        /// <summary>each identity reveal explains the actual evidence beneath the circle, and lingers after it.</summary>
        [UnityTest,Timeout(90000)] public IEnumerator Identity_RevealExplainsItsEvidence()
        {
            InscriptionClaim C(string fact,bool polarity)=>new InscriptionClaim{fact=fact,polarity=polarity,text="test"};
            // The deduction's real chain, one step deep, from earned facts only.
            var veil=new KnowledgeDatabase();veil.Read(5,new[]{C("g:7",true)});
            Assert.That(IdentityReasoning.Explain(veil,5),Is.Null,"Nothing established yet: nothing to explain.");
            veil.Observe("g:7",true,"Saw what lay behind the Wisdom Veil on Floor 07.");
            Assert.That(veil.Value("i:5"),Is.True);
            Assert.That(IdentityReasoning.Explain(veil,5),Is.EqualTo("Behind <b>Floor 07</b>'s <b>Wisdom Veil</b> lay a sanctuary, so it holds a gemstone. This confirms this floor's inscription."));
            var chest=new KnowledgeDatabase();chest.Read(4,new[]{C("g:4",false)});
            chest.Observe("g:4",true,"Opened the chest on Floor 04.");
            Assert.That(IdentityReasoning.Explain(chest,4),Is.EqualTo("You found a <b>gemstone</b> in <b>Floor 04</b>'s chest. This floor's inscription claimed otherwise."));
            var chain=new KnowledgeDatabase();chain.Observe("i:3",true,"Drank the local restorative elixir on Floor 03.");
            Assert.That(IdentityReasoning.Explain(chain,3),Is.EqualTo("This floor's <b>elixir healed you</b>. Its inscriptions speak the truth."));
            chain.Read(3,new[]{C("i:9",false)});
            Assert.That(chain.Value("i:9"),Is.False);
            Assert.That(IdentityReasoning.Explain(chain,9),Is.EqualTo("<b>Floor 03</b> speaks the truth. Its inscription reveals this floor's identity."));
            foreach(var s in new[]{IdentityReasoning.Explain(veil,5),IdentityReasoning.Explain(chest,4),IdentityReasoning.Explain(chain,9)})
                Assert.That(s.Contains("Light Floor")||s.Contains("Night Floor")||s.Contains("LIGHT")||s.Contains("NIGHT"),Is.False,"No restated identity.");
            Assert.That(GameInterface.IdentityReasonLinger("Short."),Is.LessThan(GameInterface.IdentityReasonLinger(IdentityReasoning.Explain(veil,5))),"Longer text lingers longer.");

            // Live: the panel sits centred beneath the unchanged circle, appears after it and outlasts it, then fades.
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            int here=game.CurrentFloor;
            game.Knowledge.Observe($"i:{here}",false,$"Drank the local poisonous elixir on Floor {here:00}.");
            for(float t=0;!game.Interface.IdentityRevealActive && t<3f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.IdentityRevealActive,Is.True);
            Assert.That(game.Interface.LastIdentityReason,Is.EqualTo("This floor's <b>elixir poisoned you</b>. Its inscriptions lie."));
            UnityEngine.Rect W(RectTransform r){var c=new Vector3[4];r.GetWorldCorners(c);return UnityEngine.Rect.MinMaxRect(c[0].x,c[0].y,c[2].x,c[2].y);}
            var backing=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Identity backing").rectTransform;
            var plaque=game.Interface.GetComponentsInChildren<Image>(true).First(i=>i.name=="Identity plaque").rectTransform;
            var label=plaque.GetComponentInChildren<TMP_Text>();
            label.ForceMeshUpdate();
            var bulb=(RectTransform)label.transform.Find("bulb icon");Assert.That(bulb,Is.Not.Null);
            var firstGlyph=label.textInfo.characterInfo.First(g=>g.isVisible);
            float capY=label.transform.TransformPoint(new Vector3(0,(firstGlyph.topLeft.y+firstGlyph.baseLine)*.5f,0)).y;
            Assert.That(bulb.TransformPoint(bulb.rect.center).y,Is.EqualTo(capY).Within(.2f),"Bulb is inline with the first text line.");
            Assert.That(label.isTextOverflowing,Is.False);

            Assert.That(label.richText,Is.True);Assert.That(label.text,Does.Contain("<b>elixir poisoned you</b>"));
            Assert.That(label.fontSize,Is.GreaterThanOrEqualTo(24f),"Readable type.");
            var plaqueGroup=plaque.GetComponent<CanvasGroup>();
            Assert.That(plaqueGroup==null||plaqueGroup.alpha<.05f,Is.True,"The circle comes first; the panel follows shortly after.");
            yield return new WaitForSecondsRealtime(1.3f);
            float scale=W(backing).width/backing.rect.width;
            Assert.That(W(backing).center.x,Is.EqualTo(Screen.width/2f).Within(3f),"The circle stays centred.");
            Assert.That(W(plaque).center.x,Is.EqualTo(W(backing).center.x).Within(3f),"The panel is centred beneath the circle.");
            Assert.That(W(plaque).yMax,Is.LessThan(W(backing).yMin),"Beneath it, without overlapping.");
            Assert.That(W(plaque).yMin,Is.GreaterThan(0),"Fully on screen.");
            Vector2 placed=W(plaque).center;
            Capture("UiPolishIdentityReasoning",1280,720);Capture("UiPolishIdentityReasoning",1920,1080);
            while(game.Interface.IdentityRevealActive) yield return null;
            float circleGone=Time.unscaledTime;
            Assert.That(game.Player.Suspended,Is.False,"Gameplay resumes after the main reveal.");
            Assert.That(game.Interface.IdentityReasoningVisible,Is.True,"The panel lingers after the circle and dim fade.");
            yield return new WaitForSecondsRealtime(.5f);
            plaque=game.Interface.GetComponentsInChildren<Image>(true).First(i=>i.name=="Identity plaque").rectTransform;
            Assert.That(Vector2.Distance(W(plaque).center,placed),Is.LessThan(2f),"No repositioning while it lingers.");
            Assert.That(game.Interface.GetComponentsInChildren<Image>().Any(i=>i.name=="Identity dim"),Is.False,"The circle and dim are gone.");
            Capture("UiPolishIdentityReasoningLinger",1280,720);
            // A second reveal waits for the first panel: never two messages at once.
            int other=game.Tower.Floors.First(f=>f.FloorNumber!=here && game.Knowledge.Identity(f.FloorNumber)==KnowledgeState.Unknown).FloorNumber;
            game.Knowledge.Observe($"i:{other}",true,$"Drank the local restorative elixir on Floor {other:00}.");
            int played=game.Interface.IdentityRevealsPlayed;
            game.Interface.RevealFloorIdentity(other,true,null);
            for(float t=0;game.Interface.IdentityReasoningVisible && t<12f;t+=Time.unscaledDeltaTime)
            {
                Assert.That(game.Interface.IdentityRevealActive,Is.False,"The next reveal waits for the panel.");
                yield return null;
            }
            float lingered=Time.unscaledTime-circleGone;
            for(float t=0;!game.Interface.IdentityRevealActive && t<3f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.LastIdentityReason,Is.EqualTo("This floor's <b>elixir healed you</b>. Its inscriptions speak the truth."),"Each reveal keeps its own message.");
            Assert.That(game.Interface.GetComponentsInChildren<Image>(true).Count(i=>i.name=="Identity plaque"),Is.EqualTo(1),"One panel at a time.");
            Debug.Log($"[Reasoning189] lingered {lingered:F2}s after the circle (target {GameInterface.IdentityReasonLinger(game.Interface.LastIdentityReason)+GameInterface.IdentityReasonFade:F2}s)");
            Assert.That(game.Interface.IdentityReasoningVisible,Is.False,"Then it fades and is removed.");
            Assert.That(lingered,Is.GreaterThan(2f));
        }

        /// <summary>NIGHTMARES flips from numbers to letters at the numbers' own stagger and speed.</summary>
        [UnityTest,Timeout(60000)] public IEnumerator Ending_NightmaresLettersFlipAtTheNumbersPace()
        {
            Assert.That(GameInterface.LettersFlipWindow*.7f,Is.EqualTo(GameInterface.NumbersDominoFade).Within(.001f),"Each flip lasts one number fade.");
            game.Interface.Ending();yield return null;
            var letters=game.Interface.GetComponentsInChildren<TMP_Text>().Where(t=>t.name.StartsWith("Nightmare number ")).OrderBy(t=>int.Parse(t.name.Substring(17))).ToArray();
            Assert.That(letters.Length,Is.EqualTo(10));
            var flipped=new float[10];for(int i=0;i<10;i++) flipped[i]=-1;
            float start=Time.unscaledTime;
            while(flipped.Any(f=>f<0) && Time.unscaledTime-start<10)
            {
                yield return null;
                for(int i=0;i<10;i++) if(flipped[i]<0 && letters[i].text.Length==1) flipped[i]=Time.unscaledTime;
            }
            Assert.That(string.Concat(letters.Select(t=>t.text)),Is.EqualTo("NIGHTMARES"));
            float span=flipped[9]-flipped[0];
            Debug.Log($"[Nightmares183] first letter at {flipped[0]-start:F2}s, all ten flipped over {span:F2}s");
            Assert.That(span,Is.EqualTo(9*GameInterface.NumbersDominoGap).Within(.2f),"Same stagger as the opening numbers (was ~2.2 s).");
            for(int i=1;i<10;i++) Assert.That(flipped[i],Is.GreaterThanOrEqualTo(flipped[i-1]),"Still a domino, left to right.");
        }

        /// <summary>the Tower's Heart awakens, bursts and powers a steady, forward-facing ascent.</summary>
#if UNITY_EDITOR
        [UnityTest,Timeout(60000)] public IEnumerator Restoration_AudiovisualPlaybackReview()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            Floor.WisdomArea.RevealInstant();yield return null;yield return null;
            Stage(Floor.Sanctuary.ApproachPoint.position+Vector3.up*.05f);
            Aim(Floor.Sanctuary.transform.position+Vector3.up*1.3f);yield return null;yield return null;
            var settings=game.Interface.GetComponent<GameSettings>();float master=settings.Master,effects=settings.Effects;
            var listener=Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).First(l=>l.isActiveAndEnabled);
            var recording=listener.gameObject.AddComponent<CinematicPlaybackRecorder>();
            try
            {
                settings.Set("master",1);settings.Set("effects",1);
                recording.Begin(game.Player.ViewCamera,"Logs/AudioSpin12/SanctuaryRestoration.mp4");
                Floor.Sanctuary.PreviewInsertAndRestore(game.Player);
                yield return new WaitForSecondsRealtime(7);
                recording.Finish();
                Assert.That(Floor.Sanctuary.IsRestored,Is.True);
                Assert.That(recording.AudioSeconds,Is.GreaterThan(6.5));
                Debug.Log($"[Restoration12] mixed peak {recording.Peak:F4}, clipped samples {recording.ClippedSamples}, audio {recording.AudioSeconds:F3}s, video {recording.VideoSeconds:F3}s");
                Assert.That(recording.ClippedSamples,Is.Zero);
            }
            finally
            {
                recording.Finish();settings.Set("master",master);settings.Set("effects",effects);
                Object.Destroy(recording);
            }
        }
#endif

        [UnityTest] public IEnumerator Objectives_NumbersKeepContrastAcrossStates()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();yield return null;
            void Check()
            {
                var numbers=game.Interface.ObjectivesPanel.GetComponentsInChildren<TMP_Text>().Where(t=>t.name=="Objective number").ToArray();
                Assert.That(numbers.Length,Is.EqualTo(3));
                foreach(var number in numbers)
                {
                    var circle=number.transform.parent.GetComponent<Image>();
                    bool dark=circle.color.r<.5f;
                    Assert.That(number.color,Is.EqualTo(dark?Color.white:InterfaceElements.Ink));
                    Assert.That(number.fontStyle&FontStyles.Bold,Is.EqualTo(FontStyles.Bold));
                    Assert.That(circle.rectTransform.sizeDelta,Is.EqualTo(new Vector2(32,32)));
                }
            }
            Check();Capture("Polish8ObjectiveNumbersInitial",1280,720);Capture("Polish8ObjectiveNumbersInitial",960,540);
            foreach(var floor in game.Tower.Floors)if(floor.Sanctuary!=null)floor.Sanctuary.RestoreInstant();
            yield return null;yield return null;Check();Capture("Polish8ObjectiveNumbersCompleted",1280,720);
        }

        [UnityTest] public IEnumerator HeartParticles_GlideContinuouslyAndFadeBeforeExpiry()
        {
            var original=game.Tower.FinalChamber.GetComponentsInChildren<ParticleSystem>(true).First(p=>p.name=="Heart aura");
            var clone=Object.Instantiate(original.gameObject);var ps=clone.GetComponent<ParticleSystem>();
            try
            {
                // Runtime auto-properties are not copied by Unity's object serializer.
                var orbit=clone.GetComponent<BeneathTheVeil.Presentation.ParticleAttractor>();
                orbit.OrbitAtTarget=true;orbit.RingOnly=true;orbit.OrbitSpeed=.9f;orbit.ResetAbsorption();
                ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var emission=ps.emission;emission.enabled=false;emission.rateOverTime=0;
                var main=ps.main;main.startLifetime=2;main.startSpeed=0;main.startColor=Color.white;
                ps.Play();ps.Emit(1);var particles=new ParticleSystem.Particle[2];ps.GetParticles(particles);
                particles[0].randomSeed=621;particles[0].startLifetime=particles[0].remainingLifetime=2;ps.SetParticles(particles,1);
                float started=Time.time,previousTime=0,minSpeed=float.MaxValue,maxSpeed=0,peakAlpha=0,tailAlpha=1;
                Vector3 previous=Vector3.zero;int samples=0;
                while(Time.time-started<2.2f)
                {
                    yield return null;float age=Time.time-Time.deltaTime-started; // sample last completed LateUpdate's clock
                    if(ps.GetParticles(particles)==0)continue;
                    var p=particles[0];float alpha=p.GetCurrentColor(ps).a/255f;peakAlpha=Mathf.Max(peakAlpha,alpha);
                    if(age>1.8f)tailAlpha=Mathf.Min(tailAlpha,alpha);
                    if(previousTime>0 && age>.25f && age<1.5f && age>previousTime)
                    {
                        float speed=Vector3.Distance(p.position,previous)/(age-previousTime);
                        if(speed>.001f){minSpeed=Mathf.Min(minSpeed,speed);maxSpeed=Mathf.Max(maxSpeed,speed);samples++;}
                    }
                    previous=p.position;previousTime=age;
                }
                Assert.That(samples,Is.GreaterThan(10));Assert.That(maxSpeed/minSpeed,Is.LessThan(1.3f),"Steady glide, without competing noise or angular speed spikes.");
                Assert.That(peakAlpha,Is.GreaterThan(.8f));Assert.That(tailAlpha,Is.LessThan(.4f),"Opacity falls while the particle is still alive.");
                Assert.That(ps.particleCount,Is.Zero,"Expired after its visible fade.");
                Debug.Log($"[Heart glide/fade] speed {minSpeed:F4}..{maxSpeed:F4}, alpha {peakAlpha:F3}->{tailAlpha:F3}");
            }
            finally{Object.Destroy(clone);}
        }

        [UnityTest] public IEnumerator CeilingSeal_ClearsAllFloorNumbersAndMenuView()
        {
            var seal=game.Tower.FinalChamber.Seal;
            Assert.That(seal.Built,Is.True);
            foreach(var label in game.Tower.GetComponentsInChildren<TMP_Text>(true).Where(t=>t.name.StartsWith("ShaftNumber_")))
            {
                label.ForceMeshUpdate();
                Assert.That(seal.SealRenderer.bounds.min.y-label.GetComponent<Renderer>().bounds.max.y,
                    Is.GreaterThan(.15f),label.name+": seal clears the entire number fascia.");
            }
            Stage(new Vector3(0,.05f,-3));Aim(seal.SealRenderer.bounds.center);yield return null;yield return null;
            Capture("Stars11CeilingClearance",1280,720);
            game.Interface.MainMenu();yield return new WaitForSecondsRealtime(.8f);
            Capture("Stars11CeilingMenu",1280,720);
        }

        [UnityTest,Timeout(180000)] public IEnumerator TowersHeart_AwakensBurstsAndPowersTheAscent()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            var final=game.Tower.FinalChamber;var heart=final.Heart;
            Assert.That(heart,Is.Not.Null);
            Stage(final.transform.position+new Vector3(0,.05f,-3.2f));Aim(heart.Root.position);
            yield return null;yield return null;
            // player-facing names.
            Assert.That(GameInterface.ObjectiveTexts[2],Is.EqualTo("Awaken the Tower's Heart."));
            var activator=final.GetComponentInChildren<AscensionActivator>();
            Assert.That(activator.GetDisplayName(game.Player),Is.EqualTo("The Tower's Heart"));
            Assert.That(activator.GetPrimaryPrompt(game.Player),Is.EqualTo("The Heart lies dormant."));
            Assert.That(HowToPlayText.Paragraphs.Last().First(),Is.EqualTo("In the depths of the tower, its Heart lies dormant."));
            // Dormant: a stone heart in place of the orb, its shell whole.
            Assert.That(final.transform.Find("AscensionPlatform/Lift/Activator/Orb").gameObject.activeSelf,Is.False,"The Heart replaces the orb.");
            Assert.That(heart.FragmentCount,Is.GreaterThanOrEqualTo(12));Assert.That(heart.VisibleFragments,Is.EqualTo(heart.FragmentCount));
            Assert.That(heart.Active,Is.False);
            // 192: carved from the pedestal's own stone. 194: low-poly (flat facets: no shared vertices).
            var pedestal=heart.PedestalRenderer;Assert.That(pedestal,Is.Not.Null);
            Assert.That(heart.StoneMaterial.GetTexture("_BaseMap"),Is.EqualTo(pedestal.sharedMaterial.GetTexture("_BaseMap")));
            Assert.That(Vector4.Distance(heart.StoneMaterial.GetColor("_BaseColor"),pedestal.sharedMaterial.GetColor("_BaseColor")),Is.LessThan(.002f));
            var coreMesh=heart.Root.Find("Heart core").GetComponent<MeshFilter>().sharedMesh;
            Assert.That(coreMesh.vertexCount,Is.EqualTo(coreMesh.triangles.Length),"Every facet flat-shaded.");
            Assert.That(coreMesh.triangles.Length/3,Is.InRange(200,400),"Clearly low-poly.");
            Assert.That(heart.Root.position.y-heart.Root.lossyScale.y*.5f,Is.LessThan(pedestal.bounds.max.y),"Its tip is seated in the pedestal.");
            // 215: the seal over the tower's top opening, whole before the awakening and not interactable.
            var seal=final.Seal;Assert.That(seal.Built,Is.True);Assert.That(seal.Dissolve,Is.Zero);
            Assert.That(seal.SealRenderer.GetComponent<Collider>(),Is.Null);
            Assert.That(seal.SealRenderer.GetComponentInParent<WisdomArea>(),Is.Null,"Not a Wisdom Veil.");
            Assert.That(seal.SealRenderer.sharedMaterial,Is.EqualTo(Object.FindFirstObjectByType<WisdomArea>(FindObjectsInactive.Include).VeilRenderer.sharedMaterial),"The Veils' own material.");
            Capture("HeartDormant",1280,720);

            var director=final.AscentDirector;
            var timing=BeneathTheVeil.Presentation.RecordedFractureScore.Current;
            Assert.That(director.duration,Is.EqualTo(BeneathTheVeil.Presentation.AscentTiming.Duration).Within(.01));
            Assert.That(timing.maximumSpinMultiplier,Is.EqualTo(.4f));
            Assert.That(32+timing.SpinDistanceGain*timing.originalLiftTopSpeed,
                Is.EqualTo(.4f*(32+150*timing.originalLiftTopSpeed)).Within(.01));
            var cinematic=final.GetComponentsInChildren<Camera>(true).First(c=>c.name=="CinematicCamera");
            var lift=final.transform.Find("AscensionPlatform/Lift");
            var attractors=final.transform.Find("EnergyStreams").GetComponentsInChildren<BeneathTheVeil.Presentation.ParticleAttractor>(true);
            var settings=game.Interface.GetComponent<GameSettings>();
            float master=settings.Master,effects=settings.Effects;settings.Set("master",1);settings.Set("effects",1);
            game.Interface.CinematicStarted();director.time=0;director.Play();yield return null;yield return null;
#if UNITY_EDITOR
            var listener=Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).First(l=>l.enabled&&l.gameObject.activeInHierarchy);
            var recording=listener.gameObject.AddComponent<CinematicPlaybackRecorder>();
            recording.Begin(cinematic,"Logs/MenuUiPolish/EndingDepth.mp4");
#endif
            float deadline=Time.unscaledTime+55,peakSpin=0,earlySpin=-1,bobMin=999,bobMax=-999;
            Vector3 relative=cinematic.transform.position-heart.PedestalRenderer.transform.position;
            Vector3 rootLocal=heart.Root.localPosition;
            bool revealed=false,fogEntry=false,fogDeep=false,contactOverlap=false,midCracks=false,lateCracks=false,fieldCaptured=false;
            int fieldPeak=0,orbitPeak=0;float earlyOrbitSpeed=-1,lateOrbitSpeed=-1;
            float preRumblePeak=0,ascentOffsetPeak=0,ascentAnglePeak=0,humInWhite=-1,humMidFade=-1,humAfterFade=-1;
            float[] finalCoverage=null;
            try
            {
                while(director.time<director.duration-.12 && Time.unscaledTime<deadline)
                {
                    yield return null;
                    float t=(float)director.time;
                    if(heart.AudioAStartDsp<0)
                    {
                        Assert.That(heart.CrackGrowth,Is.Zero,"Stone intact while particles travel.");
                        Assert.That(heart.HumStartDsp,Is.LessThan(0));
                    }
                    else
                    {
                        Assert.That(heart.AudioAStartDsp,Is.GreaterThan(heart.ParticleArrivalDsp));
                        Assert.That(heart.AudioBStartDsp-heart.AudioAStartDsp,Is.EqualTo(3.8).Within(.000001));
                        Assert.That(attractors.Sum(x=>x.AbsorbedCount),Is.GreaterThanOrEqualTo(timing.initialWaveParticles));
                        Assert.That(attractors.Count(x=>x.AbsorbedCount>0),Is.GreaterThanOrEqualTo(timing.initialWaveStreams));
                    }
                    if(!heart.ShellBurst)
                    {
                        if(heart.ActiveFractures==0)Assert.That(heart.StoneShakeOffset,Is.EqualTo(Vector3.zero),"The Stone Heart waits for its first visible crack.");
                        else Assert.That(heart.StoneShakeAmplitude,Is.GreaterThanOrEqualTo(.0015f),"Vibration begins with the first visible crack.");
                        Assert.That(heart.StoneShakeOffset.magnitude,Is.LessThanOrEqualTo(.0201f),"Stone-only vibration stays centered and bounded.");
                        orbitPeak=Mathf.Max(orbitPeak,heart.CirclingParticles);
                        if(earlyOrbitSpeed<0 && heart.CrackGrowth>0)earlyOrbitSpeed=heart.CirclingSpeed;
                        lateOrbitSpeed=heart.CirclingSpeed;
                    }
                    if(t<BeneathTheVeil.Presentation.AscentTiming.LiftStart)Assert.That(heart.HumStartDsp,Is.LessThan(0),"Hum waits for upward movement.");
                    if(!contactOverlap && heart.CrackGrowth>0)
                    {
                        Assert.That(heart.IncomingParticles,Is.GreaterThan(10),"Incoming energy continues while the stone cracks.");
                        Assert.That(attractors.Any(x=>x.GetComponent<ParticleSystem>().emission.enabled),Is.True);
                        contactOverlap=true; // The AV recorder observes this; synchronous still captures would stall timed fracture playback.
                    }
                    if(t<BeneathTheVeil.Presentation.AscentTiming.RumbleIn)
                    {preRumblePeak=Mathf.Max(preRumblePeak,heart.ShakeAngle);Assert.That(heart.ShakeOffset,Is.LessThan(.0001));}
                    if(!midCracks && t>BeneathTheVeil.Presentation.AscentTiming.FractureStart+2.4f)
                    {midCracks=true;}
                    if(!lateCracks && t>BeneathTheVeil.Presentation.AscentTiming.Burst-.3f)
                    {
                        finalCoverage=heart.VisibleFractureCoverage(t);
                        lateCracks=true;
                    }
                    if(t>BeneathTheVeil.Presentation.AscentTiming.LiftStart && cinematic.transform.position.y<heart.CeilingHeight)
                    {
                        fieldPeak=Mathf.Max(fieldPeak,heart.AuraParticles);
                        if(!fieldCaptured && t>BeneathTheVeil.Presentation.AscentTiming.LiftStart+3)
                        {Capture("Polish12HeartParticleField",1280,720,cinematic);fieldCaptured=true;}
                    }
                    ascentOffsetPeak=Mathf.Max(ascentOffsetPeak,heart.AscentCameraOffset.magnitude);
                    ascentAnglePeak=Mathf.Max(ascentAnglePeak,heart.AscentCameraAngle);
                    if(humInWhite<0 && heart.BrightCoverageTime>=0 && t>heart.BrightCoverageTime+.2f)humInWhite=heart.HumLevel;
                    if(humMidFade<0 && heart.BrightCoverageTime>=0 && t>heart.BrightCoverageTime+timing.humWhiteHold+timing.humFadeDuration*.5f)humMidFade=heart.HumLevel;
                    if(humAfterFade<0 && heart.BrightCoverageTime>=0 && t>heart.HumFadeEnd+.15f)humAfterFade=heart.HumLevel;
                    peakSpin=Mathf.Max(peakSpin,heart.SpinSpeed);
                    if(earlySpin<0 && t>BeneathTheVeil.Presentation.AscentTiming.LiftStart+.5f)earlySpin=heart.SpinSpeed;
                    Assert.That(Vector3.Distance(relative,cinematic.transform.position-heart.PedestalRenderer.transform.position-cinematic.transform.parent.TransformVector(heart.AscentCameraOffset)),Is.LessThan(.005),"Camera and stand share ascent; only bounded additive inertia differs.");
                    Assert.That(Mathf.DeltaAngle(lift.localEulerAngles.y,0),Is.EqualTo(0).Within(.001),"Stand never spins.");
                    if(heart.ShellBurst)
                    {
                        Assert.That(heart.Root.localPosition.x,Is.EqualTo(rootLocal.x).Within(.00001));
                        Assert.That(heart.Root.localPosition.z,Is.EqualTo(rootLocal.z).Within(.00001));
                        Assert.That(heart.CoreMaterial.GetFloat("_Fade"),Is.Zero,"Fog is spatial, never uniform opacity.");
                        if(t>BeneathTheVeil.Presentation.AscentTiming.Burst+1)
                        {bobMin=Mathf.Min(bobMin,heart.Root.localPosition.y-rootLocal.y);bobMax=Mathf.Max(bobMax,heart.Root.localPosition.y-rootLocal.y);}
                        if(!revealed && t>BeneathTheVeil.Presentation.AscentTiming.Burst+1.05f)
                        {Capture("Polish12CrystalRevealed",1280,720,cinematic);revealed=true;}
                        if(!fogEntry && cinematic.transform.position.y>=heart.CeilingHeight-.3f)
                        {Capture("Polish12FogEntry",1280,720,cinematic);fogEntry=true;}
                        if(!fogDeep && cinematic.transform.position.y>=heart.CeilingHeight+2)
                        {Capture("Polish12FogDeep",1280,720,cinematic);fogDeep=true;}
                    }
                }
                Debug.Log($"[Polish8 measured] coverage {string.Join(", ",finalCoverage.Select(x=>x.ToString("F3")))}; camera {preRumblePeak:F6}/{ascentOffsetPeak:F4}/{ascentAnglePeak:F3}; hum {humInWhite:F3}/{humMidFade:F3}/{humAfterFade:F3}; fracture lateness {heart.MaxFractureSyncError:F4}");
                Assert.That(director.time,Is.GreaterThan(director.duration-.2),"Playback completed, including arrival hold.");
                Assert.That(heart.ExplosionVisualDsp-(heart.AudioBStartDsp+timing.breakingImpactTime),Is.InRange(-.005,.12),"Blast follows B's actual attack.");
                Assert.That(heart.MaxFractureSyncError,Is.LessThan(.12));
                Assert.That(heart.HumStartDsp,Is.EqualTo(heart.FirstMovementDsp).Within(.000001));
                Assert.That(heart.HumStartDsp,Is.GreaterThan(heart.AudioAStartDsp+timing.ExplosionTime));
                float expectedTop=.4f*(32+150*timing.originalLiftTopSpeed);
                Assert.That(peakSpin,Is.InRange(expectedTop*.95f,expectedTop*1.001f));Assert.That(peakSpin,Is.GreaterThan(earlySpin*2));
                Assert.That(bobMin,Is.InRange(.055f,.07f));Assert.That(bobMax,Is.InRange(.08f,.095f));
                Assert.That(revealed&&fogEntry&&fogDeep&&contactOverlap&&lateCracks,Is.True);
                Debug.Log($"[Polish8 coverage] {string.Join(", ",finalCoverage.Select(x=>x.ToString("F3")))}");
                Assert.That(finalCoverage.Average(),Is.GreaterThan(.8f),"Distributed across the visible shell, not one cluster.");
                Assert.That(finalCoverage.Min(),Is.GreaterThan(.5f),"Each lobe/corner/side/centre/tip region develops meaningful cracks.");
                Debug.Log($"[Orbit10] ring peak {orbitPeak}, speed {earlyOrbitSpeed:F3}->{lateOrbitSpeed:F3}, released {heart.ReleasedOrbitParticles}, bright {heart.BrightCoverageTime:F3}");
                Assert.That(orbitPeak,Is.InRange(20,72));Assert.That(lateOrbitSpeed,Is.GreaterThan(earlyOrbitSpeed*1.7f));
                Assert.That(heart.ReleasedOrbitParticles,Is.GreaterThan(40));
                Assert.That(fieldPeak,Is.InRange(10,75));Debug.Log($"[Polish8 Heart field] peak particles {fieldPeak}");
                Assert.That(preRumblePeak,Is.LessThan(.001f),"No premature camera jolts.");
                Assert.That(ascentOffsetPeak,Is.InRange(.003f,.04f));Assert.That(ascentAnglePeak,Is.InRange(.03f,.3f));
                Assert.That(humInWhite,Is.GreaterThan(.95f));Assert.That(humMidFade,Is.InRange(.4f,.6f));Assert.That(humAfterFade,Is.LessThan(.01f));
                var platformFx=lift.Find("PlatformGlow").GetComponentsInChildren<ParticleSystem>(true);
                Assert.That(platformFx.All(ps=>ps.particleCount==0&&!ps.emission.enabled),Is.True,"No platform exhaust during ascent.");
                Debug.Log($"[Polish8 camera/hum] pre-rumble shake {preRumblePeak:F6}; ascent offset {ascentOffsetPeak:F4}m, angle {ascentAnglePeak:F3}deg; hum white/midfade/end {humInWhite:F3}/{humMidFade:F3}/{humAfterFade:F3}; contact overlap {contactOverlap}");
                Assert.That(heart.CrackSounds,Is.EqualTo(timing.events.Length));
                Debug.Log($"[Recorded review] arrived {heart.ParticleArrivalDsp:F6}; A {heart.AudioAStartDsp:F6}; B {heart.AudioBStartDsp:F6}; visual blast {heart.ExplosionVisualDsp:F6}; movement/hum {heart.HumStartDsp:F6}; max event lateness {heart.MaxFractureSyncError:F4}s; spin {earlySpin:F1}->{peakSpin:F1}; bob {bobMin:F4}..{bobMax:F4}");
            }
            finally
            {
#if UNITY_EDITOR
                recording.Finish();
                Debug.Log($"[Recorded AV] peak {recording.Peak:F4}; clipped {recording.ClippedSamples}; video {recording.VideoSeconds:F3}s; audio {recording.AudioSeconds:F3}s");
#endif
                settings.Set("master",master);settings.Set("effects",effects);director.Stop();game.Player.ViewCamera.gameObject.SetActive(true);
            }
#if UNITY_EDITOR
            Assert.That(recording.Peak,Is.InRange(.01f,.98f));Assert.That(recording.ClippedSamples,Is.Zero);
            Assert.That(recording.AudioSeconds,Is.GreaterThan(22));
            Assert.That(Math.Abs(recording.AudioSeconds-recording.VideoSeconds),Is.LessThan(.15));
#endif
        }

        [UnityTest,Timeout(60000)] public IEnumerator Identity_RevelationPlaysOnceForTheCurrentFloor()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            int here=game.CurrentFloor,played=game.Interface.IdentityRevealsPlayed;
            Assert.That(game.Knowledge.Identity(here),Is.EqualTo(KnowledgeState.Unknown));
            var sun=game.Interface.GetComponentsInChildren<CanvasGroup>(true).First(g=>g.name=="Floor identity sun");
            Assert.That(sun.alpha,Is.EqualTo(0f),"Unknown floors show the neutral indicator.");
            // Another floor identified elsewhere: silent.
            int other=game.Tower.Floors.First(f=>f.FloorNumber!=here && game.Knowledge.Identity(f.FloorNumber)==KnowledgeState.Unknown).FloorNumber;
            game.Knowledge.Observe($"i:{other}",true,"Test: another floor.");yield return null;
            Assert.That(game.Interface.IdentityRevealActive,Is.False,"Only the current floor is revealed.");
            game.Knowledge.Observe($"i:{here}",true,"Test: established by deduction.");
            float observed=Time.time;
            game.Interface.Notify("Test notice","Queued behind the reveal.","info");
            for(float t=0;!game.Interface.IdentityRevealActive && t<3f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.IdentityRevealActive,Is.True);
            Assert.That(Time.time-observed,Is.InRange(.65f,1.0f),"Gameplay deduction: revealed 0.7 s later.");
            Assert.That(RevealResultMarker.Suppressed,Is.True,"World-space result markers stay off the reveal.");
            // Same floor again while pending or shown: never repeated.
            game.Interface.RevealFloorIdentity(here,true,null);
            Assert.That(game.Player.Suspended,Is.False,"Movement is not interrupted.");
            var texts=game.Interface.GetComponentsInChildren<TMP_Text>();
            Assert.That(texts.First(t=>t.name=="Identity title").text,Is.EqualTo("LIGHT FLOOR"));
            Assert.That(texts.Any(t=>t.name=="Identity heading"||t.text=="IDENTITY REVEALED"),Is.False,"no heading.");
            Assert.That(texts.First(t=>t.name=="Identity floor").text,Is.EqualTo($"Floor {here:00}"));
            Assert.That(texts.Any(t=>t.text.Contains("Recorded in your Journal")),Is.False,"symbol, title and floor only.");
            Assert.That(texts.First(t=>t.name=="Identity title").fontStyle&FontStyles.Bold,Is.EqualTo(FontStyles.Bold));
            Assert.That(texts.First(t=>t.name=="Identity title").outlineWidth,Is.Zero,"Thick type, no outline.");
            var images=game.Interface.GetComponentsInChildren<Image>();
            Assert.That(images.Any(i=>i.name=="Identity dim"),Is.True,"The whole background dims.");
            Assert.That(images.Count(i=>i.name=="Identity ring"),Is.EqualTo(1),"One outline only.");
            var backing=images.First(i=>i.name=="Identity backing");
            Assert.That(backing.rectTransform.rect.height,Is.InRange(1080*.55f,1080*.65f),"One large circle, ~55-65% of the screen height.");
            Assert.That(game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Identity dim").GetComponent<ViewportCover>(),Is.Not.Null,"The dim covers the whole viewport.");
            foreach(var name in new[]{"Identity title","Identity floor"})
            {
                var tx=texts.First(x=>x.name==name);tx.ForceMeshUpdate();var r=tx.rectTransform;var c=backing.rectTransform.TransformPoint(backing.rectTransform.rect.center);var tb=tx.textBounds;
                foreach(var corner in new[]{new Vector3(tb.min.x,tb.min.y),new Vector3(tb.max.x,tb.min.y),new Vector3(tb.min.x,tb.max.y),new Vector3(tb.max.x,tb.max.y)})
                    Assert.That(Vector3.Distance(r.TransformPoint(corner),c),Is.LessThan(backing.rectTransform.TransformVector(new Vector3(backing.rectTransform.rect.width/2,0,0)).magnitude*1.08f),name+" sits inside the circle.");
            }
            Assert.That(images.Count(i=>i.name=="Identity ray"),Is.EqualTo(16));
            Assert.That(images.Any(i=>i.name.Contains("Identity card")),Is.False,"No rectangular panel.");
            var root=game.Interface.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Identity revelation");
            Assert.That(root.GetSiblingIndex(),Is.EqualTo(root.parent.childCount-1),"Drawn above the HUD, guide and notices.");
            yield return new WaitForSecondsRealtime(1.3f);
            var captureWatch=System.Diagnostics.Stopwatch.StartNew();Capture("IdentityRevelationLight",1280,720);Capture("IdentityRevelationLight",1440,900);
            // Test-only screenshots stall this frame (cold: over a second) after Time.unscaledTime was stamped; the game
            // clock advances at most Maximum Allowed Timestep for it, so that excess is not reveal time.
            float captureStall=Mathf.Max(0,(float)captureWatch.Elapsed.TotalSeconds-Time.maximumDeltaTime);
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="Queued behind the reveal."),Is.False,"Notices wait for the reveal.");
            float start=Time.unscaledTime;
            while(game.Interface.IdentityRevealActive) yield return null;
            Debug.Log($"[Reveal104] {Time.unscaledTime-start+1.3f:F2}s wall, capture stall excess {captureStall:F2}s");
            Assert.That(Time.unscaledTime-start+1.3f-captureStall,Is.InRange(2.6f,3.6f),"twice as fast overall.");
            Assert.That(RevealResultMarker.Suppressed,Is.False);
            Assert.That(game.Interface.IdentityRevealsPlayed,Is.EqualTo(played+1));
            for(int i=0;i<5;i++) yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="Queued behind the reveal."),Is.True,"Then the queued notice shows.");
            Assert.That(sun.alpha,Is.EqualTo(1f).Within(.01f),"HUD floor indicator now shows Light.");
            // No replays: checkpoint restores and further knowledge changes leave known floors alone.
            game.RestoreCheckpointForTesting();yield return null;
            game.Knowledge.Notes[here]="Still here.";game.Read(here);
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.That(game.Interface.IdentityRevealsPlayed,Is.EqualTo(played+1));
            Assert.That(sun.alpha,Is.EqualTo(1f).Within(.01f));
        }

        /// <summary>the Gemstones tab is a centred stack with a fixed-width, content-hugging list.</summary>
        [UnityTest] public IEnumerator Journal_GemstonesTabIsCentredAndHugsItsContent()
        {
            var ui=game.Interface;ui.StopGuide();ui.ClearNotifications();
            game.Knowledge.Observe("g:2",true,"Test: a gemstone is on Floor 02.");
            game.Knowledge.Observe("g:3",true,"Test: a gemstone is on Floor 03.");
            game.Knowledge.Observe("n:1:Amber",true,"Test: Amber is on Floor 01.");
            ui.Journal(1);yield return null;yield return null;
            UnityEngine.Rect W(RectTransform r){var c=new Vector3[4];r.GetWorldCorners(c);return UnityEngine.Rect.MinMaxRect(c[0].x,c[0].y,c[2].x,c[2].y);}
            var rects=ui.GetComponentsInChildren<RectTransform>();
            var heading=ui.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Unresolved gemstone locations");
            Assert.That(heading.text,Is.EqualTo("Floors with Unknown Gemstones"));
            var rows=rects.Where(r=>r.name.StartsWith("Gemstone ") && r.name!="Gemstone column" && r.parent==heading.transform.parent).ToArray();
            Assert.That(rows.Length,Is.EqualTo(KnowledgeDatabase.GemNames.Length));
            float centre=W((RectTransform)heading.transform.parent).center.x;
            Assert.That(rows.Select(r=>W(r).width).Distinct().Count(),Is.EqualTo(1),"Every row has the same width.");
            Assert.That(rows.All(r=>Mathf.Abs(W(r).center.x-centre)<2f),Is.True,"The list is centred.");
            float scale=W(rows[0]).width/rows[0].rect.width;
            Assert.That(rows[0].rect.width,Is.LessThan(1300f),"Content-hugging, not stretched across the Journal.");
            // The unknown-gemstone floors: a centred heading, then their circles on a centred row beneath it.
            var circles=rects.Where(r=>r.parent==heading.transform.parent && (r.name=="Floor 02"||r.name=="Floor 03")).OrderBy(r=>r.position.x).ToArray();
            Assert.That(circles.Length,Is.EqualTo(2));
            Assert.That((W(circles[0]).xMin+W(circles[1]).xMax)/2,Is.EqualTo(centre).Within(2f),"Circles centred as a group.");
            Assert.That(W(circles[0]).yMax,Is.LessThan(W(heading.rectTransform).yMin),"Circles on their own row beneath the heading.");
            Assert.That(W(rows[0]).yMax,Is.LessThan(W(circles[0]).yMin),"The list sits beneath the circles.");
            var icon=rects.First(r=>r.parent==heading.transform.parent && r.name=="gem icon");
            Assert.That((W(icon).xMin+heading.rectTransform.position.x+heading.preferredWidth*scale)/2,Is.EqualTo(centre).Within(6f),"Heading centred with its icon.");
            // Headers aligned with their contents.
            var amber=rows.First(r=>r.name=="Gemstone Amber");
            RectTransform Child(RectTransform parent,string name)=>parent.GetComponentsInChildren<RectTransform>().First(r=>r.name==name);
            RectTransform Header(string name)=>rects.First(r=>r.name==name);
            Assert.That(W(Header("Gemstone column")).xMin,Is.EqualTo(W(Child(amber,"Name")).xMin).Within(1f),"Gemstone heading over the names.");
            Assert.That(W(Header("Floor column")).center.x,Is.EqualTo(W(Child(amber,"Floor 01")).center.x).Within(1f),"Floor heading over the circles.");
            Assert.That(W(Header("Status column")).xMin,Is.EqualTo(W(Child(amber,"Gem status mark")).xMin).Within(1f),"Status heading over the status marks.");
            float width=ui.GemListWidth;
            Capture("JournalGemstonesCentred",1280,720);Capture("JournalGemstonesCentred",1920,1080);
            // A status change never changes the list's width.
            Floor.Chest.Open();yield return new WaitForSecondsRealtime(2f);
            game.Player.GemCarrier.Carry(Floor.Chest.Contents);
            ui.Journal(1);yield return null;yield return null;
            Assert.That(ui.GemListWidth,Is.EqualTo(width));
        }

        /// <summary>an identity learned while reading waits two full seconds after the inscription closes.</summary>
        [UnityTest,Timeout(30000)] public IEnumerator Identity_RevealAfterTwoSecondsOfReadingWhileOpen()
        {
            // left open, the reveal follows two seconds after the inscription became readable.
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            int here=game.CurrentFloor,played=game.Interface.IdentityRevealsPlayed;
            Assert.That(game.Knowledge.Identity(here),Is.EqualTo(KnowledgeState.Unknown));
            var prompt=game.Player.PromptUI;
            prompt.ShowInscription(here);yield return null;
            Assert.That(prompt.IsReading,Is.True);
            game.Knowledge.Observe($"i:{here}",false,"Test: established by the inscription.");
            float readable=prompt.ReadableSince;
            yield return new WaitForSecondsRealtime(1.6f);
            Assert.That(game.Interface.IdentityRevealActive,Is.False,"Not before two seconds of reading.");
            for(float t=0;!game.Interface.IdentityRevealActive && t<3f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.IdentityRevealActive,Is.True,"Plays while the inscription stays open.");
            Assert.That(Time.time-readable,Is.InRange(1.95f,2.15f),"Two seconds from readable, no extra delay.");
            Assert.That(prompt.IsReading,Is.True,"The inscription stays open beneath it.");
            // The reveal draws above the inscription (the interface canvas sorts above the prompt canvas).
            var revealCanvas=game.Interface.GetComponentInParent<Canvas>().rootCanvas;var promptCanvas=prompt.GetComponentInParent<Canvas>().rootCanvas;
            Assert.That(revealCanvas.sortingOrder,Is.GreaterThan(promptCanvas.sortingOrder),"Reveal above the inscription popup.");
            Capture("IdentityRevealOverInscription",1280,720);
            for(float t=0;game.Interface.IdentityRevealActive && t<6f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(prompt.IsReading,Is.True,"Reading continues afterwards.");
            prompt.HideReading();
            yield return new WaitForSecondsRealtime(.8f);
            Assert.That(game.Interface.IdentityRevealActive,Is.False,"Closing afterwards never replays it.");
            Assert.That(game.Interface.IdentityRevealsPlayed,Is.EqualTo(played+1));
        }

        [UnityTest,Timeout(30000)] public IEnumerator Identity_ClosingTheInscriptionEarlyRevealsAtOnce()
        {
            game.Interface.StopGuide();game.Interface.ClearNotifications();
            int here=game.CurrentFloor,played=game.Interface.IdentityRevealsPlayed;
            var prompt=game.Player.PromptUI;
            prompt.ShowInscription(here);yield return null;
            game.Knowledge.Observe($"i:{here}",false,"Test: established by the inscription.");
            yield return new WaitForSecondsRealtime(.8f);
            Assert.That(game.Interface.IdentityRevealActive,Is.False);
            prompt.HideReading();float closed=Time.time;
            for(float t=0;!game.Interface.IdentityRevealActive && t<2f;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.IdentityRevealActive,Is.True);
            Assert.That(Time.time-closed,Is.LessThan(.1f),"Closing early reveals immediately.");
            prompt.ShowInscription(here);yield return null;prompt.HideReading();
            for(float t=0;game.Interface.IdentityRevealActive && t<6f;t+=Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.Interface.IdentityRevealsPlayed,Is.EqualTo(played+1),"No duplicate reveal.");
        }

        [UnityTest,Timeout(120000)] public IEnumerator Save_CheckpointAndKnowledgeSurviveRestart()
        {
            Assert.That(SaveGame.HasFile,Is.True,"New Game saves its initial checkpoint.");
            var sanctuary=RestoreFirstSanctuary();
            var data=SaveGame.Read(out string error);
            Assert.That(error,Is.Null);Assert.That(data.restored,Is.EqualTo(1),"Checkpoint auto-saved with the restored sanctuary.");
            // Knowledge earned after the checkpoint is saved; physical progress after it is not.
            int other=game.Tower.Floors.First(f=>f!=sanctuary && f.FloorNumber!=game.CurrentFloor).FloorNumber;
            game.Read(other);
            game.Knowledge.Observe($"g:{sanctuary.FloorNumber}",true,"Test observation after the checkpoint.");
            game.Knowledge.Notes[other]="Remember this tablet.";
            var consumed=game.Tower.GetFloor(other).ElixirStand;consumed.RestoreState(true);
            int facts=game.Knowledge.Facts.Count;
            game.Interface.Pause();yield return null;
            Click("Save and exit");yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("confirm"));
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains("Your latest checkpoint, remaining lives and all journal discoveries will be saved.")),Is.True);
            Click("Confirm");yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("main"));

            // Restart: a fresh scene has no in-memory session; Continue loads the save.
            SceneManager.LoadScene("BeneathTheVeil_Tower");yield return null;yield return null;
            game=GameSession.Active;
            Assert.That(game.HasStarted,Is.False);
            var resume=game.Interface.GetComponentsInChildren<Button>().First(b=>b.name=="Continue");
            Assert.That(resume.interactable,Is.True,"Continue offered from the persistent save.");
            Click("Continue");yield return null;yield return null;
            Assert.That(game.HasStarted,Is.True);Assert.That(game.Interface.IsModal,Is.False);
            Assert.That(game.RemainingLives,Is.EqualTo(3),"New Game starts with three lives.");
            Assert.That(game.Tower.GetFloor(sanctuary.FloorNumber).Sanctuary.IsRestored,Is.True,"Restored sanctuary preserved.");
            Assert.That(game.Tower.GetFloor(sanctuary.FloorNumber).SectorGates.IsWithdrawn,Is.True,"Restored sanctuary gates remain withdrawn after Continue.");
            Assert.That(game.RestoredCount,Is.EqualTo(1));
            Assert.That(game.Knowledge.Inscriptions.ContainsKey(other),Is.True,"Inscription read after the checkpoint retained.");
            Assert.That(game.Knowledge.Value($"g:{sanctuary.FloorNumber}"),Is.True);
            Assert.That(game.Knowledge.Notes[other],Is.EqualTo("Remember this tablet."));
            Assert.That(game.Knowledge.Facts.Count,Is.EqualTo(facts),"All earned facts restored.");
            Assert.That(game.Tower.GetFloor(other).ElixirStand.IsConsumed,Is.False,"Physical change after the checkpoint is not saved.");
            Assert.That(game.Vitality,Is.EqualTo(game.Rules.maximumVitality));
        }

        [UnityTest,Timeout(120000)] public IEnumerator Save_OverwriteAndInvalidFilesAreHandled()
        {
            RestoreFirstSanctuary();
            game.ObserveRoutes(1);game.Interface.Journal(4);yield return null;
            Click("Start floor 16");yield return null;
            Assert.That(game.Interface.PlannerGraphNodeCount,Is.GreaterThan(1));
            game.Interface.Close();yield return null;
            Assert.That(SaveGame.Read(out _).restored,Is.EqualTo(1));
            // A second checkpoint overwrites the slot.
            game.Knowledge.Notes[3]="Second save.";
            Assert.That(game.SaveProgress(),Is.True);
            Assert.That(SaveGame.Read(out _).knowledge.notes.Any(n=>n.text=="Second save."),Is.True);

            // New Game over an existing save asks first, then replaces it.
            int backupsBefore = System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(SaveGame.FilePath),
                System.IO.Path.GetFileName(SaveGame.FilePath) + ".backup-*").Length;
            game.Interface.Pause();yield return null;Click("Save and exit");yield return null;Click("Confirm");yield return null;
            Click("New game");yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("confirm"),"New Game over a save requires confirmation.");
            Click("Confirm");
            SaveData fresh=null;
            for(int i=0;i<60;i++){fresh=SaveGame.Read(out _);if(fresh!=null && fresh.restored==0) break;yield return new WaitForSecondsRealtime(.05f);}
            Assert.That(fresh.restored,Is.EqualTo(0),"New Game replaced the save.");Assert.That(fresh.knowledge.notes,Is.Empty);
            Assert.That(fresh.remainingLives, Is.EqualTo(3));
            Assert.That(game.RemainingLives, Is.EqualTo(3), "New Game resets the lives.");
            Assert.That(System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(SaveGame.FilePath),
                System.IO.Path.GetFileName(SaveGame.FilePath) + ".backup-*").Length, Is.GreaterThan(backupsBefore),
                "The previous save is preserved before starting a new run.");
            Assert.That(game.Interface.PlannerGraphNodeCount,Is.Zero,"New Game discards the previous session's graph and earned connections.");

            // Legacy inscription data and lives are rejected without quarantining or changing the old save.
            string validSave = System.IO.File.ReadAllText(SaveGame.FilePath);
            SaveData legacy = JsonUtility.FromJson<SaveData>(validSave);
            legacy.ruleset = null; legacy.remainingLives = 0;
            System.IO.File.WriteAllText(SaveGame.FilePath, JsonUtility.ToJson(legacy));
            string preservedLegacy = System.IO.File.ReadAllText(SaveGame.FilePath);
            Assert.That(game.LoadSaved(), Is.False);
            Assert.That(game.LastSaveError, Does.Contain("predates the balanced inscription configuration"));
            Assert.That(SaveGame.HasFile, Is.True);
            Assert.That(System.IO.File.ReadAllText(SaveGame.FilePath), Is.EqualTo(preservedLegacy));
            Assert.That(System.IO.File.Exists(SaveGame.FilePath + ".corrupt"), Is.False);
            System.IO.File.WriteAllText(SaveGame.FilePath, validSave);

            // Corrupt, tampered and missing files fail gracefully and leave the session untouched.
            int floor=game.CurrentFloor;
            System.IO.File.WriteAllText(SaveGame.FilePath,"{ not json");
            Assert.That(game.LoadSaved(),Is.False);Assert.That(game.LastSaveError,Is.Not.Null);
            Assert.That(System.IO.File.Exists(SaveGame.FilePath+".corrupt"),Is.True,"Unusable save set aside.");
            Assert.That(SaveGame.HasFile,Is.False);
            Assert.That(game.SaveProgress(),Is.True);
            var tampered=SaveGame.Read(out _);tampered.checkpoint.hp=0;
            System.IO.File.WriteAllText(SaveGame.FilePath,JsonUtility.ToJson(tampered));
            Assert.That(game.LoadSaved(),Is.False,"Invalid values rejected before any state changes.");
            Assert.That(game.CurrentFloor,Is.EqualTo(floor));
            SaveGame.Delete();
            Assert.That(game.LoadSaved(),Is.False);Assert.That(game.LastSaveError,Does.Contain("No saved"));
            Assert.That(game.HasStarted,Is.True);
        }

        private TMP_Text GuidePart(string n)=>game.Interface.GetComponentsInChildren<TMP_Text>(true).First(t=>t.name==n);
        private IEnumerator GuideWaitPage(int page,float seconds,string because)
        {
            for(float t=0;t<seconds && game.Interface.GuidePage!=page;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.GuidePage,Is.EqualTo(page),because);
            // The page can change in the input handler after this frame's panel was drawn.
            yield return null; yield return null;
        }
        /// <summary>
        /// Observation-only steps remain in place after the former dwell period and advance only on a fresh E.
        /// </summary>
        private IEnumerator GuideObserve(string what)
        {
            var ui=game.Interface;
            for(float t=0;t<8 && !ui.GuideObserving;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(ui.GuideObserving,Is.True,$"{what}: an observation step.");
            int page=ui.GuidePage,step=ui.GuideStep;
            if(ui.GuideTyping) yield return Press(Key.E,.1f);
            for(float t=0;t<8 && GuidePart("Guide action label").text!="Next";t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(ui.GuidePage,Is.EqualTo(page),$"{what}: revealing text does not advance.");
            Assert.That(ui.GuideStep,Is.EqualTo(step),$"{what}: revealing text does not skip the observation.");
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Next"),$"{what}: a manual Next action is available.");
            if(page!=GameInterface.PLookElixir && page!=GameInterface.PElevator)
                Assert.That(ui.GuideHighlightName,Is.Not.Null,$"{what}: the element remains highlighted.");
            yield return new WaitForSecondsRealtime(1.3f);
            Assert.That(ui.GuidePage,Is.EqualTo(page),$"{what}: does not advance automatically.");
            Assert.That(ui.GuideStep,Is.EqualTo(step),$"{what}: does not advance automatically.");
            yield return Press(Key.E,.1f);
            for(float t=0;t<4 && ui.GuidePage==page && ui.GuideStep==step;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(ui.GuidePage!=page || ui.GuideStep!=step,Is.True,$"{what}: a fresh E advances it.");
        }
        /// <summary>Waits for the reading time, then a fresh Enter continues to the next page.</summary>
        private IEnumerator GuideContinue(int next)
        {
            for(float t=0;t<8 && !game.Interface.GuideReady;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(game.Interface.GuideReady,Is.True,$"Page {game.Interface.GuidePage} becomes ready.");
            yield return Press(Key.E,.1f);
            yield return GuideWaitPage(next,2,$"Enter continues to page {next}.");
        }
        /// <summary>Opens the Journal for a lesson (J), which continues to <paramref name="next"/> inside it.</summary>
        private IEnumerator GuideJournalOpen(int next)
        {
            yield return Press(Key.J,.1f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("journal"));
            yield return GuideWaitPage(next,6,"Opening the Journal continues the lesson.");
            Assert.That(game.Interface.GuidePanelVisible,Is.True,"The lesson stays visible over the Journal.");
        }
        /// <summary>A close page: J closes the Journal and continues to <paramref name="next"/>.</summary>
        private IEnumerator GuideJournalClose(int next)
        {
            for(float t=0;t<8 && game.Interface.GuideTyping;t+=Time.unscaledDeltaTime) yield return null;
            yield return Press(Key.J,.1f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo(""),"Closing is allowed when the lesson says so.");
            yield return GuideWaitPage(next,10,"Closing the Journal completes the lesson.");
        }

        [UnityTest,Timeout(300000)] public IEnumerator Guide_AllPagesFollowRealActionsWithTypewriterBackAndClosingHold()
        {
            GameInterface.GuideReadingDelay=.5f;
            var ui=game.Interface;
            var arrowMonitor=ui.gameObject.AddComponent<TutorialActionArrowMonitor>();arrowMonitor.Interface=ui;
            ui.ClearNotifications();ui.StartGuide();
            yield return null;yield return null;
            Assert.That(ui.GuideActive,Is.True);Assert.That(ui.GuidePage,Is.EqualTo(0));
            Assert.That(GuidePart("Guide counter").text,Is.EqualTo("1 / "+GameInterface.GuidePageCount));
            // Top centre, just below the Esc / T shortcuts, horizontally centred.
            var shortcut=ui.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Tutorial log shortcut");
            Assert.That(ui.GuidePanelRect.anchoredPosition.x+ui.GuidePanelRect.sizeDelta.x/2,Is.EqualTo(960).Within(1f),"Panel centred.");
            float gap=-ui.GuidePanelRect.anchoredPosition.y-(-shortcut.anchoredPosition.y+shortcut.sizeDelta.y);
            Assert.That(gap,Is.InRange(8f,30f),"Just below the HUD shortcuts, with modest padding.");
            Assert.That(ui.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Guide objective" || t.name=="Guide progress label"),Is.False,"No lesson headers or progress bars.");
            var body=GuidePart("Guide text");
            Assert.That(body.text,Does.Contain("<b>Floor 21.</b>"));
            Assert.That(ui.GuideTyping,Is.True,"Typewriter reveal.");
            float reserved=body.rectTransform.rect.height;
            yield return Press(Key.E,.1f);
            Assert.That(ui.GuideTyping,Is.False,"Enter reveals the rest of the text...");
            Assert.That(ui.GuidePage,Is.EqualTo(0),"...without also continuing.");
            Assert.That(body.rectTransform.rect.height,Is.EqualTo(reserved).Within(.01f),"The full text's space was reserved.");
            UnityEngine.Rect W(RectTransform r){var c=new Vector3[4];r.GetWorldCorners(c);return UnityEngine.Rect.MinMaxRect(c[0].x,c[0].y,c[2].x,c[2].y);}
            var panel=W(ui.GuidePanelRect);
            AssertSkipBeside("page 1",false);
            var separator=W(ui.GuidePanelRect.Find("Guide separator") as RectTransform);var action=W(ui.GuidePanelRect.Find("Guide action") as RectTransform);
            // above the footer, its padding plus the (now compact, 12-unit) pointer zone.
            float scale=panel.height/ui.GuidePanelRect.rect.height;
            Assert.That(separator.yMin-action.yMax,Is.EqualTo(action.yMin-panel.yMin+12*scale).Within(1.5f),"Footer padding plus the pointer zone above; padding below.");
            Capture("GuidePage01",1280,720);
            Assert.That(game.Player.Controller.WalkingLocked,Is.True,"Walking starts with the movement lesson.");
            yield return GuideContinue(1);
            Assert.That(game.Player.Controller.WalkingLocked,Is.True,"Walking starts with the movement lesson (page 3).");
            // Back revisits without repeating anything; returning needs no new reading time.
            yield return Press(Key.Q,.1f);
            Assert.That(ui.GuidePage,Is.EqualTo(0));Assert.That(ui.GuideTyping,Is.False);
            yield return Press(Key.E,.1f);Assert.That(ui.GuidePage,Is.EqualTo(1));
            Assert.That(GuidePart("Guide text").text,Does.Contain("<b>six gemstones</b>"));
            yield return GuideContinue(GameInterface.PMove);
            Assert.That(game.Player.Controller.WalkingLocked,Is.False);

            // Page 3 — movement: look, walk and sprint.
            Stage(new Vector3(-3f,.05f,-4f));
            yield return Press(Key.E,.1f); // reveal
            for(int i=0;i<30;i++){game.Player.Controller.transform.Rotate(0,5,0);yield return null;}
            game.Player.Controller.transform.rotation=Quaternion.Euler(0,90,0);game.Player.Controller.SetPitch(0);
            Keys(Key.W,Key.LeftShift);yield return new WaitForSecondsRealtime(1.4f);Keys();
            yield return GuideWaitPage(GameInterface.PRead,6,$"Demonstrating the controls completes the movement lesson (progress {ui.GuideMoveProgress}).");
            // The left mouse button reveals text too.
            yield return null;MouseButtons(true);yield return new WaitForSecondsRealtime(.1f);MouseButtons(false);yield return new WaitForSecondsRealtime(.1f);
            Assert.That(ui.GuideTyping,Is.False);Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PRead));

            // Pages 4-6 — read the real tablet; the next two pages are read with the inscription open.
            Stage(new Vector3(0,.05f,-5.35f));
            yield return Use(Floor.InscriptionTablet);
            Assert.That(game.Player.PromptUI.IsReading,Is.True);
            yield return GuideWaitPage(GameInterface.PReadBoth,14,"Reading the inscription continues the lesson.");
            Assert.That(game.Player.PromptUI.IsReading,Is.True,"The inscription stays open.");
            Assert.That(ui.GuidePanelVisible,Is.True,"The guide stays readable over the inscription.");
            Capture("GuideReadingPage",1280,720);
            yield return GuideContinue(GameInterface.PCloseRead);
            Assert.That(game.Player.PromptUI.IsReading,Is.True,"E turned the guide's page without closing the inscription.");
            for(float t=0;t<8 && ui.GuideTyping;t+=Time.unscaledDeltaTime) yield return null;
            yield return Press(Key.E,.1f);
            Assert.That(game.Player.PromptUI.IsReading,Is.False,"Page 6: E closes the inscription.");
            yield return GuideWaitPage(GameInterface.PLookElixir,6,"Closing the inscription continues.");

            // Page 7 — look at the elixir. Objective guidance first: visible -> marker; behind -> edge chevron.
            var standCentre=Floor.ElixirStand.GetComponent<Collider>().bounds.center;
            Aim(standCentre+Vector3.up*1.1f);for(int i=0;i<30;i++) yield return null;
            Assert.That(ui.GuideMarkerState,Is.EqualTo("marker"));Assert.That(ui.GuideMarkerLabel,Is.EqualTo("Elixir"));
            Assert.That(ui.GuideOutlineShown,Is.True,"Silhouette glow on the target.");
            Assert.That(ui.GuideGlowTargets.Count,Is.GreaterThan(0),"the elixir's own meshes are traced.");
            Assert.That(ui.GetComponentsInChildren<RectTransform>(true).Any(r=>r.name=="Guide target halo"),Is.False,"No screen-space haze over the object.");
            Assert.That(Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Any(l=>l.name=="Guide glow light"),Is.False,"No light illuminating the surroundings.");
            Capture("GuideObjectiveMarker",1280,720);
            Aim(game.Player.transform.position*2-standCentre+Vector3.up*1.6f);for(int i=0;i<30;i++) yield return null;
            Assert.That(ui.GuideMarkerState,Is.EqualTo("edge"),"Target behind the player: edge chevron.");
            Assert.That(Mathf.Abs(ui.GuideEdgeDirection.x),Is.GreaterThan(.8f),"Behind the player: points sideways, the way to turn.");
            Capture("GuideObjectiveEdge",1280,720);
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PLookElixir));
            Aim(standCentre);yield return null;yield return null;
            yield return GuideObserve("The elixir");
            yield return GuideWaitPage(GameInterface.PPickUp,6,"Looking at the elixir.");
            // Page 8 — pick up; page 9 — return it (drinking stays blocked).
            yield return Press(Key.F,.1f);
            yield return GuideWaitPage(GameInterface.PReturn,6,"Picking up the elixir.");
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Return the elixir"));
            Assert.That(ui.GuideMarkerLabel,Is.EqualTo("Elixir platform"));
            yield return Press(Key.E,game.Player.ElixirTargeting.DrinkHoldDuration+.3f);
            Assert.That(Floor.ElixirStand.IsConsumed,Is.False,"No drinking during the guide.");
            yield return Press(Key.F,.1f);
            yield return GuideWaitPage(GameInterface.PReturn+1,6,"Returning the elixir.");
            Assert.That(Floor.ElixirStand.IsAvailable,Is.True);
            yield return GuideContinue(GameInterface.PSigil);
            // Restrictions: unneeded menus stay closed on explanation pages.
            yield return Press(Key.J,.1f);Assert.That(ui.IsModal,Is.False,"The Journal opens only in its lessons.");
            yield return Press(Key.R,.1f);yield return Press(Key.T,.1f);Assert.That(ui.IsModal,Is.False);
            yield return GuideContinue(GameInterface.PThrow);

            // Page 12 — retrieve the elixir, then break Floor 02's veil.
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Pick up the elixir"));
            Aim(Floor.ElixirStand.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            yield return Press(Key.F,.1f);Assert.That(game.Player.ElixirTargeting.IsHolding,Is.True);
            var sigil=game.Tower.GetFloor(2).WisdomArea;
            Stage(new Vector3(Mathf.Sin(135*Mathf.Deg2Rad)*3.3f,.05f,Mathf.Cos(135*Mathf.Deg2Rad)*3.3f));
            Aim(sigil.CenterPoint);yield return null;yield return null;
            Assert.That(game.Player.ElixirTargeting.CurrentTarget,Is.SameAs(sigil));
            yield return null;Assert.That(ui.GuideMarkerState,Is.EqualTo("ready"),"Targeted veil: the marker gives way to the throw prompt.");
            MouseButtons(true);yield return new WaitForSecondsRealtime(.7f);MouseButtons(false);
            for(float t=0;t<20 && ui.GuidePage!=GameInterface.PEvaluate;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PEvaluate));
            Assert.That(RevealResultMarker.Active,Is.GreaterThan(0),"The result marker finishes independently after the next instruction appears.");
            Assert.That(ui.GuidePanelVisible,Is.True,"The completed throw immediately presents its explanation.");
            Assert.That(game.Knowledge.Value("g:2"),Is.False);
            Assert.That(game.Knowledge.Identity(1),Is.EqualTo(KnowledgeState.ConfirmedNight),"Deduced by the real rules, not granted.");
            yield return GuideContinue(GameInterface.PJournalCheck);

            // Page 14 — Journal: Floor 01's entry, then the Inscriptions tab.
            Assert.That(ui.GetComponentsInChildren<Image>().Any(i=>i.name.StartsWith("Guide highlight")),Is.True,"Journal icon highlighted.");
            yield return Press(Key.J,.1f);Assert.That(ui.CurrentScreen,Is.EqualTo("journal"));
            yield return null;yield return null;
            Assert.That(ui.JournalTab,Is.EqualTo(0));Assert.That(ui.GuideHighlightName,Is.Not.Null,"Floor 01's entry highlighted.");
            Assert.That(ui.GetComponentsInChildren<Button>().First(b=>b.name=="Tab Inscriptions").enabled,Is.False,"Tabs wait for their step.");
            yield return Press(Key.Escape,.1f);Assert.That(ui.CurrentScreen,Is.EqualTo("journal"),"The Journal stays open until the lesson says to close it.");
            yield return GuideObserve("Floor 01's entry");
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PJournalCheck),"Steps stay inside one page.");
            yield return null;Click("Tab Inscriptions");
            yield return GuideObserve("The inscriptions");
            yield return GuideWaitPage(GameInterface.PNightLight,8,"Reviewing the inscriptions.");
            Capture("GuideJournalInscriptions",1280,720);
            // Page 15 — Night vs. Light, then close.
            Click("Tab Night vs. Light");
            yield return GuideObserve("Night vs. Light floors");
            // the exit lesson's panel sits beside the Close button it points at, never over it.
            yield return null;yield return null;
            var closeTarget=ui.GetComponentsInChildren<RectTransform>().First(r=>r.name=="Close journal");
            var cc=new Vector3[4];closeTarget.GetWorldCorners(cc);var pc=new Vector3[4];ui.GuidePanelRect.GetWorldCorners(pc);
            Assert.That(new Rect(cc[0],cc[2]-cc[0]).Overlaps(new Rect(pc[0],pc[2]-pc[0])),Is.False,"Never over the Close button.");
            Assert.That(ui.GuideAttentionTarget,Is.EqualTo("Guide key J"),"The keyboard instruction points only at J; Close stays highlighted for context.");
            Capture("Stars11TutorialClose",1280,720);
            Capture("Stars11TutorialClose",1920,1200);
            yield return GuideJournalClose(GameInterface.PChest);

            // Page 16 — chest; page 17 — trackers (HUD, Floors tab gemstone, Gemstones tab).
            Stage(new Vector3(0,.05f,-5.35f));
            float chestWidth=ui.GuidePanelRect.sizeDelta.x;
            yield return Use(Floor.Chest);
            // opening the chest, then collecting its gemstone, completes the lesson.
            for(float t=0;t<6 && GuidePart("Guide action label").text!="Collect the Amber";t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Collect the Amber"));
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PChest),"Opening alone does not finish the lesson.");
            Assert.That(ui.GuidePanelRect.sizeDelta.x,Is.EqualTo(chestWidth).Within(.01f),"the panel keeps its size as the step changes.");
            // The gemstone can be taken once the lid has opened and it has risen.
            var amber=Floor.Chest.Contents;
            for(float t=0;t<6 && game.Player.Current!=amber;t+=Time.unscaledDeltaTime){Aim(amber.GetComponent<Collider>().bounds.center);yield return null;}
            yield return Use(amber);
            yield return GuideWaitPage(GameInterface.PTrackers,12,"Collecting the gemstone moves straight on to the tracker.");
            // The tracker: screen dimmed around the Objectives panel, which carries the inner white glow; E continues.
            yield return new WaitForSecondsRealtime(.6f);
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Guide highlight Objectives panel" && r.Find("Guide highlight shape/Guide inner glow")!=null),Is.True,"Inner glow on the Objectives panel.");
            Assert.That(ui.GuideSpotlightAlpha,Is.EqualTo(GameInterface.GuideObjectivesDim).Within(.01f),"The rest of the screen is dimmed.");
            Assert.That(ui.GuideSpotlightHoles,Is.EqualTo(1));
            Capture("GuideTracker",1280,720);
            yield return GuideObserve("The Objectives tracker");
            yield return new WaitForSecondsRealtime(.1f);
            Assert.That(ui.GuideFadingHighlights,Is.GreaterThan(0),"The tracker highlight fades out.");
            yield return Press(Key.J,.1f);Assert.That(ui.CurrentScreen,Is.EqualTo("journal"));
            yield return null;yield return null;Assert.That(ui.GuideHighlightName,Is.Not.Null,"Floor 01's gemstone highlighted.");
            yield return GuideObserve("Floor 01's gemstone");
            yield return null;Click("Tab Gemstones");
            yield return GuideObserve("The gemstones");
            yield return GuideJournalClose(GameInterface.PRestore);

            // Page 18 — restore the sanctuary with the collected Amber.
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Place the Amber"),"The control shown follows the step.");
            yield return WalkTo(Floor.transform.position+new Vector3(3.8f,.05f,-3.6f));
            foreach(float angle in new[]{125f,100f,75f,50f,25f})
                yield return WalkTo(Floor.transform.position+new Vector3(Mathf.Sin(angle*Mathf.Deg2Rad)*4.55f,.05f,Mathf.Cos(angle*Mathf.Deg2Rad)*4.55f));
            yield return WalkTo(Floor.Sanctuary.ApproachPoint.position+Vector3.up*.05f);
            yield return Use(Floor.Sanctuary);
            yield return GuideWaitPage(GameInterface.PRecover,25,"Restoring the sanctuary.");
            // Progress survives a checkpoint return and a save.
            int saved=ui.GuideSaveValue;Assert.That(saved,Is.EqualTo(GameInterface.PRecover+1));
            game.RestoreCheckpointForTesting();yield return null;yield return null;
            Assert.That(ui.GuideActive,Is.True);Assert.That(ui.GuideReached,Is.EqualTo(GameInterface.PRecover));
            ui.RestoreGuide(0);Assert.That(ui.GuideActive,Is.False,"Finished, skipped or older saves never restart it.");
            ui.RestoreGuide(saved);yield return null;Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PRecover));
            yield return GuideContinue(GameInterface.PRecover+1);
            yield return GuideContinue(GameInterface.PElevator);

            // Page 22 — inspect the elevator destinations without travelling.
            foreach(float angle in new[]{25f,50f,75f,100f,125f})
                yield return WalkTo(Floor.transform.position+new Vector3(Mathf.Sin(angle*Mathf.Deg2Rad)*4.55f,.05f,Mathf.Cos(angle*Mathf.Deg2Rad)*4.55f));
            yield return WalkTo(Floor.transform.position+new Vector3(3.8f,.05f,-3.6f));
            yield return WalkTo(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            yield return WalkTo(game.Tower.GetArrivalPoint(1).position);
            ElevatorPanel elevator=game.Tower.GetArrivalPoint(1).parent.GetComponentInChildren<ElevatorPanel>();
            var destination=elevator.Buttons.First(b=>b.Available);
            Aim(destination.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            yield return GuideObserve("Elevator destinations");
            yield return GuideWaitPage(GameInterface.PElevator+1,6,"Looking over the elevator's destinations.");
            Assert.That(game.CurrentFloor,Is.EqualTo(1));
            yield return GuideContinue(GameInterface.PElevator+2);
            yield return GuideContinue(GameInterface.PRoutesJournal);

            // Pages 25-26 — routes in the Journal; select the connected Floor 16.
            int route=ui.GuideRouteFloor;
            yield return Press(Key.J,.1f);Assert.That(ui.CurrentScreen,Is.EqualTo("journal"));
            // each of Floor 01's route circles is highlighted on its own (never one box around them),
            // each with its own exact-shape spotlight hole.
            for(float t=0;t<4 && ui.GuideStep<1;t+=Time.unscaledDeltaTime) yield return null;
            yield return null;yield return null;
            int routes=game.Knowledge.Outgoing(1).Length;
            Assert.That(ui.GuideHighlightCount,Is.EqualTo(routes),"One highlight per route circle.");
            Assert.That(ui.GuideHighlightTargetNames.All(n=>n.StartsWith("Floor ")),Is.True,string.Join(",",ui.GuideHighlightTargetNames));
            Assert.That(ui.GuideSpotlightHoles,Is.EqualTo(routes));
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Guide highlight Connections area"),Is.False,"No grouped box.");
            // a slim inner glow on the small circles, in proportion to them.
            Assert.That(ui.GuideInnerGlowLast,Is.LessThanOrEqualTo(GameInterface.GuideGlowMaxBand*(1+GameInterface.GuideGlowSwing)+.01f));
            yield return new WaitForSecondsRealtime(.4f);Capture("GuideJournalRouteCircles",1280,720);
            yield return GuideObserve("Floor 01's routes");
            yield return GuideWaitPage(GameInterface.PConnected,8,"Checking Floor 01's connections.");
            var circle=ui.GetComponentsInChildren<Button>().First(b=>b.name==$"Floor {route:00}" && b.enabled);
            circle.onClick.Invoke();
            yield return null;yield return null;
            Assert.That(ui.GuideFadingHighlights,Is.GreaterThan(0),"the finished lesson's highlight fades out rather than vanishing.");
            yield return GuideWaitPage(GameInterface.PPlannerOpen,8,"Selecting the connected floor scrolls to its entry.");
            yield return new WaitForSecondsRealtime(GameInterface.GuideHighlightFadeOut+.15f);
            Assert.That(ui.GuideFadingHighlights,Is.EqualTo(0),"...and is gone once faded.");
            // Pages 27-32 — the Route Planner.
            Click("Tab Route Planner");
            yield return GuideWaitPage(GameInterface.PSelectCurrent,4,"Opening the Route Planner.");
            yield return GuideObserve("The left route display before the controls");
            Assert.That(ui.GuideStep,Is.EqualTo(1));
            Click("Start floor 01");
            yield return GuideWaitPage(GameInterface.PSelectNext,4,"Selecting the current floor.");
            var next=ui.GetComponentsInChildren<Button>().First(b=>b.name.StartsWith($"Graph node {route:00} #") && b.enabled);
            next.onClick.Invoke();
            yield return GuideWaitPage(GameInterface.PSetStart,4,"Selecting the next floor.");
            Capture("GuidePlannerGraph",1280,720);
            // once the context menu is open, only its required action is highlighted.
            GraphMenuOpen(GraphNode(1));yield return null;yield return null;
            Assert.That(ui.GuideHighlightTargetNames,Is.EqualTo(new[]{"Graph menu Set as Start"}));
            Assert.That(ui.GetComponentsInChildren<RectTransform>(true).Any(r=>r.name=="Guide menu spotlight"),Is.True,"The other actions are dimmed.");
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Guide highlight Graph menu"),Is.False,"Never the whole menu.");
            yield return new WaitForSecondsRealtime(.4f);Capture("GuidePlannerMenuStart",1280,720);
            OpenMenuAction("Set as Start");
            yield return GuideWaitPage(GameInterface.PSetDest,4,"Setting the start.");
            GraphMenuOpen(ui.GetComponentsInChildren<Button>().First(b=>b.name.StartsWith($"Graph node {route:00} #") && b.enabled));
            yield return null;yield return null;
            Assert.That(ui.GuideHighlightTargetNames,Is.EqualTo(new[]{"Graph menu Set as Destination"}));
            yield return new WaitForSecondsRealtime(.4f);Capture("GuidePlannerMenuDestination",1280,720);
            OpenMenuAction("Set as Destination");
            yield return GuideWaitPage(GameInterface.PShowRoute,4,"Setting the destination.");
            Assert.That(ui.PlannedRoute.Floors.Count,Is.EqualTo(2));
            Click("Toggle route overlay");yield return null;yield return null;
            Assert.That(ui.PlannedRoute.Visible,Is.True);
            yield return Press(Key.J,.1f);Assert.That(ui.CurrentScreen,Is.EqualTo(""));
            yield return null;yield return null;
            yield return Press(Key.R,.1f);
            yield return GuideWaitPage(GameInterface.PLogInfo,6,"Hiding the route.");
            Assert.That(ui.PlannedRoute.Visible,Is.False);
            Assert.That(ui.GetComponentsInChildren<Image>().Any(i=>i.name=="Guide highlight Tutorial log shortcut"),Is.True,"Tutorial Log shortcut highlighted.");
            yield return GuideContinue(GameInterface.PObjectLesson);

            // Page 34 — the inscription's own lesson with T.
            yield return WalkTo(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            Aim(Floor.InscriptionTablet.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            Assert.That(game.Player.Current,Is.SameAs(Floor.InscriptionTablet));
            yield return Press(Key.T,.1f);
            Assert.That(ui.CurrentScreen,Is.EqualTo("tutorialLog"));
            Assert.That(ui.GuidePanelVisible,Is.True);
            Capture("GuideTutorialLog",1280,720);
            yield return null;yield return null;
            yield return Press(Key.T,.1f);
            Assert.That(ui.IsModal,Is.False);
            yield return GuideWaitPage(GameInterface.PFinal,12,$"Closing the lesson leads to the last page (step {ui.GuideStep}, screen {ui.CurrentScreen}).");

            // Page 35 — a single fresh E press.
            Assert.That(GuidePart("Guide text").text,Does.Contain("You are ready. Good luck on your journey."));
            Assert.That(GuidePart("Guide counter").text,Is.EqualTo($"{GameInterface.GuidePageCount} / {GameInterface.GuidePageCount}"));
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Begin your journey"));
            yield return new WaitForSecondsRealtime(1.2f);
            Capture("GuideQuote",1280,720);
            Assert.That(ui.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Guide hold tag"),Is.False,"No HOLD tag: a press is enough.");
            yield return Press(Key.E,.1f);
            yield return new WaitForSecondsRealtime(.6f);
            Assert.That(ui.GuideActive,Is.False);Assert.That(ui.GuideSaveValue,Is.Zero);
            Assert.That(arrowMonitor.Maximum,Is.EqualTo(1),"Every page and transition use at most one UI action arrow.");
            Assert.That(ui.GuideMarkerState,Is.EqualTo("none"));Assert.That(ui.GuideOutlineShown,Is.False,"Guidance removed after the tutorial.");
            Assert.That(BeneathTheVeil.Player.PlayerInteractor.Gate,Is.Null,"All restrictions are lifted afterwards.");
            Assert.That(BeneathTheVeil.Player.PlayerInteractor.ReadingCloseGate,Is.Null);
            Assert.That(BeneathTheVeil.Player.ElixirTargeting.ThrowGate,Is.Null);Assert.That(BeneathTheVeil.Player.ElixirTargeting.DrinkGate,Is.Null);
            // Contextual lessons stay available afterwards.
            Aim(Floor.InscriptionTablet.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            yield return Press(Key.T,.1f);Assert.That(ui.CurrentScreen,Is.EqualTo("tutorialLog"));
            yield return Press(Key.T,.1f);
        }

        /// <summary>the lid's bronze bands never share the lid's underside plane; captures closed and open.</summary>
        [UnityTest] public IEnumerator Visual_ChestLidInteriorHasNoCoplanarBands()
        {
            var chest=Floor.Chest;
            var lid=chest.transform.Find("Lid").GetComponent<MeshFilter>().sharedMesh;
            var vertices=lid.vertices;
            float lidUnderside=lid.GetIndices(0).Min(i=>vertices[i].y);
            // The two bands at x = ±0.3 (the front lock plate hangs below the hinge plane by design).
            float bandUnderside=lid.GetIndices(1).Where(i=>Mathf.Abs(vertices[i].x)>.2f).Min(i=>vertices[i].y);
            Assert.That(bandUnderside-lidUnderside,Is.GreaterThanOrEqualTo(.003f),"Bands sit inside the lid, never coplanar with its underside.");
            ui_HideForCapture();
            var views=new[]{("Front",new Vector3(0,.05f,-1.6f)),("Side",new Vector3(1.5f,.05f,-.6f)),("High",new Vector3(.4f,.6f,-1.0f)),("Back",new Vector3(-.9f,.05f,1.3f))};
            foreach(var v in views){Stage(chest.transform.position+chest.transform.rotation*v.Item2);Aim(chest.GetComponent<Collider>().bounds.center);yield return null;yield return null;Capture("ChestLidClosed"+v.Item1,1280,720);}
            chest.Open();yield return new WaitForSecondsRealtime(1.6f);
            var open=new[]{("Front",new Vector3(0,.05f,-1.3f)),("Side",new Vector3(1.4f,.05f,-.5f)),("High",new Vector3(.3f,.7f,-.9f)),("Low",new Vector3(-.3f,-.25f,-1.1f)),("Back",new Vector3(-.9f,.05f,1.3f))};
            Vector3 lidCentre=chest.transform.Find("Lid").GetComponent<Renderer>().bounds.center;
            foreach(var v in open){Stage(chest.transform.position+chest.transform.rotation*v.Item2);Aim(lidCentre);yield return null;yield return null;Capture("ChestLidOpen"+v.Item1,1280,720);}
        }
        private void ui_HideForCapture(){game.Interface.ClearNotifications();}

        /// <summary>page 2 dims the screen around the Objectives panel's exact rounded shape.</summary>
        [UnityTest] public IEnumerator Guide_PageTwoSpotlightsTheObjectivesPanel()
        {
            var ui=game.Interface;GameInterface.GuideReadingDelay=.3f;
            ui.ClearNotifications();ui.RestoreGuide(2);yield return null;yield return null;
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.GuideObjectivesPage));
            Assert.That(ui.GuideSpotlightAlpha,Is.LessThan(GameInterface.GuideObjectivesDim*.6f),"Fades in, never pops.");
            yield return new WaitForSecondsRealtime(.6f);
            AssertObjectivesSpotlight(ui);
            Capture("GuidePage02Objectives",1280,720);
            Capture("GuidePage02Objectives",1920,1200);
            // Leaving the page fades the dim out.
            for(float t=0;t<8 && !ui.GuideReady;t+=Time.unscaledDeltaTime) yield return null;
            Keys(Key.E);
            for(float t=0;t<2 && ui.GuidePage==GameInterface.GuideObjectivesPage;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PMove));
            Assert.That(ui.GuideSpotlightAlpha,Is.GreaterThan(GameInterface.GuideObjectivesDim*.5f),"Fades out rather than vanishing.");
            Keys();yield return new WaitForSecondsRealtime(.6f);
            Assert.That(ui.GuideSpotlightAlpha,Is.EqualTo(0f).Within(.001f),"Gone on page 3.");
            // Q returns to page 2: the spotlight comes back.
            yield return Press(Key.Q,.1f);
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.GuideObjectivesPage));
            yield return new WaitForSecondsRealtime(.6f);
            AssertObjectivesSpotlight(ui);
            yield return Press(Key.E,.1f);
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PMove));
        }

        private static void AssertObjectivesSpotlight(GameInterface ui)
        {
            Assert.That(ui.GuideObjectivesSpotlit,Is.True,"Page 2 spotlights the Objectives panel.");
            Assert.That(ui.GuideSpotlightAlpha,Is.EqualTo(GameInterface.GuideObjectivesDim).Within(.01f));
            var dim=ui.GuideSpotlightGraphic;
            Assert.That(dim.HoleCount,Is.EqualTo(1),"One cut-out: the Objectives panel.");
            var hole=dim.Holes[0];
            var corners=new Vector3[4];ui.ObjectivesPanel.GetWorldCorners(corners);
            var space=dim.rectTransform;
            Vector2 a=space.InverseTransformPoint(corners[0]),b=space.InverseTransformPoint(corners[2]);
            Assert.That(hole.rect.xMin,Is.EqualTo(Mathf.Min(a.x,b.x)).Within(.5f));Assert.That(hole.rect.xMax,Is.EqualTo(Mathf.Max(a.x,b.x)).Within(.5f));
            Assert.That(hole.rect.yMin,Is.EqualTo(Mathf.Min(a.y,b.y)).Within(.5f));Assert.That(hole.rect.yMax,Is.EqualTo(Mathf.Max(a.y,b.y)).Within(.5f));
            // The shared rounded surface has a 10-unit corner radius (the same as its border ring).
            float scale=hole.rect.width/ui.ObjectivesPanel.rect.width;
            Assert.That(hole.radius,Is.EqualTo(10f*scale).Within(.6f*scale),"The cut-out's corners match the panel's rounding.");
            // Drawn beneath the guide panel (which stays undimmed) and above the HUD.
            Assert.That(dim.transform.GetSiblingIndex(),Is.LessThan(ui.GuidePanelRect.GetSiblingIndex()));
            // A real, visible full-screen dim: enabled, black at the dim's strength, covering the whole canvas.
            Assert.That(dim.isActiveAndEnabled,Is.True);Assert.That(dim.color.a,Is.EqualTo(GameInterface.GuideObjectivesDim).Within(.01f));
            Assert.That(dim.canvasRenderer.GetAlpha(),Is.EqualTo(1f));
            var dc=new Vector3[4];dim.rectTransform.GetWorldCorners(dc);
            var root=(RectTransform)dim.canvas.rootCanvas.transform;var rc=new Vector3[4];root.GetWorldCorners(rc);
            Assert.That(dc[0].x<=rc[0].x+1 && dc[0].y<=rc[0].y+1 && dc[2].x>=rc[2].x-1 && dc[2].y>=rc[2].y-1,Is.True,$"Covers the screen: dim {dc[0]}-{dc[2]} vs canvas {rc[0]}-{rc[2]}");
            Assert.That(dim.canvasRenderer.cull,Is.False);
            var mesh=new Mesh();var vh=new VertexHelper();
            typeof(UnityEngine.UI.Graphic).GetMethod("OnPopulateMesh",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,null,new[]{typeof(VertexHelper)},null).Invoke(dim,new object[]{vh});
            Assert.That(vh.currentVertCount,Is.GreaterThan(4),"The dim geometry is built around the cut-out.");
        }

        /// <summary>the inner glow's reach follows the element's size, within fixed limits.</summary>
        [Test] public void Guide_InnerGlowBandScalesWithinLimits()
        {
            Assert.That(GameInterface.GuideInnerGlowBand(20),Is.EqualTo(20*GameInterface.GuideGlowBandFraction).Within(.001f),"Small circles: in proportion.");
            Assert.That(GameInterface.GuideInnerGlowBand(400),Is.EqualTo(GameInterface.GuideGlowMaxBand),"Large panels: never beyond the maximum.");
            Assert.That(GameInterface.GuideInnerGlowBand(4),Is.EqualTo(GameInterface.GuideGlowMinBand));
            Assert.That(GameInterface.GuideGlowPace,Is.EqualTo(4.4f),"Twice the original pace.");
        }

        /// <summary>physical objectives get a golden glow tracing their silhouette, never over their surface.</summary>
        [UnityTest] public IEnumerator Visual_GuideGlowTracesTheObjectiveSilhouette()
        {
            ui_HideForCapture();
            var cam=game.Player.ViewCamera;
            var elevator=Floor.GetComponentInChildren<ElevatorPanel>();
            var targets=new (string name,Transform target,bool centreOnObject)[]{
                ("Tablet",Floor.InscriptionTablet.transform,true),("Elixir",Floor.ElixirStand.transform,false),("Chest",Floor.Chest.transform,true),
                ("Sanctuary",Floor.Sanctuary.Socket!=null?Floor.Sanctuary.Socket:Floor.Sanctuary.transform,false),("Elevator",elevator.transform,true)};
            Vector3 middle=Floor.transform.position;
            // The sanctuary stands behind its Wisdom Veil until the veil is broken (as it is before the restore lesson).
            Floor.WisdomArea.RevealInstant();yield return null;
            try
            {
                foreach(var (name,target,centreOnObject) in targets)
                {
                    var renderers=GameInterface.GuideGlowRenderersFor(target);
                    TestContext.WriteLine($"{name}: "+string.Join(", ",renderers.Select(r=>r.name)));
                    Assert.That(renderers,Is.Not.Empty,$"{name}: has solid parts to trace.");
                    Assert.That(renderers.All(r=>!(r is ParticleSystemRenderer) && r.GetComponent<TMP_Text>()==null),Is.True,$"{name}: meshes only.");
                    Bounds bounds=renderers[0].bounds;foreach(var r in renderers) bounds.Encapsulate(r.bounds);
                    Assert.That(bounds.extents.magnitude,Is.LessThan(2.6f),$"{name}: the object itself, never the room.");
                    // A standing spot with a clear view of the object (open floor, nothing in between).
                    Vector3 stand=name=="Sanctuary"?Floor.Sanctuary.ApproachPoint.position+Vector3.up*.05f
                        :name=="Elevator"?game.Tower.GetArrivalPoint(1).position:FindViewpoint(target,bounds);
                    Stage(stand);Aim(bounds.center);
                    yield return null;yield return null;
                    Presentation.GuideSilhouetteFeature.Targets.Clear();Presentation.GuideSilhouetteFeature.Targets.AddRange(renderers);
                    Presentation.GuideSilhouetteFeature.TargetCamera=cam;
                    Presentation.GuideSilhouetteFeature.Strength=0;var off=Shot(cam,640,360);var again=Shot(cam,640,360);
                    Presentation.GuideSilhouetteFeature.Strength=1;var on=Shot(cam,640,360);
                    if(off==null) yield break; // no graphics device
                    TestContext.WriteLine($"  {name} view from {stand}: visible {renderers.Count(r=>r.isVisible)}/{renderers.Count}, enabled {renderers.Count(r=>r.enabled && r.gameObject.activeInHierarchy)}, recorded {Presentation.GuideSilhouetteFeature.LastRecordedFrame} (frame {Time.frameCount})");
                    Capture("GuideGlow"+name+"Check",1280,720);
                    int gold=0;
                    for(int i=0;i<on.Length;i++)
                    {
                        float dr=on[i].r-off[i].r,dg=on[i].g-off[i].g,db=on[i].b-off[i].b;
                        if(dr>.06f && dr>=db && dg>=db-.01f) gold++;
                    }
                    Assert.That(gold,Is.GreaterThan(150),$"{name}: a visible golden glow around it ({gold} px).");
                    if(centreOnObject)
                    {
                        Vector3 v=cam.WorldToViewportPoint(bounds.center);
                        int px=Mathf.Clamp((int)(v.x*640),0,639),py=Mathf.Clamp((int)(v.y*360),0,359);
                        float D(Color x,Color y)=>Mathf.Abs(x.r-y.r)+Mathf.Abs(x.g-y.g)+Mathf.Abs(x.b-y.b);
                        int at=py*640+px;
                        // Animated surfaces (flickering light, glints) vary a little between frames on their own.
                        Assert.That(D(on[at],off[at]),Is.LessThan(D(again[at],off[at])+.03f),$"{name}: its surface is left untouched.");
                    }
                    Presentation.GuideSilhouetteFeature.Strength=.9f;
                    Capture("GuideGlow"+name,1280,720);
                }
            }
            finally{Presentation.GuideSilhouetteFeature.Strength=0;Presentation.GuideSilhouetteFeature.Targets.Clear();}
        }

        private Vector3 FindViewpoint(Transform target,Bounds bounds)
        {
            float floorY=game.Player.transform.position.y;
            Vector3 best=game.Player.transform.position;
            foreach(float radius in new[]{1.6f,2.2f,2.8f})
            for(int i=0;i<16;i++)
            {
                float a=i*Mathf.PI/8;
                Vector3 p=new Vector3(bounds.center.x+Mathf.Sin(a)*(radius+bounds.extents.x),floorY,bounds.center.z+Mathf.Cos(a)*(radius+bounds.extents.z));
                if(!Physics.Raycast(p+Vector3.up*1.2f,Vector3.down,out var ground,2f,~0,QueryTriggerInteraction.Ignore) || Mathf.Abs(ground.point.y-floorY)>.3f) continue;
                if(Physics.CheckCapsule(p+Vector3.up*.4f,p+Vector3.up*1.6f,.3f,~0,QueryTriggerInteraction.Ignore)) continue;
                Vector3 eye=p+Vector3.up*1.6f;
                bool blocked=Physics.Linecast(eye,bounds.center,out var hit,~0,QueryTriggerInteraction.Ignore)
                    && !hit.transform.IsChildOf(target) && hit.distance<Vector3.Distance(eye,bounds.center)-bounds.extents.magnitude;
                if(blocked) continue;
                return p;
            }
            return best;
        }

        private static Color[] Shot(Camera cam,int width,int height)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
            var rt=new RenderTexture(width,height,24);var previous=cam.targetTexture;
            cam.targetTexture=rt;cam.Render();cam.targetTexture=previous;
            var last=RenderTexture.active;RenderTexture.active=rt;
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,false);texture.ReadPixels(new Rect(0,0,width,height),0,0);texture.Apply();
            RenderTexture.active=last;var pixels=texture.GetPixels();Object.Destroy(texture);rt.Release();Object.Destroy(rt);
            return pixels;
        }

        [UnityTest] public IEnumerator Guide_ExplanationRevealIsImmediatelyReadyAndRequiresFreshPress()
        {
            var ui=game.Interface;GameInterface.GuideReadingDelay=100;
            ui.ClearNotifications();ui.RestoreGuide(2);yield return null;yield return null;
            Assert.That(ui.GuideTyping,Is.True);
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Reveal text"));
            Assert.That(ui.GuideAttentionTarget,Is.Empty,"Nothing pulses while the text types out.");
            Keys(Key.E);yield return new WaitForSecondsRealtime(.12f);
            Assert.That(ui.GuidePage,Is.EqualTo(1));Assert.That(ui.GuideReady,Is.True);
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Next"));
            Assert.That(ui.GuideAttentionTarget,Is.EqualTo("Guide key E"),"Next is highlighted once advancing is possible.");
            var chevron=ui.GetComponentsInChildren<RectTransform>().FirstOrDefault(r=>r.name=="Guide attention chevron");
            Assert.That(chevron,Is.Not.Null);Assert.That(chevron.gameObject.activeInHierarchy,Is.True);
            // the rounded V chevron (stroke sprites), not the Journal's solid triangle.
            Assert.That(chevron.Find("Guide attention chevron mark"),Is.Not.Null,"The white rounded V chevron.");
            // the centred counter keeps clear room from the action group on its right.
            AssertSkipBeside("page 2",false);
            Capture("GuideAttentionNext",1280,720);
            yield return new WaitForSecondsRealtime(.4f);Assert.That(ui.GuidePage,Is.EqualTo(1));
            Keys();yield return null;yield return null;
            Keys(Key.E);yield return new WaitForSecondsRealtime(.4f);
            Assert.That(ui.GuidePage,Is.EqualTo(2));Assert.That(ui.GuideTyping,Is.True,"Held E cannot reveal or skip the next page.");
            Keys();yield return null;yield return null;
            yield return Press(Key.E,.1f);Assert.That(ui.GuidePage,Is.EqualTo(2));Assert.That(ui.GuideReady,Is.True);
            ui.RestoreGuide(GameInterface.PTrackers+1);yield return null;yield return null;
            Assert.That(ui.GuideObserving,Is.True);
            int observationPage=ui.GuidePage,observationStep=ui.GuideStep;
            Assert.That(ui.GuideTyping,Is.True);
            yield return Press(Key.E,.1f);
            Assert.That(ui.GuidePage,Is.EqualTo(observationPage));Assert.That(ui.GuideStep,Is.EqualTo(observationStep));
            for(float t=0;t<8 && GuidePart("Guide action label").text!="Next";t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Next"));
            yield return new WaitForSecondsRealtime(1.3f);
            Assert.That(ui.GuidePage,Is.EqualTo(observationPage));Assert.That(ui.GuideStep,Is.EqualTo(observationStep),"Observation remains manual after the former dwell threshold.");
            yield return Press(Key.E,.1f);
            for(float t=0;t<3 && ui.GuideStep==observationStep;t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(ui.GuidePage,Is.EqualTo(observationPage));Assert.That(ui.GuideStep,Is.EqualTo(observationStep+1),"A fresh E confirms the observation.");
        }

        [UnityTest] public IEnumerator Guide_ElevatorInspectionRequiresManualProgressionAndPreservesRoutes()
        {
            var ui=game.Interface;game.ObserveRoutes(1);ui.ClearNotifications();
            ui.RestoreGuide(GameInterface.PElevator+1);yield return null;yield return null;
            Stage(game.Tower.GetArrivalPoint(1).position);
            var panel=Floor.GetComponentInChildren<ElevatorPanel>();
            var colliders=panel.GetComponentsInChildren<Collider>();Bounds bounds=colliders[0].bounds;
            foreach(var c in colliders) bounds.Encapsulate(c.bounds);
            Aim(bounds.center+Vector3.up*.19f);yield return null;yield return null;
            Assert.That(game.RequestTravel(panel.Buttons.First(b=>b.Available).Destination),Is.False);
            if(ui.GuideTyping) yield return Press(Key.E,.1f);
            yield return new WaitForSecondsRealtime(1.3f);
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PElevator),"Inspection alone does not advance.");
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Next"));
            yield return Press(Key.E,.1f);
            yield return GuideWaitPage(GameInterface.PElevator+1,6,"E confirms inspection without travelling or a fresh discovery.");
            Assert.That(game.CurrentFloor,Is.EqualTo(1));Assert.That(game.Vitality,Is.EqualTo(100));
        }

        [UnityTest] public IEnumerator Guide_ManualRouteObservationShowsEArrowAlongsideHighlight()
        {
            var ui=game.Interface;GameInterface.GuideReadingDelay=.25f;
            game.Read(1);game.ObserveRoutes(1);ui.ClearNotifications();
            ui.RestoreGuide(GameInterface.PRoutesJournal+1);yield return null;yield return null;
            if(ui.GuideTyping) yield return Press(Key.E,.1f);
            yield return Press(Key.J,.1f);
            for(float t=0;t<8 && (!ui.GuideObserving || ui.GuideStep!=1);t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(ui.GuideObserving,Is.True);
            Assert.That(ui.GuideStep,Is.EqualTo(1));
            for(float t=0;t<8 && GuidePart("Guide action label").text!="Next";t+=Time.unscaledDeltaTime) yield return null;
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Next"));
            Assert.That(ui.GuideHighlightCount,Is.GreaterThan(0),"The route circles remain highlighted.");
            var buttonNames=ui.GetComponentsInChildren<Button>(true).Select(b=>b.name).ToArray();
            Assert.That(ui.GuideHighlightTargetNames.Any(buttonNames.Contains),Is.True,"The highlighted route itself is clickable.");
            Assert.That(ui.GuideAttentionTarget,Is.EqualTo("Guide key E"),"Manual continuation points at the E keycap alongside the route highlight.");
        }

        [UnityTest,Timeout(90000)] public IEnumerator Guide_UsedElixirSkipsLessonAndSkippingAsksFirst()
        {
            GameInterface.GuideReadingDelay=.3f;
            var ui=game.Interface;
            ui.ClearNotifications();
            game.Read(1);ui.RestoreGuide(GameInterface.PThrow+1);yield return null;yield return null;
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PThrow));
            // No passive hint ever appears.
            ui.Teach("chest");yield return null;yield return null;
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Tutorial hint"),Is.False);
            Stage(new Vector3(0,.05f,-5.35f));var stand=Floor.ElixirStand;
            Aim(stand.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            yield return Press(Key.F,.1f);
            Aim(game.Player.transform.position+new Vector3(5,1.62f,0));yield return null;yield return null;
            yield return Press(Key.E,game.Player.ElixirTargeting.DrinkHoldDuration+stand.DrinkDuration+.3f);
            Assert.That(stand.IsConsumed,Is.False,"Drinking is restricted while the guide runs.");
            Assert.That(game.Player.ElixirTargeting.IsHolding,Is.True);
            // An elixir already used (e.g. in an older save) still offers the skip safeguard.
            stand.CompleteHeldDrink(game.Player);game.Player.ElixirTargeting.ResetCarry();
            Assert.That(stand.IsConsumed,Is.True);
            yield return new WaitForSecondsRealtime(5f);
            Assert.That(GuidePart("Guide text").text,Does.Contain("already been used"));
            Assert.That(GuidePart("Guide action label").text,Is.EqualTo("Skip lesson"));
            Capture("GuideSkipLesson",1280,720);
            for(float t=0;t<8 && !ui.GuideReady;t+=Time.unscaledDeltaTime) yield return null;
            yield return Press(Key.E,.1f);
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PChest),"The dependent explanations and Journal lessons are skipped with it.");
            // Skipping the whole tutorial requires confirmation.
            ui.Pause();Click("Skip tutorial");
            Assert.That(ui.CurrentScreen,Is.EqualTo("confirm"));Assert.That(ui.GuideActive,Is.True);
            Click("Confirm");yield return null;yield return null;
            Assert.That(ui.GuideActive,Is.False);Assert.That(ui.IsModal,Is.False);
        }

        [UnityTest,Timeout(90000)] public IEnumerator Guide_JournalLessonResumesFromSaveWithRealControls()
        {
            var ui=game.Interface;GameInterface.GuideReadingDelay=.2f;
            game.Read(1);game.ObserveRoutes(1);ui.ClearNotifications();
            ui.RestoreGuide(GameInterface.PSetStart+1);yield return null;yield return null;
            Assert.That(game.SaveProgress(),Is.True);
            Assert.That(SaveGame.Read(out _).tutorialPage,Is.EqualTo(GameInterface.PSetStart+1));
            ui.StopGuide();Assert.That(game.LoadSaved(),Is.True);yield return null;yield return null;
            Assert.That(ui.GuidePage,Is.EqualTo(GameInterface.PSetStart));
            yield return Press(Key.J,.1f);yield return null;yield return null;
            Assert.That(ui.CurrentScreen,Is.EqualTo("journal"));Assert.That(ui.JournalTab,Is.EqualTo(4),"J reopens the planner lesson's tab.");
            Assert.That(ui.GetComponentsInChildren<Button>().First(b=>b.name=="Tab Floors").enabled,Is.False);
            yield return Press(Key.Escape,.1f);Assert.That(ui.CurrentScreen,Is.EqualTo("journal"));
            int target=ui.GuideRouteFloor;
            GraphMenu(GraphNode(1),"Set as Start");
            yield return GuideWaitPage(GameInterface.PSetDest,5,"A saved planner lesson can still complete using the actual graph.");
            GraphMenu(ui.GetComponentsInChildren<Button>().First(b=>b.name.StartsWith($"Graph node {target:00} #") && b.enabled),"Set as Destination");
            yield return GuideWaitPage(GameInterface.PShowRoute,5,"Setting the destination.");
            Assert.That(game.CurrentFloor,Is.EqualTo(1));Assert.That(game.Vitality,Is.EqualTo(100));
        }

        [UnityTest,Timeout(60000)] public IEnumerator ActionLog_RecordsMeaningfulActionsNewestFirstAndElixirIndicator()
        {
            var ui=game.Interface;ui.ClearNotifications();
            Stage(new Vector3(0,.05f,-5.35f));
            Aim(Floor.ElixirStand.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            yield return Press(Key.F,.1f);Assert.That(game.Player.ElixirTargeting.IsHolding,Is.True);
            yield return Press(Key.F,.1f);Assert.That(Floor.ElixirStand.IsAvailable,Is.True);
            Assert.That(ui.ActionLogEntries.Count,Is.EqualTo(2));
            Assert.That(ui.ActionLogEntries[0].title,Does.StartWith("Returned the elixir"),"Newest first.");
            Assert.That(ui.ActionLogEntries[1].title,Does.StartWith("Picked up the elixir"));
            ui.LogAction("hand",ui.ActionLogEntries[0].title,ui.ActionLogEntries[0].detail);
            Assert.That(ui.ActionLogEntries.Count,Is.EqualTo(2),"Repeated input is not duplicated.");
            Assert.That(GameInterface.RelativeTime(5),Is.EqualTo("Just now"));Assert.That(GameInterface.RelativeTime(65),Is.EqualTo("1 min ago"));
            Assert.That(GameInterface.RelativeTime(310),Is.EqualTo("5 mins ago"));
            game.RestoreCheckpointForTesting();yield return null;
            Assert.That(ui.ActionLogEntries[0].title,Does.StartWith("Returned to your checkpoint"));
            Assert.That(ui.ActionLogEntries.Count,Is.EqualTo(3),"The log survives checkpoint recovery.");
            yield return Press(Key.G,.1f);Assert.That(ui.CurrentScreen,Is.EqualTo("actionLog"));
            Assert.That(ui.GetComponentsInChildren<TMP_Text>().Count(t=>t.name=="Action title"),Is.EqualTo(3));
            Capture("ActionLog",1280,720);
            yield return Press(Key.G,.1f);Assert.That(ui.IsModal,Is.False);
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Action log shortcut"),Is.True);
            // Elixir indicator: visited Floor 01 shows an unused (available) elixir; unvisited floors stay unknown.
            ui.Journal(0,1);yield return null;yield return null;
            var states=ui.GetComponentsInChildren<TMP_Text>().Where(t=>t.name=="Elixir state").Select(t=>t.text).ToList();
            Assert.That(states,Does.Contain("Available"));
            Capture("JournalElixirIndicator",1280,720);
            ui.Close();
        }

        [UnityTest,Timeout(60000)] public IEnumerator Tablet_ParticlesShowReadStatusIndependentOfIdentity()
        {
            var view=game.Tower.GetFloor(game.CurrentFloor).KnowledgeView;
            var particles=(ParticleSystem)typeof(BeneathTheVeil.Presentation.FloorKnowledgeView).GetField("ambientParticles",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(view);
            Assert.That(particles,Is.Not.Null);
            foreach(var state in new[]{KnowledgeState.Unknown,KnowledgeState.ConfirmedLight,KnowledgeState.ConfirmedNight})
            {
                view.SetState(state,false,false);
                view.SetUnread(true);
                Assert.That(particles.emission.rateOverTime.constant,Is.Zero,$"{state}: unread tablets show no particles.");
                view.SetUnread(false);
                Assert.That(particles.emission.rateOverTime.constant,Is.GreaterThan(0f),$"{state}: read tablets drift white motes.");
                Assert.That(particles.main.startColor.color.r==1f && particles.main.startColor.color.b==1f,Is.True,"White, whatever the identity.");
                Assert.That(particles.main.startSpeed.constant,Is.LessThan(.2f),"Slow drift.");
                Assert.That(view.SymbolVisible,Is.EqualTo(state!=KnowledgeState.Unknown),"Floating icon only when identified.");
            }
            yield return null;
        }

        [UnityTest,Timeout(60000)] public IEnumerator Modal_PauseAndConfirmHugContentOverDimmedBlur()
        {
            game.SetCheckpointForTesting();game.Interface.Pause();yield return null;
            var panel=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Pause panel").rectTransform;
            Assert.That(game.Interface.GetComponentsInChildren<Image>().Any(i=>i.name=="Veil backdrop"),Is.False,"No full-screen window.");
            Assert.That(game.Interface.MenuBlurActive,Is.True,"The game behind is blurred.");
            Assert.That(panel.sizeDelta.x,Is.LessThan(700f));
            var buttons=game.Interface.GetComponentsInChildren<Button>().Select(b=>(RectTransform)b.transform).ToArray();
            float top=-panel.anchoredPosition.y,bottom=top+panel.sizeDelta.y;
            Assert.That(buttons.All(b=>-b.anchoredPosition.y>top && -b.anchoredPosition.y+b.sizeDelta.y<bottom),Is.True,"Buttons inside the card.");
            Assert.That(bottom-buttons.Max(b=>-b.anchoredPosition.y+b.sizeDelta.y),Is.LessThan(60f),"The card hugs its last button.");
            Assert.That(Mathf.Abs(top+bottom-1080),Is.LessThan(2f),"Centred.");
            Capture("ModalPauseCard",1280,720);
            Click("Checkpoint");yield return null;
            var card=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Confirmation").rectTransform;
            Assert.That(card.sizeDelta.y,Is.LessThan(420f),"Confirmation sized to its text.");
            var question=game.Interface.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Question");
            Assert.That(question.transform.GetSiblingIndex(),Is.GreaterThan(card.GetSiblingIndex()),"Text drawn over the card.");
            Assert.That(game.Interface.MenuBlurActive,Is.True);
            Capture("ModalConfirmCard",1280,720);
            Click("Cancel");yield return null;
            game.Interface.Close();yield return null;
            Assert.That(game.Interface.MenuBlurActive,Is.False,"Blur cleared on resume.");
        }

        [UnityTest,Timeout(60000)] public IEnumerator Settings_PopupHugsContentWithSectionsAndWorkingGraphics()
        {
            var settings=game.Interface.GetComponent<GameSettings>();
            game.Interface.Pause();yield return null;Click("Settings");yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("settings"));
            var card=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Settings panel").rectTransform;
            Assert.That(game.Interface.GetComponentsInChildren<Image>().Any(i=>i.name=="Veil backdrop"),Is.False,"A popup, not a full-screen window.");
            Assert.That(game.Interface.MenuBlurActive,Is.True,"Dimmed, blurred game behind.");
            float top=-card.anchoredPosition.y,bottom=top+card.sizeDelta.y,left=card.anchoredPosition.x,right=left+card.sizeDelta.x;
            Assert.That(Mathf.Abs(top+bottom-1080),Is.LessThan(2f));Assert.That(Mathf.Abs(left+right-1920),Is.LessThan(2f),"Centred.");
            Assert.That(top,Is.GreaterThanOrEqualTo(0f));Assert.That(bottom,Is.LessThanOrEqualTo(1080f));
            var texts=game.Interface.GetComponentsInChildren<TMP_Text>().Select(t=>t.text).ToList();
            foreach(var s in new[]{"AUDIO","CONTROLS","DISPLAY","ACCESSIBILITY","GRAPHICS"}) Assert.That(texts,Does.Contain(s),s+" section");
            RectTransform B(string n)=>(RectTransform)game.Interface.GetComponentsInChildren<Button>().First(b=>b.name==n).transform;
            var back=B("Back");var restore=B("Restore defaults");
            Assert.That(back.position.x,Is.LessThan(card.position.x+card.rect.width*card.lossyScale.x*.3f),"Back on the lower left.");
            Assert.That(restore.position.x,Is.GreaterThan(card.position.x+card.rect.width*card.lossyScale.x*.6f),"Restore Defaults on the lower right.");
            Assert.That(bottom-(-back.anchoredPosition.y+back.sizeDelta.y),Is.LessThan(60f),"The card ends right after the bottom row.");
            // Every control lies inside the card.
            var cardRect=new UnityEngine.Rect(card.position.x,card.position.y-card.rect.height*card.lossyScale.y,card.rect.width*card.lossyScale.x,card.rect.height*card.lossyScale.y);
            foreach(var sel in game.Interface.GetComponentsInChildren<Selectable>())
            {
                var r=(RectTransform)sel.transform;var c=r.TransformPoint(r.rect.center);
                Assert.That(cardRect.Contains(new Vector2(c.x,c.y)),Is.True,sel.name+" inside the card");
            }
            Capture("SettingsPopup",1280,720);Capture("SettingsPopup",1920,1080);
            // Graphics options act and persist.
            TMP_Dropdown D(string n)=>game.Interface.GetComponentsInChildren<TMP_Dropdown>().First(d=>d.name==n);
            D("Quality").value=0;yield return null;
            Assert.That(settings.ShadowDistanceValue,Is.EqualTo(20f));Assert.That(PlayerPrefs.GetInt("btv.quality",2),Is.EqualTo(0));
            D("Render scale").value=0;yield return null;Assert.That(settings.RenderScaleValue,Is.EqualTo(.7f).Within(.001f));
            D("Background blur").value=1;yield return null;Assert.That(game.Interface.MenuBlurRadius,Is.EqualTo(.75f).Within(.001f));
            D("Background blur").value=2;yield return null;Assert.That(game.Interface.MenuBlurActive,Is.False,"Blur off.");
            D("Frame limit").value=1;yield return null;Assert.That(Application.targetFrameRate,Is.EqualTo(60));
            game.Interface.GetComponentsInChildren<Toggle>().First(t=>t.name=="Bloom").isOn=false;yield return null;Assert.That(settings.Bloom,Is.False);
            Click("Restore defaults");yield return null;
            Assert.That(settings.Quality,Is.EqualTo(2));Assert.That(settings.RenderScaleLevel,Is.EqualTo(2));Assert.That(settings.Bloom,Is.True);
            Assert.That(settings.BackgroundBlur,Is.EqualTo(0));Assert.That(Application.targetFrameRate,Is.EqualTo(-1));
            Assert.That(game.Interface.MenuBlurActive,Is.True);
            Click("Back");yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("pause"),"Back returns to the pause card.");
            game.Interface.Close();
        }

        [UnityTest,Timeout(60000)] public IEnumerator Exit_InGameReturnsToMainMenuAfterConfirmation()
        {
            game.Interface.Pause();yield return null;
            Click("Exit");yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("confirm"),"Exit still asks first.");
            Assert.That(game.Interface.GetComponentsInChildren<Button>().Any(b=>b.name=="Confirm"),Is.True,"Save & Exit offered.");
            Click("Cancel");yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("pause"),"Cancel returns to the pause menu.");
            Click("Exit");yield return null;
            Assert.That(game.Interface.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="Exit without saving"),Is.True);
            Click("Alternate");yield return null;yield return null;
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("main"),"In-game Exit returns to the main menu instead of quitting.");
            Assert.That(game.Interface.GetComponentsInChildren<Button>().Any(b=>b.name=="Exit"),Is.True,"The main menu keeps its own Exit (which quits).");
        }

        [UnityTest,Timeout(60000)] public IEnumerator Journal_RaysBurstSettleAndFadeWithDiscoveries()
        {
            var ui=game.Interface;ui.ClearNotifications();
            yield return new WaitForSecondsRealtime(.3f);
            var rays=ui.JournalRaysRect;Assert.That(rays,Is.Not.Null);
            Assert.That(ui.JournalRaysAlpha,Is.LessThan(.01f));
            var icon=ui.GetComponentsInChildren<Button>(true).First(b=>b.name=="Open journal").GetComponent<RectTransform>();
            UnityEngine.Rect W(RectTransform r){var c=new Vector3[4];r.GetWorldCorners(c);return UnityEngine.Rect.MinMaxRect(c[0].x,c[0].y,c[2].x,c[2].y);}
            int announcements=ui.WisdomAnnouncements;
            game.Read(1);
            for(float t=0;t<6 && ui.WisdomAnnouncements==announcements;t+=Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(.7f);
            Assert.That(W(rays).center.x,Is.EqualTo(W(icon).center.x).Within(.5f));Assert.That(W(rays).center.y,Is.EqualTo(W(icon).center.y).Within(.5f),"Rays centred on the icon.");
            Assert.That(rays.GetSiblingIndex(),Is.LessThan(icon.GetSiblingIndex()));
            Assert.That(rays.GetSiblingIndex(),Is.LessThan(rays.parent.Find("Journal label").GetSiblingIndex()),"Label drawn above the rays.");
            float peakAlpha=ui.JournalRaysAlpha,peakScale=ui.JournalRaysScale;
            Assert.That(peakAlpha,Is.GreaterThan(.4f),"New knowledge brightens the rays.");
            Assert.That(peakScale,Is.GreaterThan(1f),"...and enlarges them.");
            var tint=rays.GetComponent<Image>().color;Assert.That(tint.b,Is.GreaterThanOrEqualTo(tint.r),"Silver-lavender, not yellow.");
            Capture("JournalRaysBurst",1280,720);
            yield return new WaitForSecondsRealtime(5f);
            Assert.That(ui.JournalRaysAlpha,Is.Zero,"Ray spokes disappear completely after the burst.");
            Assert.That(ui.JournalGlowAlpha,Is.GreaterThan(0).And.LessThan(.2f));
            var badge=ui.GetComponentsInChildren<TMP_Text>().First(t=>t.name=="Journal unread count");
            Assert.That(badge.text,Is.EqualTo(game.Discoveries.UnseenCount.ToString()));
            Assert.That(ui.JournalRaysScale,Is.LessThan(peakScale-.15f));
            float angle=rays.localEulerAngles.z;yield return new WaitForSecondsRealtime(.5f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(angle,rays.localEulerAngles.z)),Is.LessThan(.01f),"No lingering ray animation.");
            Capture("JournalRaysSettled",1280,720);
            game.Discoveries.Acknowledge(game.Discoveries.Unseen.ToArray());
            yield return new WaitForSecondsRealtime(1.3f);
            Assert.That(ui.JournalRaysAlpha,Is.LessThan(.01f),"Fades out once everything is acknowledged.");
            Assert.That(ui.JournalGlowAlpha,Is.Zero);
            Assert.That(badge.transform.parent.gameObject.activeSelf,Is.False);
        }

        [UnityTest] public IEnumerator Sconce_BracketsMeetTheirPilasters()
        {
            yield return null;
            var braziers=Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(f=>f.name.StartsWith("Brazier_")).ToArray();
            Assert.That(braziers.Length,Is.GreaterThanOrEqualTo(40),"Two sconces on every ordinary floor.");
            foreach(var brazier in braziers)
            {
                Bounds local=brazier.sharedMesh.bounds;
                Assert.That(local.max.z,Is.LessThanOrEqualTo(.16f),$"{brazier.name}: nothing reaches out past the bowl towards the shaft.");
                // The bracket runs back (local -Z) to the surface behind and is embedded slightly in it.
                Vector3 origin=brazier.transform.TransformPoint(new Vector3(0,.05f,0)),back=-brazier.transform.forward;
                // The wall (collider) lies behind, and the sconce is mounted on a pilaster whose face projects 0.27 m
                // from that wall face (pilasters are static-batched visuals without colliders).
                Assert.That(Physics.Raycast(origin,back,out RaycastHit wall,1f,~0,QueryTriggerInteraction.Ignore),Is.True,$"{brazier.name}: wall behind it.");
                var pilaster=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(f=>f.name.StartsWith("Pilaster_"))
                    .OrderBy(f=>Vector3.Distance(f.bounds.center,brazier.transform.position)).First();
                Assert.That(Vector3.Distance(pilaster.bounds.ClosestPoint(origin),origin),Is.LessThan(.2f),$"{brazier.name}: mounted in front of a pilaster.");
                float face=wall.distance-.27f;
                Assert.That(-local.min.z,Is.GreaterThanOrEqualTo(face-.005f),$"{brazier.name}: bracket touches the pilaster (gap {face+local.min.z:0.000}).");
                Assert.That(-local.min.z-face,Is.LessThan(.06f),$"{brazier.name}: bracket does not pass through the pilaster.");
            }
        }

        [UnityTest] public IEnumerator Hud_FloorIndicatorIsCircularWithSharedOutline()
        {
            yield return null;yield return null;
            var disc=game.Interface.GetComponentsInChildren<Image>().First(i=>i.name=="Floor circle");
            var frame=disc.GetComponent<FrameBorder>();
            Assert.That(frame==null || !frame.enabled,Is.True,"No rectangular frame around the indicator.");
            Assert.That(disc.rectTransform.rect.width,Is.EqualTo(disc.rectTransform.rect.height).Within(.01f));
            Assert.That(disc.transform.Find("Sanctuary unverified ring"),Is.Not.Null,"Unverified sanctuary: dashed ring, as on Journal circles.");
            game.Knowledge.Observe("g:1",true,"Test: sanctuary present.");yield return null;yield return null;
            Assert.That(disc.transform.Find("Sanctuary facets")!=null,Is.True,"Confirmed sanctuary: faceted ring.");
            Capture("HudFloorIndicator",1280,720);
        }

        [UnityTest,Timeout(60000)] public IEnumerator Prompt_TutorialAndHoldActionAreSeparateGroups()
        {
            Stage(new Vector3(0,.05f,-5.35f));var chest=Floor.Chest;
            Aim(chest.GetComponent<Collider>().bounds.center);
            for(int i=0;i<20 && game.Player.PromptUI.PromptAlpha<1;i++) yield return null;
            var prompt=game.Player.PromptUI;
            Assert.That(prompt.TutorialShortcutVisible,Is.True);
            UnityEngine.Rect W(RectTransform r){var c=new Vector3[4];r.GetWorldCorners(c);return UnityEngine.Rect.MinMaxRect(c[0].x,c[0].y,c[2].x,c[2].y);}
            RectTransform Part(string n)=>prompt.PromptRect.GetComponentsInChildren<RectTransform>(true).First(r=>r.name==n);
            // HOLD sits inside the keycap with the key ([HOLD E]); no separate tag.
            Assert.That(prompt.PrimaryHint.GetComponentsInChildren<TMP_Text>(true).Any(t=>t.name=="Hold tag" && t.gameObject.activeSelf),Is.False);
            var hold=prompt.PrimaryHint.GetComponentsInChildren<TMP_Text>(true).First(t=>t.gameObject.activeInHierarchy && t.text.Contains("HOLD"));
            Assert.That(hold.text,Does.EndWith("E"),"The chest opens with a hold.");
            var keyOutline=prompt.PrimaryHint.GetComponentsInChildren<RectTransform>(true).First(r=>r.name=="Key outline");
            // Measure the rendered glyphs, not just the boxes: an undersized box let the word spill outside it.
            UnityEngine.Rect Glyphs(TMP_Text t){t.ForceMeshUpdate();var b=t.textBounds;Vector3 min=t.transform.TransformPoint(b.min),max=t.transform.TransformPoint(b.max);return UnityEngine.Rect.MinMaxRect(min.x,min.y,max.x,max.y);}
            var tutorialLabel=prompt.PromptRect.GetComponentsInChildren<TMP_Text>(true).First(t=>t.name=="Tutorial label");
            UnityEngine.Rect tutorial=Glyphs(tutorialLabel),holdTag=Glyphs(hold),main=W((RectTransform)prompt.PrimaryHint.transform);
            Assert.That(holdTag.width,Is.GreaterThan(20*prompt.PromptRect.lossyScale.x),"HOLD is fully drawn.");
            Assert.That(holdTag.xMin,Is.GreaterThanOrEqualTo(W(keyOutline).xMin));Assert.That(holdTag.xMax,Is.LessThanOrEqualTo(W(keyOutline).xMax),"HOLD and the key fit inside one keycap.");
            Assert.That(tutorial.xMax,Is.LessThanOrEqualTo(W(Part("Tutorial shortcut")).xMax+3*prompt.PromptRect.lossyScale.x),"Tutorial label fits its group.");
            float scale=prompt.PromptRect.lossyScale.x;
            Assert.That(holdTag.xMin-tutorial.xMax,Is.GreaterThan(40*scale),"HOLD belongs to the E group, clearly apart from the tutorial.");
            Assert.That(holdTag.xMin,Is.GreaterThanOrEqualTo(main.xMin-.5f),"HOLD stays inside its own group.");
            Assert.That(Mathf.Abs(W(Part("Tutorial keycap")).center.y-main.center.y),Is.LessThan(2*scale),"Both groups share one row, vertically centred.");
            var divider=W(Part("Tutorial divider"));
            Assert.That(divider.center.x,Is.InRange(tutorial.xMax,holdTag.xMin));
            Capture("PromptChestGroups",1280,720);
            // Too wide for one row: the main action comes first, the tutorial beneath it.
            var interactor=game.Player.GetComponentInChildren<BeneathTheVeil.Player.PlayerInteractor>();interactor.enabled=false;
            prompt.ShowActions("Treasure chest",new ActionHint("E","Open the chest and examine everything inside it carefully",true),null);
            yield return null;yield return null;
            Assert.That(W(Part("Tutorial shortcut")).center.y,Is.LessThan(W((RectTransform)prompt.PrimaryHint.transform).center.y),"Stacked: main action above tutorial.");
            Assert.That(Part("Tutorial divider").gameObject.activeSelf,Is.False);
            Capture("PromptChestStacked",1280,720);
            interactor.enabled=true;
        }

        [UnityTest,Timeout(60000)] public IEnumerator Tutorial_ContextShortcutOpensObjectTutorialWithoutInteracting()
        {
            Stage(new Vector3(0,.05f,-5.35f));var tablet=Floor.InscriptionTablet;
            Aim(tablet.GetComponent<Collider>().bounds.center);yield return null;yield return null;
            Assert.That(game.Player.Current,Is.SameAs(tablet));
            Assert.That(game.Player.PromptUI.TutorialShortcutVisible,Is.True,"[T] Tutorial leads the tablet prompt.");
            yield return Press(Key.T,.1f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("tutorialLog"));
            Assert.That(game.Interface.GetComponentsInChildren<Image>().Any(i=>i.name=="Tutorial entry inscription"),Is.True,"Opens the inscription tutorial directly.");
            Capture("ContextTutorial",1280,720);
            yield return Press(Key.T,.1f);yield return null;yield return null;
            Assert.That(game.Interface.IsModal,Is.False);
            Assert.That(game.Knowledge.Inscriptions.ContainsKey(game.CurrentFloor),Is.False,"Closing does not read the tablet.");
            // Away from relevant objects, T keeps opening the full log.
            Aim(game.Player.transform.position+Vector3.up*8);yield return null;yield return null;
            Assert.That(game.Player.PromptUI.TutorialShortcutVisible,Is.False);
            yield return Press(Key.T,.1f);
            Assert.That(game.Interface.GetComponentsInChildren<Button>().Any(b=>b.name=="Replay introduction"),Is.True,"General Tutorial Log.");
            Assert.That(game.Interface.GetComponentsInChildren<Button>().Any(b=>b.name=="Toggle tutorial hints"),Is.False,"The obsolete hints toggle is gone.");
            game.Interface.Close();
        }

        private void Capture(string name,int width,int height,Camera camera=null)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            camera=camera!=null?camera:game.Player.ViewCamera;
            var world=new RenderTexture(width,height,24);
            var previous=camera.targetTexture;
            camera.targetTexture=world;camera.Render();camera.targetTexture=previous;
            const int uiLayer=31;
            var uiCamera=new GameObject("UI capture camera").AddComponent<Camera>();
            uiCamera.clearFlags=CameraClearFlags.SolidColor;uiCamera.backgroundColor=Color.clear;uiCamera.cullingMask=1<<uiLayer;
            uiCamera.allowHDR=false;uiCamera.allowMSAA=false;uiCamera.depth=-100;
            var ui=new RenderTexture(width,height,24);uiCamera.targetTexture=ui;
            Canvas[] canvases=Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c=>c.isRootCanvas && c.renderMode==RenderMode.ScreenSpaceOverlay).ToArray();
            var layers=new Dictionary<GameObject,int>();
            foreach(var canvas in canvases)
            {
                foreach(var t in canvas.GetComponentsInChildren<Transform>(true)) {layers[t.gameObject]=t.gameObject.layer;t.gameObject.layer=uiLayer;}
                canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=uiCamera;canvas.planeDistance=1f;
            }
            Canvas.ForceUpdateCanvases();
            if(game.Interface.TitleModalBackgroundActive)
                typeof(GameInterface).GetMethod("RenderTitleModalBackground",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(game.Interface,null);
            uiCamera.Render();
            foreach(var canvas in canvases) {canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.worldCamera=null;}
            foreach(var entry in layers) if(entry.Key!=null) entry.Key.layer=entry.Value;
            Color[] Read(RenderTexture source)
            {
                var last=RenderTexture.active;RenderTexture.active=source;
                var texture=new Texture2D(width,height,TextureFormat.RGBA32,false);
                texture.ReadPixels(new Rect(0,0,width,height),0,0);texture.Apply();RenderTexture.active=last;
                var pixels=texture.GetPixels();Object.Destroy(texture);return pixels;
            }
            Color[] back=Read(world),front=Read(ui);
            Canvas.ForceUpdateCanvases();
            if(game.Interface.TitleModalBackgroundActive)
                typeof(GameInterface).GetMethod("RenderTitleModalBackground",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(game.Interface,null);
            // UI output is premultiplied; blend in linear space like the player's back buffer.
            for(int i=0;i<back.Length;i++)
            {
                Color b=back[i].linear,f=front[i].linear;float a=front[i].a;
                back[i]=new Color(f.r+b.r*(1-a),f.g+b.g*(1-a),f.b+b.b*(1-a),1).gamma;
            }
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);image.SetPixels(back);image.Apply();
            System.IO.Directory.CreateDirectory("Logs/ProductionScreenshots");
            System.IO.File.WriteAllBytes($"Logs/ProductionScreenshots/{name}_{height}.png",image.EncodeToPNG());
            Object.Destroy(image);Object.Destroy(uiCamera.gameObject);
            world.Release();Object.Destroy(world);ui.Release();Object.Destroy(ui);
        }

        // The complete route below never teleports, edits Vitality, grants gems, opens gates,
        // or sets restoration flags. It walks with WASD through collision geometry and uses E holds.
        private IEnumerator WalkTo(Vector3 destination)
        {
            float elapsed=0;
            while(Vector2.Distance(new Vector2(game.Player.transform.position.x,game.Player.transform.position.z),new Vector2(destination.x,destination.z))>.2f && elapsed<22)
            {
                Vector3 direction=destination-game.Player.transform.position;direction.y=0;
                game.Player.transform.rotation=Quaternion.LookRotation(direction);
                game.Player.Controller.SetPitch(8);
                Keys(Key.W);
                elapsed+=Time.deltaTime;
                yield return null;
            }
            Keys(); yield return new WaitForSecondsRealtime(.18f);
            Assert.That(elapsed,Is.LessThan(22),"Collision-safe walking route to "+destination+" from "+game.Player.transform.position);
        }

        private IEnumerator ReadHere()
        {
            yield return Use(Floor.InscriptionTablet);
            Assert.That(game.Player.PromptUI.IsReading,Is.True);
            yield return Press(Key.E,.1f);
            Assert.That(game.Knowledge.Inscriptions.ContainsKey(game.CurrentFloor),Is.True);
        }

        private IEnumerator RestoreHere()
        {
            yield return WalkTo(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            yield return ReadHere();
            yield return Use(Floor.Chest);
            yield return new WaitForSecondsRealtime(2.6f);
            Assert.That(Floor.Chest.Contents.IsRevealed,Is.True);
            yield return Use(Floor.Chest.Contents);
            Assert.That(game.Player.GemCarrier.Carried,Is.Not.Null);
            Assert.That(game.RequestTravel(game.Rules.Floor(game.CurrentFloor).destinations[0]),Is.False,"Cannot transport an uninserted gemstone.");
            yield return WalkTo(Floor.transform.position+new Vector3(3.8f,.05f,-3.6f));
            foreach(float angle in new[]{125f,100f,75f,50f,25f})
                yield return WalkTo(Floor.transform.position+new Vector3(Mathf.Sin(angle*Mathf.Deg2Rad)*4.55f,.05f,Mathf.Cos(angle*Mathf.Deg2Rad)*4.55f));
            yield return WalkTo(Floor.Sanctuary.ApproachPoint.position+Vector3.up*.05f);
            yield return Use(Floor.Sanctuary);
            yield return new WaitForSecondsRealtime(7);
            Assert.That(Floor.Sanctuary.IsRestored,Is.True,"Actual insertion and restoration animation completed.");
            Assert.That(game.Vitality,Is.EqualTo(100));
            Assert.That(game.Player.GemCarrier.Carried,Is.Null);
            Capture("Sanctuary"+game.CurrentFloor,1280,720);
            foreach(float angle in new[]{25f,50f,75f,100f,125f})
                yield return WalkTo(Floor.transform.position+new Vector3(Mathf.Sin(angle*Mathf.Deg2Rad)*4.55f,.05f,Mathf.Cos(angle*Mathf.Deg2Rad)*4.55f));
            yield return WalkTo(Floor.transform.position+new Vector3(3.8f,.05f,-3.6f));
            yield return WalkTo(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            yield return WalkTo(game.Tower.GetArrivalPoint(game.CurrentFloor).position);
        }

        [UnityTest,Timeout(900000)] public IEnumerator CompleteGame_LegitimateWalksHoldsPaidGraphTravelSixRestorationsAndFullTimeline()
        {
            yield return RestoreHere();
            int[] route={11,9,2,18,7,8,3,6,1,16,4,17,11,14,10,5,15,20,19,16,4,2,12,14,13,19,16,4,17,21};
            foreach(int destination in route)
            {
                yield return Ride(destination);
                if(destination==21) break;
                if(Floor.HasSanctuary && !Floor.Sanctuary.IsRestored) yield return RestoreHere();
                else if(Floor.HasSanctuary)
                {
                    if(game.Vitality<100) yield return RestHere();
                }
                else
                {
                    yield return WalkTo(Floor.transform.position+new Vector3(0,.05f,-5.35f));
                    yield return ReadHere();
                    if(game.Rules.Floor(destination).identity=="Light" && Floor.ElixirStand.IsAvailable)
                    {
                        yield return DrinkHere();
                        yield return new WaitForSecondsRealtime(1.5f);
                    }
                    if(!Floor.Chest.IsOpen)
                    {
                        yield return Use(Floor.Chest);
                        yield return new WaitForSecondsRealtime(2.6f);
                    }
                    yield return WalkTo(game.Tower.GetArrivalPoint(destination).position);
                }
            }
            Assert.That(game.RestoredCount,Is.EqualTo(6));
            Assert.That(game.Tower.FinalChamber.IlluminatedCount,Is.EqualTo(6));
            Assert.That(game.Knowledge.Inscriptions.Count,Is.EqualTo(20),"Read all 40 inscriptions through the real tablets.");
            Assert.That(game.Knowledge.Visited.Count,Is.EqualTo(21),"All floors physically reached via paid directed travel.");
            var activator=game.Tower.FinalChamber.GetComponentInChildren<AscensionActivator>();
            yield return WalkTo(game.Tower.GetArrivalPoint(21).position+new Vector3(0,0,3.0f));
            yield return WalkTo(game.Tower.FinalChamber.PlatformStandPoint.position);
            yield return Use(activator);
            Assert.That(game.Cinematic,Is.True);
            yield return new WaitForSecondsRealtime(42.5f);
            Assert.That(game.Interface.CurrentScreen,Is.EqualTo("ending"));
            Assert.That(game.Tower.FinalChamber.transform.Find("AscensionPlatform/Lift").position.y,Is.GreaterThan(4));
            Debug.Log($"[Production verification] Full game completed through physical walks, E holds and paid directed rides in {Time.realtimeSinceStartup-started:0.0} seconds. Full 26-second ascent Timeline played without scrubbing.");
        }

        private IEnumerator RestHere()
        {
            yield return WalkTo(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            yield return WalkTo(Floor.transform.position+new Vector3(3.8f,.05f,-3.6f));
            foreach(float angle in new[]{125f,100f,75f,50f,25f})
                yield return WalkTo(Floor.transform.position+new Vector3(Mathf.Sin(angle*Mathf.Deg2Rad)*4.55f,.05f,Mathf.Cos(angle*Mathf.Deg2Rad)*4.55f));
            yield return WalkTo(Floor.Sanctuary.ApproachPoint.position+Vector3.up*.05f);
            yield return Use(Floor.Sanctuary);
            Assert.That(game.Vitality,Is.EqualTo(100));
            foreach(float angle in new[]{25f,50f,75f,100f,125f})
                yield return WalkTo(Floor.transform.position+new Vector3(Mathf.Sin(angle*Mathf.Deg2Rad)*4.55f,.05f,Mathf.Cos(angle*Mathf.Deg2Rad)*4.55f));
            yield return WalkTo(Floor.transform.position+new Vector3(3.8f,.05f,-3.6f));
            yield return WalkTo(Floor.transform.position+new Vector3(0,.05f,-5.35f));
            yield return WalkTo(game.Tower.GetArrivalPoint(game.CurrentFloor).position);
        }
    }
}
