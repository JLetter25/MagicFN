using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Ready-made decks of real cards for <see cref="BasicBot"/>: creatures that attack and block well, and simple spells.
    /// The rules engine carries out every line of every card in them.
    /// </summary>
    /// <remarks>They are only lists of names. Looking up the cards needs Scryfall or its cache.</remarks>
    public static class PracticeDecks
    {
        private const int DeckSize = 100;

        /// <summary>A new list with every deck.</summary>
        public static IReadOnlyList<DeckList> CreateAll() => new[]
        {
            Build("Green Giants", "Kodama of the North Tree", "Forest",
                "Dragon Sniper", "Fang of Shigeki", "Ankle Biter", "Moss Viper", "Tajuru Blightblade", "Elvish Visionary",
                "Ambush Viper", "Deadly Recluse", "Thornweald Archer", "Grizzly Bears", "Runeclaw Bear", "Bear Cub",
                "Balduvian Bears", "Woodland Changeling", "Kalonian Tusker", "Forest Bear", "Wood Elves",
                "Chomping Changeling", "Llanowar Visionary", "Twin-Silk Spider", "Stickytongue Sentinel", "Uktabi Orangutan",
                "Hyrax Tower Scout", "Alpine Grizzly", "Leatherback Baloth", "Dawn's Light Archer", "Orazca Frillback",
                "Sporecap Spider", "Bounding Wolf", "Ordinary Bear", "Colossadactyl", "Golden Bear", "Rumbling Baloth",
                "Kessig Recluse", "Giant Spider", "Ferocious Zheng", "Grazing Whiptail", "Magnigoth Sentry", "Conifer Strider",
                "Broodhunter Wurm", "Cloudcrown Oak", "Acidic Slime", "Biogenic Ooze", "Thragtusk", "Owlbear", "Gigantosaurus",
                "Garruk's Gorehorn", "Game-Trail Changeling", "Earthshaker Dreadmaw", "Quakestrider Ceratops", "Vorstclaw",
                "Quilled Slagwurm", "Rampant Growth", "Nature's Lore", "Three Visits", "Cultivate", "Kodama's Reach",
                "Beast Within", "Harmonize", "Shamanic Revelation"),
            Build("White Wings", "Commander Eesha", "Plains",
                "Healer's Hawk", "Segovian Angel", "Battlefield Raptor", "Swooping Lookout", "Savannah Lions",
                "Spirited Companion", "Helpful Hunter", "Thalia's Lieutenant", "White Orchid Phantom",
                "Invasion Reinforcements", "Impostor of the Sixth Pride", "Alpine Watchdog", "Brightblade Stoat",
                "Ajani's Sunstriker", "Mesa Unicorn", "Fencing Ace", "Inspiring Overseer", "Blade Splicer",
                "Priest of Ancient Lore", "Shrike Force", "Aerial Responder", "Avian Changeling", "Skyhunter Skirmisher",
                "Healer's Flock", "Golden-Tail Disciple", "Griffin Sentinel", "Diving Griffin", "Sunspire Griffin",
                "Kithkin Billyrider", "Irregular Cohort", "Master Splicer", "Seraph of Dawn", "Changeling Sentinel",
                "Abbey Griffin", "Skyhunter Patrol", "Armored Griffin", "Razorfoot Griffin", "Aardvark Sloth",
                "Ekundu Griffin", "Pillarfield Ox", "Assault Griffin", "Regal Caracal", "Serra Angel", "Dawnstrike Paladin",
                "Shepherd of the Lost", "Shining Aerosaur", "Captain of the Watch", "Subjugator Angel", "Sunblade Angel",
                "Seraph of the Suns", "Swords to Plowshares", "Path to Exile", "Disenchant", "Generous Gift",
                "Stroke of Midnight", "Revitalize"),
            Build("Red Raiders", "Rorix Bladewing", "Mountain",
                "Monastery Swiftspear", "Mons's Goblin Raiders", "Warship Scout", "Mountain Bandit", "Goblin Instigator",
                "Goblin Trailblazer", "Dwarven Forge-Chanter", "Goblin Assailant", "Nest Robber", "Satyr Rambler",
                "Lightning Visionary", "Sanguinary Mage", "Rustrazor Butcher", "Goblin Striker", "Deer-Dog",
                "Thopter Engineer", "Underfoot Underdogs", "Elder Auntie", "Boggart Brute", "Krenko's Enforcer",
                "Raging Redcap", "Breakneck Berserker", "Hulking Bugbear", "Two-Headed Cerberus", "Frenzied Raptor",
                "Goblin Sky Raider", "Twinscroll Shaman", "Brazen Scourge", "Beetleback Chief", "Goblin Ringleader",
                "Volley Veteran", "Flametongue Kavu", "Goblin Gang Leader", "Komodo Rhino", "Dragon Moose",
                "Lightning Elemental", "Skyraker Giant", "Bladetusk Boar", "Needlepeak Spider", "Borderland Minotaur",
                "Thundercloud Shaman", "Quaketusk Boar", "Charging Monstrosaur", "Dragon-Style Twins", "Rearing Embermare",
                "Fire Elemental", "Resistance Skywarden", "Red Dragon", "Tyrant of Kher Ridges", "Conquering Manticore",
                "Minotaur Aggressor", "Lightning Bolt", "Shock", "Lightning Strike", "Boltwave", "Abrade", "Gut Shot")
        };

        /// <summary>The bot in a given place gets the deck of that place, and the first one again after the last.</summary>
        public static DeckList Create(int index)
        {
            var decks = CreateAll();
            return decks[index % decks.Count];
        }

        /// <summary>One copy of each card, and basic lands for the rest of the deck.</summary>
        private static DeckList Build(string name, string commander, string basicLand, params string[] cards)
        {
            var deck = new DeckList { Name = name };
            deck.Commanders.Add(new CardEntry { Name = commander });
            deck.Mainboard.AddRange(cards.Append("Sol Ring").Select(card => new CardEntry { Name = card }));
            deck.Mainboard.Add(new CardEntry { Name = basicLand, Quantity = DeckSize - deck.TotalCards });
            return deck;
        }
    }
}
