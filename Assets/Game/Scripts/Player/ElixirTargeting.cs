using System.Collections;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BeneathTheVeil.Player
{
    /// <summary>
    /// Carrying an Elixir of Truth after picking it up from its stand (Q). Picking up is reversible:
    /// while holding the vial the player walks and sprints freely and can
    ///  - aim across the shaft and hold the throw button (left mouse) to throw it at a veiled Wisdom Area,
    ///  - hold E (when not looking at another object) to drink it from the hand,
    ///  - look at its stand and press Q to put it back,
    ///  - press the cancel button (right mouse) to abandon a throw or drink in progress.
    /// Only a completed throw or drink consumes the elixir. Elixirs never leave their floor: elevator
    /// buttons refuse while one is held, and if the player leaves the floor by any other means the
    /// vial returns to its stand.
    ///
    /// Targeting: the veiled Wisdom Area closest to the view direction that is within range and actually
    /// visible becomes the target (highlighted, with a large floor label), so no precise aim or throwing
    /// strength is needed. Range is counted in floors above/below (default ±1). The player's own floor
    /// and Floor 21 are never targets (Floor 21 has no Wisdom Area).
    /// </summary>
    public class ElixirTargeting : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInteractor interactor;
        [SerializeField] private Camera viewCamera;
        [Tooltip("Set by the scene builder: used to know which floor the player stands on.")]
        [SerializeField] private Tower tower;
        [SerializeField] private GameObject heldBottle;
        [SerializeField] private Transform throwOrigin;
        [SerializeField] private ElixirProjectile projectilePrefab;
        [SerializeField] private InputActionReference throwAction;
        [SerializeField] private InputActionReference cancelAction;
        [Tooltip("Key held to drink the carried elixir (E).")]
        [SerializeField] private InputActionReference drinkAction;

        [Header("Targeting rules (provisional)")]
        [Tooltip("How many floors above or below can be targeted.")]
        [SerializeField, Range(1, 3)] private int floorRange = 1;
        [Tooltip("A target counts as aimed at when it is within this angle of the view centre.")]
        [SerializeField, Range(2f, 40f)] private float maxAimAngle = 14f;
        [SerializeField, Min(1f)] private float maxDistance = 25f;
        [Tooltip("Geometry that blocks sight (architecture). Railings and veils should not be included.")]
        [SerializeField] private LayerMask occluderMask = 1;

        [Header("Confirmation")]
        [Tooltip("Seconds the throw button (left mouse) must be held to confirm a throw.")]
        [SerializeField, Min(0f)] private float throwHoldDuration = 0.5f;
        [Tooltip("Seconds E must be held to drink the carried elixir.")]
        [SerializeField, Min(0f)] private float drinkHoldDuration = 0.8f;

        private const int ThrowSlot = 0, DrinkSlot = 1;

        /// <summary>Optional guided-tutorial restriction: which Wisdom Veils may be targeted. Null allows all.</summary>
        public static System.Func<WisdomArea, bool> ThrowGate;
        /// <summary>Optional guided-tutorial restriction: whether the held elixir may be drunk. Null allows it.</summary>
        public static System.Func<bool> DrinkGate;

        private static bool CanDrink => DrinkGate == null || DrinkGate();

        private ElixirStand source;
        private int sourceFloor;
        private WisdomArea target;
        private Vector3 targetPoint;
        private int startFrame;
        private bool drinking;
        private bool targetingCancelled;
        private readonly HoldInteraction hold = new HoldInteraction();

        /// <summary>True while the player carries an unused elixir.</summary>
        public bool IsHolding { get; private set; }
        /// <summary>True while holding the elixir with a valid target in view.</summary>
        public bool IsAiming => IsHolding && target != null;
        public ElixirStand HeldFrom => source;
        public WisdomArea CurrentTarget => target;
        public HoldInteraction Hold => hold;
        public float DrinkHoldDuration => drinkHoldDuration;

        public float ThrowHoldDuration
        {
            get => throwHoldDuration;
            set => throwHoldDuration = Mathf.Max(0f, value);
        }

        public int FloorRange
        {
            get => floorRange;
            set => floorRange = 1;
        }

        private void OnEnable()
        {
            throwAction.action.Enable();
            cancelAction.action.Enable();
            drinkAction.action.Enable();
        }

        /// <summary>Takes the vial from its stand into the hand (not consumed).</summary>
        public void PickUp(ElixirStand stand)
        {
            if (IsHolding || drinking || stand == null || !stand.IsAvailable)
            {
                return;
            }

            source = stand;
            sourceFloor = tower.GetFloorNumberAt(stand.transform.position);
            stand.PickUp();
            IsHolding = true;
            targetingCancelled = false;
            startFrame = Time.frameCount;
            heldBottle.SetActive(true);
            hold.Cancel();
        }

        /// <summary>Puts the carried vial back on its stand (not consumed).</summary>
        public void PutBack()
        {
            if (!IsHolding)
            {
                return;
            }

            source.PutBack();
            End();
        }

        /// <summary>Drinks the carried vial: it is lifted to the lips, then the stand plays the drink effect.</summary>
        public void DrinkHeld()
        {
            if (!IsHolding || drinking)
            {
                return;
            }

            StartCoroutine(DrinkRoutine(source));
        }

        private void Update()
        {
            if (!interactor.Controller.ControlsEnabled || (GameSession.Active != null && (GameSession.Active.Travelling || GameSession.Active.Interface.IsModal)))
            {
                hold.Cancel();
                SetTarget(null);
                return;
            }
            if (!IsHolding || drinking || Time.frameCount == startFrame)
            {
                SetTarget(null);
                return;
            }

            // Elixirs stay on their floor (e.g. after debug travel the vial is returned automatically).
            if (CurrentFloor() != sourceFloor)
            {
                PutBack();
                interactor.PromptUI.ShowToast("The elixir returned to its stand.");
                return;
            }

            bool free = interactor.Current == null && !interactor.Hold.IsHolding && !interactor.Suspended
                        && !interactor.PromptUI.IsReading && interactor.Controller.ControlsEnabled;
            WisdomArea candidate=free ? FindBestTarget(out targetPoint) : null;
            if(targetingCancelled)
            {
                if(candidate==null || throwAction.action.WasPressedThisFrame()) targetingCancelled=false;
                else candidate=null;
            }
            SetTarget(candidate);

            if (cancelAction.action.WasPressedThisFrame())
            {
                hold.Cancel();
                targetingCancelled=true;
                SetTarget(null);
                if(free) ShowHeldActions();
                return;
            }

            if (hold.IsHolding)
            {
                bool throwing = hold.Slot == ThrowSlot;
                bool keyHeld = throwing ? throwAction.action.IsPressed() : drinkAction.action.IsPressed();
                object stillLookedAt = throwing ? target : (free ? source : null);
                if (hold.Tick(stillLookedAt, keyHeld, Time.deltaTime, out object confirmed))
                {
                    if (throwing) Throw((WisdomArea)confirmed);
                    else DrinkHeld();
                    return;
                }
            }
            else if (free && throwAction.action.WasPressedThisFrame() && target != null)
            {
                if (throwHoldDuration <= 0f) { Throw(target); return; }
                hold.Begin(target, ThrowSlot, throwHoldDuration);
            }
            else if (free && CanDrink && drinkAction.action.WasPressedThisFrame())
            {
                if (drinkHoldDuration <= 0f) { DrinkHeld(); return; }
                hold.Begin(source, DrinkSlot, drinkHoldDuration);
            }

            if (free)
            {
                ShowHeldActions();
            }
        }

        private void Throw(WisdomArea area)
        {
            Launch(area, targetPoint);
            source.MarkThrown();
            End();
        }

        /// <summary>HUD while carrying: throw (when a target is in view) and drink, with their hold rings.</summary>
        private void ShowHeldActions()
        {
            interactor.PromptUI.ShowPrompt(target!=null?"Right-click to cancel the throw":null);
            ActionHint? drink = CanDrink ? new ActionHint("E", "Drink", drinkHoldDuration > 0f) : (ActionHint?)null;
            if (target != null)
            {
                interactor.PromptUI.ShowActions("Elixir (held)", new ActionHint("Left-click", $"Hold left-click to throw at Floor {target.FloorNumber:00}", throwHoldDuration > 0f), drink);
            }
            else
            {
                interactor.PromptUI.ShowActions("Elixir (held)", drink, null);
            }

            int slot = -1;
            if (hold.IsHolding)
            {
                slot = hold.Slot == ThrowSlot ? 0 : (target != null ? 1 : 0);
            }

            interactor.PromptUI.SetHoldProgress(slot, hold.Progress);
        }

        private IEnumerator DrinkRoutine(ElixirStand stand)
        {
            drinking = true;
            hold.Cancel();
            SetTarget(null);
            interactor.Suspended = true;
            Transform bottle = heldBottle.transform;
            Vector3 startPosition = bottle.localPosition;
            Quaternion startRotation = bottle.localRotation;
            var lipPosition = new Vector3(0f, -0.1f, 0.3f);
            Quaternion tipped = Quaternion.Euler(-70f, 0f, 0f);
            float duration = Mathf.Max(0.3f, stand.DrinkDuration);
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / duration);
                bottle.localPosition = Vector3.Lerp(startPosition, lipPosition, k);
                bottle.localRotation = Quaternion.Slerp(startRotation, tipped, k);
                yield return null;
            }

            stand.CompleteHeldDrink(interactor);
            bottle.localPosition = startPosition;
            bottle.localRotation = startRotation;
            drinking = false;
            interactor.Suspended = false;
            End();
        }

        /// <summary>Debug helper: throws straight at an area if it is a valid, visible target.</summary>
        public bool TryThrowAt(WisdomArea area)
        {
            if (!IsValidTarget(area, CurrentFloor()) || !TryGetVisiblePoint(area, out Vector3 point, out _))
            {
                return false;
            }

            Launch(area, point);
            return true;
        }

        public int CurrentFloor() => tower.GetFloorNumberAt(transform.position);

        public bool IsValidTarget(WisdomArea area, int fromFloor)
        {
            if (area == null || area.FloorNumber == 21) return false;
            int distance = Mathf.Abs(area.FloorNumber - fromFloor);
            int range = GameSession.Active != null ? GameSession.Active.Rules.throwRange : 1;
            return area.IsTargetable && distance == range;
        }

        /// <summary>
        /// Finds the target point on <paramref name="area"/> nearest the view centre that has a clear
        /// line of sight from the camera. Returns false if none of its points is visible.
        /// </summary>
        public bool TryGetVisiblePoint(WisdomArea area, out Vector3 point, out float angle)
        {
            Vector3 eye = viewCamera.transform.position;
            point = default;
            angle = float.MaxValue;
            foreach (Transform sample in area.TargetPoints)
            {
                Vector3 toPoint = sample.position - eye;
                float distance = toPoint.magnitude;
                if (distance > maxDistance)
                {
                    continue;
                }

                bool blocked = Physics.Raycast(eye, toPoint / distance, distance - 0.05f, occluderMask, QueryTriggerInteraction.Ignore);
                if (blocked)
                {
                    continue;
                }

                float sampleAngle = Vector3.Angle(viewCamera.transform.forward, toPoint);
                if (sampleAngle < angle)
                {
                    angle = sampleAngle;
                    point = sample.position;
                }
            }

            return angle < float.MaxValue;
        }

        private WisdomArea FindBestTarget(out Vector3 bestPoint)
        {
            int floor = CurrentFloor();
            WisdomArea best = null;
            float bestAngle = maxAimAngle;
            bestPoint = default;
            foreach (WisdomArea area in WisdomArea.All)
            {
                if (!IsValidTarget(area, floor) || (ThrowGate != null && !ThrowGate(area)) || !TryGetVisiblePoint(area, out Vector3 point, out float angle))
                {
                    continue;
                }

                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = area;
                    bestPoint = point;
                }
            }

            return best;
        }

        private void SetTarget(WisdomArea newTarget)
        {
            if (newTarget == target)
            {
                return;
            }

            if (target != null)
            {
                target.SetHighlighted(false);
            }

            target = newTarget;
            if (target != null)
            {
                target.SetHighlighted(true);
                interactor.PromptUI.SetTargetLabel($"Floor {target.FloorNumber:00} · Wisdom Veil");
            }
            else
            {
                interactor.PromptUI.SetTargetLabel(null);
            }
        }

        private void Launch(WisdomArea area, Vector3 point)
        {
            ElixirProjectile projectile = Instantiate(projectilePrefab, throwOrigin.position, throwOrigin.rotation);
            projectile.Launch(point, area, () =>
            {
                // The veil dissolves in place; deduction feedback is the Journal icon pulse, not motes flying to the player.
                area.Reveal(null);
                GameSession.Active?.RevealResult(area);
            });
        }

        public void CancelHold()
        {
            hold.Cancel();
            SetTarget(null);
        }

        public void ResetCarry()
        {
            StopAllCoroutines();
            drinking = false;
            if (IsHolding && source != null && !source.IsConsumed) source.PutBack();
            heldBottle.transform.localPosition = new Vector3(0.24f, -0.3f, 0.45f);
            heldBottle.transform.localRotation = Quaternion.Euler(-12f, -10f, 8f);
            End();
        }

        private void End()
        {
            hold.Cancel();
            SetTarget(null);
            IsHolding = false;
            source = null;
            heldBottle.SetActive(false);
            interactor.PromptUI.ClearPrompt();
            interactor.PromptUI.SetTargetLabel(null);
        }
    }
}
