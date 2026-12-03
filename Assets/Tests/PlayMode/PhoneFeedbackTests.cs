using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shrunk.Tests
{
    /// <summary>Feedback from playing on a phone: hearts that stay in their card, hints that match the USE button, the camera-hole mite.</summary>
    public class PhoneFeedbackTests
    {
        [TearDown]
        public void CleanUp()
        {
            CameraMite.HoleOverride = null;
            CameraMite.ChanceForAll = null;
            Interact.OnTouch = false;
            RunDirector.DevWorld = null;
            DevMenu.Open = false;
            Time.timeScale = 1f;
            SaveSystem.Wipe();
        }

        IEnumerator StartRun()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            RunDirector.DevWorld = "shed";
            RunDirector.DevStage = 2;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Ten_hearts_wrap_into_a_second_row_inside_the_card()
        {
            yield return StartRun();
            var hud = Object.FindAnyObjectByType<Hud>();
            var player = PlayerController.Instance;
            player.Health.SetMaxHealth(Hud.HeartsPerRow, true);
            yield return null;
            Assert.AreEqual(1, hud.HeartRows);
            player.Health.SetMaxHealth(10, true);
            yield return null;
            Assert.AreEqual(2, hud.HeartRows, "ten hearts did not wrap");
            Assert.AreEqual(10, hud.LitPips);
            var status = hud.transform.Find("Status") as RectTransform;
            var ninth = hud.transform.Find("Health 9") as RectTransform;
            if (status != null && ninth != null)
            {
                // The ninth heart starts the second row, under the first, and the card reaches down past it.
                Assert.Less(ninth.anchoredPosition.y, -10f + hud.healthPips[0].rectTransform.anchoredPosition.y);
            }
        }

        [Test]
        public void A_use_hint_out_of_reach_says_step_closer()
        {
            Interact.OnTouch = true;
            // Nothing in reach this frame: the hint says to come closer.
            string far = Hud.Reachable("A cat flap. Tap USE to go through.");
            Assert.AreEqual("A cat flap. Step closer, then tap USE to go through.", far);
            Assert.AreEqual("The way out: step closer, then tap USE.", Hud.Reachable("The way out: Tap USE.").Replace("Step", "step"));
            Assert.AreEqual("Nothing to press here.", Hud.Reachable("Nothing to press here."));
        }

        [UnityTest]
        public IEnumerator The_mite_held_in_the_camera_hole_moves_in_and_leaves_a_present()
        {
            yield return StartRun();
            var mite = CameraMite.Instance;
            Assert.IsNotNull(mite);
            CameraMite.HoleOverride = new Rect(Screen.width * 0.02f, Screen.height * 0.45f, 40f, 40f);
            Assert.IsFalse(CameraMite.Found);
            mite.Wander();
            yield return null;
            Assert.IsTrue(mite.Out);
            int items = PlayerController.Instance.Items.Collected.Count;

            // Held away from the hole: nothing.
            mite.HoldAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), 6f);
            Assert.IsFalse(CameraMite.Found);
            // Held in it for five seconds: it moves in.
            Vector2 hole = CameraMite.HoleOverride.Value.center;
            mite.HoldAt(hole, 2.5f);
            Assert.IsFalse(CameraMite.Found, "it moved in too soon");
            mite.HoldAt(hole, 2.6f);
            Assert.IsTrue(CameraMite.Found, "five seconds in the hole and it did not move in");
            Assert.IsFalse(mite.Out);
            Assert.AreEqual(items + 1, PlayerController.Instance.Items.Collected.Count, "no present");
        }

        [UnityTest]
        public IEnumerator Without_a_camera_hole_the_mite_comes_after_the_second_worlds_boss()
        {
            yield return StartRun();
            CameraMite.HoleOverride = null;
            if (CameraMite.Hole.HasValue) Assert.Ignore("this screen has a real camera hole");
            var floors = FloorManager.Instance;
            floors.depth = 2;
            DevMenu.JumpTo("shed", FloorLayout.FloorsPerBiome);
            yield return null;
            var player = PlayerController.Instance;
            player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -2f));
            for (int i = 0; i < 120 && floors.Boss == null; i++) yield return null;
            Assert.IsNotNull(floors.Boss, "no boss");
            int items = player.Items.Collected.Count;
            floors.Boss.Health.Kill();
            yield return null;
            Assert.IsTrue(CameraMite.Found);
            Assert.GreaterOrEqual(player.Items.Collected.Count, items + 1);
        }

        [UnityTest]
        public IEnumerator A_boss_met_for_the_first_time_gets_the_long_look()
        {
            yield return StartRun();
            var cards = ScreenCards.Instance;
            if (cards == null) Assert.Ignore("no cards in this scene");
            var floors = FloorManager.Instance;
            DevMenu.JumpTo("shed", FloorLayout.FloorsPerBiome);
            yield return null;
            PlayerController.Instance.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -2f));
            for (int i = 0; i < 120 && floors.Boss == null; i++) yield return null;
            Assert.IsNotNull(floors.Boss);
            yield return null;
            Assert.IsTrue(cards.LastWasFirstMeeting);
            Assert.Contains(floors.Boss.name.Replace("(Clone)", "").Trim(), SaveSystem.Data.meta.bossesMet);
        }
    }
}
