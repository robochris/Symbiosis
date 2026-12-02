using System.Collections.Generic;
using UnityEngine;

namespace Shrunk
{
    /// <summary>
    /// Keeps the HUD clear of a phone's notch and rounded corners. The world still fills the whole screen; anything
    /// pinned to a point of a screen canvas is pinned to that point of the safe part instead (its anchors move, so
    /// code that lays things out or copies them later keeps them inside). Full-screen panels and fades are
    /// left alone. Nothing moves on a screen that has no unsafe strips, like a PC monitor.
    /// </summary>
    public class SafeArea : MonoBehaviour
    {
        /// <summary>For tests: pretend the safe area is this, in pixels. Null = the real one.</summary>
        public static Rect? Override;

        static SafeArea _instance;
        readonly List<UnityEngine.UI.Text> _texts = new List<UnityEngine.UI.Text>();
        Rect _lastSafe;
        Vector2Int _lastSize;
        float _next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("Safe Area");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<SafeArea>();
            // Before Start runs in the new scene, so nothing reads a position that is about to move.
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => { if (_instance != null) _instance.Fit(true); };
            _instance.Fit(true);
        }

        public static Rect Safe => Override ?? Screen.safeArea;

        /// <summary>After anything on a screen canvas was moved to fit.</summary>
        public static event System.Action Moved;

        /// <summary>Fit every screen canvas now, instead of on the next check.</summary>
        public static void FitNow()
        {
            if (_instance == null) Boot();
            else _instance.Fit(true);
        }

        void LateUpdate()
        {
            // Canvases come and go with scenes and cards, so look twice a second; real time, so a pause still fits.
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            Fit(false);
        }

        void Fit(bool force)
        {
            var safe = Safe;
            var size = new Vector2Int(Screen.width, Screen.height);
            bool changed = force || safe != _lastSafe || size != _lastSize;
            _lastSafe = safe;
            _lastSize = size;
            // The unsafe strip along each edge, in pixels.
            float left = Mathf.Max(0f, safe.xMin), right = Mathf.Max(0f, size.x - safe.xMax);
            float bottom = Mathf.Max(0f, safe.yMin), top = Mathf.Max(0f, size.y - safe.yMax);

            // The safe part of the screen, as a share of it.
            Vector2 sMin = new Vector2(size.x > 0 ? left / size.x : 0f, size.y > 0 ? bottom / size.y : 0f);
            Vector2 sMax = new Vector2(size.x > 0 ? 1f - right / size.x : 1f, size.y > 0 ? 1f - top / size.y : 1f);

            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace) continue;
                // Text built with the old font takes the clean one (UiKit), wherever it was made.
                canvas.GetComponentsInChildren(true, _texts);
                foreach (var text in _texts) UiKit.Adopt(text);
                var root = canvas.transform;
                for (int i = 0; i < root.childCount; i++)
                {
                    if (!(root.GetChild(i) is RectTransform rect)) continue;
                    bool fresh = !rect.TryGetComponent(out SafeFitted fit);
                    if (fresh)
                    {
                        fit = rect.gameObject.AddComponent<SafeFitted>();
                        fit.hideFlags = HideFlags.HideInInspector | HideFlags.DontSave;
                    }
                    // Anchors that are not the ones this set were put there since, by code laying the screen out:
                    // those are the design now. A copy of a fitted thing carries its design along, so it is not
                    // fitted twice.
                    bool moved = fresh || rect.anchorMin != fit.setMin || rect.anchorMax != fit.setMax;
                    if (moved)
                    {
                        fit.homeMin = rect.anchorMin;
                        fit.homeMax = rect.anchorMax;
                    }
                    else if (!changed) continue;
                    Place(rect, fit, sMin, sMax);
                }
            }
            if (changed) Moved?.Invoke();
        }

        static void Place(RectTransform rect, SafeFitted fit, Vector2 sMin, Vector2 sMax)
        {
            // Anything pinned to a point of the screen is pinned to that point of the safe part instead, so its own
            // position and size are untouched and code that moves it later still works. Something that spans an
            // axis, like a banner across the screen or a fade, keeps spanning it: its background should still reach
            // the edges.
            Vector2 min = fit.homeMin, max = fit.homeMax;
            for (int axis = 0; axis < 2; axis++)
            {
                if (!Mathf.Approximately(min[axis], max[axis])) continue;
                float v = sMin[axis] + min[axis] * (sMax[axis] - sMin[axis]);
                min[axis] = max[axis] = v;
            }
            rect.anchorMin = min;
            rect.anchorMax = max;
            fit.setMin = rect.anchorMin;
            fit.setMax = rect.anchorMax;
        }
    }

    /// <summary>What SafeArea knows about one thing on a screen canvas: its anchors as designed, and as last set.</summary>
    public class SafeFitted : MonoBehaviour
    {
        public Vector2 homeMin, homeMax, setMin, setMax;
    }
}
