#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>
    /// Editor test: shows the tracker a still picture of a person stored in each of the eight ways a camera may deliver it
    /// (four turns, each also flipped) and checks that the tracker finds the person upright and the right hand on the right side.
    /// The person in the picture raises their right hand.
    /// </summary>
    public sealed class OrientationTest : MonoBehaviour
    {
        const float Timeout = 15f;
        public static string ResultFile => Path.Combine(Application.dataPath, "..", "Temp", "orientation-test.txt");

        IEnumerator Start()
        {
            var tracker = PoseTracker.Instance;
            var picture = PoseTracker.LoadPicture(Path.Combine(Application.dataPath, "..", "Temp", "pose-test.png"));
            var report = new StringBuilder();
            int passed = 0;
            Directory.CreateDirectory("Screenshots");

            for (int stored = 0; stored < PoseTracker.OrientationCount; stored++)
            {
                tracker.SetTestImage(picture, stored);
                tracker.ForgetOrientation();
                float start = Time.realtimeSinceStartup;
                while (!(tracker.OrientationLocked && tracker.Stable) && Time.realtimeSinceStartup - start < Timeout) yield return null;
                float found = Time.realtimeSinceStartup - start;
                bool locked = tracker.OrientationLocked && tracker.Stable;

                bool sidesChecked = false;
                float handStart = Time.realtimeSinceStartup;
                while (locked && !sidesChecked && Time.realtimeSinceStartup - handStart < 3f)
                {
                    sidesChecked = tracker.FixSidesFromRaisedRightHand();
                    yield return null;
                }
                // Measures on fresh results, taken after the sides were fixed.
                int after = tracker.ResultId + 6;
                float waitStart = Time.realtimeSinceStartup;
                while ((tracker.ResultId < after || !tracker.Stable) && Time.realtimeSinceStartup - waitStart < 5f) yield return null;

                var p = tracker.Picture;
                var b = tracker.Body;
                int raised = p[15].y < p[16].y ? 15 : 16;
                Vector3 hips = (b[23] + b[24]) * 0.5f;
                bool upright = locked && p[0].y < (p[23].y + p[24].y) * 0.5f;
                bool handUp = locked && p[raised].y < p[0].y;
                // The person raises their right hand: a camera that looks at them shows it on the left of the picture,
                // and in the body frame it is on the player's right, which is -x.
                bool onPictureLeft = locked && p[raised].x < (p[11].x + p[12].x) * 0.5f;
                bool onBodyRight = locked && b[raised].x < hips.x;
                bool ok = sidesChecked && upright && handUp && onPictureLeft && onBodyRight;
                if (ok) passed++;
                string line = $"stored {stored} (turned {(stored & 3) * 90}°{((stored & 4) != 0 ? " + flipped" : "")}): " +
                    $"{(locked ? $"found in {found:0.0} s as orientation {tracker.Orientation}" : "NOT FOUND")}, " +
                    $"left-right exchanged {tracker.SwapSides}, upright {upright}, hand up {handUp}, on picture left {onPictureLeft}, on body right {onBodyRight} (named {(raised == 16 ? "right" : "left")}) => {(ok ? "OK" : "FAIL")}";
                Debug.Log("[OrientationTest] " + line);
                report.AppendLine(line);
                SavePreview(tracker, $"Screenshots/Orijentacija_{stored}.png");
            }

            string summary = $"{passed} / {PoseTracker.OrientationCount} OK";
            report.AppendLine(summary);
            File.WriteAllText(ResultFile, report.ToString());
            Debug.Log("[OrientationTest] " + summary);
        }

        /// <summary>Saves what the tracking saw, upright, as the player would see it in the preview (mirrored).</summary>
        static void SavePreview(PoseTracker tracker, string path)
        {
            if (!(tracker.PreviewTexture is Texture2D preview)) return;
            var pixels = preview.GetPixels32();
            int width = preview.width, height = preview.height;
            var shown = new Color32[pixels.Length];
            bool mirror = !tracker.SwapSides;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    shown[(height - 1 - y) * width + (mirror ? width - 1 - x : x)] = pixels[y * width + x];
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            image.SetPixels32(shown);
            File.WriteAllBytes(path, image.EncodeToPNG());
            Destroy(image);
        }
    }
}
#endif
