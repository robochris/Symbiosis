using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shrunk.Tests
{
    /// <summary>Inside the Console, behind the Thundercloud, and the Glitch: clicks, a blink, and rows with a gap.</summary>
    public class ConsoleTests
    {
        PlayerController _player;
        FloorManager _floors;

        [UnitySetUp]
        public IEnumerator LoadRun()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            Radio.Forget();
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            _player = PlayerController.Instance;
            _floors = FloorManager.Instance;
            _player.Input.overrideFrame = new InputFrame();
            _player.Health.SetInvulnerable(600f);
        }

        [TearDown]
        public void CleanUp()
        {
            Time.timeScale = 1f;
            Achievements.EverythingUnlocked = false;
            SaveSystem.Wipe();
        }

        static IEnumerator WaitUntil(System.Func<bool> condition, float timeout, string what)
        {
            for (float t = 0f; t < timeout && !condition(); t += Time.unscaledDeltaTime) yield return null;
            Assert.IsTrue(condition(), "timed out waiting for " + what);
        }

        IEnumerator MeetBoss(int floor)
        {
            _floors.BuildFloor(floor);
            yield return null;
            _player.Teleport(_floors.ArenaCentre + new Vector3(0f, 0.05f, -9f));
            yield return WaitUntil(() => _floors.Boss != null, 4f, "the boss");
            yield return WaitUntil(() => Time.timeScale > 0f, 8f, "the title card to pass");
        }

        [UnityTest]
        public IEnumerator The_console_is_behind_the_thundercloud_and_full_of_its_own_things()
        {
            BiomeDefinition console = null;
            foreach (var biome in _floors.AllBiomes()) if (biome.id == "console") console = biome;
            Assert.IsNotNull(console, "there is no console");
            Assert.IsFalse(Achievements.BiomeUnlocked("console"));

            Assert.IsTrue(_floors.SetBiome("clouds"));
            yield return MeetBoss(5);
            _floors.Boss.Health.Kill();
            yield return null;
            Assert.IsFalse(Achievements.BiomeUnlocked("console"), "the Kite opened the console");
            yield return MeetBoss(10);
            _floors.Boss.Health.Kill();
            yield return null;
            Assert.IsTrue(Achievements.BiomeUnlocked("console"));

            Assert.IsTrue(_floors.SetBiome("console"));
            Assert.AreEqual(8, console.spawnTable.Length);
            foreach (var entry in console.spawnTable) Assert.IsNotNull(entry.prefab);
            Assert.That(ScreenCards.ConsoleLines, Does.Contain(ScreenCards.TipFor("console", 4)));
        }

        [UnityTest]
        public IEnumerator The_glitch_clicks_blinks_to_its_mark_and_sweeps_rows_with_a_gap()
        {
            Assert.IsTrue(_floors.SetBiome("console"));
            yield return MeetBoss(10);
            Assert.IsInstanceOf<GlitchBoss>(_floors.Boss);
            var glitch = (GlitchBoss)_floors.Boss;
            Assert.AreEqual("The Glitch", glitch.displayName);
            Time.timeScale = 2f;

            yield return WaitUntil(() => glitch.Clicks >= 3, 15f, "clicks");
            yield return WaitUntil(() => glitch.Current == GlitchBoss.Act.Blink, 15f, "a blink");
            yield return WaitUntil(() => glitch.Blinks >= 1, 5f, "the blink to land");
            yield return WaitUntil(() => glitch.Rows >= 1, 15f, "a row");

            // The gap in the row really is clear: no mark within a mark's width of it.
            Vector3 gap = glitch.LastGap;
            foreach (var hazard in GroundHazard.All)
            {
                Vector3 to = hazard.transform.position - gap;
                to.y = 0f;
                Assert.Greater(to.magnitude, glitch.markRadius * 1.5f, "a mark in the gap");
            }

            glitch.Health.Kill();
            yield return null;
            Assert.IsTrue(Achievements.Has(AchievementId.Patched));
            Assert.IsTrue(Achievements.StyleUnlocked("Pixel"));
        }

        [UnityTest]
        public IEnumerator The_glitch_breaks_into_smaller_pieces_and_ends_with_the_last()
        {
            Assert.IsTrue(_floors.SetBiome("console"));
            yield return MeetBoss(10);
            var glitch = (GlitchBoss)_floors.Boss;
            int pool = glitch.Health.maxHealth;
            Assert.AreEqual(0, pool % 4, "the pool is not four equal rounds");
            int share = pool / 4;
            Assert.AreEqual(1, glitch.PiecesLeft);

            // Its first quarter: it splits in two, smaller, with the bar still on the one boss.
            glitch.Health.TakeDamage(share, Vector3.forward);
            yield return null;
            Assert.AreEqual(2, glitch.PiecesLeft);
            Assert.AreEqual(pool - share, glitch.Health.Current, "the bar is not the pool");
            Assert.AreSame(glitch, BossEnemy.InPlay, "a piece took the bar");
            Assert.AreSame(glitch, _floors.Boss);
            Assert.Less(glitch.transform.localScale.x, 0.8f, "it did not get smaller");
            var piece = glitch.Pieces[0];
            Assert.IsTrue(piece.IsPiece);
            Assert.AreEqual(1, piece.Generation);
            Assert.AreEqual(share / 2, piece.PieceHealth);
            // The halves pop apart under cover: a strong build cannot shred a split before it is seen.
            Assert.IsTrue(piece.Health.Invulnerable && glitch.Health.Invulnerable, "the split had no moment of cover");
            Assert.AreEqual(1, glitch.SplitsSeen);
            glitch.splitCover = 0f;
            yield return new WaitForSeconds(0.7f);

            // A hit on a piece comes off the pool; when it has taken its half it splits again.
            piece.Health.TakeDamage(share / 2, Vector3.forward);
            yield return null;
            Assert.AreEqual(3, glitch.PiecesLeft);
            Assert.IsFalse(piece.Health.IsDead);

            // Break every piece, smallest round and all: nothing dies early, and the last one ends the fight.
            int kills = RunState.Kills;
            for (int guard = 0; guard < 200 && !glitch.Health.IsDead; guard++)
            {
                GlitchBoss next = glitch.Pieces.Count > 0 ? glitch.Pieces[0] : glitch;
                Assert.AreEqual(kills, RunState.Kills, "a piece counted as the boss beaten");
                next.Health.TakeDamage(Mathf.Max(1, next.PieceHealth), Vector3.forward);
                yield return null;
            }
            Assert.IsTrue(glitch.Health.IsDead, "the last piece did not end it");
            Assert.AreEqual(0, glitch.Pieces.Count);
            yield return null;
            Assert.IsTrue(Achievements.Has(AchievementId.Patched));
        }

        [Test]
        public void Later_bosses_play_faster_and_big_builds_meet_more_health()
        {
            Assert.AreEqual(1f, BossEnemy.FuryFor(300, 1), 0.001f, "the Ant Queen is the yardstick");
            Assert.AreEqual(1f, BossEnemy.FuryFor(100, 1), 0.001f, "a small boss is slowed");
            Assert.Greater(BossEnemy.FuryFor(520, 1), 1.15f, "the Lawnmower is no quicker than the Queen");
            Assert.LessOrEqual(BossEnemy.FuryFor(750, 1), 1.35f);
            Assert.Greater(BossEnemy.FuryFor(300, 3), BossEnemy.FuryFor(300, 1), "deeper is no quicker");
            Assert.AreEqual(1f, BossEnemy.HealthForBuild(0), 0.001f);
            Assert.AreEqual(1.2f, BossEnemy.HealthForBuild(10), 0.001f);
            Assert.AreEqual(1.5f, BossEnemy.HealthForBuild(25), 0.001f);
            Assert.AreEqual(2.05f, BossEnemy.HealthForBuild(80), 0.001f, "a huge build stopped adding health");
        }

        [Test]
        public void Past_the_cap_a_volley_comes_out_as_fewer_harder_shots()
        {
            int cap = Bullet.PlayerShotCap;
            try
            {
                Bullet.PlayerShotCap = Bullet.PlayerShotsLive + 4;
                int room = Bullet.Room(10, out float scale);
                Assert.AreEqual(4, room);
                Assert.AreEqual(2.5f, scale, 0.001f, "the folded shots lost damage");
                Bullet.PlayerShotCap = Bullet.PlayerShotsLive;
                Assert.AreEqual(1, Bullet.Room(3, out scale), "a full sky stopped the player shooting");
                Assert.AreEqual(3f, scale, 0.001f);
                Bullet.PlayerShotCap = 10000;
                Assert.AreEqual(5, Bullet.Room(5, out scale));
                Assert.AreEqual(1f, scale);
            }
            finally
            {
                Bullet.PlayerShotCap = cap;
            }
        }

        [UnityTest]
        public IEnumerator A_boss_gets_angry_near_the_end_and_the_camera_looks_it_in_the_face()
        {
            Assert.IsTrue(_floors.SetBiome("shed"));
            ScreenCards.ShowInTests = true;
            try
            {
                _floors.BuildFloor(10);
                yield return null;
                _player.Teleport(_floors.ArenaCentre + new Vector3(0f, 0.05f, -9f));
                yield return WaitUntil(() => _floors.Boss != null, 4f, "the boss");
                var boss = _floors.Boss;
                var camera = CameraFollow.Instance;
                // The close-up: away to the boss while the world is held, then back to the player.
                yield return null;
                Assert.IsTrue(camera.ShowingOff, "no look at the boss as it walks on");
                float nearest = float.MaxValue;
                for (float t = 0f; t < 1.2f; t += Time.unscaledDeltaTime)
                {
                    nearest = Mathf.Min(nearest, Vector3.Distance(camera.transform.position, boss.transform.position));
                    yield return null;
                }
                Assert.Less(nearest, Vector3.Distance(PlayerController.Instance.transform.position, boss.transform.position), "the camera never went to it");
                for (float t = 0f; t < 6f && camera.ShowingOff; t += Time.unscaledDeltaTime) yield return null;
                Assert.IsFalse(camera.ShowingOff, "the camera stayed on the boss");
                Assert.AreEqual(0f, camera.ShowcaseWeight, 0.01f);

                float calm = boss.Fury;
                Assert.Greater(calm, 1.1f, "the Lawnmower plays at the Queen's pace");
                boss.Health.TakeDamage(Mathf.CeilToInt(boss.Health.maxHealth * 0.8f), Vector3.forward);
                yield return null;
                yield return null;
                Assert.Greater(boss.Fury, calm, "no fury at the end");
                Assert.IsTrue(boss.Raging);
                Assert.AreEqual(calm * boss.furyBoost, boss.Fury, 0.001f);
            }
            finally
            {
                ScreenCards.ShowInTests = false;
            }
        }

        [UnityTest]
        public IEnumerator The_cursor_only_clicks()
        {
            Assert.IsTrue(_floors.SetBiome("console"));
            yield return MeetBoss(5);
            var cursor = (GlitchBoss)_floors.Boss;
            Assert.AreEqual("The Cursor", cursor.displayName);
            Time.timeScale = 3f;
            yield return WaitUntil(() => cursor.Clicks >= 6, 20f, "clicks");
            Assert.AreEqual(0, cursor.Blinks);
            Assert.AreEqual(0, cursor.Rows);
            cursor.Health.Kill();
            yield return null;
            Assert.IsFalse(Achievements.Has(AchievementId.Patched), "the cursor gave out Patched");
        }
    }

    /// <summary>The Daily Experiment: the day's seed, one go a day, and a streak.</summary>
    public class DailyTests
    {
        [SetUp]
        public void Fresh()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            DailyExperiment.TodayOverride = new System.DateTime(2026, 11, 21);
        }

        [TearDown]
        public void CleanUp()
        {
            DailyExperiment.TodayOverride = null;
            RunDirector.Daily = false;
            SaveSystem.Wipe();
        }

        [UnityTest]
        public IEnumerator One_run_a_day_on_the_days_own_floors_and_the_streak_counts_days_in_a_row()
        {
            Assert.AreNotEqual(DailyExperiment.SeedFor(new System.DateTime(2026, 11, 21)), DailyExperiment.SeedFor(new System.DateTime(2026, 11, 22)));
            Assert.AreEqual(DailyExperiment.SeedFor(new System.DateTime(2026, 11, 21)), DailyExperiment.SeedFor(new System.DateTime(2026, 11, 21, 23, 0, 0).Date));

            // Yesterday's was played: today's carries the streak on.
            SaveSystem.Data.meta.dailyDate = "2026-11-20";
            SaveSystem.Data.meta.dailyStreak = 4;
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            var daily = Object.FindAnyObjectByType<DailyExperiment>();
            Assert.IsNotNull(daily, "the lab has no Daily Experiment");
            Assert.That(WorldPrompt.For(daily.transform.position), Does.Contain("one try"));
            Assert.IsTrue(daily.Begin());
            Assert.AreEqual(5, SaveSystem.Data.meta.dailyStreak);
            for (float t = 0f; t < 5f && (SceneManager.GetActiveScene().name != "Run" || FloorManager.Instance == null || FloorManager.Instance.Layout == null); t += Time.unscaledDeltaTime) yield return null;
            yield return null;

            var floors = FloorManager.Instance;
            var director = RunDirector.Instance;
            Assert.IsTrue(director.IsDaily);
            Assert.AreEqual(DailyExperiment.SeedFor(DailyExperiment.Today), floors.fixedSeed);
            Assert.AreEqual(floors.fixedSeed + 1, floors.Layout.seed, "floor 1 is not on the day's seed");
            Assert.AreEqual(FloorTwists.ForDay(floors.fixedSeed), floors.dailyTwist, "no twist of the day");
            floors.BuildFloor(4);
            yield return null;
            Assert.AreEqual(floors.dailyTwist, floors.Twist, "floor 4 of a daily does not have the day's twist");
            Assert.AreEqual(floors.fixedSeed, SaveSystem.Data.run.dailySeed, "a resumed daily would lose its seed");
            Assert.AreEqual(4, SaveSystem.Data.meta.dailyFloor);

            // Back in the lab: no second go today, whatever happens.
            SaveSystem.Data.run = new RunSave();
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            daily = Object.FindAnyObjectByType<DailyExperiment>();
            Assert.IsFalse(daily.Begin(), "a second go on the same day");
            Assert.That(WorldPrompt.For(daily.transform.position), Does.Contain("floor 4").And.Contain("tomorrow"));

            // Skip a day and the streak starts again.
            DailyExperiment.TodayOverride = new System.DateTime(2026, 11, 23);
            Assert.IsTrue(daily.Begin());
            Assert.AreEqual(1, SaveSystem.Data.meta.dailyStreak);
            Assert.AreEqual(5, SaveSystem.Data.meta.dailyBestStreak);
            RunDirector.Daily = false;
            yield return new WaitForSecondsRealtime(1.2f);
        }
    }
}
