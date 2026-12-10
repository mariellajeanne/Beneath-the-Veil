using System.Collections;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Player;
using BeneathTheVeil.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BeneathTheVeil.DebugTools
{
    /// <summary>
    /// Development-only floor navigation: instant travel to any floor,
    /// including Floor 21, and a free-fly camera for inspecting the shaft.
    ///   PageUp / PageDown  one floor up / down        Home / End  Floor 01 / Floor 21
    ///   F2                 toggle fly mode (WASD + Space/Ctrl, Shift = faster)
    /// DebugToolsGate disables this component with its parent in release players.
    /// </summary>
    public class DebugTravel : MonoBehaviour
    {
        [SerializeField] private Tower tower;
        [SerializeField] private FirstPersonController player;
        [SerializeField] private ScreenFader fader;
        [SerializeField, Min(0f)] private float fadeTime = 0.25f;
        [SerializeField, Min(0.1f)] private float flySpeed = 6f;

        private bool travelling;

        public bool FlyMode { get; private set; }

        public int CurrentFloor => tower.GetFloorNumberAt(player.transform.position);

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.pageUpKey.wasPressedThisFrame) TravelTo(CurrentFloor - 1);
            if (keyboard.pageDownKey.wasPressedThisFrame) TravelTo(CurrentFloor + 1);
            if (keyboard.homeKey.wasPressedThisFrame) TravelTo(1);
            if (keyboard.endKey.wasPressedThisFrame) TravelTo(tower.Layout.FinalFloor);
            if (keyboard.f2Key.wasPressedThisFrame) SetFlyMode(!FlyMode);

            if (FlyMode && player.ControlsEnabled)
            {
                UpdateFlight(keyboard);
            }
        }

        public void TravelTo(int floorNumber)
        {
            floorNumber = Mathf.Clamp(floorNumber, 1, tower.Layout.FinalFloor);
            Transform arrival = tower.GetArrivalPoint(floorNumber);
            if (arrival != null && !travelling)
            {
                StartCoroutine(TravelRoutine(arrival.position, arrival.eulerAngles.y));
            }
        }

        public void TeleportTo(Transform point)
        {
            if (point != null && !travelling)
            {
                StartCoroutine(TravelRoutine(point.position, point.eulerAngles.y));
            }
        }

        public void SetFlyMode(bool enabled)
        {
            FlyMode = enabled;
            player.MovementSuspended = enabled;
        }

        private IEnumerator TravelRoutine(Vector3 position, float yaw)
        {
            travelling = true;
            yield return fader.FadeTo(Color.black, 1f, fadeTime);
            player.Teleport(position, yaw);
            yield return fader.FadeTo(Color.black, 0f, fadeTime);
            travelling = false;
        }

        private void UpdateFlight(Keyboard keyboard)
        {
            Transform view = player.CameraPivot;
            Vector3 direction = Vector3.zero;
            if (keyboard.wKey.isPressed) direction += view.forward;
            if (keyboard.sKey.isPressed) direction -= view.forward;
            if (keyboard.dKey.isPressed) direction += view.right;
            if (keyboard.aKey.isPressed) direction -= view.right;
            if (keyboard.spaceKey.isPressed) direction += Vector3.up;
            if (keyboard.leftCtrlKey.isPressed) direction -= Vector3.up;
            float speed = keyboard.leftShiftKey.isPressed ? flySpeed * 3f : flySpeed;
            player.MoveFreely(direction.normalized * (speed * Time.deltaTime));
        }
    }
}
