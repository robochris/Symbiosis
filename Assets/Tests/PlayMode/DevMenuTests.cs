using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shrunk.Tests
{
    /// <summary>The dev menu: a run started straight into a world and floor, and a jump from one world to another.</summary>
    public class DevMenuTests
    {
        [TearDown]
        public void CleanUp()
        {
            DevMenu.God = false;
            DevMenu.Open = false;
            RunDirector.DevWorld = null;
            Time.timeScale = 1f;
            SaveSystem.Wipe();
        }

        [UnityTest]
        public IEnumerator A_run_can_start_on_any_floor_of_any_world_and_jump_to_another()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            RunDirector.DevWorld = "shed";
            RunDirector.DevStage = FloorLayout.FloorsPerBiome;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var floors = FloorManager.Instance;
            Assert.AreEqual("shed", floors.biome.id);
            Assert.IsTrue(FloorLayout.IsBossFloor(floors.FloorNumber), "not the boss floor");
            Assert.IsNull(RunDirector.DevWorld, "the dev start was not used up");

            DevMenu.JumpTo("attic", 3);
            yield return null;
            Assert.AreEqual("attic", floors.biome.id);
            Assert.AreEqual(3, FloorLayout.FloorOfBiome(floors.FloorNumber));

            DevMenu.God = true;
            yield return null;
            var player = PlayerController.Instance;
            int before = player.Health.Current;
            player.Health.TakeDamage(1, Vector3.forward);
            Assert.AreEqual(before, player.Health.Current, "god mode let a hit through");
        }

        [UnityTest]
        public IEnumerator Every_boss_is_a_tap_away_the_machine_and_the_cat_too()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            RunDirector.DevWorld = "shed";
            RunDirector.DevStage = 1;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var floors = FloorManager.Instance;
            var menu = DevMenu.Instance;
            Assert.IsNotNull(menu);

            DevMenu.Show();
            yield return null;
            Assert.IsTrue(DevMenu.Open);
            Assert.AreEqual(0f, Time.timeScale, "the game ran on under the menu");
            menu.ShowTab(DevMenu.Tab.Bosses);
            var labels = menu.Labels;
            Assert.Contains("THE MACHINE", labels);
            Assert.Contains("THE CAT", labels);
            Assert.GreaterOrEqual(labels.Count, 2 + 2 * 10, "not every world's boss and mini-boss is listed");

            // The Machine: its room, the player in the arena.
            Assert.IsTrue(menu.Press("THE MACHINE"));
            Assert.IsFalse(DevMenu.Open, "the menu stayed up");
            yield return null;
            yield return null;
            Assert.AreEqual("machine", floors.biome.id);
            Assert.AreEqual(1f, Time.timeScale);

            // Then the Cat, from there.
            DevMenu.Show();
            menu.ShowTab(DevMenu.Tab.Bosses);
            Assert.IsTrue(menu.Press("THE CAT"));
            yield return null;
            yield return null;
            Assert.AreEqual("bottom", floors.biome.id);

            // And a world boss, back out of the specials.
            DevMenu.Show();
            menu.ShowTab(DevMenu.Tab.Bosses);
            string attic = null;
            foreach (var label in menu.Labels) if (label.Contains("The Attic") || label.Contains("Attic")) { attic = label; break; }
            Assert.IsNotNull(attic, "no attic boss button");
            Assert.IsTrue(menu.Press(attic));
            yield return null;
            yield return null;
            Assert.AreEqual("attic", floors.biome.id);
            Assert.IsTrue(FloorLayout.IsBossFloor(floors.FloorNumber));

            // Every tab fills without trouble.
            DevMenu.Show();
            foreach (DevMenu.Tab tab in System.Enum.GetValues(typeof(DevMenu.Tab)))
            {
                menu.ShowTab(tab);
                Assert.Greater(menu.Labels.Count, 0, tab + " is empty");
            }
            // The force switches are the same ones the other tests set: put them all back as found.
            var saved = new System.Collections.Generic.List<(System.Reflection.FieldInfo, object)>();
            foreach (var type in typeof(FloorManager).Assembly.GetTypes())
                foreach (var field in type.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public))
                    if (field.Name.EndsWith("ForAll")) saved.Add((field, field.GetValue(null)));
            menu.ShowTab(DevMenu.Tab.Force);
            SecretWall.ChanceForAll = null;
            menu.ShowTab(DevMenu.Tab.Force);
            Assert.IsTrue(menu.Press("Secret rooms"));
            Assert.AreEqual(1f, SecretWall.ChanceForAll);
            Assert.IsTrue(menu.Press("Everything back to normal"));
            Assert.IsNull(SecretWall.ChanceForAll);
            foreach (var (field, value) in saved) field.SetValue(null, value);
        }
    }
}
