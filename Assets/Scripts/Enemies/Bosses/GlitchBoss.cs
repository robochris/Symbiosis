using UnityEngine;
using UnityEngine.AI;

namespace Shrunk
{
    /// <summary>
    /// The Glitch, and (with blinking and scanning switched off) the Cursor before it. Three moves in turn.
    /// Click: three marks in quick succession on the player, each landing a moment later. Blink: a mark where it is
    /// going, near the player; when the mark lands, it is there. Scan: rows of marks sweep across the floor toward
    /// the player, one row after another, each row with a gap in it; stand in the gap. At two thirds and one third it
    /// speeds up and sends for bugs.
    ///
    /// The Glitch also breaks apart. Its health is a pool shared by every piece of it, a quarter of it each round:
    /// when the piece takes its share it splits into two smaller, quicker pieces, each with half; they split in turn,
    /// three times over, down to eight little ones. The bar is the whole pool and the fight ends with the last piece.
    /// The pieces are bodies the boss wears, not bosses of their own: hits on them come off the pool.
    /// </summary>
    public class GlitchBoss : BossEnemy
    {
        public enum Act { Drift, Click, Blink, Scan }

        [Header("Moving")]
        public float moveSpeed = 2.4f;
        public float turnSpeed = 300f;
        public float keepRange = 8f;

        [Header("Click")]
        public int clicks = 3;
        public float clickRadius = 1.5f;
        public float clickFuse = 0.9f;
        public float clickGap = 0.35f;

        [Header("Blink")]
        public bool canBlink = true;
        public float blinkRange = 7f;
        public float blinkFuse = 0.9f;
        public float blinkRadius = 2.2f;

        [Header("Scan")]
        public bool canScan = true;
        [Tooltip("Rows in a sweep, in each phase.")]
        public int[] rowsPerScan = { 2, 3, 4 };
        public float rowGap = 0.55f;
        public float rowFuse = 1f;
        public float markRadius = 1.1f;
        [Tooltip("Marks either side of the middle of a row; one of them is left out.")]
        public int halfRow = 4;

        [Header("Rhythm")]
        public float restBetween = 1.5f;

        [Header("Phases")]
        [Range(0f, 1f)] public float phase2At = 0.66f;
        [Range(0f, 1f)] public float phase3At = 0.33f;
        public float[] phaseSpeed = { 1f, 1.15f, 1.3f };
        public Enemy[] friends;
        public int friendsPerPhase = 2;

        [Header("Breaking apart")]
        [Tooltip("How many times it splits: each round there are twice as many pieces, each this much smaller. 0 for none.")]
        public int splits = 3;
        [Range(0.3f, 1f)] public float pieceShrink = 0.72f;
        [Tooltip("After a split, how long the new halves can't be hit: long enough to see them pop apart, so a strong build doesn't shred a split before it reads.")]
        public float splitCover = 0.6f;
        /// <summary>How many splits have happened this fight, for tests.</summary>
        public int SplitsSeen { get; private set; }

        /// <summary>Which round of splitting this piece is from: 0 is the whole thing.</summary>
        public int Generation { get; private set; }
        /// <summary>What this piece has left of its own share.</summary>
        public float PieceHealth { get; private set; }
        /// <summary>A copy worn as one of the boss's pieces, not the boss itself.</summary>
        public bool IsPiece => _root != null;
        /// <summary>How many pieces are fighting right now, the boss's own body included.</summary>
        public int PiecesLeft => _root != null ? _root.PiecesLeft : 1 + _pieces.Count;
        /// <summary>The pieces besides the boss's own body.</summary>
        public System.Collections.Generic.IReadOnlyList<GlitchBoss> Pieces => _pieces;

        bool Splits => splits > 0 && canBlink && canScan; // the Cursor stays whole

        GlitchBoss _root;
        readonly System.Collections.Generic.List<GlitchBoss> _pieces = new System.Collections.Generic.List<GlitchBoss>();
        static bool _makingPiece;
        int _pieceMax;
        bool _clicksSet;
        int _plainClicks;
        float _plainRest;

        public Act Current { get; private set; }
        public int Clicks { get; private set; }
        public int Blinks { get; private set; }
        public int Rows { get; private set; }
        /// <summary>The gap left in the last row laid, as a position, for tests.</summary>
        public Vector3 LastGap { get; private set; }

        float _timer;
        int _left, _turn;
        Vector3 _blinkTo, _scanFrom, _scanAlong, _scanAcross;

