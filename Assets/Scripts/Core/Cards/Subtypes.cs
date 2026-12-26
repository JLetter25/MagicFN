using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Core.Cards
{
    /// <summary>The subtypes that rules text can mention, so that no other capitalized word is taken for one.</summary>
    internal static class Subtypes
    {
        public const string TimeLord = "Time Lord";

        /// <summary>
        /// Every creature type in the rules, in alphabetical order. "Time Lord" is the only one that is two words.
        /// </summary>
        public static readonly IReadOnlyList<string> CreatureTypes = (
            "Advisor Aenar Aetherborn Alien Ally Andorian Android Angel Antelope Ape Archer Archon Armadillo Army Artificer Assassin Assembly-Worker Astartes Atog " +
            "Aurochs Automaton Avatar Azra Badger Bajoran Balloon Barbarian Bard Basilisk Bat Bear Beast Beaver Beeble Beholder Berserker Betazoid Bird Bison " +
            "Blinkmoth Boar Bolian Borg Brainiac Brikar Bringer Brushwagg C'tan Caitian Camarid Camel Capybara Cardassian Caribou Carrier Cat Centaur Chicken Child " +
            "Chimera Citizen Cleric Clown Cockatrice Construct Coward Coyote Crab Crocodile Custodes Cyberman Cyclops Dalek Dauthi Demigod Demon Denobulan Deserter " +
            "Detective Devil Dinosaur Djinn Doctor Dog Dragon Drake Dreadnought Drix Drone Druid Dryad Dwarf Echidna Edosian Efreet Egg El-Aurian Elder Eldrazi " +
            "Elemental Elephant Elf Elk Employee Eternal Excalbian Eye Faerie Ferengi Ferret Fish Flagbearer Fox Fractal Frog Fungus Gamer Gamma Gargoyle Germ " +
            "Giant Giraffe Gith Glimmer Gnoll Gnome Goat Goblin God Golem Gorgon Gorn Graveborn Gremlin Griffin Guest Hag Halfling Hamster Harpy Head Hedgehog " +
            "Hellion Hero Hippo Hippogriff Hirogen Homarid Homunculus Horror Horse Human Hydra Hyena Illusion Illyrian Imp Incarnation Inhuman Inkling Inquisitor " +
            "Insect Jackal Jellyfish Jem'Hadar Juggernaut Kangaroo Kavu Kelpien Kirin Kithkin Klingon Knight Kobold Kor Kraken Kree Kwejian Lamia Lammasu " +
            "Lanthanite Leech Lemur Leviathan Lhurgoyf Licid Lizard Llama Lobster Manticore Masticore Medusan Melkotian Mercenary Merfolk Metathran Mindless-One " +
            "Minion Minotaur Mite Mole Monger Mongoose Monk Monkey Moogle Moonfolk Mount Mouse Mutant Myr Mystic Na'kuhl Naga Nautilus Necron Nephilim Nightmare " +
            "Nightstalker Ninja Noble Noggle Nomad Nymph Ocampa Octopus Officer Ogre Ooze Orb Orc Orgg Orion Otter Ouphe Ox Oyster Pangolin Peasant Pegasus " +
            "Pentavite Performer Pest Phelddagrif Phoenix Phyrexian Pilot Pincher Pirate Plant Platypus Porcupine Possum Praetor Primarch Prism Processor Q Qu " +
            "Rabbit Raccoon Ranger Rat Rebel Reflection Reveler Rhino Rigger Robot Rogue Romulan Rukh Sable Salamander Samurai Sand Saproling Satyr Scarecrow " +
            "Scientist Scion Scorpion Scout Sculpture Seal Serf Serpent Servo Shade Shaman Shapeshifter Shark Sheep Shi'ar Siren Skeleton Skrull Skunk Slith Sliver " +
            "Sloth Slug Snail Snake Soldier Soltari Sorcerer Spawn Specter Spellshaper Sphinx Spider Spike Spirit Splinter Sponge Spy Squid Squirrel Starfish " +
            "Surrakar Survivor Symbiote Synth Talaxian Talosian Tamarian Teddy Tellarite Tentacle Tetravite Thalakos Tholian Thopter Thrull Tiefling Tosk Toy " +
            "Treefolk Tribble Trill Trilobite Triskelavite Troll Turtle Tyranid Unicorn Urzan Utrom Vampire Varmint Vau-N'Akat Vedalken Villain Volver Vorta Vulcan " +
            "Wall Walrus Warlock Warrior Weasel Weird Werewolf Whale Wizard Wolf Wolverine Wombat Worm Wraith Wurm Xindi Yeti Zombie Zubera").Split(' ').Append(TimeLord).OrderBy(t => t, StringComparer.Ordinal).ToArray();

        /// <summary>In the order of the mana they make: white, blue, black, red and green.</summary>
        internal static readonly string[] BasicLandTypes = { "Plains", "Island", "Swamp", "Mountain", "Forest" };

        public static readonly IReadOnlyList<string> LandTypes = (
            "Cave Desert Forest Gate Island Lair Locus Mine Mountain Plains Planet Power-Plant Sphere Swamp Tower Town Urza's").Split(' ');

        private static readonly string[] ArtifactTypes = (
            "Attraction Blood Bobblehead Book Clue Communicator Contraption Equipment Food Fortification Gold Heartwood Incubator Infinity Junk Lander Map Mutagen Powerstone " +
            "Spacecraft Stone Treasure Vehicle Vibranium").Split(' ');

        private static readonly string[] EnchantmentTypes = "Aura Background Cartouche Case Class Curse Role Room Plan Rune Saga Shard Shrine".Split(' ');

        private static readonly string[] SpellTypes = "Adventure Arcane Lesson Omen Trap".Split(' ');

        internal static readonly string[] NonbasicLandTypes = LandTypes.Except(BasicLandTypes).ToArray();

        /// <summary>Those that cards mention as a type. "Will" is missing because it is also a word.</summary>
        internal static readonly string[] PlaneswalkerTypes = (
            "Ajani Aminatou Ashiok Bolas Chandra Daretti Davriel Domri Elspeth Garruk Gideon Jace Jaya Kaito Karn Kaya Koth Liliana Nahiri Narset Nissa Oko Ral Rowan Saheeli Sarkhan " +
            "Sorin Tamiyo Teferi Tezzeret Tibalt Tyvar Ugin Vivien Vraska Wrenn").Split(' ');

        /// <summary>All of them, as in rule 205.3j, for cards that let a player choose one.</summary>
        internal static readonly string[] AllPlaneswalkerTypes = (
            "Ajani Aminatou Angrath Arlinn Arzakon Ashiok Bahamut Basri Bolas Calix Chandra Comet Dack Dakkon Daretti Davriel Dellian Dihada Domri Dovin Dyfed " +
            "Ellywick Elminster Elspeth Estrid Feroz Freyalise Garruk Gideon Greensleeves Grist Guff Huatli Jace Jared Jaya Jeska Kaito Karn Kasmina Kaya Kiora " +
            "Koth Liliana Lolth Lukka Minsc Mordenkainen Nahiri Narset Niko Nissa Nixilis Oko Quintorius Ral Rowan Saheeli Samut Sarkhan Serra Sifa Sivitri Sorin " +
            "Szat Tamiyo Tasha Teferi Teyo Tezzeret Thomil Tibalt Tyvar Ugin Urza Venser Vivien Vraska Vronos Will Windgrace Worzel Wrenn Xenagos Yanggu Yanling " +
            "Zariel").Split(' ');

        private static readonly HashSet<string> Creatures = new HashSet<string>(CreatureTypes);
        private static readonly HashSet<string> All = new HashSet<string>(CreatureTypes.Concat(LandTypes).Concat(ArtifactTypes).Concat(EnchantmentTypes).Concat(SpellTypes).Concat(PlaneswalkerTypes));

        private static readonly string[] IrregularPlurals =
        {
            "Elves", "Elf", "Dwarves", "Dwarf", "Wolves", "Wolf", "Werewolves", "Werewolf", "Allies", "Ally", "Mercenaries", "Mercenary", "Harpies", "Harpy",
            "Foxes", "Fox", "Oxen", "Ox", "Mice", "Mouse", "Sphinxes", "Sphinx", "Phoenixes", "Phoenix", "Octopuses", "Octopus", "Nautiluses", "Nautilus", "Classes", "Class", "Armies", "Army", "Heroes", "Hero", "Fungi", "Fungus"
        };

        private static readonly string[] Things = { "card", "creature", "permanent", "land", "artifact", "enchantment", "token", "planeswalker", "spell", "battle", "instant", "attacker", "commander" };
        private static readonly string[] SameForSeveral = { "Kithkin", "Eldrazi", "Samurai", "Djinn", "Equipment" };

        /// <summary>"Elves" for "Elf" and "creatures" for "creature". Some words, such as "Merfolk" and "Plains", are the same for one and for several.</summary>
        internal static string Pluralize(string word)
        {
            var irregular = Array.IndexOf(IrregularPlurals, word);
            if (irregular >= 0) return IrregularPlurals[irregular - irregular % 2];
            if (word == "sorcery") return "sorceries";
            return word.EndsWith("s", StringComparison.Ordinal) || word.EndsWith("folk", StringComparison.Ordinal) || SameForSeveral.Contains(word) ? word : word + "s";
        }

        /// <summary>Whether the word is about several things: "creatures" and "Elves", but not "Plains" or "colorless".</summary>
        internal static bool IsPlural(string word) => Find(word) is string one ? one != word : word == "sorceries" || Things.Any(thing => word == thing + "s");

        public static bool IsCreatureType(string type) => Creatures.Contains(type);

        /// <summary>The card type that has this subtype. Any other word stays as it is.</summary>
        internal static string FindCardType(string type) =>
            IsCreatureType(type) ? "Creature" : LandTypes.Contains(type) ? "Land" : ArtifactTypes.Contains(type) ? "Artifact" :
            EnchantmentTypes.Contains(type) ? "Enchantment" : PlaneswalkerTypes.Contains(type) ? "Planeswalker" : type;

        /// <summary>Whether two cards have a creature type in common.</summary>
        internal static bool ShareCreatureType(State.Characteristics one, State.Characteristics other)
        {
            if (one.IsEveryCreatureType) return other.IsEveryCreatureType || other.Types.Any(IsCreatureType);
            return one.Types.Where(IsCreatureType).Any(type => other.IsEveryCreatureType || other.Types.Contains(type));
        }

        /// <summary>The singular form of a subtype, or null when the word is not one.</summary>
        public static string Find(string word)
        {
            var irregular = Array.IndexOf(IrregularPlurals, word);
            if (irregular >= 0 && irregular % 2 == 0) return IrregularPlurals[irregular + 1];
            if (All.Contains(word)) return word;
            return word.EndsWith("s", StringComparison.Ordinal) && All.Contains(word.Substring(0, word.Length - 1)) ? word.Substring(0, word.Length - 1) : null;
        }
    }
}
