using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Shrunk
{
    /// <summary>
    /// A secret for phones with a camera hole in the screen. Now and then, on a quiet moment in a cleared room, a little
    /// dust mite wanders across the screen. Catch it with a finger and hold it in the camera hole for five seconds and it
    /// moves in: it leaves a present, and from then on it lives there, blinking out of the hole during runs.
    /// A screen with no hole (or a PC) can't play it, so the mite finds its own way in instead: after the first world
    /// boss of a run's second world, it turns up with the present anyway.
    /// </summary>
    public class CameraMite : MonoBehaviour
    {
        public const string SecretKey = "camera-mite";
        /// <summary>How long it must be held in the hole.</summary>
        public const float HoldSeconds = 5f;
        /// <summary>Chance it wanders out on a floor, once it can.</summary>
        public const float Chance = 0.3f;
        /// <summary>Tests: the chance on every floor instead, and a pretend camera hole (in screen pixels).</summary>
        public static float? ChanceForAll;
        public static Rect? HoleOverride;

        public static CameraMite Instance { get; private set; }
        public static bool Found => SaveSystem.Data.meta.worldSecrets.Contains(SecretKey);

        /// <summary>The camera hole, in screen pixels (y up), if this screen has one.</summary>
        public static Rect? Hole
        {
            get
            {
                if (HoleOverride.HasValue) return HoleOverride;
                var cutouts = Screen.cutouts;
                if (cutouts == null || cutouts.Length == 0) return null;
                // Only a small hole is a camera; a wide notch is still a hole to hide in.
                return cutouts[0];
            }
        }

        /// <summary>True while the mite is out on the screen.</summary>
        public bool Out => _mite != null && _mite.gameObject.activeSelf;
        /// <summary>How long it has been held in the hole so far.</summary>
        public float Held { get; private set; }

        Canvas _canvas;
        RectTransform _field;
        RectTransform _mite, _ring, _home;
        Image _ringFill;
        Vector2 _at, _drift;
        float _outUntil, _blink;
        bool _grabbed;
        int _floorChecked = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("Camera Mite");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<CameraMite>();
        }

        void OnEnable()
        {
            FloorManager.FloorBuilt += OnFloorBuilt;
            Enemy.Killed += OnKilled;
        }

        void OnDisable()
        {
            FloorManager.FloorBuilt -= OnFloorBuilt;
            Enemy.Killed -= OnKilled;
        }

        void Awake()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 85; // over the HUD, under the pause menu
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            // Everything on one field stretched over the whole screen: the safe-area fit leaves a stretched thing alone,
            // and the mite has to reach right into the hole, which is outside the safe part by definition.
            _field = UiKit.Child("Field", transform);
            UiKit.Fill(_field);

            _mite = MakeMite("Mite", 1f);
            _ring = UiKit.Image(_mite, "ring", UiKit.Gold, "Hold Ring").rectTransform;
            UiKit.Place(_ring, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 120f));
            _ringFill = _ring.GetComponent<Image>();
            _ringFill.type = Image.Type.Filled;
            _ringFill.fillMethod = Image.FillMethod.Radial360;
            _ringFill.fillAmount = 0f;
            _mite.gameObject.SetActive(false);

            // Once it lives in the hole: a smaller one, peeping out.
            _home = MakeMite("Mite at home", 0.55f);
            _home.gameObject.SetActive(false);
        }

        RectTransform MakeMite(string name, float size)
        {
            var body = UiKit.Image(_field, "circle", new Color(0.78f, 0.74f, 0.68f, 1f), name).rectTransform;
            body.anchorMin = body.anchorMax = Vector2.zero;
            body.sizeDelta = new Vector2(70f, 58f) * size;
            // Fuzz, two eyes, little legs: a dust mite, not a bug that bites.
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                var leg = UiKit.Image(body, "circle", new Color(0.55f, 0.5f, 0.45f, 1f), "Leg " + i).rectTransform;
                UiKit.Place(leg, new Vector2(0.5f, 0.5f), new Vector2(Mathf.Cos(a) * 36f, Mathf.Sin(a) * 26f - 6f) * size, new Vector2(16f, 16f) * size);
                leg.SetAsFirstSibling();
            }
            for (int side = -1; side <= 1; side += 2)
            {
                var eye = UiKit.Image(body, "circle", Color.white, "Eye").rectTransform;
                UiKit.Place(eye, new Vector2(0.5f, 0.5f), new Vector2(side * 13f, 8f) * size, new Vector2(20f, 22f) * size);
                var pupil = UiKit.Image(eye, "circle", new Color(0.08f, 0.08f, 0.1f), "Pupil").rectTransform;
                UiKit.Place(pupil, new Vector2(0.5f, 0.5f), new Vector2(0f, -2f) * size, new Vector2(10f, 12f) * size);
            }
            return body;
        }

        // A new floor: a chance it wanders out later, once the room is quiet.
        void OnFloorBuilt(FloorManager floors)
        {
            Hide();
            Held = 0f;
            if (Found || !Hole.HasValue || floors.FloorNumber < 2 || floors.InGauntlet) return;
            _floorChecked = Random.value < (ChanceForAll ?? Chance) ? floors.FloorNumber : -1;
        }

        // No hole to hold it in: it finds its own way, after a run's second world's boss.
        void OnKilled(Enemy enemy)
        {
            if (Found || Hole.HasValue || !(enemy is BossEnemy)) return;
            var floors = FloorManager.Instance;
            if (floors == null || floors.depth < 2 || !FloorLayout.IsBossFloor(floors.FloorNumber) || floors.biome == null || floors.biome.isBottom) return;
            MovedIn("A little dust mite moved into the corner of your screen. It brought you something.");
        }

        /// <summary>The mite is out on the screen now (tests, and the quiet moment).</summary>
        public void Wander()
        {
            if (Found) return;
            _mite.gameObject.SetActive(true);
            _at = new Vector2(Screen.width * Random.Range(0.3f, 0.7f), Screen.height * Random.Range(0.35f, 0.6f));
            _drift = Random.insideUnitCircle.normalized;
            _outUntil = Time.unscaledTime + 40f;
            _grabbed = false;
            Held = 0f;
            Place(_mite, _at);
        }

        void Hide()
        {
            if (_mite != null) _mite.gameObject.SetActive(false);
            _grabbed = false;
        }

        void Update()
        {
            var floors = FloorManager.Instance;
            bool inRun = floors != null && PlayerController.Instance != null;
            bool covered = PauseMenu.IsOpen || DevMenu.Open || FloorResults.IsOpen || InfoScreen.IsOpen;

            // At home in the hole, once found: peeping out and blinking, during runs.
            Rect? hole = Hole;
            bool home = Found && hole.HasValue && inRun && !covered;
            if (_home.gameObject.activeSelf != home) _home.gameObject.SetActive(home);
            if (home)
            {
                _blink -= Time.unscaledDeltaTime;
                if (_blink < -0.15f) _blink = Random.Range(2f, 6f);
                Place(_home, hole.Value.center + new Vector2(0f, -hole.Value.height * 0.35f));
                _home.localScale = new Vector3(1f, _blink < 0f ? 0.2f : 1f, 1f);
            }

            if (!inRun) { Hide(); return; }
            // The quiet moment: the floor it was due on, the room clear, nothing on top.
            if (!Out && _floorChecked == floors.FloorNumber && !floors.IsLocked && floors.LiveEnemies.Count == 0 && !covered && floors.FloorsBuilt > 0)
            {
                _floorChecked = -1;
                Wander();
            }
            if (!Out) return;
            if (covered) return;
            if (Time.unscaledTime > _outUntil && !_grabbed)
            {
                Hide();
                return;
            }

            // Grabbed by a finger (or the mouse): it follows; let go, it scuttles on.
            Vector2? finger = null;
            bool pressed = false;
            var touch = Touchscreen.current;
            if (touch != null)
            {
                foreach (var t in touch.touches)
                {
                    if (!t.press.isPressed) continue;
                    Vector2 p = t.position.ReadValue();
                    if (_grabbed || (p - _at).magnitude < 110f) { finger = p; pressed = t.press.wasPressedThisFrame; break; }
                }
            }
            var mouse = Mouse.current;
            if (!finger.HasValue && mouse != null && mouse.leftButton.isPressed)
            {
                Vector2 p = mouse.position.ReadValue();
                if (_grabbed || (p - _at).magnitude < 110f) { finger = p; pressed = mouse.leftButton.wasPressedThisFrame; }
            }
            if (finger.HasValue && (pressed || _grabbed))
            {
                _grabbed = true;
                _at = finger.Value;
            }
            else
            {
                _grabbed = false;
                // Scuttling about the middle of the screen, turning now and then.
                if (Random.value < Time.unscaledDeltaTime * 0.8f) _drift = Quaternion.Euler(0f, 0f, Random.Range(-90f, 90f)) * _drift;
                _at += _drift * 140f * Time.unscaledDeltaTime;
                Vector2 min = new Vector2(Screen.width * 0.15f, Screen.height * 0.2f), max = new Vector2(Screen.width * 0.85f, Screen.height * 0.85f);
                if (_at.x < min.x || _at.x > max.x) _drift.x = -_drift.x;
                if (_at.y < min.y || _at.y > max.y) _drift.y = -_drift.y;
                _at = new Vector2(Mathf.Clamp(_at.x, min.x, max.x), Mathf.Clamp(_at.y, min.y, max.y));
            }
            Place(_mite, _at);
            _mite.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 14f) * (_grabbed ? 12f : 5f));

            // In the hole, held there: the ring fills. Out of it, it drains.
            bool inHole = hole.HasValue && Grown(hole.Value, 40f).Contains(_at);
            Held = _grabbed && inHole ? Held + Time.unscaledDeltaTime : Mathf.Max(0f, Held - Time.unscaledDeltaTime * 2f);
            _ringFill.fillAmount = Held / HoldSeconds;
            if (Held >= HoldSeconds) MovedIn("The mite crawled into your camera. It lives there now, and it left you something.");
        }

        /// <summary>For tests: the mite held at this point for this long.</summary>
        public void HoldAt(Vector2 at, float seconds)
        {
            _at = at;
            _grabbed = true;
            Rect? hole = Hole;
            if (hole.HasValue && Grown(hole.Value, 40f).Contains(at)) Held += seconds;
            if (Held >= HoldSeconds) MovedIn("The mite crawled into your camera. It lives there now, and it left you something.");
        }

        static Rect Grown(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

        void Place(RectTransform rect, Vector2 screen)
        {
            float scale = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
            rect.anchoredPosition = screen / scale;
        }

        void MovedIn(string line)
        {
            if (Found) return;
            SaveSystem.Data.meta.worldSecrets.Add(SecretKey);
            SaveSystem.Save();
            Hide();
            Held = 0f;
            Sfx.Play(SfxId.Item);
            // Its present: something from the shelves, given now.
            var player = PlayerController.Instance;
            var assets = GameAssets.Instance;
            if (player != null && player.Items != null && assets != null && assets.items != null)
            {
                var picks = assets.items.RandomCommon(new System.Random(Random.Range(0, int.MaxValue)), 1);
                if (picks.Count > 0)
                {
                    player.Items.Add(picks[0]);
                    line += $" ({picks[0].displayName})";
                }
                Fx.Burst(player.transform.position + Vector3.up * 1.2f, UiKit.Gold, 30, 6f, 0.18f, 0.6f);
            }
            var hud = FindAnyObjectByType<Hud>();
            if (hud != null) hud.Toast(line, 6f);
        }
    }
}
