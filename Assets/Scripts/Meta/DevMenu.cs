using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Shrunk
{
    /// <summary>
    /// A menu for trying anything without playing up to it: any world at any floor, any boss (the Machine and the Cat
    /// too), every item, the rare rooms forced on, no damage, a faster clock. F1 opens and closes it on a PC; on a
    /// phone, tap with three fingers at once, or use "Dev menu" on the pause menu's second page.
    /// A full-screen page over everything else (the HUD included), big buttons in tabs, dragged to scroll. The game
    /// holds still while it is open. Set Enabled to false for a public release.
    /// </summary>
    public class DevMenu : MonoBehaviour
    {
        public const bool Enabled = true;

        public static DevMenu Instance { get; private set; }
        public static bool Open { get; set; }
        /// <summary>No damage taken while on.</summary>
        public static bool God { get; set; }

        public enum Tab { Run, Bosses, Worlds, Items, Force }
        static readonly string[] TabNames = { "RUN", "BOSSES", "WORLDS", "ITEMS", "FORCE" };

        Tab _tab;
        int _stage = 1;
        string _note;
        float _noteUntil;
        bool _wasThreeFingers;
        float _speed = 1f;
        bool _shown;
        float _timeBefore = 1f;

        /// <summary>The page now showing, for tests.</summary>
        public Tab Page => _tab;
        /// <summary>The labels of every button on the page now showing, for tests.</summary>
        public List<string> Labels
        {
            get
            {
                var list = new List<string>();
                foreach (var button in _buttons) if (button.text != null) list.Add(button.text.text);
                return list;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (!Enabled || Instance != null) return;
            var go = new GameObject("Dev menu");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<DevMenu>();
        }

        /// <summary>Opens the menu (the pause menu's button).</summary>
        public static void Show()
        {
            if (Instance == null) Create();
            if (Instance != null && !Open) Instance.Toggle();
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            FloorManager.FloorBuilt += OnFloorBuilt;
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            FloorManager.FloorBuilt -= OnFloorBuilt;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _speed = 1f;
            _timeBefore = 1f;
            if (!Open) Time.timeScale = 1f;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame) Toggle();

            var touch = Touchscreen.current;
            if (touch != null)
            {
                int down = 0;
                foreach (var t in touch.touches) if (t.press.isPressed) down++;
                bool three = down >= 3;
                if (three && !_wasThreeFingers) Toggle();
                _wasThreeFingers = three;
            }

            if (God)
            {
                var player = PlayerController.Instance;
                if (player != null && player.Health != null) player.Health.SetInvulnerable(0.5f);
            }

            if (Open != _shown) Showing(Open);
            if (Open) ReadPointer();
        }

        void Toggle()
        {
            Open = !Open;
            Showing(Open);
        }

        void Showing(bool open)
        {
            _shown = open;
            if (open)
            {
                Build();
                _timeBefore = Time.timeScale > 0f ? Time.timeScale : _speed;
                Time.timeScale = 0f;
                Fill();
            }
            else
            {
                if (_canvas != null) _canvas.gameObject.SetActive(false);
                Time.timeScale = PauseMenu.IsOpen ? 0f : _speed;
            }
        }

        void Say(string note)
        {
            _note = note;
            _noteUntil = Time.unscaledTime + 3f;
            if (_noteText != null) _noteText.text = note;
        }

        void Close()
        {
            Open = false;
            Showing(false);
        }

        // ---------- what the buttons do ----------

        static List<BiomeDefinition> Worlds(FloorManager floors)
        {
            var list = new List<BiomeDefinition>();
            if (floors == null) return list;
            foreach (var world in floors.AllBiomes()) if (world != null && !world.isBottom) list.Add(world);
            return list;
        }

        /// <summary>Straight to this floor (1 to FloorsPerBiome) of this world, in the run under way.</summary>
        public static void JumpTo(string worldId, int stage)
        {
            var floors = FloorManager.Instance;
            if (floors == null || !floors.SetBiome(worldId)) return;
            int perWorld = Mathf.Max(1, FloorLayout.FloorsPerBiome);
            stage = Mathf.Clamp(stage, 1, perWorld);
            floors.BuildFloor((Mathf.Max(1, floors.depth) - 1) * perWorld + stage);
        }

        /// <summary>From the lab: a fresh run, starting on this floor of this world (null: the usual first world).</summary>
        public static void StartRunAt(string worldId, int stage)
        {
            RunDirector.DevWorld = worldId ?? "";
            RunDirector.DevStage = stage;
            SaveSystem.Data.run.active = false;
            SaveSystem.Save();
            Open = false;
            Time.timeScale = 1f;
            SceneManager.LoadScene("Run");
        }

        // Something to do once the run's first floor is built (a fight picked from the lab).
        static Action<FloorManager> _pending;

        void OnFloorBuilt(FloorManager floors)
        {
            if (_pending == null) return;
            var next = _pending;
            _pending = null;
            StartCoroutine(Later(() => next(floors)));
        }

        static IEnumerator Later(Action action)
        {
            yield return null;
            action();
        }

        /// <summary>In a run: does it now. In the lab: starts a run, then does it on the first floor.</summary>
        void InRun(Action<FloorManager> action)
        {
            var floors = FloorManager.Instance;
            if (floors != null && RunDirector.Instance != null)
            {
                action(floors);
                return;
            }
            _pending = action;
            StartRunAt(null, 1);
        }

        /// <summary>A world's boss: its floor, and the player stood in the arena's doorway.</summary>
        public void FightBoss(string worldId, bool mini = false)
        {
            InRun(floors =>
            {
                int stage = mini ? FloorLayout.FloorsPerBiome / 2 : FloorLayout.FloorsPerBiome;
                if (floors.InSpecial) floors.LeaveSpecial();
                JumpTo(worldId, stage);
                StartCoroutine(Later(() => ToArena(floors)));
            });
            Close();
        }

        /// <summary>The Machine (machine = true) or the Cat, from wherever the run is.</summary>
        public void FightSpecial(bool machine)
        {
            InRun(floors =>
            {
                var special = machine ? floors.machineBiome : floors.bottomBiome;
                if (special == null) { Say("That fight is not in this build."); return; }
                if (floors.InSpecial) floors.LeaveSpecial();
                floors.EnterSpecial(special);
                StartCoroutine(Later(() => ToArena(floors)));
            });
            Close();
        }

        static void ToArena(FloorManager floors)
        {
            var player = PlayerController.Instance;
            if (player == null || floors == null || !FloorLayout.IsBossFloor(floors.FloorNumber)) return;
            player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -9f));
        }

        static void KillAll(bool bossToo)
        {
            var list = new List<Enemy>(Enemy.Active);
            foreach (var enemy in list)
            {
                if (enemy == null || enemy.Health == null) continue;
                if (!bossToo && enemy is BossEnemy) continue;
                enemy.Health.Kill();
            }
        }

        void GiveItem(ItemDefinition item)
        {
            var player = PlayerController.Instance;
            if (player == null || player.Items == null || item == null) { Say("Start a run first."); return; }
            player.Items.Add(item);
            Say("Given: " + item.displayName);
        }

        void GiveEvery()
        {
            var assets = GameAssets.Instance;
            if (assets == null || assets.items == null) return;
            foreach (var item in assets.items.items) if (item != null) GiveItem(item);
            Say("Every item given.");
        }

        // ---------- the page ----------

        class Btn
        {
            public RectTransform rect;
            public Text text;
            public Image back;
            public Func<string> label;
            public Func<bool> lit;
            public Action use;
        }

        Canvas _canvas;
        RectTransform _panel, _viewport, _content;
        Text _noteText, _whereText;
        readonly List<Btn> _buttons = new List<Btn>();
        readonly List<Btn> _tabs = new List<Btn>();
        Btn _close;
        float _y;
        const float PanelW = 1640f, PanelH = 960f, Pad = 28f, RowH = 104f, Gap = 14f;

        void Build()
        {
            if (_canvas != null)
            {
                _canvas.gameObject.SetActive(true);
                return;
            }
            var go = new GameObject("Dev menu page", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 1000; // over the HUD, the cards, everything
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            var dim = UiKit.Child("Dim", go.transform).gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.72f);
            UiKit.Fill(dim.rectTransform);

            _panel = UiKit.Panel(go.transform, "Panel", UiKit.InkSolid);
            UiKit.Place(_panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PanelW, PanelH));

            var title = UiKit.Label(_panel, "Title", "DEV MENU", 40, UiKit.Gold, TextAnchor.MiddleLeft, true);
            UiKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(Pad, -Pad), new Vector2(300f, 60f), new Vector2(0f, 1f));
            _whereText = UiKit.Label(_panel, "Where", "", 28, UiKit.Dim, TextAnchor.MiddleLeft);
            UiKit.Place(_whereText.rectTransform, new Vector2(0f, 1f), new Vector2(Pad + 300f, -Pad), new Vector2(PanelW - 560f, 60f), new Vector2(0f, 1f));

            _close = MakeButton(_panel, () => "CLOSE", Close, null, UiKit.Coral);
            UiKit.Place(_close.rect, new Vector2(1f, 1f), new Vector2(-Pad, -Pad), new Vector2(200f, 72f), new Vector2(1f, 1f));

            float tabW = (PanelW - Pad * 2f - Gap * (TabNames.Length - 1)) / TabNames.Length;
            for (int i = 0; i < TabNames.Length; i++)
            {
                int index = i;
                var tab = MakeButton(_panel, () => TabNames[index], () => { _tab = (Tab)index; Fill(); }, () => (int)_tab == index, UiKit.Accent);
                UiKit.Place(tab.rect, new Vector2(0f, 1f), new Vector2(Pad + i * (tabW + Gap), -Pad - 84f), new Vector2(tabW, 84f), new Vector2(0f, 1f));
                _tabs.Add(tab);
            }

            _noteText = UiKit.Label(_panel, "Note", "", 28, UiKit.Leaf, TextAnchor.MiddleCenter);
            UiKit.Place(_noteText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(PanelW - Pad * 2f, 44f), new Vector2(0.5f, 0f));

            _viewport = UiKit.Child("Viewport", _panel);
            _viewport.anchorMin = Vector2.zero;
            _viewport.anchorMax = Vector2.one;
            _viewport.offsetMin = new Vector2(Pad, 60f);
            _viewport.offsetMax = new Vector2(-Pad, -Pad - 84f - 24f);
            _viewport.gameObject.AddComponent<RectMask2D>();
            _content = UiKit.Child("Content", _viewport);
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;
        }

        Btn MakeButton(Transform parent, Func<string> label, Action use, Func<bool> lit = null, Color? tint = null)
        {
            var rect = UiKit.Child("Button", parent);
            var back = UiKit.Dress(rect, UiKit.InkRaised, false, true, 0.6f);
            var text = UiKit.Label(rect, "Label", label(), 30, tint ?? UiKit.Cream, TextAnchor.MiddleCenter, true);
            UiKit.Fill(text.rectTransform, 8f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 18;
            text.resizeTextMaxSize = 30;
            return new Btn { rect = rect, text = text, back = back, label = label, lit = lit, use = use };
        }

        // ---------- laying out a page ----------

        void Heading(string words)
        {
            var label = UiKit.Label(_content, "Heading", words, 28, UiKit.Gold, TextAnchor.LowerLeft, true);
            UiKit.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(4f, -_y), new Vector2(PanelW - Pad * 2f, 50f), new Vector2(0f, 1f));
            _y += 56f;
        }

        void Line(string words)
        {
            var label = UiKit.Label(_content, "Line", words, 24, UiKit.Dim, TextAnchor.UpperLeft);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            UiKit.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(4f, -_y), new Vector2(PanelW - Pad * 2f - 8f, 64f), new Vector2(0f, 1f));
            _y += 68f;
        }

        // A row of buttons sharing the width. Each is (label, what it does, lit when).
        void Row(params (Func<string> label, Action use, Func<bool> lit)[] buttons)
        {
            float width = PanelW - Pad * 2f;
            float each = (width - Gap * (buttons.Length - 1)) / buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
            {
                var b = MakeButton(_content, buttons[i].label, buttons[i].use, buttons[i].lit);
                UiKit.Place(b.rect, new Vector2(0f, 1f), new Vector2(i * (each + Gap), -_y), new Vector2(each, RowH), new Vector2(0f, 1f));
                _buttons.Add(b);
            }
            _y += RowH + Gap;
        }

        static (Func<string>, Action, Func<bool>) B(string label, Action use) => (() => label, use, null);
        static (Func<string>, Action, Func<bool>) B(Func<string> label, Action use, Func<bool> lit = null) => (label, use, lit);

        // A list laid out in rows of a few.
        void Grid<T>(IList<T> things, int perRow, Func<T, string> label, Action<T> use, Func<T, bool> lit = null)
        {
            for (int i = 0; i < things.Count; i += perRow)
            {
                var row = new List<(Func<string>, Action, Func<bool>)>();
                for (int j = i; j < Mathf.Min(i + perRow, things.Count); j++)
                {
                    T thing = things[j];
                    row.Add((() => label(thing), () => use(thing), lit != null ? () => lit(thing) : (Func<bool>)null));
                }
                while (row.Count < perRow) row.Add((() => "", null, null));
                Row(row.ToArray());
            }
        }

        void Fill()
        {
            if (_content == null) return;
            for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);
            _buttons.Clear();
            _y = 0f;
            _content.anchoredPosition = Vector2.zero;

            var floors = FloorManager.Instance;
            bool inRun = floors != null && RunDirector.Instance != null;
            _whereText.text = inRun && floors.biome != null
                ? $"{floors.biome.displayName}  ·  floor {FloorLayout.FloorOfBiome(floors.FloorNumber)} of {FloorLayout.FloorsPerBiome}  ·  depth {floors.depth}"
                : "In the lab";

            switch (_tab)
            {
                case Tab.Run: FillRun(floors, inRun); break;
                case Tab.Bosses: FillBosses(floors); break;
                case Tab.Worlds: FillWorlds(floors, inRun); break;
                case Tab.Items: FillItems(); break;
                case Tab.Force: FillForce(); break;
            }
            _content.sizeDelta = new Vector2(0f, _y);
            Refresh();
        }

        void FillRun(FloorManager floors, bool inRun)
        {
            if (!inRun)
            {
                Line("Not in a run. Start one here, or pick a boss or world on the other tabs and the run starts there.");
                Row(B("Start a run", () => StartRunAt(null, 1)));
                FillSave();
                return;
            }
            Heading("Floor");
            Row(B("Next floor", () => { floors.BuildFloor(floors.FloorNumber + 1); Close(); }),
                B("Boss floor", () => { JumpTo(floors.biome.id, FloorLayout.FloorsPerBiome); Close(); }),
                B("Go to boss room", () =>
                {
                    if (!FloorLayout.IsBossFloor(floors.FloorNumber)) { Say("Not a boss floor."); return; }
                    ToArena(floors);
                    Close();
                }));
            Row(B("Go to exit", () => { floors.TeleportToExit(); Close(); }),
                B("Kill enemies", () => { KillAll(false); Say("Enemies killed."); }),
                B("Kill boss", () => { if (floors.Boss != null) { floors.Boss.Health.Kill(); Say("Boss killed."); } else Say("No boss yet: walk in first."); }));

            Heading("You");
            Row(B(() => God ? "God mode: ON" : "God mode: off", () => God = !God, () => God),
                B("Full heal", () => { var p = PlayerController.Instance; if (p != null) p.Health.Heal(99); }),
                B("Hurt me (1)", () => { var p = PlayerController.Instance; if (p != null) { bool g = God; God = false; p.Health.TakeDamage(1f, Vector3.forward); God = g; } }));
            Row(B("+1 max heart", () => { var p = PlayerController.Instance; if (p != null) p.Health.SetMaxHealth(p.Health.maxHealth + 1, true); }),
                B("+100 coins", () => { RunState.AddCoins(100); Say("+100 coins."); }),
                B("+5 hearts", () => { var p = PlayerController.Instance; if (p != null) p.Health.SetMaxHealth(p.Health.maxHealth + 5, true); }));

            Heading("Game speed (after closing)");
            Row(B(() => "×0.5", () => _speed = 0.5f, () => Mathf.Approximately(_speed, 0.5f)),
                B(() => "×1", () => _speed = 1f, () => Mathf.Approximately(_speed, 1f)),
                B(() => "×2", () => _speed = 2f, () => Mathf.Approximately(_speed, 2f)),
                B(() => "×4", () => _speed = 4f, () => Mathf.Approximately(_speed, 4f)));

            FillSave();
        }

        void FillSave()
        {
            Heading("Save file");
            Row(B("Unlock everything", () => { Playtest.UnlockEverything(); Say("Everything unlocked. Erase the save to undo it."); }),
                B("+500 samples", () => { Playtest.AddSamples(500); Say("500 samples added."); }),
                B("Meet bosses afresh", () => { SaveSystem.Data.meta.bossesMet.Clear(); SaveSystem.Save(); Say("Every boss gets its first-meeting close-up again."); }));
            Row(B("Back to the lab", () => { Open = false; _shown = false; Time.timeScale = 1f; SceneManager.LoadScene("Lab"); }));
        }

        void FillBosses(FloorManager floors)
        {
            var worlds = Worlds(floors);
            if (worlds.Count == 0) worlds = WorldsFromAssets();
            Line("Tap one to go straight into its arena. From the lab, a run starts first.");
            Heading("The end of the house");
            Row(B("THE MACHINE", () => FightSpecial(true)), B("THE CAT", () => FightSpecial(false)));
            Heading("World bosses");
            Grid(worlds, 3, w => w.boss != null ? $"{w.boss.displayName}\n<size=20>{w.displayName}</size>" : w.displayName, w => FightBoss(w.id));
            Heading("Mini-bosses (the middle floor)");
            Grid(worlds, 3, w => w.miniBoss != null ? $"{w.miniBoss.displayName}\n<size=20>{w.displayName}</size>" : w.displayName, w => FightBoss(w.id, true));
        }

        static List<BiomeDefinition> WorldsFromAssets()
        {
            var list = new List<BiomeDefinition>();
            foreach (var world in Resources.FindObjectsOfTypeAll<BiomeDefinition>()) if (world != null && !world.isBottom) list.Add(world);
            list.Sort((a, b) => string.CompareOrdinal(a.displayName, b.displayName));
            return list;
        }

        void FillWorlds(FloorManager floors, bool inRun)
        {
            int per = Mathf.Max(1, FloorLayout.FloorsPerBiome);
            Heading("Floor");
            var stages = new List<int>();
            for (int i = 1; i <= per; i++) stages.Add(i);
            Grid(stages, per, s => s == per ? $"{s} boss" : s == per / 2 ? $"{s} mini" : s.ToString(), s => { _stage = s; Refresh(); }, s => s == _stage);
            Heading("World");
            var worlds = inRun ? Worlds(floors) : WorldsFromAssets();
            Grid(worlds, 3, w => w.displayName, w =>
            {
                if (inRun) { JumpTo(w.id, _stage); Close(); }
                else StartRunAt(w.id, _stage);
            });
        }

        void FillItems()
        {
            var assets = GameAssets.Instance;
            if (assets == null || assets.items == null || assets.items.items == null) { Line("No items here: start a run."); return; }
            Row(B("Random item", () =>
                {
                    var picks = assets.items.RandomCommon(new System.Random(UnityEngine.Random.Range(0, int.MaxValue)), 1);
                    if (picks.Count > 0) GiveItem(picks[0]);
                }),
                B("Every item", GiveEvery));
            Heading("Tap to take one");
            var items = new List<ItemDefinition>();
            foreach (var item in assets.items.items) if (item != null) items.Add(item);
            items.Sort((a, b) => string.CompareOrdinal(a.displayName, b.displayName));
            var player = PlayerController.Instance;
            Grid(items, 4, i => i.displayName, GiveItem, i => player != null && player.Items != null && player.Items.Count(i.type) > 0);
        }

        // Everything rare, made certain on every floor from the next one built. Tap again for the usual chance.
        void FillForce()
        {
            Line("On: on every floor built from now (Next floor to see it). Off: the usual chance. Unlock everything first, or some won't show yet.");
            Row(F("Secret rooms", () => SecretWall.ChanceForAll, v => SecretWall.ChanceForAll = v),
                F("Cat box in shops", () => FloorManager.CatFlapChanceForAll, v => FloorManager.CatFlapChanceForAll = v),
                F("Machine room", () => FloorManager.MachineRoomForAll.HasValue ? 1f : (float?)null, v => FloorManager.MachineRoomForAll = v.HasValue ? true : (bool?)null));
            Row(F("Rival", () => RivalVoid.ChanceForAll, v => RivalVoid.ChanceForAll = v),
                F("Code vault", () => CodeVault.ChanceForAll, v => CodeVault.ChanceForAll = v),
                F("Hidden duck", () => HiddenDuck.ChanceForAll, v => HiddenDuck.ChanceForAll = v));
            Row(F("Shrine", () => Shrine.ChanceForAll, v => Shrine.ChanceForAll = v),
                F("Room challenge", () => RoomChallenge.ChanceForAll, v => RoomChallenge.ChanceForAll = v),
                F("World secret", () => WorldSecret.ChanceForAll, v => WorldSecret.ChanceForAll = v));
            Row(F("Floor twist", () => FloorManager.TwistChanceForAll, v => FloorManager.TwistChanceForAll = v),
                F("Exchange", () => FloorManager.ExchangeChanceForAll, v => FloorManager.ExchangeChanceForAll = v),
                F("Claw machine", () => FloorManager.ClawChanceForAll, v => FloorManager.ClawChanceForAll = v));
            Row(F("Gold bug", () => FloorManager.GoldBugChanceForAll, v => FloorManager.GoldBugChanceForAll = v),
                F("Shiny enemies", () => FloorManager.ShinyChanceForAll, v => FloorManager.ShinyChanceForAll = v),
                F("Sleeping enemies", () => FloorManager.SleepChanceForAll, v => FloorManager.SleepChanceForAll = v));
            Row(F("Halls", () => FloorLayout.HallChanceForAll, v => FloorLayout.HallChanceForAll = v),
                F("Forest pond", () => ForestPond.ChanceForAll, v => ForestPond.ChanceForAll = v),
                F("Rescue cages", () => RescueCage.ChanceForAll, v => RescueCage.ChanceForAll = v));
            Row(B("Everything back to normal", () =>
            {
                SecretWall.ChanceForAll = FloorManager.CatFlapChanceForAll = RivalVoid.ChanceForAll = CodeVault.ChanceForAll = HiddenDuck.ChanceForAll = null;
                Shrine.ChanceForAll = RoomChallenge.ChanceForAll = WorldSecret.ChanceForAll = FloorManager.TwistChanceForAll = null;
                FloorManager.ExchangeChanceForAll = FloorManager.ClawChanceForAll = FloorManager.GoldBugChanceForAll = null;
                FloorManager.ShinyChanceForAll = FloorManager.SleepChanceForAll = FloorLayout.HallChanceForAll = ForestPond.ChanceForAll = RescueCage.ChanceForAll = null;
                FloorManager.MachineRoomForAll = null;
                Refresh();
                Say("Usual chances.");
            }));
        }

        (Func<string>, Action, Func<bool>) F(string name, Func<float?> get, Action<float?> set)
            => (() => get().HasValue ? name + ": ON" : name, () => { set(get().HasValue ? (float?)null : 1f); Refresh(); }, () => get().HasValue);

        void Refresh()
        {
            foreach (var list in new[] { _buttons, _tabs })
            {
                foreach (var b in list)
                {
                    if (b.text != null) b.text.text = b.label();
                    bool lit = b.lit != null && b.lit();
                    if (b.back != null) b.back.color = b.use == null ? new Color(0f, 0f, 0f, 0f) : lit ? new Color(0.2f, 0.45f, 0.55f, 1f) : UiKit.InkRaised;
                }
            }
            if (_noteText != null) _noteText.text = _note != null && Time.unscaledTime < _noteUntil ? _note : "";
        }

        // ---------- taps and drags ----------

        Vector2 _downAt, _contentAtDown;
        bool _down, _dragging;

        void ReadPointer()
        {
            if (_canvas == null) return;
            Vector2? position = null;
            bool pressed = false, released = false;
            var screen = Touchscreen.current;
            var mouse = Mouse.current;
            if (screen != null && (screen.primaryTouch.press.isPressed || screen.primaryTouch.press.wasReleasedThisFrame))
            {
                position = screen.primaryTouch.position.ReadValue();
                pressed = screen.primaryTouch.press.wasPressedThisFrame;
                released = screen.primaryTouch.press.wasReleasedThisFrame;
            }
            else if (mouse != null)
            {
                position = mouse.position.ReadValue();
                pressed = mouse.leftButton.wasPressedThisFrame;
                released = mouse.leftButton.wasReleasedThisFrame;
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f) ScrollTo(_content.anchoredPosition.y - wheel * 0.6f);
            }
            if (!position.HasValue) return;

            if (pressed)
            {
                _down = true;
                _dragging = false;
                _downAt = position.Value;
                _contentAtDown = _content.anchoredPosition;
            }
            if (_down && !released)
            {
                float moved = position.Value.y - _downAt.y;
                float scale = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
                if (Mathf.Abs(moved) > 18f * scale) _dragging = true;
                if (_dragging && RectTransformUtility.RectangleContainsScreenPoint(_viewport, _downAt, null)) ScrollTo(_contentAtDown.y + moved / scale);
            }
            if (released && _down)
            {
                _down = false;
                if (!_dragging) Tap(position.Value);
                _dragging = false;
            }
            if (_note != null && Time.unscaledTime >= _noteUntil && _noteText != null && _noteText.text.Length > 0) _noteText.text = "";
        }

        void ScrollTo(float y)
        {
            float most = Mathf.Max(0f, _content.sizeDelta.y - _viewport.rect.height);
            _content.anchoredPosition = new Vector2(0f, Mathf.Clamp(y, 0f, most));
        }

        void Tap(Vector2 at)
        {
            if (Hit(_close, at)) { Close(); return; }
            foreach (var tab in _tabs) if (Hit(tab, at)) { tab.use(); return; }
            if (!RectTransformUtility.RectangleContainsScreenPoint(_viewport, at, null)) return;
            foreach (var b in _buttons)
            {
                if (b.use == null || !Hit(b, at)) continue;
                b.use();
                if (Open) Refresh();
                return;
            }
        }

        static bool Hit(Btn b, Vector2 at) => b != null && b.rect != null && b.rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(b.rect, at, null);

        /// <summary>For tests: press the button with this label on the page showing. False if there is none.</summary>
        public bool Press(string label)
        {
            foreach (var b in _buttons)
            {
                if (b.use == null || b.text == null || b.text.text != label) continue;
                b.use();
                if (Open) Refresh();
                return true;
            }
            return false;
        }

        /// <summary>For tests: show this tab.</summary>
        public void ShowTab(Tab tab)
        {
            _tab = tab;
            Fill();
        }
    }
}