        protected override void OnEnable()
        {
            var bossBefore = InPlay;
            base.OnEnable();
            Current = Act.Drift;
            _timer = 1.5f;
            Clicks = Blinks = Rows = 0;
            _turn = 0;
            if (!_clicksSet)
            {
                _clicksSet = true;
                _plainClicks = clicks;
                _plainRest = restBetween;
            }
            clicks = _plainClicks;
            restBetween = _plainRest;
            Generation = 0;
            transform.localScale = Vector3.one;
            Health.Damaged += OnPieceHit;
            if (_makingPiece)
            {
                // A copy being made as a piece: the bar stays with the boss.
                SetInPlay(bossBefore);
                return;
            }
            _root = null;
            _pieces.Clear();
            if (!Splits) return;
            // The pool is four rounds of the same share: the whole thing, two halves, four quarters, eight eighths.
            // Each share a multiple of what it is halved into, so every half is whole.
            int step = 1 << splits;
            int share = Mathf.Max(1, Mathf.CeilToInt(Health.maxHealth / (float)(splits + 1) / step)) * step;
            Health.SetMaxHealth(share * (splits + 1), true);
            PieceHealth = _pieceMax = share;
        }

        protected override void OnDisable()
        {
            Health.Damaged -= OnPieceHit;
            base.OnDisable();
            // The boss gone (beaten, or the floor gone): its pieces go with it.
            if (_root == null)
            {
                foreach (var piece in _pieces) if (piece != null) Destroy(piece.gameObject);
                _pieces.Clear();
            }
        }

        // A hit on any body comes off that piece's share, and off the pool the bar shows.
        void OnPieceHit(float amount, Vector3 direction)
        {
            if (amount <= 0) return;
            GlitchBoss boss = _root != null ? _root : this;
            if (!boss.Splits || (boss._pieces.Count == 0 && Generation >= boss.splits)) return; // the last piece: an ordinary boss
            PieceHealth = Mathf.Max(0, PieceHealth - amount);
            if (_root != null) Health.Restore(Health.maxHealth); // a piece's own health never runs out; its share does
            boss.SyncPool();
            if (PieceHealth <= 0) boss.Broken(this);
        }

        float PoolLeft()
        {
            float left = PieceHealth;
            foreach (var piece in _pieces) if (piece != null) left += piece.PieceHealth;
            // Every round still to come is in the pool too.
            left += FutureShare(this);
            foreach (var piece in _pieces) if (piece != null) left += FutureShare(piece);
            return left;
        }

        // What a piece still holds in the rounds below it: each round below is its whole share again.
        int FutureShare(GlitchBoss piece) => piece._pieceMax * (splits - piece.Generation);

        void SyncPool()
        {
            float left = PoolLeft();
            if (left > 0) Health.Restore(left);
            else if (!Health.IsDead) Health.Kill();
        }

        // One piece has taken its share: it splits in two, or, the smallest, it is gone.
        void Broken(GlitchBoss piece)
        {
            Fx.Burst(piece.transform.position + Vector3.up * 0.8f * piece.transform.localScale.y, Fx.ColourOf(piece.visual), 22, 6f, 0.18f, 0.5f);
            Sfx.Play(SfxId.EnemyDie, 1.2f);
            if (piece.Generation < splits)
            {
                int each = Mathf.Max(1, piece._pieceMax / 2);
                Vector3 side = piece.transform.right * (2.4f * piece.transform.localScale.x);
                // The piece itself becomes one half, and a new one the other.
                piece.Become(piece.Generation + 1, each);
                Nudge(piece, side);
                var other = MakePiece(piece.Generation, each, piece.transform.position - side);
                if (other == null)
                {
                    // Nowhere to put it: the one half holds both shares.
                    piece.PieceHealth = piece._pieceMax = each * 2;
                }
                // Both halves pop apart and can't be hit for a moment: the split is something to see, and to dodge.
                piece.Health.SetInvulnerable(splitCover);
                if (other != null)
                {
                    other.Health.SetInvulnerable(splitCover);
                    Fx.Burst(other.transform.position + Vector3.up * 0.6f, Fx.ColourOf(piece.visual), 14, 5f, 0.14f, 0.4f);
                }
                SplitsSeen++;
                SyncPool();
                return;
            }

            // The smallest pieces just go. If that was the boss's own body, it carries on as another piece.
            if (piece != this)
            {
                _pieces.Remove(piece);
                Destroy(piece.gameObject);
                SyncPool();
                return;
            }
            GlitchBoss next = null;
            foreach (var other in _pieces)
                if (other != null && (next == null || (other.transform.position - transform.position).sqrMagnitude < (next.transform.position - transform.position).sqrMagnitude)) next = other;
            if (next == null)
            {
                SyncPool();
                return;
            }
            _pieces.Remove(next);
            Controller.enabled = false;
            transform.SetPositionAndRotation(next.transform.position, next.transform.rotation);
            Controller.enabled = true;
            Become(next.Generation, next._pieceMax);
            PieceHealth = next.PieceHealth;
            Destroy(next.gameObject);
            SyncPool();
        }

