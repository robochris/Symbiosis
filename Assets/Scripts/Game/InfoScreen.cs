using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Shrunk
{
    /// <summary>
    /// A screen that takes over to say something properly: a letter, what a thing in the lab is for, the whole text of a
    /// hint that was too long for the bottom of the screen, or the catalogue of every item. The world waits behind it.
    /// Tap "Got it" (or Esc, B, Enter, E) to go back.
    /// </summary>
    public class InfoScreen : MonoBehaviour
    {
        static InfoScreen _instance;
        public static InfoScreen Instance => _instance;
        public static bool IsOpen => _instance != null && _instance._open;
        /// <summary>True while it is up, and for a moment after, so the press that closed it does not use something too.</summary>
        public static bool Blocking => IsOpen || (_instance != null && Time.unscaledTime - _instance._closedAt < 0.25f);
        public static int ClosedFrame = -1;
        /// <summary>Off in batch-mode tests, like the results screen, unless a test asks for it.</summary>
        public static bool ShowInTests;
        public static bool WillShow => !Application.isBatchMode || ShowInTests;

        public enum Mode { Text, Items }
        public Mode Showing { get; private set; }
        public string Title { get; private set; } = "";
        public string Body { get; private set; } = "";

        Canvas _canvas;
        RectTransform _root, _close;
        bool _open;
        float _openedAt, _closedAt = -10f, _timeBefore = 1f;

        // The catalogue.
        readonly List<ItemDefinition> _items = new List<ItemDefinition>();
        readonly List<Image> _tiles = new List<Image>();
        readonly List<RectTransform> _tileRects = new List<RectTransform>();
        Image _detailSwatch;
        Text _detailName, _detailTag, _detailText;
        int _selected, _columns;
        public int SelectedItem => _selected;
        public int ItemCount => _items.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("Info Screen");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<InfoScreen>();
        }

        /// <summary>Shows a heading and some words, full screen.</summary>
        public static void Show(string title, string body, string kicker = null)
        {
            if (!WillShow) return;
            if (_instance == null) Boot();
            _instance.Open(Mode.Text, title, body, kicker);
        }

        /// <summary>The catalogue: every item, found ones in colour, and what the chosen one does.</summary>
        public static void ShowItems()
        {
            if (!WillShow) return;
            if (_instance == null) Boot();
            _instance.Open(Mode.Items, "THE ITEM WALL", "", null);
        }

        void Open(Mode mode, string title, string body, string kicker)
        {
            EnsureCanvas();
            if (_root != null) Destroy(_root.gameObject);
            Showing = mode;
            Title = title ?? "";
            Body = body ?? "";
            _root = UiKit.Child("Screen", _canvas.transform);
            UiKit.Fill(_root);
            var back = _root.gameObject.AddComponent<Image>();
            back.color = new Color(0.03f, 0.04f, 0.07f, 0.94f);
            var vignette = UiKit.Image(_root, "vignette", Color.white, "Corners");
            UiKit.Fill(vignette.rectTransform);

            if (!string.IsNullOrEmpty(kicker))
            {
                var k = UiKit.Label(_root, "Kicker", Spaced(kicker), 26, UiKit.Dim);
                UiKit.Place(k.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(1600f, 40f));
            }
            var heading = UiKit.Label(_root, "Title", Title, 60, UiKit.Cream, TextAnchor.MiddleCenter, true);
            UiKit.Place(heading.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(1700f, 80f));

            if (mode == Mode.Text) BuildText();
            else BuildItems();

            _close = UiKit.Panel(_root, "Got It", UiKit.InkRaised, false);
            UiKit.Place(_close, new Vector2(0.5f, 0f), new Vector2(0f, 105f), new Vector2(420f, 92f));
            var ring = UiKit.Image(_close, "panel_edge", UiKit.Accent, "Ring");
            UiKit.Fill(ring.rectTransform);
            var label = UiKit.Label(_close, "Label", mode == Mode.Items ? "CLOSE" : "GOT IT", 36, UiKit.Cream, TextAnchor.MiddleCenter, true);
            UiKit.Fill(label.rectTransform);

            if (!_open) _timeBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
            _open = true;
            _openedAt = Time.unscaledTime;
            _canvas.gameObject.SetActive(true);
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Sfx.Play(SfxId.Item, 0.5f);
            PauseMenu.FitText();
        }

        static string Spaced(string kicker) => string.Join(" ", kicker.ToUpperInvariant().ToCharArray()).Replace("   ", "     ");

        void BuildText()
        {
            var card = UiKit.Panel(_root, "Card", UiKit.Ink);
            UiKit.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(1400f, 600f));
            bool longText = Body.Length > 220;
            var text = UiKit.Label(card, "Body", Body, longText ? 34 : 40, UiKit.Cream, longText ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            UiKit.Fill(text.rectTransform, 60f);
            text.lineSpacing = 1.15f;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 22;
            text.resizeTextMaxSize = text.fontSize;
        }

        void BuildItems()
        {
            _items.Clear();
            _tiles.Clear();
            _tileRects.Clear();
            var library = GameAssets.Instance != null ? GameAssets.Instance.items : null;
            if (library != null && library.items != null) foreach (var item in library.items) if (item != null) _items.Add(item);
            var found = SaveSystem.Data.meta.itemsFound;
            var bossItems = new HashSet<ItemType>(BossEnemy.Trophies.Values);
            int have = 0;
            foreach (var item in _items) if (found.Contains((int)item.type)) have++;

            var count = UiKit.Label(_root, "Count", $"{have} of {_items.Count} found  ·  gold frames are boss items", 28, UiKit.Dim);
            UiKit.Place(count.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -235f), new Vector2(1600f, 40f));

            // The grid on the left, sized to fit whatever number of items there is.
            var grid = UiKit.Panel(_root, "Grid", UiKit.Ink);
            UiKit.Place(grid, new Vector2(0.5f, 0.5f), new Vector2(-400f, -40f), new Vector2(1000f, 640f));
            _columns = 10;
            int rows = Mathf.Max(1, Mathf.CeilToInt(_items.Count / (float)_columns));
            float pitch = Mathf.Min(940f / _columns, 580f / rows);
            float size = pitch * 0.82f;
            for (int i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                bool known = found.Contains((int)item.type);
                int column = i % _columns, row = i / _columns;
                Vector2 at = new Vector2((column - (_columns - 1) * 0.5f) * pitch, ((rows - 1) * 0.5f - row) * pitch);
                var tile = UiKit.Child("Item " + i, grid);
                UiKit.Place(tile, new Vector2(0.5f, 0.5f), at, Vector2.one * pitch);
                if (bossItems.Contains(item.type))
                {
                    var frame = UiKit.Image(tile, "circle", UiKit.Gold, "Frame");
                    UiKit.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * (size + 8f));
                }
                Color colour = known && item.material != null ? item.material.color : new Color(0.16f, 0.18f, 0.24f);
                colour.a = 1f;
                var swatch = UiKit.Image(tile, "circle", colour, "Swatch");
                UiKit.Place(swatch.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * size);
                if (!known)
                {
                    var mark = UiKit.Label(swatch.rectTransform, "?", "?", Mathf.RoundToInt(size * 0.5f), UiKit.Dim);
                    UiKit.Fill(mark.rectTransform);
                }
                var ring = UiKit.Image(tile, "ring", UiKit.Accent, "Selected");
                UiKit.Place(ring.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * (size + 16f));
                ring.enabled = false;
                _tiles.Add(ring);
                _tileRects.Add(tile);
            }

            // What the chosen one is, on the right.
            var detail = UiKit.Panel(_root, "Detail", UiKit.InkRaised);
            UiKit.Place(detail, new Vector2(0.5f, 0.5f), new Vector2(530f, -40f), new Vector2(760f, 640f));
            _detailSwatch = UiKit.Image(detail, "circle", Color.white, "Swatch");
            UiKit.Place(_detailSwatch.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(130f, 130f));
            _detailName = UiKit.Label(detail, "Name", "", 44, UiKit.Cream, TextAnchor.MiddleCenter, true);
            UiKit.Place(_detailName.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -225f), new Vector2(700f, 60f));
            _detailTag = UiKit.Label(detail, "Tag", "", 26, UiKit.Gold);
            UiKit.Place(_detailTag.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -272f), new Vector2(700f, 36f));
            _detailText = UiKit.Label(detail, "Does", "", 32, UiKit.Cream, TextAnchor.UpperCenter);
            UiKit.Place(_detailText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -310f), new Vector2(680f, 300f), new Vector2(0.5f, 1f));
            _detailText.lineSpacing = 1.1f;

            _selected = 0;
            for (int i = 0; i < _items.Count; i++) if (found.Contains((int)_items[i].type)) { _selected = i; break; }
            Select(_selected);
        }

        /// <summary>Picks an item in the catalogue and shows what it does.</summary>
        public void Select(int index)
        {
            if (Showing != Mode.Items || _items.Count == 0) return;
            _selected = Mathf.Clamp(index, 0, _items.Count - 1);
            for (int i = 0; i < _tiles.Count; i++) _tiles[i].enabled = i == _selected;
            var item = _items[_selected];
            bool known = SaveSystem.Data.meta.itemsFound.Contains((int)item.type);
            bool boss = new HashSet<ItemType>(BossEnemy.Trophies.Values).Contains(item.type);
            Color colour = known && item.material != null ? item.material.color : new Color(0.16f, 0.18f, 0.24f);
            colour.a = 1f;
            _detailSwatch.color = colour;
            _detailName.text = known ? item.displayName : "???";
            _detailTag.text = boss ? "BOSS ITEM" : "";
            _detailText.text = known ? item.Blurb : boss ? "Not found yet. A boss leaves this the first time it is beaten." : "Not found yet. It is out there somewhere.";
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            _closedAt = Time.unscaledTime;
            ClosedFrame = Time.frameCount;
            if (_canvas != null) _canvas.gameObject.SetActive(false);
            // Back to however the world was running, unless something else (the pause menu, the results) holds it.
            if (!PauseMenu.IsOpen && !FloorResults.IsOpen) Time.timeScale = _timeBefore;
        }

        void EnsureCanvas()
        {
            if (_canvas != null) return;
            var go = new GameObject("Info Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 85; // over the HUD, the radio, the cards and the results
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
        }

        void Update()
        {
            if (!_open) return;
            var keyboard = Keyboard.current;
            var pad = Gamepad.current;
            bool ready = Time.unscaledTime - _openedAt > 0.25f;

            Vector2? press = null;
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) press = mouse.position.ReadValue();
            var screen = Touchscreen.current;
            if (screen != null && screen.primaryTouch.press.wasPressedThisFrame) press = screen.primaryTouch.position.ReadValue();

            bool back = (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame || keyboard.hKey.wasPressedThisFrame))
                        || (pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame));
            bool confirm = (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
                           || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            if (!ready) return;
            if (back || (confirm && Showing == Mode.Text))
            {
                Close();
                return;
            }

            if (Showing == Mode.Items)
            {
                int move = 0;
                if (keyboard != null)
                {
                    if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) move += 1;
                    if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) move -= 1;
                    if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame) move += _columns;
                    if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame) move -= _columns;
                }
                if (pad != null)
                {
                    if (pad.dpad.right.wasPressedThisFrame) move += 1;
                    if (pad.dpad.left.wasPressedThisFrame) move -= 1;
                    if (pad.dpad.down.wasPressedThisFrame) move += _columns;
                    if (pad.dpad.up.wasPressedThisFrame) move -= _columns;
                }
                if (move != 0 && _items.Count > 0) Select((_selected + move + _items.Count * 4) % _items.Count);
                if (confirm) { Close(); return; }
            }

            if (!press.HasValue) return;
            if (RectTransformUtility.RectangleContainsScreenPoint(_close, press.Value, null)) { Close(); return; }
            if (Showing == Mode.Text) { Close(); return; }
            for (int i = 0; i < _tileRects.Count; i++)
            {
                if (!RectTransformUtility.RectangleContainsScreenPoint(_tileRects[i], press.Value, null)) continue;
                Select(i);
                Sfx.Play(SfxId.Blocked, 0.4f);
                return;
            }
        }
    }
}
