using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// On every realistic person: the light and the dark skin picture, which the character creator picks from. People
    /// without a profile (rivals, the two in the menu) also carry their own look here and put it on when they wake up.
    /// </summary>
    public sealed class PersonSkins : MonoBehaviour
    {
        public Texture2D light, dark;
        [Tooltip("Dress in the look below at the start; off for players, whose look comes from their profile")]
        public bool dressed;
        [Tooltip("Numbers of the choices in CharacterStyle")]
        public int skin, hair, hairColor, shirt, shorts, shoes;

        void Awake()
        {
            if (!dressed) return;
            CharacterStyle.Apply(gameObject, new Profiles.Profile { skin = skin, hair = hair, hairColor = hairColor, shirt = shirt, shorts = shorts, shoes = shoes });
        }
    }
}
