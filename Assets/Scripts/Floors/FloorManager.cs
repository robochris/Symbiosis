using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;

namespace Shrunk
{
    /// <summary>
    /// Runs a floor: generates the flat layout, carves a random shape for every room, locks the doors when the player walks into
    /// a room with enemies, opens them when the room is cleared, and moves on to the next floor at the exit.
    /// </summary>
    public class FloorManager : MonoBehaviour
    {
        public static FloorManager Instance { get; private set; }
        /// <summary>A new floor has been built.</summary>
        public static event Action<FloorManager> FloorBuilt;
        /// <summary>The player walked into another room, or the current room's state changed.</summary>
        public static event Action<FloorManager> RoomChanged;
        /// <summary>The player stepped into the extract portal after a biome boss.</summary>
        public static event Action ExtractChosen;
        /// <summary>A fight room has just been cleared.</summary>
        public static event Action<FloorManager> RoomCleared;

        public BiomeDefinition biome;
        [Tooltip("The other biomes a portal can lead to after a biome boss. The current one is always offered again.")]
        public BiomeDefinition[] otherBiomes;
        [Tooltip("How many portals to other biomes are offered, on top of the one back into this biome.")]
        public int otherPortals = 2;
        [Tooltip("Where the lab's hidden door leads: one floor, and Dr. Finch. Never offered by a portal.")]
        public BiomeDefinition bottomBiome;
        [Tooltip("Where the machine's panel leads once its parts are in: one floor, and the machine. Never offered by a portal.")]
        public BiomeDefinition machineBiome;

        /// <summary>Builds the bottom (the one floor behind the lab's hidden door) or the machine room.</summary>
        public void BuildBottom(bool machine = false)
        {
            if (bottomBiome == null) return;
            biome = machine && machineBiome != null ? machineBiome : bottomBiome;
            depth = 1;
            BuildFloor(FloorLayout.FloorsPerBiome);
        }

        // ---------- the machine and the cat, reached from inside a run ----------

        /// <summary>The machine's room turns up from this world of a run on (counting from 1).</summary>
        public const int MachineFromWorld = 2;
        [Tooltip("Chance a shop has the cat's box in it, once the notebook is complete.")]
        public float catFlapChance = 0.08f;
        /// <summary>Tests set these to make the cat's box or the machine's room certain (or impossible).</summary>
        public static float? CatFlapChanceForAll;
        public static bool? MachineRoomForAll;

        /// <summary>Worlds whose last boss has been beaten this run.</summary>
        public int WorldsBeaten { get; set; }
        /// <summary>True on the machine's floor or the cat's, entered from a run: the way back to the run is open after.</summary>
        public bool InSpecial => _returnBiome != null;
        public CatFlap CatFlap { get; private set; }
        /// <summary>The cracked wall in front of this floor's secret room, if it has one.</summary>
        public SecretWall Secret { get; private set; }
        /// <summary>The forest floor's pond, if it has one.</summary>
        public ForestPond Pond { get; private set; }
        public MachineRoom MachineRoom { get; private set; }

        BiomeDefinition _returnBiome;
        int _returnFloor, _returnDepth;

        // ---------- the gauntlet: every boss beaten so far, one after another ----------

        /// <summary>True in a Gauntlet run: nothing but boss floors, one world after another.</summary>
        public bool InGauntlet => _gauntlet != null;
        public int GauntletIndex { get; private set; }
        public int GauntletLength => _gauntlet != null ? _gauntlet.Count : 0;
        /// <summary>Bosses beaten in this Gauntlet run.</summary>
        public int GauntletBeaten { get; set; }
        List<BiomeDefinition> _gauntlet;

        public void StartGauntlet(List<BiomeDefinition> worlds)
        {
            if (worlds == null || worlds.Count == 0) return;
            _gauntlet = worlds;
            GauntletIndex = 0;
            GauntletBeaten = 0;
            biome = worlds[0];
            BuildFloor(FloorLayout.FloorsPerBiome);
        }

        // On to the next world's boss, with a little health back for the trouble.
        void NextInGauntlet()
        {
            GauntletIndex++;
            biome = _gauntlet[GauntletIndex];
            depth++;
            var player = PlayerController.Instance;
            if (player != null) player.Health.Heal(1);
            BuildFloor(FloorNumber + FloorLayout.FloorsPerBiome);
        }

        /// <summary>Through the machine's portal or the cat's flap: that fight, then home or back to the run.</summary>
        public void EnterSpecial(BiomeDefinition special)
        {
            if (special == null || InSpecial) return;
            _returnBiome = biome;
            _returnFloor = FloorNumber;
            _returnDepth = depth;
            biome = special;
            BuildFloor(FloorLayout.FloorsPerBiome);
        }

        /// <summary>For the dev menu: forget the way back from a special fight, so another can be entered from it.</summary>
        public void LeaveSpecial()
        {
            if (_returnBiome == null) return;
            biome = _returnBiome;
            depth = _returnDepth;
            _returnBiome = null;
        }

        bool MachineRoomHere()
        {
            if (MachineRoomForAll.HasValue) return MachineRoomForAll.Value && machineBiome != null && !InSpecial;
            return machineBiome != null && !InSpecial && !InGauntlet && !biome.isBottom && MachineParts.Complete && WorldsBeaten + 1 >= MachineFromWorld;
        }

        /// <summary>One way onward in the portal room: a gate, and the biome it leads to.</summary>
        public class BiomePortal
        {
            public GameObject gate;
            public BiomeDefinition leadsTo;
            /// <summary>Above 0: this is the way back to the run, to this floor at this depth.</summary>
            public int resumeFloor, resumeDepth;
            /// <summary>The Gauntlet's way on to the next boss.</summary>
            public bool gauntletNext;
            public readonly StepPad pad = new StepPad { radius = 1.5f };
        }

        /// <summary>After a biome boss: every way onward. The first is always this biome again.</summary>
        public IReadOnlyList<BiomePortal> Portals => _portals;
        readonly List<BiomePortal> _portals = new List<BiomePortal>();

        /// <summary>Every biome this run can visit: the one it started in, then the others.</summary>
        public List<BiomeDefinition> AllBiomes()
        {
            var all = new List<BiomeDefinition>();
            if (_firstBiome != null) all.Add(_firstBiome);
            if (otherBiomes != null) foreach (var other in otherBiomes) if (other != null && !all.Contains(other)) all.Add(other);
            if (biome != null && !all.Contains(biome)) all.Add(biome);
            return all;
        }

        /// <summary>Switches to the biome with this id, e.g. when a saved run is loaded. False if there is no such biome.</summary>
        public bool SetBiome(string id)
        {
            foreach (var candidate in AllBiomes())
            {
                if (candidate.id != id) continue;
                biome = candidate;
                return true;
            }
            return false;
        }

        BiomeDefinition _firstBiome;
        Light _sun;
        /// <summary>Distance between room centres: one room's full footprint.</summary>
        public float cellSize => RoomShape.Size * RoomShape.TileSize;
        [Tooltip("0 = a different floor every time. Any other number repeats the same run of floors.")]
        public int fixedSeed = 0;
        [Tooltip("How far past the doorway the player must be before the doors lock.")]
        public float lockMargin = 1.5f;
        [Tooltip("Enemies never appear closer to the player than this.")]
        public float minSpawnDistance = 8f;
        public float exitRadius = 1.4f;
        [Tooltip("How many biomes into the run this is. Raises the mutation budget: 1 point at depth 1, up to 5 at depth 5.")]
        public int depth = 1;

        public int FloorNumber { get; private set; }
        /// <summary>1-10: which floor of the current biome this is.</summary>
        public int FloorInBiome => FloorLayout.FloorInBiome(FloorNumber);
        /// <summary>The boss of the current floor once its fight has started, or null.</summary>
        public BossEnemy Boss { get; private set; }
        public FloorLayout Layout { get; private set; }
        public RoomNode CurrentNode { get; private set; }
        public Room CurrentRoom => CurrentNode != null ? _rooms[CurrentNode.cell] : null;
        public bool IsLocked { get; private set; }
        public bool ExitOpen { get; private set; }
        /// <summary>After a biome boss: the way home. Null until then.</summary>
        public GameObject ExtractPortal { get; private set; }
        /// <summary>After a biome boss: the way on to the next biome, one depth deeper. Null until then.</summary>
        public GameObject DeeperPortal => _portals.Count > 0 ? _portals[0].gate : null;
        /// <summary>
        /// True when the way out is one gate and the choice of where next is made on the results screen. The other
        /// gates are made but kept hidden; their worlds are the screen's cards.
        /// </summary>
        public bool OneWayOut { get; private set; }
        public IReadOnlyList<Enemy> LiveEnemies => _live;
        /// <summary>For tests: 0 to 1 replaces the usual chance of an elite in a fight room. Negative = the usual chance.</summary>
        [System.NonSerialized] public float eliteChanceOverride = -1f;
        public int FloorsBuilt { get; private set; }

