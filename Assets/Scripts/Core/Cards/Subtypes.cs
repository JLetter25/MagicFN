using System;
using System.Linq;

namespace Commander.Core.Cards
{
    /// <summary>The subtypes that rules text can mention, so that no other capitalized word is taken for one.</summary>
    internal static class Subtypes
    {
        private static readonly string[] All = (
            // Creatures.
            "Advisor Aetherborn Alien Ally Angel Antelope Ape Archer Archon Armadillo Army Artificer Assassin Assembly-Worker Astartes Atog Aurochs Avatar Azra Badger " +
            "Balloon Barbarian Bard Basilisk Bat Bear Beast Beaver Beeble Beholder Berserker Bird Bison Blinkmoth Boar Bringer Brushwagg C'tan Camarid Camel Capybara " +
            "Caribou Carrier Cat Centaur Child Chimera Citizen Cleric Clown Cockatrice Construct Coward Coyote Crab Crocodile Custodes Cyberman Cyclops Dalek Dauthi " +
            "Demigod Demon Deserter Detective Devil Dinosaur Djinn Doctor Dog Dragon Drake Dreadnought Drone Druid Dryad Dwarf Echidna Efreet Egg Elder Eldrazi " +
            "Elemental Elephant Elf Elk Employee Eye Faerie Ferret Fish Flagbearer Fox Fractal Frog Fungus Gamer Gargoyle Germ Giant Gith Glimmer Gnoll Gnome Goat " +
            "Goblin God Golem Gorgon Graveborn Gremlin Griffin Guest Hag Halfling Hamster Harpy Hedgehog Hellion Hero Hippo Hippogriff Homarid Homunculus Horror Horse " +
            "Human Hydra Hyena Illusion Imp Incarnation Inkling Inquisitor Insect Jackal Jellyfish Juggernaut Kavu Kirin Kithkin Knight Kobold Kor Kraken Lamia " +
            "Lammasu Leech Leviathan Lhurgoyf Licid Lizard Llama Lobster Manticore Masticore Mercenary Merfolk Metathran Minion Minotaur Mite Mole Monger Mongoose " +
            "Monk Monkey Moogle Moonfolk Mount Mouse Mutant Myr Mystic Nautilus Necron Nephilim Nightmare Nightstalker Ninja Noble Noggle Nomad Nymph Octopus Ogre Ooze " +
            "Orb Orc Orgg Otter Ouphe Ox Oyster Pangolin Peasant Pegasus Pentavite Performer Pest Phelddagrif Phoenix Phyrexian Pilot Pincher Pirate Plant Platypus " +
            "Possum Praetor Primarch Prism Processor Rabbit Raccoon Ranger Rat Rebel Reflection Rhino Rigger Robot Rogue Sable Salamander Samurai Sand Saproling Satyr " +
            "Scarecrow Scientist Scion Scorpion Scout Sculpture Seal Serf Serpent Servo Shade Shaman Shapeshifter Shark Sheep Siren Skeleton Skunk Slith Sliver Sloth " +
            "Slug Snail Snake Soldier Soltari Sorcerer Spawn Specter Spellshaper Sphinx Spider Spike Spirit Splinter Sponge Spy Squid Squirrel Starfish Surrakar " +
            "Survivor Symbiote Synth Tentacle Tetravite Thalakos Thopter Thrull Tiefling Toy Treefolk Trilobite Triskelavite Troll Turtle Tyranid Unicorn Vampire Varmint " +
            "Vedalken Villain Volver Wall Walrus Warlock Warrior Weasel Weird Werewolf Whale Wizard Wolf Wolverine Wombat Worm Wraith Wurm Yeti Zombie Zubera " +
            // Lands, artifacts, enchantments and spells.
            "Cave Desert Forest Gate Island Lair Locus Mine Mountain Plains Planet Power-Plant Sphere Swamp Tower Town Urza's Attraction Blood Bobblehead Clue Contraption " +
            "Equipment Food Fortification Gold Incubator Junk Lander Map Powerstone Spacecraft Stone Treasure Vehicle Aura Background Cartouche Case Class Curse Role Room " +
            "Rune Saga Shard Shrine Adventure Arcane Lesson Omen Trap").Split(' ');

        private static readonly string[] IrregularPlurals =
        {
            "Elves", "Elf", "Dwarves", "Dwarf", "Wolves", "Wolf", "Werewolves", "Werewolf", "Allies", "Ally", "Mercenaries", "Mercenary", "Harpies", "Harpy",
            "Foxes", "Fox", "Oxen", "Ox", "Mice", "Mouse", "Sphinxes", "Sphinx", "Phoenixes", "Phoenix", "Octopuses", "Octopus", "Classes", "Class", "Armies", "Army"
        };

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
