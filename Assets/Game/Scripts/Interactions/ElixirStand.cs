using System;
using System.Collections;
using BeneathTheVeil.Player;
using UnityEngine;
using UnityEngine.Events;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// Stand holding this floor's Elixir of Truth. Every unused elixir looks identical, whatever
    /// its floor. F picks up or returns the local elixir, which can be thrown at a nearby veil
    /// or drunk while held. The stand owns its presentation and consumption state, then raises
    /// <see cref="Drunk"/>; GameSession resolves floor identity and HP consequences.
    /// </summary>
    public class ElixirStand : Interactable
    {
        private enum ElixirState { Available, InUse, Consumed }

        [SerializeField] private Transform bottle;
        [SerializeField] private AudioSource effectAudio;
        [SerializeField] private AudioClip drinkSound;
        [SerializeField, Min(0.2f)] private float drinkDuration = 1.3f;
        [SerializeField] private AnimationCurve drinkCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] private Color drinkFlashColor = new Color(0.85f, 0.75f, 1f);
        [SerializeField] private UnityEvent onDrunk;

        private ElixirState state = ElixirState.Available;
        private Vector3 bottleLocalPosition;
        private Quaternion bottleLocalRotation;
        private Vector3 bottleLocalScale;

        /// <summary>Raised after the drinking effect has finished.</summary>
        public event Action<ElixirStand> Drunk;

        public bool IsAvailable => state == ElixirState.Available;
        public bool IsConsumed => state == ElixirState.Consumed;

        public override string GetDisplayName(PlayerInteractor interactor)
        {
            var session = BeneathTheVeil.Environment.GameSession.Active;
            var floor = GetComponentInParent<BeneathTheVeil.Environment.TowerFloor>();
            if (session == null || floor == null) return base.GetDisplayName(interactor);
            var identity = session.Knowledge.Identity(floor.FloorNumber);
            return identity == BeneathTheVeil.Data.KnowledgeState.Unknown ? "Elixir · effect unknown" :
                identity == BeneathTheVeil.Data.KnowledgeState.ConfirmedLight ? $"Restorative elixir · +{session.Rules.restorativeHealing} HP" : $"Poisonous elixir · −{session.Rules.poisonDamage} HP";
        }

        private static bool IsHeldBy(PlayerInteractor interactor, ElixirStand stand) =>
            interactor.ElixirTargeting != null && interactor.ElixirTargeting.IsHolding && interactor.ElixirTargeting.HeldFrom == stand;

        private void Awake()
        {
            bottleLocalPosition = bottle.localPosition;
            bottleLocalRotation = bottle.localRotation;
            bottleLocalScale = bottle.localScale;
        }

        /// <summary>
        /// Usable while its elixir stands on it, or while the player holds this stand's elixir (to put it
        /// back or drink it). While holding an elixir, other stands are ignored.
        /// </summary>
        public override bool CanInteract(PlayerInteractor interactor)
        {
            if (!base.CanInteract(interactor)) return false;
            bool holdingAny = interactor.ElixirTargeting != null && interactor.ElixirTargeting.IsHolding;
            return holdingAny ? IsHeldBy(interactor, this) : IsAvailable;
        }

        public override string GetSecondaryPrompt(PlayerInteractor interactor) => IsHeldBy(interactor, this) ? "Return" : "Pick up";
        public override string GetPrimaryPrompt(PlayerInteractor interactor) => IsHeldBy(interactor,this) ? "Drink" : null;
        public override float GetPrimaryHoldDuration(PlayerInteractor interactor) => interactor.ElixirTargeting.DrinkHoldDuration;

        /// <summary>E only drinks this elixir after it has been picked up.</summary>
        public override void Interact(PlayerInteractor interactor)
        {
            if (IsHeldBy(interactor, this))
            {
                interactor.ElixirTargeting.DrinkHeld();
            }
        }

        /// <summary>F immediately picks up or returns the local elixir without consuming it.</summary>
        public override void InteractSecondary(PlayerInteractor interactor)
        {
            var session = BeneathTheVeil.Environment.GameSession.Active;
            if (IsHeldBy(interactor, this))
            {
                interactor.ElixirTargeting.PutBack();
                session?.Interface?.LogAction("return", $"Returned the elixir to its stand · Floor {session.CurrentFloor:00}", "Not consumed", BeneathTheVeil.UI.GameInterface.ActionElixir);
            }
            else if (IsAvailable)
            {
                interactor.ElixirTargeting.PickUp(this);
                if (interactor.ElixirTargeting.IsHolding)
                    session?.Interface?.LogAction("hand", $"Picked up the elixir · Floor {session.CurrentFloor:00}", "", BeneathTheVeil.UI.GameInterface.ActionElixir);
            }
        }

        /// <summary>The vial leaves the stand and appears in the player's hand.</summary>
        public void PickUp()
        {
            state = ElixirState.InUse;
            bottle.gameObject.SetActive(false);
        }

        /// <summary>The held vial goes back on its stand, unused.</summary>
        public void PutBack()
        {
            state = ElixirState.Available;
            bottle.gameObject.SetActive(true);
        }

        /// <summary>Finishes drinking the vial the player held: sound, flash, consumed, events.</summary>
        public void CompleteHeldDrink(PlayerInteractor interactor)
        {
            if (state != ElixirState.InUse) return;
            if (effectAudio != null && drinkSound != null)
            {
                effectAudio.PlayOneShot(drinkSound);
            }

            if (BeneathTheVeil.Environment.GameSession.Active == null) interactor.Fader.Flash(drinkFlashColor, 0.45f, 1.2f);
            state = ElixirState.Consumed;
            onDrunk.Invoke();
            Drunk?.Invoke(this);
        }

        public float DrinkDuration => drinkDuration;

        public void MarkThrown()
        {
            state = ElixirState.Consumed;
        }

        public void RestoreState(bool consumed)
        {
            ResetPreview();
            if (!consumed) return;
            state = ElixirState.Consumed;
            bottle.gameObject.SetActive(false);
        }

        public void ResetPreview()
        {
            StopAllCoroutines();
            state = ElixirState.Available;
            bottle.gameObject.SetActive(true);
            bottle.localPosition = bottleLocalPosition;
            bottle.localRotation = bottleLocalRotation;
            bottle.localScale = bottleLocalScale;
        }

    }
}
