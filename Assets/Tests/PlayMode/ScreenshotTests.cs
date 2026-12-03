using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shrunk.Tests
{
    /// <summary>
    /// Not a real test: saves pictures of the game from each camera view, for looking at without opening Unity.
    /// Only runs when asked for by name:  runtests.ps1 -Filter Capture_camera_views
    /// Pictures land in the system temp folder under shrunk-tests\shots. The HUD is not included.
    /// </summary>
    public class ScreenshotTests
    {
        [UnityTest, Explicit]
        public IEnumerator Capture_camera_views()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;

            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            var follow = CameraFollow.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);

            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);

            // Start room, each view.
            foreach (CameraMode mode in CameraFollow.Order)
            {
                follow.SetMode(mode);
                yield return new WaitForSeconds(0.3f);
                Save(Path.Combine(folder, "start-" + mode + ".png"));
            }

            // A fight room with ants in it, each view.
            // The biggest fight room on a deep floor, so the pictures show how much room there is.
            floors.BuildFloor(8, 4242);
            yield return null;
            RoomNode fight = null;
            foreach (var node in floors.Layout.ordered)
            {
                if (node.type != RoomType.Normal) continue;
                if (fight == null || floors.RoomAt(node.cell).Shape.interior.Count > floors.RoomAt(fight.cell).Shape.interior.Count) fight = node;
            }
            Assert.IsNotNull(fight);
            Room room = floors.RoomAt(fight.cell);
            player.Teleport(room.Centre + Vector3.up * 0.05f);
            yield return new WaitForSeconds(1.2f);

            foreach (CameraMode mode in CameraFollow.Order)
            {
                // Turn to face the nearest ant so the picture shows one.
                Enemy nearest = null;
                foreach (var enemy in Enemy.Active)
                {
                    if (nearest == null || (enemy.transform.position - player.transform.position).sqrMagnitude < (nearest.transform.position - player.transform.position).sqrMagnitude) nearest = enemy;
                }
                if (nearest != null)
                {
                    Vector3 to = nearest.transform.position - player.transform.position;
                    to.y = 0f;
                    player.transform.rotation = Quaternion.LookRotation(to);
                }
                follow.SetMode(mode);
                yield return null;
                yield return null;
                Save(Path.Combine(folder, "fight-" + mode + ".png"));
            }
        }

        // One picture of each kind of fight room, from the wide view, looking at its cover.
        [UnityTest, Explicit]
        public IEnumerator Capture_room_features()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;

            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            var follow = CameraFollow.Instance;
            player.Input.overrideFrame = new InputFrame();
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);

            foreach (RoomFeature feature in System.Enum.GetValues(typeof(RoomFeature)))
            {
                RoomShape.ForceFeature = feature;
                floors.BuildFloor(7, 9001);
                RoomShape.ForceFeature = null;
                yield return null;
                player.Health.SetInvulnerable(600f);

                Room room = null;
                foreach (var node in floors.Layout.ordered)
                {
                    Room candidate = floors.RoomAt(node.cell);
                    if (node.type != RoomType.Normal || candidate.Shape.feature != feature) continue;
                    if (room == null || candidate.Shape.cover.Count + candidate.Shape.spots.Count > room.Shape.cover.Count + room.Shape.spots.Count) room = candidate;
                }
                // Bends only happen where the dice put them, so a floor may have none.
                if (room == null) continue;

                // Look at whatever makes the room what it is: the nearest dew spot, or the nearest cover.
                var tiles = feature == RoomFeature.DewRoom ? room.Shape.spots : room.Shape.cover.Count > 0 ? room.Shape.cover : room.Shape.glows;
                Vector3 look = room.TileWorld(tiles[0]);
                foreach (var tile in tiles)
                {
                    if ((room.TileWorld(tile) - room.Centre).sqrMagnitude < (look - room.Centre).sqrMagnitude) look = room.TileWorld(tile);
                }
                Vector3 to = look - room.Centre;
                player.Teleport(room.Centre - to.normalized * 2f + Vector3.up * 0.05f);
                player.transform.rotation = Quaternion.LookRotation(to);
                foreach (var drip in room.GetComponentsInChildren<DewDrip>()) drip.interval = 1.6f;
                follow.SetMode(CameraMode.Wide);
                yield return new WaitForSeconds(1.3f);
                follow.SetMode(CameraMode.Wide);
                yield return null;
                Save(Path.Combine(folder, "feature-" + feature + ".png"));
            }
        }

        // The Void in each character style, from the front.
        [UnityTest, Explicit]
        public IEnumerator Capture_styles()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            var follow = CameraFollow.Instance;
            follow.enabled = false;
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);

            var style = player.GetComponent<PlayerStyle>();
            Vector3 at = player.transform.position;
            Camera.main.transform.SetPositionAndRotation(at + player.transform.forward * 3.4f + player.transform.right * 1.2f + Vector3.up * 1.5f,
                Quaternion.LookRotation(-player.transform.forward * 3.4f - player.transform.right * 1.2f - Vector3.up * 0.5f));
            for (int i = 0; i < style.styles.Length; i++)
            {
                style.Apply(i);
                yield return null;
                Save(Path.Combine(folder, "style-" + i + "-" + style.styles[i].displayName + ".png"));
            }
            SaveSystem.Wipe();
        }

        // The title, the arrival and floor cards, a boss card and the end-of-biome summary.
        [UnityTest, Explicit]
        public IEnumerator Capture_cards()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            ScreenCards.ShowInTests = true;
            ScreenCards.TitleSeen = false;
            SaveSystem.Data.meta.runsStarted = 3;
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);

            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            PlayerController.Instance.Input.overrideFrame = new InputFrame();
            yield return new WaitForSeconds(0.5f);
            yield return Screen(Path.Combine(folder, "card-title.png"));
            ScreenCards.Instance.DismissTitle();

            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            yield return new WaitForSeconds(0.4f);
            yield return Screen(Path.Combine(folder, "card-biome.png"));

            floors.BuildFloor(4, 4242);
            yield return new WaitForSeconds(0.5f);
            yield return Screen(Path.Combine(folder, "card-floor.png"));

            floors.BuildFloor(10, 99);
            yield return null;
            player.Health.SetInvulnerable(600f);
            player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -11f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.SetMode(CameraMode.Auto);
            for (float t = 0f; t < 3f && floors.Boss == null; t += Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Screen(Path.Combine(folder, "card-boss.png"));
            yield return new WaitForSecondsRealtime(2.5f);

            floors.Boss.Health.Kill();
            for (float t = 0f; t < 3f && floors.ExtractPortal == null; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(0.6f);
            yield return Screen(Path.Combine(folder, "card-summary.png"));
            yield return new WaitForSecondsRealtime(1.6f);
            yield return Screen(Path.Combine(folder, "card-radio.png"));

            ScreenCards.ShowInTests = false;
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_sofa()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            Assert.IsTrue(floors.SetBiome("sofa"));

            // A fight room.
            floors.BuildFloor(8, 4242);
            yield return null;
            RoomNode fight = null;
            foreach (var node in floors.Layout.ordered)
            {
                if (node.type != RoomType.Normal) continue;
                if (fight == null || floors.RoomAt(node.cell).Shape.interior.Count > floors.RoomAt(fight.cell).Shape.interior.Count) fight = node;
            }
            player.Teleport(floors.RoomAt(fight.cell).Centre + Vector3.up * 0.05f);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            CameraFollow.Instance.Snap();
            for (float t = 0f; t < 6f && Time.timeScale <= 0f; t += Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSeconds(1.6f);
            if (floors.LiveEnemies.Count > 0)
            {
                player.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(floors.LiveEnemies[0].transform.position - player.transform.position, Vector3.up));
                CameraFollow.Instance.Snap();
                yield return null;
            }
            yield return Screen(Path.Combine(folder, "sofa-room.png"));

            // The two bosses.
            foreach (int number in new[] { 5, 10 })
            {
                floors.BuildFloor(number);
                yield return null;
                player.Health.SetInvulnerable(600f);
                player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -9f));
                player.transform.rotation = Quaternion.identity;
                CameraFollow.Instance.Snap();
                for (float t = 0f; t < 6f && floors.Boss == null; t += Time.unscaledDeltaTime) yield return null;
                for (float t = 0f; t < 8f && Time.timeScale <= 0f; t += Time.unscaledDeltaTime) yield return null;
                yield return new WaitForSeconds(1.5f);
                player.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(floors.Boss.transform.position - player.transform.position, Vector3.up));
                CameraFollow.Instance.Snap();
                yield return null;
                yield return Screen(Path.Combine(folder, "sofa-boss-" + number + ".png"));

                // And each one's signature moment: the vacuum with its bin open, Grandmother Dust mid-hop.
                var bossNow = floors.Boss;
                System.Func<bool> moment = () => bossNow is RobotVacuum vacuum ? vacuum.BinOpen
                    : bossNow is GrandmotherDust granny && granny.Current == GrandmotherDust.State.Air;
                Time.timeScale = 3f;
                for (float t = 0f; t < 40f && !moment(); t += Time.deltaTime) yield return null;
                Time.timeScale = 1f;
                yield return new WaitForSeconds(bossNow is RobotVacuum ? 0.3f : 0.3f);
                player.Teleport(bossNow.transform.position + new Vector3(0f, 0.05f, -10f));
                player.transform.rotation = Quaternion.identity;
                CameraFollow.Instance.Snap();
                yield return null;
                yield return Screen(Path.Combine(folder, "sofa-boss-" + number + "-moment.png"));
                floors.Boss.Health.Kill();
                yield return new WaitForSeconds(0.5f);
            }
            GameSettings.Reset();
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_fridge()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            Achievements.EverythingUnlocked = true;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            Assert.IsTrue(floors.SetBiome("fridge"));

            // A fight room, late enough for all six kinds.
            floors.BuildFloor(8, 4242);
            yield return null;
            RoomNode fight = null;
            foreach (var node in floors.Layout.ordered)
            {
                if (node.type != RoomType.Normal) continue;
                if (fight == null || floors.RoomAt(node.cell).Shape.interior.Count > floors.RoomAt(fight.cell).Shape.interior.Count) fight = node;
            }
            player.Teleport(floors.RoomAt(fight.cell).Centre + Vector3.up * 0.05f);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(3.6f);
            if (floors.LiveEnemies.Count > 0)
            {
                player.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(floors.LiveEnemies[0].transform.position - player.transform.position, Vector3.up));
                CameraFollow.Instance.Snap();
                yield return null;
            }
            yield return Screen(Path.Combine(folder, "fridge-room.png"));

            // The Leftovers with the lid up, and the Ice Maker mid-volley.
            foreach (int number in new[] { 5, 10 })
            {
                floors.BuildFloor(number);
                yield return null;
                player.Health.SetInvulnerable(600f);
                player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -9f));
                player.transform.rotation = Quaternion.identity;
                CameraFollow.Instance.Snap();
                for (float t = 0f; t < 6f && floors.Boss == null; t += Time.unscaledDeltaTime) yield return null;
                var boss = floors.Boss;
                System.Func<bool> moment = () => boss is Leftovers tub ? tub.IsOpen : boss is IceMaker maker && maker.Volleys > 0;
                Time.timeScale = 3f;
                for (float t = 0f; t < 40f && !moment(); t += Time.deltaTime) yield return null;
                Time.timeScale = 1f;
                yield return new WaitForSeconds(0.5f);
                player.Teleport(boss.transform.position + new Vector3(0f, 0.05f, -9f));
                player.transform.rotation = Quaternion.identity;
                CameraFollow.Instance.Snap();
                yield return null;
                yield return Screen(Path.Combine(folder, "fridge-boss-" + number + ".png"));
                boss.Health.Kill();
                yield return new WaitForSeconds(0.5f);
            }
            Achievements.EverythingUnlocked = false;
            GameSettings.Reset();
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_portals()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            floors.BuildFloor(10);
            yield return null;
            player.Teleport(floors.ArenaCentre + Vector3.up * 0.05f);
            for (float t = 0f; t < 6f && floors.Boss == null; t += Time.unscaledDeltaTime) yield return null;
            for (float t = 0f; t < 8f && Time.timeScale <= 0f; t += Time.unscaledDeltaTime) yield return null;
            RunState.AddSamples(23);
            floors.Boss.Health.Kill();
            for (float t = 0f; t < 8f && floors.ExtractPortal == null; t += Time.unscaledDeltaTime) yield return null;
            player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -9f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            CameraFollow.Instance.Snap();
            yield return new WaitForSecondsRealtime(13f); // the summary goes away
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            yield return Screen(Path.Combine(folder, "portals.png"));
            GameSettings.Reset();
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_finch()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            SaveSystem.Data.meta.runsStarted = 3;
            foreach (var note in FinchNotes.All) FinchNotes.Collect(note);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);

            // The door, in the lab.
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            var door = Object.FindAnyObjectByType<HiddenDoor>();
            player.Teleport(door.transform.position + new Vector3(3.2f, 0.05f, 0f));
            player.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.6f);
            yield return Screen(Path.Combine(folder, "door.png"));

            // The bottom, and Finch.
            RunDirector.Descent = true;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            yield return null;
            player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -5f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.Snap();
            for (float t = 0f; t < 6f && floors.Boss == null; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsNotNull(floors.Boss);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Screen(Path.Combine(folder, "cat-card.png"));
            for (float t = 0f; t < 8f && Time.timeScale <= 0f; t += Time.unscaledDeltaTime) yield return null;
            var cat = (CatBoss)floors.Boss;
            for (float t = 0f; t < 8f && cat.Swipes == 0; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(0.25f);
            player.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(cat.transform.position - player.transform.position, Vector3.up));
            CameraFollow.Instance.Snap();
            yield return null;
            yield return Screen(Path.Combine(folder, "cat-fight.png"));

            cat.Health.TakeDamage(Mathf.CeilToInt(cat.Health.maxHealth * 0.4f), Vector3.forward);
            for (float t = 0f; t < 12f && cat.Current != CatBoss.State.Groom; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(0.6f);
            player.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(cat.transform.position - player.transform.position, Vector3.up));
            CameraFollow.Instance.Snap();
            yield return null;
            yield return Screen(Path.Combine(folder, "cat-washing.png"));
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_gate()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            floors.BuildFloor(10, 4242);
            yield return null;
            BossGate gate = BossGate.All[0];
            // The rooms on the way are already cleared, so no fight shuts a door across the view.
            foreach (var node in floors.Layout.ordered) if (node != floors.Layout.exit) node.cleared = true;
            // Stand in the room before it, looking at the arch.
            Vector3 outward = (gate.transform.position - gate.transform.parent.position);
            outward.y = 0f;
            outward = Mathf.Abs(outward.x) > Mathf.Abs(outward.z) ? new Vector3(Mathf.Sign(outward.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(outward.z));
            player.Teleport(gate.transform.position + outward * 7f + Vector3.up * 0.05f);
            player.transform.rotation = Quaternion.LookRotation(-outward);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            CameraFollow.Instance.Snap();
            yield return new WaitForSecondsRealtime(3.5f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            yield return Screen(Path.Combine(folder, "gate.png"));
            GameSettings.Reset();
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_clouds_and_console()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            CameraFollow.Instance.SetMode(CameraMode.Wide);
            foreach (string id in new[] { "clouds", "console", "aquarium", "toybox", "bathroom", "attic", "shed", "bookshelf", "sink" })
            {
                Assert.IsTrue(floors.SetBiome(id));
                floors.BuildFloor(10);
                yield return null;
                player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -9f));
                for (float t = 0f; t < 4f && floors.Boss == null; t += Time.unscaledDeltaTime) yield return null;
                for (float t = 0f; t < 8f && Time.timeScale == 0f; t += Time.unscaledDeltaTime) yield return null;
                yield return new WaitForSeconds(4f);
                yield return Screen(Path.Combine(folder, id + "-boss.png"));
            }
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_vault()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            CameraFollow.Instance.SetMode(CameraMode.Wide);
            CodeVault.ChanceForAll = 1f;
            for (int floor = 2; floor < 8 && floors.Vault == null; floor++)
            {
                floors.BuildFloor(floor);
                yield return null;
            }
            CodeVault.ChanceForAll = 0f;
            var vault = floors.Vault;
            Assert.IsNotNull(vault);
            for (float t = 0f; t < 8f && Time.timeScale == 0f; t += Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(4.5f);

            // The door and its dials, from a little way back.
            Vector3 dial = vault.transform.position;
            foreach (var each in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (each.name == "Dial 2") dial = each.position;
            Vector3 outward = dial - vault.room.Centre;
            outward.y = 0f;
            player.Teleport(dial + outward.normalized * 3.5f + Vector3.up * 0.05f);
            player.transform.rotation = Quaternion.LookRotation(-outward);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.6f);
            yield return Screen(Path.Combine(folder, "vault-door.png"));

            // The slate.
            player.Teleport(vault.Clue.transform.position + new Vector3(0f, 0.05f, -2.5f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.6f);
            yield return Screen(Path.Combine(folder, "vault-slate.png"));

            // Open it, go in, and watch the beacon.
            for (int d = 0; d < 3; d++) for (int t = 0; t < vault.code[d] && !vault.Open; t++) vault.Turn(d);
            player.Teleport(vault.room.Centre + new Vector3(0f, 0.05f, -2f));
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(1.2f);
            yield return Screen(Path.Combine(folder, "vault-trial.png"));
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_ledges()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            CameraFollow.Instance.SetMode(CameraMode.Wide);
            Assert.IsTrue(floors.SetBiome("bookshelf"));
            Transform ledge = null;
            for (int floor = 3; floor < 9 && ledge == null; floor++)
            {
                floors.BuildFloor(floor);
                yield return null;
                foreach (var each in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (each.name == "Ledge") { ledge = each; break; }
            }
            Assert.IsNotNull(ledge);
            // From the middle of its room, looking at it.
            Vector3 middle = ledge.parent.position;
            Vector3 toLedge = ledge.position - middle;
            toLedge.y = 0f;
            player.Teleport(middle + Vector3.up * 0.05f);
            player.transform.rotation = Quaternion.LookRotation(toLedge);
            CameraFollow.Instance.Snap();
            for (float t = 0f; t < 8f && Time.timeScale == 0f; t += Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(4.5f);
            player.Teleport(middle + Vector3.up * 0.05f);
            player.transform.rotation = Quaternion.LookRotation(toLedge);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.5f);
            yield return Screen(Path.Combine(folder, "ledges.png"));
            // And from overhead, standing beside it.
            player.Teleport(ledge.position - toLedge.normalized * 5f + Vector3.up * 0.05f);
            CameraFollow.Instance.SetMode(CameraMode.TopDown);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.6f);
            yield return Screen(Path.Combine(folder, "ledges-above.png"));
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_secret_wall_and_pause()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            CameraFollow.Instance.SetMode(CameraMode.Wide);

            SecretWall.ChanceForAll = 1f;
            floors.BuildFloor(3);
            yield return null;
            SecretWall.ChanceForAll = 0f;
            var wall = floors.Secret;
            Assert.IsNotNull(wall);
            // From the room next door, looking at the wall.
            Vector3 into = wall.room.Centre - wall.transform.position;
            into.y = 0f;
            Vector3 stand = wall.transform.position - into.normalized * 5f;
            player.Teleport(new Vector3(stand.x, 0.05f, stand.z));
            player.transform.rotation = Quaternion.LookRotation(into.normalized);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(1f);
            foreach (var enemy in new System.Collections.Generic.List<Enemy>(floors.LiveEnemies)) enemy.Health.Kill();
            yield return new WaitForSeconds(0.5f);
            yield return Screen(Path.Combine(folder, "secret-wall.png"));

            var items = GameAssets.Instance.items;
            player.Items.Add(items.Get(ItemType.Sprinkles));
            player.Items.Add(items.Get(ItemType.Sprinkles));
            player.Items.Add(items.Get(ItemType.RubberBand));
            player.Items.Add(items.Get(ItemType.Umbrella));
            PauseMenu.Instance.Open();
            yield return null;
            yield return Screen(Path.Combine(folder, "pause-items.png"));
            PauseMenu.Instance.Close();
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_machine_room_and_cat_box()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            CameraFollow.Instance.SetMode(CameraMode.Wide);

            foreach (var part in MachineParts.All) MachineParts.Take(part);
            floors.WorldsBeaten = 1;
            floors.BuildFloor(10);
            yield return null;
            Assert.IsNotNull(floors.MachineRoom);
            player.Teleport(floors.MachineRoom.transform.position + new Vector3(0f, 0.05f, -5f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(1.2f);
            yield return Screen(Path.Combine(folder, "machine-room.png"));

            FloorManager.CatFlapChanceForAll = 1f;
            floors.BuildFloor(3);
            yield return null;
            Assert.IsNotNull(floors.CatFlap);
            player.Teleport(floors.CatFlap.transform.position + new Vector3(0f, 0.05f, -5f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(1.2f);
            yield return Screen(Path.Combine(folder, "cat-box.png"));
            FloorManager.CatFlapChanceForAll = null;
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_lab_full()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            Playtest.UnlockEverything();
            SaveSystem.Data.meta.labSeen = ~0;
            SaveSystem.Data.meta.hat = 3;
            DailyParcel.Off = false;
            StarterGoals.Off = false;
            SaveSystem.Data.meta.starterGoals = 1 << (int)StarterGoals.Goal.Item;
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            DailyParcel.Off = true;
            StarterGoals.Off = true;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);

            // From the north wall looking south: the portal, the shelf, the rack, the mirror and the door.
            player.Teleport(new Vector3(0f, 0.05f, 2.5f));
            player.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            CameraFollow.Instance.SetMode(CameraMode.Wide);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "lab-south.png"));

            // The workshop, looking at the bench and its pads.
            player.Teleport(new Vector3(21f, 0.05f, -3f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "lab-workshop.png"));

            // The office, looking at the far wall: mirror, clock, cat flap.
            player.Teleport(new Vector3(-18f, 0.05f, 0f));
            player.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "lab-office.png"));

            // And the hub from the far side, toward both doorways.
            player.Teleport(new Vector3(0f, 0.05f, -2f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "lab-north.png"));

            // The item wall, beside the filing cabinet.
            if (ItemWall.Current != null)
            {
                player.Teleport(ItemWall.Current.transform.position + new Vector3(0f, 0.05f, 4f));
                player.transform.rotation = Quaternion.LookRotation(Vector3.back);
                CameraFollow.Instance.Snap();
                yield return new WaitForSeconds(0.8f);
                yield return Screen(Path.Combine(folder, "lab-itemwall.png"));
            }
            GameSettings.Reset();
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_dressing_room()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            var meta = SaveSystem.Data.meta;
            meta.deaths = 2; meta.extractions = 3; meta.runsStarted = 5; meta.bossesBeaten = 3; meta.hat = 5; meta.hatsSeen = ~0; meta.petsSeen = ~0;
            meta.featuresAnnounced.AddRange(System.Enum.GetNames(typeof(Unlocks.Feature)));
            Unlocks.AllOpen = false;
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            CameraFollow.Instance.SetMode(CameraMode.Wide);

            // From the office: the door with its sign.
            player.Teleport(new Vector3(-17f, 0.05f, 1.5f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.AddLook(Mathf.DeltaAngle(CameraFollow.Instance.LookYaw, 0f), 0f);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "dressing-door.png"));

            // Just inside.
            player.Teleport(new Vector3(-17f, 0.05f, 8.6f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.AddLook(Mathf.DeltaAngle(CameraFollow.Instance.LookYaw, 0f), 0f);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "dressing-in.png"));

            // Further in.
            player.Teleport(new Vector3(-18f, 0.05f, 10f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.AddLook(Mathf.DeltaAngle(CameraFollow.Instance.LookYaw, 0f), 0f);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "dressing-hats.png"));

            // Toward the mirror.
            player.Teleport(new Vector3(-16f, 0.05f, 14f));
            player.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
            CameraFollow.Instance.AddLook(Mathf.DeltaAngle(CameraFollow.Instance.LookYaw, -90f), 0f);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "dressing-pets.png"));
            Unlocks.AllOpen = true;
            GameSettings.Reset();
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_mimic()
        {
            GameSettings.Reset();
            SceneManager.LoadScene("Arena");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var spawner = Object.FindAnyObjectByType<EnemySpawner>();
            spawner.maxAlive = 0;
            foreach (var enemy in new List<Enemy>(Enemy.Active)) Object.Destroy(enemy.gameObject);
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            yield return null;

            // One still pretending, one that has been found out, and a real coin for comparison.
            var asleep = (MimicEnemy)spawner.SpawnAt(spawner.biome.EnemyNamed("Mimic"), new Vector3(-2.5f, 0f, 7f), null);
            var awake = (MimicEnemy)spawner.SpawnAt(spawner.biome.EnemyNamed("Mimic"), new Vector3(2.5f, 0f, 7f), null);
            Pickup.Coin(new Vector3(0f, 0f, 6f), 1);
            yield return null;
            awake.Health.TakeDamage(1, Vector3.forward);
            for (float t = 0f; t < 3f && awake.Asleep; t += Time.deltaTime) yield return null;
            awake.frozen = true;
            asleep.frozen = true;
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.3f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            yield return Screen(Path.Combine(folder, "mimic.png"));
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_pause()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            PlayerController.Instance.Input.overrideFrame = new InputFrame();
            yield return new WaitForSecondsRealtime(3.5f);
            PauseMenu.Instance.Open();
            yield return null;
            yield return null;
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            yield return Screen(Path.Combine(folder, "pause.png"));
            PauseMenu.Instance.Close();
            GameSettings.Reset();
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_feedback()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            ScreenCards.ShowInTests = true;
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            try
            {
                SceneManager.LoadScene("Run");
                yield return null;
                yield return null;
                var player = PlayerController.Instance;
                player.Input.overrideFrame = new InputFrame();
                player.Health.SetInvulnerable(600f);
                var floors = FloorManager.Instance;

                // The garden, out of doors.
                Assert.IsTrue(floors.SetBiome("shed"));
                floors.BuildFloor(3);
                yield return new WaitForSecondsRealtime(3.5f);
                yield return Screen(Path.Combine(folder, "garden.png"), 2400, 1080);
                Assert.IsTrue(floors.SetBiome("forest"));
                floors.BuildFloor(3);
                yield return new WaitForSecondsRealtime(3.5f);
                yield return Screen(Path.Combine(folder, "forest.png"), 2400, 1080);

                // The Lawnmower walks on: the camera on its face.
                Assert.IsTrue(floors.SetBiome("shed"));
                floors.BuildFloor(10);
                yield return null;
                player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -9f));
                for (float t = 0f; t < 4f && floors.Boss == null; t += Time.unscaledDeltaTime) yield return null;
                yield return new WaitForSecondsRealtime(0.9f);
                yield return Screen(Path.Combine(folder, "boss-closeup.png"), 2400, 1080);
                for (float t = 0f; t < 6f && Time.timeScale == 0f; t += Time.unscaledDeltaTime) yield return null;
                floors.Boss.Health.Kill();
                yield return new WaitForSeconds(1f);

                // The Glitch, broken into pieces.
                Assert.IsTrue(floors.SetBiome("console"));
                floors.BuildFloor(10);
                yield return null;
                player.Teleport(floors.ArenaCentre + new Vector3(0f, 0.05f, -9f));
                for (float t = 0f; t < 4f && floors.Boss == null; t += Time.unscaledDeltaTime) yield return null;
                for (float t = 0f; t < 6f && Time.timeScale == 0f; t += Time.unscaledDeltaTime) yield return null;
                var glitch = (GlitchBoss)floors.Boss;
                int share = glitch.Health.maxHealth / 4;
                glitch.Health.TakeDamage(share, Vector3.forward);
                yield return new WaitForSeconds(0.6f);
                if (glitch.Pieces.Count > 0) glitch.Pieces[0].Health.TakeDamage(share / 2, Vector3.forward);
                glitch.Health.TakeDamage(share / 2, Vector3.forward);
                yield return new WaitForSeconds(1.5f);
                yield return Screen(Path.Combine(folder, "glitch-pieces.png"), 2400, 1080);
            }
            finally
            {
                ScreenCards.ShowInTests = false;
            }
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_phone()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            FloorResults.ShowInTests = true;
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            try
            {
                SceneManager.LoadScene("Run");
                yield return null;
                yield return null;
                var player = PlayerController.Instance;
                player.Input.overrideFrame = new InputFrame();
                player.Health.SetInvulnerable(600f);
                var touch = Object.FindAnyObjectByType<TouchControls>();
                touch.simulateInEditor = true;
                touch.enabled = false;
                touch.enabled = true;
                RunState.AddCoins(23);
                RunState.AddSamples(41);
                foreach (var type in new[] { ItemType.SugarCube, ItemType.NeedleTip, ItemType.AcidGland, ItemType.FireflyLantern, ItemType.CompoundEye })
                    player.Items.Add(GameAssets.Instance.items.Get(type));
                player.Health.SetMaxHealth(5, true);
                // A Pixel's shape (20:9) with the camera hole on the left.
                SafeArea.Override = new Rect(UnityEngine.Screen.width * 0.05f, 0f, UnityEngine.Screen.width * 0.93f, UnityEngine.Screen.height);
                SafeArea.FitNow();
                yield return new WaitForSecondsRealtime(4f);
                yield return Screen(Path.Combine(folder, "phone-hud.png"), 2400, 1080);
                PauseMenu.Instance.Open();
                yield return null;
                yield return Screen(Path.Combine(folder, "phone-pause.png"), 2400, 1080);
                PauseMenu.Instance.ShowPage(1);
                yield return null;
                yield return Screen(Path.Combine(folder, "phone-pause-2.png"), 2400, 1080);
                PauseMenu.Instance.ShowPage(0);
                yield return null;
                yield return Screen(Path.Combine(folder, "tablet-pause.png"), 1440, 1080);
                PauseMenu.Instance.Close();

                RoomNode shop = null;
                foreach (var node in FloorManager.Instance.Layout.ordered) if (node.type == RoomType.Shop) shop = node;
                var room = FloorManager.Instance.RoomAt(shop.cell);
                Vector2Int door = Vector2Int.zero;
                for (int side = 0; side < 4; side++) if ((shop.doors & (Doors)(1 << side)) != 0) door = FloorLayout.Directions[side];
                var towardDoor = new Vector3(door.x, 0f, door.y);
                player.Teleport(room.Centre + towardDoor * 7f + Vector3.up * 0.05f);
                player.transform.rotation = Quaternion.LookRotation(-towardDoor);
                yield return new WaitForSeconds(1.5f);
                yield return Screen(Path.Combine(folder, "phone-shop.png"), 2400, 1080);

                player.Health.SetInvulnerable(0f);
                player.Health.Kill();
                for (float t = 0f; t < 4f && !FloorResults.ShowingDeath; t += Time.unscaledDeltaTime) yield return null;
                yield return new WaitForSecondsRealtime(2.5f);
                yield return Screen(Path.Combine(folder, "phone-fell.png"), 2400, 1080);
            }
            finally
            {
                SafeArea.Override = null;
                SafeArea.FitNow();
                FloorResults.ShowInTests = false;
                GameSettings.Reset();
            }
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_new_hud()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            InfoScreen.ShowInTests = true;
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            try
            {
                SceneManager.LoadScene("Run");
                yield return null;
                yield return null;
                PlayerController.Instance.Input.overrideFrame = new InputFrame();
                yield return new WaitForSecondsRealtime(4f);
                var hud = Object.FindAnyObjectByType<Hud>();
                hud.Toast(Hud.DareLine, 20f);
                yield return new WaitForSecondsRealtime(0.3f);
                yield return Screen(Path.Combine(folder, "hud-run.png"));
                hud.ShowHelp();
                yield return new WaitForSecondsRealtime(0.3f);
                yield return Screen(Path.Combine(folder, "help.png"));
                InfoScreen.Instance.Close();

                SaveSystem.Data.meta.xp = 300;
                SaveSystem.Data.meta.samples = 2563;
                SaveSystem.Data.meta.itemsFound.AddRange(new[] { 0, 1, 2, 3, 5, 8, 13, 21 });
                SceneManager.LoadScene("Lab");
                yield return null;
                yield return null;
                PlayerController.Instance.Input.overrideFrame = new InputFrame();
                yield return new WaitForSecondsRealtime(3f);
                yield return Screen(Path.Combine(folder, "hud-lab.png"));
                InfoScreen.ShowItems();
                InfoScreen.Instance.Select(2);
                yield return new WaitForSecondsRealtime(0.3f);
                yield return Screen(Path.Combine(folder, "items.png"));
                InfoScreen.Instance.Close();
            }
            finally
            {
                InfoScreen.ShowInTests = false;
                Time.timeScale = 1f;
                GameSettings.Reset();
                SaveSystem.Wipe();
            }
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_hall()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            GameSettings.Radio = 0;
            FloorLayout.HallChanceForAll = 1f;
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            try
            {
                SceneManager.LoadScene("Run");
                yield return null;
                yield return null;
                var player = PlayerController.Instance;
                var floors = FloorManager.Instance;
                player.Input.overrideFrame = new InputFrame();
                player.Health.SetInvulnerable(600f);
                // A floor whose first hall is a big one, if one turns up.
                for (int tries = 0; tries < 30; tries++)
                {
                    floors.BuildFloor(6);
                    yield return null;
                    if (floors.Layout.halls.Count > 0 && floors.Layout.halls[0].Count >= 3) break;
                }
                var hall = floors.Layout.halls[0];
                foreach (var cell in hall) floors.Layout.rooms[cell].cleared = true;
                foreach (var node in floors.Layout.ordered) node.visited = true;
                Room from = floors.RoomAt(hall[0]), to = floors.RoomAt(hall[1]);
                Vector3 look = to.Centre - from.Centre;
                player.Teleport(from.Centre - look.normalized * 8f + Vector3.up * 0.05f);
                player.transform.rotation = Quaternion.LookRotation(look);
                CameraFollow.Instance.SetMode(CameraMode.Shoulder);
                CameraFollow.Instance.Snap();
                yield return new WaitForSeconds(5f);
                yield return Screen(Path.Combine(folder, "hall.png"));
            }
            finally
            {
                FloorLayout.HallChanceForAll = null;
                GameSettings.Reset();
                SaveSystem.Wipe();
            }
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_shelf()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            SaveSystem.Data.meta.runsStarted = 3;
            SaveSystem.Data.meta.bossesBeaten = 6;
            foreach (var specimen in Specimens.All) if (specimen.key != "TrickCandle") SaveSystem.Data.meta.specimens.Add(specimen.key);
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            var shelf = Object.FindAnyObjectByType<SpecimenShelf>();
            player.Teleport(shelf.transform.position + new Vector3(0f, 0.05f, 0.6f));
            player.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.6f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            yield return Screen(Path.Combine(folder, "shelf.png"));
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_cupboard()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            SaveSystem.Data.meta.runsStarted = 3;
            SaveSystem.Data.meta.bossesBeaten = 2;
            Achievements.Unlock(AchievementId.MothersDay);
            Achievements.Unlock(AchievementId.Regicide);
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            var rack = Object.FindAnyObjectByType<WeaponRack>();
            rack.Next();
            player.Teleport(rack.transform.position + new Vector3(1.6f, 0.05f, 0f));
            player.transform.rotation = Quaternion.Euler(0f, 270f, 0f);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.6f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            yield return Screen(Path.Combine(folder, "cupboard.png"));
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_exchange()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var floors = FloorManager.Instance;
            floors.exchangeChanceOverride = 1f;
            floors.BuildFloor(2, 4242);
            yield return null;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            RunState.AddSamples(22);
            player.Teleport(floors.Exchange.transform.position + new Vector3(0f, 0.05f, -3.2f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(3.2f);
            player.Teleport(floors.Exchange.transform.position + new Vector3(0f, 0.05f, -1.6f));
            yield return new WaitForSeconds(0.4f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            yield return Screen(Path.Combine(folder, "exchange.png"));
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_first_day()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            SaveSystem.Data.meta.runsStarted = 1;
            MachineParts.Take(MachineParts.All[0]);
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);

            var board = Object.FindAnyObjectByType<JobBoard>();
            player.Teleport(board.transform.position + new Vector3(1.2f, 0.05f, 0f));
            player.transform.rotation = Quaternion.Euler(0f, 270f, 0f);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.6f);
            yield return Screen(Path.Combine(folder, "noticeboard.png"));

            var panel = Object.FindAnyObjectByType<MachinePanel>();
            player.Teleport(panel.transform.position + new Vector3(-1.4f, 0.05f, 0f));
            player.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.6f);
            yield return Screen(Path.Combine(folder, "machine-panel.png"));
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_range()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            SaveSystem.Data.meta.runsStarted = 2;
            SaveSystem.Data.meta.labSeen = ~0;
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            var range = Object.FindAnyObjectByType<FiringRange>();
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);

            player.Teleport(range.transform.position + new Vector3(-1.5f, 0.05f, 0f));
            CameraFollow.Instance.AddLook(Mathf.DeltaAngle(CameraFollow.Instance.LookYaw, 90f), 0f);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "range.png"));

            // From the lab, looking at the doorway.
            player.Teleport(new Vector3(2.6f, 0.05f, -3.5f));
            CameraFollow.Instance.AddLook(Mathf.DeltaAngle(CameraFollow.Instance.LookYaw, 180f), 0f);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.8f);
            yield return Screen(Path.Combine(folder, "range-door.png"));
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_evidence()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            SaveSystem.Data.meta.runsStarted = 3;
            foreach (int id in new[] { 1, 2, 4 }) FinchNotes.Collect(FinchNotes.Get(id));
            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            player.Input.overrideFrame = new InputFrame();
            var board = Object.FindAnyObjectByType<EvidenceBoard>();
            player.Teleport(board.transform.position + new Vector3(-1.5f, 0.05f, 0f));
            player.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            CameraFollow.Instance.Snap();
            yield return new WaitForSeconds(0.6f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            yield return Screen(Path.Combine(folder, "evidence.png"));
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_arrows()
        {
            GameSettings.Reset();
            SceneManager.LoadScene("Arena");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var spawner = Object.FindAnyObjectByType<EnemySpawner>();
            spawner.maxAlive = 0;
            foreach (var enemy in new List<Enemy>(Enemy.Active)) Object.Destroy(enemy.gameObject);
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            yield return null;
            foreach (var at in new[] { new Vector3(-7f, 0f, -3f), new Vector3(6f, 0f, -5f), new Vector3(0.5f, 0f, -7f), new Vector3(2f, 0f, 7f) })
            {
                spawner.SpawnAt(spawner.biome.EnemyNamed("WorkerAnt"), at, null).frozen = true;
            }
            yield return new WaitForSeconds(0.4f);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            yield return Screen(Path.Combine(folder, "arrows.png"));
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_enemy_lineup()
        {
            SceneManager.LoadScene("Arena");
            yield return null;
            yield return null;

            var player = PlayerController.Instance;
            var spawner = Object.FindAnyObjectByType<EnemySpawner>();
            var follow = CameraFollow.Instance;
            var biome = spawner.biome;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            spawner.maxAlive = 0;
            foreach (var enemy in new System.Collections.Generic.List<Enemy>(Enemy.Active)) Object.Destroy(enemy.gameObject);
            yield return null;

            // Back row: the four ants, plain. Front rows: a worker with each mutation.
            string[] ants = { "WorkerAnt", "SoldierAnt", "SpitterAnt", "WingedAnt" };
            for (int i = 0; i < ants.Length; i++)
            {
                Freeze(spawner.SpawnAt(biome.EnemyNamed(ants[i]), new Vector3(-6f + i * 4f, 0f, 10f), null));
            }
            for (int i = 0; i < biome.mutations.Length; i++)
            {
                var position = new Vector3(-6f + (i % 4) * 4f, 0f, 6f - (i / 4) * 3.5f);
                Freeze(spawner.SpawnAt(biome.EnemyNamed("WorkerAnt"), position, new[] { biome.mutations[i] }));
            }
            // And one carrying three at once.
            Freeze(spawner.SpawnAt(biome.EnemyNamed("SoldierAnt"), new Vector3(0f, 0f, -1.5f),
                new[] { biome.Mutation(MutationType.HardenedShell), biome.Mutation(MutationType.Fast), biome.Mutation(MutationType.ExplodesOnDeath) }));

            player.Teleport(new Vector3(0f, 0.05f, -7f));
            player.transform.rotation = Quaternion.identity;
            yield return new WaitForSeconds(0.5f);

            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);

            follow.SetMode(CameraMode.Shoulder);
            yield return null;
            yield return null;
            Save(Path.Combine(folder, "lineup-Shoulder.png"));

            follow.SetMode(CameraMode.TopDown);
            follow.target = null;
            follow.enabled = false;
            Camera.main.transform.SetPositionAndRotation(new Vector3(0f, 13f, -6f), Quaternion.Euler(55f, 0f, 0f));
            yield return null;
            Save(Path.Combine(folder, "lineup-Above.png"));
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_item_looks()
        {
            SceneManager.LoadScene("Arena");
            yield return null;
            yield return null;

            var player = PlayerController.Instance;
            var spawner = Object.FindAnyObjectByType<EnemySpawner>();
            var follow = CameraFollow.Instance;
            player.Input.overrideFrame = new InputFrame();
            spawner.maxAlive = 0;
            foreach (var enemy in new System.Collections.Generic.List<Enemy>(Enemy.Active)) Object.Destroy(enemy.gameObject);
            player.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            follow.SetMode(CameraMode.TopDown);
            follow.target = null;
            follow.enabled = false;

            // One of each slot, then the rest, so every look gets seen across the two pictures.
            var library = GameAssets.Instance.items;
            ItemType[][] sets =
            {
                new[] { ItemType.NeedleTip, ItemType.SplitterMandible, ItemType.CompoundEye, ItemType.WingBuds, ItemType.ChitinPlate, ItemType.PheromoneCloud, ItemType.LarvaBuddy },
                new[] { ItemType.AcidGland, ItemType.FireflyLantern, ItemType.SugarCube, ItemType.QueensJelly },
                new[] { ItemType.ExtraLegs },
            };
            for (int i = 0; i < sets.Length; i++)
            {
                foreach (var type in sets[i]) player.Items.Add(library.Get(type));
                yield return new WaitForSeconds(0.3f);
                Camera.main.transform.SetPositionAndRotation(new Vector3(1.6f, 1.6f, -3.2f), Quaternion.Euler(12f, -27f, 0f));
                yield return null;
                Save(Path.Combine(folder, "items-front-" + (i + 1) + ".png"));
                Camera.main.transform.SetPositionAndRotation(new Vector3(-1.8f, 1.8f, 3f), Quaternion.Euler(15f, 150f, 0f));
                yield return null;
                Save(Path.Combine(folder, "items-back-" + (i + 1) + ".png"));
            }
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_lab_and_portal_room()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            Upgrades.SetLevel(UpgradeType.ThickerShadow, 2);
            Upgrades.SetLevel(UpgradeType.FieldKit, 1);
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);

            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            PlayerController.Instance.Input.overrideFrame = new InputFrame();
            var follow = CameraFollow.Instance;
            yield return new WaitForSeconds(0.3f);
            Save(Path.Combine(folder, "lab-Shoulder.png"));
            follow.enabled = false;
            Camera.main.transform.SetPositionAndRotation(new Vector3(0f, 15f, -9f), Quaternion.Euler(58f, 0f, 0f));
            yield return null;
            Save(Path.Combine(folder, "lab-Above.png"));

            SaveSystem.Wipe();
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            floors.BuildFloor(10);
            yield return null;
            Room arena = floors.RoomAt(floors.Layout.exit.cell);
            player.Teleport(arena.Centre + new Vector3(0f, 0.05f, -7f));
            player.transform.rotation = Quaternion.identity;
            yield return new WaitForSeconds(2.5f);
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            yield return null;
            yield return null;
            Save(Path.Combine(folder, "queen-fight.png"));

            floors.Boss.Health.Kill();
            yield return new WaitForSeconds(0.6f);
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            yield return null;
            yield return null;
            Save(Path.Combine(folder, "portal-room.png"));
            SaveSystem.Wipe();
        }

        // The whole screen including the HUD, as the player sees it.
        [UnityTest, Explicit]
        public IEnumerator Capture_results()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            FloorResults.ShowInTests = true;
            Achievements.EverythingUnlocked = true;
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);
            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            foreach (var type in new[] { ItemType.NeedleTip, ItemType.AcidGland, ItemType.WingBuds })
                player.Items.Add(GameAssets.Instance.items.Get(type));
            floors.BuildFloor(10);
            yield return null;
            Room arena = floors.RoomAt(floors.Layout.exit.cell);
            player.Teleport(arena.Centre + Vector3.up * 0.05f);
            yield return new WaitForSeconds(0.6f);
            if (floors.Boss != null) floors.Boss.Health.Kill();
            float waited = 0f;
            while (floors.IsLocked && waited < 4f) { waited += Time.unscaledDeltaTime; yield return null; }
            yield return new WaitForSeconds(1f);
            FloorResults.Offer(floors, floors.Portals.Count > 0 ? floors.Portals[0] : null);
            waited = 0f;
            while (!FloorResults.IsOpen && waited < 8f) { waited += Time.unscaledDeltaTime; yield return null; }
            yield return new WaitForSecondsRealtime(2.4f);
            yield return Screen(Path.Combine(folder, "results.png"));
            FloorResults.Instance.Continue();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Screen(Path.Combine(folder, "results-next.png"));
            FloorResults.ShowInTests = false;
            Achievements.EverythingUnlocked = false;
            Time.timeScale = 1f;
            SaveSystem.Wipe();
        }

        [UnityTest, Explicit]
        public IEnumerator Capture_hud()
        {
            SaveSystem.Profile = "tests";
            SaveSystem.Wipe();
            GameSettings.Reset();
            string folder = Path.Combine(Path.GetTempPath(), "shrunk-tests", "shots");
            Directory.CreateDirectory(folder);

            SceneManager.LoadScene("Run");
            yield return null;
            yield return null;
            var player = PlayerController.Instance;
            var floors = FloorManager.Instance;
            player.Input.overrideFrame = new InputFrame();
            player.Health.SetInvulnerable(600f);
            RunState.AddCoins(23);
            RunState.AddSamples(41);
            player.Power.SetMeter(0.7f);
            // A full build, so the item strip under the counters shows a few colours.
            foreach (var type in new[] { ItemType.SugarCube, ItemType.NeedleTip, ItemType.AcidGland, ItemType.FireflyLantern, ItemType.CompoundEye, ItemType.WingBuds, ItemType.ChitinPlate, ItemType.QueensJelly, ItemType.Sprinkles })
                player.Items.Add(GameAssets.Instance.items.Get(type));

            // A fight room, so the minimap, arrows and enemies are all on screen.
            RoomNode fight = null;
            foreach (var node in floors.Layout.ordered) if (node.type == RoomType.Normal) { fight = node; break; }
            player.Teleport(floors.RoomAt(fight.cell).Centre + Vector3.up * 0.05f);
            yield return new WaitForSeconds(1f);
            yield return Screen(Path.Combine(folder, "hud-run.png"));

            // The same, on a phone with a notch on the left and rounded corners on the right.
            SafeArea.Override = new Rect(140f, 0f, UnityEngine.Screen.width - 190f, UnityEngine.Screen.height);
            SafeArea.FitNow();
            yield return null;
            yield return Screen(Path.Combine(folder, "hud-notch.png"));
            SafeArea.Override = null;
            SafeArea.FitNow();

            floors.BuildFloor(5);
            yield return null;
            Room arena = floors.RoomAt(floors.Layout.exit.cell);
            player.Teleport(arena.Centre + new Vector3(0f, 0.05f, -6f));
            player.transform.rotation = Quaternion.identity;
            CameraFollow.Instance.SetMode(CameraMode.Shoulder);
            yield return new WaitForSeconds(1.5f);
            yield return Screen(Path.Combine(folder, "hud-boss.png"));

            PauseMenu.Instance.Open();
            yield return null;
            yield return Screen(Path.Combine(folder, "hud-pause.png"));
            PauseMenu.Instance.Close();

            SceneManager.LoadScene("Lab");
            yield return null;
            yield return null;
            PlayerController.Instance.Input.overrideFrame = new InputFrame();
            SaveSystem.Data.meta.samples = 180;
            var pad = Object.FindObjectsByType<UpgradePad>(FindObjectsSortMode.None)[0];
            PlayerController.Instance.Teleport(pad.transform.position + new Vector3(0f, 0.05f, -1.8f));
            yield return new WaitForSeconds(0.4f);
            yield return Screen(Path.Combine(folder, "hud-lab.png"));
            SaveSystem.Wipe();
        }

        // Draws the HUD into the picture too. Headless Unity can't grab the real screen, so for the moment of the
        // picture the HUD canvas is attached to the camera instead of sitting on top of the screen.
        static IEnumerator Screen(string path) => Screen(path, 1280, 720);

        static IEnumerator Screen(string path, int width, int height)
        {
            var cam = Camera.main;
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            var target = new RenderTexture(width, height, 24);
            cam.targetTexture = target;
            foreach (var canvas in canvases)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 0.5f;
            }
            yield return null;
            yield return null; // a second frame, so anything placed from the canvas size has the new size
            Canvas.ForceUpdateCanvases();
            cam.Render();

            RenderTexture.active = target;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            picture.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(path, picture.EncodeToPNG());
            Object.Destroy(picture);

            foreach (var canvas in canvases)
            {
                if (canvas != null) canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }
            cam.targetTexture = null;
            target.Release();
            Object.Destroy(target);
            Debug.Log("[Shrunk] Saved " + path);
        }

        // Stops an ant thinking so it stands still for its picture; its mutation tells keep animating.
        static void Freeze(Enemy enemy)
        {
            enemy.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            enemy.frozen = true;
        }

        static void Save(string path)
        {
            var cam = Camera.main;
            var target = new RenderTexture(960, 540, 24);
            var previous = cam.targetTexture;
            cam.targetTexture = target;
            cam.Render();
            cam.targetTexture = previous;

            RenderTexture.active = target;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            picture.Apply();
            RenderTexture.active = null;

            File.WriteAllBytes(path, picture.EncodeToPNG());
            Object.Destroy(picture);
            target.Release();
            Object.Destroy(target);
            Debug.Log("[Shrunk] Saved " + path);
        }
    }
}
