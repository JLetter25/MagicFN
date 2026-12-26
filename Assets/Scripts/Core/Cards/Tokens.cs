using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Core.Cards
{
    /// <summary>Makes definitions for tokens. What they do comes from their rules text, as with any card.</summary>
    internal static class Tokens
    {
        /// <param name="subtypes">For example "Human Soldier", which is also the name.</param>
        /// <param name="power">The power.</param>
        /// <param name="toughness">The toughness.</param>
        /// <param name="colors">Letters such as "W". Empty for colorless.</param>
        /// <param name="text">Keywords or other rules text.</param>
        /// <param name="otherTypes">For example "Artifact".</param>
        public static CardDefinition Creature(string subtypes, int power, int toughness, string[] colors, string text = "", IReadOnlyList<string> otherTypes = null)
        {
            var types = string.Join(" ", new[] { "Token" }.Concat(otherTypes ?? Array.Empty<string>()).Concat(new[] { "Creature" }));
            var token = Create(subtypes, $"{types} — {subtypes}", text);
            token.Power = power.ToString();
            token.Toughness = toughness.ToString();
            token.Colors = colors;
            return token;
        }

        /// <returns>Null for a name that is not known.</returns>
        public static CardDefinition FindArtifact(string name)
        {
            switch (name)
            {
                case "Treasure": return Create(name, "Token Artifact — Treasure", "{T}, Sacrifice this artifact: Add one mana of any color.");
                case "Food": return Create(name, "Token Artifact — Food", "{2}, {T}, Sacrifice this artifact: You gain 3 life.");
                case "Clue": return Create(name, "Token Artifact — Clue", "{2}, Sacrifice this artifact: Draw a card.");
                case "Blood": return Create(name, "Token Artifact — Blood", "{1}, {T}, Discard a card, Sacrifice this artifact: Draw a card.");
                case "Gold": return Create(name, "Token Artifact — Gold", "Sacrifice this artifact: Add one mana of any color.");
                case "Lander": return Create(name, "Token Artifact — Lander", "{2}, {T}, Sacrifice this artifact: Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.");
                case "Map": return Create(name, "Token Artifact — Map", "{1}, {T}, Sacrifice this artifact: Target creature you control explores. Activate only as a sorcery.");
                case "Junk": return Create(name, "Token Artifact — Junk", "{T}, Sacrifice this artifact: Exile the top card of your library. You may play that card this turn. Activate only as a sorcery.");
                case "Mutagen": return Create(name, "Token Artifact — Mutagen", "{1}, {T}, Sacrifice this artifact: Put a +1/+1 counter on target creature. Activate only as a sorcery.");
                case "Powerstone": return Create(name, "Token Artifact — Powerstone", "{T}: Add {C}. This mana can't be spent to cast a nonartifact spell.");
                case "Shard": return Create(name, "Token Enchantment — Shard", "{2}, Sacrifice this enchantment: Scry 1, then draw a card.");
                case "Heartwood": return OfColors(Create(name, "Token Artifact — Heartwood", "{T}: Add {R} or {G}."), "R", "G");
                case "Tarmogoyf": return OfColors(Being(name, "Token Creature — Lhurgoyf", "*", "1+*", "Tarmogoyf's power is equal to the number of card types among cards in all graveyards and its toughness is equal to that number plus 1.", "{1}{G}"), "G");
                case "Gingerbrute": return Being(name, "Token Artifact Creature — Food Golem", "1", "1", "Haste\n{1}: This creature can't be blocked this turn except by creatures with haste.\n{2}, {T}, Sacrifice this creature: You gain 3 life.", "{1}");
                case "Vibranium": return Create(name, "Token Artifact — Vibranium", "Indestructible\n{T}: Add {C}. This mana can't be spent to cast a nonartifact spell.");
                default: return null;
            }
        }

        /// <summary>"Create a Mutavault token" and the like, for real cards that become tokens by their name.</summary>
        /// <returns>Null for a name that is not known.</returns>
        internal static CardDefinition FindNamedCard(string name)
        {
            switch (name)
            {
                case "Mutavault": return Create(name, "Token Land", "{T}: Add {C}.\n{1}: Mutavault becomes a 2/2 creature with all creature types until end of turn. It's still a land.");
                case "Scryb Sprites": return OfColors(Being(name, "Token Creature — Faerie", "1", "1", "Flying", "{G}"), "G");
                case "Black Lotus": return Being(name, "Token Artifact", null, null, "{T}, Sacrifice this artifact: Add three mana of any one color.", "{0}");
                case "Lord of the Pit": return OfColors(Being(name, "Token Creature — Demon", "7", "7", "Flying, trample\nAt the beginning of your upkeep, sacrifice a creature other than this creature. If you can't, this creature deals 7 damage to you.", "{4}{B}{B}{B}"), "B");
                case "Feroz's Ban": return Being(name, "Token Artifact", null, null, "Creature spells cost {2} more to cast.", "{6}");
                case "Akroma, Angel of Wrath":
                    return OfColors(Being(name, "Token Legendary Creature — Angel", "6", "6", "Flying, first strike, vigilance, trample, haste, protection from black and from red", "{5}{W}{W}{W}"), "W");
                case "Baneslayer Angel": return OfColors(Being(name, "Token Creature — Angel", "5", "5", "Flying, first strike, lifelink, protection from Demons and from Dragons", "{3}{W}{W}"), "W");
                case "Giant Badger": return OfColors(Being(name, "Token Creature — Badger", "2", "2", "Whenever this creature blocks, it gets +2/+2 until end of turn.", "{1}{G}{G}"), "G");
                default: return null;
            }
        }

        /// <summary>The cards that Garth One-Eye makes copies of, with their official text. A copy of one that is a permanent becomes a token.</summary>
        /// <returns>Null for a name that is not known.</returns>
        internal static CardDefinition FindCopiedCard(string name)
        {
            CardDefinition Card(string cost, string typeLine, string text, string color, string power = null, string toughness = null)
            {
                var card = Being(name, typeLine, power, toughness, text, cost);
                (card.Layout, card.Colors) = ("normal", color == null ? Array.Empty<string>() : new[] { color });
                return card;
            }

            switch (name)
            {
                case "Disenchant": return Card("{1}{W}", "Instant", "Destroy target artifact or enchantment.", "W");
                case "Braingeyser": return Card("{X}{U}{U}", "Sorcery", "Target player draws X cards.", "U");
                case "Terror": return Card("{1}{B}", "Instant", "Destroy target nonartifact, nonblack creature. It can't be regenerated.", "B");
                case "Shivan Dragon": return Card("{4}{R}{R}", "Creature — Dragon", "Flying\n{R}: This creature gets +1/+0 until end of turn.", "R", "5", "5");
                case "Regrowth": return Card("{1}{G}", "Sorcery", "Return target card from your graveyard to your hand.", "G");
                case "Black Lotus": return Card("{0}", "Artifact", "{T}, Sacrifice this artifact: Add three mana of any one color.", null);
                default: return null;
            }
        }

        /// <summary>Role tokens, which are Auras.</summary>
        /// <returns>Null for a name that is not known.</returns>
        internal static CardDefinition FindRole(string name)
        {
            string text;
            switch (name)
            {
                case "Cursed": text = "Enchanted creature has base power and toughness 1/1."; break;
                case "Monster": text = "Enchanted creature gets +1/+1 and has trample."; break;
                case "Royal": text = "Enchanted creature gets +1/+1 and has ward {1}."; break;
                case "Sorcerer": text = "Enchanted creature gets +1/+1 and has \"Whenever this creature attacks, scry 1.\""; break;
                case "Virtuous": text = "Enchanted creature gets +1/+1 for each enchantment you control."; break;
                case "Wicked": text = "Enchanted creature gets +1/+1.\nWhen this token is put into a graveyard from the battlefield, each opponent loses 1 life."; break;
                case "Young Hero": text = "Enchanted creature has \"Whenever this creature attacks, if its toughness is 3 or less, put a +1/+1 counter on it.\""; break;
                default: return null;
            }
            return Create(name, "Token Enchantment — Aura Role", "Enchant creature\n" + text);
        }

        /// <summary>Rule 111.10i: an artifact on one side, and a 0/0 creature on the other.</summary>
        internal static CardDefinition Incubator => new CardDefinition
        {
            Id = "token:Incubator",
            OracleId = "token:Incubator",
            Name = "Incubator // Phyrexian Token",
            Layout = "transform",
            TypeLine = "Token Artifact — Incubator // Token Artifact Creature — Phyrexian",
            CardFaces = new[]
            {
                new CardFace { Name = "Incubator", TypeLine = "Token Artifact — Incubator", OracleText = "{2}: Transform this artifact." },
                new CardFace { Name = "Phyrexian Token", TypeLine = "Token Artifact Creature — Phyrexian", Power = "0", Toughness = "0" }
            }
        };

        /// <summary>Rule 701.71a. The loyalty counters come from the effect that creates it.</summary>
        internal static CardDefinition Jace
        {
            get
            {
                var token = Create("Jace", "Token Planeswalker — Jace", "−1: Surveil 1.\n−3: Draw a card.");
                (token.Loyalty, token.Colors) = ("0", new[] { "U" });
                return token;
            }
        }

        /// <summary>An Aura token that is no Role.</summary>
        internal static CardDefinition Aura(string name, State.ManaType color, string text) => OfColors(Create(name, "Token Enchantment — Aura", text), color.ToString());

        internal static CardDefinition Curse(string name, State.ManaType color, string text) => OfColors(Create(name, "Token Legendary Enchantment — Aura Curse", text), color.ToString());

        /// <summary>A token that is no creature.</summary>
        internal static CardDefinition Thing(string name, string typeLine, string text) => Create(name, typeLine, text);

        private static CardDefinition OfColors(CardDefinition token, params string[] colors)
        {
            token.Colors = colors;
            return token;
        }

        /// <summary>A token that looks like a real card, with its mana cost.</summary>
        private static CardDefinition Being(string name, string typeLine, string power, string toughness, string text, string manaCost)
        {
            var token = Create(name, typeLine, text);
            (token.Power, token.Toughness, token.ManaCost) = (power, toughness, manaCost);
            return token;
        }

        private static CardDefinition Create(string name, string typeLine, string text) => new CardDefinition
        {
            Id = "token:" + name,
            OracleId = "token:" + name,
            Name = name,
            Layout = "token",
            TypeLine = typeLine,
            OracleText = text
        };
    }
}
