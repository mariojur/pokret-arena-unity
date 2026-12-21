using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>The edge of the sea: two ragged lines of foam that wash up the sand and draw back, one after the other.</summary>
    public sealed class Surf : MonoBehaviour
    {
        readonly Transform[] _lines = new Transform[2];
        readonly Material[] _foam = new Material[2];
        float _shore;

        public void Build(Transform root, float shore)
        {
            _shore = shore;
            for (int i = 0; i < 2; i++)
            {
                _foam[i] = Outdoor.Glass(new Color(0.93f, 0.96f, 0.95f), 0.8f, 0.1f);
                float seed = i * 13f;
                var mesh = Scenery.Ribbon(x => Mathf.PerlinNoise(x * 0.09f + 50f, seed) * 1.6f + Mathf.PerlinNoise(x * 0.5f + 50f, seed) * 0.35f, -70f, 70f, 0.5f, 0f, 0.42f, 0f, 0f);
                // The ribbon runs along z; turned, it runs along the shore.
                _lines[i] = Outdoor.Solid("Foam", mesh, _foam[i], root, Vector3.zero, Vector3.one, Quaternion.Euler(0f, -90f, 0f), false).transform;
            }
        }

        void Update()
        {
            for (int i = 0; i < 2; i++)
            {
                if (_lines[i] == null) continue;
                float t = Mathf.Repeat(Time.time / 7f + i * 0.5f, 1f);
                // Rolls in, slows on the sand, slides back while it fades.
                float reach = Mathf.Sin(Mathf.Min(t * 1.5f, 1f) * Mathf.PI * 0.5f) - Mathf.Max(0f, t - 0.7f) * 1.2f;
                _lines[i].localPosition = new Vector3(0f, 0.012f + i * 0.003f, _shore + 1.6f - reach * 2.6f);
                var colour = _foam[i].GetColor("_BaseColor");
                colour.a = 0.8f * Mathf.Clamp01(t * 5f) * Mathf.Clamp01((1f - t) * 3f);
                _foam[i].SetColor("_BaseColor", colour);
            }
        }
    }
}
