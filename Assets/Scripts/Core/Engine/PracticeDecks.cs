using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Ready-made decks of real cards that <see cref="BasicBot"/> can play well, for the bots and for people without a deck.
    /// Each has a style of its own, so that together they use many parts of the rules. The rules engine carries out every
    /// line of every card in them.
    /// </summary>
    /// <remarks>They are only lists of names. Looking up the cards needs Scryfall or its cache.</remarks>
    public static class PracticeDecks
    {
        private const int DeckSize = 100;

        /// <summary>Keeps <see cref="DeckList.SourceId"/> different from the numbers that Archidekt uses.</summary>
        private const string IdPrefix = "ready-made:";

        /// <summary>A new list with every deck.</summary>
        public static IReadOnlyList<DeckList> CreateAll() => new[]
        {
            Build("Green Giants", "Kodama of the North Tree", new[] { "Forest" },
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
            Build("White Wings", "Commander Eesha", new[] { "Plains" },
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
            Build("Red Raiders", "Rorix Bladewing", new[] { "Mountain" },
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
                "Minotaur Aggressor", "Lightning Bolt", "Shock", "Lightning Strike", "Boltwave", "Abrade", "Gut Shot"),

            // Counterspells, creatures that return others, and cards to draw.
            Build("Blue Skies", "Talrand, Sky Summoner", new[] { "Island" },
                "Slither Blade", "Faerie Seer", "Faerie Miscreant", "Pteramander", "Triton Shorestalker", "Spiketail Hatchling",
                "Watcher for Tomorrow", "Augur of Bolas", "Cloudkin Seer", "Serendib Efreet", "Man-o'-War", "Aether Adept",
                "Exclusion Mage", "Wind Drake", "Tempest Djinn", "Prodigal Sorcerer", "Hover Barrier", "Chasm Skulker",
                "Skyscanner", "Siani, Eye of the Storm", "Thieving Magpie", "Archaeomancer", "Riverwise Augur", "Phantom Monster",
                "Mist Raven", "Murmuring Mystic", "Mulldrifter", "Air Elemental", "Serra Sphinx", "Cloudreader Sphinx",
                "Keiga, the Tide Star", "Windreader Sphinx", "Favorable Winds", "Coastal Piracy", "Curiosity", "Claustrophobia",
                "Capture Sphere", "Opt", "Preordain", "Unsummon", "Counterspell", "Negate", "Essence Scatter", "Mana Leak",
                "Cancel", "Dissolve", "Dissipate", "Exclude", "Into the Roil", "Rapid Hybridization", "Pongify", "Think Twice",
                "Divination", "Winged Words", "Concentrate", "Deep Analysis", "Sky Diamond", "Mind Stone", "Lonely Sandbar",
                "Remote Isle"),

            // Zombies that die and come back, removal, and life that drains away.
            Build("Restless Dead", "Josu Vess, Lich Knight", new[] { "Swamp" },
                "Diregraf Ghoul", "Cryptbreaker", "Gravecrawler", "Drana, Liberator of Malakir", "Vampire of the Dire Moon", "Massacre Wurm",
                "Phyrexian Arena", "Bloodghast", "Blood Artist", "Zulaport Cutthroat", "Dusk Legion Zealot", "Gifted Aetherborn",
                "Rotting Rats", "Sheoldred, Whispering One", "Cemetery Reaper", "Lord of the Accursed", "Fleshbag Marauder",
                "Liliana's Devotee", "Cadaver Imp", "Phyrexian Rager", "Liliana's Specter", "Vampire Nighthawk",
                "Rotlung Reanimator", "Undead Warchief", "Skinrender", "Ravenous Chupacabra", "Nekrataal", "Vengeful Dead",
                "Gravedigger", "Graveborn Muse", "Gray Merchant of Asphodel", "Shriekmaw", "Noxious Ghoul", "Zombie Goliath",
                "Maalfeld Twins", "Drana, Kalastria Bloodchief", "Gurmag Angler", "Solemn Simulacrum", "Doom Blade",
                "Go for the Throat", "Victim of Night", "Terror", "Feed the Swarm", "Murder", "Hero's Downfall", "Cruel Revival",
                "Sign in Blood", "Night's Whisper", "Read the Bones", "Dread Return", "Zombify", "Moan of the Unhallowed",
                "Syphon Mind", "Mind Stone", "Charcoal Diamond", "Barren Moor", "Polluted Mire"),

            // Many small creatures, everything that makes them bigger, and planeswalkers.
            Build("Token Parade", "Emmara, Soul of the Accord", new[] { "Forest", "Plains" },
                "Llanowar Elves", "Elvish Mystic", "Avacyn's Pilgrim", "Elvish Visionary", "Selesnya Evangel", "Precinct Captain",
                "Dwynen's Elite", "Elvish Warmaster", "Conclave Mentor", "Wall of Blossoms", "Adanto Vanguard", "Blade Splicer",
                "Attended Knight", "Thraben Doomsayer", "Knight of Autumn", "Imperious Perfect", "Eternal Witness", "Farhaven Elf",
                "Pride Sovereign", "Penumbra Spider", "Lys Alana Huntmaster", "Leonin Warleader", "Regal Caracal",
                "Deranged Hermit", "Geist-Honored Monk", "Cloudgoat Ranger", "Steel-Plume Marshal", "Oran-Rief Hydra",
                "Captain of the Watch", "Verdant Force", "Raise the Alarm", "Gather the Townsfolk", "Call of the Conclave",
                "Saproling Migration", "Spectral Procession", "Beast Attack", "Advent of the Wurm", "Armada Wurm", "Growing Ranks",
                "Intangible Virtue", "Glorious Anthem", "Collective Blessing", "Selesnya Charm", "Overrun", "Swords to Plowshares",
                "Path to Exile", "Beast Within", "Generous Gift", "Rampant Growth", "Cultivate", "Harmonize", "Garruk Wildspeaker",
                "Garruk, Primal Hunter", "Elspeth, Knight-Errant", "Elspeth, Sun's Champion", "Selesnya Signet", "Arcane Signet",
                "Temple Garden", "Sunpetal Grove", "Overgrown Farmland", "Command Tower", "Vitu-Ghazi, the City-Tree"),

            // Instants and sorceries, and creatures that care about them.
            Build("Sparks and Spells", "Balmor, Battlemage Captain", new[] { "Island", "Mountain" },
                "Monastery Swiftspear", "Serendib Efreet", "Young Pyromancer", "Electrostatic Field", "Firebrand Archer",
                "Thermo-Alchemist", "Stormchaser Mage", "Goblin Electromancer", "Sprite Dragon", "Frostburn Weird", "Kiln Fiend",
                "Third Path Iconoclast", "Adeliz, the Cinder Wind", "Keiga, the Tide Star", "Prodigal Pyromancer", "Man-o'-War",
                "Guttersnipe", "Serra Sphinx", "Enigma Drake", "Spellheart Chimera", "Gelectrode", "Haughty Djinn",
                "Murmuring Mystic", "Talrand, Sky Summoner", "Flametongue Kavu", "Archmage Emeritus", "Storm-Kiln Artist",
                "Mulldrifter", "Shivan Dragon", "Niv-Mizzet, the Firemind", "Lightning Bolt", "Firebolt", "Lightning Strike", "Searing Spear",
                "Volcanic Hammer", "Magma Jet", "Abrade", "Izzet Charm", "Stoke the Flames", "Chaos Warp", "Cyclops of Eternal Fury",
                "Counterspell", "Mana Leak", "Red Dragon", "Air Elemental", "Thundercloud Shaman", "Preordain", "Skyraker Giant", "Cloudreader Sphinx",
                "Charging Monstrosaur", "Siege-Gang Commander", "Divination", "Conquering Manticore", "Izzet Signet", "Arcane Signet",
                "Steam Vents", "Sulfur Falls", "Shivan Reef", "Command Tower", "Izzet Boilerworks"),

            // Weapons for whoever is there, and vehicles that need a crew.
            Build("Iron Banner", "Tiana, Ship's Caretaker", new[] { "Plains", "Mountain" },
                "Kor Duelist", "Boros Recruit", "Kitesail Apprentice", "Goblin Bushwhacker", "Sram, Senior Edificer",
                "Puresteel Paladin", "Stoneforge Mystic", "Kor Skyfisher", "Leonin Skyhunter", "Boros Swiftblade",
                "Leonin Den-Guard", "Knight of the White Orchid", "Steel Overseer", "Skyhunter Skirmisher", "Aerial Responder",
                "Blade Splicer", "Attended Knight", "Kemba's Skyguard", "Danitha Capashen, Paragon", "Porcelain Legionnaire",
                "Etched Champion", "Pilgrim's Eye", "Heliod's Pilgrim", "Solemn Simulacrum", "Hero of Bladehold", "Brion Stoutarm",
                "Serra Angel", "Sun Titan", "Bonesplitter", "Trusty Machete", "Leonin Scimitar", "Basilisk Collar",
                "Vulshok Morningstar", "Lightning Greaves", "Mask of Memory", "Loxodon Warhammer", "Sword of Vengeance",
                "Fireshrieker", "Whispersilk Cloak", "Darksteel Plate", "Maul of the Skyclaves", "Hammer of Nazahn",
                "Smuggler's Copter", "Sky Skiff", "Renegade Freighter", "Mobile Garrison", "Irontread Crusher", "Untethered Express",
                "Lightning Bolt", "Lightning Helix", "Boros Charm", "Swords to Plowshares", "Path to Exile", "Abrade",
                "Generous Gift", "Assemble the Legion", "Boros Signet", "Arcane Signet", "Sacred Foundry", "Clifftop Retreat",
                "Battlefield Forge", "Command Tower")
        };

        /// <summary>The bot in a given place gets the deck of that place, and the first one again after the last.</summary>
        public static DeckList Create(int index)
        {
            var decks = CreateAll();
            return decks[index % decks.Count];
        }

        /// <summary>The deck with this <see cref="DeckList.SourceId"/>, or null when it is not one of these.</summary>
        public static DeckList Find(string sourceId) => CreateAll().FirstOrDefault(d => d.SourceId == sourceId);

        /// <summary>One copy of each card, and basic lands for the rest of the deck, as many of each kind as possible.</summary>
        private static DeckList Build(string name, string commander, string[] basicLands, params string[] cards)
        {
            var deck = new DeckList { Name = name, SourceId = IdPrefix + name };
            deck.Commanders.Add(new CardEntry { Name = commander });
            deck.Mainboard.AddRange(cards.Append("Sol Ring").Select(card => new CardEntry { Name = card }));
            var missing = DeckSize - deck.TotalCards;
            deck.Mainboard.AddRange(basicLands.Select((land, i) => new CardEntry { Name = land, Quantity = (missing + basicLands.Length - 1 - i) / basicLands.Length }));
            return deck;
        }
    }
}