        // Smaller, quicker, simpler: the little ones only click, and not as often.
        void Become(int generation, int share)
        {
            Generation = generation;
            PieceHealth = _pieceMax = share;
            transform.localScale = Vector3.one * Mathf.Pow(pieceShrink, generation);
            if (_root != null) SpeedMultiplier = 1f + 0.15f * generation;
            restBetween = _plainRest * (1f + 0.4f * generation);
            clicks = generation >= 3 ? 1 : generation >= 2 ? 2 : _plainClicks;
            Current = Act.Drift;
            _timer = 0.6f + 0.3f * generation;
        }

        GlitchBoss MakePiece(int generation, int share, Vector3 at)
        {
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) at = hit.position;
            else at = transform.position;
            GlitchBoss piece;
            _makingPiece = true;
            try
            {
                var from = SourcePrefab as GlitchBoss;
                piece = Instantiate(from != null ? from : this, at + Vector3.up * 0.05f, transform.rotation, transform.parent);
            }
            finally
            {
                _makingPiece = false;
            }
            piece.name = name.Replace("(Clone)", "").Trim() + " piece";
            piece._root = this;
            piece.dropsLoot = false;
            piece.canScan = false;
            piece.canBlink = generation < 2;
            piece.friends = null;
            piece.SourcePrefab = SourcePrefab;
            piece.telegraphMaterial = telegraphMaterial;
            // Its own health is only for being hit: what it has left is its share.
            piece.Health.SetMaxHealth(99999, true);
            piece.Become(generation, share);
            _pieces.Add(piece);
            return piece;
        }

