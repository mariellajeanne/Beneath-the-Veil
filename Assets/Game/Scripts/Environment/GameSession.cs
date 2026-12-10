using System;
using System.Collections;
using System.Linq;
using BeneathTheVeil.Data;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Player;
using BeneathTheVeil.UI;
using UnityEngine;
using UnityEngine.Playables;
using System.Collections.Generic;
using UnityEngine.Events;

namespace BeneathTheVeil.Environment
{
    /// <summary>Production rules and physical checkpoints; earned knowledge has its own lifetime.</summary>
    [DefaultExecutionOrder(-100)]
    public class GameSession : MonoBehaviour
    {
        public const int MaximumLives = 3;
        [SerializeField] private GameRules rules;
        [SerializeField] private Tower tower;
        [SerializeField] private PlayerInteractor player;
        [SerializeField] private GameInterface interfaceView;
        public static GameSession Active { get; private set; }
        public GameRules Rules => rules;
        public Tower Tower => tower;
        public PlayerInteractor Player => player;
        public KnowledgeDatabase Knowledge { get; private set; }
        public GameInterface Interface => interfaceView;
        public int Vitality { get; private set; }
        public int CurrentFloor { get; private set; } = 1;
        public bool Travelling { get; private set; }
        public bool Cinematic { get; private set; }
        public bool HasStarted { get; private set; }
        public bool Restoring { get; private set; }
        public bool Recovering { get; private set; }
        public int RemainingLives { get; private set; } = MaximumLives;
        public int RestoredCount => tower.Floors.Count(f => f.Sanctuary != null && f.Sanctuary.IsRestored);
        public event Action Changed;
        public event Action<VitalityChange> VitalityChanged;
        private Snapshot checkpoint;
        private Snapshot initial;
        private int knownIdentities;
        /// <summary>Floors whose Light/Night identity was already established at the last knowledge change.</summary>
        private readonly HashSet<int> identifiedFloors = new HashSet<int>();
        /// <summary>Unique discoveries and which of them the Journal has not yet shown the player.</summary>
        public DiscoveryLog Discoveries { get; private set; } = new DiscoveryLog();
        private float cinematicElapsed;
        private bool queuedReset;
        private bool finalAnnounced;
        /// <summary>Reason the last save or load failed, for the interface to report; null after success.</summary>
        public string LastSaveError { get; private set; }
        /// <summary>Restored sanctuaries recorded in the current checkpoint (what a save would preserve).</summary>
        public int CheckpointRestoredCount => checkpoint?.floors?.Count(f => f.restored) ?? 0;
        /// <summary>
        /// only restored sanctuaries are checkpoints. Restoring one, or resting at a restored one, sets
        /// it; until then running out of HP ends the journey for good.
        /// </summary>
        public bool HasCheckpoint { get; private set; }
        /// <summary>The run ended at zero HP without a checkpoint (Game Over); nothing can revive it.</summary>
        public bool PermanentlyDead { get; private set; }
        /// <summary>What running out of HP means right now, for warnings.</summary>
        public string DepletionOutcome => !HasCheckpoint
            ? "your first fall ends the journey: you have no checkpoint"
            : RemainingLives <= 1
                ? "this uses your last life and ends the journey"
                : $"you return to your checkpoint with {RemainingLives - 1} lives remaining";
        private readonly Dictionary<ElixirStand, Action<ElixirStand>> drinkListeners = new Dictionary<ElixirStand, Action<ElixirStand>>();
        private readonly Dictionary<WisdomArea, UnityAction> revealListeners = new Dictionary<WisdomArea, UnityAction>();

        /// <summary>Physical state of one floor at a checkpoint (also the persistent save format).</summary>
        [Serializable]
        public class FloorSnapshot
        {
            public int floor;
            public bool chest, veil, consumed, collected, restored, gates;
        }
        /// <summary>A physical checkpoint: floors, pose, Vitality and held objects (also the persistent save format).</summary>
        [Serializable]
        public class Snapshot
        {
            public FloorSnapshot[] floors;
            public Vector3 position;
            public float yaw, pitch;
            public int floor, hp, heldElixir, heldGem;
        }

        private void Awake()
        {
            Active = this;
            Knowledge = new KnowledgeDatabase();
            Vitality = rules.startingVitality;
            Knowledge.Changed += KnowledgeChanged;
        }

