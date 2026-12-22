using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// A big ball round the camera painted from a pale blue horizon to a deep blue top, drawn before everything
    /// else: for places on open water, where the sky picture's white haze would fill half the screen.
    /// </summary>
    public sealed class SkyDome : MonoBehaviour
    {
        const float Radius = 480f;

        public static void Make(Transform root, Color horizon, Color top)
        {
            var dome = new GameObject("Sky Dome");
            dome.transform.SetParent(root, false);
            dome.transform.localScale = Vector3.one * Radius * 2f;
            dome.AddComponent<MeshFilter>().sharedMesh = Neon.Sphere;
            var renderer = dome.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            // The sphere's texture runs from the bottom (0) to the top (1): horizon at the middle.
            var picture = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                float up = Mathf.Clamp01((y / 63f - 0.5f) * 2f);
                picture.SetPixel(0, y, Color.Lerp(horizon, top, Mathf.Pow(up, 0.6f)));
            }
            picture.Apply();
            var material = Neon.Fade(Color.white, picture);
            material.SetFloat("_Cull", 0f);
            material.renderQueue = 1000;
            renderer.sharedMaterial = material;
            dome.AddComponent<SkyDome>();
        }

        void LateUpdate()
        {
            var view = Camera.main;
            if (view != null) transform.position = view.transform.position;
        }
    }
}
