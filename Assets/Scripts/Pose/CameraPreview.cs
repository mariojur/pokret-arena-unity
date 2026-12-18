using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Pose
{
    /// <summary>Shows the camera picture upright and as a mirror image, the way the player expects to see themself.</summary>
    public static class CameraPreview
    {
        /// <summary>Fits the picture into the parent of <paramref name="preview"/>. Hides it when there is no picture.</summary>
        public static void Show(RawImage preview, PoseTracker tracker)
        {
            var source = tracker != null ? tracker.PreviewTexture : null;
            if (source == null || source.width <= 16)
            {
                preview.enabled = false;
                return;
            }
            preview.enabled = true;
            preview.texture = source;
            preview.color = Color.white;

            int turns = tracker.QuarterTurns;
            bool sideways = (turns & 1) == 1;
            // On a sideways picture, left and right on the screen are up and down in the texture.
            bool mirror = !tracker.SwapSides;
            bool flipX = mirror && !sideways, flipY = tracker.IsUpsideDown ^ (mirror && sideways);
            preview.uvRect = new Rect(flipX ? 1f : 0f, flipY ? 1f : 0f, flipX ? -1f : 1f, flipY ? -1f : 1f);

            Vector2 frame = ((RectTransform)preview.transform.parent).rect.size;
            Vector2 upright = sideways ? new Vector2(source.height, source.width) : new Vector2(source.width, source.height);
            upright *= Mathf.Min(frame.x / upright.x, frame.y / upright.y);
            preview.rectTransform.sizeDelta = sideways ? new Vector2(upright.y, upright.x) : upright;
            preview.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f * turns);
        }
    }
}