        private void Start()
        {
            CurrentFloor = tower.GetFloorNumberAt(player.transform.position);
            foreach (TowerFloor floor in tower.Floors)
            {
                TowerFloor captured = floor;
                Action<ElixirStand> drinkListener = stand => Drink(captured.FloorNumber);
                UnityAction revealListener = () => ObserveReveal(captured);
                drinkListeners.Add(floor.ElixirStand, drinkListener);
                revealListeners.Add(floor.WisdomArea, revealListener);
                floor.ElixirStand.Drunk += drinkListener;
                floor.WisdomArea.OnRevealed.AddListener(revealListener);
                floor.WisdomArea.RevealStarted += WallEmptySector;
                if (floor.Sanctuary != null) floor.Sanctuary.InsertionMode = GemInsertionMode.ManualInteract;
                floor.InscriptionTablet.RefreshPresentation();
            }
            // The supplied scene's router was wired to debug free travel. Production owns it now.
            var debugTools = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("DebugTools"));
            if (debugTools != null) debugTools.SetActive(false);
            initial = Capture();
            checkpoint = initial;
            interfaceView.Initialize(this);
            if (GameInterface.StartAfterReload) { GameInterface.StartAfterReload = false; NewGame(); }
            else interfaceView.MainMenu();
        }

        private void OnDestroy()
        {
            foreach (var entry in drinkListeners) if (entry.Key != null) entry.Key.Drunk -= entry.Value;
            foreach (var entry in revealListeners) if (entry.Key != null) { entry.Key.OnRevealed.RemoveListener(entry.Value); entry.Key.RevealStarted -= WallEmptySector; }
            if (Knowledge != null) Knowledge.Changed -= KnowledgeChanged;
            if (Active == this) Active = null;
            Time.timeScale = 1f;
        }

        private void Update()
        {
            if (queuedReset && !interfaceView.IsModal && !Recovering)
            {
                queuedReset = false;
                StartCoroutine(Collapse());
            }
            if (Recovering) return;
            if (Cinematic)
            {
                cinematicElapsed += Time.unscaledDeltaTime;
                var director = tower.FinalChamber.AscentDirector;
                var heart=tower.FinalChamber.Heart;
                if(heart.ControlsDspTimeline && heart.FullWhiteDsp>=0 && !interfaceView.EndingTransitionActive)
                {interfaceView.PrepareAscentEndingCover();interfaceView.PrepareAscentNarrative();}
                bool whiteHoldComplete=heart.ControlsDspTimeline && heart.FullWhiteDsp>=0 && AudioSettings.dspTime-heart.FullWhiteDsp>=BeneathTheVeil.Presentation.AscentTiming.EndingWhiteHold;
                // Actual full coverage, not a planned Timeline timestamp, owns the final hold.
                if (whiteHoldComplete || !heart.ControlsDspTimeline && (cinematicElapsed>=director.duration || director.time>=director.duration-.005))
                {
                    SkipCinematic(true); // Prepare the narrative beneath a continuous white cover before cleanup.
                }
                return;
            }
            if (!HasStarted || interfaceView.IsModal || Travelling || player.Suspended) return;
            if (player.Current != null) interfaceView.TeachEncounter(player.Current);
            if (player.ElixirTargeting.IsAiming) interfaceView.Teach("throw");
            if (player.ElixirTargeting.IsHolding) interfaceView.Teach("pickup");

            // Routes are earned by looking at the local controls in reach, never by scene loading.
            var panel = LocalPanel(CurrentFloor);
            if (panel != null && !Knowledge.Facts.ContainsKey($"e:{CurrentFloor}:1"))
            {
                Vector3 direction = panel.transform.position - player.ViewCamera.transform.position;
                if (direction.magnitude <= player.Reach && Vector3.Angle(player.ViewCamera.transform.forward, direction) < 40f &&
                    !Physics.Raycast(player.ViewCamera.transform.position, direction.normalized, direction.magnitude - 0.05f, 1 << 0, QueryTriggerInteraction.Ignore))
                    ObserveRoutes(CurrentFloor);
            }
        }

        public void NewGame()
        {
            HasStarted = true;
            RemainingLives = MaximumLives;
            Knowledge.Changed -= KnowledgeChanged;
            Knowledge = new KnowledgeDatabase();
            Knowledge.Changed += KnowledgeChanged;
            knownIdentities = 0;
            ResetIdentityTracking();
            Discoveries = new DiscoveryLog();
            Discoveries.Sync(Knowledge, false);
            finalAnnounced = false;
            HasCheckpoint = false; PermanentlyDead = false;
            Apply(initial);
            checkpoint = Capture();
            Knowledge.Visit(CurrentFloor);
            // The interface preserves an existing save after confirming the new run.
            if (!SaveProgress()) Notify("Progress could not be saved", LastSaveError ?? "Checkpoint progress could not be saved.", "warning");
            interfaceView.BeginOpening();
        }

        public void ObserveRoutes(int floor)
        {
            if (Restoring) return;
            Knowledge.ObserveRoutes(floor, rules.Floor(floor).destinations);
            interfaceView.Teach("elevator");
        }

        public void Read(int floor)
        {
            if (Restoring) return;
            Knowledge.Read(floor, rules.Floor(floor).claims);
            interfaceView.Teach("inscription");
        }

        public string InscriptionText(int floor)
        {
            if (!Knowledge.Inscriptions.TryGetValue(floor, out InscriptionClaim[] claims)) return "Unread inscriptions";
            return string.Join("\n\n", claims.Select(c => "\u201C" + c.text + "\u201D"));
        }