        static void Nudge(GlitchBoss piece, Vector3 by)
        {
            Vector3 to = piece.transform.position + by;
            if (!UnityEngine.AI.NavMesh.SamplePosition(to, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) return;
            piece.Controller.enabled = false;
            piece.transform.position = new Vector3(hit.position.x, piece.transform.position.y, hit.position.z);
            piece.Controller.enabled = true;
        }

        protected override void Think()
        {
            if (!TryGetTarget(out Vector3 targetPosition, out Health targetHealth))
            {
                Move(Vector3.zero);
                return;
            }

            float health = Health01;
            if (_root == null && ((Phase == 1 && health <= phase2At) || (Phase == 2 && health <= phase3At))) NextPhase();

            Vector3 toTarget = targetPosition - transform.position;
            toTarget.y = 0f;
            _timer -= Time.deltaTime * SpeedScale;

            switch (Current)
            {
                case Act.Click:
                    Move(Vector3.zero);
                    Face(toTarget, turnSpeed);
                    if (_timer > 0f) break;
                    if (_left-- > 0)
                    {
                        GroundHazard.SpawnBlast(new Vector3(targetPosition.x, 0f, targetPosition.z), clickRadius, clickFuse, telegraphMaterial);
                        Clicks++;
                        _timer = clickGap;
                        break;
                    }
                    Rest();
                    break;

                case Act.Blink:
                    Move(Vector3.zero);
                    // Flickers while the mark fills; when it lands, so does it.
                    SetVisualScale(Mathf.Repeat(Time.time * 12f, 1f) < 0.5f ? 1f : 0.85f);
                    if (_timer > 0f) break;
                    SetVisualScale(1f);
                    Controller.enabled = false;
                    transform.position = _blinkTo;
                    Controller.enabled = true;
                    Blinks++;
                    Sfx.Play(SfxId.Dodge, 0.8f);
                    Rest();
                    break;

                case Act.Scan:
                    Move(Vector3.zero);
                    if (_timer > 0f) break;
                    if (_left > 0)
                    {
                        LayRow();
                        _left--;
                        _timer = rowGap;
                        break;
                    }
                    Rest();
                    break;

                default:
                    Drift(targetPosition, toTarget);
                    if (_timer <= 0f) NextMove(targetPosition);
                    break;
            }
        }

        // One row of marks across the sweep's line, with one left out: the way through.
        void LayRow()
        {
            int row = (rowsPerScan != null && rowsPerScan.Length >= Phase ? rowsPerScan[Phase - 1] : 3) - _left;
            Vector3 middle = _scanFrom + _scanAlong * (row * markRadius * 2.2f);
            int gap = Random.Range(-halfRow + 1, halfRow);
            for (int i = -halfRow; i <= halfRow; i++)
            {
                Vector3 at = middle + _scanAcross * (i * markRadius * 2f);
                if (i == gap)
                {
                    LastGap = at;
                    continue;
                }
                GroundHazard.SpawnBlast(new Vector3(at.x, 0f, at.z), markRadius, rowFuse, telegraphMaterial);
            }
            Rows++;
        }

        void NextMove(Vector3 targetPosition)
        {
            _turn++;
            // Click, then blink, then scan, in turn; without them, clicks only.
            int pick = _turn % 3;
            if (pick == 1 && canBlink && FindBlink(targetPosition, out Vector3 to))
            {
                _blinkTo = to;
                GroundHazard.SpawnBlast(new Vector3(to.x, 0f, to.z), blinkRadius, blinkFuse / SpeedScale, telegraphMaterial);
                Current = Act.Blink;
                _timer = blinkFuse;
                return;
            }
            if (pick == 2 && canScan)
            {
                // From a little behind the player's far side of it, sweeping back past them.
                Vector3 toPlayer = targetPosition - transform.position;
                toPlayer.y = 0f;
                _scanAlong = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : transform.forward;
                _scanAcross = Vector3.Cross(Vector3.up, _scanAlong);
                _scanFrom = transform.position + _scanAlong * 2.5f;
                _left = rowsPerScan != null && rowsPerScan.Length >= Phase ? rowsPerScan[Phase - 1] : 3;
                Current = Act.Scan;
                _timer = 0f;
                return;
            }
            Current = Act.Click;
            _left = clicks;
            _timer = 0f;
        }

        static NavMeshPath _blinkPath;

        // Somewhere near the player it could have walked to: on the floor, inside the room, never through a wall.
        bool FindBlink(Vector3 targetPosition, out Vector3 to)
        {
            if (_blinkPath == null) _blinkPath = new NavMeshPath();
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector2 around = Random.insideUnitCircle.normalized * Random.Range(3f, blinkRange);
                Vector3 candidate = targetPosition + new Vector3(around.x, 0f, around.y);
                if (!NavMesh.SamplePosition(candidate, out var hit, 1.5f, NavMesh.AllAreas)) continue;
                if (!NavMesh.CalculatePath(transform.position, hit.position, NavMesh.AllAreas, _blinkPath) || _blinkPath.status != NavMeshPathStatus.PathComplete) continue;
                to = hit.position;
                to.y = transform.position.y;
                return true;
            }
            to = transform.position;
            return false;
        }

        void Rest()
        {
            Current = Act.Drift;
            _timer = restBetween;
        }

        void Drift(Vector3 targetPosition, Vector3 toTarget)
        {
            float distance = toTarget.magnitude;
            Vector3 heading;
            if (!CanSee(targetPosition))
            {
                heading = SteerToward(targetPosition) - transform.position;
                heading.y = 0f;
            }
            else
            {
                Vector3 radial = distance > 0.01f ? toTarget / distance : transform.forward;
                heading = Quaternion.Euler(0f, 90f, 0f) * radial * 0.6f + radial * Mathf.Clamp((distance - keepRange) / 3f, -1f, 1f);
            }
            Face(toTarget, turnSpeed);
            Move(heading.sqrMagnitude < 0.01f ? Vector3.zero : heading.normalized * (moveSpeed * SpeedScale));
        }

        void NextPhase()
        {
            Phase++;
            SpeedMultiplier = phaseSpeed != null && phaseSpeed.Length >= Phase ? phaseSpeed[Phase - 1] : 1f;
            Sfx.Play(SfxId.BossAppear);
            if (Splits) return; // it brings its own company now
            for (int i = 0; friends != null && friends.Length > 0 && i < friendsPerPhase; i++)
            {
                Enemy friend = friends[Random.Range(0, friends.Length)];
                float side = i % 2 == 0 ? -1f : 1f;
                if (friend != null) RequestMinion(friend, transform.position + transform.right * (side * 3.5f), false);
            }
        }
    }
}
