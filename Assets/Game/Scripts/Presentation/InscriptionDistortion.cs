using TMPro;
using UnityEngine;

namespace BeneathTheVeil.Presentation
{
    /// <summary>
    /// Makes the letters of an inscription waver and drift, used by the "Confirmed Night"
    /// look so a deceptive inscription feels unsettled while staying readable.
    /// Strength is a fraction of the character height (0 = perfectly steady).
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public class InscriptionDistortion : MonoBehaviour
    {
        [SerializeField, Range(0f, 0.3f)] private float strength;
        [SerializeField, Min(0f)] private float speed = 1.6f;

        private TMP_Text text;
        private bool meshIsDistorted;

        public float Strength
        {
            get => strength;
            set => strength = Mathf.Clamp(value, 0f, 0.3f);
        }

        private void Awake()
        {
            text = GetComponent<TMP_Text>();
        }

        private void LateUpdate()
        {
            if (strength <= 0.0001f)
            {
                if (meshIsDistorted)
                {
                    text.ForceMeshUpdate();
                    meshIsDistorted = false;
                }

                return;
            }

            text.ForceMeshUpdate();
            TMP_TextInfo info = text.textInfo;
            for (int i = 0; i < info.characterCount; i++)
            {
                TMP_CharacterInfo character = info.characterInfo[i];
                if (!character.isVisible)
                {
                    continue;
                }

                float height = character.ascender - character.descender;
                float t = Time.time * speed;
                var offset = new Vector3(
                    (Mathf.PerlinNoise(i * 0.37f, t) - 0.5f) * 0.6f,
                    Mathf.Sin(t * 1.7f + i * 0.55f) * 0.5f + (Mathf.PerlinNoise(t, i * 0.21f) - 0.5f),
                    0f) * (height * strength);

                Vector3[] vertices = info.meshInfo[character.materialReferenceIndex].vertices;
                for (int v = 0; v < 4; v++)
                {
                    vertices[character.vertexIndex + v] += offset;
                }
            }

            text.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
            meshIsDistorted = true;
        }
    }
}