        public void Drink(int floor)
        {
            if (Restoring) return;
            bool light = rules.Floor(floor).identity == "Light";
            int before = Vitality;
            Vitality = Mathf.Clamp(Vitality + (light ? rules.restorativeHealing : -rules.poisonDamage), 0, rules.maximumVitality);
            VitalityChanged?.Invoke(new VitalityChange(before,Vitality,light ? VitalityChangeKind.Restorative : VitalityChangeKind.Poison));
            interfaceView.LogAction("flask", $"Drank a {(light ? "restorative" : "poisonous")} elixir · Floor {floor:00}", $"HP {Vitality - before:+0;-0;0} · now {Vitality}/{rules.maximumVitality}",
                light ? GameInterface.ActionHeal : GameInterface.ActionPoison);
            Notify($"Floor {floor:00} · {(light ? "Restorative" : "Poisonous")} elixir", $"HP {Vitality - before:+0;-0;0} · {Vitality}/{rules.maximumVitality}", light ? "heal" : "poison");
            Knowledge.Observe($"i:{floor}", light, $"Drank the local {(light ? "restorative" : "poisonous")} elixir on Floor {floor:00}.");
            Changed?.Invoke();
            // Leave the committing bottle coroutine before resetting it, including a fatal held drink.
            if (Vitality <= 0) queuedReset = true;
        }

        private void ObserveReveal(TowerFloor floor)
        {
            if (Restoring) return;
            Knowledge.Observe($"g:{floor.FloorNumber}", floor.HasSanctuary, $"Saw what lay behind the Wisdom Veil on Floor {floor.Label}.");
            if (!floor.HasSanctuary && !floor.SanctuaryWalled) floor.SetSanctuaryWalled(true, true);
        }

        /// <summary>Behind the still-opaque veil, an empty sector's alcove becomes solid wall and its gates sink away.</summary>
        private void WallEmptySector(WisdomArea area)
        {
            if (Restoring || area == null || area.Floor == null || area.Floor.HasSanctuary) return;
            area.Floor.SetSanctuaryWalled(true, true);
        }

        public void RevealResult(WisdomArea area)
        {
            if (Restoring || area == null) return;
            bool present = area.Floor.HasSanctuary;
            Knowledge.Observe($"g:{area.FloorNumber}", present, $"Elixir impact revealed sanctuary presence on Floor {area.FloorNumber:00}.");
            interfaceView.LogAction("throw", $"Threw an elixir at Floor {area.FloorNumber:00}'s Wisdom Veil", (present ? "Sanctuary found" : "No sanctuary") + $" · thrown from Floor {CurrentFloor:00}", GameInterface.ActionElixir);
            Notify($"Floor {area.FloorNumber:00} · {(present ? "Sanctuary found" : "No sanctuary")}", "Recorded in your journal", "discovery");
            RevealResultMarker.Show(area, present, player.ViewCamera);
        }

        public void ChestOpened(TowerFloor floor)
        {
            if (Restoring || floor == null) return;
            Knowledge.Observe($"g:{floor.FloorNumber}", floor.Chest.Contents != null, $"Opened the chest on Floor {floor.Label}.");
            if (floor.Chest.Contents != null)
                Knowledge.Observe($"n:{floor.FloorNumber}:{floor.Chest.Contents.Definition.DisplayName}", true, $"Identified the gemstone in the open chest on Floor {floor.Label}.");
            interfaceView.LogAction("chest", $"Opened the chest · Floor {floor.FloorNumber:00}",
                floor.Chest.Contents != null ? $"Found the {floor.Chest.Contents.Definition.DisplayName}" : "The chest was empty", floor.Chest.Contents != null ? GameInterface.ActionGem : (Color?)null);
            Notify($"Floor {floor.Label} · {(floor.HasSanctuary ? "Sanctuary found" : "No sanctuary")}", "Chest contents and what lay behind the Wisdom Veil recorded in your journal.", "discovery");
        }

        public void GemCollected(Gemstone gem)
        {
            if (Restoring) return;
            interfaceView.LogAction("gem", $"Collected the {gem.Definition.DisplayName} · Floor {CurrentFloor:00}", "", GameInterface.ActionGem);
            Notify($"{gem.Definition.DisplayName} acquired", "Follow the wisp. Insert the gemstone at this floor's sanctuary before travelling.", "gem");
            interfaceView.Teach("gem");
            Changed?.Invoke();
        }

