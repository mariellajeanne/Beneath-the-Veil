using System.Collections;
using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Player;
using BeneathTheVeil.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Playables;

namespace BeneathTheVeil.DebugTools
{
    /// <summary>
    /// Development preview panel (F1) for inspecting visual states without gameplay
    /// rules: travel, knowledge states, chest, elixir, Wisdom reveal, the gemstone → gates →
    /// sanctuary sequence, artifacts, Floor 21 monuments and the final ascent.
    ///
    /// Everything here only calls the public preview methods of the scene components; nothing
    /// in the game depends on this class. DebugToolsGate disables its parent in release builds
    /// because previews can show states the player has not earned.
    /// </summary>
    public class DebugPreviewPanel : MonoBehaviour
    {
        [SerializeField] private Tower tower;
        [SerializeField] private DebugTravel travel;
        [SerializeField] private PlayerInteractor interactor;
        [SerializeField] private AscensionActivator ascensionActivator;
        [SerializeField] private AtmosphereBlender atmosphere;
        [SerializeField] private CanvasGroup awakeningOverlay;
        [SerializeField] private bool openOnStart = true;

        private bool visible;
        private Vector2 scroll;
        private KnowledgeState drinkPreviewOutcome = KnowledgeState.ConfirmedLight;
        private Rect window = new Rect(12, 12, 360, 720);
        private GUIStyle headerStyle;

        private FirstPersonController Controller => interactor.Controller;

        private void Start()
        {
            // Drinking never decides truth by itself; this preview picks the shown outcome.
            foreach (TowerFloor floor in tower.Floors)
            {
                floor.ElixirStand.Drunk += OnElixirDrunk;
            }

            SetVisible(openOnStart);
        }

        private void OnDestroy()
        {
            foreach (TowerFloor floor in tower.Floors)
            {
                if (floor != null)
                {
                    floor.ElixirStand.Drunk -= OnElixirDrunk;
                }
            }
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
            {
                SetVisible(!visible);
            }
        }

        private void SetVisible(bool show)
        {
            visible = show;
            Controller.ControlsEnabled = !show;
        }

        private void OnElixirDrunk(ElixirStand stand)
        {
            foreach (TowerFloor floor in tower.Floors)
            {
                if (floor.ElixirStand == stand)
                {
                    floor.KnowledgeView.SetState(drinkPreviewOutcome, true);
                }
            }
        }

        private TowerFloor CurrentFloor => tower.GetFloor(travel.CurrentFloor);

        private void OnGUI()
        {
            if (!visible)
            {
                GUI.Label(new Rect(10, Screen.height - 26, 600, 24), "F1: preview panel   F2: fly   PgUp/PgDn: floors   (development tools)");
                return;
            }

            headerStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            window.height = Mathf.Min(Screen.height - 24, 900);
            window = GUI.Window(4041, window, DrawWindow, "Beneath the Veil · Development previews");
        }

