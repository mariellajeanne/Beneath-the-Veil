using BeneathTheVeil.Player;
using TMPro;
using UnityEngine;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// One destination button on an elevator panel. Holding E confirms the destination; the panel
    /// passes it on. The two-digit label is set by <see cref="ElevatorPanel.Configure"/>.
    /// </summary>
    public class ElevatorButton : Interactable
    {
        [SerializeField] private ElevatorPanel panel;
        [SerializeField, Range(0, 21)] private int destination;
        [SerializeField] private TMP_Text numberLabel;

        public int Destination => destination;
        public TMP_Text NumberLabel => numberLabel;
        public bool Available { get; set; } = true;
        private bool focused;
        private int visualState = -1;
        private MaterialPropertyBlock buttonLook;

        private void Update()
        {
            var game = BeneathTheVeil.Environment.GameSession.Active;
            bool selected = game != null && game.Player.Current == this;
            bool pressed = selected && game.Player.Hold.IsHolding && ReferenceEquals(game.Player.Hold.Target,this);
            bool here = panel != null && panel.FloorNumber == destination;
            int state=(Available?1:0)+(selected?2:0)+(pressed?4:0)+(here?8:0);
            if(state==visualState) return;
            visualState=state;
            if (numberLabel != null)
            {
                numberLabel.color = here ? new Color(.9f,.82f,1f) : !Available ? new Color(.63f,.56f,.7f) : selected ? new Color(.10f,.055f,.13f) : new Color(1f,.84f,.5f);
                numberLabel.text = destination.ToString("00") + (here ? "•" : "");
                numberLabel.transform.localScale=Vector3.one*(pressed?.92f:selected?1.15f:1);
            }
            Transform face=transform.Find("Button");
            if(face!=null && face.TryGetComponent(out Renderer renderer))
            {
                buttonLook??=new MaterialPropertyBlock();
                Color background=here?new Color(.34f,.25f,.46f):!Available?new Color(.12f,.08f,.18f):selected?new Color(.94f,.77f,.43f):new Color(.22f,.13f,.34f);
                Color border=here?new Color(.68f,.55f,.83f):!Available?new Color(.4f,.33f,.49f):selected?new Color(1,.92f,.65f):new Color(.78f,.61f,.36f);
                for(int i=0;i<2;i++)
                {buttonLook.Clear();buttonLook.SetColor("_BaseColor",i==0?border:background);renderer.SetPropertyBlock(buttonLook,i);}
            }
            if (focused != selected)
            {
                focused = selected;
                if (numberLabel != null && !pressed) numberLabel.transform.localScale = Vector3.one * (selected ? 1.15f : 1f);
            }
        }

        public override bool CanInteract(PlayerInteractor interactor) => base.CanInteract(interactor) && Available && destination > 0 && panel != null;

        [Tooltip("Shown instead of the destination while the player carries an elixir (elixirs never leave their floor).")]
        [SerializeField] private string elixirBlockedPrompt = "Return, drink or throw the elixir first";

        private static bool CarriesElixir(PlayerInteractor interactor) =>
            interactor.ElixirTargeting != null && interactor.ElixirTargeting.IsHolding;

        public override string GetPrimaryPrompt(PlayerInteractor interactor)
        {
            var game = BeneathTheVeil.Environment.GameSession.Active;
            if (game != null)
            {
                if (!game.CanTravel(destination, out string reason)) return reason;
                // the destination card carries the floor, HP cost and checkpoint warning.
                return "Travel";
            }
            return CarriesElixir(interactor) ? elixirBlockedPrompt : $"Go to Floor {destination:00}";
        }

        /// <summary>The destination card is shown while this destination is available.</summary>
        public override int PromptDestination(PlayerInteractor interactor)
        {
            var game = BeneathTheVeil.Environment.GameSession.Active;
            return game != null && destination > 0 && game.CanTravel(destination, out _) ? destination : 0;
        }

        /// <summary>No separate name line: the card's floor circle already names the destination.</summary>
        public override string GetDisplayName(PlayerInteractor interactor) => PromptDestination(interactor) > 0 ? null : base.GetDisplayName(interactor);

        public override Object PromptAnchorGroup => panel != null ? panel : null;
        public override Component[] PromptAnchorParts => panel != null ? panel.Buttons : null;

        public override float GetPrimaryHoldDuration(PlayerInteractor interactor) =>
            CarriesElixir(interactor) ? 0f : base.GetPrimaryHoldDuration(interactor);

        public override void Interact(PlayerInteractor interactor)
        {
            if (CarriesElixir(interactor))
            {
                interactor.PromptUI.ShowToast("Elixirs cannot leave their floor: put it back, drink it or throw it.");
                return;
            }

            panel.Select(this);
        }

        public void SetDestination(int floor)
        {
            destination = floor;
            if (numberLabel != null)
            {
                numberLabel.text = floor > 0 ? floor.ToString("00") : "--";
            }
        }
    }
}