        public void Recover(Sanctuary sanctuary, bool firstRestoration = false)
        {
            if (Restoring) return;
            int before = Vitality;
            Vitality = rules.maximumVitality;
            VitalityChanged?.Invoke(new VitalityChange(before,Vitality,VitalityChangeKind.Sanctuary));
            // The sanctuary may still be completing its event; its state is already Restored here.
            // this sanctuary becomes the one active checkpoint (even at full HP).
            HasCheckpoint = true;
            checkpoint = Capture();
            if (!SaveProgress()) Notify("Progress could not be saved", LastSaveError ?? "Checkpoint progress could not be saved.", "warning");
            if (firstRestoration) interfaceView.LogAction("gem", $"Restored the sanctuary · Floor {CurrentFloor:00}", $"HP restored to {Vitality}/{rules.maximumVitality} · Checkpoint set", GameInterface.ActionGem);
            else interfaceView.LogAction("heart", $"Rested at the sanctuary · Floor {CurrentFloor:00}", $"HP {Vitality - before:+0;-0;0} · now {Vitality}/{rules.maximumVitality} · Checkpoint set", GameInterface.ActionHeal);
            Notify(firstRestoration ? "Sanctuary restored · Checkpoint set" : $"Checkpoint set · Floor {CurrentFloor:00}", $"HP {Vitality}/{rules.maximumVitality} · Rest at a restored sanctuary any time to recover and set your checkpoint.", "checkpoint");
            interfaceView.Teach("sanctuary");
            if (RestoredCount == 6 && !finalAnnounced)
            {
                finalAnnounced=true;
                Notify("The Tower's Heart stirs", "Six sanctuaries restored. Awaken the Heart on Floor 21.", "milestone");
            }
            Changed?.Invoke();
        }

        public bool CanTravel(int destination, out string reason)
        {
            reason = null;
            if (!HasStarted || Travelling || Cinematic || Restoring || Recovering || interfaceView.IsModal || player.Suspended) reason = "Travel is unavailable right now.";
            else if (!rules.Floor(CurrentFloor).destinations.Contains(destination)) reason = "This elevator does not lead there.";
            else if (player.ElixirTargeting.IsHolding) reason = "Return, drink or throw the elixir first.";
            else if (player.GemCarrier.Carried != null || tower.Floors.Any(f => f.Sanctuary != null && f.Sanctuary.IsRestoring)) reason = "Insert the gemstone at its local sanctuary first.";
            else if (Vector3.Distance(player.transform.position, tower.GetArrivalPoint(CurrentFloor).position) > 1.65f) reason = "Step inside the elevator to travel.";
            return reason == null;
        }

        /// <summary>The next elevator ride would bring HP to zero or below (it then ends in checkpoint recovery).</summary>
        public bool TravelDepletes => Vitality - rules.travelCost <= 0;
        private bool depletionRecovery;

        public bool RequestTravel(int destination)
        {
            // The guided tutorial keeps the player on Floor 01 until it is finished or skipped.
            if (interfaceView != null && interfaceView.GuideActive) return false;
            if (!CanTravel(destination, out string reason))
            {
                Notify("Elevator unavailable", reason, "warning");
                return false;
            }
            ObserveRoutes(CurrentFloor);
            if (TravelDepletes)
            {
                // Low HP: travel is still allowed after a warning; it ends in the existing checkpoint recovery instead.
                interfaceView.ConfirmDepletingTravel(DepleteThroughTravel);
                return false;
            }
            StartCoroutine(Travel(destination));
            return true;
        }

        /// <summary>
        /// Confirmed ride with too little HP: the cost is deducted (no elevator journey plays), then the regular collapse /
        /// checkpoint recovery runs. Sanctuaries restored so far are always part of the latest checkpoint (each restoration
        /// saves one), and all knowledge is kept; HP returns to full.
        /// </summary>
        private void DepleteThroughTravel()
        {
            int before = Vitality;
            Vitality = Mathf.Max(0, Vitality - rules.travelCost);
            VitalityChanged?.Invoke(new VitalityChange(before, Vitality, VitalityChangeKind.Depletion));
            Changed?.Invoke();
            depletionRecovery = true;
            queuedReset = true;
        }

