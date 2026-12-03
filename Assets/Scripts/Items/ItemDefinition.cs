using UnityEngine;

namespace Shrunk
{
    public enum ItemType
    {
        NeedleTip,
        SplitterMandible,
        AcidGland,
        FireflyLantern,
        CompoundEye,
        ExtraLegs,
        WingBuds,
        ChitinPlate,
        SugarCube,
        PheromoneCloud,
        LarvaBuddy,
        QueensJelly,
        StaticSock,
        BirthdayCandle,
        LostMarble,
        Sprinkles,
        FinchsDose,
        RubberBand,
        IceCube,
        FridgeMagnet,
        SpareBattery,
        Lunchbox,
        /// <summary>Hits harder, at the cost of a point of health for good.</summary>
        PaperHat,
        /// <summary>Everything drops one more coin.</summary>
        PiggyBank,
        /// <summary>Quicker on the feet and the trigger; the dodge takes longer to come back.</summary>
        ColdCoffee,
        /// <summary>The player's puddles splash up high enough to catch fliers.</summary>
        RainBoot,
        /// <summary>The first floor blast or puddle that would hurt the player in each room does not.</summary>
        Umbrella,
        /// <summary>Once a run, a hit that would finish the player is shrugged off.</summary>
        SaveState,
        /// <summary>The dodge goes much further.</summary>
        KiteString,
        /// <summary>Shots that have flown a long way hit harder.</summary>
        MagnifyingGlass,
        /// <summary>Shots come back to the player at the end of their flight, hitting things again.</summary>
        YoYo,
        /// <summary>Every dodge pops, hurting anything right next to the player.</summary>
        BubbleWrap,
        /// <summary>Trophy (the Thundercloud): every sixth shot calls lightning down where it lands.</summary>
        BottledLightning,
        /// <summary>Trophy (the Glitch): two more health, and a full heal.</summary>
        ExtraLife,
        /// <summary>Trophy (the Jack-in-the-Box): one more dodge charge.</summary>
        SpringHeel,
        /// <summary>Trophy (the Toad): the hero power fills half again as fast.</summary>
        Croak,
        /// <summary>Boss item (the Ant Queen): shots split, and go through two more.</summary>
        QueensCommand,
        /// <summary>Boss item (the Trick Candle): shots set things alight, hotter; the dodge leaves fire.</summary>
        EverlastingWick,
        /// <summary>Boss item (the Robot Vacuum): coins and samples come from much further, and every coin drop is one more.</summary>
        DustBag,
        /// <summary>Boss item (the Ice Maker): shots chill harder, and hit for double more often.</summary>
        FrostCore,
        /// <summary>Boss item (the Librarian): one more damage, and the hero power fills faster.</summary>
        OverdueNotice,
        /// <summary>Boss item (the Goldfish): one more health, all of it back, and quicker on the feet.</summary>
        Fishbowl,
        /// <summary>Boss item (the Rubber Duck): every dodge goes pop, harder, and goes further.</summary>
        SqueakyToy,
        /// <summary>Boss item (the Spider): shots come back, and go through one more.</summary>
        SilkThread,
        /// <summary>Boss item (the Lawnmower): shots come much faster, and so do you.</summary>
        GrassClippings,
        /// <summary>Boss item (the Encyclopedia): shots hit harder the further they fly, and hit for double more often.</summary>
        Footnote,
        /// <summary>Boss item (the Tap): shots go through one more and come a fifth faster.</summary>
        PlugChain,
        /// <summary>Two more damage, until the first hit taken breaks it for the run.</summary>
        GlassHeart,
        /// <summary>Enemies look surprised. One shot in twenty hits for double.</summary>
        GooglyEyes,
        /// <summary>A little luck (crits); a pair is a lot more than two of them.</summary>
        OddSock,
        /// <summary>At the last point of health: faster shots and feet.</summary>
        AdrenalineGland,
        /// <summary>A wind-up beetle on your shoulder: every enemy's health over its head, and every hit's damage.</summary>
        ClockworkBeetle
    }

    /// <summary>Where an item shows on the character. Two items in one slot: the newer one shows.</summary>
    public enum ItemSlot { Head, Eyes, Back, Hands, Aura, Body, Companion }

    /// <summary>An item as data: what it is called, where it shows, what it costs in the shop.</summary>
    [CreateAssetMenu(menuName = "Shrunk/Item", fileName = "NewItem")]
    public class ItemDefinition : ScriptableObject
    {
        public ItemType type;
        public string displayName = "Item";
        [TextArea] public string description;
        [Tooltip("One dry line shown after the description. For the laugh, not the rules.")]
        public string flavour;

        /// <summary>What it does, then its joke.</summary>
        public string Blurb => string.IsNullOrEmpty(flavour) ? description : description + "  " + flavour;
        public ItemSlot slot;
        [Tooltip("Rare items never appear in treasure rooms or the shop; they come from bosses.")]
        public bool rare;
        [Tooltip("Coins in the shop.")]
        public int price = 20;
        [Tooltip("Its look, built as an attachment so it works on every character style. Positioned relative to the middle of the body.")]
        public GameObject visual;
        [Tooltip("Colour of the pickup orb.")]
        public Material material;
    }
}
