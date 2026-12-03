using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Shrunk
{
    /// <summary>
    /// The floor as small squares. Rooms you have been in are bright, rooms next to them are dim, the rest stay hidden.
    /// Special rooms keep their colour so you can plan a route. A small pointer shows where in the room you are and
    /// which way you are looking: with the camera behind the character there is no "up is north" to go by.
    /// </summary>
    public class Minimap : MonoBehaviour
    {
        [Tooltip("The squares are created inside this rect and scaled to fit it.")]
        public RectTransform container;
        public float maxTileSize = 40f;
        public float gap = 4f;

        public Color startColor = new Color(0.45f, 0.95f, 1f);
        public Color normalColor = new Color(0.8f, 0.8f, 0.8f);
        public Color exitColor = new Color(0.35f, 0.9f, 0.4f);
        public Color treasureColor = new Color(1f, 0.82f, 0.2f);
        public Color shopColor = new Color(0.45f, 0.55f, 1f);
        public Color dareColor = new Color(1f, 0.4f, 0.3f);
        public Color lockedColor = new Color(1f, 0.35f, 0.25f);
        public Color pointerColor = new Color(0.05f, 0.05f, 0.08f);

        /// <summary>The "you are here" pointer. Its position is where you are; its up is where you are looking.</summary>
        public RectTransform Pointer { get; private set; }
        float _pitch;
        Vector2 _room;
        Vector2 _centre;

        readonly Dictionary<Vector2Int, Image> _tiles = new Dictionary<Vector2Int, Image>();

        /// <summary>True when the square for this cell is on the map right now.</summary>
        public bool Shows(Vector2Int cell) => _tiles.TryGetValue(cell, out var tile) && tile.enabled;

        public int VisibleTiles
        {
            get
            {
                int count = 0;
                foreach (var tile in _tiles.Values) if (tile.enabled) count++;
                return count;
            }
        }

        void OnEnable()
        {
            FloorManager.FloorBuilt += Rebuild;
            FloorManager.RoomChanged += Refresh;
        }

        void OnDisable()
        {
            FloorManager.FloorBuilt -= Rebuild;
            FloorManager.RoomChanged -= Refresh;
        }

        void Rebuild(FloorManager floors)
        {
            foreach (var tile in _tiles.Values) Destroy(tile.gameObject);
            _tiles.Clear();
            if (Pointer != null) Destroy(Pointer.gameObject);

            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            foreach (var cell in floors.Layout.rooms.Keys)
            {
                minX = Mathf.Min(minX, cell.x); maxX = Mathf.Max(maxX, cell.x);
                minY = Mathf.Min(minY, cell.y); maxY = Mathf.Max(maxY, cell.y);
            }

            int columns = maxX - minX + 1, rows = maxY - minY + 1;
            if (_room.x <= 0f) _room = container.rect.size;
            float pitch = Mathf.Min(maxTileSize + gap, _room.x / columns, _room.y / rows);
            // The card is as big as the floor's map and no bigger, tucked under the pause button in the corner.
            container.sizeDelta = new Vector2(columns * pitch, rows * pitch);
            var frame = (RectTransform)transform;
            frame.pivot = new Vector2(1f, 1f);
            frame.sizeDelta = container.sizeDelta + new Vector2(28f, 28f);
            frame.anchoredPosition = new Vector2(-34f, -128f);
            var centre = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);

            foreach (var node in floors.Layout.ordered)
            {
                var go = new GameObject("Tile " + node.cell.x + "," + node.cell.y, typeof(RectTransform), typeof(Image));
                var rect = (RectTransform)go.transform;
                rect.SetParent(container, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                // A big room (the boss's arena, a hall) is one room: its squares grow across the gaps between them,
                // and only those, so it is drawn as one block with the usual gap round the outside.
                var layout = floors.Layout;
                float half = gap * 0.5f;
                float east = layout.SameRoom(node.cell, node.cell + Vector2Int.right) ? half : 0f;
                float west = layout.SameRoom(node.cell, node.cell + Vector2Int.left) ? half : 0f;
                float north = layout.SameRoom(node.cell, node.cell + Vector2Int.up) ? half : 0f;
                float south = layout.SameRoom(node.cell, node.cell + Vector2Int.down) ? half : 0f;
                rect.anchoredPosition = (new Vector2(node.cell.x, node.cell.y) - centre) * pitch + new Vector2(east - west, north - south) * 0.5f;
                rect.sizeDelta = new Vector2(pitch - gap + east + west, pitch - gap + north + south);
                var image = go.GetComponent<Image>();
                image.raycastTarget = false;
                _tiles.Add(node.cell, image);
            }

            _pitch = pitch;
            _centre = centre;
            Pointer = Mark("You", container, new Vector2(7f, 7f), Vector2.zero);
            Mark("Nose", Pointer, new Vector2(3f, 8f), new Vector2(0f, 6f));
        }

        RectTransform Mark(string name, Transform parent, Vector2 size, Vector2 position)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            image.color = pointerColor;
            image.raycastTarget = false;
            return rect;
        }

        void LateUpdate()
        {
            var floors = FloorManager.Instance;
            var player = PlayerController.Instance;
            if (Pointer == null || floors == null || player == null) return;

            // The map is the floor seen from above with north up, one square per room.
            Vector3 position = player.transform.position;
            Vector2 onGrid = new Vector2(position.x, position.z) / floors.cellSize;
            Pointer.anchoredPosition = (onGrid - _centre) * _pitch;
            Pointer.SetAsLastSibling();

            var follow = CameraFollow.Instance;
            float yaw = follow != null && follow.IsLookMode ? follow.LookYaw : player.transform.eulerAngles.y;
            Pointer.localRotation = Quaternion.Euler(0f, 0f, -yaw);
        }

        void Refresh(FloorManager floors)
        {
            var layout = floors.Layout;
            foreach (var node in layout.ordered)
            {
                if (!_tiles.TryGetValue(node.cell, out var tile)) continue;

                // A room bigger than one square (the boss's arena, a hall) is one room on the map: seen all at once,
                // visited all at once, one colour, never lit up a square at a time.
                if (layout.InArena(node.cell) || layout.InHall(node.cell))
                {
                    var cells = layout.InArena(node.cell) ? ArenaCells(layout) : layout.HallCells(node.cell);
                    bool seen = false, been = false, here = false;
                    foreach (var cell in cells)
                    {
                        var part = layout.rooms[cell];
                        been |= part.visited;
                        here |= part == floors.CurrentNode;
                        foreach (var neighbour in layout.Neighbours(part))
                            if (neighbour.visited && !layout.SameRoom(cell, neighbour.cell)) seen = true;
                    }
                    seen |= been;
                    tile.enabled = seen;
                    if (!seen) continue;
                    Color block = layout.InArena(node.cell) ? exitColor : normalColor;
                    if (here && floors.IsLocked) block = lockedColor;
                    block.a = been ? 1f : 0.35f;
                    tile.color = block;
                    tile.rectTransform.localScale = Vector3.one;
                    continue;
                }

                bool discovered = node.visited;
                // A secret room is not on the map until its wall is down, whoever has stood where. A Compound Eye sees
                // the cracks from next door: it shows faintly once a room beside it is found.
                if (node.type == RoomType.Secret)
                {
                    var secret = floors.Secret;
                    bool open = secret == null || secret.Broken;
                    bool eye = false;
                    var player = PlayerController.Instance;
                    if (!open && player != null && player.Items != null && player.Items.Count(ItemType.CompoundEye) > 0)
                        foreach (var neighbour in floors.Layout.Neighbours(node)) eye |= neighbour.visited;
                    discovered = open ? node.visited : eye;
                    tile.enabled = discovered;
                    if (!discovered) continue;
                    Color hidden = ColorFor(node.type);
                    hidden.a = open && node.visited ? 1f : 0.35f;
                    tile.color = hidden;
                    tile.rectTransform.localScale = Vector3.one * (node == floors.CurrentNode ? 1.25f : 1f);
                    continue;
                }
                // The machine's room is not on the map until somebody walks into it.
                if (!discovered && node.type != RoomType.Machine)
                {
                    foreach (var neighbour in floors.Layout.Neighbours(node))
                    {
                        if (neighbour.visited) { discovered = true; break; }
                    }
                }

                tile.enabled = discovered;
                if (!discovered) continue;

                bool current = node == floors.CurrentNode;
                Color color = ColorFor(node.type);
                if (current && floors.IsLocked) color = lockedColor;
                color.a = node.visited ? 1f : 0.35f;
                tile.color = color;
                tile.rectTransform.localScale = Vector3.one * (current ? 1.25f : 1f);
            }
            FitCard();
        }

        // The card hugs the squares that are showing, so it starts small and grows as the floor is found.
        void FitCard()
        {
            bool any = false;
            Vector2 min = Vector2.zero, max = Vector2.zero;
            foreach (var tile in _tiles.Values)
            {
                if (!tile.enabled) continue;
                var rect = tile.rectTransform;
                Vector2 lo = rect.anchoredPosition - rect.sizeDelta * 0.5f, hi = rect.anchoredPosition + rect.sizeDelta * 0.5f;
                if (!any) { min = lo; max = hi; any = true; }
                else { min = Vector2.Min(min, lo); max = Vector2.Max(max, hi); }
            }
            if (!any) return;
            var frame = (RectTransform)transform;
            Vector2 size = Vector2.Max(max - min + new Vector2(36f, 36f), new Vector2(110f, 110f));
            frame.sizeDelta = size;
            container.anchoredPosition = -(min + max) * 0.5f;
        }

        static List<Vector2Int> ArenaCells(FloorLayout layout)
        {
            var cells = new List<Vector2Int>();
            foreach (var cell in layout.rooms.Keys) if (layout.InArena(cell)) cells.Add(cell);
            return cells;
        }

        Color ColorFor(RoomType type)
        {
            switch (type)
            {
                // The start room is not marked: the player's own marker says where they are, and it is only a room.
                case RoomType.Start: return normalColor;
                case RoomType.Exit: return exitColor;
                case RoomType.Arena: return exitColor;
                case RoomType.Treasure: return treasureColor;
                case RoomType.Shop: return shopColor;
                case RoomType.Dare: return dareColor;
                case RoomType.Machine: return new Color(0.45f, 1f, 0.6f);
                case RoomType.Secret: return new Color(0.85f, 0.75f, 0.55f);
                case RoomType.Vault: return new Color(0.75f, 0.55f, 1f);
                default: return normalColor;
            }
        }
    }
}