        private void DrawWindow(int id)
        {
            scroll = GUILayout.BeginScrollView(scroll);
            TowerFloor floor = CurrentFloor;
            int floorNumber = travel.CurrentFloor;
            GUILayout.Label($"Current floor: {floorNumber:00}" + (floor != null && floor.HasSanctuary ? $"  (sanctuary: {floor.Gemstone.DisplayName})" : string.Empty));
            GUILayout.Label("F1 closes this panel and returns mouse look.");

            DrawTravel();
            if (floor != null)
            {
                DrawKnowledge(floor);
                DrawInteractables(floor);
                DrawWisdom(floor);
                if (floor.HasSanctuary)
                {
                    DrawSanctuarySequence(floor);
                }
            }

            DrawFinalChamber();
            DrawSettings();
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        private void Header(string text)
        {
            GUILayout.Space(8);
            GUILayout.Label(text, headerStyle);
        }

        private void DrawTravel()
        {
            Header("Travel (free, no elevator rules)");
            for (int row = 0; row < 3; row++)
            {
                GUILayout.BeginHorizontal();
                for (int col = 0; col < 7; col++)
                {
                    int n = row * 7 + col + 1;
                    if (GUILayout.Button(n.ToString("00")))
                    {
                        travel.TravelTo(n);
                    }
                }

                GUILayout.EndHorizontal();
            }

            if (GUILayout.Button(travel.FlyMode ? "Fly mode: ON (F2)" : "Fly mode: off (F2)"))
            {
                travel.SetFlyMode(!travel.FlyMode);
            }
        }

        private void DrawKnowledge(TowerFloor floor)
        {
            Header("Knowledge state of this floor");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Unknown")) floor.KnowledgeView.SetState(KnowledgeState.Unknown, true);
            if (GUILayout.Button("Light")) floor.KnowledgeView.SetState(KnowledgeState.ConfirmedLight, true);
            if (GUILayout.Button("Night")) floor.KnowledgeView.SetState(KnowledgeState.ConfirmedNight, true);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("All floors:");
            if (GUILayout.Button("Unknown")) SetAllKnowledge(KnowledgeState.Unknown);
            if (GUILayout.Button("Light")) SetAllKnowledge(KnowledgeState.ConfirmedLight);
            if (GUILayout.Button("Night")) SetAllKnowledge(KnowledgeState.ConfirmedNight);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Drinking shows:");
            if (GUILayout.Toggle(drinkPreviewOutcome == KnowledgeState.ConfirmedLight, "Light")) drinkPreviewOutcome = KnowledgeState.ConfirmedLight;
            if (GUILayout.Toggle(drinkPreviewOutcome == KnowledgeState.ConfirmedNight, "Night")) drinkPreviewOutcome = KnowledgeState.ConfirmedNight;
            GUILayout.EndHorizontal();
        }

        private void SetAllKnowledge(KnowledgeState state)
        {
            foreach (TowerFloor floor in tower.Floors)
            {
                floor.KnowledgeView.SetState(state, false);
            }
        }

        private void DrawInteractables(TowerFloor floor)
        {
            Header("Interactables");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Open chest")) floor.Chest.Open();
            if (GUILayout.Button("Reset chest")) floor.Chest.ResetPreview();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.EndHorizontal();

            if (GUILayout.Button("Reset elixir on stand"))
            {
                if (interactor.ElixirTargeting.IsHolding) interactor.ElixirTargeting.PutBack();
                floor.ElixirStand.ResetPreview();
            }
        }

        private void DrawWisdom(TowerFloor floor)
        {
            Header("Wisdom Areas");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reveal this floor")) floor.WisdomArea.Reveal();
            if (GUILayout.Button("Reset veil")) floor.WisdomArea.ResetPreview();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Open side gates")) floor.SectorGates.Open();
            if (GUILayout.Button("Close side gates")) floor.SectorGates.ResetPreview();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Throw at floor above")) ThrowAt(floor.FloorNumber - 1);
            if (GUILayout.Button("Throw at floor below")) ThrowAt(floor.FloorNumber + 1);
            GUILayout.EndHorizontal();
            GUILayout.Label("Throws need a clear line of sight: stand at the balcony railing.");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reveal all veils")) ForEachFloor(f => f.WisdomArea.RevealInstant());
            if (GUILayout.Button("Reset all veils")) ForEachFloor(f => f.WisdomArea.ResetPreview());
            GUILayout.EndHorizontal();
        }

        private void ThrowAt(int targetFloor)
        {
            TowerFloor target = tower.GetFloor(targetFloor);
            if (target == null || !interactor.ElixirTargeting.TryThrowAt(target.WisdomArea))
            {
                interactor.PromptUI.ShowToast($"Floor {targetFloor:00}: not a valid or visible target from here.");
            }
        }

        private void DrawSanctuarySequence(TowerFloor floor)
        {
            Header($"Gemstone sequence ({floor.Gemstone.DisplayName})");
            if (GUILayout.Button("1. Open chest (gem rises, veil dissolves)")) floor.Chest.Open();
            if (GUILayout.Button("2. Dissolve veil only")) floor.WisdomArea.Reveal();
            if (GUILayout.Button("3. Take gem (guidance wisp starts)"))
            {
                if (floor.Chest.Contents != null && floor.Chest.Contents.IsRevealed)
                {
                    floor.Chest.Contents.Collect(interactor.GemCarrier);
                }
                else
                {
                    floor.GemGuidance.Begin(interactor.GemCarrier.Anchor);
                }
            }

            if (GUILayout.Button("4. Open side gates")) floor.SectorGates.Open();
            if (GUILayout.Button("5. Go to sanctuary")) travel.TeleportTo(floor.Sanctuary.ApproachPoint);
            if (GUILayout.Button("6-9. Insert gem and restore (no gem needed)"))
            {
                floor.GemGuidance.Stop();
                floor.Sanctuary.PreviewInsertAndRestore(interactor);
            }

            if (GUILayout.Button("Play whole sequence automatically")) StartCoroutine(FullSequence(floor));

            GUILayout.BeginHorizontal();
            GUILayout.Label("Insertion:");
            if (GUILayout.Toggle(floor.Sanctuary.InsertionMode == GemInsertionMode.ManualInteract, "Manual (E)"))
                floor.Sanctuary.InsertionMode = GemInsertionMode.ManualInteract;
            if (GUILayout.Toggle(floor.Sanctuary.InsertionMode == GemInsertionMode.AutomaticOnArrival, "On arrival"))
                floor.Sanctuary.InsertionMode = GemInsertionMode.AutomaticOnArrival;
            GUILayout.EndHorizontal();

            if (GUILayout.Button("Reset this floor's sequence")) ResetFloor(floor);
        }

        private IEnumerator FullSequence(TowerFloor floor)
        {
            ResetFloor(floor);
            yield return new WaitForSeconds(0.5f);
            floor.Chest.Open();
            yield return new WaitUntil(() => floor.Chest.Contents.IsRevealed);
            yield return new WaitForSeconds(1.5f);
            floor.Chest.Contents.Collect(interactor.GemCarrier); // its event opens the gates
            yield return new WaitUntil(() => floor.SectorGates.IsOpen);
            yield return new WaitForSeconds(1f);
            travel.TeleportTo(floor.Sanctuary.ApproachPoint);
            yield return new WaitForSeconds(1.2f);
            floor.GemGuidance.Stop();
            floor.Sanctuary.Interact(interactor);
        }

        private void ResetFloor(TowerFloor floor)
        {
            floor.Chest.ResetPreview();
            floor.WisdomArea.ResetPreview();
            floor.SectorGates.ResetPreview();
            floor.GemGuidance.Stop();
            if (floor.Sanctuary != null)
            {
                floor.Sanctuary.ResetPreview();
            }

            interactor.GemCarrier.Release();
        }

        private void DrawFinalChamber()
        {
            FinalChamber chamber = tower.FinalChamber;
            if (chamber == null)
            {
                return;
            }

            Header($"Floor 21 · monuments lit {chamber.IlluminatedCount}/{chamber.Monuments.Count}");
            GUILayout.BeginHorizontal();
            foreach (Monument monument in chamber.Monuments)
            {
                bool lit = GUILayout.Toggle(monument.IsIlluminated, monument.Gemstone.DisplayName.Substring(0, 3));
                if (lit != monument.IsIlluminated)
                {
                    monument.SetIlluminated(lit, true);
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Light all")) SetAllMonuments(true);
            if (GUILayout.Button("Darken all")) SetAllMonuments(false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Restore all sanctuaries")) ForEachFloor(f => RestoreFloorInstantly(f));
            if (GUILayout.Button("Reset all sanctuaries")) ForEachFloor(ResetFloor);
            GUILayout.EndHorizontal();

            Header("Final ascent cinematic");
            if (GUILayout.Button("Prepare and play (lights all, restores all)")) StartCoroutine(PlayAscent(chamber));
            if (GUILayout.Button("Stop and reset cinematic")) ResetAscent(chamber);
        }

        private void RestoreFloorInstantly(TowerFloor floor)
        {
            if (floor.Sanctuary == null)
            {
                return;
            }

            floor.WisdomArea.RevealInstant();
            floor.SectorGates.OpenInstant();
            floor.Sanctuary.RestoreInstant();
        }

        private void SetAllMonuments(bool lit)
        {
            foreach (Monument monument in tower.FinalChamber.Monuments)
            {
                monument.SetIlluminated(lit, true);
            }
        }

        private IEnumerator PlayAscent(FinalChamber chamber)
        {
            ForEachFloor(RestoreFloorInstantly);
            foreach (Monument monument in chamber.Monuments)
            {
                monument.SetIlluminated(true, false);
            }

            SetVisible(false);
            travel.TeleportTo(chamber.PlatformStandPoint);
            yield return new WaitForSeconds(1f);
            ascensionActivator.Activate(interactor);
        }

        private void ResetAscent(FinalChamber chamber)
        {
            PlayableDirector director = chamber.AscentDirector;
            director.Stop();
            director.time = 0;
            director.Evaluate();
            director.Stop();
            ascensionActivator.ResetPreview();
            interactor.gameObject.SetActive(true);
            atmosphere.Awakening = 0f;
            awakeningOverlay.alpha = 0f;
            travel.TravelTo(tower.Layout.FinalFloor);
            SetVisible(true);
        }

        private void DrawSettings()
        {
            Header("Player tuning");
            Controller.WalkSpeed = Slider("Walk speed", Controller.WalkSpeed, 1f, 8f);
            Controller.SprintSpeed = Slider("Sprint speed", Controller.SprintSpeed, 2f, 14f);
            Controller.MouseSensitivity = Slider("Mouse sensitivity", Controller.MouseSensitivity, 0.01f, 0.5f);
            interactor.Reach = Slider("Interaction reach (m)", interactor.Reach, 1f, 5f);
            interactor.ElixirTargeting.FloorRange = Mathf.RoundToInt(Slider("Throw range (floors)", interactor.ElixirTargeting.FloorRange, 1, 3));
        }

        private static float Slider(string label, float value, float min, float max)
        {
            GUILayout.Label($"{label}: {value:0.00}");
            return GUILayout.HorizontalSlider(value, min, max);
        }

        private void ForEachFloor(System.Action<TowerFloor> action)
        {
            foreach (TowerFloor floor in tower.Floors)
            {
                action(floor);
            }
        }
    }
}
