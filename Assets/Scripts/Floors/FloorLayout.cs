using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Shrunk
{
    public enum RoomType
    {
        Start, Normal, Exit, Treasure, Shop,
        /// <summary>One of the other three squares of a boss arena. The arena is the exit room and these three, as one big room.</summary>
        Arena,
        /// <summary>A dead end with a dare bell in it: nothing happens there unless the player rings it.</summary>
        Dare,
        /// <summary>Off the map on a boss floor: the machine, built from its four parts. Only once a run has come far enough.</summary>
        Machine,
        /// <summary>A dead end walled off behind a cracked wall: shoot it down for free loot. Not on the map until found.</summary>
        Secret,
        /// <summary>A dead end behind a coded door: the vault and its trial (see CodeVault).</summary>
        Vault
    }

    [Flags]
    public enum Doors { None = 0, North = 1, East = 2, South = 4, West = 8 }

    /// <summary>One square of the floor grid.</summary>
    public class RoomNode
    {
        public Vector2Int cell;
        public RoomType type = RoomType.Normal;
        /// <summary>Sides that open onto a neighbouring room.</summary>
        public Doors doors;
        /// <summary>Rooms walked through to get here from the start.</summary>
        public int distance;

        // Changes while the floor is played.
        public bool visited;
        public bool cleared;

        public int DoorCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < 4; i++) if ((doors & (Doors)(1 << i)) != 0) count++;
                return count;
            }
        }
    }

    /// <summary>
    /// A floor as a flat grid of rooms: no 3D, no Unity scene. Everything about the layout is decided here,
    /// so it can be checked and drawn in 2D before any rooms are built.
    /// </summary>
    public class FloorLayout
    {
        /// <summary>North, East, South, West: the same order as the Doors flags.</summary>
        public static readonly Vector2Int[] Directions =
        {
            new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(0, -1), new Vector2Int(-1, 0)
        };

        public int seed;
        public int targetRooms;
        public readonly Dictionary<Vector2Int, RoomNode> rooms = new Dictionary<Vector2Int, RoomNode>();
        /// <summary>Rooms in the order they were added; the start is first.</summary>
        public readonly List<RoomNode> ordered = new List<RoomNode>();
        public RoomNode start;
        public RoomNode exit;
        /// <summary>Boss floors: the arena covers two squares by two, with this one at its south-west corner.</summary>
        public bool hasArena;
        public Vector2Int arenaOrigin;

        /// <summary>
        /// Halls: two to four ordinary fight rooms side by side, opened into one big room. Each is a list of its squares,
        /// never more than two steps apart, so a long hall is three in a row and the biggest is two by two.
        /// </summary>
        public readonly List<List<Vector2Int>> halls = new List<List<Vector2Int>>();
        readonly Dictionary<Vector2Int, int> _hallOf = new Dictionary<Vector2Int, int>();
        /// <summary>Tests set this: 0 for no halls at all, 1 for as many as fit. Null is the usual chance.</summary>
        public static float? HallChanceForAll;
        /// <summary>Out of 100: how often a floor has halls at all.</summary>
        public const int HallChance = 70;

        public bool InHall(Vector2Int cell) => _hallOf.ContainsKey(cell);
        /// <summary>The squares of the hall this one is part of (just this one if it is in none).</summary>
        public List<Vector2Int> HallCells(Vector2Int cell) => _hallOf.TryGetValue(cell, out int id) ? halls[id] : new List<Vector2Int> { cell };
        /// <summary>Whether two squares are one room: both in the boss arena, or both in the same hall.</summary>
        public bool SameRoom(Vector2Int a, Vector2Int b) =>
            a == b || (InArena(a) && InArena(b)) || (_hallOf.TryGetValue(a, out int ha) && _hallOf.TryGetValue(b, out int hb) && ha == hb);
        /// <summary>The square a big room is known by: the exit for the arena, the first square of a hall, or itself.</summary>
        public RoomNode Lead(RoomNode node)
        {
            if (node == null) return null;
            if (InArena(node.cell)) return exit;
            return _hallOf.TryGetValue(node.cell, out int id) ? rooms[halls[id][0]] : node;
        }

        // Joins some of the ordinary through-rooms into halls, on dice of their own so the floor is otherwise exactly
        // what it would have been. Never the start, the exit or a dead end (the shop, the treasure, the dare, a vault
        // or the machine want those), and never on a boss's floor, which has its arena instead.
        void TryAddHalls(int seed, int maxHall)
        {
            if (maxHall < 2) return;
            var rng = new System.Random(seed ^ 0x4A11B16);
            float chance = HallChanceForAll ?? HallChance / 100f;
            if (rng.NextDouble() >= chance) return;
            int wanted = HallChanceForAll >= 1f ? 99 : Mathf.Max(1, ordered.Count / 6);

            var candidates = new List<Vector2Int>();
            foreach (var node in ordered)
                if (CanBeHall(node.cell)) candidates.Add(node.cell);

            for (int attempt = 0; attempt < 24 && halls.Count < wanted && candidates.Count > 0; attempt++)
            {
                Vector2Int first = candidates[rng.Next(candidates.Count)];
                if (InHall(first)) continue;
                int roll = rng.Next(100);
                int size = Mathf.Min(maxHall, roll < 50 ? 2 : roll < 82 ? 3 : 4);
                var group = new List<Vector2Int> { first };
                while (group.Count < size)
                {
                    var options = new List<Vector2Int>();
                    foreach (var cell in group)
                    {
                        foreach (var d in Directions)
                        {
                            Vector2Int next = cell + d;
                            if (group.Contains(next) || options.Contains(next) || !CanBeHall(next)) continue;
                            bool close = true;
                            foreach (var member in group) close &= Mathf.Abs(member.x - next.x) + Mathf.Abs(member.y - next.y) <= 2;
                            if (close) options.Add(next);
                        }
                    }
                    if (options.Count == 0) break;
                    group.Add(options[rng.Next(options.Count)]);
                }
                if (group.Count < 2) continue;
                foreach (var cell in group) _hallOf[cell] = halls.Count;
                halls.Add(group);
            }
        }

        bool CanBeHall(Vector2Int cell) =>
            rooms.TryGetValue(cell, out var node) && node.type == RoomType.Normal && node.DoorCount >= 2 && !_hallOf.ContainsKey(cell);

        /// <summary>The sides of a square that open straight into another square of the same hall.</summary>
        public Doors HallSeams(Vector2Int cell)
        {
            Doors seams = Doors.None;
            if (!_hallOf.TryGetValue(cell, out int id)) return seams;
            for (int i = 0; i < 4; i++)
                if (_hallOf.TryGetValue(cell + Directions[i], out int other) && other == id) seams |= (Doors)(1 << i);
            return seams;
        }

        /// <summary>True for the four squares of the boss arena.</summary>
        public bool InArena(Vector2Int cell) =>
            hasArena && cell.x >= arenaOrigin.x && cell.x <= arenaOrigin.x + 1 && cell.y >= arenaOrigin.y && cell.y <= arenaOrigin.y + 1;

        // Grows the exit room into a 2 by 2 block, on whichever side has three free squares that touch nothing else.
        // Nothing here uses the dice, so the rest of the floor is exactly what it would have been without it.
        void TryAddArena()
        {
            Vector2Int e = exit.cell;
            Vector2Int[] origins = { e, e + Vector2Int.left, e + Vector2Int.down, e + Vector2Int.left + Vector2Int.down };
            foreach (var origin in origins)
            {
                var block = new List<Vector2Int> { origin, origin + Vector2Int.right, origin + Vector2Int.up, origin + Vector2Int.one };
                bool fits = true;
                foreach (var cell in block)
                {
                    if (cell == e) continue;
                    if (rooms.TryGetValue(cell, out var there))
                    {
                        // An ordinary fight room already here is swallowed by the arena. Anything else stays what it is.
                        if (there.type != RoomType.Normal) fits = false;
                        continue;
                    }
                }
                if (!fits) continue;

                foreach (var cell in block)
                {
                    if (cell == e) continue;
                    if (rooms.TryGetValue(cell, out var swallowed))
                    {
                        swallowed.type = RoomType.Arena;
                        continue;
                    }
                    var part = new RoomNode { cell = cell, type = RoomType.Arena, distance = exit.distance };
                    rooms.Add(cell, part);
                    ordered.Add(part);
                }
                hasArena = true;
                arenaOrigin = origin;

                // Doorways again for the block and the ordinary rooms beside it: a fight room next to the arena becomes
                // one more way in. The start, the treasure room and the shop keep exactly the doorways they had, so a new
                // arena square beside one of them just has solid earth on that side.
                var touched = new List<Vector2Int>(block);
                foreach (var cell in block)
                    foreach (var d in Directions)
                        if (rooms.TryGetValue(cell + d, out var beside) && beside.type == RoomType.Normal && !touched.Contains(cell + d)) touched.Add(cell + d);
                foreach (var cell in touched)
                {
                    RoomNode node = rooms[cell];
                    Doors before = node.doors;
                    node.doors = Doors.None;
                    for (int i = 0; i < 4; i++)
                    {
                        if (!rooms.TryGetValue(cell + Directions[i], out var other)) continue;
                        bool wasOpen = (before & (Doors)(1 << i)) != 0;
                        if (wasOpen || Joined(node, other)) node.doors |= (Doors)(1 << i);
                    }
                }
                return;
            }
        }

        // Whether two neighbouring rooms that had no doorway between them get one now the arena is there.
        bool Joined(RoomNode a, RoomNode b)
        {
            bool aIn = InArena(a.cell), bIn = InArena(b.cell);
            if (aIn && bIn) return true;
            if (!aIn && !bIn) return false;
            RoomNode outside = aIn ? b : a;
            return outside.type == RoomType.Normal;
        }

        // Next to each other with no doorway between: only ever a new arena square beside the start, treasure room or shop.
        bool WalledOff(RoomNode a, RoomNode b)
        {
            if (!hasArena || InArena(a.cell) == InArena(b.cell)) return false;
            RoomNode outside = InArena(a.cell) ? b : a;
            return outside.type != RoomType.Normal;
        }

        /// <summary>
        /// How many floors a world has: six, with the mini boss on the third and the world's boss on the sixth.
        /// The game was first built and tuned at ten (mini boss on the fifth, boss on the tenth), and the tests still
        /// run at ten; only six and ten are supported.
        /// </summary>
        public static int FloorsPerBiome = 6;

        // A six-floor world plays the first, third, fifth, seventh, ninth and tenth floors of the ten-floor one, so
        // everything tuned by floor (enemy counts, which enemies turn up, mutations, room counts) keeps its meaning.
        static readonly int[] SixStages = { 1, 3, 5, 7, 9, 10 };

        /// <summary>Which floor of its world this is, counting from 1, as the player counts them.</summary>
        public static int FloorOfBiome(int floorNumber) => (Mathf.Max(1, floorNumber) - 1) % Mathf.Max(1, FloorsPerBiome) + 1;

        /// <summary>
        /// How far through its world this floor is, on the scale of 1 to 10 everything is tuned by: 5 has the mini
        /// boss and 10 the boss. The floor after a world's last is 1 of the next world.
        /// </summary>
        public static int FloorInBiome(int floorNumber)
        {
            int floor = FloorOfBiome(floorNumber);
            return FloorsPerBiome == 6 ? SixStages[floor - 1] : floor;
        }

        /// <summary>Half way through a world is the mini boss, the end of it the world's boss.</summary>
        public static bool IsBossFloor(int floorNumber) => FloorInBiome(floorNumber) % 5 == 0;

        /// <summary>About 8 rooms on floor 1, growing to about 15 by floor 9. Boss floors are short: the boss is the point.</summary>
        public static int RoomCountForFloor(int floorNumber)
        {
            if (IsBossFloor(floorNumber)) return 5;
            float t = Mathf.Clamp01((FloorInBiome(floorNumber) - 1) / 8f);
            return Mathf.RoundToInt(Mathf.Lerp(8f, 15f, t));
        }

        public IEnumerable<RoomNode> Neighbours(RoomNode node)
        {
            for (int i = 0; i < 4; i++)
            {
                if ((node.doors & (Doors)(1 << i)) != 0) yield return rooms[node.cell + Directions[i]];
            }
        }

        /// <summary>The same seed and room count always give the same floor.</summary>
        /// <param name="bossArena">Boss floors: the exit room becomes a 2 by 2 arena where there is space for one.</param>
        /// <param name="secret">Ask for a fourth dead end, walled up as a secret room.</param>
        /// <param name="maxHall">The most squares a hall may have; below 2, none (see Pacing).</param>
        public static FloorLayout Generate(int seed, int targetRooms, bool bossArena = false, bool secret = false, int maxHall = 4)
        {
            targetRooms = Mathf.Max(4, targetRooms);
            var rng = new System.Random(seed);
            var cells = new List<Vector2Int> { Vector2Int.zero };
            var taken = new HashSet<Vector2Int> { Vector2Int.zero };

            // Grow: pick any existing room, step one square in a random direction, add a room if the square is free.
            // Every new room touches an old one, so the floor is always connected.
            while (cells.Count < targetRooms)
            {
                Vector2Int to = cells[rng.Next(cells.Count)] + Directions[rng.Next(4)];
                if (taken.Add(to)) cells.Add(to);
            }

            // Treasure, shop and the dare room need a dead end each. If the growth didn't leave three, add them.
            // Boss floors ask for the same three, so a floor is laid out the same way with or without its arena.
            Dictionary<Vector2Int, int> distance;
            Vector2Int exitCell;
            List<Vector2Int> deadEnds;
            for (int guard = 0; ; guard++)
            {
                distance = Distances(cells, taken);
                exitCell = Farthest(cells, distance);
                deadEnds = DeadEnds(cells, taken, exitCell);
                if (deadEnds.Count >= (secret ? 4 : 3) || guard >= 32) break;
                if (!TryAddDeadEnd(cells, taken, distance, rng)) break;
            }

            var layout = new FloorLayout { seed = seed, targetRooms = targetRooms };
            foreach (var cell in cells)
            {
                var node = new RoomNode { cell = cell, distance = distance[cell] };
                for (int i = 0; i < 4; i++)
                {
                    if (taken.Contains(cell + Directions[i])) node.doors |= (Doors)(1 << i);
                }
                layout.rooms.Add(cell, node);
                layout.ordered.Add(node);
            }

            layout.start = layout.rooms[Vector2Int.zero];
            layout.start.type = RoomType.Start;
            layout.exit = layout.rooms[exitCell];
            layout.exit.type = RoomType.Exit;

            // Shuffle the dead ends, then hand out treasure and shop.
            for (int i = deadEnds.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (deadEnds[i], deadEnds[j]) = (deadEnds[j], deadEnds[i]);
            }
            if (deadEnds.Count > 0) layout.rooms[deadEnds[0]].type = RoomType.Treasure;
            if (deadEnds.Count > 1) layout.rooms[deadEnds[1]].type = RoomType.Shop;
            // A third dead end, where the floor happens to have one, is the dare room. Never on a boss's floor.
            if (!bossArena && deadEnds.Count > 2) layout.rooms[deadEnds[2]].type = RoomType.Dare;
            // A fourth, if one was asked for, is walled up.
            if (secret && deadEnds.Count > 3) layout.rooms[deadEnds[3]].type = RoomType.Secret;

            if (bossArena) layout.TryAddArena();
            else layout.TryAddHalls(seed, maxHall);
            return layout;
        }

        static int NeighbourCount(Vector2Int cell, HashSet<Vector2Int> taken)
        {
            int count = 0;
            foreach (var d in Directions) if (taken.Contains(cell + d)) count++;
            return count;
        }

        static Dictionary<Vector2Int, int> Distances(List<Vector2Int> cells, HashSet<Vector2Int> taken)
        {
            var distance = new Dictionary<Vector2Int, int> { { Vector2Int.zero, 0 } };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(Vector2Int.zero);
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                foreach (var d in Directions)
                {
                    var next = cell + d;
                    if (!taken.Contains(next) || distance.ContainsKey(next)) continue;
                    distance[next] = distance[cell] + 1;
                    queue.Enqueue(next);
                }
            }
            return distance;
        }

        static Vector2Int Farthest(List<Vector2Int> cells, Dictionary<Vector2Int, int> distance)
        {
            Vector2Int best = cells[0];
            foreach (var cell in cells) if (distance[cell] > distance[best]) best = cell;
            return best;
        }

        static List<Vector2Int> DeadEnds(List<Vector2Int> cells, HashSet<Vector2Int> taken, Vector2Int exitCell)
        {
            var result = new List<Vector2Int>();
            foreach (var cell in cells)
            {
                if (cell == Vector2Int.zero || cell == exitCell) continue;
                if (NeighbourCount(cell, taken) == 1) result.Add(cell);
            }
            return result;
        }

        // Adds a room on a free square that touches exactly one room. It prefers squares that don't turn an existing
        // dead end into a corridor and don't end up farther away than the exit.
        static bool TryAddDeadEnd(List<Vector2Int> cells, HashSet<Vector2Int> taken, Dictionary<Vector2Int, int> distance, System.Random rng)
        {
            int maxDistance = 0;
            foreach (var cell in cells) maxDistance = Mathf.Max(maxDistance, distance[cell]);

            var preferred = new List<Vector2Int>();
            var fallback = new List<Vector2Int>();
            var seen = new HashSet<Vector2Int>();

            foreach (var cell in cells)
            {
                foreach (var d in Directions)
                {
                    var free = cell + d;
                    if (taken.Contains(free) || !seen.Add(free)) continue;
                    if (NeighbourCount(free, taken) != 1) continue;

                    Vector2Int owner = default;
                    foreach (var back in Directions) if (taken.Contains(free + back)) owner = free + back;

                    bool keepsDeadEnds = owner == Vector2Int.zero || NeighbourCount(owner, taken) >= 2;
                    bool notPastExit = distance[owner] + 1 <= maxDistance;
                    if (keepsDeadEnds && notPastExit) preferred.Add(free);
                    else fallback.Add(free);
                }
            }

            var pool = preferred.Count > 0 ? preferred : fallback;
            if (pool.Count == 0) return false;
            var chosen = pool[rng.Next(pool.Count)];
            taken.Add(chosen);
            cells.Add(chosen);
            return true;
        }

        /// <summary>Checks every rule a floor must obey. An empty list means the layout is good.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (rooms.Count < targetRooms) problems.Add($"only {rooms.Count} rooms, wanted {targetRooms}");
            if (start == null || start.cell != Vector2Int.zero) problems.Add("no start room at the origin");
            if (exit == null) problems.Add("no exit room");

            var count = new Dictionary<RoomType, int>();
            foreach (RoomType type in Enum.GetValues(typeof(RoomType))) count[type] = 0;
            int maxDistance = 0;

            foreach (var node in ordered)
            {
                count[node.type]++;
                maxDistance = Mathf.Max(maxDistance, node.distance);

                for (int i = 0; i < 4; i++)
                {
                    bool hasDoor = (node.doors & (Doors)(1 << i)) != 0;
                    bool hasNeighbour = rooms.TryGetValue(node.cell + Directions[i], out var other);
                    bool otherHasDoor = hasNeighbour && (other.doors & (Doors)(1 << ((i + 2) % 4))) != 0;
                    if (hasNeighbour && !hasDoor && !otherHasDoor && WalledOff(node, other)) continue;
                    if (hasDoor != hasNeighbour) problems.Add($"{node.cell}: door {(Doors)(1 << i)} does not match its neighbour");
                    if (hasNeighbour && !otherHasDoor) problems.Add($"{node.cell}: neighbour {other.cell} has no door back");
                }

                if ((node.type == RoomType.Treasure || node.type == RoomType.Shop || node.type == RoomType.Dare || node.type == RoomType.Secret) && node.DoorCount != 1)
                    problems.Add($"{node.type} at {node.cell} is not a dead end");
            }

            if (count[RoomType.Start] != 1) problems.Add($"{count[RoomType.Start]} start rooms");
            if (count[RoomType.Exit] != 1) problems.Add($"{count[RoomType.Exit]} exit rooms");
            if (count[RoomType.Treasure] != 1) problems.Add($"{count[RoomType.Treasure]} treasure rooms");
            if (count[RoomType.Shop] != 1) problems.Add($"{count[RoomType.Shop]} shop rooms");
            if (count[RoomType.Dare] > 1) problems.Add($"{count[RoomType.Dare]} dare rooms");
            if (count[RoomType.Dare] > 0 && hasArena) problems.Add("a dare room on a boss's floor");
            if (count[RoomType.Arena] != (hasArena ? 3 : 0)) problems.Add($"{count[RoomType.Arena]} arena squares");
            if (hasArena && (exit == null || !InArena(exit.cell))) problems.Add("the arena does not include the exit room");
            if (exit != null && exit.distance != maxDistance) problems.Add("exit is not the farthest room from the start");
            if (exit != null && exit == start) problems.Add("exit is the start room");

            // Connected: walking through doors from the start reaches every room.
            if (start != null)
            {
                var reached = new HashSet<RoomNode> { start };
                var queue = new Queue<RoomNode>();
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    foreach (var next in Neighbours(queue.Dequeue()))
                    {
                        if (reached.Add(next)) queue.Enqueue(next);
                    }
                }
                if (reached.Count != rooms.Count) problems.Add($"only {reached.Count} of {rooms.Count} rooms can be reached");
            }

            return problems;
        }

        /// <summary>Text picture of the floor: S start, E exit, T treasure, $ shop, o normal room.</summary>
        public string ToAscii()
        {
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            foreach (var cell in rooms.Keys)
            {
                minX = Mathf.Min(minX, cell.x); maxX = Mathf.Max(maxX, cell.x);
                minY = Mathf.Min(minY, cell.y); maxY = Mathf.Max(maxY, cell.y);
            }

            var text = new StringBuilder();
            for (int y = maxY; y >= minY; y--)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    char symbol = '.';
                    if (rooms.TryGetValue(new Vector2Int(x, y), out var node))
                    {
                        switch (node.type)
                        {
                            case RoomType.Start: symbol = 'S'; break;
                            case RoomType.Exit: symbol = 'E'; break;
                            case RoomType.Treasure: symbol = 'T'; break;
                            case RoomType.Shop: symbol = '$'; break;
                            case RoomType.Arena: symbol = 'A'; break;
                            case RoomType.Dare: symbol = 'D'; break;
                            default: symbol = 'o'; break;
                        }
                    }
                    text.Append(symbol).Append(' ');
                }
                text.AppendLine();
            }
            return text.ToString();
        }
    }
}
