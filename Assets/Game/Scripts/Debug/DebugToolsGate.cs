using UnityEngine;

namespace BeneathTheVeil.DebugTools
{
    /// <summary>
    /// Keeps the debug tools out of release players: in a non-development build this
    /// GameObject (and every debug component on it) switches itself off on load.
    /// They stay available in the Editor and in Development builds.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class DebugToolsGate : MonoBehaviour
    {
        [Tooltip("Also allow the debug tools in release (non-development) player builds.")]
        [SerializeField] private bool enabledInReleaseBuilds;

        private void Awake()
        {
            if (!Application.isEditor && !Debug.isDebugBuild && !enabledInReleaseBuilds)
            {
                gameObject.SetActive(false);
            }
        }
    }
}