        private IEnumerator Travel(int destination)
        {
            Travelling = true;
            player.CancelInteractions();
            player.Suspended = true;
            player.Controller.WalkingLocked = true;
            int source = CurrentFloor;
            Transform from = tower.GetArrivalPoint(source), to = tower.GetArrivalPoint(destination);
            ElevatorDoors sourceDoors = Doors(source), targetDoors = Doors(destination);
            sourceDoors.TravelLocked = true;
            targetDoors.TravelLocked = true;
            sourceDoors.SetOpen(false);
            targetDoors.SetOpen(false);
            Changed?.Invoke();
            // Doors close and the view fades to black, the start number holds, the reel rolls for a time
            // scaled to the distance, and the destination holds (see GameInterface.TravelReel).
            int distance = Mathf.Abs(destination - source);
            float closing = rules.travelDuration * 0.31f, middle = GameInterface.TravelRollDuration(distance);
            interfaceView.BeginTravelReel(source, destination, closing, middle);
            yield return new WaitForSeconds(closing + GameInterface.TravelHoldStart);
            for (float t = 0; t < middle; t += Time.deltaTime)
            {
                int displayed = Mathf.RoundToInt(Mathf.Lerp(source, destination, GameInterface.TravelRollEase(t / middle, distance)));
                LocalPanel(source).ShowIndicator(displayed, destination > source ? "DESCENDING" : "ASCENDING");
                yield return null;
            }
            // Sample the pose at the moment of repositioning, not when travel began: the player may keep
            // looking around while the doors close, and the ride should feel like the same cabin moving.
            Vector3 offset = from.InverseTransformPoint(player.transform.position);
            offset.x = Mathf.Clamp(offset.x, -0.7f, 0.7f);
            offset.y = 0f;
            offset.z = Mathf.Clamp(offset.z, -0.55f, 0.4f);
            float yaw = Mathf.DeltaAngle(from.eulerAngles.y, player.transform.eulerAngles.y) + to.eulerAngles.y;
            player.Controller.Teleport(to.TransformPoint(offset), yaw, true);
            CurrentFloor = destination;
            interfaceView.RecordArrival(source,destination);
            interfaceView.LogAction("elevator", $"Travelled from Floor {source:00} to Floor {destination:00}", $"Current HP reduced by {rules.travelCost}", GameInterface.ActionTravel);
            Physics.SyncTransforms();
            LocalPanel(source).ShowIndicator(source, "FLOOR");
            LocalPanel(destination).ShowIndicator(destination, "FLOOR");
            Knowledge.Visit(destination);
            yield return new WaitForSeconds(GameInterface.TravelHoldEnd);
            // Arrival: the one Vitality deduction, synchronised with the returning view and the
            // motion-sickness effect it starts.
            int before = Vitality;
            Vitality -= rules.travelCost;
            VitalityChanged?.Invoke(new VitalityChange(before,Vitality,VitalityChangeKind.Travel));
            Changed?.Invoke();
            targetDoors.SetOpen(true);
            yield return new WaitForSeconds(rules.travelDuration * 0.33f);
            sourceDoors.TravelLocked = false;
            targetDoors.TravelLocked = false;
            player.Controller.WalkingLocked = false;
            player.Suspended = false;
            Travelling = false;
            Changed?.Invoke();
        }

        private ElevatorPanel LocalPanel(int floor) => tower.GetArrivalPoint(floor).parent.GetComponentInChildren<ElevatorPanel>(true);
        private ElevatorDoors Doors(int floor) => tower.GetArrivalPoint(floor).parent.GetComponentInChildren<ElevatorDoors>(true);

        public void ResetCheckpoint()
        {
            if (Travelling || Cinematic || Recovering || PermanentlyDead || !HasCheckpoint) return;
            RemainingLives = Mathf.Max(0, RemainingLives - 1);
            Changed?.Invoke();
            if (RemainingLives == 0)
            {
                PermanentlyDead = true;
                HasStarted = false;
                SaveGame.Delete();
                interfaceView.GameOver("Your lives were exhausted through checkpoint restarts. Your journey ends here.");
                return;
            }
            RestoreCheckpointState("Restarted from your checkpoint · 1 life used");
            if (!SaveProgress()) Notify("Progress could not be saved", LastSaveError ?? "Remaining lives could not be saved.", "warning");
        }

        private void RestoreCheckpointState(string reason = null)
        {
            interfaceView.LogAction("flag", $"Returned to your checkpoint · Floor {checkpoint.floor:00}",
                reason ?? (depletionRecovery ? "The elevator ride depleted your HP" : "Your HP ran out"), GameInterface.ActionCheckpoint);
            int before = Vitality;
            interfaceView.ClearNotifications();
            Apply(checkpoint);
            VitalityChanged?.Invoke(new VitalityChange(before,Vitality,VitalityChangeKind.Checkpoint));
            Notify("Returned to your checkpoint", "Physical progress restored. All earned knowledge and notes retained.", "reset");
            interfaceView.Teach("reset");
        }

        private IEnumerator Collapse()
        {
            Recovering = true;
            player.CancelInteractions();
            player.ElixirTargeting.CancelHold();
            player.Suspended = true;
            player.Controller.ControlsEnabled = false;
            RemainingLives = Mathf.Max(0, RemainingLives - 1);
            Changed?.Invoke();
            // A fall without a checkpoint is permanent regardless of the remaining lives.
            if (!HasCheckpoint) { yield return PermanentDeath(); yield break; }
            if (RemainingLives == 0)
            {
                yield return PermanentDeath("You have died three times. Your journey ends here.");
                yield break;
            }
            interfaceView.CollapseStarted();
            // fade to black with the message (0.5 s), hold it on solid black (1.5 s), fade out (0.5 s).
            for (float t = 0; t < GameInterface.CollapseFadeIn; t += Time.unscaledDeltaTime)
            { interfaceView.CollapseAlpha = Mathf.SmoothStep(0, 1, t / GameInterface.CollapseFadeIn); yield return null; }
            interfaceView.CollapseAlpha = 1;
            player.Fader.SetInstant(Color.black, 1);
            float heldFrom = Time.unscaledTime;
            RestoreCheckpointState();
            depletionRecovery = false;
            // Respawn at the checkpoint with full HP.
            if (Vitality < rules.maximumVitality)
            {
                int restoredFrom = Vitality; Vitality = rules.maximumVitality;
                VitalityChanged?.Invoke(new VitalityChange(restoredFrom, Vitality, VitalityChangeKind.Checkpoint));
                Changed?.Invoke();
            }
            if (!SaveProgress()) Notify("Progress could not be saved", LastSaveError ?? "Remaining lives could not be saved.", "warning");
            while (Time.unscaledTime - heldFrom < GameInterface.CollapseHold) yield return null;
            player.Fader.SetInstant(Color.black, 0);
            for (float t = 0; t < GameInterface.CollapseFadeOut; t += Time.unscaledDeltaTime)
            { interfaceView.CollapseAlpha = 1 - Mathf.SmoothStep(0, 1, t / GameInterface.CollapseFadeOut); yield return null; }
            interfaceView.CollapseAlpha = 0;
            Recovering = false;
            interfaceView.Close();
        }

