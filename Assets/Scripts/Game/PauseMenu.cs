using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Shrunk
{
    /// <summary>
    /// The pause menu: resume, the options, and the way back to the lab. Esc, P or the Start button opens it;
    /// on a phone, the pause button in the top-left corner. It builds its own panel, so it needs nothing set up in the scene.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        public static PauseMenu Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._open;

        public string labScene = "Lab";

        class Row
        {
            /// <summary>0 the first page, 1 "More options".</summary>
            public int page;
            public string label;
            public Func<string> value;
            public Action use;
            public RectTransform rect;
            public Text text;
            public Image background;
        }

        readonly List<Row> _rows = new List<Row>();
        GameObject _panel;
        RectTransform _pauseButton;
        Font _font;
        int _selected;
        bool _open;

        public int RowCount => _rows.Count;
        public string RowText(int index) => _rows[index].text.text;

        void Awake()
        {
            Instance = this;
            _font = UiKit.TextFont;
            Build();
            Close();
            Apply();
            StartCoroutine(FitTextSoon());
        }

        void OnEnable() => GameSettings.Changed += Apply;

        void OnDisable() => GameSettings.Changed -= Apply;

        // A call, a text, a swipe home: the game waits on the pause menu rather than playing on without you.
        // Not in the editor, where a test or a click on another window would pause it.
        void OnApplicationPause(bool paused)
        {
            if (paused && !_open && !Application.isEditor && _panel != null && !FloorResults.IsOpen && !InfoScreen.IsOpen) Open();
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                Time.timeScale = 1f;
            }
        }

        // ---------- the rows ----------

        void Build()
        {
            _panel = new GameObject("Pause Menu", typeof(RectTransform), typeof(Image));
            var panel = (RectTransform)_panel.transform;
            panel.SetParent(transform, false);
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            _panel.GetComponent<Image>().color = new Color(0.03f, 0.04f, 0.07f, 0.9f);
            var corners = new GameObject("Corners", typeof(RectTransform), typeof(Image));
            UiKit.Fill((RectTransform)corners.transform).SetParent(panel, false);
            UiKit.Fill((RectTransform)corners.transform);
            corners.GetComponent<Image>().sprite = UiKit.Art("vignette");
            corners.GetComponent<Image>().raycastTarget = false;

            var heading = MakeText(panel, "PAUSED", 56, new Vector2(0f, 445f), new Vector2(900f, 70f));
            heading.fontStyle = FontStyle.Bold;
            heading.color = UiKit.Cream;
            // A card behind what is being carried, down the left.
            var carryCard = UiKit.Panel(panel, "Carrying Card", UiKit.Ink);
            UiKit.Place(carryCard, new Vector2(0.5f, 0.5f), new Vector2(-680f, -170f), new Vector2(480f, 880f));
            // Down the left, clear of the options: the level, and in a run what is being carried and what it does.
            // Below the counts in the top corner, so the two never print over each other.
            _carrying = MakeText(panel, "", 24, new Vector2(-680f, -175f), new Vector2(430f, 850f));
            _carrying.alignment = TextAnchor.UpperLeft;
            _carrying.horizontalOverflow = HorizontalWrapMode.Wrap;
            _carrying.verticalOverflow = VerticalWrapMode.Truncate;

            // The first page: what gets changed mid-run.
            Add("Resume", null, Close);
            Add("Camera", () => CameraName(GameSettings.Camera), () => GameSettings.Camera = CameraFollow.After(GameSettings.Camera));
            Add("Aim assist", () => Level(GameSettings.AimAssist, "Off", "Low", "Medium", "Full"), () => GameSettings.AimAssist = Next(GameSettings.AimAssist, 0f, 0.35f, 0.7f, 1f));
            Add("Look speed", () => Level((GameSettings.LookSpeed - 0.4f) / 1.1f, "Slowest", "Slow", "Normal", "Fast"), () => GameSettings.LookSpeed = Next(GameSettings.LookSpeed, 0.4f, 0.6f, 1f, 1.5f));
            Add("Looking up and down", () => GameSettings.LockVertical ? "Locked" : "Free", () => GameSettings.LockVertical = !GameSettings.LockVertical);
            Add("Aim stick", () => GameSettings.FloatingAim ? "Follows your thumb" : "Stays put", () => GameSettings.FloatingAim = !GameSettings.FloatingAim);
            Add("Difficulty", () => GameSettings.Relaxed ? "Relaxed (+2 health)" : "As intended", () => GameSettings.Relaxed = !GameSettings.Relaxed);
            Add("Sound", () => Level(GameSettings.Volume, "Off", "Quiet", "Full"), () => GameSettings.Volume = Next(GameSettings.Volume, 0f, 0.5f, 1f));
            Add("Music", () => Level(GameSettings.MusicVolume, "Off", "Quiet", "Full"), () => GameSettings.MusicVolume = Next(GameSettings.MusicVolume, 0f, 0.5f, 1f));
            Add("More options", null, () => ShowPage(1));

            // The second page: set once and left.
            _adding = 1;
            Add("Back", null, () => ShowPage(0));
            Add("Text size", () => Level((GameSettings.TextSize - 0.85f) / 0.3f, "Smaller", "Normal", "Larger"), () => GameSettings.TextSize = Next(GameSettings.TextSize, 0.85f, 1f, 1.15f));
            Add("Screen shake", () => GameSettings.ScreenShake ? "On" : "Off", () => GameSettings.ScreenShake = !GameSettings.ScreenShake);
            Add("Warning marks", () => new[] { "Red", "Yellow", "Blue" }[GameSettings.WarningColour], () => GameSettings.WarningColour = (GameSettings.WarningColour + 1) % 3);
            Add("Firing (PC)", () => GameSettings.ToggleFire ? "Click to start and stop" : "Hold to fire", () => GameSettings.ToggleFire = !GameSettings.ToggleFire);
            Add("Assist: can't lose", () => GameSettings.NoDeath ? "On" : "Off", () => GameSettings.NoDeath = !GameSettings.NoDeath);
            Add("Battery saver", () => GameSettings.BatterySaver ? "On (30 fps, cooler phone)" : "Off (60 fps)", () => GameSettings.BatterySaver = !GameSettings.BatterySaver);
            Add("Vibration (phone)", () => GameSettings.Vibration ? "On" : "Off", () => GameSettings.Vibration = !GameSettings.Vibration);
            Add("Touch controls", () => GameSettings.LeftHanded ? "Left-handed" : "Right-handed", () => GameSettings.LeftHanded = !GameSettings.LeftHanded);
            Add("Enemy arrows", () => GameSettings.EnemyArrows ? "On" : "Off", () => GameSettings.EnemyArrows = !GameSettings.EnemyArrows);
            Add("Damage numbers", () => GameSettings.DamageNumbers ? "On" : "Off", () => GameSettings.DamageNumbers = !GameSettings.DamageNumbers);
            Add("Radio chatter", () => new[] { "Off", "Less", "Normal" }[GameSettings.Radio], () => GameSettings.Radio = (GameSettings.Radio + 1) % 3);
            _adding = 0;

            // In a run: leave without losing it. In the lab: close the game.
            if (FloorManager.Instance != null || FindAnyObjectByType<RunDirector>() != null)
            {
                Add("Save and go to the lab", null, GoToLab);
            }
            else
            {
                Add("Quit game", null, Application.Quit);
            }

            var onPage = new int[2];
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                int slot = onPage[row.page]++;
                var go = new GameObject(row.label, typeof(RectTransform), typeof(Image));
                row.rect = (RectTransform)go.transform;
                row.rect.SetParent(panel, false);
                row.rect.anchorMin = row.rect.anchorMax = row.rect.pivot = new Vector2(0.5f, 0.5f);
                // Fourteen rows and the heading, inside the 1080 the canvas is laid out for.
                row.rect.anchoredPosition = new Vector2(0f, 370f - slot * 63f);
                row.rect.sizeDelta = new Vector2(900f, 57f);
                row.background = go.GetComponent<Image>();
                row.background.sprite = UiKit.Art("pill");
                row.background.type = Image.Type.Sliced;
                row.background.pixelsPerUnitMultiplier = 1.1f;
                row.text = MakeText(row.rect, "", 33, Vector2.zero, new Vector2(860f, 55f));
            }

            // Pause button, top of the screen just right of the camera label.
            var button = new GameObject("Pause Button", typeof(RectTransform), typeof(Image));
            _pauseButton = (RectTransform)button.transform;
            _pauseButton.SetParent(transform, false);
            // Top right, just left of where the map sits.
            _pauseButton.anchorMin = _pauseButton.anchorMax = new Vector2(1f, 1f);
            _pauseButton.pivot = new Vector2(0.5f, 0.5f);
            _pauseButton.anchoredPosition = new Vector2(-350f, -76f);
            _pauseButton.sizeDelta = new Vector2(84f, 84f);
            var round = button.GetComponent<Image>();
            round.sprite = UiKit.Art("circle");
            round.color = new Color(0.04f, 0.06f, 0.1f, 0.5f);
            var icon = UiKit.Image(_pauseButton, "icon_pause", new Color(1f, 0.97f, 0.9f, 0.9f), "Icon");
            UiKit.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36f, 36f));
        }

        int _adding, _page;

        void Add(string label, Func<string> value, Action use)
        {
            _rows.Add(new Row { page = _adding, label = label, value = value, use = use });
        }

        /// <summary>Which page of options is showing: 0 the first, 1 "More options".</summary>
        public int Page => _page;

        public void ShowPage(int page)
        {
            _page = page;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].page != page) continue;
                _selected = i;
                break;
            }
            Refresh();
        }

        Text MakeText(Transform parent, string content, int size, Vector2 position, Vector2 box)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = box;
            var text = go.GetComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.text = content;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return text;
        }

        static string CameraName(CameraMode mode) => CameraFollow.NameOf(mode);

        // Picks the name for a 0-1 value from evenly spaced names.
        static string Level(float value01, params string[] names) =>
            names[Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(value01) * (names.Length - 1)), 0, names.Length - 1)];

        // The step after the current one, wrapping round.
        static float Next(float current, params float[] steps)
        {
            int nearest = 0;
            for (int i = 1; i < steps.Length; i++)
            {
                if (Mathf.Abs(steps[i] - current) < Mathf.Abs(steps[nearest] - current)) nearest = i;
            }
            return steps[(nearest + 1) % steps.Length];
        }

        // ---------- open, close, use ----------

        Canvas _canvas;
        int _orderBefore;

        public void Open()
        {
            // Over everything while it is up: the radio, the item strip and any card sit under the menu, not on it.
            if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
            if (_canvas != null && !_open)
            {
                _orderBefore = _canvas.sortingOrder;
                _canvas.sortingOrder = 75;
            }
            _open = true;
            _page = 0;
            _selected = 0;
            _panel.SetActive(true);
            _panel.transform.SetAsLastSibling();
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Refresh();
        }

        public void Close()
        {
            if (_canvas != null && _open) _canvas.sortingOrder = _orderBefore;
            _open = false;
            if (_panel != null) _panel.SetActive(false);
            Time.timeScale = 1f;
        }

        /// <summary>Does what clicking that row does.</summary>
        public void Use(int index)
        {
            if (index < 0 || index >= _rows.Count) return;
            _rows[index].use?.Invoke();
            if (_open) Refresh();
        }

        public int RowNamed(string label)
        {
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].label == label) return i;
            return -1;
        }

        void GoToLab()
        {
            // The run was saved at the start of this floor; it carries on from there next time.
            SaveSystem.Save();
            RunSave run = SaveSystem.Data.run;
            if (run.active) RunDirector.LastRunMessage = $"Run saved at the start of floor {run.floorNumber}. The portal will take you back to it.";
            Close();
            Fade.LoadScene(labScene);
        }

        Text _carrying;

        /// <summary>The words down the left of the pause menu: the level, then each item carried and what it does.</summary>
        public static string CarryingText()
        {
            var lines = new System.Text.StringBuilder();
            lines.Append(Progress.Summary()).Append("\n\n");
            var player = PlayerController.Instance;
            var items = player != null ? player.Items : null;
            if (FloorManager.Instance == null || items == null) return lines.ToString().TrimEnd();
            lines.Append($"Kills this run: {RunState.Kills}\n\n");
            if (items.Collected.Count == 0) return lines.Append("CARRYING\nNothing yet.").ToString();
            lines.Append("CARRYING\n");
            var seen = new System.Collections.Generic.List<ItemType>();
            foreach (var item in items.Collected)
            {
                if (seen.Contains(item.type)) continue;
                seen.Add(item.type);
                int count = items.Count(item.type);
                lines.Append(count > 1 ? $"{item.displayName} ×{count}" : item.displayName).Append(": ").Append(item.description).Append("\n");
            }
            return lines.ToString().TrimEnd();
        }

        void Refresh()
        {
            if (_carrying != null) _carrying.text = CarryingText();
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                if (row.rect != null && row.rect.gameObject.activeSelf != (row.page == _page)) row.rect.gameObject.SetActive(row.page == _page);
                row.text.text = row.value != null ? $"{row.label}:  {row.value()}" : row.label;
                row.background.color = i == _selected ? new Color(0.42f, 0.9f, 1f, 0.42f) : new Color(1f, 1f, 1f, 0.07f);
            }
        }

        // Pushes the options onto the things they control. Runs at start and whenever one changes.
        // Each scaler's own size as built, so the text size setting always works from the same starting point.
        static readonly Dictionary<CanvasScaler, Vector2> BuiltSizes = new Dictionary<CanvasScaler, Vector2>();

        /// <summary>Applies the text size to every canvas on screen.</summary>
        public static void FitText()
        {
            float size = GameSettings.TextSize;
            foreach (var scaler in FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None))
            {
                if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) continue;
                if (!BuiltSizes.TryGetValue(scaler, out var built))
                {
                    built = scaler.referenceResolution;
                    BuiltSizes[scaler] = built;
                }
                scaler.referenceResolution = built / size;
            }
        }

        System.Collections.IEnumerator FitTextSoon()
        {
            // The radio and the cards build their own canvases as the scene starts.
            yield return new WaitForSecondsRealtime(0.5f);
            FitText();
        }

        void Apply()
        {
            AudioListener.volume = GameSettings.Volume;
            FitText();

            var follow = CameraFollow.Instance != null ? CameraFollow.Instance : FindAnyObjectByType<CameraFollow>();
            if (follow != null)
            {
                follow.lockVertical = GameSettings.LockVertical;
                if (follow.mode != GameSettings.Camera) follow.SetMode(GameSettings.Camera);
            }

            var touch = FindAnyObjectByType<TouchControls>();
            if (touch != null) touch.leftHanded = GameSettings.LeftHanded;

            var player = PlayerController.Instance != null ? PlayerController.Instance : FindAnyObjectByType<PlayerController>();
            if (player != null && player.weapon != null) player.weapon.aimAssistStrength = GameSettings.AimAssist;
        }

        void Update()
        {
            // The results screen is a menu of its own; the pause menu waits until it is gone.
            if (FloorResults.IsOpen || FloorResults.ClosedFrame == Time.frameCount) return;
            if (InfoScreen.IsOpen || InfoScreen.ClosedFrame == Time.frameCount) return;
            var keyboard = Keyboard.current;
            var pad = Gamepad.current;
            bool toggle = (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.pKey.wasPressedThisFrame))
                          || (pad != null && pad.startButton.wasPressedThisFrame);

            // Where the pointer went down this frame, if it did.
            Vector2? press = null;
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) press = mouse.position.ReadValue();
            var screen = Touchscreen.current;
            if (screen != null && screen.primaryTouch.press.wasPressedThisFrame) press = screen.primaryTouch.position.ReadValue();

            if (!_open)
            {
                bool tapped = press.HasValue && _pauseButton.gameObject.activeInHierarchy
                              && RectTransformUtility.RectangleContainsScreenPoint(_pauseButton, press.Value, null);
                if (toggle || tapped) Open();
                return;
            }

            if (toggle)
            {
                Close();
                return;
            }

            if (press.HasValue)
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (_rows[i].page != _page) continue;
                    if (RectTransformUtility.RectangleContainsScreenPoint(_rows[i].rect, press.Value, null))
                    {
                        _selected = i;
                        Use(i);
                        return;
                    }
                }
            }

            // Keyboard and gamepad: up and down to choose, Enter or the south button to use.
            int move = 0;
            if (keyboard != null)
            {
                if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame) move++;
                if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame) move--;
            }
            if (pad != null)
            {
                if (pad.dpad.down.wasPressedThisFrame) move++;
                if (pad.dpad.up.wasPressedThisFrame) move--;
            }
            if (move != 0)
            {
                // Round the rows of the page that is showing.
                for (int step = 0; step < _rows.Count; step++)
                {
                    _selected = (_selected + move + _rows.Count) % _rows.Count;
                    if (_rows[_selected].page == _page) break;
                }
                Refresh();
            }

            bool confirm = (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
                           || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            if (confirm) Use(_selected);
        }
    }
}
