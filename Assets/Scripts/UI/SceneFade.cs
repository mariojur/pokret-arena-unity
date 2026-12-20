using System.Collections;
using PokretArena.Pose;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PokretArena.UI
{
    /// <summary>
    /// A soft change between screens: the picture fades to a deep teal, the next scene loads, then it fades back in.
    /// Used for every move between the menu and the games.
    /// </summary>
    public sealed class SceneFade : MonoBehaviour
    {
        const float Out = 0.25f, In = 0.35f;
        static SceneFade _instance;
        Image _cover;
        bool _busy;

        public static void Load(string scene)
        {
            if (_instance == null)
            {
                var canvas = UiKit.Canvas("Scene Fade", 999);
                DontDestroyOnLoad(canvas.gameObject);
                _instance = canvas.gameObject.AddComponent<SceneFade>();
                _instance._cover = UiKit.Panel(canvas.transform, "Cover", new Color(0.05f, 0.24f, 0.2f, 0f), false);
                UiKit.Fill(_instance._cover.rectTransform);
                _instance._cover.raycastTarget = false;
            }
            if (_instance._busy) return;
            _instance.StartCoroutine(_instance.Run(scene));
        }

        IEnumerator Run(string scene)
        {
            _busy = true;
            _cover.raycastTarget = true;
            for (float t = 0f; t < Out; t += Time.unscaledDeltaTime)
            {
                Alpha(t / Out);
                yield return null;
            }
            Alpha(1f);
            var loading = SceneManager.LoadSceneAsync(scene);
            if (loading == null)
            {
                FileLog.Write($"[Fade] Could not load {scene}");
                SceneManager.LoadScene("MainMenu");
            }
            else
                while (!loading.isDone) yield return null;
            // A frame for the new scene to build itself.
            yield return null;
            for (float t = 0f; t < In; t += Time.unscaledDeltaTime)
            {
                Alpha(1f - t / In);
                yield return null;
            }
            Alpha(0f);
            _cover.raycastTarget = false;
            _busy = false;
        }

        void Alpha(float a)
        {
            var c = _cover.color;
            c.a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(a));
            _cover.color = c;
        }
    }
}