        /// <summary>Tests and debug tools: make the current state the checkpoint, as resting at a sanctuary would.</summary>
        public void SetCheckpointForTesting() { HasCheckpoint = true; checkpoint = Capture(); Changed?.Invoke(); }
        /// <summary>Test-only physical restore that does not simulate a player's manual restart.</summary>
        public void RestoreCheckpointForTesting()
        {
            if (HasCheckpoint && checkpoint != null && !Recovering && !PermanentlyDead)
                RestoreCheckpointState("Restored checkpoint for testing");
        }

        /// <summary>
        /// A permanent death. The depletion screen plays (fade in, hold), then Game Over. The
        /// current run save is removed so Continue cannot revive it; only New Game or the Main Menu remain.
        /// </summary>
        private IEnumerator PermanentDeath(string reason = null)
        {
            PermanentlyDead = true;
            depletionRecovery = false;
            interfaceView.LogAction("flag", $"Your journey ended · Floor {CurrentFloor:00}",
                reason ?? (!HasCheckpoint ? "HP ran out with no checkpoint set" : "Your last life was lost"), GameInterface.ActionCheckpoint);
            interfaceView.CollapseStarted(true, reason);
            for (float t = 0; t < GameInterface.CollapseFadeIn; t += Time.unscaledDeltaTime)
            { interfaceView.CollapseAlpha = Mathf.SmoothStep(0, 1, t / GameInterface.CollapseFadeIn); yield return null; }
            interfaceView.CollapseAlpha = 1;
            player.Fader.SetInstant(Color.black, 1);
            SaveGame.Delete();
            float heldFrom = Time.unscaledTime;
            while (Time.unscaledTime - heldFrom < GameInterface.CollapseHold) yield return null;
            HasStarted = false;
            Recovering = false;
            interfaceView.GameOver(reason);
        }

        private Snapshot Capture() => new Snapshot
        {
            floors = tower.Floors.Select(f => new FloorSnapshot
            {
                floor = f.FloorNumber, chest = f.Chest.IsOpen, veil = f.WisdomArea.IsRevealed,
                consumed = f.ElixirStand.IsConsumed, collected = f.Chest.Contents != null && f.Chest.Contents.IsCollected,
                restored = f.Sanctuary != null && f.Sanctuary.IsRestored, gates = f.SectorGates.IsOpen || f.SectorGates.IsOpening
            }).ToArray(),
            position = player.transform.position, yaw = player.transform.eulerAngles.y, pitch = player.Controller.Pitch,
            floor = CurrentFloor, hp = Vitality,
            heldElixir = player.ElixirTargeting.IsHolding ? player.ElixirTargeting.CurrentFloor() : 0,
            heldGem = player.GemCarrier.Carried != null ? player.GemCarrier.Carried.Definition.HomeFloor : 0
        };

