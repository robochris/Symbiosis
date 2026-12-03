using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Shrunk
{
    /// <summary>
    /// The Clockwork Beetle's reading: a small health bar over every enemy on screen, and (with DamageNumbers) the
    /// damage of every hit, not only the big ones. Bosses keep the bar along the top. Made at start-up, kept across
    /// scenes, and quiet unless the player is carrying the beetle.
    /// </summary>
    public class EnemyBars : MonoBehaviour
    {
        static EnemyBars _instance;

        /// <summary>True while the player carries the Clockwork Beetle.</summary>
        public static bool Watching
        {
            get
            {
                var player = PlayerController.Instance;
                return player != null && player.Items != null && player.Items.Count(ItemType.ClockworkBeetle) > 0;
            }
        }

        /// <summary>How many bars are up this frame, for tests.</summary>
        public static int Shown { get; private set; }

        class Bar
        {
            public RectTransform root;
            public RectTransform fill;
            public Image fillImage;
        }

        const float Width = 64f, Height = 8f;
        readonly List<Bar> _bars = new List<Bar>();
        Canvas _canvas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("Enemy Bars");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<EnemyBars>();
        }

        void Awake()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = -5; // under the HUD
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        Bar Make()
        {
            var root = new GameObject("Bar", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            root.sizeDelta = new Vector2(Width + 4f, Height + 4f);
            var back = root.GetComponent<Image>();
            back.color = new Color(0.05f, 0.05f, 0.07f, 0.8f);
            back.raycastTarget = false;
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            fill.SetParent(root, false);
            fill.anchorMin = new Vector2(0f, 0.5f);
            fill.anchorMax = new Vector2(0f, 0.5f);
            fill.pivot = new Vector2(0f, 0.5f);
            fill.anchoredPosition = new Vector2(2f, 0f);
            var image = fill.GetComponent<Image>();
            image.raycastTarget = false;
            return new Bar { root = root, fill = fill, fillImage = image };
        }

        void LateUpdate()
        {
            int used = 0;
            var cam = Camera.main;
            if (Watching && cam != null && !PauseMenu.IsOpen)
            {
                float scale = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
                for (int i = 0; i < Enemy.Active.Count; i++)
                {
                    var enemy = Enemy.Active[i];
                    if (enemy == null || enemy is BossEnemy || enemy.Health.IsDead || !enemy.isActiveAndEnabled) continue;
                    float height = enemy.Mutations != null ? enemy.Mutations.badgeHeight : 2.3f;
                    Vector3 screen = cam.WorldToScreenPoint(enemy.transform.position + Vector3.up * (height + 0.35f));
                    if (screen.z <= 0f || screen.x < -50f || screen.y < -50f || screen.x > Screen.width + 50f || screen.y > Screen.height + 50f) continue;

                    if (used == _bars.Count) _bars.Add(Make());
                    Bar bar = _bars[used++];
                    bar.root.gameObject.SetActive(true);
                    bar.root.position = new Vector3(screen.x, screen.y, 0f);
                    float left = enemy.Health.maxHealth > 0 ? Mathf.Clamp01(enemy.Health.Exact / enemy.Health.maxHealth) : 0f;
                    bar.fill.sizeDelta = new Vector2(Width * left, Height);
                    // Green, to yellow, to red as it goes.
                    bar.fillImage.color = left > 0.5f ? Color.Lerp(new Color(1f, 0.85f, 0.2f), new Color(0.35f, 0.9f, 0.35f), (left - 0.5f) * 2f)
                                                      : Color.Lerp(new Color(0.95f, 0.25f, 0.2f), new Color(1f, 0.85f, 0.2f), left * 2f);
                }
            }
            for (int i = used; i < _bars.Count; i++)
            {
                if (_bars[i].root.gameObject.activeSelf) _bars[i].root.gameObject.SetActive(false);
            }
            Shown = used;
        }
    }
}
