using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BeneathTheVeil.Data;
using BeneathTheVeil.DebugTools;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Player;
using BeneathTheVeil.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BeneathTheVeil.Tests
{
    /// <summary>
    /// Play Mode checks of the tower scene: reach, railings, sector gates, sightlines, shaft clearance,
    /// the gem-to-sanctuary sequence, the held elixir, elevator panels, knowledge states, debug travel and the ascent.
    /// </summary>
    public class TowerPlayModeTests
    {
        private const string SceneName = "BeneathTheVeil_Tower";

        private Tower tower;
        private GameObject player;
        private FirstPersonController controller;
        private PlayerInteractor interactor;
        private CharacterController body;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene(SceneName);
            yield return null;
            yield return null;
            tower = Object.FindFirstObjectByType<Tower>();
            controller = Object.FindFirstObjectByType<FirstPersonController>();
            player = controller.gameObject;
            interactor = player.GetComponent<PlayerInteractor>();
            body = player.GetComponent<CharacterController>();
            // These retained tests inspect the original visual components in isolation.
            // ProductionGameplayTests separately exercises paid travel, evidence, checkpoints and victory.
            var production = Object.FindFirstObjectByType<GameSession>();
            if (production != null)
            {
                production.Interface.Close();
                production.Interface.gameObject.SetActive(false);
                Object.Destroy(production.gameObject);
                yield return null;
                var debug = Object.FindFirstObjectByType<DebugTravel>(FindObjectsInactive.Include);
                debug.gameObject.SetActive(true);
                yield return null;
                controller.ControlsEnabled = true;
            }
        }

        // ----- Helpers -----

        private static float FloorY(TowerFloor floor) => floor.transform.position.y;

        /// <summary>Places the player and takes over the camera (the controller would otherwise reapply its own look angles).</summary>
        private void PlacePlayer(Vector3 position, Vector3 lookAt)
        {
            controller.enabled = false;
            body.enabled = false;
            player.transform.position = position;
            Vector3 flat = lookAt - position;
            flat.y = 0f;
            player.transform.rotation = Quaternion.LookRotation(flat.sqrMagnitude > 0.0001f ? flat : Vector3.forward);
            Transform pivot = controller.CameraPivot;
            pivot.rotation = Quaternion.LookRotation(lookAt - pivot.position);
            body.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>Walks the character controller in a direction for a distance, with gravity, like the controller does.</summary>
        private void Walk(Vector3 direction, float distance)
        {
            controller.enabled = false;
            Vector3 step = direction.normalized * 0.05f;
            for (int i = 0; i < Mathf.CeilToInt(distance / 0.05f); i++)
            {
                body.Move(step + Vector3.down * 0.05f);
            }
        }

        private static float Radius(Vector3 p) => new Vector2(p.x, p.z).magnitude;

        private static float Angle(Vector3 p) => Mathf.Repeat(Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg, 360f);

        private static Vector3 Polar(float r, float deg, float y) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad) * r, y, Mathf.Cos(deg * Mathf.Deg2Rad) * r);

        // ----- Structure -----

        [UnityTest]
        public IEnumerator Tower_HasTwentyFloorsAndFinalChamber()
        {
            Assert.That(tower.Floors.Count, Is.EqualTo(20));
            for (int n = 1; n <= 20; n++)
            {
                TowerFloor floor = tower.GetFloor(n);
                Assert.IsNotNull(floor, $"Floor {n}");
                Assert.That(FloorY(floor), Is.EqualTo(tower.Layout.GetFloorHeight(n)).Within(0.001f));
            }

            Assert.IsNotNull(tower.FinalChamber);
            Assert.IsNotNull(tower.GetArrivalPoint(21));
            int[] gemFloors = tower.Floors.Where(f => f.HasSanctuary).Select(f => f.FloorNumber).OrderBy(n => n).ToArray();
            Assert.That(gemFloors, Is.EqualTo(new[] { 1, 4, 5, 13, 18, 19 }));
            yield return null;
        }

        // ----- Reach -----

        [UnityTest]
        public IEnumerator ThreeInteractables_AreReachableFromOneSpot([Values(2, 8, 13, 20)] int floorNumber)
        {
            TowerFloor floor = tower.GetFloor(floorNumber);
            Assert.IsNull(floor.GetComponentInChildren<ArtifactPedestal>(true), "Artifacts are not part of the floor layout");
            var stand = new Vector3(0f, FloorY(floor) + 0.05f, -5.35f);
            var targets = new Interactable[] { floor.InscriptionTablet, floor.Chest, floor.ElixirStand };
            foreach (Interactable target in targets)
            {
                PlacePlayer(stand, target.GetComponent<Collider>().bounds.center);
                yield return null;
                yield return null;
                Assert.AreSame(target, interactor.Current, $"Floor {floorNumber}: {target.name} should be the current interactable from the standing spot");
            }
        }

        // ----- Safety -----

        [UnityTest]
        public IEnumerator Railings_StopThePlayerAtTheShaft([Values(3, 11, 19)] int floorNumber)
        {
            TowerFloor floor = tower.GetFloor(floorNumber);
            float y = FloorY(floor) + 0.05f;
            foreach (float angle in new[] { 0f, 20f, 60f, 100f, 140f, 180f, 220f, 260f, 300f, 340f })
            {
                Vector3 start = Polar(4.6f, angle, y);
                PlacePlayer(start, start + Vector3.forward);
                yield return null;
                Walk(-new Vector3(start.x, 0f, start.z), 4f);
                Assert.That(Radius(player.transform.position), Is.GreaterThan(2.9f), $"Floor {floorNumber}, angle {angle}: reached the shaft");
                Assert.That(player.transform.position.y, Is.GreaterThan(y - 0.5f), $"Floor {floorNumber}, angle {angle}: fell");
            }
        }

        /// <summary>Walks along the ring at radius r, from startAngle in the given angular direction; returns the final angle.</summary>
        private float WalkAround(float r, float startAngle, float y, bool decreasing, int steps = 90)
        {
            PlacePlayer(Polar(r, startAngle, y), Polar(r, startAngle + (decreasing ? -20f : 20f), y));
            Vector3 p = player.transform.position;
            for (int i = 0; i < steps; i++)
            {
                Vector3 tangent = new Vector3(-p.z, 0f, p.x).normalized * (decreasing ? 1f : -1f);
                Walk(tangent, 0.05f);
                p = player.transform.position;
            }

            return Angle(p);
        }

        [UnityTest]
        public IEnumerator SectorGates_BlockEntry_UntilOpened([Values(7, 16)] int floorNumber)
        {
            TowerFloor floor = tower.GetFloor(floorNumber);
            float y = FloorY(floor) + 0.05f;
            Assert.IsFalse(floor.SectorGates.IsOpen, "Gates start closed");

            foreach (float r in new[] { 3.25f, 4.4f, 5.6f })
            {
                yield return null;
                Assert.That(WalkAround(r, 72f, y, true), Is.GreaterThan(54f), $"r {r}: right gate should stop the player");
                yield return null;
                Assert.That(WalkAround(r, 288f, y, false), Is.LessThan(306f), $"r {r}: left gate should stop the player");
                Assert.That(player.transform.position.y, Is.GreaterThan(y - 0.5f), "fell");
            }

            // Revealing the veil does not open the gates.
            floor.WisdomArea.RevealInstant();
            yield return null;
            Assert.IsTrue(floor.WisdomArea.IsRailingComplete, "Sector railing materialised");
            Assert.IsFalse(floor.SectorGates.IsOpen, "Reveal keeps the gates closed");
            Assert.That(WalkAround(4.4f, 72f, y, true), Is.GreaterThan(54f), "Still blocked after the reveal");

            floor.SectorGates.OpenInstant();
            yield return null;
            Assert.That(WalkAround(4.4f, 72f, y, true), Is.LessThan(40f), "Open right gate lets the player through");
            Assert.That(WalkAround(4.4f, 288f, y, false), Is.GreaterThan(320f), "Open left gate lets the player through");
            Assert.That(player.transform.position.y, Is.GreaterThan(y - 0.5f));
        }

        [UnityTest]
        public IEnumerator Walkways_BesideTheCluster_AreClear([Values(4, 12)] int floorNumber)
        {
            TowerFloor floor = tower.GetFloor(floorNumber);
            float y = FloorY(floor) + 0.05f;
            // From the elevator side, walk round both ways past the interaction cluster at r 4.6.
            yield return null;
            Assert.That(WalkAround(4.6f, 182f, y, true, 70), Is.LessThan(150f), "Right walkway (towards the elixir side) is clear");
            yield return null;
            Assert.That(WalkAround(4.6f, 178f, y, false, 70), Is.GreaterThan(210f), "Left walkway (towards the chest side) is clear");
        }

        // ----- Sightlines -----

        [UnityTest]
        public IEnumerator WisdomAreas_OneFloorAboveAndBelow_AreVisibleFromTheBalcony()
        {
            ElixirTargeting targeting = interactor.ElixirTargeting;
            var report = new List<string>();
            int hiddenPlusMinusOne = 0, visiblePlusMinusTwo = 0;
            for (int n = 2; n <= 19; n++)
            {
                TowerFloor floor = tower.GetFloor(n);
                PlacePlayer(Polar(3.3f, 135f, FloorY(floor) + 0.05f), floor.WisdomArea.CenterPoint);
                yield return null;
                foreach (int d in new[] { -2, -1, 1, 2 })
                {
                    TowerFloor other = tower.GetFloor(n + d);
                    if (other == null) continue;
                    bool visible = targeting.TryGetVisiblePoint(other.WisdomArea, out _, out _);
                    if (Mathf.Abs(d) == 1 && !visible) { hiddenPlusMinusOne++; report.Add($"{n}->{n + d} hidden"); }
                    if (Mathf.Abs(d) == 2 && visible) { visiblePlusMinusTwo++; report.Add($"{n}->{n + d} visible"); }
                }
            }

            Debug.Log($"[Test] Sightlines: ±1 hidden = {hiddenPlusMinusOne}, ±2 visible = {visiblePlusMinusTwo}. {string.Join(", ", report)}");
            Assert.That(hiddenPlusMinusOne, Is.Zero, "Every ±1 Wisdom Area must be visible from the balcony");
        }

        [UnityTest]
        public IEnumerator Shaft_IsClearForTheAscensionPlatform()
        {
            Transform platform = tower.FinalChamber.transform.Find("AscensionPlatform");
            float bottom = tower.FinalChamber.transform.position.y + 0.4f;
            float top = tower.GetFloor(1).transform.position.y + 16f;
            Collider[] hits = Physics.OverlapCapsule(new Vector3(0f, bottom + 2.1f, 0f), new Vector3(0f, top, 0f), 2.05f, ~0, QueryTriggerInteraction.Ignore);
            string[] blockers = hits.Where(h => !h.transform.IsChildOf(platform)).Select(h => h.transform.parent != null ? h.transform.parent.name + "/" + h.name : h.name).ToArray();
            Assert.That(blockers, Is.Empty, "Colliders inside the platform's ascent path: " + string.Join(", ", blockers));
            yield return null;
        }

        // ----- Gem floor sequence -----

        [UnityTest]
        public IEnumerator GateDissolve_AllGeometryClearsWithoutSinking([Values(5, 7)] int floorNumber, [Values(false, true)] bool withdraw)
        {
            TowerFloor floor = tower.GetFloor(floorNumber);
            SectorGates gates = floor.SectorGates;
            Transform[] groups = { gates.transform.Find("Gate_Right"), gates.transform.Find("Gate_Left") };
            Vector3[] positions = groups.Select(g => g.localPosition).ToArray();
            floor.WisdomArea.RevealInstant();
            PlacePlayer(new Vector3(0, FloorY(floor) + .05f, 3.3f), groups[0].position + Vector3.up * 1.4f);
            if (withdraw) gates.Withdraw(); else gates.Open();
            yield return new WaitForSeconds(.85f);
            var block = new MaterialPropertyBlock();
            foreach (Transform group in groups)
                foreach (MeshRenderer surface in group.GetComponentsInChildren<MeshRenderer>())
                {
                    surface.GetPropertyBlock(block);
                    Assert.That(block.GetFloat("_Dissolve"), Is.GreaterThan(0f), surface.name + " must dissolve during opening");
                    foreach (Material material in surface.sharedMaterials) Assert.IsTrue(material.shader.isSupported, material.name);
                }
            Camera camera = controller.GetComponentInChildren<Camera>();
            SaveReviewFrame(camera, $"GateDissolve_{floorNumber}_{withdraw}_During");
            // Look down through the shaft from the next storey while the same effect runs.
            PlacePlayer(new Vector3(0, FloorY(tower.GetFloor(floorNumber + 1)) + .05f, -3.3f), groups[0].position + Vector3.up * 1.5f);
            SaveReviewFrame(camera, $"GateDissolve_{floorNumber}_{withdraw}_Adjacent");
            yield return new WaitForSeconds(2.1f);
            Assert.IsTrue(gates.IsOpen);
            for (int i = 0; i < groups.Length; i++)
            {
                Assert.AreEqual(positions[i], groups[i].localPosition, "Side veils must not sink");
                foreach (MeshRenderer surface in groups[i].GetComponentsInChildren<MeshRenderer>(true))
                    Assert.IsFalse(surface.enabled && surface.gameObject.activeInHierarchy, surface.name + " remains visible");
                foreach (Collider collider in groups[i].GetComponentsInChildren<Collider>(true))
                    Assert.IsFalse(collider.enabled, collider.name + " remains obstructive");
            }
            SaveReviewFrame(camera, $"GateDissolve_{floorNumber}_{withdraw}_Finished");
            gates.ResetPreview();
            yield return null;
            Assert.IsFalse(gates.IsOpen);
            Assert.IsTrue(gates.BarrierActive(0) && gates.BarrierActive(1));
            foreach (MeshRenderer surface in gates.GetComponentsInChildren<MeshRenderer>())
            {
                surface.GetPropertyBlock(block);
                Assert.That(block.GetFloat("_Dissolve"), Is.EqualTo(0f));
                Assert.IsTrue(surface.enabled);
            }
        }

        [UnityTest]
        public IEnumerator FilledLifeHearts_MatchHpOutlineGeometry()
        {
            var canvasObject = new GameObject("Heart review", typeof(Canvas));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            BeneathTheVeil.UI.InterfaceElements.Icon(canvas.transform, "heart", 24, 24, 60, Color.magenta);
            BeneathTheVeil.UI.InterfaceElements.Icon(canvas.transform, "heartFilled", 110, 24, 60, Color.magenta);
            yield return null;
            Canvas.ForceUpdateCanvases();
            var graphic = canvasObject.GetComponentInChildren<BeneathTheVeil.UI.FilledHeartGraphic>();
            Mesh mesh = graphic.canvasRenderer.GetMesh();
            Assert.That(mesh.vertexCount, Is.GreaterThan(8));
            Vector3 tip = mesh.vertices[1];
            Assert.That(tip.x, Is.EqualTo(30).Within(.01f));
            Assert.That(tip.y, Is.LessThan(mesh.vertices[2].y), "The point must face down");
            Assert.That(mesh.bounds.size.x, Is.EqualTo(48).Within(.01f));
            Assert.That(mesh.bounds.size.y, Is.EqualTo(43.2f).Within(.01f));
            Object.Destroy(canvasObject);
        }

        [UnityTest]
        public IEnumerator GateDissolve_RestorationDuringOpeningPreservesOpenEvent()
        {
            SectorGates gates = tower.GetFloor(5).SectorGates;
            int opened = 0;
            gates.OnOpened.AddListener(() => opened++);
            gates.Open();
            yield return new WaitForSeconds(.3f);
            gates.Withdraw();
            yield return new WaitForSeconds(2.7f);
            Assert.IsTrue(gates.IsOpen && gates.IsWithdrawn);
            Assert.AreEqual(1, opened, "Restoration must not swallow the in-flight gemstone-open event");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator GemFloor_FullSequence_RestoresSanctuaryAndLightsMonument()
        {
            TowerFloor floor = tower.GetFloor(5);
            Monument monument = tower.FinalChamber.GetMonument(floor.Gemstone);
            Assert.IsFalse(monument.IsIlluminated);
            PlacePlayer(new Vector3(0f, FloorY(floor) + 0.05f, -5.35f), floor.Chest.transform.position);

            floor.Chest.Interact(interactor);
            yield return new WaitForSeconds(2.4f);
            Assert.IsTrue(floor.Chest.IsOpen, "Chest opened");
            Assert.IsTrue(floor.Chest.Contents.IsRevealed, "Gem revealed");
            Assert.IsTrue(floor.WisdomArea.IsRevealed, "Opening the chest reveals the Wisdom Area locally");

            floor.Chest.Contents.Interact(interactor);
            yield return new WaitForSeconds(0.5f);
            Assert.AreSame(floor.Chest.Contents, interactor.GemCarrier.Carried, "Gem carried");
            Assert.IsTrue(floor.GemGuidance.IsGuiding, "Guidance particles link gem and sanctuary");

            Assert.IsTrue(floor.WisdomArea.IsRailingComplete || floor.WisdomArea.IsRevealed, "Sector revealed");
            yield return new WaitForSeconds(4f);
            Assert.IsTrue(floor.SectorGates.IsOpen, "Collecting the gem opens the side gates");

            // Walk through the open right gate into the Wisdom sector.
            float y = FloorY(floor) + 0.05f;
            Assert.That(WalkAround(4.4f, 72f, y, true), Is.LessThan(40f), "The open gate can be crossed");

            PlacePlayer(floor.Sanctuary.ApproachPoint.position + Vector3.up * 0.05f, floor.Sanctuary.transform.position + Vector3.up);
            Assert.IsTrue(floor.Sanctuary.CanInteract(interactor));
            floor.Sanctuary.Interact(interactor);
            yield return new WaitUntil(() => floor.Sanctuary.IsRestored);
            Assert.IsTrue(floor.Sanctuary.IsRestored, "Sanctuary restored");
            Assert.IsTrue(monument.IsIlluminated, "Matching monument on Floor 21 lit");
            Assert.IsFalse(floor.GemGuidance.IsGuiding, "Guidance stops once restored");
            Assert.IsTrue(floor.SectorGates.IsOpen, "Gates stay open");
            Assert.IsTrue(floor.SectorGates.IsWithdrawn, "Restoration starts the shared gate withdrawal.");
            Transform rightGate = floor.SectorGates.transform.Find("Gate_Right");
            Transform leftGate = floor.SectorGates.transform.Find("Gate_Left");
            // The opening animation already dissolved the complete gates before restoration.
            Assert.IsFalse(rightGate.gameObject.activeSelf || leftGate.gameObject.activeSelf, "Both gate groups and their geometry disappear together.");
            Assert.IsFalse(floor.SectorGates.BarrierActive(0) || floor.SectorGates.BarrierActive(1), "Withdrawn gates leave no barriers.");

            // Review frame of the real runtime result (not asserted): Logs/PlayMode_Floor05_Restored.png
            PlacePlayer(new Vector3(0f, FloorY(floor) + 0.05f, 3.4f), floor.Sanctuary.transform.position + Vector3.up * 1.2f);
            yield return new WaitForSeconds(0.3f);
            SaveReviewFrame(controller.GetComponentInChildren<Camera>(), "PlayMode_Floor05_Restored");

            Vector3 m = monument.transform.position;
            Vector3 toCentre = new Vector3(-m.x, 0f, -m.z).normalized;
            PlacePlayer(m + toCentre * 3.2f + Vector3.up * 0.05f, m + Vector3.up * 1.5f);
            yield return new WaitForSeconds(1.5f);
            SaveReviewFrame(controller.GetComponentInChildren<Camera>(), "PlayMode_Floor21_EmeraldMonumentLit");
        }

        private static void SaveReviewFrame(Camera camera, string name)
        {
            if (camera == null) return;
            var target = new RenderTexture(1280, 720, 24);
            RenderTexture previous = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            camera.targetTexture = previous;
            RenderTexture.active = null;
            System.IO.Directory.CreateDirectory("Logs");
            System.IO.File.WriteAllBytes($"Logs/{name}.png", image.EncodeToPNG());
            Object.Destroy(image);
            target.Release();
        }

        // ----- Elixir throw -----

        [UnityTest]
        public IEnumerator Elixir_ThrownAtFloorBelow_RevealsThatVeil()
        {
            TowerFloor floor = tower.GetFloor(9);
            TowerFloor below = tower.GetFloor(10);
            TowerFloor twoBelow = tower.GetFloor(11);
            PlacePlayer(Polar(3.3f, 135f, FloorY(floor) + 0.05f), below.WisdomArea.CenterPoint);
            yield return null;
            ElixirTargeting targeting = interactor.ElixirTargeting;
            Assert.IsFalse(targeting.IsValidTarget(twoBelow.WisdomArea, 9), "±2 is outside the default range");
            Assert.IsFalse(targeting.IsValidTarget(floor.WisdomArea, 9), "Own floor is not a throw target");
            Assert.IsTrue(targeting.TryThrowAt(below.WisdomArea), "Throw at the floor below");
            yield return new WaitForSeconds(2.5f);
            Assert.IsTrue(below.WisdomArea.IsRevealed, "Veil dissolved");
            Assert.IsFalse(floor.WisdomArea.IsRevealed, "Own veil untouched");
        }

        [UnityTest]
        public IEnumerator Elixir_PickUpAndPutBack_IsNotConsumed_AndCannotRideTheElevator()
        {
            TowerFloor floor = tower.GetFloor(8);
            ElixirStand stand = floor.ElixirStand;
            ElixirTargeting targeting = interactor.ElixirTargeting;
            var travel = Object.FindFirstObjectByType<DebugTravel>();
            travel.TravelTo(8);
            yield return new WaitForSeconds(1.2f);
            PlacePlayer(new Vector3(0f, FloorY(floor) + 0.05f, -5.35f), stand.GetComponent<Collider>().bounds.center);
            yield return null;
            yield return null;
            Assert.AreSame(stand, interactor.Current, "Looking at the elixir");
            Assert.IsTrue(stand.IsAvailable, "Looking at it does not consume it");
            Assert.That(stand.GetPrimaryHoldDuration(interactor), Is.GreaterThan(0f), "Drinking needs a hold");

            stand.InteractSecondary(interactor);
            yield return null;
            Assert.IsTrue(targeting.IsHolding, "Picked up");
            Assert.IsFalse(stand.IsConsumed, "Carrying is not consuming");
            Assert.AreEqual("Return", stand.GetSecondaryPrompt(interactor)); // F returns the held bottle

            // The elevator refuses while the elixir is carried.
            ElevatorPanel panel = floor.GetComponentInChildren<ElevatorPanel>();
            ElevatorButton button = panel.Buttons[0];
            Assert.That(button.GetPrimaryHoldDuration(interactor), Is.Zero);
            button.Interact(interactor);
            yield return new WaitForSeconds(1.2f);
            Assert.That(tower.GetFloorNumberAt(player.transform.position), Is.EqualTo(8), "Did not travel with an elixir");

            stand.InteractSecondary(interactor);
            yield return null;
            Assert.IsFalse(targeting.IsHolding, "Put back");
            Assert.IsTrue(stand.IsAvailable, "Back on its stand, still unused");

            // Leaving the floor returns a carried elixir automatically.
            stand.InteractSecondary(interactor);
            travel.TravelTo(9);
            yield return new WaitForSeconds(1.2f);
            Assert.IsFalse(targeting.IsHolding, "Elixirs never leave their floor");
            Assert.IsTrue(stand.IsAvailable);

            // Drinking the carried vial consumes it.
            travel.TravelTo(8);
            yield return new WaitForSeconds(1.2f);
            stand.InteractSecondary(interactor);
            yield return null;
            targeting.DrinkHeld();
            yield return new WaitForSeconds(stand.DrinkDuration + 1f);
            Assert.IsFalse(targeting.IsHolding);
            Assert.IsTrue(stand.IsConsumed, "A completed drink consumes it");
        }

        // ----- Elevator -----

        [UnityTest]
        public IEnumerator ElevatorPanels_ShowGraphDestinations_AndReportSelection()
        {
            var expected = new Dictionary<int, int[]> { { 1, new[] { 11, 7, 16 } }, { 21, new[] { 18, 8, 13 } } };
            ElevatorPanel[] panels = tower.GetComponentsInChildren<ElevatorPanel>(true);
            Assert.That(panels.Length, Is.EqualTo(21), "One panel per floor plus the chamber");
            foreach (KeyValuePair<int, int[]> pair in expected)
            {
                ElevatorPanel panel = panels.First(x => x.FloorNumber == pair.Key);
                int[] shown = panel.Buttons.Where(b => b.Available).Select(b => b.Destination).ToArray();
                Assert.That(shown, Is.EquivalentTo(pair.Value), $"Floor {pair.Key} destinations");
                Assert.That(panel.Buttons.Length, Is.EqualTo(21));
                Assert.That(panel.Buttons.Select(b => b.NumberLabel.text.Replace("•", "")).ToArray(), Is.EqualTo(Enumerable.Range(1,21).Select(v => v.ToString("00")).ToArray()));
            }

            foreach (ElevatorPanel panel in panels)
            {
                Assert.That(panel.Buttons.All(b => b.Destination >= 1 && b.Destination <= 21), $"Floor {panel.FloorNumber}: every button has a destination");
            }

            // The player can look at a button from inside the cab and use it.
            TowerFloor floor = tower.GetFloor(1);
            var travel = Object.FindFirstObjectByType<DebugTravel>();
            travel.TravelTo(1);
            yield return new WaitForSeconds(1.2f);
            ElevatorButton first = panels.First(x => x.FloorNumber == 1).Buttons.First(b => b.Available);
            PlacePlayer(new Vector3(0f, FloorY(floor) + 0.05f, -6.9f), first.GetComponent<Collider>().bounds.center);
            yield return null;
            yield return null;
            Assert.AreSame(first, interactor.Current, "Button targetable from the cab");
            Assert.That(first.GetPrimaryHoldDuration(interactor), Is.EqualTo(0.5f).Within(0.001f));
            int requested=0;
            tower.GetComponent<ElevatorRouter>().TravelRequested.AddListener(value=>requested=value);
            first.Interact(interactor);
            yield return null;
            Assert.That(requested, Is.EqualTo(first.Destination), "Panel reports the selected destination; production travel is tested separately.");
        }

        [UnityTest]
        public IEnumerator HoldDurations_MatchTheDesign()
        {
            TowerFloor floor = tower.GetFloor(5);
            Assert.That(floor.Chest.GetPrimaryHoldDuration(interactor), Is.EqualTo(0.5f).Within(0.001f), "Open chest");
            // Inscriptions use a short press on both first and retained readings.
            Assert.That(floor.InscriptionTablet.HasBeenRead, Is.False);
            Assert.That(floor.InscriptionTablet.GetPrimaryHoldDuration(interactor), Is.Zero, "First read: short press");
            Assert.That(floor.ElixirStand.GetPrimaryHoldDuration(interactor), Is.EqualTo(0.8f).Within(0.001f), "Drink");
            Assert.That(floor.ElixirStand.GetSecondaryHoldDuration(interactor), Is.Zero, "Pick up is immediate");
            Assert.That(floor.Chest.Contents.GetPrimaryHoldDuration(interactor), Is.EqualTo(0.5f).Within(0.001f), "Collect gem");
            Assert.That(interactor.ElixirTargeting.ThrowHoldDuration, Is.EqualTo(0.5f).Within(0.001f), "Throw confirm");
            yield return null;
        }

        // ----- Knowledge states -----

        [UnityTest]
        public IEnumerator KnowledgeView_StatesUseDifferentSymbols()
        {
            FloorKnowledgeView view = tower.GetFloor(6).KnowledgeView;
            var filter = view.transform.Find("Symbol").GetComponent<MeshFilter>();
            var meshes = new HashSet<Mesh>();
            foreach (KnowledgeState state in new[] { KnowledgeState.Unknown, KnowledgeState.ConfirmedLight, KnowledgeState.ConfirmedNight })
            {
                view.SetState(state, false);
                yield return null;
                Assert.AreEqual(state, view.CurrentState);
                meshes.Add(filter.sharedMesh);
            }

            Assert.That(meshes.Count, Is.EqualTo(3), "Each knowledge state has its own symbol");
        }

        // ----- Debug travel -----

        [UnityTest]
        public IEnumerator DebugTravel_ReachesFloor21()
        {
            var travel = Object.FindFirstObjectByType<DebugTravel>();
            travel.TravelTo(21);
            yield return new WaitForSeconds(1.2f);
            Vector3 arrival = tower.GetArrivalPoint(21).position;
            Assert.That(Vector3.Distance(player.transform.position, arrival), Is.LessThan(0.6f));
            Assert.That(travel.CurrentFloor, Is.EqualTo(21));
        }

        // ----- Ascent -----

        [UnityTest]
        public IEnumerator Ascent_LiftsPlatformAndBlendsToWhite()
        {
            FinalChamber chamber = tower.FinalChamber;
            var activator = chamber.GetComponentInChildren<AscensionActivator>();
            Assert.IsFalse(chamber.AllMonumentsIlluminated, "Platform starts dormant: no monument is lit at the start");
            foreach (Monument monument in chamber.Monuments) monument.SetIlluminated(true, false);
            Assert.IsTrue(chamber.AllMonumentsIlluminated);

            Transform lift = chamber.transform.Find("AscensionPlatform/Lift");
            float startY = lift.position.y;
            activator.Activate(interactor);
            yield return new WaitForSeconds(0.5f);
            PlayableDirector director = chamber.AscentDirector;
            Assert.AreEqual(PlayState.Playing, director.state);
            Assert.IsFalse(player.activeSelf, "Player hidden during the cinematic");

            director.time = director.duration - 0.5; // the white-out has completed (26 s cinematic)
            director.Evaluate();
            yield return null;
            var atmosphere = Object.FindFirstObjectByType<AtmosphereBlender>();
            Assert.That(lift.position.y - startY, Is.GreaterThan(90f), "Platform rose through the shaft");
            Assert.That(lift.position.y, Is.GreaterThan(tower.GetFloor(1).transform.position.y + 4f), "Platform ends above the tower");
            Assert.That(atmosphere.Awakening, Is.GreaterThan(0.95f), "Atmosphere fully awakened");
            var overlay = GameObject.Find("Cinematics/CinematicOverlay/WhiteOverlay").GetComponent<CanvasGroup>();
            Assert.That(overlay.alpha, Is.GreaterThan(0.8f), "Fade to white");

            director.Stop();
            yield return null;
            Assert.IsTrue(player.activeSelf, "Stopping the Timeline restores the player");
        }
    }
}
