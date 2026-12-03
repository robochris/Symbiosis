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
            if (_panel != null) Destroy(_panel);
            if (Instance == this)
            {
                Instance = null;
                Time.timeScale = 1f;
            }
        }

        // ---------- the rows ----------

        void Build()
        {
            _panel = new GameObject("Pause Menu", typeof(Canvas), typeof(CanvasScaler));
            var canvas = _panel.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90; // over the HUD, the radio, the cards and the results
            var scaler = _panel.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            var shade = UiKit.Image(_panel.transform, "circle", new Color(0.025f, 0.035f, 0.06f, 0.96f), "Shade");
            shade.sprite = null;
            UiKit.Fill(shade.rectTransform);
            _shade = shade;
            // Soft motes drifting up behind everything, in the world's own colour: the page is alive, not a wall.
            for (int i = 0; i < MoteCount; i++)
            {
                var mote = UiKit.Image(_panel.transform, "circle", new Color(1f, 1f, 1f, 0f), "Mote " + i);
                mote.rectTransform.anchorMin = mote.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                _motes.Add(mote);
                _moteSeed.Add(new Vector4(UnityEngine.Random.value, UnityEngine.Random.value, UnityEngine.Random.Range(0.5f, 1f), UnityEngine.Random.Range(30f, 110f)));
            }
            var corners = UiKit.Image(_panel.transform, "vignette", Color.white, "Corners");
            UiKit.Fill(corners.rectTransform);

            // Everything sits in one block in the middle, 1400 wide: the run on the left, the options on the right.
            var body = UiKit.Child("Body", _panel.transform);
            UiKit.Place(body, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(1400f, 900f));
            var panel = body;

            var heading = UiKit.Label(panel, "Heading", "PAUSED", 52, UiKit.Cream, TextAnchor.MiddleLeft, true);
            UiKit.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 20f), new Vector2(600f, 70f), new Vector2(0f, 0f));
            // Where the run is, beside it, in the world's colour.
            _where = UiKit.Label(panel, "Where", "", 30, UiKit.Accent, TextAnchor.MiddleLeft, true);
            UiKit.Place(_where.rectTransform, new Vector2(0f, 1f), new Vector2(250f, 20f), new Vector2(1100f, 70f), new Vector2(0f, 0f));

            // The run, down the left: the level and the bar, the counts, and what is being carried.
            var carryCard = UiKit.Panel(panel, "Carrying Card", UiKit.Ink);
            UiKit.Place(carryCard, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(580f, 900f), new Vector2(0f, 0.5f));
            _carrying = UiKit.Label(carryCard, "Summary", "", 26, UiKit.Cream, TextAnchor.UpperLeft);
            UiKit.Place(_carrying.rectTransform, new Vector2(0f, 1f), new Vector2(34f, -30f), new Vector2(512f, 190f), new Vector2(0f, 1f));
            _carrying.horizontalOverflow = HorizontalWrapMode.Wrap;
            _carrying.verticalOverflow = VerticalWrapMode.Truncate;
            _carryHeader = UiKit.Label(carryCard, "Carrying", "CARRYING", 24, UiKit.Dim, TextAnchor.MiddleLeft, true);
            UiKit.Place(_carryHeader.rectTransform, new Vector2(0f, 1f), new Vector2(34f, -236f), new Vector2(512f, 36f), new Vector2(0f, 1f));
            _itemGrid = UiKit.Child("Items", carryCard);
            UiKit.Place(_itemGrid, new Vector2(0f, 1f), new Vector2(34f, -282f), new Vector2(512f, 360f), new Vector2(0f, 1f));
            _itemDetail = UiKit.Label(carryCard, "Item", "", 26, UiKit.Cream, TextAnchor.UpperLeft);
            UiKit.Place(_itemDetail.rectTransform, new Vector2(0f, 0f), new Vector2(34f, 30f), new Vector2(512f, 220f), new Vector2(0f, 0f));
            _itemDetail.horizontalOverflow = HorizontalWrapMode.Wrap;
            _itemDetail.verticalOverflow = VerticalWrapMode.Truncate;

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
            // While the dev menu is built in: a sure way in, for a phone where a three-finger tap is fiddly.
            if (DevMenu.Enabled) Add("Dev menu", () => "Test anything", () => { Close(); DevMenu.Show(); });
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
            var perPage = new int[2];
            foreach (var row in _rows) perPage[row.page]++;
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                int slot = onPage[row.page]++;
                float pitch = Mathf.Min(74f, 900f / perPage[row.page]);
                var go = new GameObject(row.label, typeof(RectTransform), typeof(Image));
                row.rect = (RectTransform)go.transform;
                row.rect.SetParent(panel, false);
                row.rect.anchorMin = row.rect.anchorMax = new Vector2(1f, 1f);
                row.rect.pivot = new Vector2(1f, 1f);
                row.rect.anchoredPosition = new Vector2(0f, -slot * pitch);
                row.rect.sizeDelta = new Vector2(760f, pitch - 10f);
                row.background = go.GetComponent<Image>();
                row.background.sprite = UiKit.Art("pill");
                row.background.type = Image.Type.Sliced;
                row.background.pixelsPerUnitMultiplier = 1.1f;
                row.text = MakeText(row.rect, "", 31, Vector2.zero, new Vector2(720f, pitch - 10f));
            }

            // Pause button, top of the screen just right of the camera label.
            var button = new GameObject("Pause Button", typeof(RectTransform), typeof(Image));
            _pauseButton = (RectTransform)button.transform;
            _pauseButton.SetParent(transform, false);
            // Top right, in the corner; the map sits under it.
            _pauseButton.anchorMin = _pauseButton.anchorMax = new Vector2(1f, 1f);
            _pauseButton.pivot = new Vector2(0.5f, 0.5f);
            _pauseButton.anchoredPosition = new Vector2(-76f, -68f);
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

        public void Open()
        {
            _open = true;
            _picked = null;
            _shownItems = -1;
            _page = 0;
            _selected = 0;
            _panel.SetActive(true);
            _panel.transform.SetAsLastSibling();
            Dress();
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Refresh();
        }

        // ---------- the look ----------

        const int MoteCount = 18;
        Image _shade;
        Text _where;
        Color _tint = UiKit.Accent;
        readonly System.Collections.Generic.List<Image> _motes = new System.Collections.Generic.List<Image>();
        readonly System.Collections.Generic.List<Vector4> _moteSeed = new System.Collections.Generic.List<Vector4>();

        /// <summary>The colour the page took from the world, for tests.</summary>
        public Color Tint => _tint;

        // The page takes on the world it is paused over: its sky, deepened, behind everything, and its name on top.
        void Dress()
        {
            var floors = FloorManager.Instance;
            var biome = floors != null ? floors.biome : null;
            Color sky = biome != null ? biome.skyColor : new Color(0.2f, 0.3f, 0.45f);
            Color.RGBToHSV(sky, out float h, out float sat, out float v);
            _tint = Color.HSVToRGB(h, Mathf.Clamp01(sat * 0.9f + 0.15f), 0.95f);
            if (_shade != null)
            {
                Color deep = Color.HSVToRGB(h, Mathf.Clamp01(sat * 0.8f + 0.2f), 0.13f);
                deep.a = 0.95f;
                _shade.color = deep;
            }
            if (_where != null)
            {
                _where.color = _tint;
                _where.text = biome == null ? "the lab"
                    : biome.isBottom ? (biome.id == "machine" ? "·  the machine room" : "·  the bottom")
                    : $"·  {biome.displayName.ToLowerInvariant()}  ·  floor {FloorLayout.FloorOfBiome(floors.FloorNumber)}" + (floors.depth > 1 ? $"  ·  depth {floors.depth}" : "");
            }
        }

        void LateUpdate()
        {
            if (!_open || _motes.Count == 0) return;
            float t = Time.unscaledTime;
            for (int i = 0; i < _motes.Count; i++)
            {
                Vector4 seed = _moteSeed[i];
                // Up the screen, slowly, each at its own pace, swaying; round again from the bottom.
                float rise = (seed.y + t * 0.025f * seed.z) % 1f;
                float x = (seed.x - 0.5f) * 1900f + Mathf.Sin(t * 0.4f * seed.z + i) * 40f;
                float y = (rise - 0.5f) * 1200f;
                var rect = _motes[i].rectTransform;
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = Vector2.one * seed.w;
                Color c = _tint;
                c.a = 0.07f * Mathf.Sin(rise * Mathf.PI) * seed.z;
                _motes[i].color = c;
            }
        }

        public void Close()
        {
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

        Text _carrying, _carryHeader, _itemDetail;
        RectTransform _itemGrid;
        readonly List<(RectTransform rect, ItemDefinition item)> _squares = new List<(RectTransform, ItemDefinition)>();
        int _shownItems = -1;
        ItemDefinition _picked;

        /// <summary>The level, the bar toward the next, and the run's counts: the top of the pause menu's left card.</summary>
        public static string RunText()
        {
            var lines = new System.Text.StringBuilder(Progress.Summary());
            if (FloorManager.Instance != null)
                lines.Append($"\n\nFloor {FloorManager.Instance.FloorNumber}   ·   {RunState.Kills} kills   ·   {RunState.Coins} coins   ·   {RunState.Samples} samples");
            return lines.ToString();
        }

        void RefreshItems()
        {
            var player = PlayerController.Instance;
            var items = player != null && FloorManager.Instance != null ? player.Items : null;
            bool inRun = items != null;
            _carryHeader.gameObject.SetActive(inRun);
            _itemGrid.gameObject.SetActive(inRun);
            _itemDetail.gameObject.SetActive(inRun);
            if (!inRun) return;
            if (items.Collected.Count != _shownItems)
            {
                _shownItems = items.Collected.Count;
                foreach (var square in _squares) Destroy(square.rect.gameObject);
                _squares.Clear();
                var bossItems = new HashSet<ItemType>(BossEnemy.Trophies.Values);
                var seen = new List<ItemType>();
                const int perRow = 7;
                const float size = 60f, gap = 12f;
                foreach (var item in items.Collected)
                {
                    if (seen.Contains(item.type) || seen.Count >= perRow * 5) continue;
                    seen.Add(item.type);
                    int i = _squares.Count;
                    var rect = UiKit.Child(item.displayName, _itemGrid);
                    UiKit.Place(rect, new Vector2(0f, 1f), new Vector2((i % perRow) * (size + gap), -(i / perRow) * (size + gap)), new Vector2(size, size), new Vector2(0f, 1f));
                    var back = rect.gameObject.AddComponent<Image>();
                    back.sprite = UiKit.Art("pill");
                    back.type = Image.Type.Sliced;
                    back.color = bossItems.Contains(item.type) ? UiKit.Gold : new Color(1f, 1f, 1f, 0.12f);
                    var dot = UiKit.Image(rect, "circle", Opaque(item.material != null ? item.material.color : Color.white), "Colour");
                    UiKit.Fill(dot.rectTransform, 10f);
                    int count = items.Count(item.type);
                    if (count > 1)
                    {
                        var many = UiKit.Label(rect, "Count", "×" + count, 20, UiKit.Cream, TextAnchor.LowerRight, true);
                        UiKit.Fill(many.rectTransform, 2f);
                    }
                    _squares.Add((rect, item));
                }
                if (_picked == null && _squares.Count > 0) _picked = _squares[_squares.Count - 1].item;
            }
            _carryHeader.text = _squares.Count == 0 ? "CARRYING" : $"CARRYING   ·   {_squares.Count} kinds   ·   tap one to read it";
            foreach (var square in _squares)
                square.rect.localScale = Vector3.one * (square.item == _picked ? 1.12f : 1f);
            if (_picked == null) _itemDetail.text = "Nothing yet. Items are found in rooms, bought in shops and dropped by bosses.";
            else
            {
                int count = items.Count(_picked.type);
                _itemDetail.text = $"<b>{_picked.displayName}{(count > 1 ? " ×" + count : "")}</b>\n{_picked.description}";
            }
        }

        static Color Opaque(Color colour)
        {
            colour.a = 1f;
            return colour;
        }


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
            if (_carrying != null) _carrying.text = RunText();
            if (_itemGrid != null) RefreshItems();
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
                foreach (var square in _squares)
                {
                    if (square.rect == null || !RectTransformUtility.RectangleContainsScreenPoint(square.rect, press.Value, null)) continue;
                    _picked = square.item;
                    Refresh();
                    return;
                }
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