        readonly Dictionary<Vector2Int, Room> _rooms = new Dictionary<Vector2Int, Room>();
        readonly Dictionary<Enemy, Pool<Enemy>> _pools = new Dictionary<Enemy, Pool<Enemy>>();
        readonly List<Enemy> _live = new List<Enemy>();
        readonly List<Pool<Enemy>> _livePools = new List<Pool<Enemy>>();
        Transform _roomsRoot;
        Transform _enemiesRoot;
        NavMeshSurface _surface;
        bool _exitArmed;
        readonly StepPad _exitPad = new StepPad();
        readonly StepPad _extractPad = new StepPad { radius = 1.5f };

        void Awake()
        {
            Instance = this;
            _firstBiome = biome;

            _roomsRoot = new GameObject("Rooms").transform;
            _roomsRoot.SetParent(transform, false);
            _enemiesRoot = new GameObject("Enemies").transform;
            _enemiesRoot.SetParent(transform, false);

            // The navmesh is baked from the rooms' colliders each time a floor is built, so enemies path around cover.
            _surface = _roomsRoot.gameObject.AddComponent<NavMeshSurface>();
            _surface.collectObjects = CollectObjects.Children;
            _surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
        }

        void OnEnable()
        {
            WorldPrompt.Add(PortalPrompt);
            Enemy.SummonRequested += OnSummon;
            Enemy.MinionRequested += OnMinion;
            FinchNotes.Found += OnNoteFound;
        }

        void OnDisable()
        {
            WorldPrompt.Remove(PortalPrompt);
            // Out of the run, enemies (the lab's range, the arena) are back to their own health.
            Enemy.DepthHealth = 1f;
            Enemy.SummonRequested -= OnSummon;
            Enemy.MinionRequested -= OnMinion;
            FinchNotes.Found -= OnNoteFound;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Loot.CoinBonus = 0;
            Loot.SampleBonus = 0;
        }

        void Start()
        {
            // In a real run the RunDirector decides which floor to build (a new run, or a saved one).
            if (GetComponent<RunDirector>() == null) BuildFloor(1);
        }

        public Room RoomAt(Vector2Int cell) => _rooms.TryGetValue(cell, out var room) ? room : null;

        public Vector3 CellCentre(Vector2Int cell) => new Vector3(cell.x * cellSize, 0f, cell.y * cellSize);

        public Vector2Int CellOf(Vector3 position) =>
            new Vector2Int(Mathf.RoundToInt(position.x / cellSize), Mathf.RoundToInt(position.z / cellSize));

        /// <param name="seedOverride">Non-zero rebuilds one exact floor, e.g. when a saved run is loaded.</param>
        public void BuildFloor(int number, int seedOverride = 0)
        {
            ClearFloor();
            if (_firstBiome == null) _firstBiome = biome;
            if (_twistSpent)
            {
                _twistSpent = false;
                twistOneFloor = false;
                twistOverride = null;
            }

            FloorNumber = number;
            int seed = seedOverride != 0 ? seedOverride : fixedSeed != 0 ? fixedSeed + number : UnityEngine.Random.Range(1, int.MaxValue);
            Twist = twistOverride ?? FloorTwists.Roll(seed, number, biome, TwistChanceForAll ?? (Pacing.TwistsOpen ? twistChance : 0f), dailyTwist);
            Enemy.DepthHealth = Pacing.DepthHealth(depth);
            if (twistOneFloor && number > 0)
            {
                // Spent on this floor; the next goes back to chance.
                _twistSpent = true;
            }
            Loot.CoinBonus = Twist == FloorTwist.Crowded ? FloorTwists.CrowdedCoins : Twist == FloorTwist.RushHour ? FloorTwists.RushCoins : Twist == FloorTwist.Party ? FloorTwists.PartyCoins : 0;
            Loot.SampleBonus = Twist == FloorTwist.PowerCut ? FloorTwists.PowerCutSamples : Twist == FloorTwist.Mist ? FloorTwists.MistSamples
                : Twist == FloorTwist.BloodMoon ? FloorTwists.BloodMoonSamples : Twist == FloorTwist.Giants ? FloorTwists.GiantsSamples : 0;
            Enemy.TwistHealth = Twist == FloorTwist.BloodMoon ? FloorTwists.BloodMoonHealth : Twist == FloorTwist.Giants ? FloorTwists.GiantsHealth : 1f;
            Enemy.TwistSize = Twist == FloorTwist.Giants ? FloorTwists.GiantsSize : 1f;
            Enemy.WorldRush = Twist == FloorTwist.RushHour ? FloorTwists.RushSpeed : 1f;
            ApplyLook();
            // Now and then a floor has a dead end to spare, walled up with something in it.
            bool secret = FloorLayout.FloorInBiome(number) >= 2 && !InSpecial && !InGauntlet && !biome.isBottom
                          && new System.Random(seed ^ 0x5EC2E7).NextDouble() < (SecretWall.ChanceForAll ?? SecretWall.Chance);
            Layout = FloorLayout.Generate(seed, FloorLayout.RoomCountForFloor(number), FloorLayout.IsBossFloor(number), secret, Pacing.MaxHall(FloorLayout.FloorInBiome(number)));
            // Nobody is dared on the first floor, or at the bottom: there the room is just a room.
            if (number < 2 || biome.isBottom || InSpecial)
            {
                foreach (var node in Layout.ordered) if (node.type == RoomType.Dare) node.type = RoomType.Normal;
            }
            // A world's last floor, far enough into a run, with the parts in hand: a quiet dead end holds the machine.
            if (FloorLayout.IsBossFloor(number) && FloorLayout.FloorInBiome(number) == 10 && MachineRoomHere())
            {
                foreach (var node in Layout.ordered)
                {
                    if (node.type != RoomType.Normal || node.DoorCount != 1) continue;
                    node.type = RoomType.Machine;
                    break;
                }
            }

            Ledges.Clear();
            if (biome != null && biome.floods && GetComponent<Flood>() == null) gameObject.AddComponent<Flood>();
            // Now and then, a quiet dead end becomes a coded vault.
            Vault = null;
            if (Unlocks.Open(Unlocks.Feature.Vaults) && !FloorLayout.IsBossFloor(number) && FloorLayout.FloorInBiome(number) >= 2 && !biome.isBottom && !InSpecial && !InGauntlet
                && new System.Random(seed ^ 0x7A017).NextDouble() < (CodeVault.ChanceForAll ?? CodeVault.Chance))
            {
                // A plain dead end if there is one; otherwise it takes the dare's place for this floor.
                RoomNode pick = null;
                foreach (var node in Layout.ordered)
                    if (pick == null && node.type == RoomType.Normal && node.DoorCount == 1 && node != Layout.start) pick = node;
                foreach (var node in Layout.ordered)
                    if (pick == null && node.type == RoomType.Dare && node.DoorCount == 1) pick = node;
                if (pick != null) pick.type = RoomType.Vault;
            }

            foreach (var node in Layout.ordered)
            {
                RoomShape shape = RoomShape.GenerateFor(Layout, node, number);
                Room room = Room.Create(shape, biome, _roomsRoot, CellCentre(node.cell));
                room.name = $"{node.type} {node.cell.x},{node.cell.y}";
                _rooms.Add(node.cell, room);
                if (biome.ledges && node.type == RoomType.Normal && !FloorLayout.IsBossFloor(number) && !Layout.InHall(node.cell))
                    Ledges.Build(room, seed ^ (node.cell.x * 73856093) ^ (node.cell.y * 19349663), biome.wallMaterial, biome.ledgeTopMaterial != null ? biome.ledgeTopMaterial : biome.floorMaterial);

                // Only fight rooms need clearing.
                node.cleared = node.type != RoomType.Normal && node.type != RoomType.Exit;
                // At the bottom nothing is waiting in the rooms on the way. Only at the end.
                // At the bottom, and in the Gauntlet, the only fight on the floor is the boss.
                if ((biome.isBottom || InGauntlet) && node.type == RoomType.Normal) node.cleared = true;
            }

            // Every way into a boss's room gets an arch, so it is walked into on purpose.
            if (FloorLayout.IsBossFloor(number))
            {
                foreach (var node in Layout.ordered)
                {
                    if (node != Layout.exit && !Layout.InArena(node.cell)) continue;
                    Room room = _rooms[node.cell];
                    for (int side = 0; side < 4; side++)
                    {
                        if ((room.Doors & (Doors)(1 << side)) != 0) BossGate.Create(room, side, biome, seed);
                    }
                }
            }

            Physics.SyncTransforms();
            _surface.BuildNavMesh();
            PlaceItems(seed);
            PlaceNote(seed);

            var player = PlayerController.Instance;
            if (player != null)
            {
                player.Teleport(_rooms[Layout.start.cell].Centre + Vector3.up * 0.05f);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Snap();
            }

            FloorsBuilt++;
            if (FloorsBuilt > 1)
            {
                Sfx.Play(SfxId.NextFloor);
                Fade.In();
            }
            LayGround();
            FloorBuilt?.Invoke(this);
            Enter(Layout.start);
        }

