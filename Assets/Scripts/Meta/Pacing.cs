using UnityEngine;

namespace Shrunk
{
    /// <summary>
    /// How much of the game a player is shown, by how far they have got. A new player's first floors are plain rooms
    /// with plain ants; what makes a fight harder arrives one thing at a time, each after the last has been met.
    /// Within a world, every floor adds a little (more rooms, more enemies, bigger halls); each world deeper in a run
    /// adds more (tougher, more mutated enemies, more elites). Tests open everything (Unlocks.AllOpen).
    /// </summary>
    public static class Pacing
    {
        /// <summary>
        /// 0: still learning (no boss beaten yet). 1: a boss beaten. 2: a world's boss beaten. 3: two worlds' bosses,
        /// the whole game.
        /// </summary>
        public static int Stage
        {
            get
            {
                if (Unlocks.AllOpen || Achievements.EverythingUnlocked) return 3;
                MetaSave meta = SaveSystem.Data.meta;
                int worlds = Unlocks.WorldBosses(meta);
                return worlds >= 2 ? 3 : worlds >= 1 ? 2 : meta.bossesBeaten >= 1 ? 1 : 0;
            }
        }

        static int Runs => SaveSystem.Data.meta.deaths + SaveSystem.Data.meta.extractions;

        /// <summary>
        /// The most squares a hall on this floor may have (below 2: no halls). A world's first floor has none; they
        /// grow to the biggest by its last floors. A new player meets them later, and small first.
        /// </summary>
        public static int MaxHall(int floorInBiome)
        {
            int byFloor = floorInBiome <= 1 ? 0 : floorInBiome <= 3 ? 2 : floorInBiome <= 6 ? 3 : 4;
            int byStage = Stage == 0 ? (Runs >= 1 ? 2 : 0) : Stage == 1 ? 3 : 4;
            return Mathf.Min(byFloor, byStage);
        }

        /// <summary>Floor twists (rush hour, giants, the power cut...) once the basics are known.</summary>
        public static bool TwistsOpen => Stage >= 1 && Runs >= 2;

        /// <summary>The most mutation points an enemy may carry here: none on a new player's first floors.</summary>
        public static int MutationCap(int floorInBiome) => Stage == 0 ? (floorInBiome <= 3 ? 0 : 1) : 99;

        /// <summary>How likely elites are, against the usual: none while learning, half after a first boss.</summary>
        public static float EliteScale => Stage == 0 ? 0f : Stage == 1 ? 0.5f : 1f;

        /// <summary>Enemies' health, by how many worlds deep the run is: a tenth more a world, up to half as much again.</summary>
        public static float DepthHealth(int depth) => Mathf.Min(1.5f, 1f + 0.1f * (Mathf.Max(1, depth) - 1));
    }
}
