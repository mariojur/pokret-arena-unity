using UnityEditor;
using UnityEditor.PackageManager;

namespace PokretArena.EditorTools
{
    /// <summary>Makes the Package Manager read Packages/manifest.json again after it was changed outside the editor.</summary>
    public static class PackageResolve
    {
        [MenuItem("Pokret Arena/Paketi: učitaj manifest ponovo")]
        static void Resolve() => Client.Resolve();
    }
}
