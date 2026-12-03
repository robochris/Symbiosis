using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Shrunk
{
    /// <summary>
    /// Everything that is shown over the whole screen for a moment: the title over the lab when the game opens, the
    /// card between floors, the bigger card on arriving in a biome, a boss's title card, and the summary when a biome
    /// is finished. It builds its own canvas, so a scene only needs this one component on its Game object.
    /// </summary>
    public class ScreenCards : MonoBehaviour
    {
        public static ScreenCards Instance { get; private set; }
        /// <summary>True while the title is up: real input is ignored until the player starts.</summary>
        public static bool Blocking => Instance != null && Instance.TitleShowing;
        /// <summary>The title is shown once each time the game is opened, not on every return to the lab.</summary>
        public static bool TitleSeen;
        /// <summary>Headless test runs skip the title and the boss freeze, unless a test asks for them.</summary>
        public static bool ShowInTests;

        [Tooltip("On in the lab: the game opens here, with the title over it.")]
        public bool title;
        public string gameName = "SYMBIOSIS";
        public string tagline = "Small problem. Big everything else.";
        [Tooltip("Seconds the world stands still for a boss's title card.")]
        public float bossFreeze = 1.7f;
        [Tooltip("The first time a boss is ever met, the world is held this much longer and the camera lingers on it.")]
        public float firstMeetingExtra = 1.6f;
        /// <summary>True if the last boss card was a first meeting, for tests.</summary>
        public bool LastWasFirstMeeting { get; private set; }
        float _freezeFor;

        public bool TitleShowing { get; private set; }
        /// <summary>What the cards last said, for tests.</summary>
        public string LastHeading { get; private set; } = "";
        public string LastLine { get; private set; } = "";
        public string LastSummary { get; private set; } = "";
        public bool CardShowing => _card != null && _card.alpha > 0.01f;
        public bool SummaryShowing => _summary != null && _summary.gameObject.activeSelf;

        // How the world being played has gone so far, for the results screen.
        public float WorldSeconds => Time.time - _biomeStarted;
        public int WorldKills => RunState.Kills - _killsAtStart;
        public int WorldSamples => RunState.Samples - _samplesAtStart;
        public int WorldHits => _hits;
        public int WorldItemsFrom => _itemsAtStart;
        public static string Verdict(int hits) => hits == 0 ? "Not a scratch. Suspicious." : hits <= 5 ? "Barely touched." : hits <= 15 ? "A few new dents." : "Mostly dents now.";

        /// <summary>One line under "Floor N". Half of them are true.</summary>
        public static readonly string[] FloorLines =
        {
            "Tip: the ants were here first. They would like you to know that.",
            "Tip: shoot the ones that are shooting you. This one is free.",
            "Tip: a shell stops shots from the front. Ants have a back, too.",
            "Tip: the dodge has a moment where nothing can hurt you. Only a moment.",
            "Tip: red strip on the floor means stand somewhere else.",
            "Tip: larva pods pop for coins. The swelling ones pop for other reasons.",
            "Tip: crowned ants hit harder, last longer and pay better.",
            "Tip: samples only count if you get them home.",
            "Tip: the treasure room is free. Nothing else down here is.",
            "Tip: the pink crumbs are food. The shop sells one; bosses drop one.",
            "Tip: coins lie flat. If a heap of them is standing up, shoot it first.",
            "Tip: a bombardier throws over walls, at where you are going. Stop going there.",
            "Tip: the small pink ant makes the others faster. It is the one to shoot.",
            "Tip: a bell marked DARE means it. The prize is real. So is the rest.",
            "Tip: the exchange takes samples. Samples it takes do not go home.",
            "Tip: the cupboard in the lab issues more than one weapon. Eventually.",
            "Tip: the gold one runs. It is worth running after.",
            "Tip: kills close together count up. Every fifth pays.",
            "Tip: the claw machine usually drops it. Usually is not always.",
            "Tip: a shut door you can see through is still shut.",
            "Reminder: the jobs on the noticeboard pay the moment they are done.",
            "Reminder: you are roughly the size of a sprinkle.",
            "Reminder: the lab is insured. You are not.",
            "Fact: an ant can carry fifty times its own weight. You weigh almost nothing.",
            "Fact: this colony has no word for 'guest'.",
            "Fact: nobody has ever asked the ants how they feel about all this.",
            "It gets deeper. It does not get friendlier.",
            "Further down. Mind your head, wherever it is.",
        };

        /// <summary>The cake's own lines, used instead of the ants' while the run is there.</summary>
        public static readonly string[] CakeLines =
        {
            "Tip: the red disc under you is about to be something. Leave.",
            "Tip: a soda bottle throws at where you are going. Go somewhere else instead.",
            "Tip: the party horn hurts nobody. Shoot it first anyway.",
            "Tip: hot wax stays where it lands. So should you not.",
            "Tip: gumdrops grow up. Deal with them while they are small.",
            "Tip: sugar rush means it gets faster when it is losing.",
            "Reminder: it is somebody's birthday. They are not having as bad a day as you.",
            "Reminder: everything here is food. You are in it.",
            "Fact: a cake this size has its own weather.",
            "Fact: the candles were lit eleven minutes ago. You have been here longer than that.",
            "Nobody has cut the cake yet. Try to be somewhere else when they do.",
            "Further in. It gets sweeter. That is not a good thing.",
        };

        /// <summary>The sofa's own lines.</summary>
        public static readonly string[] SofaLines =
        {
            "Tip: sparks round an enemy mean it is about to go off. Count to four.",
            "Tip: the remote turns everything up. Turn it off first.",
            "Tip: popcorn lands where you were heading. Change your mind.",
            "Tip: a marble only goes in straight lines. Stand somewhere bent.",
            "Tip: when the vacuum's lid is up, everything you do to it counts twice.",
            "Tip: sticky lint slows walking. It does not slow a dodge.",
            "Reminder: everything anybody ever lost is down here. So are you.",
            "Reminder: that coin is worth more than your whole expedition. Leave it.",
            "Fact: nobody has moved this sofa since it arrived.",
            "Fact: the dust is nine tenths other people.",
            "It is darker further in. The torch somebody dropped is still on.",
            "Mind the springs. They are older than you and less forgiving.",
        };

        /// <summary>The fridge's own lines.</summary>
        public static readonly string[] LibraryLines =
        {
            "Tip: when the Librarian says SHH, stop shooting. Keep walking.",
            "Tip: a stapler throws over the shelves, at where you are going.",
            "Tip: the bookmark makes the others quicker. Lose their place for them.",
            "Reminder: you are not a member here.",
            "Fact: every book in this building is overdue. So are you.",
            "Quiet, please. It will not be.",
        };

        /// <summary>The sink's own lines.</summary>
        public static readonly string[] SinkLines =
        {
            "Tip: when the water rises, get up on a ledge. Everything on the floor gets soaked.",
            "Tip: the floods come every so often in a fight. Count, and be up high in time.",
            "Tip: the Tap's drips land where you are going. Change your mind.",
            "Tip: the plug makes the others quicker. Pull it.",
            "Fact: nobody has ever cleaned behind the taps.",
            "Reminder: the water is not drinkable. Nothing in here is.",
            "Somebody left the tap running. It was you, probably.",
        };

        /// <summary>The bookshelf's own lines.</summary>
        public static readonly string[] BookshelfLines =
        {
            "Tip: there is a second storey here. Take the ramps up, or shoot up at what is on the ledges.",
            "Tip: your shots tilt up and down by themselves at anything on another level.",
            "Tip: a pencil draws its line before it fires along it. Off the line.",
            "Tip: the Encyclopedia marks where it will fall. It is a long book. Go sideways.",
            "Tip: a desk lamp makes the others quicker. Turn it off.",
            "Fact: nobody has read the Encyclopedia. Nobody has finished it, at any rate.",
            "Reminder: shelves are for books. You are not a book. Yet.",
        };

        /// <summary>The shed's own lines.</summary>
        public static readonly string[] ShedLines =
        {
            "Tip: when a band of marks crosses the room, find a gap in it and stand there.",
            "Tip: the Hedge Trimmer marks its line before it runs it. Off the line.",
            "Tip: the wind chime makes the others quicker. Silence it.",
            "Tip: a garden gnome throws at where you will be. Be somewhere else.",
            "Reminder: everything in here is sharp, or stacked, or both.",
            "Fact: nobody has ever found the right key for that padlock.",
            "It gets darker further in. Somebody put the light on a timer.",
        };

        /// <summary>The attic's own lines.</summary>
        public static readonly string[] AtticLines =
        {
            "Tip: web slows you down. A dodge goes over it.",
            "Tip: when the Spider climbs out of sight, a circle is coming. Move off it.",
            "Tip: too close to the Spider and it bites. Keep your distance.",
            "Tip: the gramophone makes the others quicker. Lift the needle. With bullets.",
            "Reminder: nobody has been up here since the move. Something has.",
            "Fact: every box up here is labelled MISC.",
            "It gets dustier further in. Try not to breathe.",
        };

        /// <summary>The bathroom's own lines.</summary>
        public static readonly string[] BathroomLines =
        {
            "Tip: a ring's edge hurts as it passes. Dodge straight through it.",
            "Tip: the Duck marks where it lands. Do not be there.",
            "Tip: suds slow you down. A dodge goes over them.",
            "Tip: the air freshener makes the others quicker. Put it down first.",
            "Reminder: the floor is wet. The floor is always wet.",
            "Fact: the bath has been running since you came in. Nobody is coming to turn it off.",
            "It gets steamier further in. That is not a good sign.",
        };

        /// <summary>The toy box's own lines.</summary>
        public static readonly string[] ToyBoxLines =
        {
            "Tip: every circle the Jack marks goes off. It only comes up out of one.",
            "Tip: the Wind-up Mouse charges three times, then runs down. That is your moment.",
            "Tip: the music box makes the others quicker. Close the lid on it.",
            "Tip: the dart gun lines you up first. Step off the line.",
            "Reminder: everything in here was played with once. Nothing in here wants to be again.",
            "Fact: nobody has ever found all the pieces of anything in a toy box.",
            "It gets messier further in. Somebody was told to tidy up.",
        };

        /// <summary>The aquarium's own lines.</summary>
        public static readonly string[] AquariumLines =
        {
            "Tip: the Goldfish paints its line before it dashes. Step off the line.",
            "Tip: bubbles are slow. Walk between them, not through them.",
            "Tip: while the Snail is in its shell it cannot be hurt. Wait for it.",
            "Tip: the pond snail makes the others quicker. Put it down first.",
            "Reminder: do not tap on the glass. Something might tap back.",
            "Fact: the little castle is not to scale. Neither are you.",
            "It gets murkier further in. Somebody should change the water.",
        };

        /// <summary>The console's own lines.</summary>
        public static readonly string[] ConsoleLines =
        {
            "Tip: when a row of marks sweeps toward you, find the gap in it and stand there.",
            "Tip: the Glitch marks where it is going before it goes. Do not be there.",
            "Tip: the cooling fan makes the others quicker. Switch it off. With bullets.",
            "Tip: a laser diode draws its line first. The line is the warning.",
            "Reminder: do not touch anything that is humming.",
            "Fact: somebody blew into the cartridge. It did not help.",
            "It gets hotter further in. The fan has given up.",
        };

        /// <summary>The clouds' own lines.</summary>
        public static readonly string[] CloudLines =
        {
            "Tip: a lightning mark lands a moment after it appears. The first is always where you are standing.",
            "Tip: a gust blows along its strip. Step off it, or dodge against it.",
            "Tip: rain puddles slow you down. A dodge goes over them.",
            "Tip: the rainbow makes the others quicker. Spoil it first.",
            "Reminder: you are standing on water vapour. Try not to think about it.",
            "Fact: every raindrop here has been somewhere else first.",
            "It gets darker further in. That is not the evening.",
        };

        /// <summary>The forest's own lines.</summary>
        public static readonly string[] ForestLines =
        {
            "Tip: when the Toad jumps, the circle is where it comes down. Be somewhere else.",
            "Tip: the Toad's tongue stops turning just before it lashes. That is the moment to step aside.",
            "Tip: a toadstool puffs straight at you. Behind a log is behind a toadstool.",
            "Tip: the hornet lines you up first. The line is the warning; the shot is not.",
            "Reminder: there is no ceiling. That does not mean there is a way out.",
            "Fact: every tree here is older than the house. Some of them are older than houses.",
            "It is greener further in. The things that live there are not.",
        };

        public static readonly string[] FridgeLines =
        {
            "Tip: frost on the floor slows walking. A dodge goes straight over it.",
            "Tip: a line on the floor in front of the machine is where the row comes up.",
            "Tip: nothing gets into the tub while the lid is on. Wait for the lid.",
            "Tip: the box of baking soda keeps the others fresh. Open it first.",
            "Tip: a yogurt pot throws at where you will be. Be late.",
            "Tip: frozen peas only go straight. So do you, if you are not careful.",
            "Reminder: the light is only on because you are in here.",
            "Reminder: nothing in this fridge is as old as the thing at the back.",
            "Fact: the use-by date is a suggestion. The thing in the tub took it as a dare.",
            "Fact: somebody opens the door every hour, looks, and shuts it again.",
            "It gets colder further back. So does everything else.",
            "Mind the shelf edge. It is a long way down to the salad drawer.",
        };

        /// <summary>The line under "Floor N" for a biome: its own if it has any, otherwise the ants'. The floor's seed picks it.</summary>
        public static string TipFor(string biomeId, int seed)
        {
            string[] lines = biomeId == "cake" ? CakeLines : biomeId == "sofa" ? SofaLines : biomeId == "fridge" ? FridgeLines : biomeId == "library" ? LibraryLines : biomeId == "forest" ? ForestLines : biomeId == "clouds" ? CloudLines : biomeId == "console" ? ConsoleLines : biomeId == "aquarium" ? AquariumLines : biomeId == "toybox" ? ToyBoxLines : biomeId == "bathroom" ? BathroomLines : biomeId == "attic" ? AtticLines : biomeId == "shed" ? ShedLines : biomeId == "bookshelf" ? BookshelfLines : biomeId == "sink" ? SinkLines : FloorLines;
            return lines[Mathf.Abs(seed) % lines.Length];
        }

        CanvasGroup _card, _titleGroup;
        Text _heading, _line, _titleText, _titleHint, _summaryText;
        RectTransform _summary;
        Font _font;
        Coroutine _showing;
        float _summaryUntil;
        bool _summaryShown;

        // What the summary counts, for the biome being played.
        float _biomeStarted;
        int _killsAtStart, _samplesAtStart, _itemsAtStart, _hits, _lastFloor;
        BossEnemy _announced;
        PlayerController _watched;
        float _orbit;

        static bool Quiet => Application.isBatchMode && !ShowInTests;

        void Awake()
        {
            Instance = this;
            _font = UiKit.TextFont;
            Build();
        }

        void OnEnable()
        {
            FloorManager.FloorBuilt += OnFloorBuilt;
            FloorManager.RoomChanged += OnRoomChanged;
        }

        void OnDisable()
        {
            FloorManager.FloorBuilt -= OnFloorBuilt;
            FloorManager.RoomChanged -= OnRoomChanged;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_frozen) Time.timeScale = _timeBefore;
        }

        void Start()
        {
            if (title && !TitleSeen && !Quiet) ShowTitle();
        }

        // ---------- building the pictures ----------

        void Build()
        {
            var canvasObject = new GameObject("Screen Cards", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // The card: a dark band across the middle that fades out at both ends, a heading, a short rule, one line.
            var band = Panel("Card", canvasObject.transform, new Vector2(0f, 0.36f), new Vector2(1f, 0.64f), new Color(0.03f, 0.045f, 0.08f, 0.9f));
            Skin(band, "banner");
            _card = band.gameObject.AddComponent<CanvasGroup>();
            _heading = Label("Heading", _card.transform, 96, new Vector2(0f, 46f), FontStyle.Bold);
            _heading.color = UiKit.Cream;
            var rule = Panel("Rule", band, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), UiKit.Accent);
            Skin(rule, "pill");
            rule.sizeDelta = new Vector2(140f, 5f);
            rule.anchoredPosition = new Vector2(0f, -24f);
            _line = Label("Line", _card.transform, 40, new Vector2(0f, -62f), FontStyle.Normal);
            _line.color = new Color(0.85f, 0.88f, 0.94f);
            _card.alpha = 0f;
            _card.blocksRaycasts = false;

            // The summary: a panel at the top, out of the way of the portals.
            _summary = Panel("Summary", canvasObject.transform, new Vector2(0.27f, 0.56f), new Vector2(0.73f, 0.88f), Color.clear);
            UiKit.Dress(_summary, UiKit.Ink);
            _summaryText = Label("Text", _summary, 38, Vector2.zero, FontStyle.Normal);
            _summaryText.lineSpacing = 1.15f;
            _summary.gameObject.SetActive(false);

            // The title: the game's name low on the screen, so the Void shows above it.
            // A soft dark rise from the bottom of the screen, not a grey box.
            var shade = Panel("Title", canvasObject.transform, new Vector2(0f, 0f), new Vector2(1f, 0.6f), new Color(0.02f, 0.03f, 0.06f, 0.92f));
            Skin(shade, "fade_up");
            _titleGroup = shade.gameObject.AddComponent<CanvasGroup>();
            var corners = Panel("Corners", canvasObject.transform, Vector2.zero, Vector2.one, new Color(1f, 1f, 1f, 0.7f));
            Skin(corners, "vignette");
            corners.SetParent(shade, true);
            corners.SetAsFirstSibling();
            _titleText = Label("Name", _titleGroup.transform, 190, new Vector2(0f, 10f), FontStyle.Bold);
            // The drawn logo, when there is one; the name in plain letters otherwise.
            var logoArt = UiKit.Art("logo");
            if (logoArt != null)
            {
                _titleText.enabled = false;
                var logo = new GameObject("Logo", typeof(RectTransform), typeof(Image));
                var logoRect = (RectTransform)logo.transform;
                logoRect.SetParent(_titleGroup.transform, false);
                logoRect.anchorMin = logoRect.anchorMax = new Vector2(0.5f, 0.5f);
                logoRect.anchoredPosition = new Vector2(0f, 110f);
                float logoWidth = 1180f;
                logoRect.sizeDelta = new Vector2(logoWidth, logoWidth * logoArt.rect.height / logoArt.rect.width);
                var logoImage = logo.GetComponent<Image>();
                logoImage.sprite = logoArt;
                logoImage.raycastTarget = false;
            }
            var tag = Label("Tagline", _titleGroup.transform, 40, new Vector2(0f, -20f), FontStyle.Italic);
            tag.text = tagline;
            tag.color = new Color(0.86f, 0.9f, 0.96f);
            _titleHint = Label("Hint", _titleGroup.transform, 26, new Vector2(0f, -235f), FontStyle.Normal);
            _titleHint.color = new Color(1f, 1f, 1f, 0.5f);

            // Two buttons: the big one plays, the small one in the corner throws the save away (asked twice).
            _playButton = Button("Play", _titleGroup.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -140f), new Vector2(520f, 104f), UiKit.Accent, 46, out _playLabel);
            _playLabel.color = new Color(0.02f, 0.05f, 0.08f);
            var playShadow = _playLabel.GetComponent<Shadow>();
            if (playShadow != null) playShadow.enabled = false;
            _eraseButton = Button("Erase", _titleGroup.transform, new Vector2(1f, 0f), new Vector2(-190f, 48f), new Vector2(300f, 56f), new Color(1f, 1f, 1f, 0.1f), 24, out _eraseLabel);
            _eraseLabel.color = new Color(1f, 1f, 1f, 0.6f);
            _titleGroup.alpha = 0f;
            _titleGroup.blocksRaycasts = false;
        }

        RectTransform Panel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = go.GetComponent<Image>();
            image.color = colour;
            image.raycastTarget = false;
            return rect;
        }

        RectTransform Button(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color colour, int textSize, out Text label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.color = colour;
            image.raycastTarget = false;
            Skin(rect, "pill");
            label = Label("Label", rect, textSize, Vector2.zero, FontStyle.Bold);
            // A button's label is short and stays on one line.
            label.rectTransform.sizeDelta = Vector2.zero;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            return rect;
        }

        Text Label(string name, Transform parent, int size, Vector2 position, FontStyle style)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            // A margin either side, and long lines wrap inside it instead of running off the screen.
            rect.sizeDelta = new Vector2(-140f, 0f);
            rect.anchoredPosition = position;
            var text = go.GetComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            UiKit.SoftShadow(text, 0.6f);
            return text;
        }

        // Gives a plain panel one of the drawn shapes (UiKit), sliced if it is one that stretches.
        static void Skin(RectTransform rect, string art)
        {
            var image = rect.GetComponent<Image>();
            var sprite = UiKit.Art(art);
            if (image == null || sprite == null) return;
            image.sprite = sprite;
            image.type = sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        }

        // ---------- the title ----------

        RectTransform _playButton, _eraseButton;
        Text _playLabel, _eraseLabel;
        float _eraseArmedUntil;

        /// <summary>What the title's buttons say, for tests.</summary>
        public string PlayLabel => _playLabel.text;
        public string EraseLabel => _eraseLabel.text;
        /// <summary>True for a few seconds after the erase button is first pressed: a second press means it.</summary>
        public bool EraseArmed => Time.unscaledTime < _eraseArmedUntil;

        public void ShowTitle()
        {
            TitleShowing = true;
            _titleText.text = gameName;
            RunSave run = SaveSystem.Data.run;
            MetaSave meta = SaveSystem.Data.meta;
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            _playLabel.text = run.active ? $"CONTINUE  ·  floor {run.floorNumber}" : meta.runsStarted > 0 ? "PLAY" : "START";
            _titleHint.text = touch ? "" : "or press any key";
            _eraseArmedUntil = 0f;
            _eraseLabel.text = "erase save";
            // Nothing to erase on a first visit.
            _eraseButton.gameObject.SetActive(meta.runsStarted > 0 || run.active);
            _titleGroup.alpha = 1f;
            ShowHud(false);
            var follow = CameraFollow.Instance;
            if (follow != null) follow.enabled = false;
            _orbit = 200f;
        }

        public void DismissTitle()
        {
            if (!TitleShowing) return;
            TitleShowing = false;
            TitleSeen = true;
            _titleGroup.alpha = 0f;
            ShowHud(true);
            var follow = CameraFollow.Instance;
            if (follow != null)
            {
                follow.enabled = true;
                follow.Snap();
            }
        }

        /// <summary>
        /// The small button in the corner: the first press asks, a second within a few seconds throws away all
        /// progress and opens the game again from nothing.
        /// </summary>
        public void PressErase()
        {
            if (!TitleShowing) return;
            if (!EraseArmed)
            {
                _eraseArmedUntil = Time.unscaledTime + 4f;
                _eraseLabel.text = "really? press again";
                return;
            }
            SaveSystem.Wipe();
            Radio.Forget();
            RunDirector.LastRunMessage = null;
            TitleSeen = false;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        }

        // The game's own HUD is put away while the title is up.
        void ShowHud(bool show)
        {
            var hud = FindAnyObjectByType<Hud>();
            var canvas = hud != null ? hud.GetComponentInParent<Canvas>() : null;
            if (canvas != null) canvas.enabled = show;
        }

        void Update()
        {
            if (TitleShowing)
            {
                // The camera drifts round the Void, in whatever style it is wearing, until the player starts.
                var player = PlayerController.Instance;
                var view = Camera.main;
                if (player != null && view != null)
                {
                    _orbit += 14f * Time.unscaledDeltaTime;
                    Vector3 middle = player.transform.position + Vector3.up * 1.5f;
                    Vector3 from = middle + Quaternion.Euler(8f, _orbit, 0f) * new Vector3(0f, 0f, -4.6f);
                    // Looking a little below the Void puts it in the top half of the screen, clear of the name.
                    view.transform.SetPositionAndRotation(from, Quaternion.LookRotation(middle - Vector3.up * 1.1f - from));
                }

                if (_eraseArmedUntil > 0f && !EraseArmed)
                {
                    _eraseArmedUntil = 0f;
                    _eraseLabel.text = "erase save";
                }

                // A key or a pad button plays. A click or a tap has to land on a button, so the small one in the
                // corner can be reached without starting the game.
                bool key = (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
                           || (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame));
                Vector2? press = null;
                if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) press = Mouse.current.position.ReadValue();
                if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) press = Touchscreen.current.primaryTouch.position.ReadValue();

                if (press.HasValue && _eraseButton.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(_eraseButton, press.Value, null)) PressErase();
                else if (key || (press.HasValue && RectTransformUtility.RectangleContainsScreenPoint(_playButton, press.Value, null))) DismissTitle();
            }

            if (SummaryShowing && Time.unscaledTime >= _summaryUntil) _summary.gameObject.SetActive(false);

            // Count the hits for the summary.
            var current = PlayerController.Instance;
            if (current != _watched)
            {
                if (_watched != null) _watched.Health.Damaged -= OnPlayerHit;
                _watched = current;
                if (_watched != null) _watched.Health.Damaged += OnPlayerHit;
            }
        }

        void OnPlayerHit(float amount, Vector3 direction)
        {
            if (amount > 0) _hits++;
        }

        // ---------- cards ----------

        /// <summary>Shows the band with a heading and a line for a few seconds. The game carries on underneath.</summary>
        public void ShowCard(string heading, string line, float seconds, bool freeze = false, float freezeFor = -1f)
        {
            _freezeFor = freezeFor > 0f ? freezeFor : bossFreeze;
            LastHeading = heading;
            LastLine = line;
            _heading.text = heading;
            _line.text = line;
            if (_showing != null) StopCoroutine(_showing);
            Unfreeze();
            _showing = StartCoroutine(Run(seconds, freeze && !Quiet));
        }

        bool _frozen;
        float _timeBefore = 1f;

        void Unfreeze()
        {
            if (!_frozen) return;
            _frozen = false;
            Time.timeScale = _timeBefore;
        }

        IEnumerator Run(float seconds, bool freeze)
        {
            // Nothing talks over the title: a card that comes up under it waits until Play is pressed.
            while (TitleShowing) yield return null;
            if (freeze && Time.timeScale > 0f)
            {
                _frozen = true;
                _timeBefore = GameLoop.InSlowMotion || HitStop.Holding || Time.timeScale < 0.9f && Time.timeScale > 0f && !DevMenu.Open ? 1f : Time.timeScale;
                Time.timeScale = 0f;
            }

            const float fade = 0.2f;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                _card.alpha = Mathf.Clamp01(Mathf.Min(t / fade, (seconds - t) / fade));
                if (freeze && t >= _freezeFor) Unfreeze();
                yield return null;
            }
            _card.alpha = 0f;
            Unfreeze();
            _showing = null;
        }

        void OnFloorBuilt(FloorManager floors)
        {
            if (floors.biome == null) return;
            bool arrived = floors.FloorInBiome == 1 || floors.FloorNumber < _lastFloor || _lastFloor == 0;
            _lastFloor = floors.FloorNumber;
            _announced = null;
            _summary.gameObject.SetActive(false);

            if (arrived)
            {
                // A new biome (or a new run, or a saved one picked up): start the summary's count again.
                _biomeStarted = Time.time;
                _killsAtStart = RunState.Kills;
                _samplesAtStart = RunState.Samples;
                var player = PlayerController.Instance;
                _itemsAtStart = player != null && player.Items != null ? player.Items.Collected.Count : 0;
                _hits = 0;
                _summaryShown = false;

                string theme = string.IsNullOrEmpty(floors.biome.mutationTheme) ? "" : floors.biome.mutationTheme;
                string depth = floors.depth > 1 ? $"depth {floors.depth}  ·  samples worth ×{RunDirector.RewardMultiplier(floors.depth):0.#}" : "";
                string line = theme.Length > 0 && depth.Length > 0 ? theme + "  ·  " + depth : theme + depth;
                ShowCard(floors.biome.displayName.ToUpperInvariant(), line, 3f);
                return;
            }

            // A floor with a twist says what it is instead of passing the time of day.
            if (floors.Twist != FloorTwist.None)
            {
                ShowCard("FLOOR " + FloorLayout.FloorOfBiome(floors.FloorNumber), FloorTwists.Name(floors.Twist) + ": " + FloorTwists.Line(floors.Twist), 3.2f);
                return;
            }
            string tip = TipFor(floors.biome.id, floors.Layout.seed);
            ShowCard("FLOOR " + FloorLayout.FloorOfBiome(floors.FloorNumber), tip, 2.2f);
        }

        void OnRoomChanged(FloorManager floors)
        {
            // A boss has walked on: its name, and one line about it, with the world held still.
            if (floors.Boss != null && floors.Boss != _announced && !floors.Boss.Health.IsDead)
            {
                _announced = floors.Boss;
                // The first meeting ever is a moment: held longer, the camera slower in and lingering on it. After
                // that, the quick look, so a boss you know does not keep you waiting.
                string key = floors.Boss.name.Replace("(Clone)", "").Trim();
                var met = SaveSystem.Data.meta.bossesMet;
                bool first = !met.Contains(key);
                if (first)
                {
                    met.Add(key);
                    SaveSystem.Save();
                }
                LastWasFirstMeeting = first;
                float hold = bossFreeze + (first ? firstMeetingExtra : 0f);
                ShowCard(floors.Boss.displayName.ToUpperInvariant(), floors.Boss.subtitle, hold + 0.5f, true, hold);
                // A look at its face first, then back to the player as the world starts again.
                if (!Quiet && CameraFollow.Instance != null) CameraFollow.Instance.Showcase(floors.Boss.transform, hold + 0.45f, first ? 1.6f : 1f);
                return;
            }

            // The biome's boss is down and the portals are up: how it went.
            if (floors.ExtractPortal != null && !_summaryShown && floors.FloorInBiome == 10)
            {
                _summaryShown = true;
                ShowSummary(floors);
            }
        }

        void ShowSummary(FloorManager floors)
        {
            var player = PlayerController.Instance;
            int items = player != null && player.Items != null ? player.Items.Collected.Count - _itemsAtStart : 0;
            int seconds = Mathf.RoundToInt(Time.time - _biomeStarted);
            int kills = RunState.Kills - _killsAtStart;
            int samples = RunState.Samples - _samplesAtStart;
            string verdict = Verdict(_hits);

            LastSummary = (floors.biome.isBottom ? "DR. FINCH, MISPLACED\n" : $"{floors.biome.displayName.ToUpperInvariant()} CLEARED\n") +
                          $"Time {seconds / 60}:{seconds % 60:00}   ·   Kills {kills}   ·   Hits taken {_hits}\n" +
                          $"Samples +{samples}   ·   Items +{Mathf.Max(0, items)}\n" +
                          verdict + (floors.biome.isBottom ? "  There is no deeper. Go home." : "  Go home, or go deeper.");
            // The results screen says all this and more, full screen; the old card stays for when it is off.
            if (FloorResults.WillShow) return;
            _summaryText.text = LastSummary;
            _summary.gameObject.SetActive(true);
            _summaryUntil = Time.unscaledTime + 12f;
        }
    }
}
