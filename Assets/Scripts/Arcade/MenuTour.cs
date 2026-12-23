#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>Editor check: opens every menu page and takes a picture of it (Screenshots/Menu_*.png).</summary>
    public sealed class MenuTour : MonoBehaviour
    {
        IEnumerator Start()
        {
            Directory.CreateDirectory("Screenshots");
            var menu = ArcadeMenu.Instance;
            if (menu == null)
            {
                Debug.LogWarning("[Arcade] Open the menu scene and press Play first");
                yield break;
            }
            float worst = 999f;
            foreach (ArcadeMenu.Page page in System.Enum.GetValues(typeof(ArcadeMenu.Page)))
            {
                menu.Show(page);
                yield return new WaitForSecondsRealtime(1.2f);
                int frames = Time.frameCount;
                float start = Time.realtimeSinceStartup;
                yield return new WaitForSecondsRealtime(1f);
                worst = Mathf.Min(worst, (Time.frameCount - frames) / (Time.realtimeSinceStartup - start));
                ScreenCapture.CaptureScreenshot($"Screenshots/Menu_{page}.png");
                yield return null;
                if (page == ArcadeMenu.Page.Settings)
                    for (int section = 1; section < 4; section++)
                    {
                        menu.ShowSection(section);
                        yield return new WaitForSecondsRealtime(0.6f);
                        ScreenCapture.CaptureScreenshot($"Screenshots/Menu_Settings{section}.png");
                        yield return null;
                    }
            }
            menu.Show(ArcadeMenu.Page.Home);
            File.WriteAllText("Temp/menu-tour.txt", $"pages {System.Enum.GetValues(typeof(ArcadeMenu.Page)).Length}, lowest {worst:0} FPS\n");
            Debug.Log($"[Arcade] Menu tour done, lowest {worst:0} FPS");
            Destroy(gameObject);
        }
    }
}
#endif
