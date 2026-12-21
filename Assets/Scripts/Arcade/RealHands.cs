using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The realistic hands for games seen through the player's eyes, cut from the realistic people by the editor
    /// (HumanBuilder) into Resources/Arcade/Hands. A hand stands on its wrist, fingers up, the palm towards +z.
    /// </summary>
    public sealed class RealHands : MonoBehaviour
    {
        /// <summary>Man's left and right, woman's left and right.</summary>
        public Mesh[] open = new Mesh[4], fist = new Mesh[4];
        /// <summary>Skin pictures of the man and the woman.</summary>
        public Texture2D[] light = new Texture2D[2], dark = new Texture2D[2];
        public Material skin;

        static RealHands _loaded;

        /// <summary>A hand in the skin of the profile; null when the hands have not been built.</summary>
        public static Transform Make(Transform parent, int side, bool closed, Profiles.Profile profile)
        {
            if (_loaded == null) _loaded = Resources.Load<RealHands>("Arcade/Hands");
            if (_loaded == null) return null;
            int body = profile != null && profile.female ? 1 : 0;
            var hand = Neon.Shape("Hand", (closed ? _loaded.fist : _loaded.open)[body * 2 + side], _loaded.skin, parent);
            int tone = profile != null ? profile.skin : 0;
            var block = new MaterialPropertyBlock();
            block.SetTexture("_BaseMap", tone >= CharacterStyle.FirstDarkSkin ? _loaded.dark[body] : _loaded.light[body]);
            block.SetColor("_BaseColor", CharacterStyle.SkinTint(tone));
            var renderer = hand.GetComponent<MeshRenderer>();
            renderer.SetPropertyBlock(block);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return hand.transform;
        }
    }
}
