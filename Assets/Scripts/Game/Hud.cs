using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Shrunk
{
    /// <summary>Everything drawn over the game: health, coins and samples, the dodge and hero power meters, and item messages.</summary>
    public class Hud : MonoBehaviour
    {
        [Tooltip("One per point of health. More are added automatically if max health goes up.")]
        public Image[] healthPips;
        public Text killsText;
        [Tooltip("Optional; only shown in scenes with a FloorManager.")]
        public Text floorText;
        public Text resourcesText;
        [Tooltip("In the lab only: the level, the XP bar and what the next level gives.")]
        public Text levelText;
        [Tooltip("Describes the item you are standing next to, and announces items you pick up.")]
        public Text promptText;
        [Tooltip("Radial fill over the dodge button; full when the dodge is ready.")]
        public Image dodgeFill;
        [Tooltip("Radial fill over the hero power button; full when it is ready.")]
        public Image powerFill;
        public Text powerLabel;
        [Tooltip("Keyboard hint, shown only when touch controls are off.")]
        public GameObject desktopHint;
        [Tooltip("Dot in the middle of the screen; shown in shoulder and first-person views.")]
        public Image crosshair;
        [Tooltip("Text on the camera button.")]
        public Text cameraLabel;
        public TouchControls touch;
        [Tooltip("In the lab: show banked samples instead of this run's.")]
        public bool lab;
        [Tooltip("Shown only while a boss is in play.")]
        public GameObject bossBar;
        public Image bossFill;
        public Text bossName;

        readonly List<Image> _pips = new List<Image>();
        int _shownKills = -1;
        int _shownFloor = -1;
        int _shownStreak;
        int _shownMode = -1;
        int _shownCoins = -1, _shownSamples = -1, _shownDepth = -1, _shownXp = -1;
        Text _hintText;
        string _toast;
        float _toastUntil;

        void OnEnable()
        {
            Pickup.ItemCollected += OnItemCollected;
            FloorManager.RoomChanged += OnRoomChanged;
            FloorManager.FloorBuilt += OnFloorBuilt;
        }

        void OnDisable()
        {
            Pickup.ItemCollected -= OnItemCollected;
            FloorManager.RoomChanged -= OnRoomChanged;
            FloorManager.FloorBuilt -= OnFloorBuilt;
        }

        void Start()
        {
            _pips.AddRange(healthPips);
            if (desktopHint != null)
            {
                desktopHint.SetActive(touch == null || !touch.Active);
                _hintText = desktopHint.GetComponent<Text>();
            }
            Arrange();
        }

        // ---------- the layout ----------

        RectTransform _promptBack, _helpButton, _xpFill;
        Text _xpText;
        string _helpTitle, _helpBody;
        bool OnTouch => touch != null && touch.Active;

        /// <summary>Whether the words at the top have more to them than fits: the ? button (or H) shows the rest.</summary>
        public bool HelpAvailable => _helpBody != null;
        public string HelpTitle => _helpTitle;
        public string HelpBody => _helpBody;

        /// <summary>
        /// Lays the HUD out as it is meant to be now, over whatever the scene was built with: a small card in the top
        /// corner with only what matters this second, the words of the moment at the top in their own pill, the camera
        /// in the pause menu rather than on the screen, and a ? beside them when there is more to read.
        /// </summary>
        void Arrange()
        {
            var status = transform.Find("Status") as RectTransform;
            if (status != null) status.sizeDelta = lab ? new Vector2(560f, 196f) : new Vector2(470f, 196f);

            // The camera is chosen in the pause menu; the button for it is gone from the screen.
            if (cameraLabel != null && cameraLabel.transform.parent != null && cameraLabel.transform.parent.name == "Camera Button")
                cameraLabel.transform.parent.gameObject.SetActive(false);
            if (touch != null) touch.cameraButton = null;

            // Kills: only while a streak is going, as a gold line at the top. The count itself is in the pause menu.
            if (killsText != null)
            {
                UiKit.Place(killsText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(700f, 50f));
                killsText.alignment = TextAnchor.MiddleCenter;
                killsText.fontSize = 34;
                killsText.color = UiKit.Gold;
                killsText.gameObject.SetActive(false);
            }
            if (floorText != null)
            {
                UiKit.Place(floorText.rectTransform, new Vector2(0f, 1f), new Vector2(60f, -186f), new Vector2(420f, 44f), new Vector2(0f, 0.5f));
                floorText.alignment = TextAnchor.MiddleLeft;
                floorText.fontSize = 30;
                floorText.color = new Color(1f, 0.97f, 0.9f, 0.8f);
            }
            if (resourcesText != null)
            {
                UiKit.Place(resourcesText.rectTransform, new Vector2(0f, 1f), new Vector2(60f, lab ? -180f : -138f), new Vector2(500f, 46f), new Vector2(0f, 0.5f));
                resourcesText.alignment = TextAnchor.MiddleLeft;
                resourcesText.fontSize = lab ? 30 : 32;
            }

            // At home: no hearts (nothing here hurts), but the level and a bar toward the next one.
            if (lab && levelText != null)
            {
                UiKit.Place(levelText.rectTransform, new Vector2(0f, 1f), new Vector2(60f, -70f), new Vector2(500f, 48f), new Vector2(0f, 0.5f));
                levelText.alignment = TextAnchor.MiddleLeft;
                levelText.fontSize = 34;
                levelText.fontStyle = FontStyle.Bold;
                levelText.horizontalOverflow = HorizontalWrapMode.Overflow;
                var track = UiKit.Image(transform, "pill", new Color(1f, 1f, 1f, 0.14f), "XP Track");
                UiKit.Place(track.rectTransform, new Vector2(0f, 1f), new Vector2(60f, -110f), new Vector2(480f, 16f), new Vector2(0f, 0.5f));
                var fill = UiKit.Image(track.rectTransform, "pill", UiKit.Accent, "XP Fill");
                UiKit.Place(fill.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(480f, 16f), new Vector2(0f, 0.5f));
                _xpFill = fill.rectTransform;
                _xpText = UiKit.Label(transform, "XP", "", 24, UiKit.Dim, TextAnchor.MiddleLeft);
                UiKit.Place(_xpText.rectTransform, new Vector2(0f, 1f), new Vector2(60f, -138f), new Vector2(500f, 34f), new Vector2(0f, 0.5f));
                if (status != null)
                {
                    track.transform.SetSiblingIndex(status.GetSiblingIndex() + 1);
                    _xpText.transform.SetSiblingIndex(status.GetSiblingIndex() + 1);
                }
            }

            // The words of the moment: at the top, in the middle, on a dark pill, short.
            if (promptText != null)
            {
                // Pinned to the same point as its pill (not stretched across the screen), so a phone's notch, which
                // moves anything pinned to a point, moves the words and the pill together.
                var rect = promptText.rectTransform;
                rect.anchorMin = new Vector2(0.5f, 1f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -112f);
                rect.sizeDelta = new Vector2(860f, 50f);
                promptText.alignment = TextAnchor.UpperCenter;
                promptText.horizontalOverflow = HorizontalWrapMode.Wrap;
                promptText.verticalOverflow = VerticalWrapMode.Overflow;
                promptText.fontSize = 32;
                var back = UiKit.Image(transform, "pill", new Color(0.03f, 0.04f, 0.07f, 0.72f), "Prompt Back");
                _promptBack = back.rectTransform;
                UiKit.Place(_promptBack, new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(200f, 60f), new Vector2(0.5f, 1f));
                _promptBack.SetSiblingIndex(promptText.transform.GetSiblingIndex());
                _promptBack.gameObject.SetActive(false);
            }

            // The ? button: beside the use button, there only when there is more to read.
            var help = UiKit.Image(transform, "circle", new Color(0.04f, 0.06f, 0.1f, 0.6f), "Help Button");
            _helpButton = help.rectTransform;
            UiKit.Place(_helpButton, new Vector2(1f, 0f), new Vector2(-660f, 600f), new Vector2(96f, 96f));
            var helpRing = UiKit.Image(_helpButton, "ring", UiKit.Accent, "Ring");
            UiKit.Fill(helpRing.rectTransform);
            var mark = UiKit.Label(_helpButton, "Mark", "?", 56, UiKit.Cream, TextAnchor.MiddleCenter, true);
            UiKit.Fill(mark.rectTransform);
            _helpButton.gameObject.SetActive(false);
            if (touch != null) touch.helpButton = _helpButton;
        }

        /// <summary>Shows the whole of the words at the top, full screen.</summary>
        public void ShowHelp()
        {
            if (_helpBody == null) return;
            InfoScreen.Show(_helpTitle, _helpBody, "What this is");
        }

        // A long line becomes its name (or first sentence) and what to press; the whole of it is behind the ?.
        static void Split(string full, out string shown, out string title, out string body)
        {
            full = (full ?? "").Trim();
            shown = full;
            title = null;
            body = null;
            if (full.Length <= 72 && full.IndexOf('\n') < 0) return;
            string flat = full.Replace('\n', ' ');
            int colon = flat.IndexOf(": ", System.StringComparison.Ordinal);
            string head = colon > 0 && colon <= 42 ? flat.Substring(0, colon) : FirstSentence(flat);
            if (head.Length > 64) head = Cut(head, 64);
            string verb = Interact.Verb;
            string action = null;
            int at = flat.IndexOf(verb, System.StringComparison.Ordinal);
            if (at >= 0)
            {
                int end = flat.IndexOf('.', at);
                action = end > 0 ? flat.Substring(at, end - at + 1) : flat.Substring(at);
                if (action.Length > 48) action = null;
            }
            shown = action != null && !head.Contains(action) ? head + "  ·  " + action : head;
            title = (colon > 0 && colon <= 42 ? flat.Substring(0, colon) : "WHAT THIS IS").ToUpperInvariant();
            body = colon > 0 && colon <= 42 ? full.Substring(colon + 2).Trim() : full;
            if (body.Length > 0) body = char.ToUpperInvariant(body[0]) + body.Substring(1);
        }

        static string FirstSentence(string text)
        {
            int end = text.IndexOf(". ", System.StringComparison.Ordinal);
            return end > 0 ? text.Substring(0, end + 1) : text;
        }

        static string Cut(string text, int length)
        {
            if (text.Length <= length) return text;
            int space = text.LastIndexOf(' ', length);
            return (space > 20 ? text.Substring(0, space) : text.Substring(0, length)).TrimEnd(',', ';', ':') + "…";
        }

        /// <summary>
        /// A line telling the player to use something is often offered from a little further off than the thing can be
        /// used from. Until it is in reach (and on a phone, until the USE button is up), it says to step closer.
        /// </summary>
        public static string Reachable(string text)
        {
            if (string.IsNullOrEmpty(text) || Interact.Available) return text;
            string verb = Interact.Verb;
            int at = text.IndexOf(verb, System.StringComparison.Ordinal);
            if (at < 0) return text;
            // A capital if it starts a sentence (or the line), as the verb did.
            string before = text.Substring(0, at).TrimEnd();
            bool starts = before.Length == 0 || ".!?:·".IndexOf(before[before.Length - 1]) >= 0;
            string rest = char.ToLowerInvariant(verb[0]) + verb.Substring(1);
            return text.Replace(verb, (starts ? "Step closer, then " : "step closer, then ") + rest);
        }

        void SetPrompt(string full, string title = null, string body = null)
        {
            full = Reachable(full);
            body = Reachable(body);
            string shown;
            if (body != null) shown = full;
            else Split(full, out shown, out title, out body);
            _helpTitle = title;
            _helpBody = body;
            if (body != null && !OnTouch) shown += "   ·   H: more";
            if (promptText.text != shown) promptText.text = shown;
            if (_promptBack != null)
            {
                bool show = !string.IsNullOrEmpty(shown) && !FloorResults.IsOpen && !InfoScreen.IsOpen;
                if (_promptBack.gameObject.activeSelf != show) _promptBack.gameObject.SetActive(show);
                if (promptText.enabled != show) promptText.enabled = show;
                if (show)
                {
                    float width = Mathf.Min(promptText.preferredWidth, promptText.rectTransform.rect.width);                    _promptBack.sizeDelta = new Vector2(width + 70f, promptText.preferredHeight + 26f);
                }
            }
            if (_helpButton != null)
            {
                bool help = body != null && OnTouch && !FloorResults.IsOpen && !InfoScreen.IsOpen;
                if (_helpButton.gameObject.activeSelf != help) _helpButton.gameObject.SetActive(help);
            }
        }

        RoomNode _announced;
        BiomeDefinition _shownBiome;

        public const string DareLine = "This floor has a dare room: the red square on the map, a dead end with a bell in it. Ring it for a harder fight and a prize. Or don't.";

        // Arriving somewhere new: say where.
        void OnFloorBuilt(FloorManager floors)
        {
            // The first dare room anybody meets is pointed out, once, after the floor's card has gone.
            if (floors.Dare != null && !SaveSystem.Data.meta.dareSeen)
            {
                SaveSystem.Data.meta.dareSeen = true;
                SaveSystem.Save();
                StartCoroutine(ToastLater(DareLine, 3.5f, 7f));
            }
            // A floor with a twist says so. The floor's card does it; with none in the scene, a line of text does.
            if (floors.Twist != FloorTwist.None)
            {
                if (ScreenCards.Instance != null) return;
                Toast($"{FloorTwists.Name(floors.Twist)}: {FloorTwists.Line(floors.Twist)}", 5.5f);
                return;
            }
            if (floors.biome == null || (floors.biome == _shownBiome && floors.FloorInBiome != 1)) return;
            _shownBiome = floors.biome;
            // The arrival card (ScreenCards) says where this is; with none in the scene, a line of text does.
            if (ScreenCards.Instance != null) return;
            string theme = string.IsNullOrEmpty(floors.biome.mutationTheme) ? "" : ": " + floors.biome.mutationTheme;
            Toast(floors.depth > 1 ? $"{floors.biome.displayName}{theme}  ·  depth {floors.depth}" : floors.biome.displayName + theme, 4f);
        }

        /// <summary>The last message shown, for tests.</summary>
        /// <summary>The newest message asked for (it may still be waiting its turn).</summary>
        public string LastToast => _lastAsked ?? _toast;
        string _lastAsked;
        float _toastShownAt;
        readonly System.Collections.Generic.Queue<System.Collections.Generic.KeyValuePair<string, float>> _waiting = new System.Collections.Generic.Queue<System.Collections.Generic.KeyValuePair<string, float>>();
        public bool ToastShowing => Time.time < _toastUntil;

        // Walking into a special kind of fight room for the first time: say what it is and what to do about it.
        void OnRoomChanged(FloorManager floors)
        {
            RoomNode node = floors.CurrentNode;
            if (node == null || node == _announced || node.cleared || floors.CurrentRoom == null) return;
            _announced = node;
            string hint = RoomDressing.HintFor(floors.CurrentRoom.Shape.feature);
            if (floors.Layout.InHall(node.cell) && !SaveSystem.Data.meta.hallSeen)
            {
                SaveSystem.Data.meta.hallSeen = true;
                SaveSystem.Save();
                hint = $"A hall: {floors.Layout.HallCells(node.cell).Count} rooms with the walls knocked through. It is one fight: every door shuts until all of it is clear.";
            }
            if (hint != null) Toast(hint, 3.5f);
        }

        void OnItemCollected(ItemDefinition item)
        {
            Toast($"Got {item.displayName}: {item.Blurb}", 4.5f);
        }

        /// <summary>Shows a message in the middle of the screen for a few seconds.</summary>
        System.Collections.IEnumerator ToastLater(string message, float delay, float seconds)
        {
            yield return new WaitForSecondsRealtime(delay);
            Toast(message, seconds);
        }

        /// <summary>
        /// Shows a message. If another is up, the new one waits its turn instead of wiping it out; the one up is cut to
        /// a couple of seconds so the queue moves. The same message twice in a row is said once.
        /// </summary>
        public void Toast(string message, float seconds)
        {
            _lastAsked = message;
            if (Time.time < _toastUntil && _toast != message)
            {
                foreach (var waiting in _waiting) if (waiting.Key == message) return;
                if (_waiting.Count >= 4) _waiting.Dequeue();
                _waiting.Enqueue(new System.Collections.Generic.KeyValuePair<string, float>(message, seconds));
                _toastUntil = Mathf.Min(_toastUntil, Mathf.Max(Time.time, _toastShownAt + 2.2f));
                return;
            }
            Show(message, seconds);
        }

        void Show(string message, float seconds)
        {
            _toast = message;
            _toastShownAt = Time.time;
            _toastUntil = Time.time + seconds;
        }

        void Update()
        {
            if (Time.time >= _toastUntil && _waiting.Count > 0)
            {
                var next = _waiting.Dequeue();
                Show(next.Key, _waiting.Count > 0 ? Mathf.Min(next.Value, 2.6f) : next.Value);
            }
            // The ? button, or H: the whole of the words at the top.
            var keys = UnityEngine.InputSystem.Keyboard.current;
            bool helpAsked = (touch != null && touch.ConsumeHelp()) || (keys != null && keys.hKey.wasPressedThisFrame && !OnTouch);
            if (helpAsked && !InfoScreen.Blocking && !PauseMenu.IsOpen && !FloorResults.IsOpen) ShowHelp();

            var player = PlayerController.Instance;
            if (player != null)
            {
                UpdateHealth(player.Health);
                if (dodgeFill != null) dodgeFill.fillAmount = player.DodgeReady01;
                UpdatePower(player.Power);
                UpdatePrompt(player);
            }

            if (bossBar != null)
            {
                BossEnemy boss = BossEnemy.InPlay;
                bool show = boss != null && !boss.Health.IsDead;
                if (bossBar.activeSelf != show) bossBar.SetActive(show);
                if (show)
                {
                    if (bossFill != null) bossFill.rectTransform.localScale = new Vector3(Mathf.Clamp01(boss.Health01), 1f, 1f);
                    if (bossName != null) bossName.text = boss.Phase > 1 ? $"{boss.displayName}  ·  phase {boss.Phase}" : boss.displayName;
                }
            }

            var follow = CameraFollow.Instance;
            if (follow != null && _shownMode != (int)follow.mode)
            {
                _shownMode = (int)follow.mode;
                bool onTouch = touch != null && touch.Active;
                string name = CameraFollow.NameOf(follow.mode);
                if (crosshair != null) crosshair.enabled = follow.IsLookMode;
                if (cameraLabel != null) cameraLabel.text = onTouch ? "CAM: " + name : "V  camera: " + name;
                if (_hintText != null)
                {
                    _hintText.text = follow.IsLookMode
                        ? "WASD move  ·  mouse look (click to grab, Esc to release)  ·  hold click to fire  ·  Space dodge  ·  Q power  ·  E use  ·  V camera"
                        : "WASD move  ·  mouse aim  ·  hold click to fire  ·  Space dodge  ·  Q power  ·  E use  ·  V camera";
                }
            }

            var floors = FloorManager.Instance;
            if (floorText != null && floors != null && _shownFloor != floors.FloorNumber)
            {
                _shownFloor = floors.FloorNumber;
                floorText.text = floors.biome != null && floors.biome.isBottom ? (floors.biome.id == "machine" ? "The machine room" : "The bottom") : "Floor " + _shownFloor;
                if (floors.Twist != FloorTwist.None) floorText.text += "  ·  " + FloorTwists.Name(floors.Twist);
            }

            // Kills, and beside them the streak once it is worth mentioning.
            int streak = KillStreak.Live >= 3 ? KillStreak.Live : 0;
            if (killsText != null && (_shownKills != RunState.Kills || _shownStreak != streak))
            {
                _shownKills = RunState.Kills;
                _shownStreak = streak;
                killsText.text = streak > 0 ? $"×{streak} streak  ·  {_shownKills} kills" : "Kills: " + _shownKills;
                if (killsText.gameObject.activeSelf != streak > 0) killsText.gameObject.SetActive(streak > 0);
            }

            if (levelText != null && levelText.gameObject.activeSelf != lab) levelText.gameObject.SetActive(lab);
            if (resourcesText != null && lab)
            {
                MetaSave meta = SaveSystem.Data.meta;
                if (_shownSamples != meta.samples || _shownCoins != meta.rareMaterials || _shownXp != meta.xp)
                {
                    _shownSamples = meta.samples;
                    _shownCoins = meta.rareMaterials;
                    _shownXp = meta.xp;
                    if (levelText != null) levelText.text = _xpFill != null ? $"Level {Progress.Level}  ·  {Progress.Rank(Progress.Level)}" : Progress.Summary();
                    if (_xpFill != null)
                    {
                        int level = Progress.Level;
                        int need = Progress.ToNext(level);
                        int into = Mathf.Clamp(meta.xp - Progress.XpFor(level), 0, need);
                        _xpFill.localScale = new Vector3(need > 0 ? Mathf.Clamp01(into / (float)need) : 1f, 1f, 1f);
                        if (_xpText != null) _xpText.text = $"{into} / {need} XP to level {level + 1}";
                    }
                    resourcesText.text = meta.rareMaterials > 0
                        ? $"Samples {meta.samples}   ·   Rare materials {meta.rareMaterials}"
                        : $"Samples {meta.samples}";
                }
            }
            else if (resourcesText != null && (_shownCoins != RunState.Coins || _shownSamples != RunState.Samples || (floors != null && _shownDepth != floors.depth)))
            {
                _shownCoins = RunState.Coins;
                _shownSamples = RunState.Samples;
                _shownDepth = floors != null ? floors.depth : 1;
                float multiplier = RunDirector.RewardMultiplier(_shownDepth);
                resourcesText.text = multiplier > 1f
                    ? $"Coins {_shownCoins}   ·   Samples {_shownSamples} (×{multiplier:0.#})"
                    : $"Coins {_shownCoins}   ·   Samples {_shownSamples}";
            }
        }

        void UpdateHealth(Health health)
        {
            // Max health can grow mid-run (Sugar Cube): copy the last pip along the row as needed.
            while (_pips.Count > 0 && _pips.Count < health.maxHealth)
            {
                Image last = _pips[_pips.Count - 1];
                Image extra = Instantiate(last, last.transform.parent);
                extra.name = "Health " + (_pips.Count + 1);
                float step = _pips.Count > 1 ? last.rectTransform.anchoredPosition.x - _pips[_pips.Count - 2].rectTransform.anchoredPosition.x : 70f;
                extra.rectTransform.anchoredPosition = last.rectTransform.anchoredPosition + new Vector2(step, 0f);
                _pips.Add(extra);
            }

            for (int i = 0; i < _pips.Count; i++)
            {
                if (_pips[i] == null) continue;
                _pips[i].gameObject.SetActive(!lab && i < health.maxHealth);
                _pips[i].enabled = i < health.Current;
            }
            if (!lab) LayHearts(health.maxHealth);
        }

        /// <summary>Hearts in one row up to this many; more go on rows under it.</summary>
        public const int HeartsPerRow = 8;
        int _laidHearts = -1;
        Vector2 _firstPip, _resourcesHome, _floorHome;
        float _pipStep = 70f, _statusHeight = 196f;

        /// <summary>How many rows the hearts take, for tests.</summary>
        public int HeartRows { get; private set; } = 1;

        // The hearts in rows that stay inside the card, the card as wide and tall as they need, the lines under them
        // moved down a row for each extra row of hearts.
        void LayHearts(int max)
        {
            if (max == _laidHearts || _pips.Count == 0 || _pips[0] == null) return;
            var status = transform.Find("Status") as RectTransform;
            if (_laidHearts < 0)
            {
                _firstPip = _pips[0].rectTransform.anchoredPosition;
                if (_pips.Count > 1 && _pips[1] != null) _pipStep = Mathf.Max(40f, _pips[1].rectTransform.anchoredPosition.x - _firstPip.x);
                if (resourcesText != null) _resourcesHome = resourcesText.rectTransform.anchoredPosition;
                if (floorText != null) _floorHome = floorText.rectTransform.anchoredPosition;
                if (status != null) _statusHeight = status.sizeDelta.y;
            }
            _laidHearts = max;
            int perRow = HeartsPerRow;
            float rowStep = _pipStep * 0.9f;
            for (int i = 0; i < _pips.Count; i++)
            {
                if (_pips[i] == null) continue;
                _pips[i].rectTransform.anchoredPosition = _firstPip + new Vector2((i % perRow) * _pipStep, -(i / perRow) * rowStep);
            }
            HeartRows = Mathf.Max(1, (max + perRow - 1) / perRow);
            float down = (HeartRows - 1) * rowStep;
            if (resourcesText != null) resourcesText.rectTransform.anchoredPosition = _resourcesHome - new Vector2(0f, down);
            if (floorText != null) floorText.rectTransform.anchoredPosition = _floorHome - new Vector2(0f, down);
            if (status != null)
            {
                float heartsWide = Mathf.Min(max, perRow) * _pipStep + 90f;
                status.sizeDelta = new Vector2(Mathf.Max(470f, heartsWide), _statusHeight + down);
            }
        }

        /// <summary>How many health pips are lit. For tests.</summary>
        public int LitPips
        {
            get
            {
                int lit = 0;
                foreach (var pip in _pips) if (pip != null && pip.gameObject.activeSelf && pip.enabled) lit++;
                return lit;
            }
        }

        void UpdatePower(HeroPower power)
        {
            if (powerFill == null) return;
            if (power == null)
            {
                powerFill.transform.parent.gameObject.SetActive(false);
                return;
            }

            // While it is running the ring drains; otherwise it fills with kills.
            powerFill.fillAmount = power.IsActive ? power.Remaining01 : power.Meter;
            if (powerLabel != null)
            {
                bool onTouch = touch != null && touch.Active;
                powerLabel.text = power.IsActive ? "ACTIVE" : power.IsReady ? (onTouch ? "READY" : "READY\nQ") : "POWER";
            }
        }

        void UpdatePrompt(PlayerController player)
        {
            if (promptText == null) return;

            if (Time.time < _toastUntil)
            {
                SetPrompt(_toast);
                return;
            }

            Pickup near = Pickup.NearestItem(player.transform.position, 3.5f);
            if (near == null)
            {
                SetPrompt(WorldPrompt.For(player.transform.position) ?? "");
                return;
            }

            // An item: its name and price on screen, what it does behind the ?.
            string text = near.item.displayName;
            if (near.price <= 0 && near.HasRival) text += "  ·  choose one, the other goes";
            if (near.price > 0)
            {
                text += RunState.Coins >= near.price ? $"  ·  {near.price} coins, walk onto it to buy" : $"  ·  {near.price} coins (you have {RunState.Coins})";
            }
            SetPrompt(text, near.item.displayName.ToUpperInvariant(), near.item.Blurb);
        }
    }
}
