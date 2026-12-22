using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// A small picture of a character's face for the score panels, as a television graphic shows the players:
    /// a camera in front of the head draws it once into a texture. Nothing is drawn again after that.
    /// </summary>
    public static class Portrait
    {
        static Camera _camera;

        public static RenderTexture Take(PoseCharacter person, RenderTexture into = null)
        {
            if (person == null || !person.gameObject.activeInHierarchy) return into;
            var animator = person.GetComponent<Animator>();
            var head = animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null) return into;
            if (into == null) into = new RenderTexture(160, 160, 16, RenderTextureFormat.ARGB32) { name = "Portrait " + person.name, antiAliasing = 2 };
            if (_camera == null)
            {
                _camera = new GameObject("Portrait Camera").AddComponent<Camera>();
                _camera.enabled = false;
                _camera.fieldOfView = 24f;
                _camera.nearClipPlane = 0.05f;
                _camera.farClipPlane = 60f;
                _camera.clearFlags = CameraClearFlags.SolidColor;
            }
            // In front of the face: the way the character looks is its yaw turned from +z.
            Vector3 facing = Quaternion.Euler(0f, person.yaw, 0f) * Vector3.forward;
            Vector3 face = head.position + Vector3.up * 0.06f;
            Vector3 eye = face + facing * 0.95f + Vector3.up * 0.03f;
            _camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(face - eye));
            _camera.backgroundColor = new Color(0.12f, 0.2f, 0.32f);
            _camera.targetTexture = into;
            _camera.Render();
            _camera.targetTexture = null;
            return into;
        }
    }
}