        private void Apply(Snapshot snapshot)
        {
            Restoring = true;
            queuedReset = false;
            player.CancelInteractions();
            player.ElixirTargeting.ResetCarry();
            player.GemCarrier.Release();
            foreach (ElixirProjectile projectile in FindObjectsByType<ElixirProjectile>(FindObjectsSortMode.None)) Destroy(projectile.gameObject);
            foreach (RevealResultMarker marker in FindObjectsByType<RevealResultMarker>(FindObjectsSortMode.None)) Destroy(marker.gameObject);
            foreach (FloorSnapshot state in snapshot.floors)
            {
                TowerFloor floor = tower.GetFloor(state.floor);
                floor.GemGuidance.Stop();
                floor.Chest.RestoreState(state.chest, state.collected);
                floor.ElixirStand.RestoreState(state.consumed);
                if (state.veil) floor.WisdomArea.RevealInstant(); else floor.WisdomArea.ResetPreview();
                if (floor.Sanctuary != null)
                {
                    if (state.restored) floor.Sanctuary.RestoreInstant(); else floor.Sanctuary.ResetPreview();
                    tower.FinalChamber?.GetMonument(floor.Gemstone)?.SetIlluminated(state.restored, false);
                }
                if (state.gates) floor.SectorGates.OpenInstant(); else floor.SectorGates.ResetPreview();
                floor.SetSanctuaryWalled(state.veil);
                Doors(state.floor).TravelLocked = false;
                Doors(state.floor).SetOpen(false);
            }
            Vitality = snapshot.hp;
            CurrentFloor = snapshot.floor;
            player.Controller.Teleport(snapshot.position, snapshot.yaw);
            player.Controller.SetPitch(snapshot.pitch);
            player.Controller.WalkingLocked = false;
            player.Suspended = false;
            player.PromptUI.HideReading();
            if (snapshot.heldElixir > 0) player.ElixirTargeting.PickUp(tower.GetFloor(snapshot.heldElixir).ElixirStand);
            if (snapshot.heldGem > 0) tower.GetFloor(snapshot.heldGem).Chest.Contents.RestoreCarried(player.GemCarrier);
            Physics.SyncTransforms();
            Restoring = false;
            KnowledgeChanged();
            Changed?.Invoke();
        }

        private void KnowledgeChanged()
        {
            if (tower == null) return;
            foreach (TowerFloor floor in tower.Floors)
            {
                KnowledgeState identity = Knowledge.Identity(floor.FloorNumber);
                bool newly = identity != KnowledgeState.Unknown && identifiedFloors.Add(floor.FloorNumber);
                // Identifying the floor the player stands on is a revelation (elixir or deduction alike);
                // floors identified elsewhere, revisits and restores update silently.
                bool reveal = newly && floor.FloorNumber == CurrentFloor && HasStarted && !Restoring && !Travelling;
                floor.KnowledgeView.SetState(identity, reveal, false);
                floor.InscriptionTablet.RefreshPresentation();
                if (reveal)
                {
                    interfaceView?.RevealFloorIdentity(floor.FloorNumber, identity == KnowledgeState.ConfirmedLight, floor.KnowledgeView.RevealSoundFor(identity));
                }
            }
            player.PromptUI.RefreshInscription();
            int count = Knowledge.Facts.Count(f => f.Key.StartsWith("i:"));
            // New identities are announced by "Wisdom deepens" (and, for the current floor, the revelation).
            if (count > knownIdentities && HasStarted && !Restoring) interfaceView?.Teach("deduction");
            bool announce = HasStarted && !Restoring;
            var discovered = Discoveries.Sync(Knowledge, announce);
            if (announce && discovered.Count > 0) interfaceView?.AnnounceDiscoveries(discovered);
            knownIdentities = count;
            Changed?.Invoke();
        }

        /// <summary>Marks every currently identified floor as known, without revelations (new game, load).</summary>
        private void ResetIdentityTracking()
        {
            identifiedFloors.Clear();
            if (tower == null || Knowledge == null) return;
            foreach (TowerFloor floor in tower.Floors)
                if (Knowledge.Identity(floor.FloorNumber) != KnowledgeState.Unknown) identifiedFloors.Add(floor.FloorNumber);
        }

        /// <summary>The ascent Timeline starts after the pre-cutscene fade: its completion clock starts here.</summary>
        public void CinematicPlaybackStarted() { cinematicElapsed = 0; CinematicPlaying = true; }
        /// <summary>the cinematic has faded in and its Timeline is playing (Skip Cutscene may appear).</summary>
        public bool CinematicPlaying { get; private set; }

        /// <summary>
        /// Skip Cutscene, under a black screen. The Timeline stops, the Heart's particles, camera offsets
        /// and sounds stop, the cinematic audio stops, and the ending narrative starts exactly as after a full playback
        /// (completion is registered the same way).
        /// </summary>
        public void SkipCinematic(bool smoothEnding=false)
        {
            if (!Cinematic) return;
            if(smoothEnding && !interfaceView.EndingTransitionActive)
            {interfaceView.PrepareAscentEndingCover();interfaceView.PrepareAscentNarrative();}
            if(!smoothEnding && interfaceView.EndingTransitionActive)interfaceView.CancelAscentEndingPreparation();
            var chamber = tower.FinalChamber;
            var director = chamber.AscentDirector;
            director.Stop();
            // The cinematic camera is switched off explicitly (whatever the activation track's post-playback state), so
            // nothing keyed to it (the Heart, the seal) resumes behind the ending.
            foreach (var cam in chamber.GetComponentsInChildren<Camera>(true))
                if (cam.name.Contains("Cinematic")) cam.gameObject.SetActive(false);
            if (chamber.Heart != null) chamber.Heart.StopCinematic();
            var audio = director.GetComponent<AudioSource>(); if (audio != null) audio.Stop();
            Cinematic = false; CinematicPlaying = false;
            interfaceView.Ending();
            if(smoothEnding)interfaceView.RevealPreparedAscentEnding();
        }