        // The sky, the light and the haze belong to the biome: the dark of the earth, or a bright afternoon.
        void ApplyLook()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            bool dark = Twist == FloorTwist.PowerCut;
            RenderSettings.ambientLight = dark ? biome.ambientColor * FloorTwists.PowerCutAmbient : biome.ambientColor;
            RenderSettings.fog = biome.fog;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = biome.fogColor;
            RenderSettings.fogStartDistance = biome.fogStart;
            RenderSettings.fogEndDistance = biome.fogEnd;
            if (Twist == FloorTwist.BloodMoon)
            {
                RenderSettings.ambientLight = Color.Lerp(biome.ambientColor, new Color(0.8f, 0.15f, 0.15f), 0.45f);
                RenderSettings.fogColor = Color.Lerp(biome.fogColor, new Color(0.45f, 0.05f, 0.05f), 0.6f);
            }
            if (Twist == FloorTwist.Mist)
            {
                RenderSettings.fog = true;
                RenderSettings.fogStartDistance = FloorTwists.MistStart;
                RenderSettings.fogEndDistance = FloorTwists.MistEnd;
            }

            var view = Camera.main;
            if (view != null) view.backgroundColor = biome.skyColor;

            if (_sun == null)
            {
                foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (light.type == LightType.Directional) { _sun = light; break; }
                }
            }
            if (_sun != null) _sun.intensity = dark ? biome.sunIntensity * FloorTwists.PowerCutSun : biome.sunIntensity;
        }

        /// <summary>What is different about this floor, if anything.</summary>
        public FloorTwist Twist { get; private set; }
        [Tooltip("Chance that a floor has a twist. Never the first two floors, a biome's first floor or a boss's.")]
        public float twistChance = 0.3f;
        /// <summary>Tests and clips set this to get one particular twist (or none) on the next floor built.</summary>
        [System.NonSerialized] public FloorTwist? twistOverride;
        /// <summary>The override is for the next floor only (the sofa's remote).</summary>
        [System.NonSerialized] public bool twistOneFloor;
        /// <summary>Set for a Daily Experiment: the day's twist, on every floor that can have one.</summary>
        [System.NonSerialized] public FloorTwist? dailyTwist;

        /// <summary>Set by the tests, for every floor manager: the chance of a twist, a dare and an exchange where a test has not asked for one.</summary>
        public static float? TwistChanceForAll, ExchangeChanceForAll, ClawChanceForAll, GoldBugChanceForAll;

        [Tooltip("The one that runs away. Now and then one joins a room's fight, from the second floor on.")]
        public Enemy goldBug;
        public float goldBugChance = 0.07f;
        /// <summary>Tests set this to make the roll certain (1) or impossible (0).</summary>
        [System.NonSerialized] public float goldBugChanceOverride = -1f;

        /// <summary>The claw machine in this floor's first room, if it has one.</summary>
        public ClawMachine Claw { get; private set; }
        [Tooltip("Chance that a floor's first room has a claw machine in it. Never on floor 1 or at the bottom.")]
        public float clawChance = 0.3f;
        /// <summary>Tests set this to make the roll certain (1) or impossible (0).</summary>
        [System.NonSerialized] public float clawChanceOverride = -1f;

        /// <summary>The sample exchange in this floor's first room, if it has one.</summary>
        public SampleExchange Exchange { get; private set; }
        [Tooltip("Chance that a floor's first room has a sample exchange in it. Never on floor 1 or at the bottom.")]
        public float exchangeChance = 0.3f;
        /// <summary>Tests set this to make the roll certain (1) or impossible (0).</summary>
        [System.NonSerialized] public float exchangeChanceOverride = -1f;

        /// <summary>The bell in this floor's dare room, until it is rung. Not every floor has a dare room.</summary>
        public DareBell Dare { get; private set; }
        /// <summary>This floor's coded vault, if it has one.</summary>
        public CodeVault Vault { get; private set; }
        public const float SleepChance = 0.12f, ShinyChance = 0.004f;
        /// <summary>Tests pin these.</summary>
        public static float? SleepChanceForAll, ShinyChanceForAll;

        bool _twistSpent;

        /// <summary>This floor's world secret, if it has one.</summary>
        public WorldSecret WorldSecretHere { get; private set; }

        /// <summary>Straight to the room with the way down (a world secret's shortcut).</summary>
        public void TeleportToExit()
        {
            var player = PlayerController.Instance;
            if (player == null || Layout == null || Layout.exit == null) return;
            Room exit = _rooms[Layout.exit.cell];
            player.Teleport(exit.Centre + new Vector3(2f, 0.05f, 2f));
        }

        /// <summary>Down to the next floor at once (a world secret's shortcut).</summary>
        public void DropToNextFloor() => BuildFloor(NextFloorNumber());

        /// <summary>This floor's hidden rubber duck, if it has one.</summary>
        public HiddenDuck Duck { get; private set; }
        /// <summary>This floor's caged larva, if it has one.</summary>
        public RescueCage Cage { get; private set; }
        /// <summary>This floor's shrine, if it has one.</summary>
        public Shrine ShrineHere { get; private set; }
        /// <summary>How many more enemies a dare brings than the room had the first time.</summary>
        public const int DareExtra = 3, DareCoins = 5;
        /// <summary>True while the fight going on is one the player asked for.</summary>
        public bool DareFight { get; private set; }

        public static event Action<FloorManager> DareRung;
        public static event Action<FloorManager> DareWon;

        /// <summary>Shuts a cleared room again on a second, worse wave. Called by the bell when it is rung.</summary>
        public bool StartDare(DareBell bell)
        {
            if (IsLocked || bell == null || bell.room == null || Layout == null) return false;
            Room room = bell.room;
            RoomNode node = null;
            foreach (var pair in _rooms) if (pair.Value == room) node = Layout.rooms[pair.Key];
            if (node == null) return false;

            var player = PlayerController.Instance;
            Vector3 at = player != null ? player.transform.position : room.Centre;
            IsLocked = true;
            DareFight = true;
            _fightNode = node;
            _fightRoom = room;
            SetFightLocked(true);
            SpawnWave(room, at, DareExtra + (Twist == FloorTwist.Crowded ? FloorTwists.CrowdedExtra : 0), true, 1);

            Destroy(bell.gameObject);
            Dare = null;
            Sfx.Play(SfxId.Item);
            DareRung?.Invoke(this);
            RoomChanged?.Invoke(this);
            return true;
        }

        /// <summary>Lab upgrade: how many items a treasure room offers.</summary>
        [System.NonSerialized] public int treasureChoices = 1;

        // Treasure rooms hold a free item on the pedestal; the shop lays three out in front of the counter, for coins.
        void PlaceItems(int seed)
        {
            var assets = GameAssets.Instance;
            if (assets == null || assets.items == null) return;
            var rng = new System.Random(seed ^ 0x2545F491);

            // Some floors open with the exchange in a corner of the first room's clear middle.
            float exchange = exchangeChanceOverride >= 0f ? exchangeChanceOverride : ExchangeChanceForAll ?? exchangeChance;
            if (FloorNumber >= 2 && !biome.isBottom && new System.Random(seed ^ 0x0EC4A26E).NextDouble() < exchange)
            {
                Room first = _rooms[Layout.start.cell];
                Exchange = SampleExchange.Create(first, first.Centre + new Vector3(2f, 0f, 1.2f), assets.sample, assets.coin);
            }

            // And some, on the other side of the room, with the claw machine.
            float claw = clawChanceOverride >= 0f ? clawChanceOverride : ClawChanceForAll ?? clawChance;
            if (FloorNumber >= 2 && !biome.isBottom && new System.Random(seed ^ 0x0C1A3BAD).NextDouble() < claw)
            {
                Room first = _rooms[Layout.start.cell];
                Claw = ClawMachine.Create(first, first.Centre + new Vector3(-2f, 0f, 1.2f), assets.coin, biome.doorMaterial, assets.sample);
            }

            // The very first floor: an item waiting in the first room, so the first run gets going.
            if (FirstFloorEver)
            {
                var starter = assets.items.RandomCommon(new System.Random(seed), 1);
                Room first = _rooms[Layout.start.cell];
                if (starter.Count > 0) Pickup.Item(starter[0], first.Centre + new Vector3(0f, 0f, 3f), 0);
            }

            // The world's own secret, tucked away in a room on some of its floors.
            WorldSecretHere = null;
            var secretKind = WorldSecret.For(biome.id);
            if (secretKind != null && Unlocks.Open(Unlocks.Feature.WorldSecrets) && FloorInBiome >= 2 && !FloorLayout.IsBossFloor(FloorNumber) && !InSpecial && !InGauntlet
                && new System.Random(seed ^ 0x5EC7E7).NextDouble() < (WorldSecret.ChanceForAll ?? WorldSecret.Chance))
            {
                var secretRng = new System.Random(seed ^ 0x5EC7E8);
                var spots = new List<RoomNode>();
                foreach (var each in Layout.ordered) if (each.type == RoomType.Normal && each != Layout.start) spots.Add(each);
                if (spots.Count > 0)
                {
                    Room secretRoom = _rooms[spots[secretRng.Next(spots.Count)].cell];
                    var free = secretRoom.Shape.free;
                    Vector3 spot = secretRoom.Centre;
                    for (int tries = 0; tries < 12 && free.Count > 0; tries++)
                    {
                        Vector3 point = secretRoom.TileWorld(free[secretRng.Next(free.Count)]);
                        if (OpenFloor(point) && (point - secretRoom.Centre).sqrMagnitude > 16f) { spot = point; break; }
                    }
                    WorldSecretHere = WorldSecret.Place(secretRoom, spot, secretKind);
                }
            }

            // A rubber duck, hidden in a corner of some room, until this world's has been found.
            Duck = null;
            if (Unlocks.Open(Unlocks.Feature.Ducks) && !FloorLayout.IsBossFloor(FloorNumber) && !biome.isBottom && !InSpecial && !InGauntlet && !SaveSystem.Data.meta.ducksFound.Contains(biome.id)
                && new System.Random(seed ^ 0xD0C6).NextDouble() < (HiddenDuck.ChanceForAll ?? HiddenDuck.Chance))
            {
                var duckRng = new System.Random(seed ^ 0xD0C7);
                var rooms = new List<RoomNode>();
                foreach (var each in Layout.ordered) if (each.type == RoomType.Normal || each.type == RoomType.Treasure) rooms.Add(each);
                if (rooms.Count > 0)
                {
                    Room duckRoom = _rooms[rooms[duckRng.Next(rooms.Count)].cell];
                    // The free tile furthest from the middle: tucked away in a corner.
                    Vector3 best = duckRoom.Centre;
                    float far = -1f;
                    foreach (var tile in duckRoom.Shape.free)
                    {
                        Vector3 point = duckRoom.TileWorld(tile);
                        float d = (point - duckRoom.Centre).sqrMagnitude;
                        if (d > far && OpenFloor(point)) { far = d; best = point; }
                    }
                    Duck = HiddenDuck.Place(duckRoom, best, biome.id);
                }
            }

            // And now and then a caged larva in one of the fight rooms, to be let out once it is cleared.
            Cage = null;
            if (Unlocks.Open(Unlocks.Feature.RescueCages) && FloorNumber >= 2 && !biome.isBottom && !InSpecial && !InGauntlet && new System.Random(seed ^ 0x0CA6E).NextDouble() < (RescueCage.ChanceForAll ?? RescueCage.Chance))
            {
                var fights = new List<RoomNode>();
                foreach (var each in Layout.ordered) if (each.type == RoomType.Normal && each != Layout.start) fights.Add(each);
                if (fights.Count > 0)
                {
                    var pick = fights[new System.Random(seed ^ 0x0CA6F).Next(fights.Count)];
                    Room cageRoom = _rooms[pick.cell];
                    Vector3 spot = cageRoom.Centre + new Vector3(1.5f, 0f, 1.5f);
                    foreach (var tile in cageRoom.Shape.free)
                    {
                        Vector3 point = cageRoom.TileWorld(tile);
                        if ((point - cageRoom.Centre).sqrMagnitude < 30f && OpenFloor(point)) { spot = point; break; }
                    }
                    Cage = RescueCage.Create(cageRoom, pick, spot);
                }
            }

            // And now and then a shrine, at the back of the first room, offering one trade.
            ShrineHere = null;
            float shrine = Shrine.ChanceForAll ?? Shrine.Chance;
            if (Unlocks.Open(Unlocks.Feature.Shrines) && FloorNumber >= 2 && !biome.isBottom && !InSpecial && !InGauntlet && new System.Random(seed ^ 0x05A1E7).NextDouble() < shrine)
            {
                Room first = _rooms[Layout.start.cell];
                var deals = (Shrine.Deal[])System.Enum.GetValues(typeof(Shrine.Deal));
                ShrineHere = Shrine.Create(first, first.Centre + new Vector3(0f, 0f, -2.8f), deals[new System.Random(seed ^ 0x77).Next(deals.Length)]);
            }

            foreach (var node in Layout.ordered)
            {
                Room room = _rooms[node.cell];
                if (node.type == RoomType.Dare)
                {
                    Dare = DareBell.Create(room, room.Centre, biome.eliteMaterial != null ? biome.eliteMaterial : assets.coin, assets.coin);
                }
                else if (node.type == RoomType.Machine)
                {
                    MachineRoom = MachineRoom.Create(room, room.Centre);
                }
                else if (node.type == RoomType.Vault)
                {
                    // The code goes up in another room, one that has to be fought through.
                    var others = new List<Room>();
                    foreach (var other in Layout.ordered) if (other.type == RoomType.Normal) others.Add(_rooms[other.cell]);
                    Room clue = others.Count > 0 ? others[new System.Random(seed ^ 0x51).Next(others.Count)] : _rooms[Layout.start.cell];
                    Vault = CodeVault.Build(room, node, clue, seed ^ 0x3C0DE);
                }
                else if (node.type == RoomType.Secret)
                {
                    Secret = SecretWall.Seal(room, node, MachineRoom.Unlit(new Color(0.06f, 0.05f, 0.05f)), biome.wallMaterial);
                }
                else if (node.type == RoomType.Normal && Pond == null && biome.id == "forest" && FloorInBiome >= 2 && !InSpecial
                         && rng.NextDouble() < (ForestPond.ChanceForAll ?? ForestPond.Chance))
                {
                    // Off to one side of the middle, inside the square every room keeps clear.
                    Pond = ForestPond.Create(room, room.Centre + new Vector3(2.2f, 0f, 2.2f));
                }
                else if (node.type == RoomType.Treasure)
                {
                    var picks = assets.items.RandomCommon(rng, Mathf.Max(1, treasureChoices + (Twist == FloorTwist.Lucky ? 1 : 0)));
                    for (int i = 0; i < picks.Count; i++)
                    {
                        // One sits on the pedestal. With a choice (Lucky Find, or the upgrade) they stand side by side
                        // instead, level, so they read as a pair to pick from. Taking one removes the other.
                        Vector3 offset = picks.Count == 1 ? Vector3.up * 0.6f : new Vector3((i - (picks.Count - 1) * 0.5f) * 2.4f, 0f, -1.2f);
                        Pickup.Item(picks[i], room.Centre + offset, 0).treasureRoom = room;
                    }
                }
                else if (node.type == RoomType.Shop)
                {
                    var picks = assets.items.RandomCommon(rng, 3);
                    // The stall faces the way in: walking through the door, the wares are in front of the counter and
                    // the merchant behind it, never the merchant's back.
                    Quaternion face = ShopFacing(node);
                    Transform stall = room.transform.Find("ShopStall(Clone)");
                    if (stall != null) stall.rotation = face;
                    Vector3[] spots = { face * new Vector3(-2f, 0f, -1.7f), face * new Vector3(0f, 0f, -2.3f), face * new Vector3(2f, 0f, -1.7f) };
                    bool sale = Twist == FloorTwist.Sale;
                    for (int i = 0; i < picks.Count; i++)
                    {
                        int price = Progress.ShopPrice(picks[i].price);
                        Pickup.Item(picks[i], room.Centre + spots[i], sale ? FloorTwists.Discount(price) : price);
                    }
                    // And something to eat, beside the counter. Both stay inside the square every room keeps clear round its middle.
                    Pickup.Health(room.Centre + face * new Vector3(2.6f, 0f, 0.9f), sale ? FloorTwists.Discount(Pickup.CrumbPrice) : Pickup.CrumbPrice);
                    // On the other side, the bell: a few coins for three different things.
                    ShopReroll.Create(room, room.Centre + face * new Vector3(-2.6f, 0f, 0.9f), spots, assets.coin, assets.note).sale = sale;
                    // Now and then, once the notebook is complete: a box in the corner, and the real management.
                    bool catsLetIn = CatFlapChanceForAll.HasValue || Achievements.Has(AchievementId.PaperTrail);
                    if (catsLetIn && !InSpecial && !InGauntlet && !biome.isBottom && bottomBiome != null && rng.NextDouble() < (CatFlapChanceForAll ?? catFlapChance))
                    {
                        CatFlap = CatFlap.Create(room, room.Centre + face * new Vector3(0f, 0f, 2.8f));
                    }
                }
            }
        }

        /// <summary>
        /// Which way a shop's stall turns so its front (the wares, local -z) faces the room's way in: its one door, or
        /// the door toward the start if it has more.
        /// </summary>
        public Quaternion ShopFacing(RoomNode node)
        {
            Vector2Int toward = Vector2Int.down;
            int nearest = int.MaxValue;
            for (int side = 0; side < 4; side++)
            {
                if ((node.doors & (Doors)(1 << side)) == 0) continue;
                Vector2Int d = FloorLayout.Directions[side];
                int distance = Layout.rooms.TryGetValue(node.cell + d, out var next) ? next.distance : int.MaxValue - 1;
                if (distance < nearest) { nearest = distance; toward = d; }
            }
            return Quaternion.Euler(0f, Mathf.Atan2(-toward.x, -toward.y) * Mathf.Rad2Deg, 0f);
        }

        /// <summary>The page of Dr. Finch's notebook hidden on this floor, if there is one and it has not been taken.</summary>
        public NotePickup Note { get; private set; }
        [Tooltip("Chance that a floor in the middle of a biome hides a page. Floor 9 always does, if the biome has one left.")]
        public float noteChance = 0.25f;
        // The biome visit a page was last found in: one page a visit, so the trail takes a few trips.
        string _noteVisit;

        // One page at most, tucked into the far corner of a fight room away from the way in.
        void PlaceNote(int seed)
        {
            Note = null;
            if (biome == null || FloorLayout.IsBossFloor(FloorNumber) || FloorInBiome < 2) return;
            FinchNote next = FinchNotes.NextFor(biome.id);
            if (next == null || _noteVisit == biome.id + depth) return;
            var rng = new System.Random(seed ^ 0x51ED270B);
            if (FloorInBiome != 9 && rng.NextDouble() >= noteChance) return;

            var rooms = new List<Room>();
            foreach (var node in Layout.ordered)
            {
                if (node.type != RoomType.Normal) continue;
                Room room = _rooms[node.cell];
                if (!room.Shape.isArenaPart && room.Shape.free.Count > 0) rooms.Add(room);
            }
            if (rooms.Count == 0) return;

            Room chosen = rooms[rng.Next(rooms.Count)];
            Vector2Int best = chosen.Shape.free[0];
            float farthest = -1f;
            foreach (var tile in chosen.Shape.free)
            {
                float away = (tile - chosen.Shape.centre).sqrMagnitude;
                if (away > farthest) { farthest = away; best = tile; }
            }
            Note = NotePickup.Create(next, chosen.TileWorld(best), chosen.transform);
        }

        void OnNoteFound(FinchNote note)
        {
            if (biome != null) _noteVisit = biome.id + depth;
        }

        void ClearFloor()
        {
            for (int i = 0; i < _live.Count; i++) _livePools[i].Release(_live[i]);
            _live.Clear();
            _livePools.Clear();
            GroundHazard.ClearAll();
            RingWave.ClearAll();
            PheromoneTrail.ClearAll();
            Pickup.ClearAll();

            // Destroy only happens at the end of the frame; switching the old rooms off keeps them out of the new navmesh.
            foreach (var room in _rooms.Values)
            {
                room.gameObject.SetActive(false);
                Destroy(room.gameObject);
            }
            _rooms.Clear();

            CurrentNode = null;
            _fightNode = null;
            _fightRoom = null;
            Boss = null;
            Dare = null;
            Exchange = null;
            Claw = null;
            DareFight = false;
            ExtractPortal = null;
            OneWayOut = false;
            CatFlap = null;
            MachineRoom = null;
            Secret = null;
            Pond = null;
            _portals.Clear();
            IsLocked = false;
            ExitOpen = false;
            _exitArmed = false;
        }

        void Update()
        {
            var player = PlayerController.Instance;
            if (Layout == null || player == null) return;

            Vector3 position = player.transform.position;
            if (Layout.rooms.TryGetValue(CellOf(position), out var node) && node != CurrentNode) Enter(node);
            if (CurrentNode == null) return;

            Room room = CurrentRoom;

            // A big arena is four squares that fight as one room: the exit room's.
            bool inArena = Layout.InArena(CurrentNode.cell);
            // A hall is one room too: it fights as its first square, with every square of it shut.
            RoomNode fightNode = Layout.Lead(CurrentNode);
            Room fightRoom = _rooms[fightNode.cell];
            bool inside = inArena ? InsideArena(position, lockMargin) : room.ContainsInside(position, lockMargin);
            if (!IsLocked && !fightNode.cleared && inside) Lock(fightNode, fightRoom, position);
            // When the boss falls, the fight is over: whatever it brought with it goes too.
            if (IsLocked && Boss != null && Boss.Health.IsDead)
            {
                foreach (var enemy in _live)
                {
                    if (enemy != Boss && enemy.gameObject.activeSelf && !enemy.Health.IsDead) enemy.Vanish();
                }
            }
            if (IsLocked && AllDead()) Clear();

            // The portal room: after a biome boss the player chooses to go home or push on.
            // Using any of them opens the results screen, on that choice; the room stays open until then, for the
            // boss's drop, a last look round, or a walk back to the shop.
            if (ExtractPortal != null && _extractPad.SteppedOn(ExtractPortal.transform.position, position))
            {
                if (FloorResults.Offer(this, OneWayOut && _portals.Count > 0 ? _portals[0] : null)) return;
                ExtractChosen?.Invoke();
                return;
            }
            foreach (var portal in _portals)
            {
                if (portal.gate == null || !portal.gate.activeSelf) continue;
                if (!portal.pad.SteppedOn(portal.gate.transform.position, position)) continue;
                if (FloorResults.Offer(this, portal)) return;
                UsePortal(portal);
                return;
            }

            if (ExitOpen && ExtractPortal == null && CurrentNode.type == RoomType.Exit && room.ExitHole != null)
            {
                Vector3 toExit = room.ExitHole.transform.position - position;
                toExit.y = 0f;
                float distance = toExit.magnitude;

                // Going down is always a choice: stand at the hole and use it. (Walking over it does nothing.)
                _exitPad.radius = exitRadius;
                if (_exitPad.SteppedOn(room.ExitHole.transform.position, position))
                {
                    if (FloorResults.OfferDown(this)) return;
                    DropDown();
                }
            }
        }

        [Tooltip("Rooms further than this many squares from the player are not drawn. Two covers the longest view through two doorways in a line.")]
        public int drawDistance = 2;

        /// <summary>How far rooms are drawn on this floor: further out of doors, where the walls are low enough to see over.</summary>
        public int DrawDistance => biome != null && biome.OpenAir ? drawDistance + 2 : drawDistance;

        GameObject _ground;

        // Out of doors, a wide plain under the whole floor, a hair below it: what is seen over the hedges.
        void LayGround()
        {
            if (_ground != null) Destroy(_ground);
            if (biome == null || !biome.OpenAir || Layout == null) return;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (var cell in Layout.rooms.Keys)
            {
                min = Vector2.Min(min, new Vector2(cell.x, cell.y) * cellSize);
                max = Vector2.Max(max, new Vector2(cell.x, cell.y) * cellSize);
            }
            _ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _ground.name = "Open Ground";
            Destroy(_ground.GetComponent<Collider>());
            _ground.transform.SetParent(transform, false);
            Vector2 middle = (min + max) * 0.5f;
            float span = Mathf.Max(max.x - min.x, max.y - min.y) + cellSize * 8f;
            _ground.transform.SetPositionAndRotation(new Vector3(middle.x, -0.03f, middle.y), Quaternion.Euler(90f, 0f, 0f));
            _ground.transform.localScale = new Vector3(span, span, 1f);
            var renderer = _ground.GetComponent<Renderer>();
            renderer.sharedMaterial = biome.floorMaterial != null ? biome.floorMaterial : biome.wallMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Enter(RoomNode node)
        {
            CurrentNode = node;
            if (node.type != RoomType.Secret || Secret == null || Secret.Broken) node.visited = true;

            // Every room is a closed box, so far ones can't be seen: only the ones near the player are drawn.
            foreach (var pair in _rooms)
            {
                Vector2Int away = pair.Key - node.cell;
                pair.Value.SetDrawn(Mathf.Abs(away.x) + Mathf.Abs(away.y) <= DrawDistance);
            }
            RoomChanged?.Invoke(this);
        }

        RoomNode _fightNode;
        Room _fightRoom;

        /// <summary>The middle of the room a boss fights in: the middle of all four squares for a big arena.</summary>
        public Vector3 ArenaCentre
        {
            get
            {
                if (Layout == null) return Vector3.zero;
                if (!Layout.hasArena) return _rooms[Layout.exit.cell].Centre;
                return CellCentre(Layout.arenaOrigin) + new Vector3(cellSize * 0.5f, 0f, cellSize * 0.5f);
            }
        }

        // Past the arena's own doorways and a little way in, measured on the whole two-by-two block.
        bool InsideArena(Vector3 position, float margin)
        {
            Vector3 local = position - ArenaCentre;
            float limit = cellSize - RoomShape.TileSize - margin;
            return Mathf.Abs(local.x) <= limit && Mathf.Abs(local.z) <= limit;
        }

        // Every room that shuts for this fight: the one room, or all four squares of an arena.
        void SetFightLocked(bool locked)
        {
            if (_fightNode != null && Layout.InArena(_fightNode.cell))
            {
                foreach (var pair in _rooms) if (Layout.InArena(pair.Key)) pair.Value.SetLocked(locked);
            }
            else if (_fightNode != null && Layout.InHall(_fightNode.cell))
            {
                foreach (var cell in Layout.HallCells(_fightNode.cell)) _rooms[cell].SetLocked(locked);
            }
            else if (_fightRoom != null)
            {
                _fightRoom.SetLocked(locked);
            }
        }

        void Lock(RoomNode node, Room room, Vector3 playerPosition)
        {
            IsLocked = true;
            _fightNode = node;
            _fightRoom = room;
            SetFightLocked(true);

            // Boss floors: the exit room holds the boss, alone. It brings its own company.
            BossEnemy bossPrefab = node.type == RoomType.Exit ? BossForFloor() : null;
            if (bossPrefab != null)
            {
                Vector3 centre = ArenaCentre;
                Vector3 away = centre - playerPosition;
                away.y = 0f;
                // Not on top of the player if they ran to the middle.
                Vector3 spot = away.magnitude < 6f ? centre + (away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) * 6f : centre;
                Boss = (BossEnemy)Spawn(bossPrefab, spot, playerPosition);
                if (Boss.Mutations != null && depth > 1)
                {
                    var bossRng = new System.Random(UnityEngine.Random.Range(0, int.MaxValue));
                    Boss.Mutations.Apply(MutationBudget.Roll(bossRng, biome.mutations, depth - 1));
                }
                RoomChanged?.Invoke(this);
                return;
            }

            if (Layout.InHall(node.cell))
            {
                // A hall: a wave through every square of it, each a little thinner than a room's own, one elite at most.
                bool first = true;
                foreach (var cell in Layout.HallCells(node.cell))
                {
                    SpawnWave(_rooms[cell], playerPosition, first && Twist == FloorTwist.Crowded ? FloorTwists.CrowdedExtra : 0, first && Twist == FloorTwist.Promotions, 0, 0.6f, !first);
                    first = false;
                }
            }
            else
            {
                SpawnWave(room, playerPosition, Twist == FloorTwist.Crowded ? FloorTwists.CrowdedExtra : 0, Twist == FloorTwist.Promotions, 0);
            }
            RoomChallenge.FightStarted(this);
            RoomChanged?.Invoke(this);
        }

        // A tile the layout calls free can still have the edge of a neighbouring pebble or crumb lying over it. An
        // enemy put down there starts inside it. Walkable ground at floor level, right here, is the test.
        static bool OpenFloor(Vector3 point) =>
            UnityEngine.AI.NavMesh.SamplePosition(point, out var hit, 0.5f, UnityEngine.AI.NavMesh.AllAreas) && hit.position.y < 0.3f;

        /// <summary>Where the hole goes: the next floor, or on a quick run, after a world's second floor, its boss.</summary>
        public int NextFloorNumber()
        {
            var run = RunDirector.Instance;
            int stage = FloorLayout.FloorOfBiome(FloorNumber);
            if (run != null && run.IsQuick && !FloorLayout.IsBossFloor(FloorNumber) && stage >= 2)
                return FloorNumber - stage + FloorLayout.FloorsPerBiome;
            return FloorNumber + 1;
        }

        /// <summary>The first floor of the first run there has ever been (and the safety net is on).</summary>
        public bool FirstFloorEver => !SafetyNet.Off && SaveSystem.Data.meta.runsStarted <= 1 && FloorNumber == 1 && !InSpecial && !InGauntlet;

        /// <summary>A few more enemies into this room, away from the player: for trials like the vault's.</summary>
        public void SpawnInto(Room room, int count)
        {
            if (room == null || count <= 0) return;
            var player = PlayerController.Instance;
            Vector3 near = player != null ? player.transform.position : room.Centre;
            var points = new List<Vector3>();
            foreach (var tile in room.Shape.free)
            {
                Vector3 point = room.TileWorld(tile);
                if (OpenFloor(point) && (point - near).sqrMagnitude > 25f) points.Add(point);
            }
            var rng = new System.Random(UnityEngine.Random.Range(0, int.MaxValue));
            for (int i = 0; i < count && points.Count > 0; i++) Spawn(biome.PickEnemy(FloorInBiome, rng), points[UnityEngine.Random.Range(0, points.Count)], near);
        }

        // One room's worth of enemies, put down away from the player.
        void SpawnWave(Room room, Vector3 playerPosition, int extra, bool forceElite, int extraBudget, float scale = 1f, bool noElite = false)
        {
            int count = biome.EnemiesFor(FloorInBiome, room.Shape.interior.Count);
            count = Mathf.Max(1, Mathf.RoundToInt(count * scale));
            count += UnityEngine.Random.Range(0, 2) + extra;
            // The very first floor anybody plays: never more than four at once.
            if (FirstFloorEver) count = Mathf.Min(count, 4);

            // Any clear tile far enough from the player can hold an enemy. In a tiny room, fall back to the farthest tiles.
            var points = new List<Vector3>();
            foreach (var tile in room.Shape.free)
            {
                Vector3 point = room.TileWorld(tile);
                if (!OpenFloor(point)) continue;
                if ((point - playerPosition).sqrMagnitude >= minSpawnDistance * minSpawnDistance) points.Add(point);
            }
            if (points.Count < count)
            {
                points.Clear();
                foreach (var tile in room.Shape.free) if (OpenFloor(room.TileWorld(tile))) points.Add(room.TileWorld(tile));
                points.Sort((a, b) => (b - playerPosition).sqrMagnitude.CompareTo((a - playerPosition).sqrMagnitude));
                if (points.Count > count) points.RemoveRange(count, points.Count - count);
            }

            // Up on the ledges as well, where there are any, far enough off.
            foreach (var spot in Ledges.SpotsIn(room))
            {
                if ((spot - playerPosition).sqrMagnitude >= minSpawnDistance * minSpawnDistance * 0.5f) points.Add(spot);
            }

            var rng = new System.Random(UnityEngine.Random.Range(0, int.MaxValue));
            int budget = Mathf.Min(MutationBudget.MaxPoints(depth, FloorInBiome) + extraBudget, Pacing.MutationCap(FloorInBiome));
            // Some rooms have an elite: the first ant in gets a full load of mutations, more health and a crown.
            float eliteChance = eliteChanceOverride >= 0f ? eliteChanceOverride : MutationBudget.EliteChance(depth, FloorInBiome) * Pacing.EliteScale;
            bool elite = !noElite && (forceElite || rng.NextDouble() < eliteChance);
            // Now and then the rival turns up for the fight as well.
            var rivalPrefab = GameAssets.Instance != null ? GameAssets.Instance.rivalPrefab : null;
            if (rivalPrefab != null && points.Count > 0 && RivalVoid.ShouldAppear(this))
            {
                RivalVoid.MetThisRun = true;
                Spawn(rivalPrefab, points[UnityEngine.Random.Range(0, points.Count)], playerPosition);
            }

            for (int i = 0; i < count && points.Count > 0; i++)
            {
                int pick = UnityEngine.Random.Range(0, points.Count);
                Enemy enemy = Spawn(biome.PickEnemy(FloorInBiome, rng), points[pick], playerPosition);
                // Now and then one is asleep, or (very rarely) shiny.
                if (Unlocks.Open(Unlocks.Feature.Sleepers) && !(enemy is BossEnemy) && !forceElite && FloorInBiome >= 2 && UnityEngine.Random.value < (SleepChanceForAll ?? SleepChance)) enemy.FallAsleep();
                float shiny = ShinyChanceForAll ?? (System.DateTime.Now.Hour == 0 ? ShinyChance * 20f : ShinyChance);
                if (!(enemy is BossEnemy) && UnityEngine.Random.value < shiny) enemy.MakeShiny();
                if (elite && i == 0)
                {
                    if (enemy.Mutations != null) enemy.Mutations.Apply(MutationBudget.RollFull(rng, biome.mutations, budget + 1));
                    enemy.MakeElite(biome.eliteMaterial);
                }
                else if (enemy.Mutations != null)
                {
                    enemy.Mutations.Apply(MutationBudget.Roll(rng, biome.mutations, budget));
                }
                points.RemoveAt(pick);
            }

            // Now and then, a gold bug in among them. It is not there to fight.
            float bugChance = Twist == FloorTwist.GoldRush ? 1f : goldBugChanceOverride >= 0f ? goldBugChanceOverride : GoldBugChanceForAll ?? goldBugChance;
            if (goldBug != null && FloorNumber >= 2 && points.Count > 0 && UnityEngine.Random.value < bugChance)
            {
                Spawn(goldBug, points[UnityEngine.Random.Range(0, points.Count)], playerPosition);
                var hud = FindAnyObjectByType<Hud>();
                if (hud != null && Twist != FloorTwist.GoldRush) hud.Toast("A gold bug. It will not stay long.", 3f);
                if (Radio.Instance != null) Radio.Instance.Say(RadioMoment.GoldBug, null, 0.5f, 0.6f);
            }
        }

        string PortalPrompt(Vector3 playerPosition)
        {
            if (ExtractPortal != null && _extractPad.Distance(ExtractPortal.transform.position, playerPosition) < 3.5f)
            {
                if (biome != null && biome.isBottom) return $"The way back up. {Interact.Verb} to go home.";
                if (OneWayOut) return $"The way out. {Interact.Verb} to choose where next, or go home.";
                float multiplier = RunDirector.RewardMultiplier(depth);
                int worth = Mathf.RoundToInt(RunState.Samples * multiplier);
                return multiplier > 1f
                    ? $"Extract: go home with {RunState.Samples} samples ×{multiplier:0.#} = {worth}. {Interact.Verb} to leave."
                    : $"Extract: go home with {worth} samples. {Interact.Verb} to leave.";
            }
            foreach (var portal in _portals)
            {
                if (portal.gate == null || !portal.gate.activeSelf) continue;
                if (portal.pad.Distance(portal.gate.transform.position, playerPosition) >= 3.5f) continue;
                if (portal.resumeFloor > 0) return $"Back to the run: {portal.leadsTo.displayName}, where you left it. {Interact.Verb} to go back.";
                if (portal.gauntletNext) return $"The Gauntlet goes on: {portal.leadsTo.displayName}'s boss next, with a point of health back. {Interact.Verb} to go on.";
                string where = portal.leadsTo == biome ? $"{biome.displayName} again" : portal.leadsTo.displayName;
                string theme = string.IsNullOrEmpty(portal.leadsTo.mutationTheme) ? "" : $" ({portal.leadsTo.mutationTheme})";
                return $"Go deeper: {where}{theme}, depth {depth + 1}. Samples will be worth ×{RunDirector.RewardMultiplier(depth + 1):0.#}; " +
                       $"enemies carry up to {MutationBudget.MaxPoints(depth + 1, 1)} mutation points. {Interact.Verb} to push on.";
            }
            var room = CurrentRoom;
            if (ExitOpen && ExtractPortal == null && CurrentNode != null && CurrentNode.type == RoomType.Exit && room != null && room.ExitHole != null
                && _exitPad.Distance(room.ExitHole.transform.position, playerPosition) < exitRadius + 1.5f)
            {
                return $"The way down. {Interact.Verb} to drop to floor {FloorLayout.FloorOfBiome(NextFloorNumber())}.";
            }
            return null;
        }

        BossEnemy BossForFloor()
        {
            if (!FloorLayout.IsBossFloor(FloorNumber)) return null;
            return FloorInBiome == 10 ? biome.boss : biome.miniBoss;
        }

        // Larvae, eggs, hatchlings and guards: anything an enemy brings into the fight joins it, so the room stays
        // locked until they are dealt with too.
        void OnMinion(Enemy source, Enemy prefab, Vector3 position, bool mutate) => AddToFight(prefab, position, mutate, source.transform.position);

        /// <summary>
        /// Brings one more enemy into the fight going on in the current room; the doors stay shut until it is dead too.
        /// A null prefab means a random ant from the biome. Returns null if there is no fight to join.
        /// </summary>
        public Enemy AddToFight(Enemy prefab, Vector3 position, bool mutate, Vector3? fallback = null)
        {
            if (!IsLocked || CurrentNode == null) return null;
            var rng = new System.Random(UnityEngine.Random.Range(0, int.MaxValue));
            if (prefab == null) prefab = biome.PickEnemy(FloorInBiome, rng);
            if (prefab == null) return null;

            // Keep it on the floor: the nearest walkable spot to where it was asked for.
            if (UnityEngine.AI.NavMesh.SamplePosition(position, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas) && hit.position.y < 0.5f) position = hit.position;
            else if (fallback.HasValue) position = fallback.Value;

            var player = PlayerController.Instance;
            Enemy minion = Spawn(prefab, position, player != null ? player.transform.position : position);
            if (mutate && minion.Mutations != null)
            {
                minion.Mutations.Apply(MutationBudget.Roll(rng, biome.mutations, MutationBudget.MaxPoints(depth, FloorInBiome)));
            }
            return minion;
        }

        // Swarm Call: bring in the biome's swarm enemy on the open tiles nearest the caller. They join the fight,
        // so the room stays locked until they are dead too.
        void OnSummon(Enemy source, int count)
        {
            if (!IsLocked || CurrentNode == null || biome.swarmEnemy == null) return;
            Room room = CurrentRoom;
            Vector3 origin = source.transform.position;

            var tiles = new List<Vector3>();
            foreach (var tile in room.Shape.free) tiles.Add(room.TileWorld(tile));
            tiles.Sort((a, b) => (a - origin).sqrMagnitude.CompareTo((b - origin).sqrMagnitude));

            var player = PlayerController.Instance;
            Vector3 lookAt = player != null ? player.transform.position : origin;
            for (int i = 0; i < count && i < tiles.Count; i++) Spawn(biome.swarmEnemy, tiles[i], lookAt);
        }

        Enemy Spawn(Enemy prefab, Vector3 position, Vector3 lookAt)
        {
            if (!_pools.TryGetValue(prefab, out var pool))
            {
                pool = new Pool<Enemy>(prefab, _enemiesRoot);
                _pools.Add(prefab, pool);
            }

            Enemy enemy = pool.Get();
            enemy.SourcePrefab = prefab;
            Vector3 facing = lookAt - position;
            facing.y = 0f;
            enemy.transform.SetPositionAndRotation(position + Vector3.up * 0.05f,
                facing.sqrMagnitude > 0.01f ? Quaternion.LookRotation(facing) : Quaternion.identity);
            enemy.gameObject.SetActive(true);
            _live.Add(enemy);
            _livePools.Add(pool);
            return enemy;
        }

        void AddPortal(Room room, Vector3 middle, BiomeDefinition leadsTo, GameObject prop, Vector3 offset)
        {
            var gate = Instantiate(prop, middle + offset, Quaternion.identity, room.transform);
            _portals.Add(new BiomePortal { gate = gate, leadsTo = leadsTo });
            string where = leadsTo == biome ? "DEEPER" : leadsTo.displayName.ToUpperInvariant();
            string worth = $"depth {depth + 1}  ·  ×{RunDirector.RewardMultiplier(depth + 1):0.#}";
            PortalTag.Create(gate.transform, () => where + "\n" + worth, DeeperColor);
        }

        /// <summary>Raised when a floor ends with a choice of where to go (home, deeper, another world...).</summary>
        public static event Action<FloorManager> ChoicesOpened;

        /// <summary>Goes where a portal leads, as if the player had stepped onto it.</summary>
        public void UsePortal(BiomePortal portal)
        {
            if (portal == null) return;
            if (portal.gauntletNext)
            {
                NextInGauntlet();
                return;
            }
            biome = portal.leadsTo;
            if (portal.resumeFloor > 0)
            {
                // Back from the machine or the cat to where the run left off.
                _returnBiome = null;
                depth = portal.resumeDepth;
                BuildFloor(portal.resumeFloor);
                return;
            }
            depth++;
            BuildFloor(FloorNumber + 1);
        }

        /// <summary>Down the hole to the next floor, picking up what lies around it.</summary>
        public void DropDown()
        {
            Room exit = Layout != null && _rooms.TryGetValue(Layout.exit.cell, out var r) ? r : CurrentRoom;
            if (exit != null && exit.ExitHole != null) Pickup.SweepUp(exit.ExitHole.transform.position, 9f);
            BuildFloor(NextFloorNumber());
        }

        /// <summary>The floor the hole leads to, for a menu: a name and a line under it.</summary>
        public (string title, string line) DescribeDown()
        {
            int next = NextFloorNumber();
            bool boss = FloorLayout.IsBossFloor(next);
            return ($"FLOOR {FloorLayout.FloorOfBiome(next)}", boss ? "Down the hole. Something big is waiting." : "Down the hole");
        }

        /// <summary>Goes home, as if the player had stepped into the way home.</summary>
        public void ChooseHome()
        {
            if (ExtractPortal != null) ExtractChosen?.Invoke();
        }

        /// <summary>What the way home is, for a menu: a name and a line under it.</summary>
        public (string title, string line) DescribeHome()
        {
            if (biome != null && biome.isBottom) return ("BACK UP", "Home, with everything you found");
            int worth = Mathf.RoundToInt(RunState.Samples * RunDirector.RewardMultiplier(depth));
            return ("GO HOME", $"Bank {worth} {(worth == 1 ? "sample" : "samples")}");
        }

        /// <summary>Where a portal goes, for a menu: a name and a line under it.</summary>
        public (string title, string line) Describe(BiomePortal portal)
        {
            if (portal.gauntletNext) return ("NEXT: " + portal.leadsTo.displayName.ToUpperInvariant(), $"Boss {GauntletIndex + 2} of {GauntletLength}");
            if (portal.resumeFloor > 0) return ("BACK TO THE RUN", portal.leadsTo.displayName);
            string worth = $"depth {depth + 1}  ·  samples ×{RunDirector.RewardMultiplier(depth + 1):0.#}";
            if (portal.leadsTo == biome) return ("DEEPER", $"{biome.displayName}, again, harder\n{worth}");
            string theme = string.IsNullOrEmpty(portal.leadsTo.mutationTheme) ? "" : portal.leadsTo.mutationTheme + "\n";
            return (portal.leadsTo.displayName.ToUpperInvariant(), theme + worth);
        }

        static readonly Color HomeColor = new Color(0.55f, 0.95f, 1f);
        static readonly Color DeeperColor = new Color(1f, 0.6f, 0.45f);

        // What going home now would bank, kept up to date as the boss's samples are picked up.
        string HomeTag()
        {
            int worth = Mathf.RoundToInt(RunState.Samples * RunDirector.RewardMultiplier(depth));
            return "GO HOME\n" + worth + (worth == 1 ? " sample" : " samples");
        }

        bool AllDead()
        {
            foreach (var enemy in _live)
            {
                // Something that vanished (a hatched egg, a grown larva) counts as gone.
                if (enemy.gameObject.activeSelf && !enemy.Health.IsDead) return false;
            }
            return true;
        }

        void Clear()
        {
            Room room = _fightRoom;
            RoomNode node = _fightNode;
            for (int i = 0; i < _live.Count; i++) _livePools[i].Release(_live[i]);
            _live.Clear();
            _livePools.Clear();

            IsLocked = false;
            node.cleared = true;
            foreach (var cell in Layout.HallCells(node.cell)) Layout.rooms[cell].cleared = true;
            SetFightLocked(false);
            RoomChallenge.FightOver(this, node.type == RoomType.Exit && FloorLayout.IsBossFloor(FloorNumber) ? ArenaCentre : room.Centre);
            RoomCleared?.Invoke(this);
            Vector3 middle = node.type == RoomType.Exit && FloorLayout.IsBossFloor(FloorNumber) ? ArenaCentre : room.Centre;

            var assets = GameAssets.Instance;
            if (DareFight)
            {
                // The prize for asking for it: an item where the bell stood, and a handful of coins.
                DareFight = false;
                if (assets != null && assets.items != null)
                {
                    var picks = assets.items.RandomCommon(new System.Random(UnityEngine.Random.Range(0, int.MaxValue)), 1);
                    if (picks.Count > 0) Pickup.Item(picks[0], room.Centre, 0);
                }
                for (int i = 0; i < DareCoins; i++)
                {
                    Vector2 offset = UnityEngine.Random.insideUnitCircle * 1.4f;
                    Pickup.Coin(room.Centre + new Vector3(offset.x, 0f, offset.y), 1);
                }
                DareWon?.Invoke(this);
            }

            if (node.type == RoomType.Exit)
            {
                ExitOpen = true;
                if (InGauntlet && biome.extractPortalProp != null)
                {
                    // The Gauntlet: home with what was won, or on to the next one, if there is a next one.
                    GauntletBeaten = Mathf.Max(GauntletBeaten, GauntletIndex + 1);
                    ExtractPortal = Instantiate(biome.extractPortalProp, middle + new Vector3(-4f, 0f, 0f), Quaternion.identity, room.transform);
                    PortalTag.Create(ExtractPortal.transform, HomeTag, HomeColor);
                    if (GauntletIndex + 1 < GauntletLength)
                    {
                        var next = _gauntlet[GauntletIndex + 1];
                        GameObject prop = next.portalProp != null ? next.portalProp : biome.deeperPortalProp != null ? biome.deeperPortalProp : biome.extractPortalProp;
                        var gate = Instantiate(prop, middle + new Vector3(4f, 0f, 0f), Quaternion.identity, room.transform);
                        _portals.Add(new BiomePortal { gate = gate, leadsTo = next, gauntletNext = true });
                        string label = $"NEXT: {next.displayName.ToUpperInvariant()}\n{GauntletIndex + 2} of {GauntletLength}";
                        PortalTag.Create(gate.transform, () => label, DeeperColor);
                    }
                }
                else if (InSpecial && biome.extractPortalProp != null && _returnBiome != null)
                {
                    // Out of the machine or past the cat: home with what the run has, or back to it.
                    ExtractPortal = Instantiate(biome.extractPortalProp, middle + new Vector3(-4f, 0f, 0f), Quaternion.identity, room.transform);
                    PortalTag.Create(ExtractPortal.transform, HomeTag, HomeColor);
                    GameObject prop = _returnBiome.portalProp != null ? _returnBiome.portalProp : biome.deeperPortalProp != null ? biome.deeperPortalProp : biome.extractPortalProp;
                    var gate = Instantiate(prop, middle + new Vector3(4f, 0f, 0f), Quaternion.identity, room.transform);
                    // From a boss floor the run goes on deeper; from a shop, to the next floor.
                    bool fromBoss = FloorLayout.FloorInBiome(_returnFloor) == 10;
                    var back = new BiomePortal { gate = gate, leadsTo = _returnBiome, resumeFloor = _returnFloor + 1, resumeDepth = _returnDepth + (fromBoss ? 1 : 0) };
                    _portals.Add(back);
                    string label = "BACK TO THE RUN\n" + _returnBiome.displayName.ToUpperInvariant();
                    PortalTag.Create(gate.transform, () => label, DeeperColor);
                }
                else if (biome.isBottom && biome.extractPortalProp != null)
                {
                    // There is nothing under the bottom: the only way on is back up.
                    ExtractPortal = Instantiate(biome.extractPortalProp, middle, Quaternion.identity, room.transform);
                    PortalTag.Create(ExtractPortal.transform, () => "BACK UP", HomeColor);
                }
                else if (FloorInBiome == 10 && biome.extractPortalProp != null && biome.deeperPortalProp != null)
                {
                    // The biome boss is dead: two portals instead of a hole in the floor.
                    // The way home on the left, this biome again on the right, and the other biomes along the far side.
                    ExtractPortal = Instantiate(biome.extractPortalProp, middle + new Vector3(-4f, 0f, 0f), Quaternion.identity, room.transform);
                    PortalTag.Create(ExtractPortal.transform, HomeTag, HomeColor);
                    AddPortal(room, middle, biome, biome.deeperPortalProp, new Vector3(4f, 0f, 0f));

                    var others = AllBiomes();
                    others.Remove(biome);
                    others.RemoveAll(other => !Achievements.BiomeUnlocked(other.id));
                    for (int i = others.Count - 1; i > 0; i--)
                    {
                        int j = UnityEngine.Random.Range(0, i + 1);
                        (others[i], others[j]) = (others[j], others[i]);
                    }
                    int offered = Mathf.Min(otherPortals, others.Count);
                    for (int i = 0; i < offered; i++)
                    {
                        float x = (i - (offered - 1) * 0.5f) * 7f;
                        GameObject prop = others[i].portalProp != null ? others[i].portalProp : biome.deeperPortalProp;
                        AddPortal(room, middle, others[i], prop, new Vector3(x, 0f, 7f));
                    }
                }
                else if (room.ExitHole != null)
                {
                    room.ExitHole.SetActive(true);
                }
            }

            // One gate, not a row of them: where it goes is chosen on the results screen that it opens.
            if (node.type == RoomType.Exit && ExtractPortal != null && _portals.Count > 0 && FloorResults.WillShow)
            {
                OneWayOut = true;
                foreach (var portal in _portals) if (portal.gate != null) portal.gate.SetActive(false);
                ExtractPortal.transform.position = new Vector3(middle.x, ExtractPortal.transform.position.y, middle.z);
                var tag = ExtractPortal.GetComponentInChildren<PortalTag>();
                if (tag != null) tag.text = () => "WAY OUT";
            }

            RoomChanged?.Invoke(this);
            if (node.type == RoomType.Exit && ExtractPortal != null) ChoicesOpened?.Invoke(this);
        }
    }
}
