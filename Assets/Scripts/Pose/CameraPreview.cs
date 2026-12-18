using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Pose
{
    /// <summary>
    /// Shows the picture that the pose tracking gets, as a mirror image, the way the player expects to see themself.
    /// If the person in it is upside down, so is the tracking: what is seen here is what is tracked.
    /// </summary>
    public static class CameraPreview
    {
        /// <summary>Fits the picture into the parent of <paramref name="preview"/>. Hides it when there is no picture.</summary>
        public static void Show(RawImage preview, PoseTracker tracker)
        {
            var source = tracker != null ? tracker.PreviewTexture : null;
            if (source == null)
            {
                preview.enabled = false;
                return;
            }
            preview.enabled = true;
            preview.texture = source;
            preview.color = Color.white;

            // The rows are stored top first, so the picture is flipped vertically to show it upright.
            // A picture already exchanged left-right is shown as it is, which makes it a mirror image again.
            bool mirror = !tracker.SwapSides;
            preview.uvRect = new Rect(mirror ? 1f : 0f, 1f, mirror ? -1f : 1f, -1f);

            Vector2 frame = ((RectTransform)preview.transform.parent).rect.size;
            Vector2 size = new Vector2(source.width, source.height);
            preview.rectTransform.sizeDelta = size * Mathf.Min(frame.x / size.x, frame.y / size.y);
            preview.rectTransform.localRotation = Quaternion.identity;
        }
    }
}