        public bool BeginAscent()
        {
            if (Cinematic || CurrentFloor != 21 || RestoredCount != 6) return false;
            Cinematic = true; CinematicPlaying = false;
            cinematicElapsed = 0;
            player.CancelInteractions();
            player.Controller.ControlsEnabled = false;
            interfaceView.CinematicStarted();
            interfaceView.LogAction("gem", "Awakened the Tower's Heart · Floor 21", "All six sanctuaries restored");
            return true;
        }

        /// <summary>
        /// Writes the latest physical checkpoint together with all knowledge earned so far, including discoveries
        /// made after that checkpoint. Physical progress since the checkpoint is intentionally not saved.
        /// </summary>
        public bool SaveProgress()
        {
            if (!HasStarted || checkpoint == null) { LastSaveError = "There is no game in progress to save."; return false; }
            var data = new SaveData
            {
                savedAt = DateTime.Now.ToString("o"),
                restored = CheckpointRestoredCount,
                checkpoint = checkpoint,
                knowledge = Knowledge.Export(),
                unseenDiscoveries = Discoveries.ExportUnseen(),
                tutorialPage = interfaceView != null ? interfaceView.GuideSaveValue : 0,
                tutorialLayoutVersion = GameInterface.GuideLayoutVersion,
                hasCheckpoint = HasCheckpoint,
                remainingLives = RemainingLives
            };
            bool saved = SaveGame.Write(data, out string error);
            LastSaveError = error;
            return saved;
        }

        /// <summary>
        /// Loads the saved checkpoint and knowledge. Validates everything against this tower before changing any
        /// state, so a missing, invalid or tampered save leaves the current session untouched and returns false.
        /// </summary>
        public bool LoadSaved()
        {
            SaveData data = SaveGame.Read(out string error);
            if (data == null) { LastSaveError = error ?? "No saved progress was found."; return false; }
            string problem = Validate(data.checkpoint);
            KnowledgeDatabase restored = null;
            if (problem == null)
            {
                try { restored = KnowledgeDatabase.Import(data.knowledge); }
                catch (Exception exception) when (exception is InvalidOperationException || exception is FormatException || exception is ArgumentException)
                { problem = "The saved journal is inconsistent: " + exception.Message; }
            }
            if (problem != null)
            {
                SaveGame.Quarantine(problem);
                LastSaveError = problem;
                return false;
            }
            HasStarted = true;
            PermanentlyDead = false;
            RemainingLives = data.remainingLives;
            HasCheckpoint = data.hasCheckpoint || data.checkpoint.floors.Any(f => f.restored);
            Knowledge.Changed -= KnowledgeChanged;
            Knowledge = restored;
            Knowledge.Changed += KnowledgeChanged;
            knownIdentities = Knowledge.Facts.Count(f => f.Key.StartsWith("i:"));
            ResetIdentityTracking();
            Discoveries = DiscoveryLog.Import(Knowledge, null, data.unseenDiscoveries);
            finalAnnounced = data.checkpoint.floors.Count(f => f.restored) == 6;
            interfaceView.ClearNotifications();
            Apply(data.checkpoint);
            checkpoint = data.checkpoint;
            Knowledge.Visit(CurrentFloor);
            interfaceView?.RestoreGuide(data.tutorialPage, data.tutorialLayoutVersion);
            LastSaveError = null;
            return true;
        }

        private string Validate(Snapshot snapshot)
        {
            if (snapshot == null || snapshot.floors == null) return "The saved checkpoint is incomplete.";
            if (snapshot.floors.Length != tower.Floors.Count || snapshot.floors.Select(f => f?.floor ?? 0).Distinct().Count() != tower.Floors.Count
                || snapshot.floors.Any(f => f == null || tower.GetFloor(f.floor) == null))
                return "The saved checkpoint does not match this tower.";
            if (snapshot.floor < 1 || snapshot.floor > 21 || snapshot.hp <= 0 || snapshot.hp > rules.maximumVitality)
                return "The saved checkpoint has invalid values.";
            Vector3 p = snapshot.position;
            if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) || float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z)
                || float.IsNaN(snapshot.yaw) || float.IsNaN(snapshot.pitch))
                return "The saved position is invalid.";
            if (snapshot.heldElixir < 0 || snapshot.heldElixir > 21 || (snapshot.heldElixir > 0 && tower.GetFloor(snapshot.heldElixir) == null))
                return "The saved elixir is invalid.";
            if (snapshot.heldGem < 0 || (snapshot.heldGem > 0 && tower.GetFloor(snapshot.heldGem)?.Chest?.Contents == null))
                return "The saved gemstone is invalid.";
            foreach (var state in snapshot.floors)
                if (state.restored && tower.GetFloor(state.floor).Sanctuary == null) return "The saved sanctuaries do not match this tower.";
            return null;
        }

        public void Notify(string title, string body = "", string kind = "discovery") => interfaceView?.Notify(title, body, kind);
    }
}
